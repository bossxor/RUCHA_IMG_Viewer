using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Rucha.Img.App.Dialogs;
using Rucha.Img.Core;

namespace Rucha.Img.App;

public partial class MainWindow : Window
{
    private readonly FolderSession _session = new();
    private readonly ThumbnailCache _thumbs = new();
    private readonly DispatcherTimer _slideTimer = new();
    private readonly List<Border> _thumbBorders = new();
    private AppSettings _settings = AppSettings.Load();
    private CancellationTokenSource? _thumbCts;

    private BitmapSource? _fullBitmap;
    private int _fullW;
    private int _fullH;
    private long _fileBytes;
    private double _zoom = 1;
    private bool _fitMode = true;
    private bool _fullscreen;
    private WindowState _prevState;
    private WindowStyle _prevStyle;
    private ResizeMode _prevResize;
    private Point _panStart;
    private bool _panning;
    private DateTime _lastWatcherUtc = DateTime.MinValue;

    private bool _stripVisible = true;
    private bool _cropMode;
    private bool _cropDragging;
    private Point _cropStart;
    private Rect _cropBox;

    public MainWindow()
    {
        InitializeComponent();
        ApplySettingsToRuntime();
        _session.CurrentFileChangedExternally += (_, _) =>
            Dispatcher.BeginInvoke(new Action(OnExternalChange));
        _slideTimer.Tick += (_, _) => Move(1);
        Loaded += (_, _) =>
        {
            TryOpenStartupArgs();
            if (_session.CurrentPath is null && _settings.RecentFiles.Count > 0
                && File.Exists(_settings.RecentFiles[0]))
            {
                // keep empty until user opens — optional auto-recent skipped (YAGNI)
            }
        };
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _slideTimer.Stop();
        _thumbCts?.Cancel();
        _settings.FilmstripVisible = _stripVisible;
        _settings.Save();
        _session.Dispose();
        base.OnClosing(e);
    }

