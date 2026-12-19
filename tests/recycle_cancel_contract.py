"""Run exact Delete handler and Shell completion code against in-memory substitutes."""
from pathlib import Path
import os
import re
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class RecycleCancelContract(unittest.TestCase):
    def test_shell_cancellation_does_not_change_the_current_image(self):
        native = (ROOT / "src/Rucha.Img.Core/RecycleBin.cs").read_text(encoding="utf-8")
        native, replaced = re.subn(
            r'    \[DllImport\("shell32\.dll", CharSet = CharSet\.Unicode\)\]\s*'
            r'private static extern int SHFileOperation\(ref SHFILEOPSTRUCT lpFileOp\);',
            """    public static bool Aborted;
    public static int Result, Calls;
    private static int SHFileOperation(ref SHFILEOPSTRUCT operation)
    {
        Calls++;
        operation.fAnyOperationsAborted = Aborted;
        return Result;
    }""", native,
        )
        self.assertEqual(replaced, 1)
        self.assertNotIn("DllImport", native)
        # These are local symbols, not System.IO calls or an OS recycler.
        native += """
internal static class File { public static bool Exists(string path) => path == "two"; }
internal static class Path { public static string GetFullPath(string path) => path; }
"""
        main_window = (ROOT / "src/Rucha.Img.App/MainWindow.xaml.cs").read_text(encoding="utf-8")
        handler = main_window.split("private void Delete_Click", 1)[1].split("private void Settings_Click", 1)[0]
        drive = r"""
using System;
using System.Collections.Generic;
using Rucha.Img.Core;
Check("cancel with native zero", true, 0, true, true, 1, 0, 0);
Check("cancel without app confirmation", true, 0, false, true, 1, 0, 0);
Check("preconfirmation No", false, 0, true, false, 0, 0, 0);
Check("success exactly once", false, 0, true, true, 1, 1, 0);
Check("native nonzero error", false, 5, true, true, 1, 0, 1);

static void Check(string label, bool aborted, int result, bool confirm, bool yes, int calls, int changes, int errors)
{
    RecycleBin.Aborted = aborted;
    RecycleBin.Result = result;
    RecycleBin.Calls = 0;
    MessageBox.Prompts = MessageBox.Errors = 0;
    MessageBox.Response = yes ? MessageBoxResult.Yes : MessageBoxResult.No;
    var w = new WindowStub(confirm);
    w.Delete();
    string expected = changes == 0 ? "1:onetwothree:show two:0:0" : "1:onethree:show three:1:1";
    if (w.Snapshot != expected || RecycleBin.Calls != calls || MessageBox.Errors != errors ||
        MessageBox.Prompts != (confirm ? 1 : 0))
        throw new Exception($"{label}: expected {expected}, actual {w.Snapshot}; shell={RecycleBin.Calls}, errors={MessageBox.Errors}");
    Console.WriteLine("PASS " + label);
}

sealed class WindowStub(bool confirm)
{
    private readonly Settings _settings = new(confirm);
    private readonly Session _session = new();
    private object? _fullBitmap = new();
    private readonly Control ViewImage = new();
    private readonly Control EmptyHint = new();
    private readonly Control StatusText = new() { Text = "show two" };
    private int rebuilt, reloaded;
    public string Snapshot => $"{_session.Index}:{string.Concat(_session.Files)}:{StatusText.Text}:{rebuilt}:{reloaded}";
    public void Delete() => Delete_Click(this, new RoutedEventArgs());
    private void StopSlideshow() {}
    private void ExitCropMode(bool apply) => StatusText.Text = "show " + _session.CurrentPath;
    private void RebuildFilmstrip() => rebuilt++;
    private void LoadCurrent(bool skipCorrupt) { reloaded++; StatusText.Text = "show " + _session.CurrentPath; }
    private void Delete_ClickHANDLER
}

sealed class Session
{
    public int Index => 1;
    public List<string> Files { get; } = new() { "one", "two", "three" };
    public string CurrentPath => Files[Index];
    public bool RemoveCurrent() { Files.RemoveAt(Index); return true; }
}
record Settings(bool ConfirmDelete);
sealed class Control { public object? Source; public Visibility Visibility; public string? Text; }
sealed class RoutedEventArgs {}
enum Visibility { Visible }
enum MessageBoxResult { Yes, No }
enum MessageBoxButton { YesNo, OK }
enum MessageBoxImage { Question, Error }
static class MessageBox
{
    public static MessageBoxResult Response;
    public static int Prompts, Errors;
    public static MessageBoxResult Show(object owner, string text, string caption,
        MessageBoxButton buttons, MessageBoxImage image)
    {
        if (image == MessageBoxImage.Question) Prompts++;
        if (image == MessageBoxImage.Error) Errors++;
        return Response;
    }
}
""".replace("HANDLER", handler)
        with tempfile.TemporaryDirectory(prefix="rucha-recycle-cancel-") as work:
            path = Path(work)
            (path / "Test.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
</Project>""", encoding="utf-8")
            (path / "RecycleBin.cs").write_text(native, encoding="utf-8")
            (path / "Program.cs").write_text(drive, encoding="utf-8")
            result = subprocess.run(
                [os.environ.get("DOTNET_EXE", "dotnet"), "run", "--project", str(path / "Test.csproj"), "-p:NuGetAudit=false"],
                capture_output=True, text=True, timeout=90,
            )
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(result.stdout.count("PASS "), 5, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
