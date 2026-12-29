// Scoring adapted from Dev-Jahn/poe2-ritual-checker (MIT); see THIRD_PARTY_NOTICES.md. Same formula,
// with everything that depends only on the reference worked out once and the sums done in vectors.
using System.Numerics.Tensors;
using Tune = PriceHelper.Core.Ritual.RecognitionTuning;

namespace PriceHelper.Core.Ritual;

/// <summary>One slot of the reward window, prepared for comparing.</summary>
internal sealed class Slot(float[] gray, float[] edge, float[] shares)
{
    public readonly float[] Gray = gray, GraySquared = Squared(gray), Edge = edge, EdgeSquared = Squared(edge);
    public readonly Hue Hue = new(shares);

    private static float[] Squared(float[] values)
    {
        var result = new float[values.Length];
        TensorPrimitives.Multiply(values, values, result);
        return result;
    }
}

/// <summary>Colour shares by channel; Coloured is 1 where a pixel has a hue, Saturation its strength.</summary>
internal sealed class Hue
{
    public readonly float[] Blue, Green, Red, Coloured, Saturation;

    public Hue(float[] shares)
    {
        int count = shares.Length / 3;
        (Blue, Green, Red, Coloured, Saturation) = (new float[count], new float[count], new float[count], new float[count], new float[count]);
        for (int i = 0; i < count; i++)
        {
            (float b, float g, float r) = (shares[i * 3], shares[i * 3 + 1], shares[i * 3 + 2]);
            (Blue[i], Green[i], Red[i]) = (b, g, r);
            Coloured[i] = b + g + r < Tune.NoColour ? 0 : 1;
            Saturation[i] = MathF.Max(b, MathF.Max(g, r)) - MathF.Min(b, MathF.Min(g, r));
        }
    }
}

/// <summary>A known picture of an item, compared through its mask.</summary>
internal sealed class Reference
{
    private readonly float[] mask;
    private readonly double weight, minimumScore;
    private readonly Pattern gray, edge;
    private readonly Hue hue;

    public CatalogItem Item { get; }
    public bool Trained { get; }

    public Reference(CatalogItem item, float[] gray, float[] edge, float[] mask, float[] shares, double minimumScore = 0, bool trained = false)
    {
        (Item, Trained, this.mask, this.minimumScore) = (item, trained, mask, minimumScore);
        weight = mask.Sum(m => (double)m);
        (this.gray, this.edge) = (new Pattern(gray, mask, weight), new Pattern(edge, mask, weight));
        hue = new Hue(shares);
        for (int i = 0; i < mask.Length; i++)
            if (mask[i] == 0)
                hue.Coloured[i] = 0;
    }

    public double Score(Slot slot)
    {
        double score = weight < 8 // too little of the item to compare
            ? -Tune.GrayWeight - Tune.EdgeWeight
            : Tune.GrayWeight * gray.Correlation(slot.Gray, slot.GraySquared, mask, weight) + Tune.EdgeWeight * edge.Correlation(slot.Edge, slot.EdgeSquared, mask, weight);
        // The penalty only lowers a score, and nothing at or below 0 is ever used.
        if (score > 0)
            score -= ColourPenalty(slot.Hue);
        return minimumScore > 0 && score < minimumScore ? -1 : score;
    }

    private double ColourPenalty(Hue other)
    {
        Span<float> both = stackalloc float[mask.Length], apart = stackalloc float[mask.Length];
        TensorPrimitives.Multiply(hue.Coloured, other.Coloured, both);
        float count = TensorPrimitives.Sum(both);
        // Grayscale items keep their shape score; coloured variants get a hue tie-break.
        if (count <= Tune.PenaltyMinimumPixels || TensorPrimitives.Dot(both, other.Saturation) / count <= Tune.PenaltySaturation)
            return 0;
        return Tune.PenaltyWeight * (Distance(hue.Blue, other.Blue, both, apart) + Distance(hue.Green, other.Green, both, apart) + Distance(hue.Red, other.Red, both, apart)) / count;
    }

    private static float Distance(float[] a, float[] b, ReadOnlySpan<float> where, Span<float> apart)
    {
        TensorPrimitives.Subtract(a, b, apart);
        TensorPrimitives.Abs(apart, apart);
        return TensorPrimitives.Dot(apart, where);
    }

    /// <summary>The reference's side of a weighted correlation.</summary>
    private sealed class Pattern
    {
        private readonly float[] centred; // (value - weighted mean) * mask
        private readonly double spread;

        public Pattern(float[] values, float[] mask, double weight)
        {
            double sum = 0, squares = 0;
            for (int i = 0; i < values.Length; i++)
            {
                sum += (double)values[i] * mask[i];
                squares += (double)values[i] * values[i] * mask[i];
            }
            double mean = weight > 0 ? sum / weight : 0;
            spread = squares - sum * mean;
            centred = values.Select((v, i) => (float)((v - mean) * mask[i])).ToArray();
        }

        public double Correlation(float[] other, float[] otherSquared, float[] mask, double weight)
        {
            double sum = TensorPrimitives.Dot(other, mask), squares = TensorPrimitives.Dot(otherSquared, mask);
            return TensorPrimitives.Dot(other, centred) / Math.Sqrt(Math.Max(1, (squares - sum * sum / weight) * spread));
        }
    }
}
