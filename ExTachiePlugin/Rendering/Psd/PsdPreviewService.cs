using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using FileSettings = YukkuriMovieMaker.Settings.FileSettings;
using FileType = YukkuriMovieMaker.Settings.FileType;

namespace ExTachie.Rendering.Psd;

/// <summary>プレビューに描く、動く立ち絵の部位。</summary>
internal readonly record struct FolderPart(PartKind Kind, string? Path, Vector2 Offset)
{
    /// <param name="item">部位の位置のずれを設定している立ち絵アイテム。</param>
    public static FolderPart Create(PartKind kind, string? path, ExItemParameter? item)
    {
        // 動画のパーツは、プレビューには描かない
        if (path != null && !FileSettings.Default.FileExtensions.GetFileType(path).HasFlag(FileType.画像))
            path = null;
        var offset = Vector2.Zero;
        if (item is { IsOffsetEnabled: true })
        {
            var (x, y) = item.GetOffset(kind);
            offset = new Vector2((float)x.GetValue(0, 1, 30), (float)y.GetValue(0, 1, 30));
        }
        return new FolderPart(kind, path, offset);
    }
}

/// <summary>
/// 設定欄に出すサムネイルとプレビューを作る。
/// YMM4 のプレビューの描画を待たせないように、専用のスレッドと Direct2D のデバイスを使う。
/// </summary>
internal sealed class PsdPreviewService
{
    const long TextureLimit = 96L * 1024 * 1024;
    static readonly TimeSpan shutdownTimeout = TimeSpan.FromSeconds(3);

    public static PsdPreviewService Instance { get; } = new();

    abstract record Request(int Size, CancellationToken Token)
    {
        public TaskCompletionSource<BitmapSource?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    sealed record PsdRequest(PsdDocument Document, HashSet<string> Layers, int Size, System.Windows.Int32Rect? Source, PsdFlip Flip, CancellationToken Token) : Request(Size, Token);

    sealed record FolderRequest(IReadOnlyList<FolderPart> Parts, int Size, CancellationToken Token) : Request(Size, Token);

    // あとから頼まれたもの（いま画面に見えているもの）を先に作る
    readonly BlockingCollection<Request> requests = new(new ConcurrentStack<Request>());

    readonly Thread thread;

    // コンテキストを破棄してもデバイスは破棄されないので、両方を持っておく
    GraphicsDevices? graphicsDevices;
    IGraphicsDevicesAndContext? devices;
    PsdCompositor? compositor;
    PsdDocument? document;
    FolderCompositor? folderCompositor;

