using OpenCvSharp;

namespace PriceHelper.Core.Expedition;

/// <summary>Finds the reward rows: bands of dark ink in the right half that reach the text's right edge. A port of RuneHelper's RowFinder.cpp.</summary>
internal static class RowFinder
{
    private const int InkBelow = 115, InkPerRow = 12, BlankGap = 4, SmallestBand = 6, SmallestPadding = 2;
    private const double VerticalLine = .95, Frame = .50, DensestBand = .25, TextEdgeTolerance = .08;

    public static List<Rect> Find(Mat gray)
    {
        using var dark = TextColumn(gray);
        var bands = Bands(dark);
        var reaches = ReachTextEdge(dark, bands);
        var heights = bands.Where((b, i) => reaches[i] && Height(b) >= SmallestBand).Select(Height).Order().ToArray();
        int median = heights.Length == 0 ? 0 : heights[heights.Length / 2];
        int tallest = median > 0 ? 2 * median : gray.Rows;

        var rows = new List<Rect>();
        for (int i = 0; i < bands.Count; i++)
        {
            int height = Height(bands[i]);
            if (height < SmallestBand || height > tallest || !reaches[i])
                continue;
            int reference = median > 0 ? median : height;
            int top = Math.Max(0, bands[i].Top - Math.Max(SmallestPadding, reference * 66 / 100));
            int bottom = Math.Min(gray.Rows, bands[i].Bottom + Math.Max(SmallestPadding, reference * 33 / 100) + 1);
            using var part = new Mat(dark, new Rect(0, top, dark.Cols, bottom - top));
            if (Cv2.CountNonZero(part) <= DensestBand * part.Rows * part.Cols)
                rows.Add(new Rect(0, top, gray.Cols, bottom - top));
        }
        return rows;
    }

    private static int Height((int Top, int Bottom) band) => band.Bottom - band.Top + 1;

    private static Mat TextColumn(Mat gray)
    {
        int from = gray.Cols / 2;
        using var right = new Mat(gray, new Rect(from, 0, gray.Cols - from, gray.Rows));
        var dark = new Mat();
        Cv2.Threshold(right, dark, InkBelow, 255, ThresholdTypes.BinaryInv);
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 2));
        Cv2.MorphologyEx(dark, dark, MorphTypes.Close, kernel);

        int columns = dark.Cols, height = dark.Rows;
        var ink = Ink.PerColumn(dark);
        for (int x = 0; x < columns; x++)
            if (ink[x] >= (int)(height * 255.0 * VerticalLine) / 255.0)
                Clear(dark, x, x + 1);
        ink = Ink.PerColumn(dark);
        for (int x = columns - columns * 15 / 100; x < columns; x++)
            if (ink[x] >= (int)(height * 255.0 * Frame) / 255.0)
            {
                Clear(dark, Math.Max(0, x - 1), columns);
                break;
            }
        return dark;
    }

    private static void Clear(Mat picture, int from, int to)
    {
        using var columns = new Mat(picture, new Rect(from, 0, to - from, picture.Rows));
        columns.SetTo(Scalar.All(0));
    }

    private static List<(int Top, int Bottom)> Bands(Mat dark)
    {
        var bands = new List<(int, int)>();
        var ink = Ink.PerRow(dark);
        int start = -1, end = -1;
        for (int y = 0; y < ink.Length; y++)
        {
            if (ink[y] >= InkPerRow)
            {
                if (start < 0)
                    start = y;
                end = y;
            }
            else if (start >= 0 && y - end > BlankGap)
            {
                bands.Add((start, end));
                start = -1;
            }
        }
        if (start >= 0)
            bands.Add((start, end));
        return bands;
    }

    private static bool[] ReachTextEdge(Mat dark, List<(int Top, int Bottom)> bands)
    {
        var edges = bands.Select(b =>
        {
            using var band = new Mat(dark, new Rect(0, b.Top, dark.Cols, Height(b)));
            int least = Math.Max(1, (Height(b) * 20 + 99) / 100);
            return Array.FindLastIndex(Ink.PerColumn(band), n => n >= least);
        }).ToArray();
        int textEdge = edges.Where((_, i) => Height(bands[i]) >= SmallestBand).DefaultIfEmpty(-1).Max();
        int from = textEdge - (int)(dark.Cols * TextEdgeTolerance);
        return edges.Select(e => e >= 0 && e >= from).ToArray();
    }
}
