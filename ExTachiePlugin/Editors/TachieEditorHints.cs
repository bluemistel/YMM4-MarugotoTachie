using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ExTachie.Rendering;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

/// <summary>最後に描画した立ち絵アイテムの設定。</summary>
internal sealed record TachieEditorHint(TachieSlot Slot, string PsdPreset, ImmutableList<PsdLayerOverride> PsdLayers);

/// <summary>
/// 描画した立ち絵アイテムの設定を、キャラクターごとに記録する。
/// 表情アイテムの設定欄には立ち絵アイテムの情報が渡されないので、どの立ち絵のどの表示に重ねるのかをここから求める。
/// </summary>
internal static class TachieEditorHints
{
    static readonly ConcurrentDictionary<string, TachieEditorHint> hints = new();

    public static void Report(ExCharacterParameter cp, TachieSlot slot, ExItemParameter ip)
    {
        var key = GetKey(cp);
        // 毎フレーム呼ばれるので、変わったときだけ書き込む
        if (!hints.TryGetValue(key, out var current) || current.Slot != slot || current.PsdPreset != ip.PsdPreset || !ReferenceEquals(current.PsdLayers, ip.PsdLayers))
            hints[key] = new TachieEditorHint(slot, ip.PsdPreset, ip.PsdLayers);
    }

    /// <summary>表情アイテムを最後に描画したときの立ち絵アイテムと、重なっていた表情アイテム。</summary>
    sealed record FaceBase(ExItemParameter Item, IReadOnlyList<ActiveFace> Faces, int Index);

    static readonly ConditionalWeakTable<ExFaceParameter, FaceBase> faceBases = [];

    public static void ReportFaces(IReadOnlyList<ActiveFace> faces, ExItemParameter ip)
    {
        for (int i = 0; i < faces.Count; i++)
        {
            // 「最後の表情を維持」で残っている表情は、重なっていた相手が一部しか残っていないので記録しない
            if (faces[i].IsHeld)
                continue;
            if (!faceBases.TryGetValue(faces[i].Parameter, out var current) || current.Index != i || !ReferenceEquals(current.Item, ip) || !HasSameParameters(current.Faces, faces))
                faceBases.AddOrUpdate(faces[i].Parameter, new FaceBase(ip, faces, i));
        }

        static bool HasSameParameters(IReadOnlyList<ActiveFace> a, IReadOnlyList<ActiveFace> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!ReferenceEquals(a[i].Parameter, b[i].Parameter))
                    return false;
            }
            return true;
        }
    }

    /// <summary>
    /// 表情アイテムが重なる土台（立ち絵アイテムと、優先が低い表情アイテム）の見せ方。まだ描画していなければ null。
    /// 記録したあとの編集も反映されるように、いまの設定から求める。
    /// </summary>
    public static PsdAppearance? FindBase(ExFaceParameter face, string psdPath)
        => faceBases.TryGetValue(face, out var x) ? FaceResolver.ResolvePsdAppearance(psdPath, x.Faces, x.Item, x.Index + 1) : null;

    /// <summary>
    /// PSD のアイテムで、「PSDのレイヤー」の変更を重ねる前の見せ方（土台）。反転は含まない。
    /// IsKnown が false なら推測したもので、実際の表示と違うことがある。
    /// </summary>
    public static (PsdAppearance Appearance, bool IsKnown) GetPsdBase(ExCharacterParameter cp, ExPartsParameterBase owner, string psdPath)
    {
        // プリセットを選んでいない表情アイテムは、立ち絵アイテムと、重なっているほかの表情アイテムの表示に重なる
        if (owner is ExFaceParameter face && string.IsNullOrWhiteSpace(face.PsdPreset))
        {
            if (FindBase(face, psdPath) is { } known)
                return (known with { Flip = PsdFlip.None }, true);
            var hint = Find(cp);
            return (new PsdAppearance(PsdPresets.Find(psdPath, hint?.PsdPreset ?? string.Empty), hint?.PsdLayers ?? [], PsdFlip.None), false);
        }
        return (new PsdAppearance(PsdPresets.Find(psdPath, owner.PsdPreset), [], PsdFlip.None), true);
    }

    /// <summary>
    /// 描画に使う部位のファイル。表情アイテムに設定がない部位は、最後に描画したときに重なっていたアイテムから求める。
    /// まだ描画していなければ item の設定を使う。
    /// </summary>
    public static string? ResolvePart(PartKind kind, ExPartsParameterBase owner, ExItemParameter? item)
        => owner is ExFaceParameter face && faceBases.TryGetValue(face, out var x)
            ? FaceResolver.ResolvePart(kind, x.Faces, x.Item)
            : owner.GetPart(kind) is { Length: > 0 } part ? part : item?.GetPart(kind);

    /// <summary>owner の部位を未選択にしたときに、描画に使うファイル。まだ描画していない表情アイテムでは、item の設定を使う。</summary>
    public static string? ResolveUnselectedPart(PartKind kind, ExPartsParameterBase owner, ExItemParameter? item)
    {
        if (owner is not ExFaceParameter face)
            return null;
        if (!faceBases.TryGetValue(face, out var x))
            return item?.GetPart(kind);
        // 差分合成をしないときは、いちばん優先する表情アイテムだけが使われる
        IReadOnlyList<ActiveFace> faces = x.Item.IsDifferentialComposite || x.Index > 0 ? [.. x.Faces.Where(y => !ReferenceEquals(y.Parameter, face))] : [];
        return FaceResolver.ResolvePart(kind, faces, x.Item);
    }

    /// <summary>表情アイテムに設定がない部位で、下に重なるアイテムから使われるファイル。まだ描画していなければ null。</summary>
    public static string? ResolveBasePart(PartKind kind, ExFaceParameter face)
    {
        if (!faceBases.TryGetValue(face, out var x))
            return null;
        // 差分合成をしないときは、重なっているほかの表情アイテムは使われない
        IReadOnlyList<ActiveFace> faces = x.Item.IsDifferentialComposite ? [.. x.Faces.Skip(x.Index + 1)] : [];
        return FaceResolver.ResolvePart(kind, faces, x.Item);
    }

    /// <summary>表情アイテムを最後に描画したときの立ち絵アイテム。まだ描画していなければ null。</summary>
    public static ExItemParameter? FindItem(ExFaceParameter face) => faceBases.TryGetValue(face, out var x) ? x.Item : null;

    public static TachieEditorHint? Find(ExCharacterParameter cp) => hints.GetValueOrDefault(GetKey(cp));

    /// <summary>設定欄で編集する立ち絵。切り替えない表情アイテムでは、最後に描画した立ち絵を使う。削除された立ち絵は、描画と同じ立ち絵に読み替える。</summary>
    public static TachieSlot GetSlot(ExCharacterParameter? cp, ExPartsParameterBase? owner)
    {
        if (cp == null)
            return owner?.EditorTachieSlot ?? TachieSlot.Main;
        var slot = owner is ExFaceParameter face ? face.SwitchSlot : owner?.EditorTachieSlot;
        if (slot is { } x && cp.HasTachie(x))
            return x;
        return owner is ExFaceParameter && Find(cp) is { } hint ? hint.Slot : TachieSlot.Main;
    }

    // 描画と設定欄ではキャラクターの設定が別のインスタンスになることがあるので、内容で対応させる
    static string GetKey(ExCharacterParameter cp) => $"{cp.MainKind}|{cp.Directory}|{cp.MainPsdPath}|{cp.SubTachiesKey}";
}
