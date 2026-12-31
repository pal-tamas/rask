namespace Rask;

public abstract partial class Ui
{
    /// <summary>A height a drawer comes to rest at. Up to <c>1</c> it is a part of the screen, over it pixels; in words, <c>"31rem"</c> or <c>"480px"</c>.</summary>
    /// <example><code>Ui.Drawer.SnapPoints(["31rem", 1])[…]</code></example>
    public readonly record struct SnapPoint
    {
        private readonly string? _height;

        private SnapPoint(string height) => _height = height;

        /// <summary>A part of the screen, or pixels.</summary>
        public static implicit operator SnapPoint(double height) => new(height.ToString(CultureInfo.InvariantCulture));

        /// <summary>A height in <c>px</c> or <c>rem</c>.</summary>
        public static implicit operator SnapPoint(string height)
        {
            ArgumentNullException.ThrowIfNull(height);
            ReadOnlySpan<char> number = height;
            foreach (var unit in (string[])["rem", "px"])
            {
                number = height.EndsWith(unit, StringComparison.Ordinal) ? number[..^unit.Length] : number;
            }

            return number.Length < height.Length && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                ? new(height)
                : throw new ArgumentException($"A drawer rests at a height in px or rem, \"31rem\", or at a number, a part of the screen: \"{height}\" is neither.", nameof(height));
        }

        /// <summary>As it was written.</summary>
        public override string ToString() => _height ?? "0";
    }
}
