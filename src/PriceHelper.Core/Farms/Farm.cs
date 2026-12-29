namespace PriceHelper.Core.Farms;

/// <summary>A way to make currency: what to watch for, and how to walk the map for it. Written for patch 1.0; the player chooses the farm, nothing is read from the game.</summary>
/// <param name="Sells">What brings the money.</param>
public sealed record Farm(string Name, string Sells, IReadOnlyList<string> Tips)
{
    /// <summary>For every map with open ground.</summary>
    public static readonly IReadOnlyList<string> OpenMap =
    [
        "Decide before you enter: kill the boss and leave, or clear most of the map. Doing half of each is slowest.",
        "Boss run: take the widest path away from the entrance. Narrow gaps are mostly side branches.",
        "Full clear: go up along one side and come back down the other, so you never cross the middle twice.",
        "Touch each checkpoint you pass and jump back to it instead of walking.",
    ];

    // Facts from guides for 1.0: gamertagmythras.com (how each mechanic works) and conquestcapped.com (what sells); the walking advice follows from them.
    public static readonly IReadOnlyList<Farm> All =
    [
        new("Maps only", "Raw currency, runes, gems and good bases",
        [
            "Aim for rare monsters first, they drop the most.",
        ]),
        new("Ritual", "Omens and uniques; Heads of the King",
        [
            "Fight inside the altar's circle: only monsters that die there come back for Tribute.",
            "Bring packs from nearby to the altar before you start it.",
            "The locusts point to the next altar. Visit all of them before you leave.",
            "Keep some Tribute after your last reroll, so that you can defer something good.",
            "Press the reward key with the Favours window open to see all prices.",
        ]),
        new("Expedition", "Remnant rewards, currency chests, logbooks",
        [
            "Clear the ground around the site first, then plan the explosives.",
            "A Remnant changes only what is dug up after its own blast, so reach the good Remnants first.",
            "Press the reward key with the reward list open to see all prices.",
        ]),
        new("Abyss", "Omens such as Omen of Light, bones, Kulemak's Invitation",
        [
            "Kill the weakened monsters beside the pit; that is what closes the cracks.",
            "Stay when the last crack closes: the big wave comes then, and its last rare often drops the omen.",
            "Follow one Abyss to its end before you go on.",
        ]),
        new("Breach", "Catalysts, Wombgifts, Breach rings and belts",
        [
            "Kills make the timer longer, so run to the next pack instead of stopping to loot.",
            "At 100% the Breach stays open and stronger monsters come out of the middle. Be back there by then.",
            "Open ground is best: monsters reach you from all sides.",
        ]),
        new("Delirium", "Liquid Emotions, Simulacrum Splinters",
        [
            "Clear nothing before the mirror; the fog makes every kill worth more.",
            "Stay inside the fog as it moves, or it ends. It leads towards the boss.",
            "Loot quickly and keep going. The boss is always fully delirious, so be ready.",
        ]),
        new("Bosses", "Crisis Fragments, Sevira's Signets, Breachlord Sacs, boss uniques",
        [
            "Go straight to the boss and leave after the kill. Stop only for what is on the way.",
            "On the Atlas, use cheap waystones to travel and keep the good ones for boss maps.",
        ]),
        new("Vaal Temple", "Temple currency from Atziri, Architect's Orbs",
        [
            "Kill the monsters that the Vaal Beacons mark; they give the crystals.",
            "You can hold 60 crystals. Spend them at the temple before you are full.",
            "In the temple, build the path to Atziri first.",
        ]),
        new("Trials", "Soul cores, relics and trial rewards",
        [
            "Count the price of the entry item as the cost of a run.",
        ]),
    ];
}
