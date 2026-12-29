using OpenCvSharp;

namespace PriceHelper.Core.Expedition;

/// <summary>
/// Cuts the list out of the picture and brings it to the size and brightness the text model
/// expects. A port of RuneHelper's PanelPreparation.cpp; the numbers are its measurements.
/// </summary>
internal static class PanelPicture
{
    private const int WidestUnscaled = 750, ReducedWidth = 680;
    private const double TextP25 = 144, TextP50 = 165, TextP95 = 190, LevelTolerance = 12;
    private const int SmallestSide = 64, SmallestContrast = 12, EdgeSpan = 3;
    private const double EdgeShare = .30, LeftEdgeShare = .50, RowDensity = .40, SmallestMargin = .05;

    /// <summary>The list inside a picture that may show some of the game around it.</summary>
    public static Rect Find(Mat gray)
    {
        var whole = new Rect(0, 0, gray.Cols, gray.Rows);
        if (gray.Cols < SmallestSide || gray.Rows < SmallestSide)
            return whole;
        var levels = Histogram(gray, whole);
        int threshold = Math.Max(SmallestContrast, (Percentile(levels, .95) - Percentile(levels, .05)) / 5);
        int width = gray.Cols - 2 * EdgeSpan;
        using var smooth = new Mat();
        Cv2.Blur(gray, smooth, new Size(2 * EdgeSpan + 1, 1));
        using var before = new Mat(smooth, new Rect(0, 0, width, gray.Rows));
        using var after = new Mat(smooth, new Rect(2 * EdgeSpan, 0, width, gray.Rows));
        using var change = new Mat();
        Cv2.Subtract(before, after, change, null, MatType.CV_16S);
        using var darker = new Mat();
        using var brighter = new Mat();
        Cv2.Compare(change, Scalar.All(threshold), darker, CmpTypes.GT);
        Cv2.Compare(change, Scalar.All(-threshold), brighter, CmpTypes.LT);
        int[] darkening = Ink.PerColumn(darker), brightening = Ink.PerColumn(brighter);

        int right = Strongest(darkening, width * 55 / 100, width);
        if (right < 0 || darkening[right] < EdgeShare * gray.Rows)
            return whole;
        if (EdgeRows(darker, right) is not { } rows)
            return whole;
        int left = Strongest(brightening, 0, width / 4);
        int panelLeft = left >= 0 && brightening[left] >= LeftEdgeShare * darkening[right] ? left + EdgeSpan : 0;
        int panelRight = right + EdgeSpan;
        int side = (int)(gray.Cols * SmallestMargin), end = (int)(gray.Rows * SmallestMargin);

        int x1 = panelLeft >= side ? panelLeft : 0,
            x2 = gray.Cols - panelRight >= side ? panelRight : gray.Cols,
            y1 = rows.Top >= end ? rows.Top : 0,
            y2 = gray.Rows - 1 - rows.Bottom >= end ? rows.Bottom + 1 : gray.Rows;
        return new Rect(x1, y1, x2 - x1, y2 - y1).Intersect(whole);
    }

    /// <summary>The list ready for reading, and how much smaller it was made.</summary>
    public static (Mat Gray, double Scale) Prepare(Mat gray)
    {
        double scale = gray.Cols > WidestUnscaled ? ReducedWidth / (double)gray.Cols : 1;
        var ready = new Mat();
        if (scale < 1)
            Cv2.Resize(gray, ready, new Size(), scale, scale, InterpolationFlags.Area);
        else
            gray.CopyTo(ready);

        var text = Rect.FromLTRB(ready.Cols * 50 / 100, ready.Rows * 10 / 100, ready.Cols * 85 / 100, ready.Rows * 90 / 100);
        var levels = Histogram(ready, text);
        double p25 = Percentile(levels, .25), p50 = Percentile(levels, .50), p95 = Percentile(levels, .95);
        bool off = Math.Abs(p50 - TextP50) > LevelTolerance || Math.Abs(p95 - TextP95) > LevelTolerance;
        if (off && p95 > p25)
        {
            double gain = (TextP95 - TextP25) / (p95 - p25);
            var table = new byte[256];
            for (int level = 0; level < 256; level++)
                table[level] = (byte)Math.Clamp(Math.Round(TextP25 + (level - p25) * gain), 0, 255);
            Cv2.LUT(ready, table, ready);
        }
        return (ready, scale);
    }

    private static int[] Histogram(Mat gray, Rect area)
    {
        var histogram = new int[256];
        for (int y = area.Top; y < area.Bottom; y++)
        for (int x = area.Left; x < area.Right; x++)
            histogram[gray.At<byte>(y, x)]++;
        return histogram;
    }

    private static int Percentile(int[] histogram, double share)
    {
        double wanted = share * histogram.Sum(), seen = 0;
        for (int level = 0; level < 256; level++)
            if ((seen += histogram[level]) >= wanted)
                return level;
        return 255;
    }

    private static int Strongest(int[] counts, int from, int to)
    {
        int best = -1;
        for (int x = from; x < to; x++)
            if (best < 0 || counts[x] > counts[best])
                best = x;
        return best;
    }

    // The rows over which the list's right edge runs, bridging small gaps.
    private static (int Top, int Bottom)? EdgeRows(Mat darker, int column)
    {
        int height = darker.Rows, from = Math.Max(0, column - 1), to = Math.Min(darker.Cols - 1, column + 1);
        using var edge = new Mat(height, 1, MatType.CV_32F, Scalar.All(0));
        for (int y = 0; y < height; y++)
        for (int x = from; x <= to; x++)
            if (darker.At<byte>(y, x) != 0)
                edge.Set(y, 0, 1f);
        using var density = new Mat();
        Cv2.Blur(edge, density, new Size(1, Math.Max(8, height / 16)), new Point(-1, -1), BorderTypes.Replicate);
        int top = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            if (density.At<float>(y, 0) >= RowDensity)
            {
                if (top < 0)
                    top = y;
                bottom = y;
            }
        return top < 0 ? null : (top, bottom);
    }
}

internal static class Ink
{
    /// <summary>Number of set pixels in every column of a black and white picture.</summary>
    public static int[] PerColumn(Mat mask) => Sums(mask, ReduceDimension.Row);

    public static int[] PerRow(Mat mask) => Sums(mask, ReduceDimension.Column);

    private static int[] Sums(Mat mask, ReduceDimension over)
    {
        using var sums = new Mat();
        Cv2.Reduce(mask, sums, over, ReduceTypes.Sum, MatType.CV_32S);
        sums.GetArray(out int[] values);
        for (int i = 0; i < values.Length; i++)
            values[i] /= 255;
        return values;
    }
}
