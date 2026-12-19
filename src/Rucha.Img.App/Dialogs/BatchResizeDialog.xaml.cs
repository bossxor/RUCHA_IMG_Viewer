using System.IO;
using System.Windows;
using Microsoft.Win32;
using Rucha.Img.Core;

namespace Rucha.Img.App.Dialogs;

public partial class BatchResizeDialog : Window
{
    private readonly IReadOnlyList<string> _files;
    public int DoneCount { get; private set; }
    public int FailCount { get; private set; }

    public BatchResizeDialog(IReadOnlyList<string> files, string? suggestedOutDir)
    {
        InitializeComponent();
        _files = files;
        FileList.ItemsSource = files.Select(Path.GetFileName).ToList();
        CountText.Text = $"{files.Count}개 파일 · 여러 프레임이 있는 이미지는 첫 프레임만 사본으로 저장합니다.";
        OutDirBox.Text = suggestedOutDir ?? "";
    }

    private void BrowseOut_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "출력 폴더" };
        if (dlg.ShowDialog(this) == true)
            OutDirBox.Text = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Run_Click(object sender, RoutedEventArgs e)
    {
        var outDir = OutDirBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(outDir))
        {
            MessageBox.Show(this, "출력 폴더를 지정하세요.", "일괄 해상도",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int? tw = int.TryParse(WidthBox.Text, out var w) && w > 0 ? w : null;
        int? th = int.TryParse(HeightBox.Text, out var h) && h > 0 ? h : null;
        if (tw is null && th is null)
        {
            MessageBox.Show(this, "가로 또는 세로를 입력하세요.", "일괄 해상도",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(QualityBox.Text, out var q))
            q = 85;
        int? maxBytes = int.TryParse(MaxKbBox.Text, out var kb) && kb > 0 ? kb * 1024 : null;

        var options = new ResizeOptions
        {
            TargetWidth = tw,
            TargetHeight = th,
            KeepAspect = KeepAspectBox.IsChecked == true,
            JpegQuality = q,
            MaxBytes = maxBytes
        };

        try
        {
            Directory.CreateDirectory(outDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"출력 폴더를 열 수 없어요.\n{ex.Message}", "일괄 해상도",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DoneCount = 0;
        FailCount = 0;

        foreach (var path in _files)
        {
            try
            {
                var loaded = ImageDecoder.TryLoadFull(path);
                if (!loaded.Ok || loaded.Bitmap is null)
                {
                    FailCount++;
                    continue;
                }

                var (nw, nh) = ResizeEngine.ComputeSize(loaded.PixelWidth, loaded.PixelHeight, options);
                var scaled = ResizeEngine.Scale(loaded.Bitmap, nw, nh);
                var name = Path.GetFileNameWithoutExtension(path) + "_resized.jpg";
                var dest = Path.Combine(outDir, name);
                ResizeEngine.SaveUnique(scaled, dest, options);
                DoneCount++;
            }
            catch
            {
                FailCount++;
            }
        }

        MessageBox.Show(this, $"완료 {DoneCount} / 실패 {FailCount}", "일괄 해상도",
            MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
    }
}
