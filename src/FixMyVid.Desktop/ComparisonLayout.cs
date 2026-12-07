namespace FixMyVid.Next;

internal static class ComparisonLayout
{
    public static (double Width, double Height) Size(int paneWidth, int paneHeight, double viewportWidth, double viewportHeight,
        bool actualSize, double dpiX, double dpiY)
    {
        if (actualSize) return (paneWidth / dpiX, paneHeight / dpiY);
        var scale = Math.Max(0, Math.Min(viewportWidth / paneWidth, viewportHeight / paneHeight));
        return (paneWidth * scale, paneHeight * scale);
    }

    public static double Divider(double width, double fraction) => width * Math.Clamp(fraction, 0, 1);
}
