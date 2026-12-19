"""Exercise the production Delete switch arm with synthetic keys, no OS recycler."""
from pathlib import Path
import os
import re
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class DeleteKeyContract(unittest.TestCase):
    def test_one_action_per_physical_press_and_every_event_is_handled(self):
        source = (ROOT / "src/Rucha.Img.App/MainWindow.xaml.cs").read_text(encoding="utf-8")
        handler = source.split("private void Window_KeyDown", 1)[1]
        arm = re.search(r"case Key\.Delete:\n(?P<body>.*?)\n\s*case Key\.F2:", handler, re.S)
        self.assertIsNotNone(arm)

        # Compile the actual narrow key branch against an in-memory counter, not
        # a WPF window or the file/recycle handlers. This keeps the test non-destructive.
        with tempfile.TemporaryDirectory(prefix="rucha-delete-key-") as tmp:
            work = Path(tmp)
            (work / "Test.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework></PropertyGroup>
</Project>""", encoding="utf-8")
            (work / "Program.cs").write_text("""
using System;
int actions = 0;
void Delete_Click(object sender, KeyInput input) => actions++;
bool Dispatch(bool repeated)
{
    var sender = new object();
    var e = new KeyInput { IsRepeat = repeated };
    switch (e.Key)
    {
        case Key.Delete:
BODY
    }
    return e.Handled;
}
int presses = 0;
foreach (bool repeated in new[] { false, true, true, true, false, true, false, true })
{
    if (!repeated) presses++;
    if (!Dispatch(repeated) || actions != presses)
    {
        Console.WriteLine($"repeat={repeated}, expected={presses}, actual={actions}");
        return 1;
    }
}
Console.WriteLine("PASS 3 physical presses, 5 repeats, 3 actions, all handled");
return 0;

enum Key { Delete }
class KeyInput
{
    public Key Key => Key.Delete;
    public bool IsRepeat { get; set; }
    public bool Handled { get; set; }
}
""".replace("BODY", arm.group("body")), encoding="utf-8")
            dotnet = os.environ.get("DOTNET_EXE", "dotnet")
            completed = subprocess.run(
                [dotnet, "run", "--project", str(work / "Test.csproj"), "-p:NuGetAudit=false"],
                capture_output=True, text=True, timeout=90,
            )
            self.assertEqual(completed.returncode, 0, completed.stdout + completed.stderr)
            self.assertIn("PASS 3 physical presses, 5 repeats, 3 actions", completed.stdout)


if __name__ == "__main__":
    unittest.main()
