using System.Text.Json;
using OpenCvSharp;

namespace PriceHelper.Core.Expedition;

/// <summary>Reads the reward names and counts from one picture of the "Runeshape Combinations" list.</summary>
public sealed class ExpeditionReader
{
    // Below this the text is noise, such as a row cut off by the edge of the list.
    private const float MinimumConfidence = 80;

    private readonly LineReader reader;
    private readonly NameMatcher names;

    public ExpeditionReader(string dataDirectory)
    {
        var folder = Path.Combine(dataDirectory, "expedition");
        reader = new LineReader(Path.Combine(folder, "text_model.bin"));
        using var combinations = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "combinations.json")));
        names = new NameMatcher(combinations.RootElement.GetProperty("combinations").EnumerateArray().Select(c => c.GetProperty("output").GetString()!));
    }

    public IReadOnlyList<RewardLine> Read(Mat panel)
    {
        using var gray = new Mat();
        Cv2.CvtColor(panel, gray, ColorConversionCodes.BGR2GRAY);
        var area = PanelPicture.Find(gray);
        using var cut = new Mat(gray, area);
        var (ready, scale) = PanelPicture.Prepare(cut);
        using (ready)
        {
            var rows = RowFinder.Find(ready);
            var starts = TextStart.Find(ready, rows);
            var found = new RewardLine?[rows.Count];
            Parallel.For(0, rows.Count, i =>
            {
                using var text = new Mat(ready, new Rect(starts[i], rows[i].Y, ready.Cols - starts[i], rows[i].Height));
                var (line, confidence) = reader.Read(text);
                // Every reward has at least two words ("1x Fracture", "Unique Belt"); one word is torn paper read as letters.
                if (!line.Contains(' ') || confidence < MinimumConfidence)
                    return;
                var (quantity, name) = RewardText.Parse(line);
                found[i] = new(quantity, name, names.Find(name), confidence, area.Y + (int)Math.Round(rows[i].Top / scale), area.Y + (int)Math.Round(rows[i].Bottom / scale));
            });
            return found.OfType<RewardLine>().ToArray();
        }
    }
}
