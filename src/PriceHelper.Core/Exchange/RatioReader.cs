using OpenCvSharp;

namespace PriceHelper.Core.Exchange;

/// <summary>
/// Reads the line of the market ratio, such as "1 : 12.5", shape by shape. The text model for the names knows few digits
/// and no points, and a lost point would be a price ten times too high.
/// </summary>
internal sealed class RatioReader : IDisposable
{
    private const int LineHeight = 104;
    private readonly DigitShapes digits;

    public RatioReader(string digitsFile) => digits = new(digitsFile);

    /// <param name="line">Dark letters on a light ground.</param>
    /// <returns>Null when any part of it is not certain.</returns>
    public (string First, string Second)? Read(Mat line)
    {
        using var large = new Mat();
        double grow = (double)LineHeight / line.Rows;
        Cv2.Resize(line, large, new Size(), grow, grow, InterpolationFlags.Cubic);
        var shapes = DigitShapes.Find(large);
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
                char? read = mark ? Mark(part, before) : digits.Read(large, part);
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

    public void Dispose() => digits.Dispose();
}
