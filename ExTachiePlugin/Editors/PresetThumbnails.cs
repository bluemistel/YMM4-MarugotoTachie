using System.Windows.Media.Imaging;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>プリセットの一覧に出すサムネイル。UI スレッドだけで使う。</summary>
internal static class PresetThumbnails
{
    /// <summary>切り抜く前の画像の、長い辺の大きさ（px）。</summary>
    public const int SourceSize = 512;

    const int MaxCount = 256;

    static readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource? Image)>> cache = [];
    static readonly LinkedList<(string Key, BitmapSource? Image)> order = [];

    /// <param name="key">内容が変わると変わる文字列。</param>
    /// <param name="render">立ち絵の全体の画像を作る処理。</param>
    public static async Task<BitmapSource?> GetAsync(string key, int size, Func<Task<BitmapSource?>> render, CancellationToken token)
    {
        key = $"{size}|{key}";
        if (cache.TryGetValue(key, out var node))
        {
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Image;
        }
        var source = await render();
        // 中止したときも null になるので、作れなかったものとして残さない
        if (token.IsCancellationRequested)
            return null;
        var image = source == null ? null : await Task.Run(() => Crop(source, size), CancellationToken.None);
        if (cache.ContainsKey(key))
            return image;
        cache[key] = order.AddFirst((key, image));
        while (order.Count > MaxCount)
        {
            cache.Remove(order.Last!.Value.Key);
            order.RemoveLast();
        }
        return image;
    }

    /// <summary>標準のプリセットのサムネイルと同じく、余白を除き、縦長なら上の正方形の部分を使う。</summary>
    static BitmapSource? Crop(BitmapSource source, int size)
    {
        var image = ShellThumbnail.MemoryOptimize(ShellThumbnail.Resize(ShellThumbnail.CropIfPortrait(ShellThumbnail.CropOpaqueRect(source, false)), size));
        image?.Freeze();
        return image;
    }
}
