using OpenCvSharp;
using PriceHelper.Core.Exchange;

namespace PriceHelper.Core.Stash;

/// <summary>One box of the Currency Exchange's list of items; Place is in pixels of the picture.</summary>
/// <param name="Name">Null when the name is not certain.</param>
/// <param name="Count">How many the player has; null when it is not certain.</param>
public sealed record OwnedItem(Rect Place, string? Name, int? Count);

/// <summary>
/// Reads the list the game opens under "I Have" on the Currency Exchange: on its page "Owned" it shows what the player has,
/// with the number of each in the corner. Only what is in view can be read.
/// </summary>
internal sealed class OwnedReader(string dataDirectory, IEnumerable<string> itemNames) : IDisposable
{
    // Measured on one window with boxes 287 x 53 px.
    private const double LowestShape = 5.2, HighestShape = 5.8;
    private const double SmallestBox = .02, LargestBox = .06; // of the picture's height
    private const int BoxHeight = 480; // each box is made this high before its number is read
    private const double DigitLow = .17, DigitHigh = .28, DigitTop = .16, DigitGap = .13, LineFoot = .19, Speck = .03;
    private const double MostTint = 2.5;
    private static readonly double[] Whites = [110, 120, 135, 150];

    private readonly ItemNameReader names = new(dataDirectory, itemNames);
    private readonly DigitShapes digits = new(Path.Combine(dataDirectory, "ui", "exchange-digits.png"));

    /// <param name="alsoKnown">Names that are not in the catalogue, such as those with a price.</param>
    /// <returns>Empty when no such list is open.</returns>
    public IReadOnlyList<OwnedItem> Read(Mat screen, IEnumerable<string> alsoKnown)
    {
        using var gray = new Mat();
        Cv2.CvtColor(screen, gray, ColorConversionCodes.BGR2GRAY);
        var boxes = Boxes(gray);
        if (boxes.Count == 0)
            return [];
        Cv2.BitwiseNot(gray, gray); // the text model knows dark letters on a light ground
        var reader = names.With(itemNames.Concat(alsoKnown));
        var places = boxes.Concat(Between(boxes)).ToArray();
        var found = new OwnedItem[places.Length];
        Parallel.For(0, places.Length, i => found[i] = new(places[i], reader.Read(gray, NamePart(places[i])), Count(screen, places[i])));
        // Where no box was seen there may be none.
        // The two boxes of an offer look the same but carry no number.
        return found.Any(f => f is { Name: not null, Count: not null }) ? [.. found.Where((f, i) => i < boxes.Count || f.Name is not null)] : [];
    }

    // The boxes stand in rows and columns. One whose rim was not clear is where a row and a column of others meet.
    private static IEnumerable<Rect> Between(List<Rect> boxes)
    {
        var size = boxes[0].Size;
        foreach (int y in Lines(boxes.Select(b => b.Y)))
            foreach (int x in Lines(boxes.Select(b => b.X)))
                if (new Rect(new Point(x, y), size) is var place && !boxes.Exists(b => b.IntersectsWith(place)))
                    yield return place;

        List<int> Lines(IEnumerable<int> edges)
        {
            var lines = new List<int>();
            foreach (int edge in edges.Order())
                if (lines.Count == 0 || edge - lines[^1] > size.Height / 4)
                    lines.Add(edge);
            return lines;
        }
    }

    private static Rect NamePart(Rect box)
    {
        int left = (int)Math.Round(box.Height * 1.06), edge = Math.Max(1, box.Height / 26);
        return new(box.X + left, box.Y, box.Width - left - edge, box.Height);
    }

    // A box is darker than the stone around it, but how dark differs from place to place, so many limits are tried.
    private static List<Rect> Boxes(Mat gray)
    {
        var limits = Enumerable.Range(0, 24).Select(i => 28 + 4 * i).ToArray();
        var found = new List<Rect>[limits.Length];
        Parallel.For(0, limits.Length, i =>
        {
            using var dark = new Mat();
            Cv2.Threshold(gray, dark, limits[i], 255, ThresholdTypes.BinaryInv);
            using var labels = new Mat();
            using var stats = new Mat();
            using var centers = new Mat();
            int count = Cv2.ConnectedComponentsWithStats(dark, labels, stats, centers, PixelConnectivity.Connectivity4);
            found[i] = [];
            for (int n = 1; n < count; n++)
            {
                var place = new Rect(stats.At<int>(n, 0), stats.At<int>(n, 1), stats.At<int>(n, 2), stats.At<int>(n, 3));
                double shape = (double)place.Width / place.Height;
                if (place.Height >= gray.Rows * SmallestBox && place.Height <= gray.Rows * LargestBox && shape is >= LowestShape and <= HighestShape && stats.At<int>(n, 4) > place.Width * place.Height * .55)
                    found[i].Add(place);
            }
        });
        var boxes = new List<Rect>();
        foreach (var place in found.SelectMany(f => f))
            if (!boxes.Exists(b => b.IntersectsWith(place)))
                boxes.Add(place);
        if (boxes.Count == 0)
            return boxes;
        // All boxes of the list are equally large.
        int usual = boxes.Select(b => b.Height).Order().ElementAt(boxes.Count / 2);
        return [.. boxes.Where(b => Math.Abs(b.Height - usual) <= Math.Max(2, usual / 15)).OrderBy(b => b.Y).ThenBy(b => b.X)];
    }

