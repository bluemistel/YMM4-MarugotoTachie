using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ExTachie;

/// <summary>
/// 動く立ち絵の preset.ini（UTF-8）の読み書き。
/// 動く立ち絵の12部位のキー（眉・目・口・髪・顔色・体・後1～3・他1～3）に加えて、
/// 追加パーツはフォルダ名をキーにして保存する。
/// </summary>
internal static class PresetIni
{
    public static string GetPath(string tachieDirectory) => Path.Combine(tachieDirectory, "preset.ini");

    /// <summary>プリセット名の一覧を、preset.ini の順で返す。</summary>
    public static IReadOnlyList<(string Name, IReadOnlyDictionary<string, string> Values)> Load(string? tachieDirectory)
    {
        var result = new List<(string, IReadOnlyDictionary<string, string>)>();
        if (string.IsNullOrWhiteSpace(tachieDirectory))
            return result;
        var path = GetPath(tachieDirectory);
        if (!File.Exists(path))
            return result;

        string? name = null;
        Dictionary<string, string> values = [];
        foreach (var raw in File.ReadLines(path, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                if (name != null)
                    result.Add((name, values));
                name = line[1..^1];
                values = [];
                continue;
            }
            var pair = line.Split(';')[0].Split('=', 2);
            if (name != null && pair.Length == 2 && !string.IsNullOrWhiteSpace(pair[1]))
                values[pair[0].Trim()] = pair[1].Trim();
        }
        if (name != null)
            result.Add((name, values));
        return result;
    }

    /// <summary>プリセットの値を部位ごとのパスにする。</summary>
    public static Dictionary<PartKind, string?> ToParts(IReadOnlyDictionary<string, string> values, string tachieDirectory, ExCharacterParameter cp)
    {
        var parts = new Dictionary<PartKind, string?>();
        foreach (var kind in TachiePaths.AllParts)
        {
            var key = TachiePaths.GetIniKey(kind, cp);
            if (key != null && values.TryGetValue(key, out var fileName))
                parts[kind] = TachiePaths.ResolvePresetFile(tachieDirectory, kind, cp, fileName);
        }
        return parts;
    }

    /// <summary>preset.ini の末尾にプリセットを足す。同じ名前があれば置き換える。</summary>
    public static void Save(string tachieDirectory, string name, ExPartsParameterBase parameter, ExCharacterParameter cp)
    {
        var path = GetPath(tachieDirectory);
        var lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).ToList() : [];
        RemoveSection(lines, name);

        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
            lines.RemoveAt(lines.Count - 1);
        if (lines.Count > 0)
            lines.Add(string.Empty);

        lines.Add($"[{name}]");
        foreach (var kind in TachiePaths.AllParts)
        {
            var key = TachiePaths.GetIniKey(kind, cp);
            var file = Path.GetFileName(parameter.GetPart(kind));
            if (key != null && !string.IsNullOrWhiteSpace(file))
                lines.Add($"{key}={file}");
        }
        lines.Add(string.Empty);
        // 元のファイルに BOM があれば残す。YMM4 が保存した preset.ini は BOM 付き
        var encoding = new UTF8Encoding(HasUtf8Bom(path));
        AtomicFile.Write(path, x => File.WriteAllLines(x, lines, encoding));
    }

    /// <summary>プリセットの名前だけを変える。ほかの行・改行・BOM は変えない。</summary>
    public static void Rename(string tachieDirectory, string name, string newName)
    {
        var path = GetPath(tachieDirectory);
        var (lines, encoding) = ReadWithNewLines(path);
        string section = $"[{name}]";
        bool isFound = false;
        for (int i = 0; i < lines.Count; i += 2)
        {
            if (lines[i].Trim() != section)
                continue;
            lines[i] = lines[i].Replace(section, $"[{newName}]", StringComparison.Ordinal);
            isFound = true;
        }
        if (!isFound)
            throw new IOException($"「{name}」が見つかりません。");
        AtomicFile.Write(path, x => File.WriteAllText(x, string.Concat(lines), encoding));
    }

    /// <summary>
    /// プリセットを削除する。同じ名前が複数あれば、すべて削除する。
    /// ほかの行・改行・BOM は変えない。次のプリセットの説明かもしれないので、値よりあとにあるコメントも残す。
    /// </summary>
    public static void Delete(string tachieDirectory, string name)
    {
        var path = GetPath(tachieDirectory);
        var (lines, encoding) = ReadWithNewLines(path);
        bool isFound = false;
        for (int i = 0; i < lines.Count;)
        {
            if (lines[i].Trim() != $"[{name}]")
            {
                i += 2;
                continue;
            }
            int end = i + 2;
            for (int j = end; j < lines.Count && !(lines[j].Trim() is var line && line.StartsWith('[') && line.EndsWith(']')); j += 2)
            {
                if (!string.IsNullOrWhiteSpace(lines[j]) && lines[j].TrimStart()[0] is not (';' or '#'))
                    end = j + 2;
            }
            while (end < lines.Count && string.IsNullOrWhiteSpace(lines[end]))
                end += 2;
            lines.RemoveRange(i, Math.Min(end, lines.Count) - i);
            isFound = true;
        }
        if (!isFound)
            throw new IOException($"「{name}」が見つかりません。");
        AtomicFile.Write(path, x => File.WriteAllText(x, string.Concat(lines), encoding));
    }

    /// <summary>行と改行に分けて読む。偶数番目が行、奇数番目が改行になる。UTF-8 でなければ例外になる。</summary>
    static (List<string> Lines, Encoding Encoding) ReadWithNewLines(string path)
    {
        var encoding = new UTF8Encoding(HasUtf8Bom(path), true);
        var text = encoding.GetString(File.ReadAllBytes(path)).TrimStart('\ufeff');
        return ([.. Regex.Split(text, "(\r\n|\r|\n)")], encoding);
    }

    static bool HasUtf8Bom(string path)
    {
        if (!File.Exists(path))
            return true;
        Span<byte> head = stackalloc byte[3];
        using var stream = File.OpenRead(path);
        return stream.Read(head) == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
    }

    static void RemoveSection(List<string> lines, string name)
    {
        int start = lines.FindIndex(x => x.Trim() == $"[{name}]");
        if (start < 0)
            return;
        int end = start + 1;
        while (end < lines.Count && !lines[end].TrimStart().StartsWith('['))
            end++;
        lines.RemoveRange(start, end - start);
    }

    /// <summary>プリセット名に使えない文字があるか。</summary>
    public static bool IsValidName(string name)
        => !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['[', ']', '=', '\r', '\n', ';']) < 0;
}
