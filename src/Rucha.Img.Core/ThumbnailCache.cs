using System.Windows.Media.Imaging;

namespace Rucha.Img.Core;

public sealed class ThumbnailCache
{
    private readonly object _gate = new();
    private readonly LinkedList<string> _lru = new();
    private readonly Dictionary<string, (LinkedListNode<string> Node, BitmapSource Bitmap, long Bytes)> _map = new(StringComparer.OrdinalIgnoreCase);
    private long _bytes;

    public long MaxBytes { get; set; } = 200L * 1024 * 1024;
    public int DecodeWidth { get; set; } = 96;

    public BitmapSource? GetOrLoad(string path)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(path, out var hit))
            {
                _lru.Remove(hit.Node);
                _lru.AddFirst(hit.Node);
                return hit.Bitmap;
            }
        }

        var loaded = ImageDecoder.TryLoad(path, DecodeWidth);
        if (!loaded.Ok || loaded.Bitmap is null)
            return null;

        var approx = Math.Max(4, loaded.PixelWidth * loaded.PixelHeight * 4L);
        lock (_gate)
        {
            if (_map.TryGetValue(path, out var race))
                return race.Bitmap;

            while (_bytes + approx > MaxBytes && _lru.Last is not null)
            {
                var oldKey = _lru.Last.Value;
                _lru.RemoveLast();
                if (_map.Remove(oldKey, out var old))
                    _bytes -= old.Bytes;
            }

            var node = _lru.AddFirst(path);
            _map[path] = (node, loaded.Bitmap, approx);
            _bytes += approx;
            return loaded.Bitmap;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _lru.Clear();
            _map.Clear();
            _bytes = 0;
        }
    }
}
