using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Transactions and row locks for money-moving operations.
/// <para>
/// PaymentDbContext is configured with EnableRetryOnFailure, and EF refuses a user-opened
/// transaction under a retrying strategy ("does not support user-initiated transactions") unless
/// the whole unit runs through <c>Database.CreateExecutionStrategy()</c>. <see cref="RunAsync{T}"/>
/// does that, so a transient failure retries the whole unit instead of throwing.
/// </para>
/// </summary>
public static class PaymentDbTransactions
{
    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction (committed only if it returns).
    /// The work may run again after a transient failure, so it must (re)read the state it depends on.
    /// Providers without transactions (the in-memory test database) just run it once.
    /// </summary>
    public static async Task<T> RunAsync<T>(PaymentDbContext db, Func<Task<T>> work, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            return await work();
        }

        // Joining a transaction the caller already opened: just run inside it.
        if (db.Database.CurrentTransaction is not null)
        {
            return await work();
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        });
    }

    public static Task RunAsync(PaymentDbContext db, Func<Task> work, CancellationToken ct)
        => RunAsync(db, async () => { await work(); return true; }, ct);

    /// <summary>
    /// Locks the payment intent's row (SELECT … FOR UPDATE) until the current transaction ends, so
    /// concurrent refunds of the same payment run one after another and each sees the previous one.
    /// Call it inside <see cref="RunAsync{T}"/>, before reading the refunded total.
    /// </summary>
    public static async Task LockIntentAsync(PaymentDbContext db, Guid intentId, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        // Identifiers come from the EF model, not from input; the id is a parameter.
        await db.Database.ExecuteSqlRawAsync(LockIntentSql(db), [intentId], ct);
    }

    /// <summary>The row-lock statement, built from the EF mapping ({0} is the intent id parameter).</summary>
    public static string LockIntentSql(PaymentDbContext db)
    {
        var entity = db.Model.FindEntityType(typeof(PaymentIntent))
                     ?? throw new InvalidOperationException("PaymentIntent is not mapped.");
        var table = entity.GetTableName()!;
        var schema = entity.GetSchema();
        var idColumn = entity.FindProperty(nameof(PaymentIntent.Id))!
            .GetColumnName(StoreObjectIdentifier.Table(table, schema))!;
        var qualified = schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
        return $"SELECT 1 FROM {qualified} WHERE \"{idColumn}\" = {{0}} FOR UPDATE";
    }
}
