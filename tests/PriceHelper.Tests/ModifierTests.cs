using System.Text.Json.Nodes;
using PriceHelper.Core.Items;
using Xunit;

namespace PriceHelper.Tests;

public class ModifierTests
{
    private static readonly ModifierNames Names = new(Path.Combine(Repo.Root, "data"));

    // The long form of the text, Ctrl+Alt+C in the game.
    private const string Crossbow = """
        Item Class: Crossbows
        Rarity: Rare
        Dragon Core
        Siege Crossbow
        --------
        Physical Damage: 414-1,043 (augmented)
        --------
        Item Level: 82
        --------
        36% increased Physical Damage (rune)
        --------
        { Implicit Modifier }
        Grenade Skills Fire an additional Projectile
        --------
        { Prefix Modifier "Merciless" (Tier: 1) — Damage, Physical, Attack }
        173(170-179)% increased Physical Damage
        { Prefix Modifier "Dictator's" (Tier: 1) — Damage, Physical, Attack }
        78(75-79)% increased Physical Damage
        +175(175-200) to Accuracy Rating
        { Prefix Modifier "Flaring" (Tier: 1) — Damage, Physical, Attack }
        Adds 54(37-55) to 94(63-94) Physical Damage (desecrated)
        { Suffix Modifier "of Infamy" — Attack, Speed }
        25(23-25)% increased Attack Speed (fractured)
        { Suffix Modifier "of the Sniper" (Tier: 1) }
        +7 to Level of all Projectile Skills
        { Suffix Modifier "of Bursting" (Tier: 1) — Attack }
        Loads 2 additional bolts
        --------
        Fractured Item
        """;

    // The short form, Ctrl+C.
    private const string Ring = """
        Item Class: Rings
        Rarity: Rare
        Rune Loop
        Prismatic Ring
        --------
        Requires: Level 45
        --------
        Item Level: 79
        --------
        +8% to all Elemental Resistances (implicit)
        --------
        +143 to Evasion Rating
        +12 to Strength
        8% increased Mana Regeneration Rate
        5% increased Light Radius
        +15% to Cold Resistance (fractured)
        A line nobody knows
        --------
        Corrupted
        """;

    private static CopiedItem Item(string text) => CopiedItem.Parse(text.ReplaceLineEndings("\r\n"))!;

    private static SimilarSearch Search(string text) => SimilarSearch.For(Item(text), Names)!;

    private static JsonNode Query(SimilarSearch search)
    {
        var page = search.Page("HC New League");
        Assert.StartsWith("https://www.pathofexile.com/trade2/search/poe2/HC%20New%20League?q=", page.AbsoluteUri);
        return JsonNode.Parse(Uri.UnescapeDataString(page.Query[3..]))!;
    }

    [Fact]
    public void The_long_text_tells_prefixes_from_suffixes()
    {
        var read = Names.Read(Item(Crossbow));
        Assert.Equal(
        [
            ("251% increased Physical Damage", "Prefix", 251), // the trade site adds both up as well
            ("+175 to Accuracy Rating", "Prefix", 175),
            ("Adds 54 to 94 Physical Damage", "Prefix", 74),
            ("25% increased Attack Speed", "Suffix", 25),
            ("+7 to Level of all Projectile Skills", "Suffix", 7),
            ("Loads 2 additional bolts", "Suffix", 2),
        ], read.Select(m => (m.Text, m.Side, m.Value ?? 0)));
        Assert.All(read, m => Assert.NotEmpty(m.Ids));
    }

    [Fact]
    public void The_short_text_gives_the_same_modifiers_without_sides()
    {
        var read = Names.Read(Item(Ring));
        Assert.Equal(["+143 to Evasion Rating", "+12 to Strength", "8% increased Mana Regeneration Rate", "5% increased Light Radius", "+15% to Cold Resistance", "A line nobody knows"], read.Select(m => m.Text));
        Assert.All(read, m => Assert.Null(m.Side));
        Assert.Empty(read[^1].Ids);
        Assert.Contains("fractured.stat_4220027924", read[4].Ids);
        Assert.Contains("explicit.stat_4220027924", read[4].Ids);
    }

    [Theory]
    [InlineData("20% reduced Attribute Requirements", -20.0)]
    [InlineData("1.5% of Damage taken Recouped as Life", 1.5)]
    [InlineData("Players are periodically Cursed with Elemental Weakness — Unscalable Value", null)]
    public void Odd_wordings_are_known(string line, double? value)
    {
        var read = Assert.Single(Names.Read(Item($"Item Class: Rings\nRarity: Magic\nX\n--------\nItem Level: 5\n--------\n{{ Suffix Modifier \"of X\" (Tier: 1) }}\n{line}\n")));
        Assert.NotEmpty(read.Ids);
        Assert.Equal(value, read.Value);
    }

