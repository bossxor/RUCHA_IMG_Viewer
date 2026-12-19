using Rucha.Img.Core;

var failures = 0;
Run("two same-stem files and an existing export all keep their contents", root =>
{
    var preferred = Path.Combine(root, "photo_resized.jpg");
    File.WriteAllText(preferred, "prior export");
    var first = ImageOutput.WriteUnique(preferred, stream => Write(stream, "jpg input"));
    var second = ImageOutput.WriteUnique(preferred, stream => Write(stream, "png input"));
    Check(first == Path.Combine(root, "photo_resized_2.jpg"), "first collision did not receive _2");
    Check(second == Path.Combine(root, "photo_resized_3.jpg"), "second collision did not receive _3");
    Check(File.ReadAllText(preferred) == "prior export", "earlier export was replaced");
    Check(File.ReadAllText(first) == "jpg input", "first new output was lost");
    Check(File.ReadAllText(second) == "png input", "second new output was lost");
    Check(Directory.GetFiles(root).Length == 3, "unexpected staging file left");
});
Run("encoder failure after writing preserves explicit overwrite target", root =>
{
    var target = Path.Combine(root, "original.png");
    File.WriteAllText(target, "original");
    ExpectEncodingError(() => ImageOutput.Write(target, stream =>
    {
        Write(stream, "partial");
        throw new InvalidOperationException("synthetic encoder failure");
    }));
    Check(File.ReadAllText(target) == "original", "target changed despite encode failure");
    Check(Directory.GetFiles(root).Length == 1, "failed encode left a staging file");
});
Run("failed new export never leaves a partial visible image", root =>
{
    var target = Path.Combine(root, "new.jpg");
    ExpectEncodingError(() => ImageOutput.WriteUnique(target, stream =>
    {
        Write(stream, "partial");
        throw new InvalidOperationException("synthetic encoder failure");
    }));
    Check(Directory.GetFiles(root).Length == 0, "failed export left a visible file");
});
Run("explicit overwrite publishes only the complete ordered payload", root =>
{
    var target = Path.Combine(root, "image.png");
    File.WriteAllText(target, "before");
    ImageOutput.Write(target, stream =>
    {
        Write(stream, "after ");
        Write(stream, "complete");
    });
    Check(File.ReadAllText(target) == "after complete", "output did not replace the target");
    Check(Directory.GetFiles(root).Length == 1, "successful encode left a staging file");
});
Run("simultaneous batch exports cannot overwrite one another", root =>
{
    var target = Path.Combine(root, "same.jpg");
    using var ready = new Barrier(2);
    Task<string> Save(string text) => Task.Run(() => ImageOutput.WriteUnique(target, stream =>
    {
        Write(stream, text);
        Check(ready.SignalAndWait(TimeSpan.FromSeconds(5)), "exports did not overlap");
    }));
    var a = Save("first");
    var b = Save("second");
    Task.WaitAll(a, b);
    Check(a.Result != b.Result, "both saves claimed the same path");
    Check(File.ReadAllText(a.Result) == "first", "first save lost");
    Check(File.ReadAllText(b.Result) == "second", "second save lost");
    Check(Directory.GetFiles(root).Length == 2, "unexpected staging file left");
});
Run("startup accepts just a filename in the current folder", root =>
{
    var old = Environment.CurrentDirectory;
    try
    {
        Environment.CurrentDirectory = root;
        File.WriteAllText("photo.png", "fixture");
        using var session = new FolderSession();
        Check(session.Open("photo.png"), "valid relative file rejected");
        Check(session.CurrentPath == Path.Combine(root, "photo.png"), "current image is not absolute");
    }
    finally { Environment.CurrentDirectory = old; }
});
Run("renaming keeps the selected image at its proper sorted position", root =>
{
    foreach (var sort in new[] { FolderSort.NameAsc, FolderSort.NameDesc })
    {
        var first = Path.Combine(root, "a.png");
        var middle = Path.Combine(root, "b.png");
        var last = Path.Combine(root, "z.png");
        File.WriteAllText(first, "a");
        File.WriteAllText(middle, "b");
        using var session = new FolderSession();
        Check(session.Open(first, sort), "open failed");
        File.Move(first, last);
        Check(session.ReplaceCurrentPath(last), "rename notification failed");
        Check(session.CurrentPath == last, "selection was lost");
        Check(session.Files.SequenceEqual(sort == FolderSort.NameAsc ? new[] {middle, last} : new[] {last, middle}),
            "filmstrip order is stale after rename: " + sort);
        Check(session.TryMove(sort == FolderSort.NameAsc ? -1 : 1) && session.CurrentPath == middle,
            "adjacent image is unreachable after rename");
        File.Delete(last);
    }
});
return failures == 0 ? 0 : 1;

void Run(string name, Action<string> body)
{
    var root = Directory.CreateTempSubdirectory("rucha-output-");
    try
    {
        body(root.FullName);
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {error.Message}");
    }
    finally
    {
        root.Delete(recursive: true);
    }
}

static void Write(Stream stream, string text) =>
    stream.Write(System.Text.Encoding.UTF8.GetBytes(text));

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectEncodingError(Action body)
{
    try { body(); }
    catch (InvalidOperationException error) when (error.Message == "synthetic encoder failure") { return; }
    throw new InvalidOperationException("encoder failure was not propagated");
}