    private void ApplySettingsToRuntime()
    {
        _session.WrapAround = _settings.WrapAround;
        _slideTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.5, _settings.SlideshowSeconds));
        _thumbs.MaxBytes = Math.Max(20, _settings.ThumbCacheMb) * 1024L * 1024L;
        _stripVisible = _settings.FilmstripVisible;
        FilmstripHost.Visibility = _stripVisible ? Visibility.Visible : Visibility.Collapsed;
        try
        {
            CanvasBorder.Background = new SolidColorBrush(_settings.ParseCanvasColor());
        }
        catch
        {
            CanvasBorder.Background = (Brush)FindResource("CanvasBrush");
        }
    }

    private void TryOpenStartupArgs()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && File.Exists(args[1]))
            OpenPath(args[1]);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "이미지|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp|모든 파일|*.*"
        };
        if (dlg.ShowDialog(this) == true)
            OpenPath(dlg.FileName);
    }

    private void OpenPath(string path)
    {
        StopSlideshow();
        ExitCropMode(apply: false);
        if (!_session.Open(path, _settings.Sort))
        {
            StatusText.Text = "지원하지 않는 파일이거나 열 수 없습니다.";
            return;
        }

        _settings.AddRecent(path);
        _settings.Save();
        RebuildFilmstrip();
        LoadCurrent(skipCorrupt: false);
    }

    private void LoadCurrent(bool skipCorrupt)
    {
        var path = _session.CurrentPath;
        if (path is null)
        {
            ViewImage.Source = null;
            EmptyHint.Visibility = Visibility.Visible;
            StatusText.Text = "열린 이미지 없음.";
            return;
        }

        var full = ImageDecoder.TryLoadFull(path);
        if (!full.Ok || full.Bitmap is null)
        {
            StatusText.Text = $"로드 실패: {full.Error}";
            if (skipCorrupt && _session.TryMove(1))
            {
                LoadCurrent(true);
                return;
            }

            ViewImage.Source = null;
            EmptyHint.Visibility = Visibility.Visible;
            HighlightFilmstrip();
            return;
        }

        _fullBitmap = full.Bitmap;
        _fullW = full.PixelWidth;
        _fullH = full.PixelHeight;
        _fileBytes = full.FileBytes;

        var screenW = Math.Max(800, (int)SystemParameters.PrimaryScreenWidth);
        BitmapSource shown = full.Bitmap;
        if (full.PixelWidth > screenW * 2)
        {
            var display = ImageDecoder.TryLoad(path, screenW * 2);
            if (display.Ok && display.Bitmap is not null)
                shown = display.Bitmap;
        }

        ViewImage.Source = shown;
        EmptyHint.Visibility = Visibility.Collapsed;
        _fitMode = true;
        Dispatcher.BeginInvoke(new Action(ApplyFitZoom), DispatcherPriority.Loaded);
        UpdateStatus();
        HighlightFilmstrip();
        ScrollFilmToCurrent();
    }

    private void UpdateStatus()
    {
        var path = _session.CurrentPath;
        if (path is null)
            return;
        var name = Path.GetFileName(path);
        var idx = _session.Index + 1;
        var total = _session.Files.Count;
        var kb = _fileBytes / 1024.0;
        var extra = _slideTimer.IsEnabled ? "  ·  슬라이드" : "";
        if (_cropMode)
            extra += "  ·  크롭(드래그 후 Enter)";
        StatusText.Text =
            $"{name}  ·  {_fullW}×{_fullH}  ·  {kb:0.#} KB  ·  {idx}/{total}  ·  줌 {(_zoom * 100):0}%{extra}";
    }

    private void ApplyFitZoom()
    {
        if (ViewImage.Source is not BitmapSource src)
            return;

        ViewHost.UpdateLayout();
        var availW = Math.Max(1, ViewHost.ActualWidth - 8);
        var availH = Math.Max(1, ViewHost.ActualHeight - 8);
        var bw = src.Width;
        var bh = src.Height;
        if (bw <= 0 || bh <= 0)
            return;

        _zoom = Math.Min(availW / bw, availH / bh);
        if (double.IsNaN(_zoom) || double.IsInfinity(_zoom) || _zoom <= 0)
            _zoom = 1;
        if (_zoom > 1)
            _zoom = 1;
        ZoomScale.ScaleX = ZoomScale.ScaleY = _zoom;
        PanOffset.X = PanOffset.Y = 0;
        UpdateStatus();
    }

    private void ApplyZoom(double zoom)
    {
        _fitMode = false;
        _zoom = Math.Clamp(zoom, 0.05, 16);
        ZoomScale.ScaleX = ZoomScale.ScaleY = _zoom;
        UpdateStatus();
    }

    private void Prev_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void Next_Click(object sender, RoutedEventArgs e) => Move(1);

    private void Move(int delta)
    {
        ExitCropMode(apply: false);
        if (!_session.TryMove(delta))
            return;
        LoadCurrent(skipCorrupt: true);
    }

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        _fitMode = true;
        ApplyFitZoom();
    }

    private void Actual_Click(object sender, RoutedEventArgs e) => ApplyZoom(1);
    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (!_fullscreen)
        {
            _prevState = WindowState;
            _prevStyle = WindowStyle;
            _prevResize = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            _fullscreen = true;
        }
        else
        {
            WindowStyle = _prevStyle;
            ResizeMode = _prevResize;
            WindowState = _prevState;
            _fullscreen = false;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_fitMode)
                ApplyFitZoom();
        }));
    }

    private void StripToggle_Click(object sender, RoutedEventArgs e)
    {
        _stripVisible = !_stripVisible;
        FilmstripHost.Visibility = _stripVisible ? Visibility.Visible : Visibility.Collapsed;
        _settings.FilmstripVisible = _stripVisible;
        if (_fitMode)
            Dispatcher.BeginInvoke(new Action(ApplyFitZoom), DispatcherPriority.Loaded);
    }

    private void Slideshow_Click(object sender, RoutedEventArgs e) => ToggleSlideshow();

    private void ToggleSlideshow()
    {
        if (_slideTimer.IsEnabled)
            StopSlideshow();
        else
        {
            if (_session.Files.Count == 0)
                return;
            ExitCropMode(apply: false);
            _session.WrapAround = true;
            _slideTimer.Start();
            SlideBtn.Content = "정지";
            UpdateStatus();
        }
    }

    private void StopSlideshow()
    {
        if (!_slideTimer.IsEnabled)
            return;
        _slideTimer.Stop();
        SlideBtn.Content = "슬라이드";
        UpdateStatus();
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e) => RotateAndSave(-1);
    private void RotateRight_Click(object sender, RoutedEventArgs e) => RotateAndSave(1);

    private void RotateAndSave(int quarterTurnsCw)
    {
        var source = _session.CurrentPath;
        if (source is null)
            return;
        StopSlideshow();
        try
        {
            if (RotateService.RequiresRotationCopy(source))
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "회전 사본 저장 (현재 표시 이미지, 원본 유지)",
                    Filter = "PNG 이미지|*.png",
                    DefaultExt = ".png",
                    AddExtension = true,
                    FileName = System.IO.Path.GetFileNameWithoutExtension(source) + "-rotated.png",
                };
                if (dialog.ShowDialog(this) != true)
                    return;
                ExitCropMode(apply: false);
                RotateService.SaveRotatedCopy(source, dialog.FileName, quarterTurnsCw);
                StatusText.Text = "현재 표시 이미지를 회전한 사본을 저장했습니다. 원본은 그대로입니다.";
                return;
            }
            var direction = quarterTurnsCw < 0 ? "반시계" : "시계";
            if (MessageBox.Show(this,
                    $"‘{System.IO.Path.GetFileName(source)}’ 원본을 {direction} 방향으로 회전하여 저장할까요?",
                    "원본 회전 저장", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes)
                return;
            ExitCropMode(apply: false);
            RotateService.SaveRotated(source, quarterTurnsCw, out _);
            LoadCurrent(skipCorrupt: false);
            StatusText.Text += "  ·  회전 저장";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "회전 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_fullBitmap is null)
            return;
        try
        {
            Clipboard.SetImage(_fullBitmap);
            StatusText.Text += "  ·  클립보드 복사";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "복사 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (_session.CurrentPath is null)
            return;
        StopSlideshow();
        var current = Path.GetFileName(_session.CurrentPath);
        var dlg = new RenameDialog(current) { Owner = this };
        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.NewFileName))
            return;

        try
        {
            var dir = Path.GetDirectoryName(_session.CurrentPath)!;
            var dest = Path.Combine(dir, dlg.NewFileName);
            if (!Path.HasExtension(dest))
                dest += Path.GetExtension(_session.CurrentPath);
            if (File.Exists(dest))
            {
                MessageBox.Show(this, "같은 이름이 이미 있습니다.", "이름 변경",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            File.Move(_session.CurrentPath, dest);
            _session.ReplaceCurrentPath(dest);
            _settings.AddRecent(dest);
            _settings.Save();
            RebuildFilmstrip();
            LoadCurrent(skipCorrupt: false);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "이름 변경 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_session.CurrentPath is null)
            return;
        StopSlideshow();
        ExitCropMode(apply: false);

        if (_settings.ConfirmDelete)
        {
            var r = MessageBox.Show(this, "휴지통으로 보낼까요?", "삭제",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes)
                return;
        }

        try
        {
            var path = _session.CurrentPath;
            if (!RecycleBin.Send(path))
                return;
            var still = _session.RemoveCurrent();
            RebuildFilmstrip();
            if (still)
                LoadCurrent(skipCorrupt: true);
            else
            {
                _fullBitmap = null;
                ViewImage.Source = null;
                EmptyHint.Visibility = Visibility.Visible;
                StatusText.Text = "삭제됨. 열린 이미지 없음.";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "삭제 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        StopSlideshow();
        var dlg = new SettingsDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() != true)
            return;

        _settings = dlg.Settings;
        _settings.Save();
        ApplySettingsToRuntime();

        try
        {
            var exe = Environment.ProcessPath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
            AssocHelper.SetAssociations(_settings.AssociationsEnabled, exe);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "확장자 연결 변경 실패: " + ex.Message, "설정",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (_session.CurrentPath is not null)
        {
            var cur = _session.CurrentPath;
            OpenPath(cur);
        }
    }

    private void Crop_Click(object sender, RoutedEventArgs e)
    {
        if (_fullBitmap is null)
            return;
        if (_cropMode)
        {
            ExitCropMode(apply: false);
            return;
        }

        StopSlideshow();
        _cropMode = true;
        CropLayer.IsHitTestVisible = true;
        CropRect.Visibility = Visibility.Collapsed;
        CropBtn.Content = "크롭취소";
        _fitMode = true;
        ApplyFitZoom();
        UpdateStatus();
    }

    private void ExitCropMode(bool apply)
    {
        if (apply)
            ApplyCrop();

        _cropMode = false;
        _cropDragging = false;
        CropLayer.IsHitTestVisible = false;
        CropRect.Visibility = Visibility.Collapsed;
        CropBtn.Content = "크롭";
        UpdateStatus();
    }

    private void ApplyCrop()
    {
        if (_fullBitmap is null || _session.CurrentPath is null || ViewImage.Source is not BitmapSource shown)
            return;
        if (_cropBox.Width < 2 || _cropBox.Height < 2)
            return;

        var imgPos = ViewImage.TranslatePoint(new Point(0, 0), ViewHost);
        var dispW = shown.Width * _zoom;
        var dispH = shown.Height * _zoom;
        var centerX = imgPos.X + shown.Width / 2 + PanOffset.X;
        var centerY = imgPos.Y + shown.Height / 2 + PanOffset.Y;
        var left = centerX - dispW / 2;
        var top = centerY - dispH / 2;

        var nx = (_cropBox.X - left) / dispW;
        var ny = (_cropBox.Y - top) / dispH;
        var nw = _cropBox.Width / dispW;
        var nh = _cropBox.Height / dispH;

        var x = (int)Math.Round(nx * _fullW);
        var y = (int)Math.Round(ny * _fullH);
        var w = (int)Math.Round(nw * _fullW);
        var h = (int)Math.Round(nh * _fullH);
        if (w < 1 || h < 1)
            return;

        var cropped = ResizeEngine.Crop(_fullBitmap, new Int32Rect(x, y, w, h));
        var srcPath = _session.CurrentPath;
        var save = new SaveFileDialog
        {
            Title = ImageDecoder.TryGetFrameCount(srcPath) > 1
                ? "첫 프레임의 크롭 사본 저장"
                : "크롭 저장",
            Filter = "JPEG|*.jpg|PNG|*.png",
            FileName = Path.GetFileNameWithoutExtension(srcPath) + "_crop.jpg"
        };
        if (save.ShowDialog(this) != true)
            return;

        try
        {
            ResizeEngine.Save(cropped, save.FileName, new ResizeOptions { JpegQuality = 92 });
            OpenPath(save.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "크롭 저장 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Batch_Click(object sender, RoutedEventArgs e)
    {
        if (_session.Files.Count == 0)
            return;
        StopSlideshow();
        ExitCropMode(apply: false);
        var dir = Path.GetDirectoryName(_session.CurrentPath);
        var suggested = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "resized");
        var dlg = new BatchResizeDialog(_session.Files.ToList(), suggested) { Owner = this };
        dlg.ShowDialog();
    }

    private void Resize_Click(object sender, RoutedEventArgs e)
    {
        if (_fullBitmap is null || _session.CurrentPath is null)
            return;

        StopSlideshow();
        ExitCropMode(apply: false);

        var dlg = new ResizeDialog(_fullW, _fullH, _session.CurrentPath) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultOptions is null)
            return;

        var (w, h) = ResizeEngine.ComputeSize(_fullW, _fullH, dlg.ResultOptions);
        var scaled = ResizeEngine.Scale(_fullBitmap, w, h);
        var srcPath = _session.CurrentPath;
        string outPath;

        if (dlg.Overwrite)
        {
            var confirm = MessageBox.Show(this, "원본을 덮어쓸까요?", "해상도 변경",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes)
                return;
            outPath = srcPath;
        }
        else
        {
            var save = new SaveFileDialog
            {
                Filter = "JPEG|*.jpg|PNG|*.png|BMP|*.bmp",
                FileName = Path.GetFileNameWithoutExtension(srcPath) + "_resized.jpg"
            };
            if (save.ShowDialog(this) != true)
                return;
            outPath = save.FileName;
        }

        try
        {
            var warn = ResizeEngine.SaveWithWarning(scaled, outPath, dlg.ResultOptions);
            if (warn is not null)
                MessageBox.Show(this, warn, "해상도 변경", MessageBoxButton.OK, MessageBoxImage.Information);
            OpenPath(outPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "저장 실패", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RebuildFilmstrip()
    {
        _thumbCts?.Cancel();
        _thumbCts = new CancellationTokenSource();
        var token = _thumbCts.Token;
        FilmPanel.Children.Clear();
        _thumbBorders.Clear();

        for (var i = 0; i < _session.Files.Count; i++)
        {
            var index = i;
            var border = new Border
            {
                Width = 72,
                Height = 72,
                Margin = new Thickness(3, 0, 3, 0),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Background = (Brush)FindResource("CanvasBrush"),
                CornerRadius = new CornerRadius(4),
                Cursor = Cursors.Hand,
                Tag = index
            };
            var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(2) };
            border.Child = img;
            border.MouseLeftButtonDown += (_, e) =>
            {
                if (_session.TryGoTo(index))
                {
                    ExitCropMode(apply: false);
                    LoadCurrent(skipCorrupt: false);
                }
                e.Handled = true;
            };
            FilmPanel.Children.Add(border);
            _thumbBorders.Add(border);
        }

        _ = LoadThumbsAsync(token);
        HighlightFilmstrip();
    }

    private async Task LoadThumbsAsync(CancellationToken token)
    {
        var files = _session.Files.ToList();
        var start = Math.Max(0, _session.Index);
        var order = Enumerable.Range(0, files.Count)
            .OrderBy(i => Math.Abs(i - start))
            .ToList();

        foreach (var i in order)
        {
            if (token.IsCancellationRequested)
                return;
            var path = files[i];
            BitmapSource? bmp = null;
            await Dispatcher.InvokeAsync(() =>
            {
                try { bmp = _thumbs.GetOrLoad(path); }
                catch { /* skip */ }
            }, DispatcherPriority.Background);

            if (token.IsCancellationRequested || bmp is null)
                continue;
            if (i < _thumbBorders.Count && _thumbBorders[i].Child is Image img)
                img.Source = bmp;
            await Task.Delay(1, token).ConfigureAwait(true);
        }
    }

    private void HighlightFilmstrip()
    {
        var accent = (Brush)FindResource("AccentBrush");
        for (var i = 0; i < _thumbBorders.Count; i++)
            _thumbBorders[i].BorderBrush = i == _session.Index ? accent : Brushes.Transparent;
    }

    private void ScrollFilmToCurrent()
    {
        if (_session.Index < 0 || _session.Index >= _thumbBorders.Count)
            return;
        _thumbBorders[_session.Index].BringIntoView();
    }

    private void OnExternalChange()
    {
        if (!_settings.AutoReloadExternal)
            return;
        if ((DateTime.UtcNow - _lastWatcherUtc).TotalMilliseconds < 400)
            return;
        _lastWatcherUtc = DateTime.UtcNow;
        if (_session.CurrentPath is null)
            return;
        LoadCurrent(skipCorrupt: false);
        StatusText.Text += "  ·  새로고침됨";
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if ((e.Key is Key.Left or Key.Right) &&
                (e.IsRepeat || e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase))
                return;
            switch (e.Key)
            {
                case Key.O:
                    Open_Click(sender, e);
                    e.Handled = true;
                    return;
                case Key.C:
                    Copy_Click(sender, e);
                    e.Handled = true;
                    return;
                case Key.B:
                    Batch_Click(sender, e);
                    e.Handled = true;
                    return;
                case Key.OemComma:
                    Settings_Click(sender, e);
                    e.Handled = true;
                    return;
                case Key.Left:
                    RotateAndSave(-1);
                    e.Handled = true;
                    return;
                case Key.Right:
                    RotateAndSave(1);
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.Left:
                Move(-1);
                e.Handled = true;
                break;
            case Key.Right:
                Move(1);
                e.Handled = true;
                break;
            case Key.OemPlus:
            case Key.Add:
                ApplyZoom(_zoom * 1.1);
                e.Handled = true;
                break;
            case Key.OemMinus:
            case Key.Subtract:
                ApplyZoom(_zoom / 1.1);
                e.Handled = true;
                break;
            case Key.F:
                Fit_Click(sender, e);
                e.Handled = true;
                break;
            case Key.D1:
            case Key.NumPad1:
                Actual_Click(sender, e);
                e.Handled = true;
                break;
            case Key.F11:
                ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.Escape:
                if (_cropMode)
                {
                    ExitCropMode(apply: false);
                    e.Handled = true;
                }
                else if (_slideTimer.IsEnabled)
                {
                    StopSlideshow();
                    e.Handled = true;
                }
                else if (_fullscreen)
                {
                    ToggleFullscreen();
                    e.Handled = true;
                }
                break;
            case Key.Enter when _cropMode:
                ExitCropMode(apply: true);
                e.Handled = true;
                break;
            case Key.R:
                Resize_Click(sender, e);
                e.Handled = true;
                break;
            case Key.S:
            case Key.Space:
                ToggleSlideshow();
                e.Handled = true;
                break;
            case Key.C:
                Crop_Click(sender, e);
                e.Handled = true;
                break;
            case Key.Delete:
                if (!e.IsRepeat)
                    Delete_Click(sender, e);
                e.Handled = true;
                break;
            case Key.F2:
                Rename_Click(sender, e);
                e.Handled = true;
                break;
        }
    }

    private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ViewImage.Source is null || _cropMode)
            return;
        ApplyZoom(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
        e.Handled = true;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;
        var path = files.FirstOrDefault(ImageFormats.IsSupported);
        if (path is not null)
            OpenPath(path);
    }

    private void Canvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ViewImage.Source is null)
            return;

        if (_cropMode)
        {
            _cropDragging = true;
            _cropStart = e.GetPosition(ViewHost);
            _cropBox = new Rect(_cropStart, _cropStart);
            CropRect.Visibility = Visibility.Visible;
            UpdateCropRectVisual();
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
            return;
        }

        _panning = true;
        _panStart = e.GetPosition(this);
        ((UIElement)sender).CaptureMouse();
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_cropMode && _cropDragging)
        {
            _cropBox = new Rect(_cropStart, e.GetPosition(ViewHost));
            UpdateCropRectVisual();
            return;
        }

        if (!_panning)
            return;
        var p = e.GetPosition(this);
        PanOffset.X += p.X - _panStart.X;
        PanOffset.Y += p.Y - _panStart.Y;
        _panStart = p;
        _fitMode = false;
    }

    private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_cropDragging)
        {
            _cropDragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            return;
        }

        _panning = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    private void UpdateCropRectVisual()
    {
        Canvas.SetLeft(CropRect, _cropBox.X);
        Canvas.SetTop(CropRect, _cropBox.Y);
        CropRect.Width = Math.Max(0, _cropBox.Width);
        CropRect.Height = Math.Max(0, _cropBox.Height);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (_fitMode)
            ApplyFitZoom();
    }
}
