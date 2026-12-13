using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Rucha.Img.App.Dialogs;
using Rucha.Img.Core;

namespace Rucha.Img.App;

public partial class MainWindow : Window
{
    private readonly FolderSession _session = new();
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

    public MainWindow()
    {
        InitializeComponent();
        _session.CurrentFileChangedExternally += (_, _) =>
            Dispatcher.BeginInvoke(new Action(OnExternalChange));
        Loaded += (_, _) => TryOpenStartupArgs();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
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
        if (!_session.Open(path))
        {
            StatusText.Text = "지원하지 않는 파일이거나 열 수 없습니다.";
            return;
        }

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
            return;
        }

        _fullBitmap = full.Bitmap;
        _fullW = full.PixelWidth;
        _fullH = full.PixelHeight;
        _fileBytes = full.FileBytes;

        // Display downsample only when wider than ~2× primary screen.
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
        Dispatcher.BeginInvoke(new Action(ApplyFitZoom), System.Windows.Threading.DispatcherPriority.Loaded);
        UpdateStatus();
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
        StatusText.Text =
            $"{name}  ·  {_fullW}×{_fullH}  ·  {kb:0.#} KB  ·  {idx}/{total}  ·  줌 {(_zoom * 100):0}%";
    }

    private void ApplyFitZoom()
    {
        if (ViewImage.Source is not BitmapSource src)
            return;

        ViewHost.UpdateLayout();
        var availW = Math.Max(1, ViewHost.ActualWidth - 8);
        var availH = Math.Max(1, ViewHost.ActualHeight - 8);
        // Layout size is in DIPs (= PixelWidth at 96 DPI for typical files).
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

    private void Resize_Click(object sender, RoutedEventArgs e)
    {
        if (_fullBitmap is null || _session.CurrentPath is null)
            return;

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
            case Key.Enter when _fullscreen || Keyboard.Modifiers == ModifierKeys.None:
                if (e.Key == Key.Enter && !_fullscreen && Keyboard.FocusedElement is System.Windows.Controls.TextBox)
                    break;
                ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.Escape when _fullscreen:
                ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.R:
                Resize_Click(sender, e);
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
        if (ViewImage.Source is null)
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
        _panning = true;
        _panStart = e.GetPosition(this);
        ((UIElement)sender).CaptureMouse();
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning)
            return;
        var pos = e.GetPosition(this);
        PanOffset.X += pos.X - _panStart.X;
        PanOffset.Y += pos.Y - _panStart.Y;
        _panStart = pos;
        _fitMode = false;
    }

    private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _panning = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (_fitMode)
            ApplyFitZoom();
    }
}
