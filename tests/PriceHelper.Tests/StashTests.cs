using OpenCvSharp;
using PriceHelper.Core;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Stash;
using Xunit;

namespace PriceHelper.Tests;

public class StashTests
{
    private static readonly Lazy<ScreenReader> Reader = new(() => new ScreenReader(Repo.Data));
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(56);

    // In no catalogue of ours: its name comes with its price.
    private const string New = "Warding Rune of Courage";

    private static PriceBook Book()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":100,\"chaos\":10},\"primary\":\"divine\"},\"items\":[{\"id\":\"w\",\"name\":\"" + New + "\"},{\"id\":\"m\",\"name\":\"Greater Mind Rune\"},{\"id\":\"r\",\"name\":\"Robust Rune\"}],"
            + "\"lines\":[{\"id\":\"w\",\"primaryValue\":0.2},{\"id\":\"m\",\"primaryValue\":0.05},{\"id\":\"r\",\"primaryValue\":0.01}]}");
        return book;
    }

    private static OwnedItem Has(string? name, int? count) => new(new Rect(0, 0, 287, 53), name, count);

    // A window drawn by tools/draw-exchange.py, put on screens of other sizes and in other places.
    [Theory]
    [InlineData(2560, 1440, 1.0, 400, 300)]
    [InlineData(1920, 1080, .75, 90, 110)]
    [InlineData(3840, 2160, 1.5, 300, 200)]
    [InlineData(3440, 1440, 1.0, 1100, 90)]
    public void Reads_names_and_numbers_on_any_screen(int width, int height, double scale, int x, int y)
    {
        using var window = Cv2.ImRead(Path.Combine(Repo.Fixtures, "exchange", "owned.png"));
        using var sized = new Mat();
        Cv2.Resize(window, sized, new Size(), scale, scale, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
        using var screen = new Mat(height, width, MatType.CV_8UC3, new Scalar(20, 24, 30));
        using (var place = new Mat(screen, new Rect(x, y, sized.Cols, sized.Rows)))
            sized.CopyTo(place);

        var read = Reader.Value.ReadOwned(screen, Book());

        Assert.Equal(
            [("Exalted Orb", 97), ("Greater Inspiration Rune", 250), ("Greater Mind Rune", 11), ("Greater Robust Rune", 5), ("Lesser Glacial Rune", 3),
                ("Omen of the Liege", 2), ("Omen of the Sovereign", 68), ("Orb of Transmutation", 1234), ("Robust Rune", 4), (New, 1)],
            read.Select(r => (r.Name!, r.Count!.Value)).OrderBy(r => r.Item1, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("screens/ritual-1080.png")]
    [InlineData("screens/expedition-1080.png")]
    public void Other_windows_are_not_the_list(string file)
    {
        using var screen = Cv2.ImRead(Path.Combine(Repo.Fixtures, file));
        Assert.Empty(Reader.Value.ReadOwned(screen, Book()));
    }

    [Theory]
    [InlineData("sell-1-4")]
    [InlineData("sell-1,250-1")]
    public void The_offer_itself_is_not_the_list(string file)
    {
        using var window = Cv2.ImRead(Path.Combine(Repo.Fixtures, "exchange", file + ".png"));
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3, new Scalar(20, 24, 30));
        using (var place = new Mat(screen, new Rect(200, 150, window.Cols, window.Rows)))
            window.CopyTo(place);
        Assert.Empty(Reader.Value.ReadOwned(screen, Book()));
    }

    [Fact]
    public void Labels_show_the_value_of_the_stack()
    {
        var labels = ScreenReader.Labels([Has("Greater Mind Rune", 11), Has(New, 1), Has("Robust Rune", null), Has(null, 3)], Book());
        Assert.Equal(["55 ex", "20 ex", "?", "?"], labels.Select(l => l.Text.TrimStart('~')));
        Assert.Equal([true, false, false, false], labels.Select(l => l.Best));
    }

    [Fact]
    public void The_most_valuable_stack_comes_first_and_nothing_counts_twice()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "stash.json");
        var stash = new StashList(file);
        stash.Take("L", [Has(New, 2), Has("Greater Mind Rune", 11), Has("Omen of the Liege", 9), Has("Robust Rune", null)], Now);
        stash.Take("L", [Has(New, 1), Has("Greater Mind Rune", 11)], Now);

        var lines = new StashList(file).Of("L", Book());

        Assert.Equal([("Greater Mind Rune", 11), (New, 1), ("Omen of the Liege", 9)], lines.Select(l => (l.Item.Name, l.Item.Count)));
        Assert.Equal(.75m, lines.Sum(l => l.Divine));
        Assert.Null(lines[2].Price);
        Assert.Empty(stash.Of("Other", Book()));
        stash.Remove("L", New);
        Assert.Equal(2, stash.Of("L", Book()).Count);
        stash.Clear("L");
        Assert.Empty(new StashList(file).Of("L", Book()));
    }
}
