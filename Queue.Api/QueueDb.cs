using Microsoft.EntityFrameworkCore;

namespace G54.Queue;

public sealed class QueueDb(DbContextOptions<QueueDb> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Desk> Desks => Set<Desk>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<QueueEvent> Events => Set<QueueEvent>();
    public DbSet<Receipt> Receipts => Set<Receipt>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Customer>().HasIndex(x => x.Phone).IsUnique();
        model.Entity<Customer>().HasIndex(x => x.Identity).IsUnique();
        model.Entity<Customer>().Property(x => x.Name).HasMaxLength(200);
        model.Entity<Customer>().Property(x => x.Cif).HasMaxLength(50);
        model.Entity<Visit>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<Desk>().HasIndex(x => x.Employee).IsUnique();
        model.Entity<Visit>().HasIndex(x => x.RequestId).IsUnique();
        model.Entity<Visit>().HasIndex(x => new { x.Day, x.Sequence }).IsUnique();
        model.Entity<QueueEvent>().HasIndex(x => new { x.VisitId, x.Version }).IsUnique();
        model.Entity<QueueEvent>().HasOne<Visit>().WithMany().HasForeignKey(x => x.VisitId);
        model.Entity<Desk>().HasData(new Desk { Id = 1, Position = "TELLER" }, new Desk { Id = 2, Position = "SALES" }, new Desk { Id = 3, Position = "TELLER", Locked = true }, new Desk { Id = 4, Position = "SALES", Locked = true });
    }
}

public sealed class Customer
{
    public int Id { get; set; }
    public required string Phone { get; set; }
    public required string Identity { get; set; }
    public required string Tier { get; set; }
    /// <summary>Display name and CIF copied to the BPMS Work created for this customer's visit.</summary>
    public string? Name { get; set; }
    public string? Cif { get; set; }
}

public sealed class Desk
{
    public int Id { get; set; }
    public required string Position { get; set; }
    public Guid? Employee { get; set; }
    public int PriorityStreak { get; set; }
    public bool Locked { get; set; }
    public int Revision { get; set; }
    public string[]? Services { get; set; }
}

public sealed class Visit
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public DateOnly Day { get; set; }
    public int Sequence { get; set; }
    public string Number => $"A{Sequence:000}";
    public required string Service { get; set; }
    public required string OriginalService { get; set; }
    public bool Priority { get; set; }
    public string State { get; set; } = "waiting";
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset? CalledAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int? Counter { get; set; }
    /// <summary>Customer matched by the kiosk identifier; null for walk-ins with no customer record.</summary>
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public Guid? Employee { get; set; }
    public Guid? WorkOwner { get; set; }
    public string? WorkType { get; set; }
    public int Version { get; set; }
    public int SyncedVersion { get; set; }
    public int? Score { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset? RatedAt { get; set; }
}

public sealed class QueueEvent
{
    public Guid Id { get; set; }
    public Guid VisitId { get; set; }
    public int Version { get; set; }
    public DateTimeOffset At { get; set; }
    public Guid? Actor { get; set; }
    public int? Counter { get; set; }
    public required string Action { get; set; }
    public required string Service { get; set; }
}

public sealed class Receipt
{
    public Guid Id { get; set; }
    public Guid Employee { get; set; }
    public required string Payload { get; set; }
}

