using System.Text;

namespace Gumption.Configuration;

/// <summary>
/// Writes a file of this computer's so that it is the old one or the new one, whole,
/// whatever stops the write (D62).
/// </summary>
/// <remarks>
/// Written beside, then moved over. The move alone keeps a program that stops from leaving
/// half a file. It does not keep the power from doing so: Windows holds what is written in
/// memory for a while, and may have the new name on the disk before what the file holds. So
/// what it holds is put on the disk first.
/// </remarks>
internal static class SafeFile
{
    public static void Write(string path, string text) => Write(path, Encoding.UTF8.GetBytes(text));

    public static void Write(string path, ReadOnlySpan<byte> content) => Write(path, content, path + ".tmp");

    /// <param name="temp">Where it is written first: a name of its own when another program may write the same file at once.</param>
    public static void Write(string path, ReadOnlySpan<byte> content, string temp)
    {
        WriteThrough(temp, content);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Writes a file and waits until the disk holds it.</summary>
    public static void WriteThrough(string path, ReadOnlySpan<byte> content)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        file.Write(content);
        file.Flush(flushToDisk: true);
    }
}
