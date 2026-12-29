// Recognition core adapted from Dev-Jahn/poe2-ritual-checker (MIT),
// src/Ritual.Core/Vision.cs @ 7c16291: reference building, cell occupancy, template
// scoring and colour penalty. Left out: grid search, tooltip/confirmation detection,
// OCR, defer-mode, controller-focus masking (it fired on every gold-framed deferred
// item of the English client), embeddings and user examples.
// See THIRD_PARTY_NOTICES.md.
using System.Diagnostics;
using OpenCvSharp;
using Tune = PriceHelper.Core.Ritual.RecognitionTuning;

namespace PriceHelper.Core.Ritual;

internal sealed class Recognizer
{
    private const int Columns = 12,
        Rows = 10;

    private readonly Catalog catalog;
    private readonly Dictionary<string, CatalogItem> byId;
    private readonly Reference[] references;

    private sealed record Proposal(int X, int Y, int W, int H, Candidate[] Candidates, double Score);

    private sealed record AppearancePrototype(
        string CatalogId,
        int Columns,
        int Rows,
        float[] Gray,
        float[] Edge,
        float[] Color
    );

    private sealed record AppearanceModel(int SchemaVersion, string CatalogVersion, AppearancePrototype[] Prototypes);

    public Catalog Catalog => catalog;

    // dataDirectory: catalog.json and images/ as tools/catalog_update.py writes them, and
    // optionally recognition-model.json.
    public Recognizer(string dataDirectory, bool useLearnedReferences = true)
    {
        Cv2.SetNumThreads(Math.Min(4, Environment.ProcessorCount));
        catalog = JsonFiles.Read<Catalog>(Path.Combine(dataDirectory, "catalog.json"));
        byId = catalog.Items.ToDictionary(i => i.Id);
        // Read side by side: together they decide how soon the first key press can be answered.
        var learned = useLearnedReferences ? Task.Run(() => LearnedReferences(Path.Combine(dataDirectory, "recognition-model.json"))) : null;
        references = [.. ReferencePack.Read(Path.Combine(dataDirectory, ReferencePack.FileName), catalog.Version)
            .AsParallel().AsOrdered()
            .Select(p => new Reference(byId[p.Id], p.Gray, p.Edge, AlphaMask(p.Alpha, byId[p.Id]), ColorShares(p.Bgr)))];
        if (learned is not null)
            references = [.. references, .. learned.GetAwaiter().GetResult()];
        if (references.Length == 0)
            throw new InvalidDataException("The item catalogue has no pictures.");
    }

    /// <summary>Shrinks the catalogue's pictures once, on our side, so the app need not open a thousand files.</summary>
    public static void Pack(string dataDirectory)
    {
        var catalog = JsonFiles.Read<Catalog>(Path.Combine(dataDirectory, "catalog.json"));
        ReferencePack.Write(Path.Combine(dataDirectory, ReferencePack.FileName), catalog.Version, catalog.Items.SelectMany(i => Pictures(dataDirectory, i)));
        ItemIcons.Pack(dataDirectory, catalog);
    }

    private static IEnumerable<PackedPicture> Pictures(string dataDirectory, CatalogItem item)
    {
        using var loaded = Cv2.ImRead(Path.Combine(dataDirectory, item.Image), ImreadModes.Unchanged);
        if (loaded.Empty() || loaded.Channels() != 4 || item.Width > 2 || item.Height > 4)
            yield break;
        using var rgba = FitToSlot(loaded, item);
        var variants =
            item.Id.StartsWith("Omen_")
                ? Tune.OmenVariants
            : item.Kind == "currency" && item.Width == 1 && item.Height == 1
                ? Tune.CurrencyVariants
            : [(1.0, 0.0, 0.0)];
        foreach (var (scale, shift, shiftY) in variants)
        {
            using var variant = new Mat(rgba.Size(), rgba.Type(), Scalar.All(0));
            using var affine = Mat.FromArray(
                new double[,]
                {
                    { scale, 0, rgba.Width * ((1 - scale) / 2 + shift) },
                    { 0, scale, rgba.Height * ((1 - scale) / 2 + shiftY) },
                }
            );
            Cv2.WarpAffine(rgba, variant, affine, rgba.Size(), InterpolationFlags.Linear, BorderTypes.Constant, Scalar.All(0));
            using var bgr = Premultiplied(variant, out var alpha);
            using (alpha)
            {
                using var small = new Mat();
                Cv2.Resize(alpha, small, new Size(24, 48));
                var (gray, edge) = Describe(bgr);
                yield return new(item.Id, gray, edge, Bytes(small), Shrunk(bgr));
            }
        }
    }

