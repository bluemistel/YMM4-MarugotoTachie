namespace ExTachie.Editors;

/// <summary>タイムラインに重なっている表情（表情アイテムとボイスアイテム）。</summary>
/// <param name="Parts">画像を選んでいる部位と、その画像。</param>
/// <param name="Eye">「目のアニメーション」の設定。既定なら null。</param>
/// <param name="Mouth">「口のアニメーション」の設定。既定なら null。</param>
/// <param name="EffectOwner">エフェクトを設定しているアイテム。エフェクトがなければ null。</param>
internal sealed record TimelineFace(int Layer, int Start, int End, IReadOnlyDictionary<PartKind, string> Parts, object? Eye, object? Mouth, object? EffectOwner)
{
    public bool Overlaps(int start, int end) => Start < end && start < End;
}

/// <summary>抜き出した表情アイテムを置く場所。</summary>
/// <param name="Face">置いたあとの表情。</param>
/// <param name="IsPreserved">見た目が変わらない位置か。</param>
internal readonly record struct PartExtractionPlace(TimelineFace Face, bool IsPreserved);

internal static class PartExtractionPlan
{
    public const int LayerLimit = 999;

    /// <summary>抜き出した表情アイテムを置くレイヤーを決める。見た目が変わらないレイヤーのうち、元のアイテムのすぐ下から順に探す。</summary>
    /// <param name="sourceLayer">元のアイテムのレイヤー。</param>
    /// <param name="source">元の表情。立ち絵アイテムから抜き出すときは null。</param>
    /// <param name="remaining">部位を外したあとの元の表情。</param>
    /// <param name="others">元のアイテムと時間が重なる、ほかの表情。</param>
    /// <param name="extracted">抜き出した表情。レイヤーとエフェクトは、置く場所に合わせて決める。</param>
    /// <param name="isFree">そのレイヤーに置けるか。</param>
    /// <returns>置けるレイヤーがなければ null。</returns>
    public static PartExtractionPlace? Find(int sourceLayer, TimelineFace? source, TimelineFace? remaining, IReadOnlyList<TimelineFace> others, TimelineFace extracted, Func<int, bool> isFree)
    {
        var before = Sort(source == null ? others : [.. others, source]);
        PartExtractionPlace? fallback = null;
        (bool IsBelow, int Count, bool IsPreserved)? last = null;
        // 下（番号が大きい）ほど優先されるので、下から先に探す。上に置くと、間にある立ち絵アイテムに隠れて見つけにくい
        foreach (var layer in Enumerable.Range(sourceLayer + 1, LayerLimit - sourceLayer).Concat(Enumerable.Range(0, sourceLayer).Reverse()))
        {
            if (!isFree(layer))
                continue;
            bool isBelow = layer > sourceLayer;
            var face = extracted with { Layer = layer, EffectOwner = source != null && isBelow ? FindEffectOwner(layer) : null };
            // 見た目は、ほかの表情との上下関係だけで決まる
            int count = others.Count(x => x.Layer < layer);
            if (last is not { } x || x.IsBelow != isBelow || x.Count != count)
                last = (isBelow, count, HasSameLook(before, Sort([.. others, face, .. remaining == null ? [] : new[] { remaining }]), extracted));
            if (last.Value.IsPreserved)
                return new(face, true);
            fallback ??= new(face, false);
        }
        return fallback;

        // YMM4 は、いちばん下の表情のエフェクトだけを使う。
        // 元のアイテムとの間に同じ区間の表情（前に抜き出したものなど）があれば、いま使われているのはそのエフェクト
        object? FindEffectOwner(int layer)
            => others.Where(x => x.Layer > sourceLayer && x.Layer < layer).MaxBy(x => x.Layer) is { } lowest && lowest.Start == source.Start && lowest.End == source.End
                ? lowest.EffectOwner : source.EffectOwner;
    }

    static List<TimelineFace> Sort(IEnumerable<TimelineFace> faces) => [.. faces.OrderByDescending(x => x.Layer)];

    /// <summary>抜き出した表情がある区間で、使われる画像・アニメーション・エフェクトが同じか。</summary>
    static bool HasSameLook(List<TimelineFace> before, List<TimelineFace> after, TimelineFace extracted)
    {
        var times = before.SelectMany(x => new[] { x.Start, x.End }).Append(extracted.Start).Where(x => x >= extracted.Start && x < extracted.End).Distinct();
        return times.All(time =>
        {
            var x = before.FindAll(f => f.Overlaps(time, time + 1));
            var y = after.FindAll(f => f.Overlaps(time, time + 1));
            // 抜き出した部位以外は、どちらも同じ表情アイテムの画像が使われる。どの表情にもなければ、立ち絵アイテムの画像が使われる
            return extracted.Parts.All(p => FindPart(x, p.Key, p.Value) == FindPart(y, p.Key, p.Value))
                && Equals(x.Find(f => f.Eye != null || f.Parts.ContainsKey(PartKind.Eye))?.Eye, y.Find(f => f.Eye != null || f.Parts.ContainsKey(PartKind.Eye))?.Eye)
                && Equals(x.Find(f => f.Mouth != null || f.Parts.ContainsKey(PartKind.Mouth))?.Mouth, y.Find(f => f.Mouth != null || f.Parts.ContainsKey(PartKind.Mouth))?.Mouth)
                && ReferenceEquals(x.FirstOrDefault()?.EffectOwner, y.FirstOrDefault()?.EffectOwner);
        });
    }

    static string FindPart(List<TimelineFace> faces, PartKind kind, string itemPart) => faces.Find(x => x.Parts.ContainsKey(kind))?.Parts[kind] ?? itemPart;
}
