using System.Net;
using PriceHelper.Core.Prices;
using Xunit;

namespace PriceHelper.Tests;

public class PriceTests
{
    private const string Core = "\"core\":{\"rates\":{\"exalted\":400,\"chaos\":20},\"primary\":\"divine\"}";
    private const string Currency = "{" + Core + ",\"items\":[{\"id\":\"divine\",\"name\":\"Divine Orb\"},{\"id\":\"alch\",\"name\":\"Orb of Alchemy\"},{\"id\":\"x\",\"name\":\"No Trades\"}],"
        + "\"lines\":[{\"id\":\"divine\",\"primaryValue\":0.9998},{\"id\":\"alch\",\"primaryValue\":0.0025}]}";
    private const string Uniques = "{" + Core + ",\"lines\":["
        + "{\"name\":\"Doomgate\",\"baseType\":\"Tower Shield\",\"primaryValue\":2,\"listingCount\":40,\"corrupted\":false},"
        + "{\"name\":\"Doomgate\",\"baseType\":\"Runeforged Tower Shield\",\"primaryValue\":90,\"listingCount\":99,\"corrupted\":false},"
        + "{\"name\":\"Doomgate\",\"baseType\":\"Tower Shield\",\"primaryValue\":70,\"listingCount\":98,\"corrupted\":true},"
        + "{\"name\":\"Rare One\",\"baseType\":\"Belt\",\"primaryValue\":3,\"listingCount\":2}]}";

    private static PriceBook Book()
    {
        var book = new PriceBook();
        book.AddExchange(Currency);
        book.AddUniques(Uniques);
        return book;
    }

    [Theory]
    [InlineData("Orb of Alchemy", 1, "~1 ex")]
    [InlineData("Orb of Alchemy", 10, "~10 ex")]
    [InlineData("Divine Orb", 1, "1 div")]
    [InlineData("Doomgate", 1, "~2 div")]
    [InlineData("Rare One", 1, "few on sale")]
    [InlineData("No Trades", 1, "?")]
    [InlineData("Unknown Thing", 1, "?")]
    public void Shows_the_value_of_the_whole_stack(string name, int count, string label) =>
        Assert.Equal(label, Book().Label(name, count));

    // 20 chaos or 400 exalted for one divine
    [Theory]
    [InlineData("Orb of Alchemy", 1, "0.05 c", "0.05 c")]
    [InlineData("Orb of Alchemy", 50, "2.5 c", "2.5 c")]
    [InlineData("Doomgate", 1, "40 c", "800 ex · 40 c")]
    [InlineData("Rare One", 1, null, null)]
    [InlineData("Unknown Thing", 1, null, null)]
    public void Shows_chaos_beside_the_price(string name, int count, string? chaos, string? card)
    {
        var book = Book();
        Assert.Equal(chaos, book.ChaosLabel(name, count));
        Assert.Equal(card, book.Find(name) is { } price ? book.OtherText(price, count) : null);
        Assert.Equal("1 div = 400 ex = 20 c", book.Rate);
    }

    [Fact]
    public void Without_a_chaos_rate_only_exalted_is_shown()
    {
        var book = new PriceBook();
        book.AddExchange(Currency.Replace(",\"chaos\":20", ""));
        Assert.Equal(("~1 ex", null, "1 div = 400 ex"), (book.Label("Orb of Alchemy", 1), book.ChaosLabel("Orb of Alchemy", 1), book.Rate));
    }

    // One exalted is about 0.14 chaos, so cheap things need more places.
    [Theory]
    [InlineData(0.0018, "0.036 c")]
    [InlineData(0.0001, "<0.01 c")]
    public void Small_chaos_prices_keep_two_digits(double divine, string label) =>
        Assert.Equal(label, Book().ChaosText(new Price((decimal)divine, false), 1));

    // Volume is given as value: 5 div traded at 30 div each is not even one trade.
    [Theory]
    [InlineData(30, 5, "few trades")]
    [InlineData(30, 900, "~30 div")]
    [InlineData(0.0025, 15, "~1 ex")]
    [InlineData(0.0025, 0.739, "few trades")] // hundreds of pieces, but worth little together
    public void A_rarely_traded_item_has_no_price(double value, double volume, string label)
    {
        var book = new PriceBook();
        book.AddExchange(FormattableString.Invariant($"{{{Core},\"items\":[{{\"id\":\"o\",\"name\":\"Omen\"}}],\"lines\":[{{\"id\":\"o\",\"primaryValue\":{value},\"volumePrimaryValue\":{volume}}}]}}"));
        Assert.Equal(label, book.Label("Omen", 1));
    }

