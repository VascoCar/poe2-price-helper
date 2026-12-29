using System.Text.Json;

namespace PriceHelper.Core.Ritual;

// Shapes of the catalogue taken from poe2pricer, only what reading needs.
internal record Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public OpenCvSharp.Rect Rect() => new(X, Y, Width, Height);
}

internal record CatalogItem(string Id, string NameEn, string Kind, string Image, int Width, int Height);

internal record Catalog(string Version, CatalogItem[] Items)
{
    /// <summary>English names of everything that can be on the Currency Exchange.</summary>
    public static IEnumerable<string> Names(string dataDirectory) =>
        JsonFiles.Read<Catalog>(Path.Combine(dataDirectory, "catalog", "catalog.json")).Items.Where(i => i.Kind != "unique").Select(i => i.NameEn);
}

internal record Candidate(string Id, string Name, double Score);

internal record FavoursGrid(Box Bounds, double CellSize);

internal record ItemMatch(int Column, int Row, int Columns, int Rows, Box Bounds, string CatalogId, string Name, double Score, bool Uncertain, Candidate[] Candidates);

internal record Recognition(FavoursGrid Grid, ItemMatch[] Items, int UnassignedCells, double ElapsedMs);

internal static class JsonFiles
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Options) ?? throw new InvalidDataException($"{path} is empty.");
}

internal static class Cells
{
    // Edges are rounded, not sizes, so neighbouring cells never overlap or leave a gap.
    public static Box Box(FavoursGrid grid, int x, int y, int w, int h)
    {
        int left = (int)Math.Round(grid.Bounds.X + x * grid.CellSize),
            top = (int)Math.Round(grid.Bounds.Y + y * grid.CellSize);
        return new(left, top, (int)Math.Round(grid.Bounds.X + (x + w) * grid.CellSize) - left, (int)Math.Round(grid.Bounds.Y + (y + h) * grid.CellSize) - top);
    }
}
