using Microsoft.EntityFrameworkCore;

namespace G54.Queue;

internal static class DemoCustomers
{
    // Synthetic fixtures only. Keep both identifiers on one customer row.
    internal static async Task Seed(QueueDb db)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(540721)");
        for (var i = 1; i <= 8; i++)
        {
            var phone = $"00000000{i:00}";
            if (!await db.Customers.AnyAsync(c => c.Phone == phone))
                db.Customers.Add(new Customer { Phone = phone, Identity = $"0000000000{i:00}", Tier = i <= 4 ? "standard" : "priority" });
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}

