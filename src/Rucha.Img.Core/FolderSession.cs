namespace Rucha.Img.Core;

public sealed class FolderSession : IDisposable
{
    private readonly List<string> _files = new();
    private FileSystemWatcher? _watcher;
    private int _index = -1;

    public event EventHandler? CurrentFileChangedExternally;
    public event EventHandler? ListChanged;

    public IReadOnlyList<string> Files => _files;
    public int Index => _index;
    public string? CurrentPath => _index >= 0 && _index < _files.Count ? _files[_index] : null;
    public FolderSort Sort { get; private set; } = FolderSort.NameAsc;
    public bool WrapAround { get; set; }

    public bool Open(string path, FolderSort sort = FolderSort.NameAsc)
    {
        if (!File.Exists(path) || !ImageFormats.IsSupported(path))
            return false;

        Sort = sort;
        var full = System.IO.Path.GetFullPath(path);
        var dir = System.IO.Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(dir))
            return false;

        RebuildList(dir);
        _index = _files.FindIndex(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase));
        if (_index < 0)
        {
            _files.Insert(0, full);
            _index = 0;
        }

        AttachWatcher(dir, full);
        return true;
    }

    public bool TryMove(int delta)
    {
        if (_files.Count == 0 || _index < 0)
            return false;

        var next = _index + delta;
        if (WrapAround)
            next = (next % _files.Count + _files.Count) % _files.Count;
        else if (next < 0 || next >= _files.Count)
            return false;

        return TryGoTo(next);
    }

    public bool TryGoTo(int index)
    {
        if (index < 0 || index >= _files.Count)
            return false;

        _index = index;
        var current = CurrentPath!;
        AttachWatcher(System.IO.Path.GetDirectoryName(current)!, current);
        return true;
    }

    /// <summary>Remove current path from list (after delete/rename-away). Moves to neighbor.</summary>
    public bool RemoveCurrent()
    {
        if (_index < 0 || _index >= _files.Count)
            return false;

        _files.RemoveAt(_index);
        if (_files.Count == 0)
        {
            _index = -1;
            DetachWatcher();
            ListChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        if (_index >= _files.Count)
            _index = _files.Count - 1;

        var current = CurrentPath!;
        AttachWatcher(System.IO.Path.GetDirectoryName(current)!, current);
        ListChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool ReplaceCurrentPath(string newPath)
    {
        if (_index < 0 || _index >= _files.Count)
            return false;
        var full = System.IO.Path.GetFullPath(newPath);
        _files[_index] = full;
        var sorted = OrderFiles(_files).ToArray();
        _files.Clear();
        _files.AddRange(sorted);
        _index = _files.FindIndex(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase));
        AttachWatcher(System.IO.Path.GetDirectoryName(full)!, full);
        ListChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Dispose() => DetachWatcher();

    private void RebuildList(string dir)
    {
        _files.Clear();
        IEnumerable<string> query = Directory.EnumerateFiles(dir)
            .Where(ImageFormats.IsSupported);

        _files.AddRange(OrderFiles(query).Select(System.IO.Path.GetFullPath));
        ListChanged?.Invoke(this, EventArgs.Empty);
    }

    private IEnumerable<string> OrderFiles(IEnumerable<string> query) => Sort switch
    {
        FolderSort.NameDesc => query.OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase),
        FolderSort.ModifiedAsc => query.OrderBy(File.GetLastWriteTimeUtc),
        FolderSort.ModifiedDesc => query.OrderByDescending(File.GetLastWriteTimeUtc),
        _ => query.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
    };

    private void AttachWatcher(string dir, string filePath)
    {
        DetachWatcher();
        _watcher = new FileSystemWatcher(dir)
        {
            Filter = System.IO.Path.GetFileName(filePath),
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
        };
        _watcher.Changed += OnWatched;
        _watcher.Renamed += OnWatched;
        _watcher.EnableRaisingEvents = true;
    }

    private void DetachWatcher()
    {
        if (_watcher is null)
            return;
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnWatched;
        _watcher.Renamed -= OnWatched;
        _watcher.Dispose();
        _watcher = null;
    }

    private void OnWatched(object sender, FileSystemEventArgs e) =>
        CurrentFileChangedExternally?.Invoke(this, EventArgs.Empty);
}
