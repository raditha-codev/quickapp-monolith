// One-time copy of legacy monolith orders (SQL Server AppOrders/AppOrderDetails) into the order-service SQLite database.
// Run it after the order-service has created its schema and BEFORE the monolith applies the
// ExtractOrdersToOrderService migration, which drops the legacy tables.
//
//   dotnet run tools/migrate-orders.cs -- --source "<SQL Server connection string>" --target "Data Source=/path/orders.db" [--dry-run]
//
// Order and line ids are preserved, so the monolith's customer/product/cashier references stay valid.
// On success it records the copy in OrdersCopiedToOrderService in the source database; the monolith migration
// refuses to drop the legacy tables while they hold orders that were not copied.
// Re-running is safe: orders copied by an earlier run are skipped, or copied again if they changed in the monolith since;
// any other id collision aborts the run without writing anything.
#:package Microsoft.Data.SqlClient@6.1.8
#:package Microsoft.Data.Sqlite@10.0.16

using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

string? source = null, target = null;
var dryRun = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--source": source = args[++i]; break;
        case "--target": target = args[++i]; break;
        case "--dry-run": dryRun = true; break;
        default: return Fail($"Unknown argument '{args[i]}'.");
    }
}
if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
    return Fail("Usage: dotnet run tools/migrate-orders.cs -- --source <sql server connection> --target <sqlite connection> [--dry-run]");

await using var sql = new SqlConnection(source);
await sql.OpenAsync();
if (await ScalarAsync(sql, "SELECT CASE WHEN OBJECT_ID('AppOrders') IS NULL OR OBJECT_ID('AppOrderDetails') IS NULL THEN 0 ELSE 1 END") is not 1)
    return Fail("Legacy tables AppOrders/AppOrderDetails were not found; they may already have been dropped by the monolith migration.");

var orders = new List<LegacyOrder>();
await using (var reader = await new SqlCommand(
    "SELECT Id, CustomerId, CashierId, Discount, Comments, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate FROM AppOrders ORDER BY Id", sql).ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
        orders.Add(new LegacyOrder(reader.GetInt32(0), reader.GetInt32(1), NullableString(reader, 2), reader.GetDecimal(3),
            NullableString(reader, 4), NullableString(reader, 5), NullableString(reader, 6), reader.GetDateTime(7), reader.GetDateTime(8)));
}

var details = new List<LegacyDetail>();
await using (var reader = await new SqlCommand(
    "SELECT Id, OrderId, ProductId, UnitPrice, Quantity, Discount, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate FROM AppOrderDetails ORDER BY Id", sql).ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
        details.Add(new LegacyDetail(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetDecimal(3), reader.GetInt32(4),
            reader.GetDecimal(5), NullableString(reader, 6), NullableString(reader, 7), reader.GetDateTime(8), reader.GetDateTime(9)));
}
Console.WriteLine($"Source: {orders.Count} orders, {details.Count} order lines.");

