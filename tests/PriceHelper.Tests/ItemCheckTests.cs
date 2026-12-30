using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;
using Xunit;

namespace PriceHelper.Tests;

public class ItemCheckTests
{
    private const string Core = "\"core\":{\"rates\":{\"exalted\":100},\"primary\":\"divine\"}";

    private static PriceBook Book()
    {
        var book = new PriceBook();
        book.AddExchange("{" + Core + ",\"items\":[{\"id\":\"ex\",\"name\":\"Exalted Orb\"},{\"id\":\"g\",\"name\":\"Uncut Spirit Gem (Level 16)\"},{\"id\":\"x\",\"name\":\"Vortex Loop\"}],"
            + "\"lines\":[{\"id\":\"ex\",\"primaryValue\":0.01},{\"id\":\"g\",\"primaryValue\":0.5},{\"id\":\"x\",\"primaryValue\":9}]}");
        book.AddUniques("{" + Core + ",\"lines\":["
            + Line("Astramentis", "Stellar Amulet", 40, 50, false) + "," + Line("Astramentis", "Stellar Amulet", 60, 50, true) + ","
            + Line("Cheap One", "Stellar Amulet", 0.02, 50, false) + "," + Line("Grim", "Hunting Spear", 1, 2, false) + ","
            + Line("Ritual Tablet", "Ritual Tablet", 0.3, 80, false, "Normal") + "," + Line("Ritual Tablet", "Ritual Tablet", 0.2, 900, false, "Rare") + "]}");
        return book;

        static string Line(string name, string type, double value, int listings, bool corrupted, string? variant = null) => FormattableString.Invariant(
            $"{{\"name\":\"{name}\",\"baseType\":\"{type}\",\"primaryValue\":{value},\"listingCount\":{listings},\"corrupted\":{(corrupted ? "true" : "false")}{(variant is null ? "" : $",\"variant\":\"{variant}\"")}}}");
    }

    private static string Text(string type, string rarity, string names, string rest = "") => $"Item Class: {type}\r\nRarity: {rarity}\r\n{names.Replace("|", "\r\n")}\r\n--------\r\n{rest}\r\n";

    [Theory]
    [InlineData("Stackable Currency", "Currency", "Exalted Orb", "Stack Size: 17/20", "17 ex")]
    [InlineData("Stackable Currency", "Currency", "Exalted Orb", "Stack Size: 1,250/20", "12.5 div")]
    [InlineData("Uncut Spirit Gems", "Currency", "Uncut Spirit Gem (Level 16)", "", "~50 ex")]
    [InlineData("Amulets", "Unique", "Astramentis|Stellar Amulet", "", "~40 div")]
    [InlineData("Amulets", "Unique", "Astramentis|Stellar Amulet", "--------\r\nCorrupted", "~60 div")]
    [InlineData("Spears", "Unique", "Grim|Hunting Spear", "", null)] // too few on sale
    [InlineData("Tablet", "Rare", "Voidtouched Invocation|Ritual Tablet", "", "~20 ex")]
    [InlineData("Tablet", "Normal", "Ritual Tablet", "", "~30 ex")]
    [InlineData("Rings", "Rare", "Vortex Loop|Sapphire Ring", "", null)] // a rare that shares a priced name
    [InlineData("Stackable Currency", "Currency", "Unheard Of", "", null)]
    public void Prices_what_was_copied(string type, string rarity, string names, string rest, string? price) =>
        Assert.Equal(price, ItemCheck.Of(CopiedItem.Parse(Text(type, rarity, names, rest))!, Book()).Price);

    [Fact]
    public void An_unidentified_unique_lists_what_it_can_be()
    {
        var check = ItemCheck.Of(CopiedItem.Parse(Text("Amulets", "Unique", "Superior Stellar Amulet", "Unidentified"))!, Book());
        Assert.Null(check.Price);
        Assert.Equal(["It can be:", "Astramentis: ~40 div", "Cheap One: ~2 ex"], check.Notes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a chat line\nor two\nor three")]
    [InlineData("Item Class: Rings\nRarity: Rare\n--------")]
    public void Other_text_is_not_an_item(string? text) => Assert.Null(CopiedItem.Parse(text));

    [Theory]
    [InlineData("Rings", "Rare", "Vortex Loop|Sapphire Ring", "\"type\":\"Sapphire Ring\"")]
    [InlineData("Amulets", "Unique", "Astramentis|Stellar Amulet", "\"name\":\"Astramentis\"")]
    [InlineData("Spears", "Magic", "Sharp Hunting Spear of Haste", "\"type\":\"Hunting Spear\"")]
    public void The_trade_page_opens_on_that_item(string type, string rarity, string names, string part)
    {
        var page = ItemCheck.TradePage(CopiedItem.Parse(Text(type, rarity, names)), "HC New League", Book());
        Assert.StartsWith("https://www.pathofexile.com/trade2/search/poe2/HC%20New%20League?q=", page.AbsoluteUri);
        Assert.Contains(part, Uri.UnescapeDataString(page.Query));
    }

    [Fact]
    public void Search_finds_all_words_in_any_order() =>
        Assert.Equal(["Uncut Spirit Gem (Level 16)"], Book().Search("gem uncut", 5).Select(f => f.Name));
}