    [Fact]
    public void Keeps_the_week_and_the_trades_for_the_price_card()
    {
        var book = new PriceBook();
        book.AddExchange("{" + Core + ",\"items\":[{\"id\":\"o\",\"name\":\"Omen\"}],\"lines\":[{\"id\":\"o\",\"primaryValue\":0.5,\"volumePrimaryValue\":20,\"sparkline\":{\"data\":[0,null,-4.5,12]}}]}", "Ritual omens");
        var omen = Assert.Single(book.All);
        Assert.Equal(("Ritual omens", 40m, 12m), (omen.Category, omen.Price.Traded, omen.Price.Change));
        Assert.Equal([0m, -4.5m, 12m], omen.Price.Week!);
        Assert.Equal(("~200 ex", "10 c"), (book.Text(omen.Price, 1), book.OtherText(omen.Price, 1)));
    }

    private static PriceBook Week(double today, double volume, string changes)
    {
        var book = new PriceBook();
        book.AddExchange(FormattableString.Invariant($"{{\"core\":{{\"rates\":{{\"exalted\":100}},\"primary\":\"divine\"}},\"items\":[{{\"id\":\"o\",\"name\":\"Omen\"}}],\"lines\":[{{\"id\":\"o\",\"primaryValue\":{today},\"volumePrimaryValue\":{volume},\"sparkline\":{{\"data\":[{changes}]}}}}]}}"));
        return book;
    }

    [Theory]
    [InlineData(.1, 2, "0,0,900,900,0,0,0", "~10 ex")] // 10, up to 100, back to 10
    [InlineData(1, 2, "0,0,0,0,0,0,900", "~10 ex")] // the spike is today
    [InlineData(1, 900, "0,0,0,0,0,0,900", "~10 ex")] // also with many trades
    [InlineData(.13, 900, "0,0,0,0,0,0,30", "~13 ex")] // many trades and no spike: today counts
    [InlineData(.12, 2, "0,20,40,0,-10,10,20", "~11.5 ex")] // the middle of 9 and 14
    [InlineData(.02, 2, "0,0,0,0,0,0,-80", "~10 ex")] // a dip is no price either
    [InlineData(.1, 2, "0,300,-50,900,100,-80,0", "few trades")] // no usual price at all
    [InlineData(.1, 2, "0,0,0", "few trades")]
    [InlineData(.1, 2, "0,0,0,0,0,0,null", "few trades")] // the week does not end today
    [InlineData(.1, 2, "0,0,0,0,0,0,-100", "few trades")]
    public void Spikes_do_not_count(double today, double volume, string changes, string label) =>
        Assert.Equal(label, Week(today, volume, changes).Label("Omen", 1));

    // The real Hardcore week of 2026-12-30. The game paid 2 to 5 exalted that morning, 8 to 20 in the evening.
    [Fact]
    public void A_real_spike_of_a_rune_is_left_out()
    {
        decimal[] days = [7.93m, 15.01m, 8.31m, 8.27m, 7.97m, 9.48m, 24.58m];
        var usual = Usual.Of(days[^1], [.. days.Select(d => (d / days[0] - 1) * 100)])!;
        Assert.Equal((7.93m, 9.48m), (Math.Round(usual.Low, 2), Math.Round(usual.High, 2)));
    }

    [Fact]
    public void The_card_tells_the_usual_prices_of_the_week()
    {
        var card = PriceHelper.Core.Items.ItemCheck.Of(new("Stackable Currency", "Currency", "Omen", null, 2, false, ""), Week(.12, 2, "0,20,40,0,-10,10,20"));
        Assert.Equal("~23 ex", card.Price);
        Assert.Contains("Few trades, so this is the middle of the week: 9 ex to 14 ex, spikes left out", card.Notes);
    }

