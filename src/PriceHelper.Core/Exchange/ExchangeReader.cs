using OpenCvSharp;

namespace PriceHelper.Core.Exchange;

/// <summary>What the Currency Exchange window offers: Want pieces of one item for Have pieces of the other.</summary>
/// <param name="Twice">The ratio of the order below it said the same, so it was read right.</param>
/// <param name="Want">The first number of the market ratio as written, such as "1" or "1,250".</param>
public sealed record ExchangeOffer(string WantItem, string HaveItem, string Want, string Have, bool Twice = false);

/// <summary>Reads both item names and the market ratio from one picture of the Currency Exchange window.</summary>
public sealed class ExchangeReader : IDisposable
{
    // All places are measured from the corner of the "Market Ratio" sign, on the window as it is 1041 px wide.
    private const double WindowWidth = 1041, MinimumAnchorScore = .72;
    private const int CoarseHeight = 720;
    private static readonly Rect Ratio = new(-57, 29, 246, 26), OrderRatio = new(-3, 84, 130, 26), WantName = new(-360, 74, 230, 54), HaveName = new(307, 74, 213, 54);

    private readonly Mat anchor;
    private readonly ItemNameReader names;
    private readonly RatioReader ratio;
    private readonly string[] itemNames;

    public ExchangeReader(string dataDirectory, IEnumerable<string> itemNames)
    {
        var file = Path.Combine(dataDirectory, "ui", "exchange-market-ratio.png");
        anchor = Cv2.ImRead(file, ImreadModes.Grayscale);
        if (anchor.Empty())
            throw new FileNotFoundException("Missing picture.", file);
        this.itemNames = [.. itemNames];
        names = new ItemNameReader(dataDirectory, this.itemNames);
        ratio = new RatioReader(Path.Combine(dataDirectory, "ui", "exchange-digits.png"));
    }

    /// <param name="alsoKnown">Names that are not in the catalogue, such as those with a price.</param>
    /// <summary>Null when the window is not open or any part of it is not read with certainty.</summary>
    public ExchangeOffer? Read(Mat screen, IEnumerable<string> alsoKnown)
    {
        using var gray = new Mat();
        Cv2.CvtColor(screen, gray, ColorConversionCodes.BGR2GRAY);
        if (Locate(gray) is not { } at)
            return null;
        var known = names.With(itemNames.Concat(alsoKnown));
        // The text model knows dark letters on a light ground.
        Cv2.BitwiseNot(gray, gray);
        return Name(known, gray, at, WantName) is { } want && Name(known, gray, at, HaveName) is { } have && ReadRatio(gray, at, Ratio) is { } market
            ? new(want, have, market.First, market.Second, ReadRatio(gray, at, OrderRatio) == market)
            : null;
    }

    private sealed record Place(double X, double Y, double Scale);

    // The window can stand anywhere and its size on other screens is not known, so sizes are tried on a small picture first.
    private Place? Locate(Mat gray)
    {
        double shrink = (double)CoarseHeight / gray.Rows;
        using var small = new Mat();
        Cv2.Resize(gray, small, new Size(), shrink, shrink, InterpolationFlags.Area);
        var scales = Enumerable.Range(0, 27).Select(i => .48 * Math.Pow(1.03, i) * CoarseHeight / WindowWidth).ToArray();
        var found = new (double Score, Place Place)[scales.Length];
        Parallel.For(0, scales.Length, i => found[i] = Match(small, new Rect(0, 0, small.Cols, small.Rows), scales[i]));
        var coarse = found.MaxBy(f => f.Score);
        if (coarse.Score < MinimumAnchorScore - .22)
            return null;

        double scale = coarse.Place.Scale / shrink;
        int room = (int)Math.Ceiling(8 / shrink);
        var near = new Rect((int)(coarse.Place.X / shrink) - room, (int)(coarse.Place.Y / shrink) - room, (int)(anchor.Cols * scale) + 2 * room, (int)(anchor.Rows * scale) + 2 * room)
            .Intersect(new Rect(0, 0, gray.Cols, gray.Rows));
        var fine = Enumerable.Range(-8, 17).Select(i => Match(gray, near, scale * (1 + i * .004))).MaxBy(f => f.Score);
        return fine.Score >= MinimumAnchorScore ? fine.Place : null;
    }

    private (double Score, Place Place) Match(Mat picture, Rect area, double scale)
    {
        using var sign = new Mat();
        Cv2.Resize(anchor, sign, new Size(), scale, scale, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
        if (sign.Rows > area.Height || sign.Cols > area.Width)
            return (0, new(0, 0, scale));
        using var part = new Mat(picture, area);
        using var scores = new Mat();
        Cv2.MatchTemplate(part, sign, scores, TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(scores, out _, out double score, out _, out var at);
        return (score, new(area.X + at.X, area.Y + at.Y, scale));
    }

    private static Rect? On(Mat picture, Place at, Rect part)
    {
        var area = new Rect((int)Math.Round(at.X + part.X * at.Scale), (int)Math.Round(at.Y + part.Y * at.Scale), (int)Math.Round(part.Width * at.Scale), (int)Math.Round(part.Height * at.Scale));
        return area.Intersect(new Rect(0, 0, picture.Cols, picture.Rows)) == area ? area : null;
    }

    private static string? Name(ItemNameReader names, Mat picture, Place at, Rect box) => On(picture, at, box) is { } area ? names.Read(picture, area) : null;

    private (string First, string Second)? ReadRatio(Mat picture, Place at, Rect part)
    {
        if (On(picture, at, part) is not { } area)
            return null;
        using var line = new Mat(picture, area);
        return ratio.Read(line);
    }

    public void Dispose()
    {
        anchor.Dispose();
        ratio.Dispose();
    }
}
