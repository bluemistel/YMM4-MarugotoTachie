using System.IO;
using System.Numerics;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Plugin.FileSource;
using YukkuriMovieMaker.Settings;

namespace ExTachie.Rendering;

/// <summary>
/// 1つの部位の画像（または動画）を読み込み、中心を原点に合わせて出力する。
/// まばたき・口パクで切り替わる画像を毎回読み直さないよう、読み込んだファイルをキャッシュする。
/// </summary>
internal sealed class PartLayer : IDisposable
{
    readonly IGraphicsDevicesAndContext devices;
    readonly int maxCacheCount;
    readonly AffineTransform2D centering;
    readonly Dictionary<string, LoadedFile> cache = new(StringComparer.OrdinalIgnoreCase);
    ID2D1Bitmap? emptyBitmap;
    string? currentPath;
    bool isFirst = true;
    LoadedFile? current;

    public ID2D1Image Output { get; }

    public PartConfig Config { get; private set; } = PartConfig.Default;

    /// <summary>表示する画像があるか。</summary>
    public bool HasImage => current != null;

    public PartLayer(IGraphicsDevicesAndContext devices, int maxCacheCount)
    {
        this.devices = devices;
        this.maxCacheCount = maxCacheCount;
        centering = new AffineTransform2D(devices.DeviceContext);
        Output = centering.Output;
    }

    public void Update(string? path, TimeSpan tachieTime)
    {
        if (isFirst || !string.Equals(currentPath, path, StringComparison.OrdinalIgnoreCase))
        {
            // 途中で失敗したら、次の更新で読み直す
            isFirst = true;
            currentPath = path;
            Config = PartConfig.Load(path);
            current = string.IsNullOrEmpty(path) ? null : GetOrLoad(path);
            if (current != null)
            {
                centering.SetInput(0, current.Output, true);
                centering.TransformMatrix = current.Centering;
            }
            else
            {
                emptyBitmap ??= devices.DeviceContext.CreateEmptyBitmap();
                centering.SetInput(0, emptyBitmap, true);
                centering.TransformMatrix = Matrix3x2.Identity;
            }
            isFirst = false;
        }

        if (current?.Video is { } video)
        {
            var duration = video.Duration.Ticks;
            video.Update(TimeSpan.FromTicks(duration == 0 ? 0 : tachieTime.Ticks % duration));
        }
    }

    LoadedFile? GetOrLoad(string path)
    {
        if (cache.TryGetValue(path, out var loaded))
            return loaded;
        if (!File.Exists(path))
            return null;

        if (cache.Count >= maxCacheCount)
            ClearCache();

        loaded = Load(path);
        if (loaded != null)
            cache[path] = loaded;
        return loaded;
    }

    LoadedFile? Load(string path)
    {
        var fileType = FileSettings.Default.FileExtensions.GetFileType(path);
        if (fileType.HasFlag(FileType.動画))
        {
            var video = VideoFileSourceFactory.Create(devices, path);
            if (video != null)
                return new LoadedFile(null, video, video.Output, Matrix3x2.Identity);
        }
        if (fileType.HasFlag(FileType.画像))
        {
            var image = ImageFileSourceFactory.Create(devices, path);
            if (image != null)
            {
                var size = image.Output.Size;
                var matrix = Matrix3x2.CreateTranslation(MathF.Floor(-size.Width / 2f), MathF.Floor(-size.Height / 2f));
                return new LoadedFile(image, null, image.Output, matrix);
            }
        }
        return null;
    }

    void ClearCache()
    {
        centering.SetInput(0, null, true);
        current = null;
        foreach (var file in cache.Values)
            file.Dispose();
        cache.Clear();
    }

    public void Dispose()
    {
        ClearCache();
        Output.Dispose();
        centering.Dispose();
        emptyBitmap?.Dispose();
    }

    sealed record LoadedFile(IImageFileSource? Image, IVideoFileSource? Video, ID2D1Image Output, Matrix3x2 Centering) : IDisposable
    {
        public void Dispose()
        {
            Image?.Dispose();
            Video?.Dispose();
        }
    }
}
