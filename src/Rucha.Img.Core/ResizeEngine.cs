using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public sealed class ResizeOptions
{
    public int? TargetWidth { get; init; }
    public int? TargetHeight { get; init; }
    public bool KeepAspect { get; init; } = true;
    public int JpegQuality { get; init; } = 90;
    public int? MaxBytes { get; init; }
}

public static class ResizeEngine
{
    public static (int Width, int Height) ComputeSize(int srcW, int srcH, ResizeOptions options)
    {
        if (srcW <= 0 || srcH <= 0)
            return (srcW, srcH);

        var tw = options.TargetWidth;
        var th = options.TargetHeight;

        if (tw is null && th is null)
            return (srcW, srcH);

        if (!options.KeepAspect)
            return (tw ?? srcW, th ?? srcH);

        if (tw is not null && th is not null)
        {
            var scale = Math.Min(tw.Value / (double)srcW, th.Value / (double)srcH);
            return (Math.Max(1, (int)Math.Round(srcW * scale)), Math.Max(1, (int)Math.Round(srcH * scale)));
        }

        if (tw is not null)
        {
            var scale = tw.Value / (double)srcW;
            return (tw.Value, Math.Max(1, (int)Math.Round(srcH * scale)));
        }

        {
            var scale = th!.Value / (double)srcH;
            return (Math.Max(1, (int)Math.Round(srcW * scale)), th.Value);
        }
    }

    public static BitmapSource Scale(BitmapSource source, int width, int height)
    {
        var scaleX = width / (double)source.PixelWidth;
        var scaleY = height / (double)source.PixelHeight;
        var transformed = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
        transformed.Freeze();
        return transformed;
    }

    public static BitmapSource Crop(BitmapSource source, Int32Rect rect)
    {
        var x = Math.Clamp(rect.X, 0, Math.Max(0, source.PixelWidth - 1));
        var y = Math.Clamp(rect.Y, 0, Math.Max(0, source.PixelHeight - 1));
        var w = Math.Clamp(rect.Width, 1, source.PixelWidth - x);
        var h = Math.Clamp(rect.Height, 1, source.PixelHeight - y);
        var cropped = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
        cropped.Freeze();
        return cropped;
    }

    public static void Save(BitmapSource source, string path, ResizeOptions options)
    {
        if (!ImageDecoder.CanReplaceWithSingleFrame(path))
            throw new InvalidOperationException("여러 프레임이 있거나 읽을 수 없는 파일은 덮어쓸 수 없어요. 다른 이름으로 사본을 저장하세요.");
        ImageOutput.Write(path, stream => Encode(source, stream, Path.GetExtension(path), options));
    }

    public static string SaveUnique(BitmapSource source, string path, ResizeOptions options) =>
        ImageOutput.WriteUnique(path, stream => Encode(source, stream, Path.GetExtension(path), options));

    private static void Encode(BitmapSource source, Stream stream, string extension, ResizeOptions options)
    {
        var ext = extension.ToLowerInvariant();
        if (ext == ".jpg" || ext == ".jpeg")
        {
            EncodeJpegWithOptionalCap(source, stream, options);
            return;
        }

        BitmapEncoder encoder = ext switch
        {
            ".png" => new PngBitmapEncoder(),
            ".bmp" => new BmpBitmapEncoder(),
            ".gif" => new GifBitmapEncoder(),
            ".tif" or ".tiff" => new TiffBitmapEncoder(),
            ".webp" => throw new NotSupportedException("WebP 저장은 아직 지원하지 않습니다. JPEG/PNG를 사용하세요."),
            _ => new PngBitmapEncoder()
        };

        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);
    }

    private static void EncodeJpegWithOptionalCap(BitmapSource source, Stream stream, ResizeOptions options)
    {
        var quality = Math.Clamp(options.JpegQuality, 10, 100);
        const int minQuality = 40;

        while (true)
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var ms = new MemoryStream();
            encoder.Save(ms);

            if (options.MaxBytes is null || ms.Length <= options.MaxBytes.Value || quality <= minQuality)
            {
                ms.Position = 0;
                ms.CopyTo(stream);
                return;
            }

            quality -= 5;
        }
    }

    public static string? SaveWithWarning(BitmapSource source, string path, ResizeOptions options)
    {
        Save(source, path, options);
        var isJpeg = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                     || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);
        if (options.MaxBytes is null || !isJpeg)
            return null;

        var len = new FileInfo(path).Length;
        return len > options.MaxBytes.Value
            ? $"용량 상한({options.MaxBytes.Value / 1024}KB) 미달. 최소 품질로 저장됨 ({len / 1024}KB)."
            : null;
    }
}
