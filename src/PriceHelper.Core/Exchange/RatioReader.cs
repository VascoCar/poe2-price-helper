using OpenCvSharp;

namespace PriceHelper.Core.Exchange;

/// <summary>
/// Reads the line of the market ratio, such as "1 : 12.5", shape by shape. The text model for the names knows few digits
/// and no points, and a lost point would be a price ten times too high.
/// </summary>
internal sealed class RatioReader : IDisposable
{
    private const int LineHeight = 104, Size = 32;
    private const double MinimumScore = .8, MinimumLead = .06;
    private readonly (char Digit, Mat Shape)[] digits;

    public RatioReader(string digitsFile)
    {
        using var sheet = Cv2.ImRead(digitsFile, ImreadModes.Grayscale);
        if (sheet.Empty())
            throw new FileNotFoundException("Missing picture.", digitsFile);
        // Ten digits side by side, each row bolder than the one above.
        int width = sheet.Cols / 10, height = width * 5 / 4;
        digits = [.. Enumerable.Range(0, sheet.Rows / height * 10).Select(i =>
        {
            using var cell = new Mat(sheet, new Rect(i % 10 * width, i / 10 * height, width, height));
            return ((char)('0' + i % 10), Shape(cell, Shapes(cell).MaxBy(s => s.Height)));
        })];
    }

    /// <param name="line">Dark letters on a light ground.</param>
    /// <returns>Null when any part of it is not certain.</returns>
    public (string First, string Second)? Read(Mat line)
    {
        using var large = new Mat();
        double grow = (double)LineHeight / line.Rows;
        Cv2.Resize(line, large, new Size(), grow, grow, InterpolationFlags.Cubic);
        var shapes = Shapes(large);
        if (shapes.Count == 0)
            return null;
        int tallest = shapes.Max(s => s.Height);
        var small = shapes.Where(s => s.Height < tallest * .5).ToList();
        // The colon is the one pair of marks above each other.
        var pairs = (from a in small from b in small where a.Bottom < b.Top && a.Left < b.Right && b.Left < a.Right select (a, b)).ToList();
        if (pairs is not [var colon])
            return null;
        return Number(shapes.Where(s => s.Right <= colon.a.Left)) is { } first && Number(shapes.Where(s => s.Left >= colon.a.Right)) is { } second ? (first, second) : null;

        string? Number(IEnumerable<Rect> parts)
        {
            var text = "";
            Rect before = default;
            foreach (var part in parts)
            {
                bool mark = small.Contains(part);
                char? read = mark ? Mark(part, before) : Digit(large, part);
                if (read is null || mark && !char.IsAsciiDigit(text.LastOrDefault()))
                    return null;
                text += read;
                before = part;
            }
            return text.Length > 0 && char.IsAsciiDigit(text[^1]) ? text : null;
        }
    }

    // Points and commas stand low, at the foot of the digit before them. A comma is longer.
    private static char? Mark(Rect mark, Rect digit) => mark.Top < digit.Top + digit.Height / 2 ? null : mark.Height > mark.Width * 1.4 ? ',' : '.';

    private char? Digit(Mat picture, Rect place)
    {
        using var shape = Shape(picture, place);
        var ranked = digits.GroupBy(d => d.Digit, (digit, all) => (Score: all.Max(d => Score(shape, d.Shape)), Digit: digit)).OrderByDescending(d => d.Score).ToArray();
        return ranked[0].Score >= MinimumScore && ranked[0].Score - ranked[1].Score >= MinimumLead ? ranked[0].Digit : null;
    }

    // Moved a little to both sides: the edges of a small digit are not exact.
    private static double Score(Mat shape, Mat digit)
    {
        using var room = new Mat();
        Cv2.CopyMakeBorder(shape, room, 0, 0, 2, 2, BorderTypes.Constant, new Scalar(255));
        using var scores = new Mat();
        Cv2.MatchTemplate(room, digit, scores, TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(scores, out double _, out double best);
        return best;
    }

    private static List<Rect> Shapes(Mat picture)
    {
        Cv2.MinMaxLoc(picture, out double darkest, out double lightest);
        using var ink = new Mat();
        Cv2.Threshold(picture, ink, (darkest + lightest) / 2, 255, ThresholdTypes.BinaryInv);
        using var labels = new Mat();
        using var stats = new Mat();
        using var centers = new Mat();
        int count = Cv2.ConnectedComponentsWithStats(ink, labels, stats, centers);
        return [.. Enumerable.Range(1, count - 1)
            .Select(i => new Rect(stats.At<int>(i, 0), stats.At<int>(i, 1), stats.At<int>(i, 2), stats.At<int>(i, 3)))
            .Where(r => r.Width * r.Height >= 30).OrderBy(r => r.X)];
    }

    // One shape in the middle of a square, always equally high.
    private static Mat Shape(Mat picture, Rect place)
    {
        using var part = new Mat(picture, place);
        using var even = new Mat();
        Cv2.Normalize(part, even, 0, 255, NormTypes.MinMax);
        using var sized = new Mat();
        int width = Math.Clamp((int)Math.Round((double)place.Width * Size / place.Height), 1, Size);
        Cv2.Resize(even, sized, new Size(width, Size), 0, 0, InterpolationFlags.Area);
        var square = new Mat(Size, Size, MatType.CV_8UC1, new Scalar(255));
        using var middle = new Mat(square, new Rect((Size - width) / 2, 0, width, Size));
        sized.CopyTo(middle);
        return square;
    }

    public void Dispose()
    {
        foreach (var digit in digits)
            digit.Shape.Dispose();
    }
}
