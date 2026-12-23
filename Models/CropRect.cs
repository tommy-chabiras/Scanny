namespace BetterScan.Models;

/// <summary>
/// Resolution-independent normalized crop rectangle in the rotated image space [0, 1].
/// </summary>
public readonly record struct CropRect(double Left, double Top, double Width, double Height)
{
    public static CropRect Full => new(0, 0, 1, 1);

    public double Right => Left + Width;
    public double Bottom => Top + Height;

    public bool IsFull =>
        Math.Abs(Left) < 0.0005 &&
        Math.Abs(Top) < 0.0005 &&
        Math.Abs(Width - 1.0) < 0.0005 &&
        Math.Abs(Height - 1.0) < 0.0005;

    public CropRect Clamp(double minSize = 0.05)
    {
        var left = Math.Clamp(Left, 0.0, 1.0 - minSize);
        var top = Math.Clamp(Top, 0.0, 1.0 - minSize);
        var width = Math.Clamp(Width, minSize, 1.0 - left);
        var height = Math.Clamp(Height, minSize, 1.0 - top);
        return new CropRect(left, top, width, height);
    }
}
