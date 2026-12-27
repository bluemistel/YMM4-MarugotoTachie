using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExTachie;

/// <summary>お気に入り。同じフォルダにあるレイヤーかフォルダを1つ以上まとめたもの。</summary>
internal sealed class PsdFavorite
{
    /// <summary>レイヤーかフォルダの場所（<see cref="Rendering.Psd.PsdNode.Path"/>）。</summary>
    public ImmutableList<string> Layers { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    public bool HasSameLayers(IEnumerable<string> layers) => Layers.ToHashSet().SetEquals(layers);
}

/// <summary>お気に入りに登録した、フォルダの中のレイヤーの状態。クリックすると、この状態に戻す。</summary>
internal sealed record PsdFolderState
{
    /// <summary>同じフォルダの状態を複数登録できるので、見分けるために使う。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>フォルダの場所（<see cref="Rendering.Psd.PsdNode.Path"/>）。</summary>
    public string Folder { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>表示・非表示にするレイヤーとフォルダ。<see cref="Folder"/> に続く部分だけを記録する。あとから PSD に追加されたレイヤーは、どちらにも入らず、状態を変えない。</summary>
    public ImmutableList<string> Shown { get; init; } = [];
    public ImmutableList<string> Hidden { get; init; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    public bool HasSameContent(PsdFolderState other) => Id == other.Id && Folder == other.Folder && Name == other.Name
        && Shown.SequenceEqual(other.Shown) && Hidden.SequenceEqual(other.Hidden);
}

internal enum PsdAnimationKind
{
    Eye,
    Mouth,
}

/// <summary>あいうえおの口。設定していないものは null。</summary>
internal sealed record PsdVowels
{
    public string? A { get; init; }
    public string? I { get; init; }
    public string? U { get; init; }
    public string? E { get; init; }
    public string? O { get; init; }
}

/// <summary>
/// 目パチ・口パクの1組。コマには、レイヤーとフォルダのどちらも使える。フォルダは中身ごと1つのコマになる。
/// 「開き」のどれかが表示されているときに、ほかのコマへ入れ替える。
/// </summary>
internal sealed record PsdAnimationSet
{
    public PsdAnimationKind Kind { get; init; }

    /// <summary>ふだん表示しているコマ。「笑い目」「怒り目」のように、同じ「閉じ」を使うものをまとめて登録できる。</summary>
    public ImmutableList<string> Opens { get; init; } = [];

    /// <summary>「開き」に近いものから順に並ぶ。</summary>
    public ImmutableList<string> Middles { get; init; } = [];

    public string? Closed { get; init; }

    public PsdVowels Vowels { get; init; } = new();

    /// <summary>まばたきの開始と間隔（秒）。0 ならキャラクターの設定を使う。どこにも開始がなければ、間隔と同じにする。</summary>
    public double BlinkStart { get; init; }
    public double BlinkInterval { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

/// <summary>
/// PSD ごとの追加の設定。PSD と同じフォルダの「名前-extachie.json」に保存し、すべてのプロジェクトで共有する。
/// YMM4 の「名前-ymm.json」は、YMM4 の設定画面で保存すると未知の項目が消えるので使わない。
/// </summary>
internal sealed record PsdSettings
{
    static readonly JsonSerializerOptions options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public ImmutableList<PsdFavorite> Favorites { get; init; } = [];

    /// <summary>
    /// 中身をお気に入りに登録したフォルダの場所。中身は保存せず、PSD から毎回求める。
    /// Favorites に入れると、以前のバージョンがフォルダの登録として扱うので、別の項目にする。
    /// </summary>
    public ImmutableList<string> FavoriteFolders { get; init; } = [];

    /// <summary>FavoriteFolders の中身のうち、お気に入りから外したものの場所。</summary>
    public ImmutableList<string> FavoriteExclusions { get; init; } = [];

    /// <summary>状態ごと登録したフォルダ。</summary>
    public ImmutableList<PsdFolderState> FavoriteStates { get; init; } = [];

    public ImmutableList<PsdAnimationSet> Animations { get; init; } = [];

    /// <summary>
    /// プリセットの変更前の名前 → いまの名前。アイテムはプリセットを名前で記録するので、名前を変える前に選んだアイテムの表示を変えないために使う。
    /// </summary>
    public ImmutableDictionary<string, string> PresetAliases { get; init; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// 削除したプリセットの名前 → 表示していたレイヤーの ID。削除する前に選んだアイテムの表示を変えないために使う。
    /// </summary>
    public ImmutableDictionary<string, ImmutableList<string>> DeletedPresets { get; init; } = ImmutableDictionary<string, ImmutableList<string>>.Empty;

    /// <summary>新しいバージョンのプラグインで保存した項目を、書き戻すときに消さないために残す。</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }

    // 描画では毎フレーム参照するので、読み込んだ内容を共有する。保存すると、開いている立ち絵にもすぐ反映される
    static readonly ConcurrentDictionary<string, PsdSettings> shared = new();

    /// <summary>描画に使う設定。最後に読み込んだか保存した内容を返す。</summary>
    public static PsdSettings GetShared(string psdPath) => shared.GetValueOrDefault(psdPath) ?? Reload(psdPath);

    /// <summary>ファイルから読み直す。読み取れなければ、設定がないものとして描画する。</summary>
    public static PsdSettings Reload(string psdPath)
    {
        try
        {
            return Load(psdPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 使用中のファイルは、あとで読めるようになるので、空の設定をキャッシュしない
            ErrorGuard.Log($"お気に入りと目パチ・口パクの設定を読み取れませんでした: {GetFilePath(psdPath)}", ex);
            return shared.GetValueOrDefault(psdPath) ?? new PsdSettings();
        }
        catch (JsonException ex)
        {
            ErrorGuard.Log($"お気に入りと目パチ・口パクの設定の内容が正しくありません: {GetFilePath(psdPath)}", ex);
            return shared[psdPath] = new PsdSettings();
        }
    }

    /// <summary>保存したときに発火する。引数は PSD のパスと保存した内容。</summary>
    public static event Action<string, PsdSettings>? Saved;

    public static string GetFilePath(string psdPath)
        => Path.Combine(Path.GetDirectoryName(psdPath) ?? string.Empty, Path.GetFileNameWithoutExtension(psdPath) + "-extachie.json");

    /// <summary>ファイルがなければ空の設定を返す。読み取れないときは例外になる。</summary>
    public static PsdSettings Load(string psdPath)
    {
        string json;
        try
        {
            json = File.ReadAllText(GetFilePath(psdPath));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return shared[psdPath] = new PsdSettings();
        }
        var settings = JsonSerializer.Deserialize<PsdSettings>(json, options) ?? throw new JsonException("設定がありません。");
        return shared[psdPath] = settings with
        {
            Favorites = [.. (settings.Favorites ?? []).Where(x => x?.Layers is { Count: > 0 } layers && layers.All(path => !string.IsNullOrEmpty(path)))],
            FavoriteFolders = [.. RemoveEmpty(settings.FavoriteFolders).Distinct()],
            FavoriteExclusions = [.. RemoveEmpty(settings.FavoriteExclusions).Distinct()],
            FavoriteStates = [.. (settings.FavoriteStates ?? []).Where(x => !string.IsNullOrEmpty(x?.Folder)).Select((x, i) => x with
            {
                Id = string.IsNullOrEmpty(x.Id) ? $"#{i}" : x.Id,
                Name = x.Name ?? string.Empty,
                Shown = RemoveEmpty(x.Shown),
                Hidden = RemoveEmpty(x.Hidden),
            }).DistinctBy(x => x.Id)],
            PresetAliases = (settings.PresetAliases ?? ImmutableDictionary<string, string>.Empty).RemoveRange(settings.PresetAliases?.Where(x => string.IsNullOrEmpty(x.Value)).Select(x => x.Key) ?? []),
            DeletedPresets = (settings.DeletedPresets ?? ImmutableDictionary<string, ImmutableList<string>>.Empty).RemoveRange(settings.DeletedPresets?.Where(x => x.Value == null).Select(x => x.Key) ?? []),
            Animations = [.. (settings.Animations ?? []).OfType<PsdAnimationSet>().Select(x => x with
            {
                Opens = RemoveEmpty(x.Opens),
                Middles = RemoveEmpty(x.Middles),
                Vowels = x.Vowels ?? new(),
            })],
        };

        static ImmutableList<string> RemoveEmpty(ImmutableList<string>? paths) => [.. (paths ?? []).Where(x => !string.IsNullOrEmpty(x))];
    }

    /// <summary>
    /// 変更して保存する。別のウィンドウや別の YMM4 での変更を消さないように、読み直してから変更する。
    /// 読み書きできないときは例外になり、ファイルは変わらない。
    /// </summary>
    public static void Update(string psdPath, Func<PsdSettings, PsdSettings> update)
    {
        var current = Load(psdPath);
        var settings = update(current);
        if (ReferenceEquals(settings, current))
            return;
        settings.Save(psdPath);
        shared[psdPath] = settings;
        Saved?.Invoke(psdPath, settings);
    }

    void Save(string psdPath)
    {
        var path = GetFilePath(psdPath);
        var json = JsonSerializer.Serialize(this, options);
        AtomicFile.Write(path, x => File.WriteAllText(x, json));
    }
}