    // GGG's image service draws the art at its own size, the catalogue entry names the slot:
    // a focus is 2x2 art in a 2x3 slot, a narrow weapon 1x4 art in a 2x4 slot. The game centres
    // the art in the slot; so does the reference. Art that fits the slot (within a tenth) stays.
    private static Mat FitToSlot(Mat rgba, CatalogItem item)
    {
        double slot = (double)item.Width / item.Height;
        double art = (double)rgba.Width / rgba.Height;
        int width = rgba.Width, height = rgba.Height;
        if (art < slot * 0.9)
            width = (int)Math.Round(rgba.Height * slot);
        else if (art > slot * 1.1)
            height = (int)Math.Round(rgba.Width / slot);
        var canvas = new Mat(new Size(width, height), rgba.Type(), Scalar.All(0));
        using (var target = new Mat(canvas, new Rect((width - rgba.Width) / 2, (height - rgba.Height) / 2, rgba.Width, rgba.Height)))
            rgba.CopyTo(target);
        return canvas;
    }

    private Reference[] LearnedReferences(string file)
    {
        if (!File.Exists(file))
            return [];
        var model = JsonFiles.Read<AppearanceModel>(file);
        if (model.SchemaVersion != 1 || model.CatalogVersion != catalog.Version)
            throw new InvalidDataException("The learned pictures belong to another version of the item catalogue.");
        return model.Prototypes
            .Where(p => byId.ContainsKey(p.CatalogId))
            .Select(p => (Prototype: p, Item: byId[p.CatalogId] with { Width = p.Columns, Height = p.Rows }))
            .Select(p => new Reference(p.Item, p.Prototype.Gray, p.Prototype.Edge, ExampleMask(p.Item), p.Prototype.Color, Tune.LearnedMinimumScore, true))
            .ToArray();
    }

    private static Mat Premultiplied(Mat rgba, out Mat alpha)
    {
        var bgr = new Mat();
        Cv2.CvtColor(rgba, bgr, ColorConversionCodes.BGRA2BGR);
        alpha = new Mat();
        Cv2.ExtractChannel(rgba, alpha, 3);
        int height = bgr.Height, width = bgr.Width;
        for (int py = 0; py < height; py++)
        for (int px = 0; px < width; px++)
        {
            var pixel = bgr.At<Vec3b>(py, px);
            float opacity = alpha.At<byte>(py, px) / 255f;
            bgr.Set(py, px, new Vec3b((byte)(pixel.Item0 * opacity), (byte)(pixel.Item1 * opacity), (byte)(pixel.Item2 * opacity)));
        }
        return bgr;
    }

    // Ignores the stack number (top left) and the deferred medallion (bottom right) of
    // one-cell items, and the outer frame of every item.
    private static bool CornerOfOneCell(CatalogItem item, int x, int y) =>
        item.Width == 1 && item.Height == 1 && ((x < 8 && y < 15) || (x > 15 && y > 31));

    private static float[] AlphaMask(byte[] alpha, CatalogItem item)
    {
        var mask = new float[1152];
        for (int y = 2; y < 46; y++)
        for (int x = 2; x < 22; x++)
            if (alpha[y * 24 + x] > Tune.AlphaVisible && !CornerOfOneCell(item, x, y))
                mask[y * 24 + x] = alpha[y * 24 + x] / 255f;
        return mask;
    }

    private static float[] ExampleMask(CatalogItem item)
    {
        var mask = new float[1152];
        for (int y = 3; y < 45; y++)
        for (int x = 2; x < 22; x++)
            if (!CornerOfOneCell(item, x, y))
                mask[y * 24 + x] = 1;
        return mask;
    }

