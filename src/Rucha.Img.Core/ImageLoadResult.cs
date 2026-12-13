using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public sealed class ImageLoadResult
{
    public BitmapSource? Bitmap { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public long FileBytes { get; init; }
    public string? Error { get; init; }
    public bool Ok => Bitmap is not null && Error is null;
}
