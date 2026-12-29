using OpenCvSharp;

namespace PriceHelper.Core.Ritual;

/// <summary>Where the reward grid lies on the picture; 12 by 10 cells.</summary>
public sealed record RitualGrid(int X, int Y, double Cell);

/// <param name="Unsure">The app must show "?" instead of a price.</param>
public sealed record RitualReward(int Column, int Row, int Columns, int Rows, string Id, string Name, double Score, bool Unsure);

/// <summary>Finds the Favours window on one picture of the screen and names the rewards by their icons.</summary>
public sealed class RitualReader : IDisposable
{
    // Measured by poe2pricer on a picture 1440 px high: the grid's top edge with mouse and with
    // controller, and where the tribute bar's frame lies from the grid's corner.
    private const int ReferenceHeight = 1440, SearchRadius = 16;
    private const double ReferenceCell = 70.18, MinimumAnchorScore = .70;
    private static readonly (int Top, int Dx, int Dy)[] Layouts = [(356, 30, 705), (411, 31, 706)];

    private readonly Recognizer recognizer;
    private readonly Mat anchor;

    public RitualReader(string dataDirectory)
    {
        recognizer = new Recognizer(Path.Combine(dataDirectory, "catalog"));
        var file = Path.Combine(dataDirectory, "ui", "favours-tribute-bar.png");
        anchor = Cv2.ImRead(file, ImreadModes.Grayscale);
        if (anchor.Empty())
            throw new FileNotFoundException("Missing picture.", file);
    }

    /// <summary>Remakes the file of shrunk item pictures after the catalogue changed.</summary>
    public static void Pack(string dataDirectory) => Recognizer.Pack(Path.Combine(dataDirectory, "catalog"));

    /// <summary>The grid on a picture of the whole game, or null when the window is not open.</summary>
    public RitualGrid? Locate(Mat screen)
    {
        double scale = screen.Rows / (double)ReferenceHeight;
        using var gray = new Mat();
        Cv2.CvtColor(screen, gray, ColorConversionCodes.BGR2GRAY);
        if (screen.Rows != ReferenceHeight)
            Cv2.Resize(gray, gray, new Size((int)Math.Round(screen.Cols / scale), ReferenceHeight), 0, 0, scale > 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);

        RitualGrid? best = null;
        double bestScore = MinimumAnchorScore;
        foreach (var (top, dx, dy) in Layouts)
        {
            var band = new Rect(0, top + dy - SearchRadius, gray.Cols, anchor.Rows + 2 * SearchRadius).Intersect(new Rect(0, 0, gray.Cols, gray.Rows));
            if (band.Height < anchor.Rows || band.Width < anchor.Cols)
                continue;
            using var part = new Mat(gray, band);
            using var scores = new Mat();
            Cv2.MatchTemplate(part, anchor, scores, TemplateMatchModes.CCoeffNormed);
            Cv2.MinMaxLoc(scores, out _, out double score, out _, out var at);
            if (score < bestScore)
                continue;
            bestScore = score;
            best = new((int)Math.Round((at.X - dx) * scale), (int)Math.Round((band.Y + at.Y - dy) * scale), ReferenceCell * scale);
        }
        return best;
    }

    public IReadOnlyList<RitualReward> Read(Mat picture, RitualGrid grid)
    {
        var bounds = new Box(grid.X, grid.Y, (int)Math.Round(grid.Cell * 12), (int)Math.Round(grid.Cell * 10));
        return recognizer.Recognize(picture, new FavoursGrid(bounds, grid.Cell)).Items
            .Select(i => new RitualReward(i.Column, i.Row, i.Columns, i.Rows, i.CatalogId, i.Name, i.Score, i.Uncertain))
            .ToArray();
    }

    public void Dispose() => anchor.Dispose();
}
