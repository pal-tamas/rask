namespace Rask.Generators.TestSupport;

/// <summary>
///     A read face as the generator writes it, by hand — no generator runs in an analyzer test — for RASK299, RASK300 and
///     RASK301: a provider keyed by a typed id, its <c>Single(id)</c>, and a transaction pointing at it.
/// </summary>
internal static class ReadShorthandSources
{
    public const string Fleet = """
        using System;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public readonly record struct ProviderId(Guid Value);

        public sealed record ProviderName(string Value) : Text(Value, MaxLength: 100);

        public sealed class Provider : Aggregate<ProviderId>;

        public sealed class Transaction : Aggregate<Guid>;

        #pragma warning disable CS0660, CS0661
        public sealed class ProviderRead : IReadModel
        {
            public ProviderId Id { get; init; }
            public ProviderName Name { get; init; } = null!;
            public static bool operator ==(ProviderRead? row, ProviderId id) => row is not null && row.Id == id;
            public static bool operator !=(ProviderRead? row, ProviderId id) => !(row == id);
            public static bool operator ==(ProviderId id, ProviderRead? row) => row == id;
            public static bool operator !=(ProviderId id, ProviderRead? row) => !(row == id);
        }
        #pragma warning restore CS0660, CS0661

        public sealed class TransactionRead : IReadModel
        {
            public Guid Id { get; init; }
            public ProviderId ProviderId { get; init; }
            public ProviderRead Provider { get; init; } = null!;
        }

        public static class ProviderReadAccess
        {
            extension(Provider)
            {
                public static ModelQuery<ProviderRead> Where(Expression<Func<ProviderRead, bool>> predicate) =>
                    GeneratedReadQuery.Of<ProviderRead>().Where(predicate);

                public static Task<ProviderRead?> FirstOrDefault(Expression<Func<ProviderRead, bool>> predicate, CancellationToken cancellationToken = default) =>
                    GeneratedReadQuery.Of<ProviderRead>().FirstOrDefault(predicate, cancellationToken);

                public static Task<ProviderRead> Single(ProviderId id, CancellationToken cancellationToken = default) =>
                    GeneratedReadQuery.Single<ProviderRead>(row => row.Id == id, id, cancellationToken);

                public static Task<ProviderRead?> SingleOrDefault(ProviderId id, CancellationToken cancellationToken = default) =>
                    GeneratedReadQuery.Of<ProviderRead>().SingleOrDefault(row => row.Id == id, cancellationToken);
            }
        }

        public static class TransactionReadAccess
        {
            extension(Transaction)
            {
                public static ModelQuery<TransactionRead> Where(Expression<Func<TransactionRead, bool>> predicate) =>
                    GeneratedReadQuery.Of<TransactionRead>().Where(predicate);
            }
        }

        """;
}
