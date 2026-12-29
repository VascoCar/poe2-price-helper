using System.Text.RegularExpressions;
using OpenCvSharp;
using PriceHelper.Core.Expedition;
using Xunit;

namespace PriceHelper.Tests;

/// <summary>Reads saved Runeshape Combinations panels and compares every row with what a person wrote down.</summary>
public class ExpeditionPanelTests
{
    private static readonly Lazy<ExpeditionReader> Reader = new(() => new ExpeditionReader(Repo.Data));

    private static readonly Lazy<HashSet<string>> KnownNames = new(() =>
        System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Repo.Data, "expedition", "combinations.json")))!["combinations"]!
            .AsArray().Select(c => c!["output"]!.GetValue<string>()).ToHashSet());

    public static TheoryData<string> Panels()
    {
        var root = Path.Combine(Repo.Fixtures, "expedition", "panels");
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.png", SearchOption.AllDirectories).Order())
            data.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
        return data;
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public void Every_reward_has_the_right_name_and_count(string panel)
    {
        var truth = File.ReadLines(Path.Combine(Repo.Fixtures, "expedition", "truth", panel + ".txt"))
            .Select(l => Regex.Match(l, "^qty=(\\d+) name=\"(.*)\""))
            .Where(m => m.Success)
            .Select(m => $"{m.Groups[1].Value}x {m.Groups[2].Value}")
            .ToArray();
        using var picture = Cv2.ImRead(Path.Combine(Repo.Fixtures, "expedition", "panels", panel));

        var rewards = Reader.Value.Read(picture);
        var read = rewards.Select(r => $"{r.Quantity}x {r.Name ?? r.ReadName}").ToArray();

        Assert.NotEmpty(truth);
        Assert.Equal(truth, read);
        // Rewards that are not one priced item ("Random Currency", skills) are read but stay "?".
        Assert.All(rewards.Where(r => r.Name is null), r => Assert.DoesNotContain(r.ReadName, KnownNames.Value));
    }

    [Fact]
    public void A_picture_without_a_list_gives_no_known_reward()
    {
        using var ritual = Cv2.ImRead(Path.Combine(Repo.Fixtures, "ritual", "favours-window-with-labels.png"));
        Assert.DoesNotContain(Reader.Value.Read(ritual), r => r.Name is not null);
    }
}
