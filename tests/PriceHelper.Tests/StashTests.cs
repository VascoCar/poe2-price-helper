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
            [("Exalted Orb", 97), ("Greater Inspiration Rune", 250), ("Greater Mind Rune", 11), ("Greater Orb of Transmutation", 40), ("Greater Robust Rune", 5), ("Lesser Glacial Rune", 3),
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

    // The two boxes of an offer look like the list's, but without numbers. They must not hide the offer.
    [Fact]
    public void Boxes_without_numbers_are_not_the_list()
    {
        using var window = Cv2.ImRead(Path.Combine(Repo.Fixtures, "exchange", "owned.png"));
        for (int i = 0; i < 12; i++)
            Cv2.Rectangle(window, new Rect(21 + 297 * (i % 3), 51 + 63 * (i / 3), 50, 22), new Scalar(16, 17, 18), -1);
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3, new Scalar(20, 24, 30));
        using (var place = new Mat(screen, new Rect(400, 300, window.Cols, window.Rows)))
            window.CopyTo(place);
        Assert.Empty(Reader.Value.ReadOwned(screen, Book()));
    }

    // Many mind runes traded, few robust runes. One warding rune sold for 30 exalted in the game.
    private static PriceBook Checked()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":100,\"chaos\":10},\"primary\":\"divine\"},\"items\":[{\"id\":\"w\",\"name\":\"" + New + "\"},{\"id\":\"m\",\"name\":\"Greater Mind Rune\"},{\"id\":\"r\",\"name\":\"Robust Rune\"},{\"id\":\"e\",\"name\":\"Exalted Orb\"}],"
            + "\"lines\":[{\"id\":\"w\",\"primaryValue\":0.2,\"volumePrimaryValue\":0.4},{\"id\":\"m\",\"primaryValue\":0.05,\"volumePrimaryValue\":50},{\"id\":\"r\",\"primaryValue\":0.5,\"volumePrimaryValue\":0.5},{\"id\":\"e\",\"primaryValue\":0.01,\"volumePrimaryValue\":300}]}");
        book.Use([new("L", New, true, 30, "Exalted Orb", Now)]);
        return book;
    }

    [Fact]
    public void Labels_give_a_price_only_where_it_can_be_trusted()
    {
        var labels = ScreenReader.Labels([Has("Greater Mind Rune", 11), Has(New, 2), Has("Robust Rune", 4), Has("Greater Mind Rune", null), Has(null, 3)], Checked());
        Assert.Equal(["~55 ex", "60 ex", "few trades", "?", "?"], labels.Select(l => l.Text));
        Assert.Equal([false, true, false, false, false], labels.Select(l => l.Best));
    }

    // Of the real rewards of 2026-12-30: four Robust Runes sold in a day, 361 Greater ones.
    [Fact]
    public void What_hardly_anyone_buys_is_not_marked_as_the_best()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":100},\"primary\":\"divine\"},\"items\":[{\"id\":\"r\",\"name\":\"Robust Rune\"},{\"id\":\"g\",\"name\":\"Greater Robust Rune\"}],"
            + "\"lines\":[{\"id\":\"r\",\"primaryValue\":0.1,\"volumePrimaryValue\":0.1,\"sparkline\":{\"data\":[0,0,0,0,0]}},{\"id\":\"g\",\"primaryValue\":0.08,\"volumePrimaryValue\":2,\"sparkline\":{\"data\":[0,0,0,0,0]}}]}");
        var labels = ScreenReader.Labels([Has("Robust Rune", 1), Has("Greater Robust Rune", 1)], book);
        Assert.Equal([("~10 ex", false), ("~8 ex", true)], labels.Select(l => (l.Text, l.Best)));
    }

    [Fact]
    public void What_is_worth_most_comes_first_and_nothing_counts_twice()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "stash.json");
        var stash = new StashList(file);
        stash.Take("L", [Has(New, 2), Has("Greater Mind Rune", 11), Has("Omen of the Liege", 9), Has("Robust Rune", 4), Has("Exalted Orb", 900), Has("Mind Rune", null)], Now);
        stash.Take("L", [Has(New, 1), Has("Greater Mind Rune", 11)], Now);

        var lines = new StashList(file).Of("L", Checked());

        Assert.Equal(
            [("Greater Mind Rune", 11, Trust.Estimate), (New, 1, Trust.Confirmed), ("Robust Rune", 4, Trust.Unchecked), ("Omen of the Liege", 9, Trust.Unchecked), ("Exalted Orb", 900, Trust.Money)],
            lines.Select(l => (l.Item.Name, l.Item.Count, l.Trust)));
        Assert.Equal(.3m, lines[1].Divine);
        Assert.Empty(stash.Of("Other", Checked()));
        stash.Remove("L", New);
        Assert.Equal(4, stash.Of("L", Checked()).Count);
        stash.Clear("L");
        Assert.Empty(new StashList(file).Of("L", Checked()));
    }
}
