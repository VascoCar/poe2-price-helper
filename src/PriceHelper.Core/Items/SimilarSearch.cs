using System.Globalization;
using System.Text.Json;

namespace PriceHelper.Core.Items;

/// <summary>A search for items like this one on the official trade site. The player chooses what counts; the app only makes the link.</summary>
public sealed class SimilarSearch
{
    // Hardly anybody pays for these, and asking for them hides items that are just as good.
    private static readonly string[] Worthless = ["Light Radius", "Attribute Requirements"];

    private static readonly Dictionary<string, string> Categories = new()
    {
        ["Amulets"] = "accessory.amulet", ["Belts"] = "accessory.belt", ["Rings"] = "accessory.ring",
        ["Body Armours"] = "armour.chest", ["Boots"] = "armour.boots", ["Gloves"] = "armour.gloves", ["Helmets"] = "armour.helmet",
        ["Shields"] = "armour.shield", ["Tower Shields"] = "armour.towershield", ["Targes"] = "armour.targe", ["Crest Shields"] = "armour.crestshield",
        ["Bucklers"] = "armour.buckler", ["Foci"] = "armour.focus", ["Quivers"] = "armour.quiver",
        ["Bows"] = "weapon.bow", ["Crossbows"] = "weapon.crossbow", ["Wands"] = "weapon.wand", ["Sceptres"] = "weapon.sceptre", ["Staves"] = "weapon.staff",
        ["Quarterstaves"] = "weapon.warstaff", ["Spears"] = "weapon.spear", ["Flails"] = "weapon.flail", ["Claws"] = "weapon.claw", ["Daggers"] = "weapon.dagger",
        ["One Hand Maces"] = "weapon.onemace", ["Two Hand Maces"] = "weapon.twomace", ["One Hand Swords"] = "weapon.onesword", ["Two Hand Swords"] = "weapon.twosword",
        ["One Hand Axes"] = "weapon.oneaxe", ["Two Hand Axes"] = "weapon.twoaxe", ["Talismans"] = "weapon.talisman",
        ["Jewels"] = "jewel", ["Life Flasks"] = "flask", ["Mana Flasks"] = "flask", ["Charms"] = "flask.charm", ["Waystones"] = "map.waystone",
    };

    private readonly CopiedItem item;

    private SimilarSearch(CopiedItem item, IEnumerable<Modifier> modifiers)
    {
        this.item = item;
        Rows = [.. modifiers.Select(m => new SimilarRow(m, m.Ids.Count > 0 && !Worthless.Any(m.Text.Contains)))];
        MayMiss = Rows.Count(r => r.Ticked) >= 4 ? 1 : 0;
        Loosen(10);
    }

    /// <summary>Null when the item has nothing to compare, such as currency, uniques and unidentified gear.</summary>
    public static SimilarSearch? For(CopiedItem item, ModifierNames names)
    {
        if (item.Rarity is not ("Rare" or "Magic") || item.Class == "Tablet")
            return null; // rare tablets have an average price
        var modifiers = names.Read(item);
        return modifiers.Any(m => m.Ids.Count > 0) ? new(item, modifiers) : null;
    }

    public IReadOnlyList<SimilarRow> Rows { get; }

    /// <summary>How many of the ticked ones an item may lack.</summary>
    public int MayMiss { get; set; }

    /// <summary>How far below its own values, in percent; from 100 on any value will do.</summary>
    public int Looseness { get; private set; }

    public void Loosen(int percent)
    {
        Looseness = percent;
        foreach (var row in Rows)
            row.Loosen(percent);
    }

    internal static string? Category(string itemClass) => Categories.GetValueOrDefault(itemClass);

    public Uri Page(string league)
    {
        var ticked = Rows.Where(r => r.Ticked && r.Modifier.Ids.Count > 0).ToArray();
        // The site knows some modifiers under several numbers, so each group says "one of these".
        object[] stats = MayMiss > 0 && ticked.Length > MayMiss
            ? [Group(ticked.Length - MayMiss, ticked)]
            : [.. ticked.Select(r => Group(1, [r]))];
        var kinds = new Dictionary<string, object> { ["rarity"] = new { option = "nonunique" } };
        if (Category(item.Class) is { } category)
            kinds["category"] = new { option = category };
        var query = new Dictionary<string, object> { ["status"] = new { option = "available" }, ["stats"] = stats, ["filters"] = new { type_filters = new { filters = kinds } } };
        if (Category(item.Class) is null && item.Base is not null)
            query["type"] = item.Base;
        return ItemCheck.TradePage(league, query);
    }

    private static object Group(int atLeast, IEnumerable<SimilarRow> rows) =>
        new { type = "count", value = new { min = atLeast }, filters = rows.SelectMany(r => r.Modifier.Ids.Select(id => r.Filter(id))).ToArray() };
}

/// <summary>One modifier in the search: whether it counts, and from which value on.</summary>
public sealed class SimilarRow(Modifier modifier, bool ticked)
{
    private double? limit;

    public Modifier Modifier { get; } = modifier;

    public bool Ticked { get; set; } = ticked;

    public bool HasLimit => Modifier.Value is not null && Modifier.Better != 0;

    // "20% reduced" is held as -20 and good when low, so its shown number still goes up with quality.
    private double Sign => Modifier.Value < 0 ? -1 : 1;

    /// <summary>The limit in words, or null when the modifier has no number to compare.</summary>
    public string? Limit => !HasLimit ? null : limit is not { } at ? "any value" : (Sign == Modifier.Better ? "at least " : "at most ") + (at * Sign).ToString("0.##", CultureInfo.InvariantCulture);

    public void Loosen(int percent) =>
        limit = !HasLimit || percent >= 100 ? null : Tidy(Modifier.Value!.Value - Modifier.Better * Math.Abs(Modifier.Value.Value) * percent / 100);

    /// <summary>Moves the shown number by about a twentieth.</summary>
    public void Step(int direction)
    {
        if (!HasLimit)
            return;
        double own = Math.Abs(Modifier.Value!.Value), step = own >= 10 || Whole(own) ? Math.Max(1, Math.Round(own / 20)) : .1;
        double shown = limit is { } at ? at * Sign + direction * step : direction > 0 ? step : 0;
        limit = shown <= 0 ? null : Math.Round(shown, 2) * Sign;
    }

    // As exact as the item's own number; small whole numbers stay whole: +3 loosened a little is still +3.
    private double Tidy(double value) => Math.Round(value, Math.Abs(Modifier.Value!.Value) >= 10 || Whole(Modifier.Value.Value) ? 0 : 1, MidpointRounding.AwayFromZero);

    private static bool Whole(double value) => value == Math.Floor(value);

    internal object Filter(string id)
    {
        if (Modifier.Value is { } own && Modifier.Better == 0)
            return new { id, value = new { min = own, max = own } };
        if (limit is not { } at)
            return new { id };
        double asked = Modifier.Inverted ? -at : at;
        return (Modifier.Better > 0) != Modifier.Inverted ? new { id, value = new { min = asked } } : new { id, value = new { max = asked } };
    }
}
