using OpenCvSharp;

namespace PriceHelper.Core.Expedition;

/// <summary>Finds where the name begins in a row, right of the rune tiles. A port of RuneHelper's TextStart.cpp.</summary>
internal static class TextStart
{
    private const double TileFrameInk = .8, TextInk = .2, SmallestCoverage = .08;
    private const int TileSlack = 2, TileEdge = 2;

    private readonly record struct Gap(int Start, int End, int Frame, bool Closed)
    {
        public int Blank => End - Start + 1;
    }

    /// <summary>One start per row; a row without a clear start takes the middle one of the others.</summary>
    public static int[] Find(Mat gray, IReadOnlyList<Rect> rows)
    {
        var starts = rows.Select(r => OfRow(gray, r)).ToArray();
        var known = starts.Where(s => s >= 0).Order().ToArray();
        int fallback = known.Length == 0 ? 0 : known[known.Length / 2];
        return starts.Select(s => s < 0 ? fallback : s).ToArray();
    }

    private static int OfRow(Mat gray, Rect row)
    {
        using var part = new Mat(gray, row);
        using var dark = new Mat();
        Cv2.Threshold(part, dark, 0, 255, ThresholdTypes.BinaryInv | ThresholdTypes.Otsu);
        var ink = Ink.PerColumn(dark);
        int lastInk = Array.FindLastIndex(ink, n => n != 0);
        var (start, width) = WidestGap(ink, lastInk);
        return start < 0 ? -1 : Choose(ink, dark.Rows, lastInk, start, width);
    }

    private static (int Start, int Width) WidestGap(int[] ink, int lastInk)
    {
        int start = -1, width = 0, run = -1;
        for (int x = 0; x <= lastInk; x++)
        {
            if (ink[x] == 0)
            {
                if (run < 0)
                    run = x;
                continue;
            }
            if (run >= 0 && x - run > width)
                (start, width) = (run, x - run);
            run = -1;
        }
        return (start, width);
    }

    private static int Choose(int[] ink, int height, int lastInk, int gapStart, int gapWidth)
    {
        int inGap = gapStart + gapWidth / 2;
        int tall = (int)Math.Ceiling(height * TileFrameInk);
        if (LastTile(ink, tall, lastInk) is not { } tile || tile.Right >= lastInk)
            return inGap;

        int solid = Math.Max(2, (int)Math.Ceiling(height * TextInk));
        int textFrom = tile.Right + 1 + TileEdge;
        while (textFrom <= lastInk && ink[textFrom] < solid)
            textFrom++;
        int afterTile = tile.Right + 1 + (textFrom - tile.Right - 1 - TileEdge) / 2;
        if (gapStart <= tile.Right)
            return afterTile;
        if (gapStart < textFrom)
            return inGap;
        int nextFrame = Math.Min(lastInk, tile.Right + tile.Blank + TileEdge + 1);
        if (FirstTall(ink, tall, tile.Right + TileEdge, nextFrame) >= 0 || gapStart - textFrom < tile.Blank)
            return inGap;
        int covered = ink[textFrom..gapStart].Sum();
        return covered / ((double)height * (gapStart - textFrom)) < SmallestCoverage ? inGap : afterTile;
    }

    private static int FirstTall(int[] ink, int tall, int from, int to)
    {
        for (int x = Math.Max(0, from); x <= Math.Min(ink.Length - 1, to); x++)
            if (ink[x] >= tall)
                return x;
        return -1;
    }

    // Narrow gaps followed by the tall edge of a rune tile.
    private static List<Gap> TileGaps(int[] ink, int tall, int lastInk)
    {
        var gaps = new List<Gap>();
        for (int x = 0; x <= lastInk; )
        {
            if (ink[x] != 0)
            {
                x++;
                continue;
            }
            int start = x;
            while (x <= lastInk && ink[x] == 0)
                x++;
            int end = x - 1;
            if ((end - start + 1) * 100 > ink.Length * 3)
                continue;
            int frame = FirstTall(ink, tall, end + 1, end + 1 + TileEdge);
            if (frame >= 0)
                gaps.Add(new(start, end, frame, FirstTall(ink, tall, start - 1 - TileEdge, start - 1) >= 0));
        }
        return gaps;
    }

    // Tiles stand at equal distances: the longest such chain tells where the last one ends.
    private static (int Right, int Blank)? LastTile(int[] ink, int tall, int lastInk)
    {
        int width = ink.Length, bestCount = 0, expected = 0, blank = 0;
        var gaps = TileGaps(ink, tall, lastInk);
        for (int i = 0; i < gaps.Count; i++)
        {
            var first = gaps[i];
            if (!first.Closed)
                continue;
            if (first.Start * 100 > width * 25)
                break;
            foreach (var second in gaps.Skip(i + 1).Where(g => g.Closed))
            {
                int pitch = second.Frame - first.Frame;
                if (pitch * 100 < width * 4)
                    continue;
                if (pitch * 100 > width * 14)
                    break;
                if (Math.Abs(second.Blank - first.Blank) > 1 || first.Start < pitch - first.Blank)
                    continue;
                int tileRight = second.Start - 1;
                while (tileRight > first.Frame && ink[tileRight] < tall)
                    tileRight--;
                if (tileRight <= first.Frame)
                    continue;
                var (end, count) = Follow(gaps, second, pitch, first.Blank);
                if (count > bestCount)
                    (bestCount, expected, blank) = (count, end.Frame + tileRight - first.Frame, first.Blank);
            }
        }
        if (bestCount == 0)
            return null;

        int right = -1;
        for (int x = Math.Max(0, expected - TileSlack); x <= Math.Min(lastInk, expected + TileSlack); x++)
            if (ink[x] >= tall)
                right = x;
        if (right < 0)
        {
            right = Math.Min(expected, lastInk);
            while (right > expected - TileSlack && ink[right] == 0)
                right--;
            if (ink[right] == 0)
                return null;
        }
        return (right, blank);
    }

    private static (Gap End, int Count) Follow(List<Gap> gaps, Gap end, int pitch, int blank)
    {
        for (int count = 2; ; count++)
        {
            int next = end.Frame + pitch;
            var follow = gaps
                .Where(g => g.Start > end.Frame && g.Blank <= blank + 1 && Math.Abs(g.Frame - next) <= TileSlack + 1)
                .OrderBy(g => Math.Abs(g.Frame - next))
                .Cast<Gap?>()
                .FirstOrDefault();
            if (follow is not { } found)
                return (end, count);
            end = found;
        }
    }
}
