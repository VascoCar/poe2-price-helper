using OpenCvSharp;
using PriceHelper.Core;
using PriceHelper.Core.Exchange;
using PriceHelper.Core.Prices;
using Xunit;

namespace PriceHelper.Tests;

public class ExchangeTests
{
    private const string Orb = "Greater Orb of Transmutation", Exalted = "Exalted Orb";
    private static readonly Lazy<ScreenReader> Reader = new(() => new ScreenReader(Repo.Data));
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(56);

    private static PriceBook Book()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":158.5},\"primary\":\"divine\"},\"items\":[{\"id\":\"t\",\"name\":\"Greater Orb of Transmutation\"},{\"id\":\"exalted\",\"name\":\"Exalted Orb\"},{\"id\":\"divine\",\"name\":\"Divine Orb\"},{\"id\":\"m\",\"name\":\"Mirror of Kalandra\"}],"
            + "\"lines\":[{\"id\":\"t\",\"primaryValue\":0.005977,\"volumePrimaryValue\":0.739},{\"id\":\"exalted\",\"primaryValue\":0.006309},{\"id\":\"divine\",\"primaryValue\":1},{\"id\":\"m\",\"primaryValue\":1100}]}");
        return book;
    }

    // Windows drawn by tools/draw-exchange.py, put on screens of other sizes and in other places.
    [Theory]
    [InlineData("sell-1-4", Exalted, Orb, "1", "4")]
    [InlineData("buy-1-1", Orb, Exalted, "1", "1")]
    [InlineData("sell-1-12.5", Exalted, Orb, "1", "12.5")]
    [InlineData("sell-158.5-1", Exalted, "Divine Orb", "158.5", "1")]
    [InlineData("sell-1,250-1", Exalted, "Mirror of Kalandra", "1,250", "1")]
    [InlineData("sell-1-37.69", Exalted, Orb, "1", "37.69")]
    [InlineData("buy-2.48-1", Orb, Exalted, "2.48", "1")]
    [InlineData("sell-13,570-1", Exalted, "Mirror of Kalandra", "13,570", "1")]
    [InlineData("sell-10-869", Exalted, Orb, "10", "869")]
    public void Reads_the_offer_on_any_screen(string file, string want, string have, string first, string second)
    {
        using var window = Cv2.ImRead(Path.Combine(Repo.Fixtures, "exchange", file + ".png"));
        foreach (var (width, height, scale, x, y) in new[] { (2560, 1440, 1.0, 200, 150), (1920, 1080, 1.0, 5, 60), (1920, 1080, .75, 90, 110), (3840, 2160, 1.5, 300, 200), (3440, 1440, 1.0, 900, 100) })
        {
            using var sized = new Mat();
            Cv2.Resize(window, sized, new Size(), scale, scale, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
            using var screen = new Mat(height, width, MatType.CV_8UC3, new Scalar(20, 24, 30));
            using (var place = new Mat(screen, new Rect(x, y, sized.Cols, sized.Rows)))
                sized.CopyTo(place);
            Assert.True(new ExchangeOffer(want, have, first, second, true) == Reader.Value.ReadExchange(screen), $"{width}x{height} at {scale}: {Reader.Value.ReadExchange(screen)}");
        }
    }

    [Theory]
    [InlineData("ritual-1080")]
    [InlineData("expedition-1080")]
    public void Other_windows_are_not_an_offer(string file)
    {
        using var screen = Cv2.ImRead(Path.Combine(Repo.Fixtures, "screens", file + ".png"));
        Assert.Null(Reader.Value.ReadExchange(screen));
    }

    [Theory]
    [InlineData(Exalted, Orb, "1", "4", true, "0.25 ex")] // what the player saw: four for one exalted
    [InlineData(Orb, Exalted, "1", "1", false, "few trades")] // buying says nothing about selling
    [InlineData("Divine Orb", "Mirror of Kalandra", "1.250", "1", true, "1250 div")] // a point that parts thousands
    public void The_sell_price_seen_in_the_game_goes_first(string want, string have, string first, string second, bool selling, string label)
    {
        var book = Book();
        var seen = SeenPrices.From(new(want, have, first, second), book, "L", Now)!;
        Assert.Equal(selling, seen.Selling);
        book.Use([seen]);
        Assert.Equal(label, book.Label(seen.Item, 1));
        Assert.Equal(!selling, book.Find(seen.Item)!.BuyDivine is not null);
    }

    [Theory]
    [InlineData(Exalted, Orb, "1", "400")] // far from every known price: misread
    [InlineData(Orb, "Mirror of Kalandra", "1", "1")] // no money on either side
    [InlineData(Exalted, "Divine Orb", "158.5", "1")]
    public void Doubtful_offers_are_left_out(string want, string have, string first, string second) =>
        Assert.Null(SeenPrices.From(new(want, have, first, second), Book(), "L", Now));

    // An average of a few trades can be far off itself: 15 exalted for what the game buys for one.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void A_ratio_read_twice_goes_before_an_average_of_few_trades(bool twice, int used)
    {
        var book = Book();
        Assert.True(book.Average(Orb)!.Thin);
        Assert.Equal(used, SeenPrices.From(new(Exalted, Orb, "1", "15", twice), book, "L", Now) is null ? 0 : 1);
    }

    [Fact]
    public void Seen_prices_are_kept_for_an_hour_and_per_league()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "seen.json");
        new SeenPrices(file).Add(new("L", Orb, true, .25m, Exalted, Now));
        var again = new SeenPrices(file);
        Assert.Single(again.Of("L", Now.AddMinutes(55)));
        Assert.Empty(again.Of("L", Now.AddMinutes(65)));
        Assert.Empty(again.Of("Other", Now));
    }

    [Theory]
    [InlineData("1.250", new[] { 1250.0, 1.25 })]
    [InlineData("22.72", new[] { 22.72 })]
    [InlineData("1,250.5", new[] { 1250.5 })]
    [InlineData("1,250,000", new[] { 1250000.0 })]
    [InlineData("0.125", new[] { .125 })]
    public void Knows_what_a_number_can_mean(string text, double[] meanings) =>
        Assert.Equal(meanings, RatioText.Meanings(text).Select(m => (double)m));
}