    // The real Hardcore answer behind a wrong looking price: poe.ninja 0.95 ex, the game's ratio 0.25 ex.
    [Fact]
    public void An_average_of_few_trades_is_not_shown_as_a_price()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":158.5},\"primary\":\"divine\"},\"items\":[{\"id\":\"t\",\"name\":\"Greater Orb of Transmutation\"}],\"lines\":[{\"id\":\"t\",\"primaryValue\":0.005977,\"volumePrimaryValue\":0.739,\"sparkline\":{\"data\":[89.23,159,244.8]}}]}");
        Assert.Equal("few trades", book.Label("Greater Orb of Transmutation", 1));
        var card = PriceHelper.Core.Items.ItemCheck.Of(new("Stackable Currency", "Currency", "Greater Orb of Transmutation", null, 3, false, ""), book);
        Assert.Null(card.Price);
        Assert.StartsWith("No sure price", card.Notes[0]);
    }

    [Fact]
    public void Every_category_has_a_name() =>
        Assert.Equal(NinjaSource.ExchangeTypes.Length + NinjaSource.UniqueTypes.Length, NinjaSource.CategoryNames.Length);

    [Fact]
    public void Items_have_small_pictures()
    {
        using var icons = new PriceHelper.Core.ItemIcons(Repo.Data);
        Assert.NotNull(icons.Find("Divine Orb"));
        Assert.NotNull(icons.Find("Doomgate"));
        Assert.Null(icons.Find("Unknown Thing"));
    }

    [Theory]
    [InlineData(null, "HC New League")] // Hardcore unless chosen otherwise
    [InlineData("New League", "New League")]
    [InlineData("HC Standard Gone", "HC New League")] // a finished league falls back
    public void Picks_the_saved_league_or_current_Hardcore(string? saved, string expected) =>
        Assert.Equal(expected, NinjaSource.PickLeague(["New League", "HC New League", "Standard", "Hardcore", "Early Access", "HC Early Access"], saved));

    [Theory]
    [InlineData("Standard,Hardcore", "Hardcore")]
    [InlineData("Early Access,Standard", "Early Access")]
    public void Between_leagues_a_permanent_one_is_used(string leagues, string expected) =>
        Assert.Equal(expected, NinjaSource.PickLeague(leagues.Split(','), null));

    [Fact]
    public void An_empty_category_is_not_an_error()
    {
        var book = new PriceBook();
        book.AddUniques("{\"lines\":[]}");
        Assert.Equal("?", book.Label("Doomgate", 1));
    }

    [Fact]
    public async Task An_unchanged_category_is_not_downloaded_again()
    {
        var server = new Server(Currency);
        var folder = Directory.CreateTempSubdirectory().FullName;
        var clock = new Clock();
        using (var source = new NinjaSource(folder, server, clock))
        {
            await source.GetAsync("/a", default);
            await source.GetAsync("/a", default); // still fresh: no request at all
            Assert.Equal(1, server.Requests);
            clock.Now += TimeSpan.FromHours(2);
            Assert.Equal(Currency, (await source.GetAsync("/a", default)).Body);
        }
        Assert.Equal((2, 1), (server.Requests, server.Unchanged));
    }

    [Fact]
    public async Task Old_prices_are_kept_with_their_age_when_the_site_is_down()
    {
        var server = new Server(Currency);
        var folder = Directory.CreateTempSubdirectory().FullName;
        var clock = new Clock();
        using var source = new NinjaSource(folder, server, clock);
        var first = await source.GetAsync("/a", default);
        clock.Now += TimeSpan.FromHours(5);
        server.Down = true;
        var later = await source.GetAsync("/a", default);
        Assert.Equal((first.Body, first.CheckedAt), (later.Body, later.CheckedAt));
    }

    [Fact]
    public async Task Saved_prices_are_given_before_the_site_is_asked()
    {
        var server = new Server(Currency);
        var clock = new Clock();
        using var source = new NinjaSource(Directory.CreateTempSubdirectory().FullName, server, clock);
        await source.LoadAsync("L", null, default);
        clock.Now += TimeSpan.FromDays(3);
        int before = server.Requests, asked = -1;
        await source.LoadAsync("L", early => { asked = server.Requests; Assert.Equal("~1 ex", early.Book.Label("Orb of Alchemy", 1)); }, default);
        Assert.Equal(before, asked);
    }

    [Fact]
    public async Task One_failing_category_does_not_lose_the_others()
    {
        var server = new Server(Currency) { Broken = "type=Ritual" };
        using var source = new NinjaSource(Directory.CreateTempSubdirectory().FullName, server, new Clock());
        var loaded = await source.LoadAsync("L", null, default);
        Assert.Equal((1, "~1 ex"), (loaded.Missing, loaded.Book.Label("Orb of Alchemy", 1)));
    }

    [Fact]
    public async Task A_page_that_is_not_price_data_is_refused()
    {
        using var source = new NinjaSource(Directory.CreateTempSubdirectory().FullName, new Server("<html>login</html>"), new Clock());
        await Assert.ThrowsAsync<IOException>(() => source.GetAsync("/a", default));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(50);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Server(string body) : HttpMessageHandler
    {
        public int Requests, Unchanged;
        public bool Down;
        public string? Broken;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Requests);
            if (Down || Broken is not null && request.RequestUri!.Query.Contains(Broken))
                throw new HttpRequestException("down");
            if (request.Headers.TryGetValues("If-None-Match", out var tags) && tags.Single() == "W/\"1\"")
            {
                Unchanged++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
            }
            var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            answer.Headers.TryAddWithoutValidation("ETag", "W/\"1\"");
            return Task.FromResult(answer);
        }
    }
}
