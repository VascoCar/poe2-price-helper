namespace PriceHelper.Core.Expedition;

/// <summary>One reward row of the "Runeshape Combinations" list.</summary>
/// <param name="ReadName">The name as the reader saw it.</param>
/// <param name="Name">The known item it was matched to, or null when unsure: the app then shows "?".</param>
public sealed record RewardLine(int Quantity, string ReadName, string? Name, float Confidence, int Top, int Bottom);
