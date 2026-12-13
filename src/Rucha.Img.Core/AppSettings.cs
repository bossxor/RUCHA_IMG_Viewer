using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace Rucha.Img.Core;

public sealed class AppSettings
{
    public FolderSort Sort { get; set; } = FolderSort.NameAsc;
    public string CanvasColor { get; set; } = "#121417";
    public int RecentMax { get; set; } = 20;
    public List<string> RecentFiles { get; set; } = new();
    public double SlideshowSeconds { get; set; } = 3;
    public bool ConfirmDelete { get; set; } = true;
    public int ThumbCacheMb { get; set; } = 200;
    public bool AutoReloadExternal { get; set; } = true;
    public bool WrapAround { get; set; } = true;
    public bool FilmstripVisible { get; set; } = true;
    public bool AssociationsEnabled { get; set; }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RUCHA_IMG_Viewer", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path))
                return new AppSettings();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOpts) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
    }

    public void AddRecent(string filePath)
    {
        var full = Path.GetFullPath(filePath);
        RecentFiles.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, full);
        while (RecentFiles.Count > Math.Max(1, RecentMax))
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        RecentFiles.RemoveAll(p => !File.Exists(p));
    }

    public Color ParseCanvasColor()
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(CanvasColor)!;
        }
        catch
        {
            return Color.FromRgb(0x12, 0x14, 0x17);
        }
    }
}
