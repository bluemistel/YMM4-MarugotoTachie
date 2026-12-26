using System.Text;
using System.Text.RegularExpressions;

namespace ExTachie.Rendering.Psd;

/// <summary>「目」「口」のフォルダの中身を、名前から目パチ・口パクのコマに振り分ける。</summary>
internal static partial class PsdFrameGuess
{
    /// <summary>名前の番号だけが違うものを、開きから閉じへの連番とみなす最大の数。これより多いものは表情の種類とみなす。</summary>
    const int MaxSequenceLength = 5;

    /// <summary>「中間」に入れる最大の数。「半目 右」「半目 左」のように多く並ぶものは、表情の種類とみなす。</summary>
    const int MaxMiddleCount = 3;

    /// <param name="defaultKind">フォルダの名前から目か口かが分からないときの種類。</param>
    /// <param name="enabled">いま表示にしているレイヤーとフォルダ。</param>
    /// <returns>コマにできるものがなければ null。</returns>
    public static PsdAnimationSet? Create(PsdNode folder, PsdAnimationKind defaultKind, HashSet<PsdNode> enabled, Func<PsdNode, bool> isFlipped)
    {
        var candidates = folder.Children.Where(x => !x.Notation.IsForced && !isFlipped(x)).ToList();
        if (candidates.Count == 0)
            return null;

        var kind = GetKind(folder.Notation.DisplayName) ?? defaultKind;
        var keys = candidates.ToDictionary(x => x, x => Normalize(x.Notation.DisplayName));
        var vowels = kind == PsdAnimationKind.Mouth ? "あいうえお".Select(vowel => candidates.Find(x => GetVowel(keys[x]) == vowel)).ToArray() : new PsdNode?[5];
        // 「あ」だけのように母音がそろっていなければ、口の形の名前とみなさない
        if (vowels.Count(x => x != null) < 3)
            vowels = new PsdNode?[5];

        var closed = candidates.Find(x => ClosedPattern().IsMatch(keys[x]) && !MiddlePattern().IsMatch(keys[x])) ?? (kind == PsdAnimationKind.Mouth ? candidates.Find(x => ClosedMouthPattern().IsMatch(keys[x])) : null);
        var middles = candidates.Where(x => x != closed && !vowels.Contains(x) && MiddlePattern().IsMatch(keys[x])).ToList();
        if (middles.Count > MaxMiddleCount)
            middles.Clear();
        var rest = candidates.Where(x => x != closed && !middles.Contains(x)).ToList();
        // フォルダが非表示なら、中の選択は利用者が選んだものとは限らないので、名前を優先する
        var shown = rest.Find(enabled.Contains);
        var open = (PsdLayerState.IsVisible(folder, enabled) ? shown : null)
            ?? rest.Find(x => OpenPattern().IsMatch(keys[x])) ?? vowels[0] ?? shown ?? rest.FirstOrDefault();

        if (closed == null && middles.Count == 0 && !vowels.Any(x => x != null) && open != null && candidates.Count <= MaxSequenceLength
            // 2つ以上が同時に表示されていれば、入れ替えるものではなく「瞳」「ハイライト」のように重ねる部品とみなす
            && candidates.Count(enabled.Contains) <= 1
            && ((candidates.Count == 2 && candidates.All(x => x.Notation.IsRadio)) || candidates.Select(x => NumberPattern().Replace(keys[x], string.Empty)).Distinct().Count() == 1))
        {
            // 「目1」「目2」のように番号だけが違うものは、番号の順に開きから閉じへ並んでいるとみなす
            var sequence = candidates.Where(x => x != open).OrderBy(x => GetNumber(keys[x])).ToList();
            closed = sequence.LastOrDefault();
            middles = [.. sequence.SkipLast(1)];
        }

        return new PsdAnimationSet
        {
            Kind = kind,
            Opens = open == null ? [] : [open.Path],
            Middles = [.. middles.Select(x => x.Path)],
            Closed = closed?.Path,
            Vowels = new PsdVowels { A = vowels[0]?.Path, I = vowels[1]?.Path, U = vowels[2]?.Path, E = vowels[3]?.Path, O = vowels[4]?.Path },
        };
    }

    public static PsdAnimationKind? GetKind(string folderName)
    {
        var name = Normalize(folderName);
        if (MouthFolderPattern().IsMatch(name))
            return PsdAnimationKind.Mouth;
        return EyeFolderPattern().IsMatch(name) ? PsdAnimationKind.Eye : null;
    }

    static string Normalize(string name)
        => string.Concat(name.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Trim().Select(c => c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c));

    static char? GetVowel(string key) => VowelDecorationPattern().Replace(key, string.Empty) switch
    {
        "あ" or "a" => 'あ',
        "い" or "i" => 'い',
        "う" or "u" => 'う',
        "え" or "e" => 'え',
        "お" or "o" => 'お',
        _ => null,
    };

    static int GetNumber(string key) => int.TryParse(NumberPattern().Match(key).Value, out int number) ? number : 0;

    [GeneratedRegex("閉|とじ|つむ|つぶ|瞑|close|まばたき")]
    private static partial Regex ClosedPattern();

    [GeneratedRegex("^(口)?(ん|む|n|-|ー|0)$")]
    private static partial Regex ClosedMouthPattern();

    [GeneratedRegex("中間|^中目?[0-9]*$|半|half|mid|薄目|うすめ|少し|すこし")]
    private static partial Regex MiddlePattern();

    [GeneratedRegex("開|あけ|open|通常|普通|ふつう|基本|でふぉ|default")]
    private static partial Regex OpenPattern();

    [GeneratedRegex("口|くち|mouth|りっぷ|lip")]
    private static partial Regex MouthFolderPattern();

    [GeneratedRegex("目|眼(?!鏡|帯)|瞳|まぶた|eye")]
    private static partial Regex EyeFolderPattern();

    [GeneratedRegex(@"口|くち|mouth|の|[\s_\-\.\(\)\[\]「」0-9]")]
    private static partial Regex VowelDecorationPattern();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex NumberPattern();
}
