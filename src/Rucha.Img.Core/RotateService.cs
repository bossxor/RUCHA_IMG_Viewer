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

    public static bool RequiresRotationCopy(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".jpg" or ".jpeg")
            return true;
        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return decoder.Frames.Count > 1;
    }

    public static void SaveRotatedCopy(string path, string destination, int quarterTurnsCw)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("원본과 다른 파일 이름을 지정하세요.");
        SaveRotatedFile(path, destination, quarterTurnsCw, overwrite: false);
    }

    public static bool SaveRotated(string path, int quarterTurnsCw, out string? warning)
    {
        warning = null;
        if (RequiresRotationCopy(path))
            throw new InvalidOperationException("원본 보존을 위해 회전 사본으로 저장하세요.");
        SaveRotatedFile(path, path, quarterTurnsCw, overwrite: true);
        return false;
    }

    private static void SaveRotatedFile(string path, string destination, int quarterTurnsCw, bool overwrite)
    {
        var loaded = ImageDecoder.TryLoadFull(path);
        if (!loaded.Ok || loaded.Bitmap is null)
            throw new InvalidOperationException(loaded.Error ?? "로드 실패");
        var rotated = RotateBitmap(loaded.Bitmap, quarterTurnsCw);
        var fullDestination = Path.GetFullPath(destination);
        var temp = Path.Combine(Path.GetDirectoryName(fullDestination)!,
            $".{Guid.NewGuid():N}.tmp{Path.GetExtension(fullDestination)}");
        try
        {
            ResizeEngine.Save(rotated, temp, new ResizeOptions { JpegQuality = 95 });
            File.Move(temp, fullDestination, overwrite);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
