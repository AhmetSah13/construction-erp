using Npgsql;

namespace ConstructionERP.IntegrationTests.Infrastructure;

/// <summary>
/// Holds a PostgreSQL <c>FOR UPDATE</c> row lock from the test, so concurrent API requests that
/// need the same row queue up behind it in a known order.
/// </summary>
/// <remarks>
/// <para>
/// This is how the update-versus-post races are made deterministic without sleeping: the test
/// takes the row lock first, releases each contender into the wait queue one at a time (waiting
/// until PostgreSQL actually reports it as blocked), and only then lets go. PostgreSQL grants a
/// contended row lock to waiters in arrival order, so whichever request was released first is
/// the one that wins — the ordering comes from the lock queue, never from timing.
/// </para>
/// <para>
/// <see cref="WaitUntilBlockedAsync"/> polls <c>pg_stat_activity</c>. The poll interval only
/// decides how quickly the barrier notices a state change that has already happened; the
/// assertion is on observed lock state, and the bounded attempt count fails loudly rather than
/// letting a test proceed from an unverified assumption.
/// </para>
/// </remarks>
public sealed class RowLockBarrier : IAsyncDisposable
{
    private readonly NpgsqlConnection _connection;
    private readonly NpgsqlTransaction _transaction;
    private readonly string _connectionString;
    private readonly string _table;
    private bool _released;

    private RowLockBarrier(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string connectionString,
        string table)
    {
        _connection = connection;
        _transaction = transaction;
        _connectionString = connectionString;
        _table = table;
    }

    /// <summary>Locks one row and keeps holding it until released or disposed.</summary>
    public static async Task<RowLockBarrier> HoldAsync(
        string connectionString,
        string table,
        Guid id)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = $"""SELECT 1 FROM "{table}" WHERE "Id" = @id FOR UPDATE""";
            command.Parameters.AddWithValue("id", id);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        return new RowLockBarrier(connection, transaction, connectionString, table);
    }

    /// <summary>
    /// Blocks until PostgreSQL reports <paramref name="expected"/> backends waiting for a lock
    /// on this barrier's table.
    /// </summary>
    public async Task WaitUntilBlockedAsync(int expected)
    {
        await using var observer = new NpgsqlConnection(_connectionString);
        await observer.OpenAsync(TestContext.Current.CancellationToken);

        for (var attempt = 0; attempt < 400; attempt++)
        {
            await using (var command = observer.CreateCommand())
            {
                command.CommandText = """
                    SELECT count(*)::int
                    FROM pg_stat_activity
                    WHERE datname = current_database()
                      AND wait_event_type = 'Lock'
                      AND query LIKE @pattern
                    """;
                command.Parameters.AddWithValue("pattern", $"%\"{_table}\"%FOR UPDATE%");

                var blocked = (int)(await command.ExecuteScalarAsync(
                    TestContext.Current.CancellationToken))!;

                if (blocked >= expected)
                {
                    return;
                }
            }

            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.Fail(
            $"Timed out waiting for {expected} request(s) to block on a \"{_table}\" row lock. "
            + "The request under test never reached its SELECT ... FOR UPDATE.");
    }

    /// <summary>Releases the row lock, letting the queued requests proceed in arrival order.</summary>
    public async Task ReleaseAsync()
    {
        if (_released)
        {
            return;
        }

        _released = true;

        // Rolling back is what frees the row lock; the connection stays open until disposal so
        // release and disposal cannot race over the same connection object.
        await _transaction.RollbackAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await ReleaseAsync();
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
