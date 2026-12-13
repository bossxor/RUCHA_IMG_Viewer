namespace Rucha.Img.Core;

public static class ImageFormats
{
    public static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp"
    };

    public static bool IsSupported(string path) =>
        Extensions.Contains(System.IO.Path.GetExtension(path));
}