    // White with a black rim, over the item's picture, which can be as bright.
    private int? Count(Mat screen, Rect box)
    {
        int over = Math.Max(1, box.Height / 26);
        var corner = new Rect(box.X - over, box.Y, box.Height * 2, (int)(box.Height * .42)).Intersect(new Rect(0, 0, screen.Cols, screen.Rows));
        using var part = new Mat(screen, corner);
        using var large = new Mat();
        double grow = (double)BoxHeight / box.Height;
        Cv2.Resize(part, large, new Size(), grow, grow, InterpolationFlags.Cubic);
        var colours = Cv2.Split(large);
        using var white = new Mat();
        Cv2.Min(colours[0], colours[1], white);
        Cv2.Min(white, colours[2], white);
        using var tint = new Mat();
        Cv2.Max(colours[0], colours[1], tint);
        Cv2.Max(tint, colours[2], tint);
        Cv2.Subtract(tint, white, tint);
        foreach (var colour in colours)
            colour.Dispose();
        using var ink = new Mat();
        Cv2.BitwiseNot(white, ink);
        // A low limit keeps thin digits whole, a higher one parts them from a bright picture. With a digit lost in the
        // picture 11 would become 1, so the longest number counts.
        var text = Whites.Select(limit => Number(white, ink, tint, limit)).OfType<string>().MaxBy(number => number.Length);
        return int.TryParse(text, out int number) && number > 0 ? number : null;
    }

    private string? Number(Mat white, Mat ink, Mat tint, double limit)
    {
        using var bright = new Mat();
        Cv2.Threshold(white, bright, limit, 255, ThresholdTypes.Binary);
        using var labels = new Mat();
        using var stats = new Mat();
        using var centers = new Mat();
        int count = Cv2.ConnectedComponentsWithStats(bright, labels, stats, centers);
        // The numbers have no colour at all; even grey stone in the item's picture has a little.
        var shapes = Enumerable.Range(1, count - 1)
            .Select(i => new Rect(stats.At<int>(i, 0), stats.At<int>(i, 1), stats.At<int>(i, 2), stats.At<int>(i, 3)))
            .Where(r => r.Height > BoxHeight * Speck && r.Top < BoxHeight * LineFoot && Tint(r) <= MostTint)
            .OrderBy(r => r.X);
        var text = "";
        double end = 0;
        foreach (var shape in shapes)
        {
            if (shape.Left - end > BoxHeight * DigitGap)
                break;
            // A piece of a broken digit makes the whole number doubtful: 1234 must not become 1.
            bool whole = shape.Height >= BoxHeight * DigitLow && shape.Height <= BoxHeight * DigitHigh && shape.Top < BoxHeight * DigitTop && shape.Width < shape.Height * 1.2;
            if (!whole || digits.Read(ink, shape) is not { } digit)
                return null;
            text += digit;
            end = shape.Right;
        }
        return text.Length > 0 && !MoreWhite() ? text : null;

        // White without colour right after the last digit: one more digit, grown together with the picture.
        bool MoreWhite()
        {
            var next = new Rect((int)end + 4, (int)(BoxHeight * .1), (int)(BoxHeight * DigitGap), (int)(BoxHeight * .2)).Intersect(new Rect(0, 0, white.Cols, white.Rows));
            using var light = new Mat(white, next);
            using var colour = new Mat(tint, next);
            using var pure = new Mat();
            using var plain = new Mat();
            Cv2.Threshold(light, pure, 200, 255, ThresholdTypes.Binary);
            Cv2.Threshold(colour, plain, 2, 255, ThresholdTypes.BinaryInv);
            Cv2.BitwiseAnd(pure, plain, pure);
            return Cv2.CountNonZero(pure) > BoxHeight * BoxHeight * .0025;
        }

        double Tint(Rect place)
        {
            using var colour = new Mat(tint, place);
            using var part = new Mat(bright, place);
            return Cv2.Mean(colour, part).Val0;
        }
    }

    public void Dispose() => digits.Dispose();
}
