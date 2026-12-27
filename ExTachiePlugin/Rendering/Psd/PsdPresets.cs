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

    /// <summary>プリセットで表示するレイヤーの ID。削除したプリセットなら、削除する前のもの。どちらもなければ null。</summary>
    public static ImmutableList<string>? Find(string psdPath, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        return ResolveName(psdPath, name) is { } current
            ? Load(psdPath).GetValueOrDefault(current)
            : PsdSettings.GetShared(psdPath).DeletedPresets.GetValueOrDefault(name);
    }

    /// <summary>アイテムに記録された名前のプリセットの、いまの名前。その名前のプリセットがなければ、変更前の名前とみなして探す。どちらもなければ null。</summary>
    public static string? ResolveName(string psdPath, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var presets = Load(psdPath);
        if (presets.ContainsKey(name))
            return name;
        return PsdSettings.GetShared(psdPath).PresetAliases.TryGetValue(name, out var current) && presets.ContainsKey(current) ? current : null;
    }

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
        // YMM4 や別のウィンドウでの変更を消さないように、書き込む直前に読み直す
        var root = File.Exists(path) ? Read(path) : CreateEmpty();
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

        Write(path, root);
        UpdateStandardSettings(document.FilePath, current =>
        {
            int index = current.FindLastIndex(x => x.Name == preset.Name);
            return index < 0 ? current.Add(preset) : current.SetItem(index, preset);
        });
    }

    /// <summary>
    /// プリセットの名前だけを変える。変更前の名前も記録し、その名前を選んだアイテムの表示が変わらないようにする。
    /// 読み書きできないときは例外になり、名前は変わらない。
    /// </summary>
    public static void Rename(string psdPath, string name, string newName)
    {
        var path = GetSettingsPath(psdPath);
        var root = Read(path);
        var targets = GetItems(root, name);
        if (targets.Count == 0)
            throw new IOException($"「{name}」が見つかりません。");
        if (GetItems(root, newName).Count > 0)
            throw new IOException($"「{newName}」はすでにあります。");
        CheckWritable(path);
        PsdSettings.Update(psdPath, x => x with
        {
            PresetAliases = AddAlias(x.PresetAliases, name, newName),
            // 以前に同じ名前で削除したものが、あとで使われないようにする
            DeletedPresets = x.DeletedPresets.Remove(name).Remove(newName),
        });

        // 同じ名前が複数あるときに一部だけを変えると、残ったものが使われて表示が変わる
        foreach (var target in targets)
            target["Name"] = newName;
        Write(path, root);
        UpdateStandardSettings(psdPath, current => [.. current.Select(x => x.Name == name ? new PsdPreset(newName, x.Layers, x.LayerPaths) : x)]);
    }

    /// <summary>
    /// プリセットを削除する。同じ名前が複数あれば、すべて削除する。
    /// 表示していたレイヤーを記録し、そのプリセットを選んだアイテムの表示が変わらないようにする。読み書きできないときは例外になり、プリセットは残る。
    /// </summary>
    public static void Delete(string psdPath, string name)
    {
        var path = GetSettingsPath(psdPath);
        var root = Read(path);
        var targets = GetItems(root, name);
        if (targets.Count == 0)
            throw new IOException($"「{name}」が見つかりません。");
        CheckWritable(path);
        // 読み込みと同じく、同じ名前なら最後のものを使う
        if (targets.LastOrDefault(x => x["Layers"] is JArray)?["Layers"] is { } layers)
        {
            ImmutableList<string> ids = [.. layers.Select(id => id.ToString())];
            PsdSettings.Update(psdPath, x =>
            {
                // 変更前の名前にも記録する。あとで同じ名前を別のプリセットに使っても、変更前の名前を選んだアイテムの表示は変わらない
                string[] names = [name, .. x.PresetAliases.Where(alias => alias.Value == name).Select(alias => alias.Key)];
                return x with
                {
                    DeletedPresets = x.DeletedPresets.SetItems(names.Select(key => KeyValuePair.Create(key, ids))),
                    PresetAliases = x.PresetAliases.RemoveRange(names),
                };
            });
        }

        foreach (var target in targets)
            target.Remove();
        Write(path, root);
        UpdateStandardSettings(psdPath, current => current.RemoveAll(x => x.Name == name));
    }

    static List<JObject> GetItems(JObject root, string name)
        => root["Presets"] is JArray presets ? [.. presets.OfType<JObject>().Where(x => x["Name"]?.ToString() == name)] : [];

    /// <summary>
    /// 書き込めなければ例外になる。「名前-extachie.json」への記録は、プリセットだけが変わることがないように先に書く。
    /// 記録だけが残っても、元の名前のプリセットがある間は使わない。
    /// </summary>
    static void CheckWritable(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
    }

    /// <summary>続けて変えても1回でたどれるように、以前の記録も新しい名前に書き換える。</summary>
    static ImmutableDictionary<string, string> AddAlias(ImmutableDictionary<string, string> aliases, string name, string newName)
        => aliases.SetItems(aliases.Where(x => x.Value == name).Select(x => KeyValuePair.Create(x.Key, newName)))
            .SetItem(name, newName)
            .Remove(newName);

    static void Write(string path, JObject root)
    {
        // 標準の PSD 立ち絵が作るファイルには BOM がある。元のファイルになければ付けない
        var encoding = new UTF8Encoding(!File.Exists(path) || HasUtf8Bom(path));
        AtomicFile.Write(path, x => File.WriteAllText(x, root.ToString(Formatting.Indented), encoding));
        cache.TryRemove(path, out _);
    }

    /// <summary>
    /// YMM4 は読み込んだファイル設定を終了するまでキャッシュし、編集するとその内容で上書きする。
    /// 変更が消えないように、キャッシュにも加える。
    /// </summary>
    static void UpdateStandardSettings(string psdPath, Func<ImmutableList<PsdPreset>, ImmutableList<PsdPreset>> update)
    {
        var settings = PsdFileSettings.LoadFromPsdFilePath(psdPath);
        settings.Presets = update(settings.Presets);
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
