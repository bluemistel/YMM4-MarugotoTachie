using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Reflection;

namespace ExTachie;

/// <summary>立ち絵のフォルダ構成（部位ごとのフォルダ名・preset.ini のキー）を扱う。</summary>
internal static class TachiePaths
{
    public static readonly PartKind[] AllParts = Enum.GetValues<PartKind>();

    /// <summary>動く立ち絵と同じ12部位。</summary>
    public static readonly PartKind[] StandardParts = [.. AllParts.Where(x => !IsExtra(x))];

    public static readonly PartKind[] ExtraParts = [PartKind.ExtraFront, PartKind.ExtraUnderHair, PartKind.ExtraOnBody, PartKind.ExtraBack];

    public static bool IsExtra(PartKind kind) => kind >= PartKind.ExtraFront;

    /// <summary>画面に出す部位の名前。</summary>
    public static string GetDisplayName(PartKind kind)
        => typeof(PartKind).GetField(kind.ToString())?.GetCustomAttribute<DisplayAttribute>()?.Name ?? kind.ToString();

    /// <summary>パーツの一覧に出すファイルか。「名前.0.png」「名前.a.png」などのまばたき・口パクのフレームは出さない。</summary>
    public static bool IsListed(string path) => Path.GetFileName(path).Count(c => c == '.') <= 1;

    /// <summary>preset.ini のキー。追加パーツはフォルダ名をキーにする。</summary>
    public static string? GetIniKey(PartKind kind, ExCharacterParameter? cp) => kind switch
    {
        PartKind.Eyebrow => "眉",
        PartKind.Eye => "目",
        PartKind.Mouth => "口",
        PartKind.Hair => "髪",
        PartKind.Complexion => "顔色",
        PartKind.Body => "体",
        PartKind.Back1 => "後1",
        PartKind.Back2 => "後2",
        PartKind.Back3 => "後3",
        PartKind.Etc1 => "他1",
        PartKind.Etc2 => "他2",
        PartKind.Etc3 => "他3",
        _ => NullIfEmpty(cp?.GetExtraFolder(kind)),
    };

    /// <summary>部位のフォルダ名の候補。番号付きのフォルダ（後1）を、まとめたフォルダ（後）より先に探す。</summary>
    public static IEnumerable<string> GetFolderCandidates(PartKind kind, ExCharacterParameter? cp)
    {
        switch (kind)
        {
            case PartKind.Eyebrow: yield return "眉"; break;
            case PartKind.Eye: yield return "目"; break;
            case PartKind.Mouth: yield return "口"; break;
            case PartKind.Hair: yield return "髪"; break;
            case PartKind.Complexion: yield return "顔色"; break;
            case PartKind.Body: yield return "体"; break;
            case PartKind.Back1: yield return "後1"; yield return "後"; break;
            case PartKind.Back2: yield return "後2"; yield return "後"; break;
            case PartKind.Back3: yield return "後3"; yield return "後"; break;
            case PartKind.Etc1: yield return "他1"; yield return "他"; break;
            case PartKind.Etc2: yield return "他2"; yield return "他"; break;
            case PartKind.Etc3: yield return "他3"; yield return "他"; break;
            default:
                var folder = NullIfEmpty(cp?.GetExtraFolder(kind));
                if (folder != null)
                    yield return folder;
                break;
        }
    }

    /// <summary>立ち絵のフォルダの中で、部位のファイルを置くフォルダ。見つからないときは null。</summary>
    public static string? GetPartDirectory(string? tachieDirectory, PartKind kind, ExCharacterParameter? cp)
    {
        if (string.IsNullOrWhiteSpace(tachieDirectory))
            return null;
        foreach (var name in GetFolderCandidates(kind, cp))
        {
            var dir = Path.Combine(tachieDirectory, name);
            if (Directory.Exists(dir))
                return dir;
        }
        return null;
    }

    /// <summary>
    /// 立ち絵のフォルダの中にあるフォルダを、追加パーツのフォルダ名（立ち絵のフォルダからの相対パス）にする。
    /// 立ち絵のフォルダの外か、立ち絵のフォルダそのものなら null。
    /// </summary>
    public static string? ToExtraFolderName(string directory, IEnumerable<string> tachieDirectories)
    {
        var root = tachieDirectories.FirstOrDefault(x => IsUnder(directory, x));
        return root == null ? null : NullIfEmpty(Path.GetRelativePath(root, directory)) is { } name && name != "." ? name : null;
    }

    /// <summary>
    /// パーツのパスを描画する立ち絵のフォルダに合わせる。
    /// 別の立ち絵のフォルダのパスなら、同じ部位・同じファイル名のファイルに置き換える。見つからなければ null。
    /// </summary>
    public static string? MapPart(string? partPath, string? tachieDirectory, PartKind kind, ExCharacterParameter cp)
    {
        if (string.IsNullOrEmpty(partPath) || string.IsNullOrWhiteSpace(tachieDirectory))
            return partPath;
        if (IsUnder(partPath, tachieDirectory))
            return partPath;
        var fileName = Path.GetFileName(partPath);
        foreach (var name in GetFolderCandidates(kind, cp))
        {
            var candidate = Path.Combine(tachieDirectory, name, fileName);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>preset.ini の値（ファイル名）からパーツのパスを作る。</summary>
    public static string? ResolvePresetFile(string tachieDirectory, PartKind kind, ExCharacterParameter cp, string fileName)
    {
        string? first = null;
        foreach (var name in GetFolderCandidates(kind, cp))
        {
            var candidate = Path.Combine(tachieDirectory, name, fileName);
            first ??= candidate;
            if (File.Exists(candidate))
                return candidate;
        }
        return first;
    }

    static bool IsUnder(string path, string directory)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
    }

    static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
