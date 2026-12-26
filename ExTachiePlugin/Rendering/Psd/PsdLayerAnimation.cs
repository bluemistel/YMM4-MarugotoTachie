using System.Collections.Immutable;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin.Tachie.Psd;
using YukkuriMovieMaker.Plugin.Voice;

namespace ExTachie.Rendering.Psd;

/// <summary>
/// 目パチ・口パクで、表示するレイヤーを入れ替える。
/// 「目パチ・口パクの設定」で登録した組（-extachie.json）を先に使い、残りのレイヤーに PSD のファイル設定（-ymm.json）を使う。
/// ファイル設定で選ばれるレイヤーは、アイテムの設定が既定なら YMM4 標準の PSD 立ち絵（目は既定、口は母音優先）と同じになる。
/// </summary>
internal sealed class PsdLayerAnimation(PsdDocument document)
{
    readonly PsdFileSettings settings = PsdFileSettings.LoadFromPsdFilePath(document.FilePath);

    // YMM4 のツールでファイル設定が編集されるとリストごと差し替わるので、参照が変わったら作り直す
    ImmutableList<PsdEyeAnimation>? eyeSource;
    ImmutableList<PsdMouthAnimation>? mouthSource;
    ImmutableList<PsdVowelMouthAnimation>? vowelSource;
    List<PsdEyeAnimation> eyes = [];
    List<PsdMouthAnimation> mouths = [];
    List<PsdVowelMouthAnimation> vowels = [];
    ImmutableList<PsdAnimationSet>? setSource;
    List<PsdFrameSet> sets = [];

    /// <param name="layers">まばたき・口パクがないときに表示するレイヤーの ID。</param>
    /// <param name="enabled">表示にするレイヤーとフォルダ。</param>
    /// <param name="contents">フォルダをコマにしたときの、中身の表示状態。</param>
    /// <param name="mouthRate">口の開き具合（1で開いている、0で閉じている）。</param>
    public HashSet<string> Apply(IReadOnlySet<string> layers, HashSet<PsdNode> enabled, HashSet<PsdNode> contents, PsdMotion motion, double mouthRate, MouthShape mouthShape)
    {
        Resolve();
        var result = new HashSet<string>(layers);
        var replaced = ApplySets(result, enabled, contents, motion, mouthRate, mouthShape);

        var activeEyes = eyes.Where(x => IsActive(x.Layers[0])).ToList();
        var activeMouths = mouths.Where(x => IsActive(x.Layers[0])).ToList();
        var activeVowels = vowels.Where(x => IsActive(x.Key)).ToList();

        foreach (var eye in activeEyes)
            result.Remove(eye.Layers[0]);
        foreach (var mouth in activeMouths)
            result.Remove(mouth.Layers[0]);
        foreach (var vowel in activeVowels)
            result.Remove(vowel.Key);

        // 同じ口に母音と音量の両方の設定があれば、表情アイテムの「口のアニメーション」で優先するほうを使う
        bool prefersVolume = motion.Mouth == ExMouthAnimation.VolumeLipSyncPriority;
        foreach (var vowel in activeVowels.DistinctBy(x => x.Key))
        {
            if (!prefersVolume || !activeMouths.Any(x => x.Layers[0] == vowel.Key))
                result.Add(motion.Mouth == ExMouthAnimation.AlwaysOpen ? vowel.Key : GetMouthLayer(vowel, motion.Mouth == ExMouthAnimation.AlwaysClose ? MouthShape.Silent : mouthShape));
        }
        foreach (var mouth in activeMouths.DistinctBy(x => x.Layers[0]))
        {
            if (prefersVolume || !activeVowels.Any(x => x.Key == mouth.Layers[0]))
                result.Add(GetFrame(mouth.Layers, GetMouthOpenRate(motion.Mouth, mouthRate)));
        }
        foreach (var eye in activeEyes)
            result.Add(GetFrame(eye.Layers, motion.Blink.GetOpenRate(eye.Offset, eye.Interval, GetDefaultSeconds(0), GetDefaultSeconds(1))));
        return result;

        bool IsActive(string id) => layers.Contains(id) && !replaced.Contains(id);
    }

