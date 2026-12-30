using OpenCvSharp;

namespace PriceHelper.Core.Exchange;

/// <summary>Tells single digits of the game's font by their shape.</summary>
internal sealed class DigitShapes : IDisposable
{
    private const int Size = 32;
    private const double MinimumScore = .8, MinimumLead = .06;
    private readonly (char Digit, Mat Shape)[] digits;

    public DigitShapes(string digitsFile)
    {
        using var sheet = Cv2.ImRead(digitsFile, ImreadModes.Grayscale);
        if (sheet.Empty())
            throw new FileNotFoundException("Missing picture.", digitsFile);
        // Ten digits side by side, each row bolder than the one above.
        int width = sheet.Cols / 10, height = width * 5 / 4;
        digits = [.. Enumerable.Range(0, sheet.Rows / height * 10).Select(i =>
        {
            using var cell = new Mat(sheet, new Rect(i % 10 * width, i / 10 * height, width, height));
            return ((char)('0' + i % 10), Shape(cell, Find(cell).MaxBy(s => s.Height)));
        })];
    }

    /// <summary>The digit at this place, or null when it is not certain.</summary>
    public char? Read(Mat picture, Rect place)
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

    /// <summary>Every dark shape, from left to right.</summary>
    public static List<Rect> Find(Mat picture)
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
