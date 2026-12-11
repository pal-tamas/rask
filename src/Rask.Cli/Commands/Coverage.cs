namespace Rask.Cli.Commands;

/// <summary>Line and branch coverage, in percent.</summary>
internal readonly record struct Coverage(decimal Line, decimal Branch)
{
    /// <summary>Floored to a tenth — what a baseline holds, so the same tests never fail it by rounding.</summary>
    public Coverage Floored => new(Math.Floor(Line * 10) / 10, Math.Floor(Branch * 10) / 10);

    /// <summary>Whether either figure is under <paramref name="floor"/>'s.</summary>
    public bool IsUnder(Coverage floor) => Line < floor.Line || Branch < floor.Branch;

    /// <summary>The higher of each figure: a floor only rises.</summary>
    public Coverage AtLeast(Coverage floor) => new(Math.Max(Line, floor.Line), Math.Max(Branch, floor.Branch));
}
