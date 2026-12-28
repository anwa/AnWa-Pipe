using System.Text;

namespace AnWaPipe.Core.Geometry;

/// <summary>The free text at the start of a binary STL file.</summary>
public static class StlHeader
{
    private const int Length = 80;

    public static void Write(string path, string text)
    {
        byte[] header = new byte[Length];
        if (Encoding.ASCII.GetByteCount(text) > Length)
        {
            throw new ArgumentException("The text is too long for the header.", nameof(text));
        }

        Encoding.ASCII.GetBytes(text, header);
        using FileStream stream = File.OpenWrite(path);
        stream.Write(header);
    }

    public static string Read(string path)
    {
        byte[] header = new byte[Length];
        using FileStream stream = File.OpenRead(path);
        stream.ReadExactly(header);
        return Encoding.ASCII.GetString(header).TrimEnd('\0', ' ');
    }
}
