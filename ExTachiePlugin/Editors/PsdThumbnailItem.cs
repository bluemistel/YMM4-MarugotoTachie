using System.Windows.Media.Imaging;

namespace ExTachie.Editors;

/// <summary>PSD のレイヤーのサムネイルを持つ項目。</summary>
internal abstract class PsdThumbnailItem(Func<HashSet<string>, Task<BitmapSource?>?> loadThumbnail) : ObservableItem
{
    HashSet<string> thumbnailLayers = [];
    BitmapSource? thumbnail;
    bool isThumbnailRequested;
    int thumbnailVersion;

    /// <summary>画面に出た項目だけが読み取られるので、そのときに作り始める。</summary>
    public BitmapSource? Thumbnail
    {
        get
        {
            if (!isThumbnailRequested)
            {
                isThumbnailRequested = true;
                LoadThumbnail();
            }
            return thumbnail;
        }
    }

    /// <summary>上の階層のフォルダが非表示で、見えていないものは薄くする。</summary>
    public double ItemOpacity { get; protected set => Set(ref field, value); } = 1;

    /// <summary>サムネイルに描くレイヤーを変える。フォルダでは表示中の中身によって変わる。</summary>
    protected void SetThumbnailLayers(HashSet<string> layers)
    {
        if (thumbnailLayers.SetEquals(layers))
            return;
        thumbnailLayers = layers;
        isThumbnailRequested = false;
        OnPropertyChanged(nameof(Thumbnail));
    }

    void LoadThumbnail() => ErrorGuard.RunAsync("PSD のサムネイルを作れませんでした。", async () =>
    {
        int version = ++thumbnailVersion;
        var image = loadThumbnail(thumbnailLayers) is { } task ? await task : null;
        if (version != thumbnailVersion || ReferenceEquals(thumbnail, image))
            return;
        thumbnail = image;
        OnPropertyChanged(nameof(Thumbnail));
    });
}
