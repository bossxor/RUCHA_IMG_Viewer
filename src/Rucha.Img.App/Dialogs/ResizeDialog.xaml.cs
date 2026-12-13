using System.Windows;
using System.Windows.Controls;
using Rucha.Img.Core;

namespace Rucha.Img.App.Dialogs;

public partial class ResizeDialog : Window
{
    private readonly int _srcW;
    private readonly int _srcH;
    private bool _syncing;

    public ResizeOptions? ResultOptions { get; private set; }
    public bool Overwrite { get; private set; }

    public ResizeDialog(int srcW, int srcH, string path)
    {
        InitializeComponent();
        _srcW = srcW;
        _srcH = srcH;
        SourceInfo.Text = $"{System.IO.Path.GetFileName(path)}  ·  {srcW}×{srcH}";
        WidthBox.Text = srcW.ToString();
        HeightBox.Text = srcH.ToString();
        WidthBox.TextChanged += (_, _) => SyncFromWidth();
        HeightBox.TextChanged += (_, _) => SyncFromHeight();
        PresetBox.SelectionChanged += PresetBox_OnSelectionChanged;
    }

    private void PresetBox_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PresetBox.SelectedItem is not ComboBoxItem item)
            return;
        var tag = item.Tag as string;
        if (string.IsNullOrEmpty(tag) || !int.TryParse(tag, out var w))
            return;
        _syncing = true;
        WidthBox.Text = w.ToString();
        if (KeepAspectBox.IsChecked == true)
            HeightBox.Text = Math.Max(1, (int)Math.Round(_srcH * (w / (double)_srcW))).ToString();
        _syncing = false;
    }

    private void SyncFromWidth()
    {
        if (_syncing || KeepAspectBox.IsChecked != true)
            return;
        if (!int.TryParse(WidthBox.Text, out var w) || w <= 0)
            return;
        _syncing = true;
        HeightBox.Text = Math.Max(1, (int)Math.Round(_srcH * (w / (double)_srcW))).ToString();
        _syncing = false;
    }

    private void SyncFromHeight()
    {
        if (_syncing || KeepAspectBox.IsChecked != true)
            return;
        if (!int.TryParse(HeightBox.Text, out var h) || h <= 0)
            return;
        _syncing = true;
        WidthBox.Text = Math.Max(1, (int)Math.Round(_srcW * (h / (double)_srcH))).ToString();
        _syncing = false;
    }

    private bool TryBuildOptions()
    {
        if (!int.TryParse(WidthBox.Text, out var w) || w <= 0
            || !int.TryParse(HeightBox.Text, out var h) || h <= 0)
        {
            MessageBox.Show(this, "가로·세로를 확인하세요.", "해상도 변경",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (!int.TryParse(QualityBox.Text, out var q))
            q = 90;

        int? maxBytes = null;
        if (int.TryParse(MaxKbBox.Text, out var kb) && kb > 0)
            maxBytes = kb * 1024;

        ResultOptions = new ResizeOptions
        {
            TargetWidth = w,
            TargetHeight = h,
            KeepAspect = KeepAspectBox.IsChecked == true,
            JpegQuality = q,
            MaxBytes = maxBytes
        };
        return true;
    }

    private void Overwrite_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildOptions())
            return;
        Overwrite = true;
        DialogResult = true;
    }

    private void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildOptions())
            return;
        Overwrite = false;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
