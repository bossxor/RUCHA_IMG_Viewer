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
    private readonly DispatcherTimer _slideTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly List<Border> _thumbBorders = new();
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
        _session.CurrentFileChangedExternally += (_, _) =>
            Dispatcher.BeginInvoke(new Action(OnExternalChange));
        _session.WrapAround = true;
        _slideTimer.Tick += (_, _) => Move(1);
        Loaded += (_, _) => TryOpenStartupArgs();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _slideTimer.Stop();
        _thumbCts?.Cancel();
        _session.Dispose();
        base.OnClosing(e);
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
        if (!_session.Open(path))
        {
            StatusText.Text = "지원하지 않는 파일이거나 열 수 없습니다.";
            return;
        }

        RebuildFilmstrip();
        LoadCurrent(skipCorrupt: false);
    }

    private void LoadCurrent(bool skipCorrupt)
    {
        var path = _session.CurrentPath;
        if (path is null)
            return;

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
        if (!_cropMode && !apply)
        {
            CropLayer.IsHitTestVisible = false;
            CropRect.Visibility = Visibility.Collapsed;
            CropBtn.Content = "크롭";
            return;
        }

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

        // Map crop box (ViewHost coords) → display image pixel → full image pixel.
        var imgPos = ViewImage.TranslatePoint(new Point(0, 0), ViewHost);
        var dispW = shown.Width * _zoom;
        var dispH = shown.Height * _zoom;
        var left = imgPos.X + (shown.Width - shown.Width * _zoom) / 2 + PanOffset.X;
        var top = imgPos.Y + (shown.Height - shown.Height * _zoom) / 2 + PanOffset.Y;
        // With RenderTransformOrigin 0.5, layout center stays; visual rect:
        var centerX = imgPos.X + shown.Width / 2 + PanOffset.X;
        var centerY = imgPos.Y + shown.Height / 2 + PanOffset.Y;
        left = centerX - dispW / 2;
        top = centerY - dispH / 2;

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
            var img = new Image
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(2)
            };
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
        // Prefer near current index.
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
            // BitmapImage needs STA/UI thread; yield so UI stays responsive.
            BitmapSource? bmp = null;
            await Dispatcher.InvokeAsync(() =>
            {
                try { bmp = _thumbs.GetOrLoad(path); }
                catch { /* skip broken file */ }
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
            case Key.B when Keyboard.Modifiers == ModifierKeys.Control:
                Batch_Click(sender, e);
                e.Handled = true;
                break;
            case Key.S:
                ToggleSlideshow();
                e.Handled = true;
                break;
            case Key.C:
                Crop_Click(sender, e);
                e.Handled = true;
                break;
            case Key.Space:
                ToggleSlideshow();
                e.Handled = true;
                break;
            case Key.O when Keyboard.Modifiers == ModifierKeys.Control:
                Open_Click(sender, e);
                e.Handled = true;
                break;
        }
    }

    private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ViewImage.Source is null || _cropMode)
            return;
        var factor = e.Delta > 0 ? 1.1 : 1 / 1.1;
        ApplyZoom(_zoom * factor);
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
            var pos = e.GetPosition(ViewHost);
            _cropBox = new Rect(_cropStart, pos);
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
