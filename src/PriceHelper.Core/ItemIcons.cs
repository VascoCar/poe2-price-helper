using System.IO.Compression;
using OpenCvSharp;
using PriceHelper.Core.Ritual;

namespace PriceHelper.Core;

/// <summary>Small pictures of the items for the price list and the price card, all in one file.</summary>
public sealed class ItemIcons(string dataDirectory) : IDisposable
{
    private const string FileName = "icons.zip";
    private const int LongestSide = 80;

    private readonly ZipArchive archive = ZipFile.OpenRead(Path.Combine(dataDirectory, "catalog", FileName));

    /// <summary>A PNG file's bytes, or null for an item without a picture.</summary>
    public byte[]? Find(string name)
    {
        if (archive.GetEntry(name + ".png") is not { } entry)
            return null;
        using var stream = entry.Open();
        var bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static void Pack(string catalogDirectory, Catalog catalog)
    {
        var file = Path.Combine(catalogDirectory, FileName);
        File.Delete(file);
        using var archive = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var item in catalog.Items.DistinctBy(i => i.NameEn))
        {
            using var picture = Cv2.ImRead(Path.Combine(catalogDirectory, item.Image), ImreadModes.Unchanged);
            if (picture.Empty())
                continue;
            double scale = Math.Min(1, (double)LongestSide / Math.Max(picture.Rows, picture.Cols));
            using var small = new Mat();
            Cv2.Resize(picture, small, new Size(), scale, scale, InterpolationFlags.Area);
            using var stream = archive.CreateEntry(item.NameEn + ".png", CompressionLevel.NoCompression).Open();
            stream.Write(small.ToBytes(".png"));
        }
    }

    public void Dispose() => archive.Dispose();
}
