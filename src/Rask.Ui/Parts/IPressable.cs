namespace Rask;

/// <summary>A part that is no button by itself and becomes one where it opens something.</summary>
internal interface IPressable
{
    /// <summary>It is what a trigger draws.</summary>
    void IsPressed();
}
