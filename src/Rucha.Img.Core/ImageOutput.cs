using System.IO;

namespace Rucha.Img.Core;

/// <summary>Encode beside the destination and publish only a complete file.</summary>
public static class ImageOutput
{
    public static void Write(string path, Action<Stream> encode)
    {
        var destination = Path.GetFullPath(path);
        Stage(destination, encode, staged =>
        {
            File.Move(staged, destination, overwrite: true);
            return destination;
        });
    }

    public static string WriteUnique(string preferredPath, Action<Stream> encode)
    {
        var preferred = Path.GetFullPath(preferredPath);
        return Stage(preferred, encode, staged =>
        {
            var stem = Path.GetFileNameWithoutExtension(preferred);
            var extension = Path.GetExtension(preferred);
            var directory = Path.GetDirectoryName(preferred)!;
            for (var number = 1; ; number++)
            {
                var destination = number == 1 ? preferred : Path.Combine(directory, $"{stem}_{number}{extension}");
                try
                {
                    // The no-overwrite move is the authority, including when another
                    // process or another batch export takes the same name concurrently.
                    File.Move(staged, destination, overwrite: false);
                    return destination;
                }
                catch (IOException) when (File.Exists(destination) || Directory.Exists(destination)) { }
            }
        });
    }

    private static string Stage(string destination, Action<Stream> encode, Func<string, string> commit)
    {
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var staged = Path.Combine(directory, $".rucha-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                encode(stream);
                stream.Flush(flushToDisk: true);
            }
            var published = commit(staged);
            created = false;
            return published;
        }
        finally
        {
            if (created)
            {
                // Clean only the staging file; never delete a candidate destination.
                try { File.Delete(staged); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
