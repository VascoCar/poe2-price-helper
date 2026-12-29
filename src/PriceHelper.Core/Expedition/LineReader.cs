using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using OpenCvSharp;

namespace PriceHelper.Core.Expedition;

/// <summary>
/// Reads one line of the game's font with RuneHelper's small text model (model format "RHOCR3").
/// A port of its LineReader.cpp: a few convolution layers, then the most likely letter per step.
/// </summary>
internal sealed class LineReader
{
    private const int MinimumWidth = 8;

    private sealed record Layer(int Outputs, int Inputs, int KernelH, int KernelW, int PadH, int PadW, int PoolH, int PoolW, bool Relu, float[] Weights, float[] Bias);

    private sealed record Tensor(int Channels, int Height, int Width, float[] Data)
    {
        public Tensor(int channels, int height, int width) : this(channels, height, width, new float[channels * height * width]) { }
        public Span<float> Row(int channel, int y) => Data.AsSpan((channel * Height + y) * Width, Width);
    }

    private readonly int inputHeight;
    private readonly int stride = 1;
    private readonly string[] letters;
    private readonly Layer[] layers;

    public LineReader(string modelFile)
    {
        using var reader = new BinaryReader(File.OpenRead(modelFile));
        if (!reader.ReadBytes(8).AsSpan().SequenceEqual("RHOCR3\0\0"u8))
            throw new InvalidDataException($"{modelFile} is not a text model.");
        int Next() => checked((int)reader.ReadUInt32());
        float[] Floats(int count)
        {
            var values = new float[count];
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
            return values;
        }
        inputHeight = Next();
        letters = new string[Next()];
        for (int i = 0; i < letters.Length; i++)
            letters[i] = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
        layers = new Layer[Next()];
        for (int i = 0; i < layers.Length; i++)
        {
            int outputs = Next(), inputs = Next(), kh = Next(), kw = Next(), ph = Next(), pw = Next(), poolH = Next(), poolW = Next();
            bool relu = Next() != 0;
            layers[i] = new(outputs, inputs, kh, kw, ph, pw, poolH, poolW, relu, Floats(outputs * inputs * kh * kw), Floats(outputs));
            stride *= poolW;
        }
    }

    /// <summary>The text and how sure the reader is, 0 to 100.</summary>
    public (string Text, float Confidence) Read(Mat gray)
    {
        if (gray.Empty())
            return ("", 0);
        var tensor = Prepare(gray, out int width);
        foreach (var layer in layers)
            tensor = Pool(Convolve(tensor, layer), layer.PoolH, layer.PoolW);
        return Decode(tensor, Math.Min(tensor.Width, width / stride));
    }

    private Tensor Prepare(Mat gray, out int width)
    {
        double scale = inputHeight / (double)gray.Rows;
        width = Math.Max(MinimumWidth, (int)Math.Round(gray.Cols * scale));
        using var resized = new Mat();
        Cv2.Resize(gray, resized, new Size(width, inputHeight), 0, 0, scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Cubic);
        resized.GetArray(out byte[] pixels);
        var sorted = pixels.ToArray();
        Array.Sort(sorted);
        float low = Percentile(sorted, .02), span = Math.Max(8, Percentile(sorted, .98) - low);
        var tensor = new Tensor(1, inputHeight, (width + stride - 1) / stride * stride);
        tensor.Data.AsSpan().Fill(1);
        for (int y = 0; y < inputHeight; y++)
        for (int x = 0; x < width; x++)
            tensor.Data[y * tensor.Width + x] = Math.Clamp((pixels[y * width + x] - low) / span, 0, 1);
        return tensor;
    }

    private static float Percentile(byte[] sorted, double share)
    {
        double at = share * (sorted.Length - 1);
        int lower = (int)at, upper = Math.Min(sorted.Length - 1, lower + 1);
        return (float)(sorted[lower] + (sorted[upper] - sorted[lower]) * (at - lower));
    }

    private static Tensor Convolve(Tensor input, Layer layer)
    {
        var padded = new Tensor(input.Channels, input.Height + 2 * layer.PadH, input.Width + 2 * layer.PadW);
        for (int c = 0; c < input.Channels; c++)
        for (int y = 0; y < input.Height; y++)
            input.Row(c, y).CopyTo(padded.Row(c, y + layer.PadH)[layer.PadW..]);

        var output = new Tensor(layer.Outputs, padded.Height - layer.KernelH + 1, padded.Width - layer.KernelW + 1);
        int weight = 0;
        for (int o = 0; o < output.Channels; o++)
        {
            for (int c = 0; c < input.Channels; c++)
            for (int ky = 0; ky < layer.KernelH; ky++)
            for (int kx = 0; kx < layer.KernelW; kx++, weight++)
            for (int y = 0; y < output.Height; y++)
                AddScaled(output.Row(o, y), padded.Row(c, y + ky).Slice(kx, output.Width), layer.Weights[weight]);
            var plane = output.Data.AsSpan(o * output.Height * output.Width, output.Height * output.Width);
            foreach (ref float value in plane)
                value = layer.Relu ? Math.Max(0, value + layer.Bias[o]) : value + layer.Bias[o];
        }
        return output;
    }

    private static void AddScaled(Span<float> target, ReadOnlySpan<float> source, float factor)
    {
        int x = 0;
        for (; x <= target.Length - Vector<float>.Count; x += Vector<float>.Count)
            (new Vector<float>(target[x..]) + new Vector<float>(source[x..]) * factor).CopyTo(target[x..]);
        for (; x < target.Length; x++)
            target[x] += factor * source[x];
    }

    private static Tensor Pool(Tensor input, int poolH, int poolW)
    {
        if (poolH == 1 && poolW == 1)
            return input;
        var output = new Tensor(input.Channels, input.Height / poolH, input.Width / poolW);
        for (int c = 0; c < output.Channels; c++)
        for (int y = 0; y < output.Height; y++)
        {
            var target = output.Row(c, y);
            target.Fill(float.NegativeInfinity);
            for (int dy = 0; dy < poolH; dy++)
            {
                var source = input.Row(c, y * poolH + dy);
                for (int x = 0; x < target.Length; x++)
                for (int dx = 0; dx < poolW; dx++)
                    target[x] = Math.Max(target[x], source[x * poolW + dx]);
            }
        }
        return output;
    }

    // Class 0 means "no letter here"; the same letter in neighbouring steps is one letter.
    private (string, float) Decode(Tensor scores, int steps)
    {
        var text = new StringBuilder();
        double confidence = 0;
        int previous = 0, count = 0;
        for (int step = 0; step < steps; step++)
        {
            int best = 0;
            for (int k = 1; k < scores.Channels; k++)
                if (scores.Data[k * scores.Width + step] > scores.Data[best * scores.Width + step])
                    best = k;
            if (best != 0 && best != previous)
            {
                double sum = 0;
                for (int k = 0; k < scores.Channels; k++)
                    sum += Math.Exp(scores.Data[k * scores.Width + step] - scores.Data[best * scores.Width + step]);
                text.Append(letters[best - 1]);
                confidence += 1 / sum;
                count++;
            }
            previous = best;
        }
        return (text.ToString().Trim(), count == 0 ? 0 : (float)(100 * confidence / count));
    }
}