    [Fact]
    public void Every_wording_in_the_list_is_found_again()
    {
        var lost = Names.Wordings.Where(w => Names.Read(Item($"Item Class: Rings\nRarity: Rare\nA\nB\n--------\nItem Level: 5\n--------\n{{ Prefix Modifier \"X\" }}\n{w.Replace("#", "12")}\n")) is not [{ Ids.Count: > 0 }]);
        Assert.True(!lost.Any(), string.Join("\n", lost));
    }

    [Theory]
    [InlineData("Item Class: Rings\nRarity: Rare\nVolatile Ring\n--------\nItem Level: 69\n--------\nUnidentified")]
    [InlineData("Item Class: Amulets\nRarity: Unique\nAstramentis\nStellar Amulet\n--------\nItem Level: 81\n--------\n+90 to all Attributes")]
    [InlineData("Item Class: Stackable Currency\nRarity: Currency\nExalted Orb\n--------\nStack Size: 1/20")]
    public void Nothing_to_compare_gives_no_search(string text) => Assert.Null(SimilarSearch.For(Item(text), Names));

    [Fact]
    public void A_new_search_ticks_what_counts_and_is_a_little_loose()
    {
        var search = Search(Ring);
        Assert.Equal([true, true, true, false, true, false], search.Rows.Select(r => r.Ticked)); // light radius sells nothing
        Assert.Equal(["at least 129", "at least 11", "at least 7", "at least 5", "at least 14"], search.Rows.Take(5).Select(r => r.Limit));
        Assert.Equal(1, search.MayMiss);
    }

    [Fact]
    public void The_page_asks_for_the_ticked_ones_in_that_kind_of_gear()
    {
        var search = Search(Ring);
        search.MayMiss = 0;
        search.Rows[1].Ticked = false;
        search.Rows[2].Ticked = false;
        var query = Query(search)["query"]!;
        Assert.Equal("accessory.ring", (string?)query["filters"]!["type_filters"]!["filters"]!["category"]!["option"]);
        Assert.Equal("nonunique", (string?)query["filters"]!["type_filters"]!["filters"]!["rarity"]!["option"]);
        Assert.Equal("available", (string?)query["status"]!["option"]);
        Assert.Null(query["type"]);
        // One group per modifier: the trade site knows some under several numbers, and any of them will do.
        Assert.Equal(2, query["stats"]!.AsArray().Count);
        Assert.All(query["stats"]!.AsArray(), g => Assert.Equal((1, "count"), ((int)g!["value"]!["min"]!, (string)g["type"]!)));
        Assert.All(query["stats"]![0]!["filters"]!.AsArray(), f => Assert.Equal(129, (double)f!["value"]!["min"]!));
    }

    [Fact]
    public void Some_may_be_missing()
    {
        var search = Search(Ring);
        var group = Assert.Single(Query(search)["query"]!["stats"]!.AsArray())!;
        Assert.Equal(("count", 3), ((string)group["type"]!, (int)group["value"]!["min"]!)); // 4 ticked, 1 may miss
    }

    [Fact]
    public void Values_can_be_loosened_together_and_one_by_one()
    {
        var search = Search(Ring);
        search.Loosen(20);
        Assert.Equal("at least 114", search.Rows[0].Limit);
        search.Rows[0].Step(-1);
        Assert.Equal("at least 107", search.Rows[0].Limit);
        search.Loosen(0);
        Assert.Equal("at least 143", search.Rows[0].Limit);
        search.Loosen(100);
        Assert.Equal("any value", search.Rows[0].Limit);
        search.MayMiss = 0;
        Assert.Null(Query(search)["query"]!["stats"]![0]!["filters"]![0]!["value"]);
    }

    [Fact]
    public void Less_is_better_turns_the_limit_around()
    {
        var search = Search("Item Class: Belts\nRarity: Magic\nX\n--------\nItem Level: 5\n--------\n20% reduced Attribute Requirements\n30% reduced Flask Charges used\n40 to maximum Life");
        search.Rows[0].Ticked = true;
        search.MayMiss = 0;
        var stats = Query(search)["query"]!["stats"]!;
        Assert.Equal("at least 18", search.Rows[0].Limit);
        Assert.Equal(-18, (double)stats[0]!["filters"]![0]!["value"]!["max"]!);
        Assert.Equal(27, (double)stats[1]!["filters"]![0]!["value"]!["min"]!); // the site counts "reduced" upwards here
    }

    [Fact]
    public void Weapons_and_armour_know_their_place_on_the_site() =>
        Assert.All("Amulets,Belts,Rings,Body Armours,Boots,Gloves,Helmets,Shields,Bucklers,Foci,Quivers,Bows,Crossbows,Wands,Sceptres,Staves,Quarterstaves,Spears,One Hand Maces,Two Hand Maces,Talismans,Jewels,Life Flasks,Mana Flasks,Charms,Waystones".Split(','),
            c => Assert.NotNull(SimilarSearch.Category(c)));
}
