using OpenCvSharp;
using PriceHelper.Core;
using PriceHelper.Core.Prices;
using Xunit;

namespace PriceHelper.Tests;

/// <summary>Saved windows put where the game draws them on a full screen, at several screen sizes.</summary>
public class ScreenReaderTests
{
    private static readonly Lazy<ScreenReader> Reader = new(() => new ScreenReader(Repo.Data));

    private static PriceBook Prices(params (string Name, double Divine)[] items)
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":400,\"chaos\":20},\"primary\":\"divine\"},\"items\":["
            + string.Join(',', items.Select((x, i) => $"{{\"id\":\"i{i}\",\"name\":{System.Text.Json.JsonSerializer.Serialize(x.Name)}}}")) + "],\"lines\":["
            + string.Join(',', items.Select((x, i) => FormattableString.Invariant($"{{\"id\":\"i{i}\",\"primaryValue\":{x.Divine}}}"))) + "]}");
        return book;
    }

    [Theory]
    [InlineData("1920/test02.png", 1080)]
    [InlineData("2560/test00.png", 1440)]
    [InlineData("3840/test00.png", 2160)]
    public void Expedition_labels_stand_beside_their_rows(string panel, int height)
    {
        double scale = height / 1440.0;
        using var picture = Cv2.ImRead(Path.Combine(Repo.Fixtures, "expedition", "panels", panel));
        using var screen = new Mat(height, 2560 * height / 1440, MatType.CV_8UC3, new Scalar(25, 30, 35));
        int left = (int)(67 * scale), top = (int)(180 * scale);
        using (var place = new Mat(screen, new Rect(left, top, picture.Cols, picture.Rows)))
            picture.CopyTo(place);
        var names = File.ReadLines(Path.Combine(Repo.Fixtures, "expedition", "truth", panel + ".txt")).Skip(1).ToArray();

        var labels = Reader.Value.Read(screen, Prices(("Runic Alloy", .1), ("Mystic Alloy", .2)));

        Assert.Equal(names.Length, labels.Count);
        Assert.All(labels, l => Assert.InRange(l.X, 776 * scale, 830 * scale)); // the game's window ends at 776
        Assert.All(labels, l => Assert.InRange(l.Y, top, top + picture.Rows));
        Assert.Equal(labels.OrderBy(l => l.Y), labels);
    }

    [Fact]
    public void The_most_valuable_reward_is_marked_counting_the_stack()
    {
        using var picture = Cv2.ImRead(Path.Combine(Repo.Fixtures, "expedition", "panels", "2560", "test00.png"));
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3, new Scalar(25, 30, 35));
        using (var place = new Mat(screen, new Rect(67, 180, picture.Cols, picture.Rows)))
            picture.CopyTo(place);

        var labels = Reader.Value.Read(screen, Prices(("Runic Alloy", .15), ("Mystic Alloy", .2))); // the list has 2x Runic Alloy

        Assert.Equal("~120 ex", Assert.Single(labels, l => l.Best).Text);
        Assert.Contains(labels, l => l is { Text: "~80 ex", Chaos: not null });
        Assert.Contains(labels, l => l.Text == "no trades");
    }

    // What the player met in the game: the average of a few trades said 17.8 ex and was marked, it sold for 2 ex.
    [Fact]
    public void A_reward_with_few_trades_is_never_the_best()
    {
        using var picture = Cv2.ImRead(Path.Combine(Repo.Fixtures, "expedition", "panels", "2560", "test00.png"));
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3, new Scalar(25, 30, 35));
        using (var place = new Mat(screen, new Rect(67, 180, picture.Cols, picture.Rows)))
            picture.CopyTo(place);
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":400,\"chaos\":20},\"primary\":\"divine\"},\"items\":[{\"id\":\"r\",\"name\":\"Runic Alloy\"},{\"id\":\"m\",\"name\":\"Mystic Alloy\"},{\"id\":\"e\",\"name\":\"Exalted Orb\"}],"
            + "\"lines\":[{\"id\":\"r\",\"primaryValue\":0.01,\"volumePrimaryValue\":50},{\"id\":\"m\",\"primaryValue\":9,\"volumePrimaryValue\":9},{\"id\":\"e\",\"primaryValue\":0.0025,\"volumePrimaryValue\":300}]}");

        var labels = Reader.Value.Read(screen, book);
        Assert.Equal("~8 ex", Assert.Single(labels, l => l.Best).Text);
        Assert.Contains(labels, l => l is { Text: "few trades", Priced: false, Chaos: null });

        // Seen in the game, it counts at once, and here too.
        book.Use([new("L", "Mystic Alloy", true, 12, "Exalted Orb", DateTimeOffset.UnixEpoch)]);
        Assert.Contains(Reader.Value.Read(screen, book), l => l is { Text: "12 ex", Best: true });
    }

    [Fact]
    public void Ritual_labels_stand_on_their_items_and_unsure_ones_show_a_question_mark()
    {
        using var screen = RitualTests.FavoursScreen(out var grid);
        var labels = Reader.Value.Read(screen, Prices(("Omen of Bartering", .5)));
        Assert.All(labels, l => Assert.InRange(l.X, grid.X, grid.X + 12 * grid.Cell));
        Assert.All(labels, l => Assert.InRange(l.Y, grid.Y, grid.Y + 10 * grid.Cell));
        Assert.Contains(labels, l => l.Text == "~200 ex" && l.Best);
        Assert.Contains(labels, l => l.Text == "?" && !l.Best);
    }

    [Fact]
    public void A_screen_without_either_window_gives_no_labels()
    {
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3);
        Cv2.Randu(screen, Scalar.All(0), Scalar.All(255));
        Assert.Empty(Reader.Value.Read(screen, Prices(("Omen of Bartering", .5))));
    }

    // Loose on purpose, for slow test machines: it catches minutes or many seconds, not milliseconds.
    [Fact]
    public void Starting_and_reading_stay_quick()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var reader = new ScreenReader(Repo.Data);
        reader.WarmUp();
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 10);
        using var screen = Cv2.ImRead(Path.Combine(Repo.Fixtures, "screens", "ritual-1080.png"));
        watch.Restart();
        reader.Read(screen, new PriceBook());
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 3);
    }
}
