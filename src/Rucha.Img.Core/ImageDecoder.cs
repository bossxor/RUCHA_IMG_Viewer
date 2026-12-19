using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public static class ImageDecoder
{
    /// <summary>
    /// WIC load. EXIF Orientation applied by decoder defaults.
    /// decodePixelWidth &gt; 0 → display downsample.
    /// </summary>
    public static ImageLoadResult TryLoad(string path, int decodePixelWidth = 0)
    {
        try
        {
            if (!File.Exists(path))
                return new ImageLoadResult { Error = "파일이 없습니다." };

            var info = new FileInfo(path);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            if (decodePixelWidth > 0)
                bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.EndInit();
            bitmap.Freeze();

            return new ImageLoadResult
            {
                Bitmap = bitmap,
                PixelWidth = bitmap.PixelWidth,
                PixelHeight = bitmap.PixelHeight,
                FileBytes = info.Length
            };
        }
        catch (Exception ex)
        {
            return new ImageLoadResult { Error = ex.Message };
        }
    }

    public static ImageLoadResult TryLoadFull(string path) => TryLoad(path, 0);
}
