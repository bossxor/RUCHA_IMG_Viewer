using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rucha.Img.Core;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var root = Directory.CreateTempSubdirectory("rucha-wpf-smoke-");
        try
        {
            const int width = 4, height = 3;
            var pixels = Enumerable.Range(0, width * height * 3).Select(value => (byte)(value * 7)).ToArray();
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24,
                null, pixels, width * 3);
            var jpg = Path.Combine(root.FullName, "photo.jpg");
            var png = Path.Combine(root.FullName, "photo.png");
            var resize = new ResizeOptions { TargetWidth = 2, TargetHeight = 2, KeepAspect = false };
            ResizeEngine.Save(source, jpg, resize);
            ResizeEngine.Save(source, png, resize);
            var inputJpg = File.ReadAllBytes(jpg);
            var inputPng = File.ReadAllBytes(png);

            var preferred = Path.Combine(root.FullName, "photo_resized.jpg");
            ResizeEngine.Save(source, preferred, resize);
            var prior = File.ReadAllBytes(preferred);
            foreach (var path in new[] { jpg, png })
            {
                var loaded = ImageDecoder.TryLoadFull(path);
                Check(loaded.Ok && loaded.Bitmap is not null, "native WIC could not open synthetic input");
                var (w, h) = ResizeEngine.ComputeSize(loaded.PixelWidth, loaded.PixelHeight, resize);
                var export = ResizeEngine.SaveUnique(ResizeEngine.Scale(loaded.Bitmap!, w, h), preferred, resize);
                var output = ImageDecoder.TryLoadFull(export);
                Check(output.Ok && output.PixelWidth == 2 && output.PixelHeight == 2, "actual JPEG resize was not 2×2");
            }
            Check(File.Exists(Path.Combine(root.FullName, "photo_resized_2.jpg")), "first output is missing");
            Check(File.Exists(Path.Combine(root.FullName, "photo_resized_3.jpg")), "second output is missing");
            Check(File.ReadAllBytes(preferred).SequenceEqual(prior), "a prior export was overwritten");
            Check(File.ReadAllBytes(jpg).SequenceEqual(inputJpg) && File.ReadAllBytes(png).SequenceEqual(inputPng),
                "the original inputs changed");
            Console.WriteLine("PASS Windows STA/WIC: two same-stem files, prior export preserved, 2×2 JPEGs");

            var cropped = ResizeEngine.Crop(source, new Int32Rect(1, 1, 2, 1));
            var outputPath = Path.Combine(root.FullName, "crop.png");
            ResizeEngine.Save(source, outputPath, resize);
            ResizeEngine.Save(cropped, outputPath, resize);
            var loadedCrop = ImageDecoder.TryLoadFull(outputPath);
            Check(loadedCrop.Ok && loadedCrop.PixelWidth == 2 && loadedCrop.PixelHeight == 1,
                "actual PNG crop overwrite was not 2×1");
            Check(Directory.GetFiles(root.FullName, ".rucha-*.tmp").Length == 0, "staging file was left behind");
            Console.WriteLine("PASS Windows STA/WIC: 2×1 PNG crop and complete overwrite");

            var nextFrame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null,
                pixels.Select(value => (byte)(255 - value)).ToArray(), width * 3);
            foreach (var (fileName, encoder) in new (string, BitmapEncoder)[]
            {
                ("pages.tiff", new TiffBitmapEncoder()),
                ("animation.gif", new GifBitmapEncoder()),
            })
            {
                var multi = Path.Combine(root.FullName, fileName);
                encoder.Frames.Add(BitmapFrame.Create(source));
                encoder.Frames.Add(BitmapFrame.Create(nextFrame));
                using (var stream = File.Create(multi))
                    encoder.Save(stream);
                Check(ImageDecoder.TryGetFrameCount(multi) == 2, $"synthetic {fileName} did not expose two frames");
                var original = File.ReadAllBytes(multi);
                AssertProtectedOverwrite(() => ResizeEngine.Save(cropped, multi, resize));
                Check(File.ReadAllBytes(multi).SequenceEqual(original), $"{fileName} original changed");
                Check(ImageDecoder.TryGetFrameCount(multi) == 2, $"{fileName} lost a frame");

                // The copy target is different from the two-frame source, as in Save As.
                var first = ImageDecoder.TryLoadFull(multi);
                Check(first.Ok && first.Bitmap?.PixelWidth == width, $"{fileName} could not decode first frame");
                var copy = Path.Combine(root.FullName, fileName + "_first.png");
                ResizeEngine.Save(ResizeEngine.Scale(first.Bitmap!, 2, 2), copy, resize);
                var copied = ImageDecoder.TryLoadFull(copy);
                Check(copied.Ok && copied.PixelWidth == 2 && copied.PixelHeight == 2, $"{fileName} copy wrong size");
                Check(ImageDecoder.TryGetFrameCount(copy) == 1 && File.ReadAllBytes(multi).SequenceEqual(original),
                    $"{fileName} copy changed the original or did not encode one frame");
                Console.WriteLine($"PASS Windows STA/WIC: preserve both {fileName} frames and export first-frame copy");
            }

            foreach (var (name, content) in new (string, byte[])[]
            {
                ("empty.png", Array.Empty<byte>()),
                ("not-image.png", new byte[] { 1, 2, 3, 4 }),
            })
            {
                var existing = Path.Combine(root.FullName, name);
                File.WriteAllBytes(existing, content);
                AssertProtectedOverwrite(() => ResizeEngine.Save(cropped, existing, resize));
                Check(File.ReadAllBytes(existing).SequenceEqual(content), $"{name} contents changed");
            }
            var unsupported = Path.Combine(root.FullName, "new.webp");
            try
            {
                ResizeEngine.Save(source, unsupported, resize);
                throw new InvalidOperationException("unsupported WebP save unexpectedly succeeded");
            }
            catch (NotSupportedException) { }
            Check(!File.Exists(unsupported) && Directory.GetFiles(root.FullName, ".rucha-*.tmp").Length == 0,
                "an unsupported encoder left a partial output");
            Console.WriteLine("PASS Windows STA/WIC: empty/unreadable existing files and unsupported output preserved");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FAIL Windows STA/WIC: {error.Message}");
            return 1;
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void AssertProtectedOverwrite(Action overwrite)
    {
        try { overwrite(); }
        catch (InvalidOperationException error) when (error.Message.Contains("덮어쓸 수 없어요", StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidOperationException("unsafe existing output was not rejected before encoding");
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
