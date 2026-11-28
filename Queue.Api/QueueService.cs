using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace G54.Queue;

public sealed partial class QueueService(QueueDb db, TimeProvider time)
{
    [GeneratedRegex(@"^(0[0-9]{9}|[0-9]{12})$")]
    private static partial Regex IdentifierFormat();

    // One branch. Serialize short queue mutations across all API replicas, including empty-queue races.
    private async Task<T> Write<T>(Func<Task<T>> mutate, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(540721)", ct);
        var result = await mutate();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private void Record(Visit visit, string action, Guid? actor = null)
    {
        db.Events.Add(new QueueEvent { Id = Guid.NewGuid(), VisitId = visit.Id, Version = ++visit.Version,
            Actor = actor, Counter = visit.Counter, Action = action, Service = visit.Service, At = time.GetUtcNow() });
    }

    public async Task<object> Services(CancellationToken ct)
    {
        var desks = await db.Desks.Where(x => x.Employee != null && !x.Locked).ToListAsync(ct);
        return desks.SelectMany(x => x.Services ?? Catalog.For(x.Position)).Distinct().ToArray();
    }

    public Task<object> Issue(TicketRequest input, CancellationToken ct) => Write<object>(async () =>
    {
        var identifier = input.Identifier?.Trim() ?? "";
        if (input.RequestId == Guid.Empty || !IdentifierFormat().IsMatch(identifier))
            throw new QueueError(400, "INVALID_IDENTIFIER");
        var existing = await db.Visits.SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
        if (existing != null)
        {
            if (existing.OriginalService != input.Service) throw new QueueError(409, "REQUEST_CONFLICT");
            return new { existing.Number };
        }
        if (!Catalog.Teller.Contains(input.Service) && !Catalog.Sales.Contains(input.Service))
            throw new QueueError(400, "INVALID_SERVICE");
        await RequireOpen(input.Service, ct);
        var now = time.GetUtcNow();
        var day = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
        var customer = await db.Customers.Where(c => c.Phone == identifier || c.Identity == identifier)
            .Select(c => new { c.Id, c.Tier }).SingleOrDefaultAsync(ct);
        var sequence = await db.Visits.MaxAsync(v => (int?)v.Sequence, ct) ?? 0;
        var visit = new Visit { Id = Guid.NewGuid(), RequestId = input.RequestId, Day = day,
            Sequence = sequence + 1, IssuedAt = now, Service = input.Service, OriginalService = input.Service, Priority = customer?.Tier == "priority", CustomerId = customer?.Id };
        db.Visits.Add(visit);
        Record(visit, "issued");
        return new { visit.Number };
    }, ct);

    private async Task RequireOpen(string service, CancellationToken ct)
    {
        var open = await db.Desks.Where(x => x.Employee != null && !x.Locked).ToListAsync(ct);
        if (!open.Any(x => (x.Services ?? Catalog.For(x.Position)).Contains(service)))
            throw new QueueError(409, "SERVICE_CLOSED");
    }

    private IQueryable<Visit> Active => db.Visits.Where(v => v.State == "called" || v.State == "serving");

    public async Task<object> Board(CancellationToken ct) => await Active.AsNoTracking()
        .OrderBy(v => v.Counter).Select(v => new { v.Counter, v.Number }).ToListAsync(ct);

    public async Task<object> State(Guid employee, CancellationToken ct)
    {
        var desk = await db.Desks.SingleOrDefaultAsync(x => x.Employee == employee, ct);
        var visit = await Active.SingleOrDefaultAsync(x => x.Employee == employee, ct);
        return new { counter = desk?.Id, visit = visit == null ? null : new { visit.Id, visit.Number, visit.Service,
            visit.State, visit.CalledAt, visit.WorkType, workId = visit.WorkType == null || visit.SyncedVersion == 0 ? (Guid?)null : visit.Id },
            serverTime = time.GetUtcNow() };
    }

    public async Task<object> Command(DeskCommand cmd, CancellationToken ct)
    {
        await Write(async () =>
        {
            if (cmd.RequestId == Guid.Empty || cmd.Employee == Guid.Empty || Catalog.For(cmd.Position).Length == 0)
                throw new QueueError(400, "INVALID_COMMAND");
            var payload = JsonSerializer.Serialize(cmd);
            var receipt = await db.Receipts.FindAsync([cmd.RequestId], ct);
            if (receipt != null)
            {
                if (receipt.Payload != payload) throw new QueueError(409, "REQUEST_CONFLICT");
                return true;
            }
            var desk = await db.Desks.SingleOrDefaultAsync(x => x.Employee == cmd.Employee, ct);
            if (cmd.Action == "open")
            {
                desk ??= await db.Desks.OrderBy(x => x.Id).FirstOrDefaultAsync(x => x.Position == cmd.Position && !x.Locked && x.Employee == null, ct)
                    ?? throw new QueueError(409, "NO_FREE_COUNTER");
                if (desk.Locked) throw new QueueError(409, "COUNTER_LOCKED");
                desk.Employee = cmd.Employee;
                desk.Revision++;
            }
            else
            {
                if (desk == null || desk.Locked || desk.Position != cmd.Position) throw new QueueError(409, "COUNTER_CLOSED");
                var current = await Active.SingleOrDefaultAsync(x => x.Counter == desk.Id, ct);
                switch (cmd.Action)
                {
                    case "close" when current == null: desk.Employee = null; desk.Revision++; break;
                    case "call" when current == null: await Call(desk, cmd.Employee, ct); break;
                    case "call" or "close": throw new QueueError(409, "COUNTER_BUSY");
                    default:
                        if (current == null || current.Id != cmd.VisitId) throw new QueueError(404, "VISIT_NOT_CURRENT");
                        await Change(current, cmd, ct);
                        break;
                }
            }
            db.Receipts.Add(new Receipt { Id = cmd.RequestId, Employee = cmd.Employee, Payload = payload });
            return true;
        }, ct);
        return await State(cmd.Employee, ct);
    }

    private async Task Call(Desk desk, Guid employee, CancellationToken ct)
    {
        var services = desk.Services ?? Catalog.For(desk.Position);
        var waiting = db.Visits.Where(v => v.State == "waiting" && services.Contains(v.Service));
        var preferPriority = desk.PriorityStreak < 2;
        var visit = await waiting.OrderByDescending(v => v.Priority == preferPriority).ThenBy(v => v.Sequence).FirstOrDefaultAsync(ct)
            ?? throw new QueueError(409, "QUEUE_EMPTY");
        desk.PriorityStreak = visit.Priority ? Math.Min(2, desk.PriorityStreak + 1) : 0;
        visit.State = "called";
        visit.Employee = employee;
        visit.Counter = desk.Id;
        visit.CalledAt = time.GetUtcNow();
        Record(visit, "called", employee);
    }

    private async Task Change(Visit v, DeskCommand cmd, CancellationToken ct)
    {
        switch (cmd.Action)
        {
            case "recall" when v.State == "called": break;
            case "absent" when v.State == "called": v.State = "absent"; break;
            case "start" when v.State == "called":
                if (v.WorkType == null) Assign(v, v.Service, cmd);
                v.State = "serving";
                break;
            case "convert" when v.WorkType == null && v.State == "serving" && v.Service == "advice" && cmd.Service is "account" or "savings" or "card":
                Assign(v, cmd.Service, cmd);
                break;
            case "transfer" when cmd.Service != null && cmd.Service != v.Service:
                await RequireOpen(cmd.Service, ct);
                // Routing the visit keeps the original Work and its assignee; BPMS owns formal handover.
                Record(v, "transfer", cmd.Employee);
                v.Service = cmd.Service;
                v.State = "waiting";
                v.Counter = null;
                v.Employee = null;
                v.CalledAt = null;
                Record(v, "waiting", cmd.Employee);
                return;
            case "finish" when v.State == "serving":
                v.State = "finished";
                v.FinishedAt = time.GetUtcNow();
                break;
            default: throw new QueueError(409, "INVALID_STATE");
        }
        Record(v, cmd.Action, cmd.Employee);
    }

    private static void Assign(Visit v, string service, DeskCommand cmd)
    {
        if (!Catalog.For(cmd.Position).Contains(service) || !Catalog.Allows(service, cmd.WorkType))
            throw new QueueError(400, "INVALID_WORK_TYPE");
        v.Service = service;
        v.WorkType = cmd.WorkType;
        if (cmd.WorkType != null) v.WorkOwner = cmd.Employee;
    }

    private Task<Visit?> RatingVisit(int counter, CancellationToken ct)
    {
        var cutoff = time.GetUtcNow().AddMinutes(-2);
        return db.Visits.Where(v => v.Counter == counter && v.FinishedAt >= cutoff)
            .OrderByDescending(v => v.FinishedAt).FirstOrDefaultAsync(ct);
    }

    public async Task<object?> Prompt(int counter, CancellationToken ct)
    {
        var visit = await RatingVisit(counter, ct);
        return visit == null || visit.RatedAt != null ? null : new { visit.Id, visit.Number };
    }

    public Task<bool> Rate(int counter, Feedback feedback, CancellationToken ct) => Write(async () =>
    {
        if (feedback.Score is < 1 or > 5 || feedback.Comment?.Length > 1000) throw new QueueError(400, "INVALID_RATING");
        var v = await RatingVisit(counter, ct);
        if (v == null || v.Id != feedback.Id) throw new QueueError(409, "RATING_EXPIRED");
        if (v.RatedAt != null) return true;
        v.Score = feedback.Score;
        v.Comment = feedback.Score == null ? null : feedback.Comment?.Trim();
        v.RatedAt = time.GetUtcNow();
        Record(v, feedback.Score == null ? "skipped" : "rated");
        return true;
    }, ct);

    public async Task<object> Pending(CancellationToken ct)
    {
        var visits = await db.Visits.AsNoTracking().Include(v => v.Customer).Where(v => v.WorkType != null && v.Version > v.SyncedVersion)
            .OrderBy(v => v.Id).Take(50).ToListAsync(ct);
        var ids = visits.Select(v => v.Id).ToArray();
        var events = await db.Events.AsNoTracking().Where(e => ids.Contains(e.VisitId)).OrderBy(e => e.Version).ToListAsync(ct);
        // Name and CIF fill the Work's customer fields. Phone, identity number and membership tier never leave Queue.
        return visits.Select(v => new { v.Id, v.Number, v.WorkOwner, v.WorkType, v.Version,
            customerName = v.Customer?.Name, customerCif = v.Customer?.Cif,
            events = events.Where(e => e.VisitId == v.Id && e.Version <= v.Version) });
    }

    public Task<int> Ack(Guid id, int version, CancellationToken ct) => db.Visits.Where(v => v.Id == id &&
        v.SyncedVersion < version && v.Version >= version).ExecuteUpdateAsync(s => s.SetProperty(v => v.SyncedVersion, version), ct);

    public async Task<object> Ratings(CancellationToken ct) => await db.Visits.AsNoTracking()
        .Where(v => v.Score != null && v.WorkType != null).Select(v => new { v.Id, v.Employee, v.RatedAt, v.Score, v.Comment }).ToListAsync(ct);
}

