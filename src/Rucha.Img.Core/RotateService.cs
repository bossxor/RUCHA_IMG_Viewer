using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public static class RotateService
{
    public static BitmapSource RotateBitmap(BitmapSource source, int quarterTurnsCw)
    {
        quarterTurnsCw = ((quarterTurnsCw % 4) + 4) % 4;
        if (quarterTurnsCw == 0)
            return source;

        var tb = new TransformedBitmap(source, new RotateTransform(quarterTurnsCw * 90));
        tb.Freeze();
        return tb;
    }

    public static BitmapSource FlipHorizontal(BitmapSource source)
    {
        var tb = new TransformedBitmap(source, new ScaleTransform(-1, 1));
        tb.Freeze();
        return tb;
    }

    /// <summary>
    /// Rotate file on disk. JPEG: try EXIF orientation update; else re-encode pixels.
    /// Returns true when EXIF path succeeded.
    /// </summary>
    public static bool SaveRotated(string path, int quarterTurnsCw, out string? warning)
    {
        warning = null;
        quarterTurnsCw = ((quarterTurnsCw % 4) + 4) % 4;
        if (quarterTurnsCw == 0)
            return true;

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if ((ext is ".jpg" or ".jpeg") && TryRewriteJpegOrientation(path, quarterTurnsCw))
            return true;

        if (ext is ".jpg" or ".jpeg")
            warning = "EXIF 무손실 회전 실패 → 재인코딩으로 저장합니다.";

        var loaded = ImageDecoder.TryLoadFull(path);
        if (!loaded.Ok || loaded.Bitmap is null)
            throw new InvalidOperationException(loaded.Error ?? "로드 실패");

        var rotated = RotateBitmap(loaded.Bitmap, quarterTurnsCw);
        ResizeEngine.Save(rotated, path, new ResizeOptions { JpegQuality = 95 });
        return false;
    }

    private static bool TryRewriteJpegOrientation(string path, int quarterTurnsCw)
    {
        try
        {
            byte[] bytes;
            using (var fs = File.OpenRead(path))
            {
                var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];
                if (frame.Metadata is not BitmapMetadata srcMeta)
                    return false;

                var meta = srcMeta.Clone() as BitmapMetadata;
                if (meta is null || meta.IsFrozen)
                    return false;

                var current = 1;
                try
                {
                    if (meta.GetQuery("System.Photo.Orientation") is ushort u)
                        current = u;
                }
                catch
                {
                    current = 1;
                }

                meta.SetQuery("System.Photo.Orientation", (ushort)ComposeOrientation(current, quarterTurnsCw));

                var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
                encoder.Frames.Add(BitmapFrame.Create(frame, frame.Thumbnail, meta, frame.ColorContexts));
                using var ms = new MemoryStream();
                encoder.Save(ms);
                bytes = ms.ToArray();
            }

            File.WriteAllBytes(path, bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int ComposeOrientation(int current, int quarterTurnsCw)
    {
        int[] cw = current switch
        {
            1 => new[] { 1, 6, 3, 8 },
            6 => new[] { 6, 3, 8, 1 },
            3 => new[] { 3, 8, 1, 6 },
            8 => new[] { 8, 1, 6, 3 },
            2 => new[] { 2, 5, 4, 7 },
            5 => new[] { 5, 4, 7, 2 },
            4 => new[] { 4, 7, 2, 5 },
            7 => new[] { 7, 2, 5, 4 },
            _ => new[] { 1, 6, 3, 8 }
        };
        return cw[quarterTurnsCw % 4];
    }
}
