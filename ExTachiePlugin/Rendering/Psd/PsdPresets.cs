using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YukkuriMovieMaker.Plugin.Tachie.Psd;

namespace ExTachie.Rendering.Psd;

/// <summary>PSD 立ち絵のファイル設定（PSD と同じフォルダの「名前-ymm.json」）のプリセットを読み書きする。</summary>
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
            if (Read(path)["Presets"] is JArray array)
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
        catch (JsonException ex)
        {
            ErrorGuard.Log($"PSD のプリセットの内容が正しくありません: {path}", ex);
        }
        cache[path] = (time, presets);
        return presets;
    }

    /// <summary>
    /// 表示しているレイヤーとフォルダを、標準の PSD 立ち絵と同じ形式で保存する。同じ名前のプリセットは置き換える。
    /// ファイルのほかの内容は変えない。読み書きできないときは例外になり、ファイルは変わらない。
    /// </summary>
    public static void Save(PsdDocument document, string name, IReadOnlySet<PsdNode> enabled)
    {
        var nodes = document.AllNodes.Where(enabled.Contains).ToList();
        var preset = new PsdPreset(name, [.. nodes.Select(x => x.Id)], [.. nodes.Select(x => x.Path)]);

        var path = GetSettingsPath(document.FilePath);
        bool exists = File.Exists(path);
        // YMM4 や別のウィンドウでの変更を消さないように、書き込む直前に読み直す
        var root = exists ? Read(path) : CreateEmpty();
        if (root["Presets"] is not JArray presets)
        {
            if (root["Presets"] is { Type: not JTokenType.Null })
                throw new JsonException("Presets が配列ではありません。");
            root["Presets"] = presets = [];
        }
        var item = new JObject
        {
            [nameof(PsdPreset.Name)] = preset.Name,
            [nameof(PsdPreset.Layers)] = new JArray(preset.Layers),
            [nameof(PsdPreset.LayerPaths)] = new JArray(preset.LayerPaths),
        };
        // 同じ名前が複数あれば、読み込みで使われる最後のものを置き換える
        if (presets.OfType<JObject>().LastOrDefault(x => x["Name"]?.ToString() == name) is { } old)
            old.Replace(item);
        else
            presets.Add(item);

        // 標準の PSD 立ち絵が作るファイルには BOM がある。元のファイルになければ付けない
        var encoding = new UTF8Encoding(!exists || HasUtf8Bom(path));
        AtomicFile.Write(path, x => File.WriteAllText(x, root.ToString(Formatting.Indented), encoding));
        cache.TryRemove(path, out _);
        UpdateStandardSettings(document.FilePath, preset);
    }

    /// <summary>
    /// YMM4 は読み込んだファイル設定を終了するまでキャッシュし、編集するとその内容で上書きする。
    /// 保存したプリセットが消えないように、キャッシュにも加える。
    /// </summary>
    static void UpdateStandardSettings(string psdPath, PsdPreset preset)
    {
        var settings = PsdFileSettings.LoadFromPsdFilePath(psdPath);
        int index = settings.Presets.FindLastIndex(x => x.Name == preset.Name);
        settings.Presets = index < 0 ? settings.Presets.Add(preset) : settings.Presets.SetItem(index, preset);
    }

    /// <summary>標準の PSD 立ち絵が作るファイルと同じ項目を持つ、空の設定。</summary>
    static JObject CreateEmpty() => new()
    {
        [nameof(PsdFileSettings.Presets)] = new JArray(),
        [nameof(PsdFileSettings.MouthAnimations)] = new JArray(),
        [nameof(PsdFileSettings.MouthVowelAnimations)] = new JArray(),
        [nameof(PsdFileSettings.EyeAnimations)] = new JArray(),
    };

    static JObject Read(string path)
    {
        // 日付に見える名前を、日付の書式に変換させない
        using var reader = new JsonTextReader(new StringReader(File.ReadAllText(path))) { DateParseHandling = DateParseHandling.None };
        var root = JObject.Load(reader);
        // 途中で切れたファイルや、余分な内容のあるファイルを、正しい設定として扱わない
        while (reader.Read())
        {
            if (reader.TokenType != JsonToken.Comment)
                throw new JsonException("設定のあとに余分な内容があります。");
        }
        return root;
    }

    static bool HasUtf8Bom(string path)
    {
        Span<byte> head = stackalloc byte[3];
        using var stream = File.OpenRead(path);
        return stream.ReadAtLeast(head, 3, false) == 3 && head.SequenceEqual(Encoding.UTF8.Preamble);
    }
}
