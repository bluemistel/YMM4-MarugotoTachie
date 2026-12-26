using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using Newtonsoft.Json.Linq;

namespace ExTachie.Rendering.Psd;

/// <summary>PSD 立ち絵のファイル設定（PSD と同じフォルダの「名前-ymm.json」）からプリセットを読む。</summary>
internal static class PsdPresets
{
    static readonly ConcurrentDictionary<string, (DateTime Time, IReadOnlyDictionary<string, ImmutableList<string>> Presets)> cache = new(StringComparer.OrdinalIgnoreCase);

    public static string GetSettingsPath(string psdPath)
        => Path.Combine(Path.GetDirectoryName(psdPath) ?? string.Empty, Path.GetFileNameWithoutExtension(psdPath) + "-ymm.json");

    /// <summary>プリセットで表示するレイヤーの ID。プリセットがなければ null。</summary>
    public static ImmutableList<string>? Find(string psdPath, string name)
        => !string.IsNullOrWhiteSpace(name) && Load(psdPath).TryGetValue(name, out var layers) ? layers : null;

    /// <summary>プリセット名 → 表示するレイヤーの ID。</summary>
    public static IReadOnlyDictionary<string, ImmutableList<string>> Load(string? psdPath)
    {
        if (string.IsNullOrWhiteSpace(psdPath))
            return ImmutableDictionary<string, ImmutableList<string>>.Empty;
        var path = GetSettingsPath(psdPath);
        if (!File.Exists(path))
            return ImmutableDictionary<string, ImmutableList<string>>.Empty;

        var time = File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(path, out var cached) && cached.Time == time)
            return cached.Presets;

        var presets = new Dictionary<string, ImmutableList<string>>();
        try
        {
            var root = JObject.Parse(File.ReadAllText(path));
            if (root["Presets"] is JArray array)
            {
                foreach (var preset in array.OfType<JObject>())
                {
                    var name = preset["Name"]?.ToString();
                    if (string.IsNullOrEmpty(name) || preset["Layers"] is not JArray layers)
                        continue;
                    presets[name] = [.. layers.Select(x => x.ToString())];
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 使用中のファイルは、あとで読めるようになるのでキャッシュしない
            ErrorGuard.Log($"PSD のプリセットを読み取れませんでした: {path}", ex);
            return cached.Presets ?? ImmutableDictionary<string, ImmutableList<string>>.Empty;
        }
        catch (Newtonsoft.Json.JsonException ex)
        {
            ErrorGuard.Log($"PSD のプリセットの内容が正しくありません: {path}", ex);
        }
        cache[path] = (time, presets);
        return presets;
    }
}
