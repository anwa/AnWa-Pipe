namespace AnWaPipe.Core.Geometry;

/// <summary>Reads binary STL files as SolidCraft writes them.</summary>
public static class StlReader
{
    private const int HeaderLength = 80;
    private const int TriangleLength = 50;

    public static TriangleMesh Read(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Read(stream);
    }

    public static TriangleMesh Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        long length = stream.Length - stream.Position;
        if (length < HeaderLength + sizeof(uint))
        {
            throw new InvalidDataException("The file is too short for a binary STL file.");
        }

        reader.ReadBytes(HeaderLength);
        uint count = reader.ReadUInt32();
        if (length != HeaderLength + sizeof(uint) + ((long)count * TriangleLength))
        {
            throw new InvalidDataException("The file is not a complete binary STL file.");
        }

        var vertices = new Vec3[count * 3];
        for (int i = 0; i < vertices.Length; i += 3)
        {
            // The stored normal is skipped; the vertex order defines the outside.
            ReadVector(reader);
            vertices[i] = ReadVector(reader);
            vertices[i + 1] = ReadVector(reader);
            vertices[i + 2] = ReadVector(reader);
            reader.ReadUInt16();
        }

        return new TriangleMesh(vertices);
    }

    private static Vec3 ReadVector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