    public Recognition Recognize(Mat bgr, FavoursGrid grid)
    {
        var watch = Stopwatch.StartNew();
        var c = grid.CellSize;
        var occupied = new bool[Rows, Columns];
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
        {
            var box = Cells.Box(grid, x, y, 1, 1);
            if (!Within(box, bgr))
                continue;
            occupied[y, x] = Occupied(bgr, box, c);
        }

        // Every (cell, size) pair is independent; the OpenCV calls are thread-safe.
        var groups = references.GroupBy(r => (r.Item.Width, r.Item.Height)).ToArray();
        var work = new List<(int X, int Y, IGrouping<(int, int), Reference> Group)>();
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
            if (occupied[y, x])
                foreach (var group in groups)
                {
                    var (w, h) = group.Key;
                    if (x + w <= Columns && y + h <= Rows && AllOccupied(occupied, x, y, w, h))
                        work.Add((x, y, group));
                }
        var found = new Proposal?[work.Count];
        Parallel.For(0, work.Count, i => found[i] = Propose(bgr, grid, work[i].X, work[i].Y, work[i].Group));
        var proposals = found.OfType<Proposal>().ToList();

        var used = new bool[Rows, Columns];
        var items = new List<ItemMatch>();
        var partition = RegionPartitioner.Select(
            proposals.Select((p, i) => new RegionCandidate(p.X, p.Y, p.W, p.H, p.Score, i)),
            Columns,
            Rows
        );
        foreach (var index in partition)
        {
            var p = proposals[index];
            for (int dy = 0; dy < p.H; dy++)
            for (int dx = 0; dx < p.W; dx++)
                used[p.Y + dy, p.X + dx] = true;
            var item = byId[p.Candidates[0].Id];
            // Score is similarity, not a calibrated probability.
            var margin = p.Candidates.Length > 1 ? p.Score - p.Candidates[1].Score : 1;
            items.Add(
                new(
                    p.X,
                    p.Y,
                    p.W,
                    p.H,
                    Cells.Box(grid, p.X, p.Y, p.W, p.H),
                    item.Id,
                    item.NameEn,
                    p.Score,
                    p.Score < Tune.MinimumScore || margin < Tune.MinimumMargin,
                    p.Candidates
                )
            );
        }
        int unassigned = 0;
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
            if (occupied[y, x] && !used[y, x])
                unassigned++;
        return new(grid, items.OrderBy(i => i.Row).ThenBy(i => i.Column).ToArray(), unassigned, watch.Elapsed.TotalMilliseconds);
    }

    private static Proposal? Propose(Mat bgr, FavoursGrid grid, int x, int y, IGrouping<(int, int), Reference> group)
    {
        var (w, h) = group.Key;
        var box = Cells.Box(grid, x, y, w, h);
        using var roi = new Mat(bgr, box.Rect());
        var (g, e) = Describe(roi);
        var slot = new Slot(g, e, ColorShares(Shrunk(roi)));
        var scored = group.Select(r => (Reference: r, Score: r.Score(slot))).ToArray();
        var learned = scored
            .Where(r => r.Reference.Trained)
            .GroupBy(r => r.Reference.Item.Id)
            .Select(g => g.Max(r => r.Score))
            .OrderByDescending(s => s)
            .Take(2)
            .ToArray();
        // Similar real prototypes are not independent evidence for a new winner.
        bool learnedReliable =
            learned.Length > 0 && learned[0] >= Tune.LearnedMinimumScore && (learned.Length == 1 || learned[0] - learned[1] >= Tune.LearnedMinimumLead);
        var candidates = scored
            .Where(r => r.Score > 0 && (!r.Reference.Trained || learnedReliable))
            .Select(r => new Candidate(r.Reference.Item.Id, r.Reference.Item.NameEn, r.Score))
            .GroupBy(r => r.Id)
            .Select(g => g.MaxBy(r => r.Score)!)
            .OrderByDescending(r => r.Score)
            .Take(3)
            .ToArray();
        if (candidates.Length == 0)
            return null;
        // Two items drawn with the same picture (Elysium and Requiem, PoE2 1.0) tie: the lead is
        // the one over the next picture. The tie stays in the margin, so the item is uncertain and
        // gets no price, but it is not cut up into smaller ones.
        string Picture(Candidate c) => group.First(r => r.Item.Id == c.Id).Item.Image;
        var lead = candidates[0].Score - (candidates.Skip(1).FirstOrDefault(c => Picture(c) != Picture(candidates[0]))?.Score ?? 0);
        return w * h == 1 || candidates[0].Score >= Tune.MinimumMultiCellScore && lead >= Tune.MinimumMultiCellMargin
            ? new(x, y, w, h, candidates, candidates[0].Score)
            : null;
    }

