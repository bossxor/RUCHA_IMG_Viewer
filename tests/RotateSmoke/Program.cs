using System.IO;
using Rucha.Img.Core;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "rucha-rotate-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try
        {
            var formats = new (string Extension, BitmapEncoder Encoder, int Frames)[]
            {
                ("gif", new GifBitmapEncoder(), 2),
                ("tiff", new TiffBitmapEncoder(), 2),
                ("jpg", new JpegBitmapEncoder(), 1),
            };
            foreach (var (extension, encoder, count) in formats)
            {
                var source = Path.Combine(root, "source." + extension);
                WriteFixture(source, encoder, count);
                Require(Read(source).Frames.Count == count, "fixture " + extension);
                var original = File.ReadAllBytes(source);
                Require(RotateService.RequiresRotationCopy(source), "safe guard " + extension);
                try
                {
                    RotateService.SaveRotated(source, 1, out _);
                    throw new Exception("in-place was not blocked " + extension);
                }
                catch (InvalidOperationException) { }
                var copy = Path.Combine(root, "rotated-" + extension + ".png");
                RotateService.SaveRotatedCopy(source, copy, 1);
                var frame = Read(copy).Frames.Single();
                Require(frame.PixelWidth == 3 && frame.PixelHeight == 2, "copy dimensions " + extension);
                if (extension == "tiff") CheckPixels(frame, [50, 30, 10, 60, 40, 20]);
                Require(File.ReadAllBytes(source).SequenceEqual(original) && Read(source).Frames.Count == count,
                    "original changed " + extension);
            }

            var png = Path.Combine(root, "single.png");
            WriteFixture(png, new PngBitmapEncoder(), 1);
            Require(!RotateService.RequiresRotationCopy(png), "PNG guard");
            var viewerCache = ImageDecoder.TryLoadFull(png).Bitmap;
            Require(viewerCache is not null, "preloaded viewer image");
            RotateService.SaveRotated(png, 1, out _);
            var forward = Read(png).Frames.Single();
            Require(forward.PixelWidth == 3 && forward.PixelHeight == 2, "forward dimensions");
            CheckPixels(forward, [50, 30, 10, 60, 40, 20]);
            RotateService.SaveRotated(png, -1, out _);
            var restored = Read(png).Frames.Single();
            Require(restored.PixelWidth == 2 && restored.PixelHeight == 3, "round-trip dimensions");
            CheckPixels(restored, [10, 20, 30, 40, 50, 60]);
            GC.KeepAlive(viewerCache);
            Console.WriteLine("PASS GIF/TIFF/JPEG originals preserved and PNG pixel round-trip");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    private static BitmapDecoder Read(string path)
    {
        using var file = File.OpenRead(path);
        return BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
    }

    private static void WriteFixture(string path, BitmapEncoder encoder, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            var pixels = new byte[] { 10, 20, 30, 40, 50, 60 }
                .SelectMany(v => new byte[] { (byte)(v + i), (byte)(v + i), (byte)(v + i), 255 }).ToArray();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 3, 96, 96, PixelFormats.Bgra32, null, pixels, 8)));
        }
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static void CheckPixels(BitmapSource source, byte[] expected)
    {
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var bytes = new byte[expected.Length * 4];
        bitmap.CopyPixels(bytes, bitmap.PixelWidth * 4, 0);
        Require(expected.Select((v, i) => bytes.Skip(i * 4).Take(4).SequenceEqual(new byte[] { v, v, v, 255 })).All(x => x),
            "pixel order/color");
    }
}
