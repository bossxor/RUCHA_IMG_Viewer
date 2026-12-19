"""Source contract checks; run WPF interaction on Windows separately."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / "src" / "Rucha.Img.App"


class RotateFrontendContract(unittest.TestCase):
    def test_buttons_expose_accessible_names(self):
        tree = ET.parse(ROOT / "MainWindow.xaml")
        buttons = [e for e in tree.iter() if e.attrib.get("Click") in
                   ("RotateLeft_Click", "RotateRight_Click")]
        self.assertEqual(len(buttons), 2)
        self.assertEqual(len({b.attrib["AutomationProperties.Name"] for b in buttons}), 2)

    def test_repeat_guard_and_confirmation_precede_write(self):
        cs = (ROOT / "MainWindow.xaml.cs").read_text(encoding="utf-8")
        keyboard = cs.split("private void Window_KeyDown", 1)[1]
        self.assertLess(keyboard.index("e.IsRepeat"), keyboard.index("RotateAndSave(-1)"))
        rotate = cs.split("private void RotateAndSave", 1)[1].split("private void Copy_Click", 1)[0]
        self.assertLess(rotate.index("ShowDialog(this) != true"), rotate.index("SaveRotatedCopy("))
        self.assertLess(rotate.index("MessageBoxResult.No"), rotate.index("RotateService.SaveRotated("))
        self.assertLess(rotate.index("!= MessageBoxResult.Yes"), rotate.index("RotateService.SaveRotated("))


if __name__ == "__main__":
    unittest.main()
