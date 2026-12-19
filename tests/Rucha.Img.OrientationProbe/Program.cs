using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rucha.Img.Core;

internal static class Program
{
    private const int SourceWidth = 96;
    private const int SourceHeight = 64;
    private const string OrientationQuery = "/app1/ifd/{ushort=274}";
    private static readonly (char Label, int R, int G, int B)[] Colors =
    [
        ('R', 240, 12, 12), ('G', 12, 240, 12), ('B', 12, 12, 240), ('Y', 240, 240, 12),
    ];

    // Top-left, top-right, bottom-left, bottom-right, after EXIF transform.
    private static readonly (ushort? Tag, string Corners, bool SwapsAxes)[] Cases =
    [
        (null, "RGBY", false),
        (1, "RGBY", false),
        (2, "GRYB", false),
        (3, "YBGR", false),
        (4, "BYRG", false),
        (5, "RBGY", true),
        (6, "BRYG", true),
        (7, "YGBR", true),
        (8, "GYRB", true),
    ];

    [STAThread]
    private static int Main()
    {
        var root = Directory.CreateTempSubdirectory("rucha-orientation-");
        try
        {
            var source = GenerateImage();
            var fixtures = Cases.Select(c => (c.Tag, c.Corners, c.SwapsAxes,
                Path: WriteAndVerifyFixture(root.FullName, source, c.Tag))).ToList();
            Console.WriteLine("FIXTURE all 9 synthetic WIC JPEGs generated; stored tags verified");
            var diagnostic = fixtures.First(f => f.Tag == 6).Path;
            var product = ImageDecoder.TryLoadFull(diagnostic);
            if (!product.Ok)
                Console.WriteLine($"WIC_DIAGNOSTIC product: {Sanitize(product.Error, diagnostic)}");
            DiagnoseStreamRead(diagnostic, FileOptions.None);
            DiagnoseStreamRead(diagnostic, FileOptions.Asynchronous);


            var failures = 0;
            foreach (var fixture in fixtures)
            {
                var label = fixture.Tag?.ToString() ?? "absent";
                var before = File.ReadAllBytes(fixture.Path);
                var expectedW = fixture.SwapsAxes ? SourceHeight : SourceWidth;
                var expectedH = fixture.SwapsAxes ? SourceWidth : SourceHeight;
                var failuresThisImage = new List<string>();
                var full = ImageDecoder.TryLoadFull(fixture.Path);
                var preview = ImageDecoder.TryLoad(fixture.Path, decodePixelWidth: SourceWidth / 2);
                Inspect("full", full, fixture.Corners, expectedW, expectedH, failuresThisImage);
                Inspect("view", preview, fixture.Corners, expectedW / 2, expectedH / 2, failuresThisImage);
                if (full.Ok && full.Bitmap is not null)
                {
                    var options = new ResizeOptions { TargetWidth = 24 };
                    var (w, h) = ResizeEngine.ComputeSize(full.PixelWidth, full.PixelHeight, options);
                    var scaled = ResizeEngine.Scale(full.Bitmap, w, h);
                    foreach (var extension in new[] { "png", "jpg" })
                    {
                        var resized = Path.Combine(root.FullName, $"orientation-{label}-resized.{extension}");
                        ResizeEngine.Save(scaled, resized, options);
                        Inspect($"resize-{extension}", ImageDecoder.TryLoadFull(resized), fixture.Corners, 24,
                            (int)Math.Round(expectedH * (24d / expectedW)), failuresThisImage);
                    }
                    if (fixture.Tag == 6)
                    {
                        var cropped = ResizeEngine.Crop(full.Bitmap, new Int32Rect(0, 0, expectedW, expectedH / 2));
                        var cropPath = Path.Combine(root.FullName, "orientation-6-top-crop.png");
                        ResizeEngine.Save(cropped, cropPath, options);
                        Inspect("crop-copy", ImageDecoder.TryLoadFull(cropPath), "BRBR", expectedW, expectedH / 2,
                            failuresThisImage);
                        var rotated = Path.Combine(root.FullName, "orientation-6-rotated.jpg");
                        RotateService.SaveRotatedCopy(fixture.Path, rotated, quarterTurnsCw: 1);
                        Inspect("rotate-copy", ImageDecoder.TryLoadFull(rotated), "YBGR", SourceWidth, SourceHeight,
                            failuresThisImage);
                    }
                }
                else
                {
                    failuresThisImage.Add("resize not reached because full image did not decode");
                }
                if (!File.ReadAllBytes(fixture.Path).SequenceEqual(before))
                    failuresThisImage.Add("original bytes changed");

                if (failuresThisImage.Count == 0)
                {
                    var extra = fixture.Tag == 6 ? "/crop/rotate copies" : "";
                    Console.WriteLine($"PASS EXIF {label}: {expectedW}x{expectedH} corners={fixture.Corners}; full/view/PNG+JPEG resize{extra}; original unchanged");
                }
                else
                {
                    failures++;
                    Console.WriteLine($"FAIL EXIF {label}: {string.Join("; ", failuresThisImage)}");
                }
            }
            var reusedPath = Path.Combine(root.FullName, "same-path-synthetic.jpg");
            File.Copy(fixtures.First(f => f.Tag == 6).Path, reusedPath);
            var samePathFailures = new List<string>();
            Inspect("same-path before replacement", ImageDecoder.TryLoadFull(reusedPath), "BRYG",
                SourceHeight, SourceWidth, samePathFailures);
            File.Copy(fixtures.First(f => f.Tag == null).Path, reusedPath, overwrite: true);
            Inspect("same-path after replacement", ImageDecoder.TryLoadFull(reusedPath), "RGBY",
                SourceWidth, SourceHeight, samePathFailures);
            if (samePathFailures.Count == 0)
                Console.WriteLine("PASS same-path JPEG replacement reads new pixels and orientation");
            else
            {
                failures++;
                Console.WriteLine($"FAIL same-path JPEG replacement: {string.Join("; ", samePathFailures)}");
            }
            Console.WriteLine($"ORIENTATION_RESULT verified_fixture_count={fixtures.Count} failing_case_count={failures}");
            return failures == 0 ? 0 : 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"FIXTURE_INVALID {error.GetType().Name}: {error.Message}");
            return 2;
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void DiagnoseStreamRead(string path, FileOptions options)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 4096, options);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnDemand);
            var metadata = (BitmapMetadata)decoder.Frames[0].Metadata;
            var tag = metadata.GetQuery(OrientationQuery);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            Console.WriteLine($"WIC_DIAGNOSTIC {options}: tag={tag}; raw={bitmap.PixelWidth}x{bitmap.PixelHeight}");
        }
        catch (Exception error)
        {
            Console.WriteLine($"WIC_DIAGNOSTIC {options}: {error.GetType().Name}; {Sanitize(error.Message, path)}");
        }
    }

    private static string Sanitize(string? message, string path) =>
        (message ?? "none").Replace(path, "[synthetic JPEG]", StringComparison.OrdinalIgnoreCase)
            .Replace(Path.GetDirectoryName(path)!, "[fixture]", StringComparison.OrdinalIgnoreCase);

    private static BitmapSource GenerateImage()
    {
        var bytes = new byte[SourceWidth * SourceHeight * 3];
        for (var y = 0; y < SourceHeight; y++)
        for (var x = 0; x < SourceWidth; x++)
        {
            var c = Colors[(x < SourceWidth / 2 ? 0 : 1) + (y < SourceHeight / 2 ? 0 : 2)];
            var offset = (y * SourceWidth + x) * 3;
            bytes[offset] = (byte)c.B;
            bytes[offset + 1] = (byte)c.G;
            bytes[offset + 2] = (byte)c.R;
        }
        return BitmapSource.Create(SourceWidth, SourceHeight, 96, 96, PixelFormats.Bgr24,
            null, bytes, SourceWidth * 3);
    }

    private static string WriteAndVerifyFixture(string directory, BitmapSource source, ushort? orientation)
    {
        var path = Path.Combine(directory, $"orientation-{orientation?.ToString() ?? "absent"}.jpg");
        var encoder = new JpegBitmapEncoder { QualityLevel = 98 };
        if (orientation.HasValue)
        {
            var metadata = new BitmapMetadata("jpg");
            metadata.SetQuery(OrientationQuery, orientation.Value);
            encoder.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
        }
        else
        {
            encoder.Frames.Add(BitmapFrame.Create(source));
        }
        using (var stream = File.Create(path)) encoder.Save(stream);
        using var saved = File.OpenRead(path);
        var raw = BitmapDecoder.Create(saved, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var native = raw.Frames.Single();
        var metadataReader = native.Metadata as BitmapMetadata;
        var actual = metadataReader?.ContainsQuery(OrientationQuery) == true
            ? metadataReader.GetQuery(OrientationQuery) : null;
        if (orientation.HasValue ? actual is not ushort tag || tag != orientation.Value : actual is not null)
            throw new InvalidOperationException($"Synthetic EXIF {orientation} was not embedded: {actual ?? "absent"}");
        return path;
    }

    private static void Inspect(string stage, ImageLoadResult result, string expectedCorners, int expectedW,
        int expectedH, List<string> failures)
    {
        if (!result.Ok || result.Bitmap is null)
        {
            failures.Add($"{stage}: decoder failed");
            return;
        }
        var actualCorners = ReadCorners(result.Bitmap);
        if (result.PixelWidth != expectedW || result.PixelHeight != expectedH || actualCorners != expectedCorners)
            failures.Add($"{stage}: expected {expectedW}x{expectedH} {expectedCorners}, got {result.PixelWidth}x{result.PixelHeight} {actualCorners}");
    }

    private static string ReadCorners(BitmapSource bitmap)
    {
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr32, null, 0);
        var samples = new[] { (1, 1), (3, 1), (1, 3), (3, 3) };
        return new string(samples.Select(quadrant =>
        {
            var px = new byte[4];
            converted.CopyPixels(new Int32Rect(
                quadrant.Item1 * bitmap.PixelWidth / 4,
                quadrant.Item2 * bitmap.PixelHeight / 4, 1, 1), px, 4, 0);
            return Colors.MinBy(c => Square(c.R - px[2]) + Square(c.G - px[1]) + Square(c.B - px[0])).Label;
        }).ToArray());
    }

    private static int Square(int value) => value * value;
}
