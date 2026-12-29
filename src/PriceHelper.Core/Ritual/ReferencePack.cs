namespace PriceHelper.Core.Ritual;

/// <summary>One catalogue picture shrunk to 24 by 48 pixels, before any item-specific masking.</summary>
internal sealed record PackedPicture(string Id, float[] Gray, float[] Edge, byte[] Alpha, byte[] Bgr);

/// <summary>All shrunk catalogue pictures in one file. Decoding the full pictures took seconds at every start.</summary>
internal static class ReferencePack
{
    public const string FileName = "references.bin";
    private const int Pixels = 1152;

    public static void Write(string file, string catalogVersion, IEnumerable<PackedPicture> pictures)
    {
        using var output = new BinaryWriter(File.Create(file));
        output.Write(catalogVersion);
        foreach (var picture in pictures)
        {
            output.Write(picture.Id);
            // Both are whole numbers: grey levels, and sums of Sobel steps between grey levels.
            foreach (float value in picture.Gray)
                output.Write((byte)value);
            foreach (float value in picture.Edge)
                output.Write((ushort)value);
            output.Write(picture.Alpha);
            output.Write(picture.Bgr);
        }
    }

    public static List<PackedPicture> Read(string file, string catalogVersion)
    {
        using var input = new BinaryReader(new MemoryStream(File.ReadAllBytes(file)));
        if (input.ReadString() != catalogVersion)
            throw new InvalidDataException("The shrunk pictures belong to another version of the item catalogue. Run the CLI's pack command.");
        var pictures = new List<PackedPicture>();
        while (input.BaseStream.Position < input.BaseStream.Length)
        {
            var id = input.ReadString();
            var gray = new float[Pixels];
            for (int i = 0; i < Pixels; i++)
                gray[i] = input.ReadByte();
            var edge = new float[Pixels];
            for (int i = 0; i < Pixels; i++)
                edge[i] = input.ReadUInt16();
            pictures.Add(new(id, gray, edge, input.ReadBytes(Pixels), input.ReadBytes(Pixels * 3)));
        }
        return pictures;
    }
}
