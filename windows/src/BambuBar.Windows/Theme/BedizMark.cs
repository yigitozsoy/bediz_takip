using System.Windows;
using System.Windows.Media;

namespace BambuBar.Theme;

/// <summary>
/// bediz's mark drawn as vector: the Göktürk "b" (a rhombus on two short legs), the same proportions as the icon
/// (windows/branding/make_logo.py). Drawn where a font letter would be: the tray glyph, the window's title bar.
/// </summary>
public static class BedizMark
{
    // As make_logo.py, height 1: top (0, 0), side corners (±HalfWidth, HalfHeight), bottom corner (0, 2·HalfHeight);
    // the legs run from the bottom corner to the baseline (y = 1), ±Foot apart at their centre lines.
    private const double HalfWidth = 0.29, HalfHeight = 0.31, Foot = 0.30;

    private static readonly Dictionary<double, Geometry> Cache = [];

    /// <summary>The letter, frozen, <paramref name="height"/> tall from the top corner to the baseline, its ink starting
    /// at (0, 0). <paramref name="stroke"/> is the line width as a share of the height (the icon's is 0.15; small sizes
    /// read better a little bolder).</summary>
    public static Geometry Letter(double height, double stroke = 0.15)
    {
        var key = height * 1000 + stroke;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var lines = new StreamGeometry();
        using (var ctx = lines.Open())
        {
            ctx.BeginFigure(new Point(0, 0), false, true);
            ctx.PolyLineTo([new Point(HalfWidth, HalfHeight), new Point(0, 2 * HalfHeight), new Point(-HalfWidth, HalfHeight)], true, false);
            foreach (var side in new[] { -1.0, 1.0 })
            {
                // Past the baseline, cut flat below.
                ctx.BeginFigure(new Point(0, 2 * HalfHeight), false, false);
                ctx.LineTo(new Point(side * Foot * 1.5, 2 * HalfHeight + (1 - 2 * HalfHeight) * 1.5), true, false);
            }
        }
        var pen = new Pen(Brushes.Black, stroke) { LineJoin = PenLineJoin.Miter, MiterLimit = 10 };
        var ink = Geometry.Combine(lines.GetWidenedPathGeometry(pen), new RectangleGeometry(new Rect(-1, -1, 2, 2)),
            GeometryCombineMode.Intersect, null);
        var b = ink.Bounds;
        var transform = new TransformGroup();
        transform.Children.Add(new TranslateTransform(-b.X, -b.Y));
        transform.Children.Add(new ScaleTransform(height / b.Height, height / b.Height));
        var letter = Geometry.Combine(ink, Geometry.Empty, GeometryCombineMode.Union, transform);
        letter.Freeze();
        Cache[key] = letter;
        return letter;
    }
}