    private static bool AllOccupied(bool[,] occupied, int x, int y, int w, int h)
    {
        for (int dy = 0; dy < h; dy++)
        for (int dx = 0; dx < w; dx++)
            if (!occupied[y + dy, x + dx])
                return false;
        return true;
    }

    // The part of a cell its ground is told by: inside the frame of the cell.
    private static Rect Inner(Box box, double c) =>
        new(box.X + (int)(c * Tune.CellInsetX), box.Y + (int)(c * Tune.CellInsetY), Math.Max(4, (int)(c * Tune.CellInner)), Math.Max(4, (int)(c * Tune.CellInner)));

    // Blue (normal), red (cannot wear), green (under the mouse) or bright content marks a
    // used cell; an empty cell is a dark ornament.
    private static bool Occupied(Mat bgr, Box box, double c)
    {
        using var crop = new Mat(bgr, Inner(box, c));
        int blue = 0,
            bright = 0,
            red = 0,
            green = 0;
        int height = crop.Rows, width = crop.Cols;
        for (int cy = 0; cy < height; cy += 2)
        for (int cx = 0; cx < width; cx += 2)
        {
            var p = crop.At<Vec3b>(cy, cx);
            if (ItemGround.Blue(p))
                blue++;
            if (ItemGround.Red(p))
                red++;
            if (ItemGround.Green(p))
                green++;
            if (Math.Max(p.Item0, Math.Max(p.Item1, p.Item2)) > Tune.BrightLevel)
                bright++;
        }
        double n = Math.Ceiling(crop.Rows / 2.0) * Math.Ceiling(crop.Cols / 2.0);
        return blue / n > Tune.BlueShare || red / n > Tune.RedShare || green / n > Tune.GreenShare || bright / n > Tune.BrightShare;
    }

    private static bool Within(Box box, Mat image) =>
        box.X >= 0 && box.Y >= 0 && box.Width > 0 && box.Height > 0 && box.Right <= image.Width && box.Bottom <= image.Height;

    private static (float[] gray, float[] edge) Describe(Mat bgr)
    {
        using var resized = new Mat();
        Cv2.Resize(bgr, resized, new Size(24, 48), 0, 0, InterpolationFlags.Area);
        using var gray = new Mat();
        Cv2.CvtColor(resized, gray, ColorConversionCodes.BGR2GRAY);
        using var gx = new Mat();
        using var gy = new Mat();
        Cv2.Sobel(gray, gx, MatType.CV_32F, 1, 0);
        Cv2.Sobel(gray, gy, MatType.CV_32F, 0, 1);
        var g = new float[1152];
        var e = new float[1152];
        for (int y = 0; y < 48; y++)
        for (int x = 0; x < 24; x++)
        {
            g[y * 24 + x] = gray.At<byte>(y, x);
            e[y * 24 + x] = MathF.Abs(gx.At<float>(y, x)) + MathF.Abs(gy.At<float>(y, x));
        }
        return (g, e);
    }

    private static byte[] Shrunk(Mat bgr)
    {
        using var resized = new Mat();
        Cv2.Resize(bgr, resized, new Size(24, 48), 0, 0, InterpolationFlags.Area);
        return Bytes(resized);
    }

    private static byte[] Bytes(Mat image)
    {
        var bytes = new byte[image.Rows * image.Cols * image.Channels()];
        System.Runtime.InteropServices.Marshal.Copy(image.Data, bytes, 0, bytes.Length);
        return bytes;
    }

    // Each pixel's share of blue, green and red; dark pixels stay 0 because their hue means nothing.
    private static float[] ColorShares(byte[] bgr)
    {
        var values = new float[bgr.Length];
        for (int i = 0; i < bgr.Length; i += 3)
        {
            float sum = bgr[i] + bgr[i + 1] + bgr[i + 2];
            if (sum < Tune.DarkSum)
                continue;
            values[i] = bgr[i] / sum;
            values[i + 1] = bgr[i + 1] / sum;
            values[i + 2] = bgr[i + 2] / sum;
        }
        return values;
    }
}
