using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Rask.SqlServer.Tests;

/// <summary>
///     The settings sent as a connection opens, cancelled on the way — a reader who closed the page — are a cancellation:
///     EF Core logs the driver's own failure as an error of the connection.
/// </summary>
public sealed class CancelledSettingsTests
{
    [Fact]
    public async Task Settings_cancelled_on_their_way_are_a_cancellation()
    {
        using var leaving = new CancellationTokenSource();
        await using var connection = new FailingConnection(leaving.Cancel);

        var said = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SqlServerSessionSettings.SendAsync(connection, "SET XACT_ABORT ON;", leaving.Token));

        Assert.IsType<Failed>(said.InnerException);
    }

    [Fact]
    public async Task Settings_the_server_refuses_are_its_refusal()
    {
        await using var connection = new FailingConnection(static () => { });

        await Assert.ThrowsAsync<Failed>(() =>
            SqlServerSessionSettings.SendAsync(connection, "SET XACT_ABORT ON;", TestContext.Current.CancellationToken));
    }

    private sealed class Failed() : DbException("Operation cancelled by user.");

    // Every command of it fails as SqlClient's do, after what the test does meanwhile.
    private sealed class FailingConnection(Action meanwhile) : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = "";

        public override string Database => "";

        public override string DataSource => "";

        public override string ServerVersion => "";

        public override ConnectionState State => ConnectionState.Open;

        public override void ChangeDatabase(string databaseName)
        {
        }

        public override void Close()
        {
        }

        public override void Open()
        {
        }

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new FailingCommand(meanwhile);
    }

    private sealed class FailingCommand(Action meanwhile) : DbCommand
    {
        [AllowNull]
        public override string CommandText { get; set; } = "";

        public override int CommandTimeout { get; set; }

        public override CommandType CommandType { get; set; }

        public override bool DesignTimeVisible { get; set; }

        public override UpdateRowSource UpdatedRowSource { get; set; }

        protected override DbConnection? DbConnection { get; set; }

        protected override DbParameterCollection DbParameterCollection => throw new NotSupportedException();

        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel()
        {
        }

        public override int ExecuteNonQuery() => throw new Failed();

        public override Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            meanwhile();
            return Task.FromException<int>(new Failed());
        }

        public override object? ExecuteScalar() => throw new NotSupportedException();

        public override void Prepare()
        {
        }

        protected override DbParameter CreateDbParameter() => throw new NotSupportedException();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
    }
}
