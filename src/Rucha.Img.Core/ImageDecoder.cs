using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public static class ImageDecoder
{
    /// <summary>
    /// WIC load. JPEG orientation is applied explicitly to the decoded pixels.
    /// decodePixelWidth &gt; 0 → display downsample before orientation.
    /// </summary>
    public static ImageLoadResult TryLoad(string path, int decodePixelWidth = 0)
    {
        try
        {
            if (!File.Exists(path))
                return new ImageLoadResult { Error = "파일이 없습니다." };

            var extension = Path.GetExtension(path);
            var isJpeg = extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
            // Read metadata and pixels through one open handle so replacement at
            // the same path cannot combine one JPEG's orientation with another's pixels.
            using var jpeg = isJpeg
                ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)
                : null;
            var fileBytes = jpeg?.Length ?? new FileInfo(path).Length;
            var orientation = jpeg is null ? (ushort)1 : ReadJpegOrientation(jpeg);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (jpeg is null)
            {
                bitmap.CreateOptions |= BitmapCreateOptions.IgnoreImageCache;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
            }
            else
            {
                // StreamSource bypasses the URI cache; asking WPF to evict a
                // null URI from that cache throws an ArgumentNullException.
                bitmap.StreamSource = jpeg;
            }
            if (decodePixelWidth > 0)
                bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.EndInit();
            bitmap.Freeze();
            var oriented = ApplyJpegOrientation(bitmap, orientation);

            return new ImageLoadResult
            {
                Bitmap = oriented,
                PixelWidth = oriented.PixelWidth,
                PixelHeight = oriented.PixelHeight,
                FileBytes = fileBytes
            };
        }
        catch (Exception ex)
        {
            return new ImageLoadResult { Error = ex.Message };
        }
    }

    private static ushort ReadJpegOrientation(Stream stream)
    {
        const string orientationQuery = "/app1/ifd/{ushort=274}";
        try
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnDemand);
            if (decoder.Frames[0].Metadata is BitmapMetadata metadata &&
                metadata.ContainsQuery(orientationQuery) && metadata.GetQuery(orientationQuery) is ushort value &&
                value is >= 1 and <= 8)
                return value;
        }
        catch (Exception)
        {
            // Missing/unreadable metadata must not prevent showing otherwise decodable pixels.
        }
        finally
        {
            stream.Position = 0;
        }
        return 1;
    }

    private static BitmapSource ApplyJpegOrientation(BitmapSource source, ushort orientation)
    {
        // WPF translates the transformed bounds back into the output image.
        var matrix = orientation switch
        {
            2 => new Matrix(-1, 0, 0, 1, 0, 0),  // horizontal reflection
            3 => new Matrix(-1, 0, 0, -1, 0, 0), // rotate 180°
            4 => new Matrix(1, 0, 0, -1, 0, 0),  // vertical reflection
            5 => new Matrix(0, 1, 1, 0, 0, 0),   // transpose
            6 => new Matrix(0, 1, -1, 0, 0, 0),  // rotate 90° clockwise
            7 => new Matrix(0, -1, -1, 0, 0, 0), // transverse
            8 => new Matrix(0, -1, 1, 0, 0, 0),  // rotate 90° counterclockwise
            _ => Matrix.Identity,
        };
        if (matrix.IsIdentity)
            return source;
        var oriented = new TransformedBitmap(source, new MatrixTransform(matrix));
        oriented.Freeze();
        return oriented;
    }

    public static ImageLoadResult TryLoadFull(string path) => TryLoad(path, 0);

    public static int? TryGetFrameCount(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnDemand);
            return decoder.Frames.Count;
        }
        catch (Exception)
        {
            // An unreadable existing original is not safe to replace with one frame.
            return null;
        }
    }

    public static bool CanReplaceWithSingleFrame(string path) =>
        !File.Exists(path) || TryGetFrameCount(path) == 1;
}
