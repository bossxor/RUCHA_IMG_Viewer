"""Source checks for WPF multiframe save wiring; codecs run natively in the STA smoke."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "src" / "Rucha.Img.App"
CORE = ROOT / "src" / "Rucha.Img.Core"


class MultiframeSaveContract(unittest.TestCase):
    def test_resize_and_crop_share_destination_protection(self):
        engine = (CORE / "ResizeEngine.cs").read_text(encoding="utf-8")
        save = engine.split("public static void Save(", 1)[1].split("public static string SaveUnique", 1)[0]
        self.assertIn("CanReplaceWithSingleFrame", save)
        self.assertLess(save.index("CanReplaceWithSingleFrame"), save.index("ImageOutput.Write"))
        code = (APP / "MainWindow.xaml.cs").read_text(encoding="utf-8")
        crop = code.split("private void ApplyCrop", 1)[1].split("private void Batch_Click", 1)[0]
        resize = code.split("private void Resize_Click", 1)[1].split("private void RebuildFilmstrip", 1)[0]
        self.assertIn("ResizeEngine.Save(cropped", crop)
        self.assertIn("ResizeEngine.SaveWithWarning(scaled", resize)

    def test_resize_dialog_does_not_offer_overwrite_when_copy_only(self):
        dialog = APP / "Dialogs" / "ResizeDialog"
        tree = ET.parse(dialog.with_suffix(".xaml"))
        overwrite = next(e for e in tree.iter() if e.attrib.get("Click") == "Overwrite_Click")
        self.assertEqual(overwrite.attrib.get("{http://schemas.microsoft.com/winfx/2006/xaml}Name"), "OverwriteButton")
        code = (dialog.parent / "ResizeDialog.xaml.cs").read_text(encoding="utf-8")
        self.assertIn("OverwriteButton.Visibility = Visibility.Collapsed", code)
        self.assertIn("SaveAsButton.IsDefault = true", code)
        self.assertIn("첫 프레임", code)


if __name__ == "__main__":
    unittest.main()
