namespace Rask.Data.Tests;

public sealed record BrazierLit(Guid Id) : IEvent;

/// <summary>An aggregate whose listener always throws.</summary>
public sealed class Brazier : Aggregate<Guid>
{
    private Brazier() { }

    internal static Brazier Lit()
    {
        var brazier = new Brazier { Id = Guid.CreateVersion7() };
        brazier.Raise(new BrazierLit(brazier.Id));
        return brazier;
    }

    private static Task On(BrazierLit e) => throw new InvalidOperationException("The brazier is out.");
}
