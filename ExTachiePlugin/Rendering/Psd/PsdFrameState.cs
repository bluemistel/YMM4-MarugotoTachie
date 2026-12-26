using YukkuriMovieMaker.Plugin.Voice;

namespace ExTachie.Rendering.Psd;

/// <summary>アイテムとキャラクターの、目と口の動きの設定。</summary>
internal readonly record struct PsdMotion(BlinkTiming Blink, ExMouthAnimation Mouth, double MouthSensitivity);

/// <summary>目パチ・口パクの組を、PSD のレイヤーとフォルダに対応させたもの。見つからないコマは除く。</summary>
internal sealed class PsdFrameSet
{
    public PsdAnimationSet Source { get; }
    public IReadOnlyList<PsdNode> Opens { get; }
    public IReadOnlyList<PsdNode> Middles { get; }
    public PsdNode? Closed { get; }

    readonly PsdNode?[] vowels;

    public PsdFrameSet(PsdDocument document, PsdAnimationSet source)
    {
        Source = source;
        Opens = [.. source.Opens.Select(document.FindByPath).OfType<PsdNode>().Distinct()];
        Middles = [.. source.Middles.Select(document.FindByPath).OfType<PsdNode>()];
        Closed = Find(source.Closed);
        vowels = [Find(source.Vowels.A), Find(source.Vowels.I), Find(source.Vowels.U), Find(source.Vowels.E), Find(source.Vowels.O)];

        PsdNode? Find(string? path) => string.IsNullOrEmpty(path) ? null : document.FindByPath(path);
    }

    public bool HasVowels => vowels.Any(x => x != null);

    /// <summary>「開き」以外のコマがあるか。</summary>
    public bool HasFrames => Middles.Count > 0 || Closed != null;

    /// <summary>開き具合（1で開いている、0で閉じている）に合うコマ。</summary>
    public PsdNode GetFrame(PsdNode open, double openRate)
    {
        IReadOnlyList<PsdNode> frames = Closed == null ? [open, .. Middles] : [open, .. Middles, Closed];
        return frames[Math.Clamp((int)(frames.Count * (1 - openRate)), 0, frames.Count - 1)];
    }

    /// <summary>母音に合うコマ。設定していない母音は「開き」、口を閉じているときは「閉じ」になる。</summary>
    public PsdNode GetFrame(PsdNode open, MouthShape shape) => shape switch
    {
        MouthShape.A => vowels[0] ?? open,
        MouthShape.I => vowels[1] ?? open,
        MouthShape.U => vowels[2] ?? open,
        MouthShape.E => vowels[3] ?? open,
        MouthShape.O => vowels[4] ?? open,
        _ => Closed ?? open,
    };
}

/// <summary>「開き」をほかのコマに入れ替える。</summary>
internal static class PsdFrameState
{
    /// <summary>
    /// コマにしたフォルダの中身の表示状態。プリセットには表示していないフォルダの中身が入っていないことがあるので、
    /// PSD の初期状態にレイヤーごとの変更だけを重ねる。
    /// </summary>
    public static HashSet<PsdNode> GetContents(PsdDocument document, PsdAppearance appearance, HashSet<PsdNode> enabled)
        => appearance.PresetItems == null ? enabled : PsdLayerState.Resolve(document, appearance with { PresetItems = null });

    /// <param name="layers">表示しているレイヤーの ID。書き換える。</param>
    /// <param name="contents">コマの中身の表示状態。</param>
    public static void Replace(HashSet<string> layers, PsdNode open, PsdNode frame, HashSet<PsdNode> contents)
    {
        if (open == frame)
            return;
        layers.ExceptWith(GetAllLayers(open));
        if (frame.IsFolder)
            PsdLayerState.AddVisibleLayers(frame, contents.Contains, layers);
        else
            layers.Add(frame.Id);
    }

    public static IEnumerable<string> GetAllLayers(PsdNode node) => node.Descendants().Prepend(node).Where(x => !x.IsFolder).Select(x => x.Id);
}
