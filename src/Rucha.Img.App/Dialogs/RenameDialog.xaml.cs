using System.IO;
using System.Windows;

namespace Rucha.Img.App.Dialogs;

public partial class RenameDialog : Window
{
    public string? NewFileName { get; private set; }

    public RenameDialog(string currentName)
    {
        InitializeComponent();
        NameBox.Text = currentName;
        NameBox.Select(0, Path.GetFileNameWithoutExtension(currentName).Length);
        Loaded += (_, _) => NameBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show(this, "올바른 파일 이름을 입력하세요.", "이름 변경",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        NewFileName = name;
        DialogResult = true;
    }
}
