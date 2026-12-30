using Rask.Core.Virtualization;

namespace Rask;

/// <summary>Rows a combobox offers, whatever the member they end in.</summary>
internal interface IOffered
{
    Task<(IReadOnlyList<(object? Id, string Text, string? Detail)> Rows, int Total, (object? Id, string Text)? Held)> Page(string typed, int skip, int take, object? held);
}
