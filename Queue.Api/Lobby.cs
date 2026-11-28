using Microsoft.EntityFrameworkCore;

namespace G54.Queue;

public sealed record LobbyScope(Guid[] Staff, string[] Positions);
public sealed record DeskUpdate(int Counter, Guid? Employee, string? Position, string[] Services, bool Locked, int Revision, LobbyScope Scope);

public sealed partial class QueueService
{
    public async Task<object> Lobby(LobbyScope scope, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var start = new DateTimeOffset(now.ToOffset(TimeSpan.FromHours(7)).Date, TimeSpan.FromHours(7)).ToUniversalTime();
        var desks = await db.Desks.AsNoTracking().Where(d => scope.Positions.Contains(d.Position) &&
            (!d.Employee.HasValue || scope.Staff.Contains(d.Employee.Value))).OrderBy(d => d.Id).ToListAsync(ct);
        var deskIds = desks.Select(d => d.Id).ToArray();
        var services = scope.Positions.SelectMany(Catalog.For).Distinct().ToArray();
        var issuedToday = await db.Visits.CountAsync(v => v.IssuedAt >= start &&
            (v.Employee.HasValue ? scope.Staff.Contains(v.Employee.Value) : services.Contains(v.Service)), ct);
        var active = await Active.AsNoTracking().Where(v => v.Counter.HasValue && deskIds.Contains(v.Counter.Value)).ToListAsync(ct);
        var waiting = await db.Visits.AsNoTracking().Where(v => v.State == "waiting" && services.Contains(v.Service)).OrderBy(v => v.Sequence)
            .Select(v => new { v.Number, v.Service, v.IssuedAt }).ToListAsync(ct);
        var completed = await db.Visits.AsNoTracking().Where(v => v.FinishedAt >= start && v.Employee.HasValue &&
            scope.Staff.Contains(v.Employee.Value)).Select(v => new { v.Id, Employee = v.Employee!.Value, v.Score, v.IssuedAt, End = v.FinishedAt!.Value }).ToListAsync(ct);
        var ids = completed.Select(x => x.Id).ToArray();
        var events = await db.Events.AsNoTracking().Where(x => ids.Contains(x.VisitId) && (x.Action == "called" || x.Action == "start"))
            .Select(x => new { x.VisitId, x.At, x.Action }).ToListAsync(ct);
        var times = events.ToLookup(e => e.VisitId);
        var daily = completed.GroupBy(v => v.Employee).Select(group => new { employee = group.Key, count = group.Count(),
            waitSeconds = group.Average(v => (times[v.Id].Where(e => e.Action == "called").Min(e => e.At) - v.IssuedAt).TotalSeconds),
            serviceSeconds = group.Average(v => (v.End - times[v.Id].Where(e => e.Action == "start").Max(e => e.At)).TotalSeconds),
            ratings = group.Count(v => v.Score.HasValue), score = group.Average(v => v.Score) }).ToArray();
        return new { serverTime = now, issuedToday, waiting, daily, desks = desks.Select(d => {
            var v = active.Find(a => a.Counter == d.Id);
            return new { counter = d.Id, d.Position, d.Employee, d.Locked, d.Revision, services = d.Services ?? Catalog.For(d.Position),
                state = v?.State ?? (d.Locked ? "locked" : d.Employee == null ? "closed" : "idle"), number = v?.Number, service = v?.Service, calledAt = v?.CalledAt };
        }) };
    }

    public Task<bool> UpdateDesk(DeskUpdate input, CancellationToken ct) => Write(async () =>
    {
        var d = await db.Desks.SingleOrDefaultAsync(x => x.Id == input.Counter, ct) ?? throw new QueueError(404, "DESK_UNKNOWN");
        if (!input.Scope.Positions.Contains(d.Position) || (d.Employee.HasValue && !input.Scope.Staff.Contains(d.Employee.Value)))
            throw new QueueError(404, "DESK_UNKNOWN");
        if (d.Revision != input.Revision) throw new QueueError(409, "STALE_DESK");
        if (await Active.AnyAsync(x => x.Counter == d.Id, ct)) throw new QueueError(409, "COUNTER_BUSY");
        if (input.Employee.HasValue && (!input.Scope.Staff.Contains(input.Employee.Value) || d.Position != input.Position))
            throw new QueueError(400, "INVALID_STAFF");
        if (input.Employee.HasValue && await db.Desks.AnyAsync(x => x.Id != d.Id && x.Employee == input.Employee, ct))
            throw new QueueError(409, "STAFF_BUSY");
        if (input.Services.Length == 0 || input.Services.Except(Catalog.For(d.Position)).Any())
            throw new QueueError(400, "INVALID_SERVICE");
        d.Employee = input.Employee;
        d.Locked = input.Locked;
        d.Services = input.Services.Distinct().ToArray();
        d.Revision++;
        return true;
    }, ct);
}