    PsdPreviewService()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "ExTachie PSD preview", Priority = ThreadPriority.BelowNormal };
        thread.Start();
    }

    /// <summary>
    /// 新しい画像の作成をやめ、GPU の資源を破棄する。以後の <see cref="RenderAsync(PsdDocument, HashSet{string}, int, bool, PsdFlip, CancellationToken)"/> は null を返す。
    /// 作成中の画像があれば終わるまで待つ。時間内に終わらなければ待つのをやめ、終わったあとに作業スレッドが破棄する。
    /// </summary>
    public void Shutdown()
    {
        requests.CompleteAdding();
        // 作業スレッドは UI スレッドの処理を待たないので、UI スレッドで待ってもデッドロックにならない
        if (!thread.Join(shutdownTimeout))
            Trace.WriteLine("[ExTachie] PSD のプレビューの終了を待てませんでした。");
    }

    /// <summary>指定したレイヤーを重ねた画像を作る。作れなければ null。</summary>
    /// <param name="layers">重ねるレイヤーの ID。反転するときは、反転用のレイヤーに入れ替えたもの。</param>
    /// <param name="size">画像の長い辺の最大の大きさ（px）。</param>
    /// <param name="isTrimmed">絵のある範囲だけを切り出すか。切り出さないときはキャンバス全体を入れる。</param>
    public Task<BitmapSource?> RenderAsync(PsdDocument document, HashSet<string> layers, int size, bool isTrimmed, PsdFlip flip = PsdFlip.None, CancellationToken token = default)
    {
        return RenderAsync(document, layers, size, isTrimmed ? GetBounds(document, layers) : null, flip, token);
    }

    /// <param name="source">画像にする範囲。null ならキャンバス全体。</param>
    public Task<BitmapSource?> RenderAsync(PsdDocument document, HashSet<string> layers, int size, System.Windows.Int32Rect? source, PsdFlip flip, CancellationToken token)
    {
        return AddRequest(new PsdRequest(document, layers, size, source, flip, token));
    }

    /// <summary>動く立ち絵（フォルダ）の部位を重ねた画像を作る。部位ごとのエフェクトは反映しない。作れなければ null。</summary>
    /// <param name="size">画像の長い辺の最大の大きさ（px）。</param>
    public Task<BitmapSource?> RenderFolderAsync(IReadOnlyList<FolderPart> parts, int size, CancellationToken token) => AddRequest(new FolderRequest(parts, size, token));

    Task<BitmapSource?> AddRequest(Request request)
    {
        try
        {
            requests.Add(request, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // Shutdown のあと
            request.Completion.SetResult(null);
        }
        return request.Completion.Task;
    }

    void Run()
    {
        foreach (var request in requests.GetConsumingEnumerable())
        {
            if (request.Token.IsCancellationRequested || requests.IsAddingCompleted)
            {
                request.Completion.SetResult(null);
                continue;
            }
            try
            {
                request.Completion.SetResult(request switch
                {
                    PsdRequest psd => Render(psd),
                    FolderRequest folder => Render(folder),
                    _ => null,
                });
            }
            catch (Exception ex)
            {
                ErrorGuard.Log("設定欄のサムネイルかプレビューを作れませんでした。", ex);
                request.Completion.SetResult(null);
                Reset();
            }
        }
        Reset();
    }

    void Reset()
    {
        Release(ref compositor);
        document = null;
        Release(ref folderCompositor);
        Release(ref devices);
        Release(ref graphicsDevices);
    }

    /// <summary>作業スレッドの例外は YMM4 を終了させるので、1つの破棄に失敗しても残りを続ける。</summary>
    static void Release<T>(ref T? resource) where T : class, IDisposable
    {
        var target = resource;
        resource = null;
        ErrorGuard.RunQuiet("プレビューの資源を破棄できませんでした。", () => target?.Dispose());
    }

    IGraphicsDevicesAndContext GetDevices()
    {
        graphicsDevices ??= new GraphicsDevices();
        return devices ??= graphicsDevices.CreateContext();
    }

    BitmapSource? Render(FolderRequest request)
    {
        folderCompositor ??= new FolderCompositor(GetDevices(), 2);
        foreach (var part in request.Parts)
            folderCompositor[part.Kind].Update(part.Path, part.Offset);
        var dc = GetDevices().DeviceContext;
        var image = folderCompositor.Compose();
        var bounds = dc.GetImageLocalBounds(image);
        float left = MathF.Floor(bounds.Left), top = MathF.Floor(bounds.Top), sourceWidth = MathF.Ceiling(bounds.Right) - left, sourceHeight = MathF.Ceiling(bounds.Bottom) - top;
        // 画像が1つもないと、範囲は空か無限大になる
        if (!(sourceWidth is > 0 and < 100000) || !(sourceHeight is > 0 and < 100000))
            return null;
        float scale = Math.Min(1f, request.Size / Math.Max(sourceWidth, sourceHeight));
        return ToBitmapSource(image, Math.Max(1, (int)MathF.Round(sourceWidth * scale)), Math.Max(1, (int)MathF.Round(sourceHeight * scale)),
            Matrix3x2.CreateTranslation(-left, -top) * Matrix3x2.CreateScale(scale));
    }

    BitmapSource? Render(PsdRequest request)
    {
        var layers = request.Layers;
        var source = request.Source ?? new System.Windows.Int32Rect(0, 0, request.Document.Width, request.Document.Height);
        if (source.Width <= 0 || source.Height <= 0)
            return null;

        var devices = GetDevices();
        if (!ReferenceEquals(document, request.Document))
        {
            compositor?.Dispose();
            compositor = null;
            document = null;
            compositor = new PsdCompositor(devices, request.Document, TextureLimit);
            document = request.Document;
        }

        float scale = Math.Min(1f, request.Size / (float)Math.Max(source.Width, source.Height));
        int width = Math.Max(1, (int)MathF.Round(source.Width * scale)), height = Math.Max(1, (int)MathF.Round(source.Height * scale));
        var transform = Matrix3x2.CreateTranslation(-source.X, -source.Y) * Matrix3x2.CreateScale(scale);
        if (request.Flip is PsdFlip.Horizontal or PsdFlip.Both)
            transform *= Matrix3x2.CreateScale(-1, 1, new Vector2(width / 2f, 0));
        if (request.Flip is PsdFlip.Vertical or PsdFlip.Both)
            transform *= Matrix3x2.CreateScale(1, -1, new Vector2(0, height / 2f));
        using var canvas = compositor!.Render(layers);
        return ToBitmapSource(canvas, width, height, transform);
    }

    unsafe BitmapSource ToBitmapSource(ID2D1Image image, int width, int height, Matrix3x2 transform)
    {
        var dc = GetDevices().DeviceContext;
        var format = new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);
        using var target = dc.CreateBitmap(new SizeI(width, height), 0, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.Target));
        dc.Target = target;
        dc.BeginDraw();
        dc.Clear(null);
        dc.Transform = transform;
        dc.DrawImage(image, null, null, InterpolationMode.HighQualityCubic, CompositeMode.SourceOver);
        dc.Transform = Matrix3x2.Identity;
        dc.EndDraw();
        dc.Target = null;

        using var readable = dc.CreateBitmap(new SizeI(width, height), 0, 0, new BitmapProperties1(format, 96, 96, BitmapOptions.CpuRead | BitmapOptions.CannotDraw));
        readable.CopyFromBitmap(target);
        var map = readable.Map(MapOptions.Read);
        try
        {
            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, (nint)map.Bits, (int)map.Pitch * height, (int)map.Pitch);
            result.Freeze();
            return result;
        }
        finally
        {
            readable.Unmap();
        }
    }

    /// <summary>レイヤーの絵のある範囲。PSD のレイヤーは、絵のある範囲だけで保存されている。</summary>
    public static System.Windows.Int32Rect GetBounds(PsdDocument document, HashSet<string> layers)
    {
        int left = document.Width, top = document.Height, right = 0, bottom = 0;
        foreach (var node in document.AllNodes)
        {
            if (node.IsFolder || node.Width <= 0 || node.Height <= 0 || !layers.Contains(node.Id))
                continue;
            left = Math.Min(left, Math.Max(node.Left, 0));
            top = Math.Min(top, Math.Max(node.Top, 0));
            right = Math.Max(right, Math.Min(node.Right, document.Width));
            bottom = Math.Max(bottom, Math.Min(node.Bottom, document.Height));
        }
        return left < right && top < bottom ? new System.Windows.Int32Rect(left, top, right - left, bottom - top) : default;
    }
}
