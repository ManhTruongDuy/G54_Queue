using Microsoft.EntityFrameworkCore;

namespace G54.Queue;

internal static class DemoCustomers
{
    // Synthetic fixtures only. Keep both identifiers on one customer row.
    private static readonly string[] Names =
        ["Nguyễn Minh An", "Trần Thu Hà", "Lê Quốc Bảo", "Phạm Ngọc Lan", "Hoàng Gia Huy", "Vũ Thanh Mai", "Đặng Hải Nam", "Bùi Khánh Linh"];

    internal static async Task Seed(QueueDb db)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(540721)");
        for (var i = 1; i <= 8; i++)
        {
            var phone = $"00000000{i:00}";
            var customer = await db.Customers.SingleOrDefaultAsync(c => c.Phone == phone);
            if (customer == null)
                db.Customers.Add(customer = new Customer { Phone = phone, Identity = $"0000000000{i:00}", Tier = i <= 4 ? "standard" : "priority" });
            // Earlier seeds had no name or CIF: fill them in without overwriting edited values.
            customer.Name ??= Names[i - 1];
            customer.Cif ??= $"CIF{i:0000000}";
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}

