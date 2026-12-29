using OpenCvSharp;
using PriceHelper.Core.Ritual;
using Xunit;

namespace PriceHelper.Tests;

public class RitualTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const double Cell = 70.18;
    private static readonly Lazy<RitualReader> Reader = new(() => new RitualReader(Repo.Data));

    private static Mat Picture(string name) => Cv2.ImRead(Path.Combine(Repo.Fixtures, "ritual", name + ".png"));

    // The hardest slots: greyed out and under the controller's cursor, cut from real game pictures.
    // Naming them is not required yet, but a wrong name must never be shown as sure.
    [Theory]
    [Scales("dextral-annulment-dim", "Omen_of_Dextral_Annulment", 1, 1)]
    [Scales("sinistral-exaltation-selected", "Omen_of_Sinistral_Exaltation", 1, 1)]
    [Scales("lavianga-cursor", "Laviangas_Spirits", 1, 2)]
    [Scales("sacrosanctum-cursor", "Sacrosanctum", 2, 3)]
    public void A_greyed_out_reward_is_right_or_marked_unsure(string slot, string id, int columns, int rows, double scale)
    {
        double cell = Cell * scale;
        using var frame = new Mat((int)(cell * 10) + 2, (int)(cell * 12) + 2, MatType.CV_8UC3, Scalar.All(0));
        using var source = Picture(slot);
        int x = (int)Math.Round(2 * cell), y = (int)Math.Round(3 * cell);
        using (var place = new Mat(frame, new Rect(x, y, (int)Math.Round((2 + columns) * cell) - x, (int)Math.Round((3 + rows) * cell) - y)))
            Cv2.Resize(source, place, place.Size());

        var rewards = Reader.Value.Read(frame, new RitualGrid(0, 0, cell));

        Assert.NotEmpty(rewards);
        Assert.All(rewards, r => Assert.True(r.Unsure || r.Id == id, $"{r.Name} was shown as sure"));
    }

    [Fact]
    public void Omens_on_a_full_grid_are_told_apart()
    {
        using var grid = Picture("omen-grid");
        var rewards = Reader.Value.Read(grid, new RitualGrid(0, 0, 70)).ToDictionary(r => (r.Column, r.Row), r => r.Id);
        Assert.Equal("Omen_of_Chaotic_Rarity", rewards[(0, 1)]);
        Assert.Equal("Omen_of_Chaotic_Rarity", rewards[(0, 3)]);
        Assert.NotEqual("Omen_of_Chaotic_Rarity", rewards[(0, 5)]);
    }

    // A real Favours window, put where the game draws it on a 2560x1440 screen.
    [Fact]
    public void The_Favours_window_is_found_on_the_screen()
    {
        using var screen = FavoursScreen(out var expected);
        var found = Reader.Value.Locate(screen);
        Assert.NotNull(found);
        Assert.InRange(found.X, expected.X - 3, expected.X + 3);
        Assert.InRange(found.Y, expected.Y - 3, expected.Y + 3);
    }

    // What a person sees in that window. Its one-cell items carry another tool's price tags over
    // their lower half, so many may stay unsure, but no sure name may be wrong.
    private static readonly Dictionary<string, string> Window = new()
    {
        ["Omen of Sinistral Exaltation"] = "0,0 2,0 1,1 5,2 0,4 0,9 3,9",
        ["Omen of Chaotic Quantity"] = "1,0 0,2 1,3 2,7 2,8",
        ["Omen of Chaotic Rarity"] = "3,0 2,1 2,2 0,5 2,6",
        ["Omen of Chaotic Effectiveness"] = "0,1 0,7 3,7 3,8",
        ["Omen of Dextral Crystallisation"] = "3,1 3,2 2,5",
        ["Omen of Greater Exaltation"] = "7,0 1,2",
        ["Omen of Bartering"] = "1,9 6,9",
        ["Omen of Gambling"] = "5,3",
        ["Omen of Refreshment"] = "6,8",
        ["Dusk Vigil"] = "4,0", ["Dunkelhalt"] = "5,0", ["Doomgate"] = "6,2", ["The Everlasting Gaze"] = "3,4",
        ["Hysseg's Claw"] = "4,4", ["The Sentry"] = "4,6", ["Birthright Buckle"] = "6,6",
    };

    [Theory]
    [InlineData(1080)]
    [InlineData(1440)]
    [InlineData(2160)]
    public void A_whole_Favours_window_has_no_wrong_sure_name(int height)
    {
        using var reference = FavoursScreen(out _);
        using var screen = new Mat();
        Cv2.Resize(reference, screen, new Size(2560 * height / 1440, height), 0, 0, height < 1440 ? InterpolationFlags.Area : InterpolationFlags.Cubic);

        var grid = Reader.Value.Locate(screen);
        Assert.NotNull(grid);
        var rewards = Reader.Value.Read(screen, grid);
        var sure = rewards.Where(r => !r.Unsure).ToArray();
        output.WriteLine($"{height}: {sure.Length} of {rewards.Count} rewards sure");

        Assert.All(sure, r => Assert.Contains($"{r.Column},{r.Row}", Window.GetValueOrDefault(r.Name, "").Split(' ')));
        // The big items, where the tag covers only a small part, must all be named.
        foreach (var unique in new[] { "Dusk Vigil", "Dunkelhalt", "Doomgate", "Hysseg's Claw", "The Sentry", "Birthright Buckle" })
            Assert.Contains(sure, r => r.Name == unique);
    }

    [Fact]
    public void No_window_is_found_on_a_screen_without_one()
    {
        using var screen = new Mat(1440, 2560, MatType.CV_8UC3);
        Cv2.Randu(screen, Scalar.All(0), Scalar.All(255));
        Assert.Null(Reader.Value.Locate(screen));
    }

    internal static Mat FavoursScreen(out RitualGrid expected)
    {
        // The saved window is 900 px wide with cells of 59.4 px; its grid starts at (56, 172).
        const double saved = 59.4;
        using var window = Picture("favours-window-with-labels");
        using var sized = new Mat();
        Cv2.Resize(window, sized, new Size(), Cell / saved, Cell / saved, InterpolationFlags.Cubic);
        expected = new RitualGrid(700 + (int)Math.Round(56 * Cell / saved), 356, Cell);
        var screen = new Mat(1440, 2560, MatType.CV_8UC3, Scalar.All(0));
        using var place = new Mat(screen, new Rect(700, 356 - (int)Math.Round(172 * Cell / saved), sized.Width, sized.Height));
        sized.CopyTo(place);
        return screen;
    }
}

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ScalesAttribute(string slot, string id, int columns, int rows) : Xunit.Sdk.DataAttribute
{
    public override IEnumerable<object[]> GetData(System.Reflection.MethodInfo testMethod) =>
        new[] { .75, 1, 1.5, 2 }.Select(scale => new object[] { slot, id, columns, rows, scale });
}
