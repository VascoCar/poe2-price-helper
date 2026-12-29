namespace PriceHelper.Core.Ritual;

// Measured by poe2pricer and Dev-Jahn; see THIRD_PARTY_NOTICES.md.
internal static class RecognitionTuning
{
    // Unsure below this score or this lead over the runner-up. Measured: every right match
    // scores at least .51 with a lead of at least .06; a greyed-out omen whose variants
    // differ in hue only can come out with no lead at all.
    public const double MinimumScore = .45;
    public const double MinimumMargin = .03;

    // A multi-cell item only with this score and lead. Measured: a real multi-cell unique
    // scores about .70 with a lead of .30; small items that happen to form a rectangle, or
    // tooltip edges, score about .50 with almost no lead.
    public const double MinimumMultiCellScore = .60;
    public const double MinimumMultiCellMargin = .10;

    // Learned prototypes (recognition-model.json) count only from this score and, against a
    // second learned item, with this lead; below the score a learned reference is ignored.
    // Dev-Jahn.
    public const double LearnedMinimumScore = .82;
    public const double LearnedMinimumLead = .04;

    // Score = gray correlation × GrayWeight + edge correlation × EdgeWeight − colour penalty.
    // Dev-Jahn.
    public const double GrayWeight = .70;
    public const double EdgeWeight = .30;

    // Colour penalty: only for coloured items (mean saturation above PenaltySaturation over
    // more than PenaltyMinimumPixels compared pixels), weight PenaltyWeight; pixels darker
    // than DarkSum (sum of B+G+R) or with a colour share below NoColour count as colourless.
    // Dev-Jahn.
    public const double PenaltyWeight = .45;
    public const double PenaltySaturation = .10;
    public const int PenaltyMinimumPixels = 12;
    public const float DarkSum = 100;
    public const float NoColour = .5f;

    // Reference art: pixels with alpha above this count. Dev-Jahn.
    public const int AlphaVisible = 80;

    // Extra references per omen and one-cell currency (scale, shift x, shift y as share of
    // the image): the game draws them slightly smaller or shifted. Dev-Jahn.
    public static readonly (double Scale, double ShiftX, double ShiftY)[] OmenVariants = [(1.0, 0.0, 0.0), (.96, -.025, 0.0), (.96, -.025, -.025), (.78, 0.0, 0.0)];
    public static readonly (double Scale, double ShiftX, double ShiftY)[] CurrencyVariants = [(1.0, 0.0, 0.0), (.78, 0.0, 0.0)];

    // Occupied cell: inner square (offset and size as share of the cell size), sampled every
    // second pixel; blue (normal), red (cannot wear) or bright content above these shares.
    // Blue: B > R × BlueOverRed + 4 and B > G × BlueOverGreen + 3; red: R > B × 1.3 + 4 and
    // R > G × 1.3 + 4; bright: brightest channel above BrightLevel. Dev-Jahn.
    public const double CellInsetX = .09;
    public const double CellInsetY = .08;
    public const double CellInner = .80;
    public const double BlueOverRed = 1.3;
    public const double BlueOverGreen = 1.15;
    public const double RedOverOthers = 1.3;
    public const int ColourLead = 4; // the "+ 4" above
    public const int BlueOverGreenLead = 3; // the "+ 3" above
    public const int BrightLevel = 65;
    public const double BlueShare = .14;
    public const double RedShare = .14;
    public const double BrightShare = .08;

    // Green ground: the item under the mouse (keyboard UI). G > R × 1.3 + 4 and
    // G > B × 1.3 + 4. Measured: the cells of the hovered item show .69–1.00, every other
    // cell .00.
    public const double GreenOverOthers = 1.3;
    public const double GreenShare = .14;
}