    /// <summary>登録した組を使う。戻り値は、組が受け持ったレイヤーの ID。</summary>
    HashSet<string> ApplySets(HashSet<string> layers, HashSet<PsdNode> enabled, HashSet<PsdNode> contents, PsdMotion motion, double mouthRate, MouthShape mouthShape)
    {
        var replaced = new HashSet<string>();
        var used = new HashSet<PsdNode>();
        foreach (var set in sets)
        {
            foreach (var open in set.Opens)
            {
                if (!PsdLayerState.IsVisible(open, enabled) || !used.Add(open))
                    continue;
                replaced.UnionWith(PsdFrameState.GetAllLayers(open));
                var frame = set.Source.Kind == PsdAnimationKind.Eye
                    ? set.GetFrame(open, motion.Blink.GetOpenRate(set.Source.BlinkStart, set.Source.BlinkInterval,
                        BlinkTiming.GetDefaultSeconds(document.FilePath, 0), BlinkTiming.GetDefaultSeconds(document.FilePath, 1)))
                    : GetMouthFrame(set, open, motion.Mouth, mouthRate, mouthShape);
                PsdFrameState.Replace(layers, open, frame, contents);
            }
        }
        return replaced;
    }

    static PsdNode GetMouthFrame(PsdFrameSet set, PsdNode open, ExMouthAnimation mode, double mouthRate, MouthShape shape)
    {
        // 片方の設定しかなければ、優先の指定に関係なくそれを使う
        bool usesVowels = set.HasVowels && (mode != ExMouthAnimation.VolumeLipSyncPriority || !set.HasFrames);
        return mode switch
        {
            ExMouthAnimation.AlwaysOpen => open,
            ExMouthAnimation.AlwaysClose => set.GetFrame(open, 0.0),
            _ => usesVowels ? set.GetFrame(open, shape) : set.GetFrame(open, mouthRate),
        };
    }

    static double GetMouthOpenRate(ExMouthAnimation mode, double mouthRate) => mode switch
    {
        ExMouthAnimation.AlwaysOpen => 1,
        ExMouthAnimation.AlwaysClose => 0,
        _ => mouthRate,
    };

    /// <summary>設定がないときの値。YMM4 標準と同じく、ファイルごとに 5～10 秒の間で決まる。</summary>
    double GetDefaultSeconds(int index) => 5 + StatelessRandom.GetDouble(document.FilePath.GetHashCode(), index) * 5;

    /// <summary>1枚目が開いた状態、最後が閉じた状態。</summary>
    static string GetFrame(ImmutableList<string> layers, double openRate)
        => layers[Math.Clamp((int)(layers.Count * (1 - openRate)), 0, layers.Count - 1)];

    static string GetMouthLayer(PsdVowelMouthAnimation animation, MouthShape shape) => shape switch
    {
        MouthShape.A => animation.A,
        MouthShape.I => animation.I,
        MouthShape.U => animation.U,
        MouthShape.E => animation.E,
        MouthShape.O => animation.O,
        _ => animation.Silence,
    };

    void Resolve()
    {
        var animations = PsdSettings.GetShared(document.FilePath).Animations;
        if (!ReferenceEquals(setSource, animations))
        {
            setSource = animations;
            sets = [.. animations.Select(x => new PsdFrameSet(document, x))];
        }
        if (ReferenceEquals(eyeSource, settings.EyeAnimations) && ReferenceEquals(mouthSource, settings.MouthAnimations) && ReferenceEquals(vowelSource, settings.MouthVowelAnimations))
            return;
        eyeSource = settings.EyeAnimations;
        mouthSource = settings.MouthAnimations;
        vowelSource = settings.MouthVowelAnimations;
        eyes = [.. eyeSource.Where(x => !x.Layers.IsEmpty).Select(x => new PsdEyeAnimation(ResolveAll(x.Layers, x.LayerPaths), x.Offset, x.Interval))];
        mouths = [.. mouthSource.Where(x => !x.Layers.IsEmpty).Select(x => new PsdMouthAnimation(ResolveAll(x.Layers, x.LayerPaths)))];
        vowels = [.. vowelSource.Select(x => new PsdVowelMouthAnimation(
            document.ResolveId(x.Key, x.KeyPath),
            document.ResolveId(x.A, x.APath),
            document.ResolveId(x.I, x.IPath),
            document.ResolveId(x.U, x.UPath),
            document.ResolveId(x.E, x.EPath),
            document.ResolveId(x.O, x.OPath),
            document.ResolveId(x.Silence, x.SilencePath)))];
    }

    ImmutableList<string> ResolveAll(ImmutableList<string> ids, ImmutableList<string> paths)
        => [.. ids.Select((id, i) => document.ResolveId(id, i < paths.Count ? paths[i] : null))];
}
