using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>フォルダ形式の立ち絵の、お気に入りタブの1マス。</summary>
internal abstract class FolderTile(PartKind kind, string name) : INotifyPropertyChanged, IFavoriteTile
{
    public PartKind Kind { get; } = kind;

    public string Name { get; } = name;

    public virtual BitmapSource? Thumbnail => null;

    /// <summary>絵の代わりに出す文字。</summary>
    public string? Caption
    {
        get;
        protected set
        {
            field = value;
            OnPropertyChanged(nameof(Caption));
        }
    }

    public bool IsActive
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            OnPropertyChanged(nameof(IsActive));
        }
    }

    // FavoriteListView は PSD と共通なので、PSD だけで使う項目には既定の値を返す
    public double ItemOpacity => 1;
    public int Count => 1;
    public Visibility CountVisibility => Visibility.Collapsed;
    public bool IsRenaming { get => false; set { } }
    public bool IsAdd => false;
    public string? Label => null;
    public Visibility IconVisibility => Visibility.Collapsed;
    public Visibility TileVisibility => Visibility.Visible;

    public abstract object? SelectionKey { get; }

    public bool IsSelected
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            OnPropertyChanged(nameof(IsSelected));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>部位の選択を外すためのマス。お気に入りではないので、複数選択やお気に入りから外す操作の対象にしない。</summary>
internal sealed class FolderUnselectedTile : FolderTile
{
    public FolderUnselectedTile(PartKind kind) : base(kind, "未選択") => Caption = Name;

    public override object? SelectionKey => null;
}

/// <summary>お気に入りに登録したファイルのマス。</summary>
internal sealed class FolderFavoriteTile(PartKind kind, string path) : FolderTile(kind, Path.GetFileNameWithoutExtension(path))
{
    const int ThumbnailSize = 64;

    static readonly ConcurrentDictionary<(string Path, DateTime Time), Task<BitmapSource?>> thumbnails = new();
    static readonly SemaphoreSlim semaphore = new(4);

    BitmapSource? thumbnail;
    bool isThumbnailRequested;

    public string FilePath { get; } = path;

    public override BitmapSource? Thumbnail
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

    /// <summary>☆はファイルごとに付くので、後1〜3のように同じファイルが並ぶ部位では一緒に選択される。</summary>
    public override object SelectionKey { get; } = Path.GetFullPath(path).ToUpperInvariant();

    void LoadThumbnail() => ErrorGuard.RunAsync("お気に入りのサムネイルを作れませんでした。", async () =>
    {
        thumbnail = await thumbnails.GetOrAdd((FilePath, File.GetLastWriteTimeUtc(FilePath)), x => CreateThumbnailAsync(x.Path));
        OnPropertyChanged(nameof(Thumbnail));
        if (thumbnail == null)
            ShowCaption();
    }, ShowCaption);

    void ShowCaption() => Caption = Name;

    static async Task<BitmapSource?> CreateThumbnailAsync(string path)
    {
        await semaphore.WaitAsync();
        try
        {
            // 「パーツ」タブの一覧と同じ切り抜き方にする
            return await ShellThumbnail.LoadCroppedThumbnailAsync(path, thumbSize: ThumbnailSize);
        }
        catch (Exception ex) when (!ErrorGuard.IsFatal(ex))
        {
            ErrorGuard.Log($"お気に入りのサムネイルを作れませんでした: {path}", ex);
            return null;
        }
        finally
        {
            semaphore.Release();
        }
    }
}

/// <summary>お気に入りタブの、同じ部位のお気に入りのまとまり。</summary>
internal sealed class FolderFavoriteGroup(PartKind kind, string title, string toolTip, IReadOnlyList<FolderFavoriteTile> tiles) : IFavoriteGroup
{
    public PartKind Kind { get; } = kind;

    public string Key => Kind.ToString();

    public string Title { get; } = title;

    public string ToolTip { get; } = toolTip;

    /// <summary>お気に入りに登録したファイル。</summary>
    public IReadOnlyList<FolderFavoriteTile> Tiles { get; } = tiles;

    public FolderUnselectedTile Unselected { get; } = new(kind);

    public IReadOnlyList<IFavoriteTile> Items => field ??= [Unselected, .. Tiles];

    // FavoriteListView は PSD と共通なので、PSD だけで使う項目には既定の値を返す
    public string? Note => null;
    public IReadOnlyList<FavoriteToggle> Toggles => [];
}
