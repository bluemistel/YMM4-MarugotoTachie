using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace ExTachie.Rendering;

/// <summary>
/// パーツの画像と同じ名前の .ini（Shift_JIS）に書く、動く立ち絵のパーツごとの設定。
/// blend: 合成モード、opacity: 前髪を顔の上に重ねるときの不透明度、placeon: 顔色を重ねる位置（body / face / hair）。
/// </summary>
internal sealed record PartConfig(int Blend, double Opacity, string? PlaceOn)
{
    public static readonly PartConfig Default = new(0, 100, null);

    static readonly ConcurrentDictionary<string, (DateTime Time, PartConfig Config)> cache = new(StringComparer.OrdinalIgnoreCase);

    static PartConfig()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static PartConfig Load(string? partPath)
    {
        if (string.IsNullOrWhiteSpace(partPath))
            return Default;
        var dir = Path.GetDirectoryName(partPath);
        if (string.IsNullOrEmpty(dir))
            return Default;
        var iniPath = Path.Combine(dir, Path.GetFileNameWithoutExtension(partPath) + ".ini");
        if (!File.Exists(iniPath))
            return Default;

        var time = File.GetLastWriteTimeUtc(iniPath);
        if (cache.TryGetValue(iniPath, out var cached) && cached.Time == time)
            return cached.Config;

        try
        {
            var config = Parse(iniPath);
            cache[iniPath] = (time, config);
            return config;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 使用中のファイルは、あとで読めるようになるのでキャッシュしない
            ErrorGuard.Log($"パーツの設定を読み取れませんでした: {iniPath}", ex);
            return cached.Config ?? Default;
        }
    }

    static PartConfig Parse(string iniPath)
    {
        int blend = 0;
        double opacity = 100;
        string? placeOn = null;
        foreach (var line in File.ReadLines(iniPath, Encoding.GetEncoding("shift_jis")))
        {
            var pair = line.Split(';')[0].Split('=');
            if (pair.Length != 2)
                continue;
            switch (pair[0].Trim())
            {
                case "blend" when int.TryParse(pair[1], out var b): blend = b; break;
                case "opacity" when double.TryParse(pair[1], out var o): opacity = o; break;
                case "placeon": placeOn = pair[1].Trim(); break;
            }
        }
        return new PartConfig(blend, opacity, placeOn);
    }
}
