using ExTachie.Rendering.Psd;
using System.Runtime.CompilerServices;
using YukkuriMovieMaker.Player.Video;

namespace ExTachie.Rendering;

/// <summary>立ち絵アイテムの中での表情アイテム。Start・End は立ち絵アイテムの先頭からのフレーム。</summary>
internal sealed record ActiveFace(ExFaceParameter Parameter, int Start, int End, int Layer, bool IsHeld);

/// <summary>
/// 表情アイテムから、描画に使う表情を決める。
/// 重なった表情アイテムは、タイムラインでいちばん下（レイヤーの番号が大きい）ものを優先する。
/// 「最後の表情を維持」のために、これまでに描画した表情アイテムの範囲を記録しておく。
/// YMM4 はアイテムを編集するたびに描画処理を作り直すので、記録は立ち絵アイテムのパラメーターに結び付けて持つ。
/// </summary>
internal static class FaceResolver
{
    static readonly ConditionalWeakTable<ExItemParameter, Dictionary<(int Start, int Layer), ActiveFace>> histories = new();

    /// <summary>描画に使う表情アイテム。優先する順（いちばん下が先頭）。</summary>
    public static IReadOnlyList<ActiveFace> Resolve(TachieSourceDescription desc, ExItemParameter ip)
    {
        var history = histories.GetOrCreateValue(ip);
        // プレビューと動画出力が同時に描画することがあるので、記録はロックして読み書きする
        lock (history)
            return Resolve(desc, ip, history);
    }

    static List<ActiveFace> Resolve(TachieSourceDescription desc, ExItemParameter ip, Dictionary<(int Start, int Layer), ActiveFace> history)
    {
        int now = desc.ItemPosition.Frame;
        var faces = new List<ActiveFace>();
        foreach (var face in desc.Tachie.Faces)
        {
            if (face.FaceParameter is not ExFaceParameter fp)
                continue;
            int start = now - face.ItemPosition.Frame;
            var active = new ActiveFace(fp, start, start + face.ItemDuration.Frame, face.Layer, false);
            faces.Add(active);
            // 表情アイテムを動かしたときは、前の位置の記録を消す
            foreach (var key in history.Where(x => ReferenceEquals(x.Value.Parameter, fp) && x.Key != (start, face.Layer)).Select(x => x.Key).ToList())
                history.Remove(key);
            history[(start, face.Layer)] = active;
        }

        if (faces.Count == 0 && ip.KeepLastFace)
            faces.AddRange(FindLastFaces(history, now));

        faces.Sort((a, b) => b.Layer.CompareTo(a.Layer));
        return faces;
    }

    /// <summary>いまより前に終わった表情アイテムのうち、最後に表示されていたもの。</summary>
    static List<ActiveFace> FindLastFaces(Dictionary<(int Start, int Layer), ActiveFace> history, int now)
    {
        var ended = history.Values.Where(x => x.End <= now).ToList();
        if (ended.Count == 0)
            return [];
        int lastEnd = ended.Max(x => x.End);
        return ended
            .Where(x => x.Start < lastEnd && x.End >= lastEnd)
            .Select(x => x with { IsHeld = true })
            .ToList();
    }

    /// <summary>部位のパーツを決める。表情アイテムに設定がなければ立ち絵アイテムの設定を使う。</summary>
    public static string? ResolvePart(PartKind kind, IReadOnlyList<ActiveFace> faces, ExItemParameter ip)
    {
        if (ip.IsDifferentialComposite)
        {
            foreach (var face in faces)
            {
                var part = face.Parameter.GetPart(kind);
                if (!string.IsNullOrEmpty(part))
                    return part;
            }
        }
        else if (faces.Count > 0)
        {
            var part = faces[0].Parameter.GetPart(kind);
            if (!string.IsNullOrEmpty(part))
                return part;
        }
        return ip.GetPart(kind);
    }

    /// <summary>
    /// 「目のアニメーション」を使う表情アイテム。目の画像か、既定以外のアニメーションを設定しているものを、部位のパーツと同じ順に探す。
    /// どれにもなければ、いちばん優先する表情アイテム（アニメーションは既定）。
    /// </summary>
    /// <param name="usesParts">部位の画像を使う立ち絵か。PSD では、残っている画像の設定を無視する。</param>
    public static ActiveFace? ResolveEyeFace(IReadOnlyList<ActiveFace> faces, ExItemParameter ip, bool usesParts)
        => ResolveAnimationFace(faces, ip, x => x.HasEyeAnimation || (usesParts && !string.IsNullOrEmpty(x.Eye)));

    /// <summary>「口のアニメーション」を使う表情アイテム。決め方は <see cref="ResolveEyeFace"/> と同じ。</summary>
    public static ActiveFace? ResolveMouthFace(IReadOnlyList<ActiveFace> faces, ExItemParameter ip, bool usesParts)
        => ResolveAnimationFace(faces, ip, x => x.HasMouthAnimation || (usesParts && !string.IsNullOrEmpty(x.Mouth)));

    static ActiveFace? ResolveAnimationFace(IReadOnlyList<ActiveFace> faces, ExItemParameter ip, Func<ExFaceParameter, bool> isSet)
        => (ip.IsDifferentialComposite ? faces.FirstOrDefault(x => isSet(x.Parameter)) : null) ?? faces.FirstOrDefault();

    /// <summary>
    /// 使う立ち絵。表情アイテムの「立ち絵の切り替え」を優先する。
    /// 削除された立ち絵への切り替えは使わない。立ち絵アイテムの立ち絵が削除されていれば、基本の立ち絵を使う。
    /// </summary>
    public static TachieSlot ResolveSlot(IReadOnlyList<ActiveFace> faces, ExItemParameter ip, ExCharacterParameter cp)
    {
        foreach (var face in faces)
        {
            if (face.Parameter.SwitchSlot is { } slot && cp.HasTachie(slot))
                return slot;
        }
        return cp.HasTachie(ip.TachieSlot) ? ip.TachieSlot : TachieSlot.Main;
    }

    /// <summary>
    /// PSD の見せ方。プリセットは、いちばん優先する表情アイテムのものを使う。
    /// レイヤーごとの変更はプリセットに重ねる。プリセットより優先が低いアイテムの変更は、プリセットで上書きされたものとして使わない。
    /// </summary>
    /// <param name="start">この番号より前にある（優先が高い）表情アイテムを除く。表情アイテムが重なる土台を求めるときに使う。</param>
    public static PsdAppearance ResolvePsdAppearance(string psdPath, IReadOnlyList<ActiveFace> faces, ExItemParameter ip, int start = 0)
    {
        var overrides = new List<PsdLayerOverride>();
        var preset = ip.PsdPreset;
        bool isPresetInFace = false;
        for (int i = start; i < faces.Count && !isPresetInFace; i++)
        {
            var parameter = faces[i].Parameter;
            if (i == 0 || ip.IsDifferentialComposite)
                overrides.InsertRange(0, parameter.PsdLayers);
            if (!string.IsNullOrWhiteSpace(parameter.PsdPreset))
            {
                preset = parameter.PsdPreset;
                isPresetInFace = true;
            }
        }
        if (!isPresetInFace)
            overrides.InsertRange(0, ip.PsdLayers);
        return new PsdAppearance(PsdPresets.Find(psdPath, preset), overrides, ip.PsdFlip);
    }
}
