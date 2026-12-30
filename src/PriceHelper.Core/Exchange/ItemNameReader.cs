using OpenCvSharp;
using PriceHelper.Core.Expedition;

namespace PriceHelper.Core.Exchange;

/// <summary>Reads the name in one of the Currency Exchange's boxes. All its windows write names in the same way.</summary>
internal sealed class ItemNameReader(LineReader reader, NameMatcher names)
{
    private const float MinimumConfidence = 85;

    public ItemNameReader(string dataDirectory, IEnumerable<string> itemNames)
        : this(new LineReader(Path.Combine(dataDirectory, "expedition", "text_model.bin")), new NameMatcher(itemNames)) { }

    /// <summary>The same reader for another list of names.</summary>
    public ItemNameReader With(IEnumerable<string> itemNames) => new(reader, new NameMatcher(itemNames));

    /// <param name="picture">Dark letters on a light ground, as the text model knows them.</param>
    /// <param name="box">Room for exactly two lines.</param>
    public string? Read(Mat picture, Rect box)
    {
        // A long name takes two lines, a short one stands in the middle.
        int line = box.Height / 2;
        var one = Line(new Rect(box.X, box.Y + (box.Height - line) / 2, box.Width, line));
        var two = Line(new Rect(box.X, box.Y, box.Width, line)) is { } upper && Line(new Rect(box.X, box.Y + line, box.Width, line)) is { } lower ? upper + " " + lower : null;
        var (single, wrapped) = (one is null ? null : names.Find(one), two is null ? null : names.Find(two));
        return single is not null && wrapped is not null && single != wrapped ? null : single ?? wrapped;

        string? Line(Rect area)
        {
            using var part = new Mat(picture, area);
            var (text, confidence) = reader.Read(part);
            return confidence >= MinimumConfidence ? text : null;
        }
    }
}