await using var sqlite = new SqliteConnection(target);
await sqlite.OpenAsync();
if (await ScalarAsync(sqlite, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Orders', 'OrderDetails')") is not 2L)
    return Fail("Target has no Orders/OrderDetails tables. Start the order-service once so it applies its migrations, then re-run.");

var existingOrders = new Dictionary<int, LegacyOrder>();
await using (var reader = await Command(sqlite, null,
    "SELECT Id, CustomerId, CashierId, Discount, Comments, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate FROM Orders").ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
        existingOrders[reader.GetInt32(0)] = new LegacyOrder(reader.GetInt32(0), reader.GetInt32(1), NullableString(reader, 2), reader.GetDecimal(3),
            NullableString(reader, 4), NullableString(reader, 5), NullableString(reader, 6), reader.GetDateTime(7), reader.GetDateTime(8));
}
var existingDetails = new List<LegacyDetail>();
await using (var reader = await Command(sqlite, null,
    "SELECT Id, OrderId, ProductId, UnitPrice, Quantity, Discount, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate FROM OrderDetails").ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
        existingDetails.Add(new LegacyDetail(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetDecimal(3), reader.GetInt32(4),
            reader.GetDecimal(5), NullableString(reader, 6), NullableString(reader, 7), reader.GetDateTime(8), reader.GetDateTime(9)));
}

// An order with the same id, customer and creation date came from an earlier run of this script.
var previouslyCopied = orders.Where(o => existingOrders.TryGetValue(o.Id, out var e) && e.CustomerId == o.CustomerId && e.CreatedDate == o.CreatedDate)
    .Select(o => o.Id).ToHashSet();
var existingDetailOrder = existingDetails.ToDictionary(d => d.Id, d => d.OrderId);
var conflicts = orders.Where(o => existingOrders.ContainsKey(o.Id) && !previouslyCopied.Contains(o.Id)).Select(o => $"order {o.Id}")
    .Concat(details.Where(d => existingDetailOrder.TryGetValue(d.Id, out var orderId) && !previouslyCopied.Contains(orderId))
        .Select(d => $"order line {d.Id}"))
    .ToList();
if (conflicts.Count > 0)
    return Fail($"The order-service already holds different data under these ids: {string.Join(", ", conflicts.Take(20))}" +
        $"{(conflicts.Count > 20 ? ", ..." : "")}. Migrate into an empty order-service database (SeedDemoData=false).");

// Orders edited in the monolith since the last run (order fields or any line) are copied again.
var sourceLines = details.ToLookup(d => d.OrderId);
var targetLines = existingDetails.ToLookup(d => d.OrderId);
var unchanged = previouslyCopied.Where(id => existingOrders[id] == orders.First(o => o.Id == id) &&
        sourceLines[id].OrderBy(d => d.Id).SequenceEqual(targetLines[id].OrderBy(d => d.Id)))
    .ToHashSet();
var toRefresh = previouslyCopied.Except(unchanged).ToList();
var toCopy = orders.Where(o => !unchanged.Contains(o.Id)).ToList();
var detailsToCopy = details.Where(d => !unchanged.Contains(d.OrderId)).ToList();
Console.WriteLine($"Unchanged since the last run: {unchanged.Count} orders. Copying {toCopy.Count} orders ({toRefresh.Count} updated), {detailsToCopy.Count} order lines.");

if (dryRun)
{
    Console.WriteLine("Dry run: nothing written.");
    return 0;
}

await using (var tx = (SqliteTransaction)await sqlite.BeginTransactionAsync())
{
    foreach (var id in toRefresh)
    {
        await Command(sqlite, tx, "DELETE FROM OrderDetails WHERE OrderId = $id", ("$id", id)).ExecuteNonQueryAsync();
        await Command(sqlite, tx, "DELETE FROM Orders WHERE Id = $id", ("$id", id)).ExecuteNonQueryAsync();
    }
    foreach (var o in toCopy)
    {
        await Command(sqlite, tx, """
            INSERT INTO Orders (Id, CustomerId, CashierId, Discount, Comments, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate)
            VALUES ($id, $customerId, $cashierId, $discount, $comments, $createdBy, $updatedBy, $createdDate, $updatedDate)
            """,
            ("$id", o.Id), ("$customerId", o.CustomerId), ("$cashierId", o.CashierId), ("$discount", o.Discount), ("$comments", o.Comments),
            ("$createdBy", o.CreatedBy), ("$updatedBy", o.UpdatedBy), ("$createdDate", o.CreatedDate), ("$updatedDate", o.UpdatedDate))
            .ExecuteNonQueryAsync();
    }
    foreach (var d in detailsToCopy)
    {
        await Command(sqlite, tx, """
            INSERT INTO OrderDetails (Id, OrderId, ProductId, UnitPrice, Quantity, Discount, CreatedBy, UpdatedBy, CreatedDate, UpdatedDate)
            VALUES ($id, $orderId, $productId, $unitPrice, $quantity, $discount, $createdBy, $updatedBy, $createdDate, $updatedDate)
            """,
            ("$id", d.Id), ("$orderId", d.OrderId), ("$productId", d.ProductId), ("$unitPrice", d.UnitPrice), ("$quantity", d.Quantity),
            ("$discount", d.Discount), ("$createdBy", d.CreatedBy), ("$updatedBy", d.UpdatedBy), ("$createdDate", d.CreatedDate),
            ("$updatedDate", d.UpdatedDate))
            .ExecuteNonQueryAsync();
    }
    await tx.CommitAsync();
}

// Verify every legacy order and line is now in the order-service.
var sourceIds = orders.Select(o => o.Id).ToHashSet();
var copiedOrders = 0;
var copiedLines = 0;
await using (var reader = await Command(sqlite, null, "SELECT o.Id, COUNT(d.Id) FROM Orders o LEFT JOIN OrderDetails d ON d.OrderId = o.Id GROUP BY o.Id").ExecuteReaderAsync())
{
    while (await reader.ReadAsync())
    {
        if (!sourceIds.Contains(reader.GetInt32(0))) continue;
        copiedOrders++;
        copiedLines += reader.GetInt32(1);
    }
}
if (copiedOrders != orders.Count || copiedLines != details.Count)
    return Fail($"Verification failed: target has {copiedOrders}/{orders.Count} orders and {copiedLines}/{details.Count} order lines.");

// Lets the monolith's ExtractOrdersToOrderService migration confirm the legacy orders were copied before it drops them.
await using (var marker = new SqlCommand("""
    IF OBJECT_ID('OrdersCopiedToOrderService') IS NULL
        CREATE TABLE OrdersCopiedToOrderService (CopiedAt datetime2 NOT NULL, LastOrderId int NOT NULL);
    INSERT INTO OrdersCopiedToOrderService (CopiedAt, LastOrderId) VALUES (SYSUTCDATETIME(), @lastOrderId);
    """, sql))
{
    marker.Parameters.AddWithValue("@lastOrderId", orders.Count == 0 ? 0 : orders.Max(o => o.Id));
    await marker.ExecuteNonQueryAsync();
}

Console.WriteLine($"Done: all {orders.Count} orders and {details.Count} order lines are in the order-service.");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine($"ERROR: {message}");
    return 1;
}

static string? NullableString(DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

static async Task<object?> ScalarAsync(DbConnection connection, string query)
{
    await using var command = connection.CreateCommand();
    command.CommandText = query;
    return await command.ExecuteScalarAsync();
}

static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? tx, string query, params (string Name, object? Value)[] parameters)
{
    var command = connection.CreateCommand();
    command.Transaction = tx;
    command.CommandText = query;
    foreach (var (name, value) in parameters)
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);
    return command;
}

record LegacyOrder(int Id, int CustomerId, string? CashierId, decimal Discount, string? Comments,
    string? CreatedBy, string? UpdatedBy, DateTime CreatedDate, DateTime UpdatedDate);

record LegacyDetail(int Id, int OrderId, int ProductId, decimal UnitPrice, int Quantity, decimal Discount,
    string? CreatedBy, string? UpdatedBy, DateTime CreatedDate, DateTime UpdatedDate);
