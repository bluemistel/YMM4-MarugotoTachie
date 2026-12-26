namespace ExTachie.Editors;

/// <summary>
/// タイムラインに重なっている表情（表情アイテムとボイスアイテム）。
/// IsNeutral は、エフェクトがなく、目と口のアニメーションが既定であること。いちばん下に来る表情が替わっても、見た目が変わらない。
/// </summary>
internal sealed record TimelineFace(int Layer, int Start, int End, HashSet<PartKind> Parts, bool IsNeutral)
{
    public bool Overlaps(int start, int end) => Start < end && start < End;
}

/// <summary>抜き出した表情アイテムを置くレイヤー。</summary>
/// <param name="IsPreserved">見た目が変わらない位置か。</param>
/// <param name="IsPrimary">元の表情アイテムより下に置くか。まばたき・口・エフェクトは、いちばん下の表情アイテムのものが使われる。</param>
internal readonly record struct PartExtractionPlace(int Layer, bool IsPreserved, bool IsPrimary);

internal static class PartExtractionPlan
{
    public const int LayerLimit = 999;

    /// <summary>
    /// 抜き出した表情アイテムを置くレイヤーを決める。見た目が変わらないレイヤーのうち、元のアイテムに近いものを選ぶ。
    /// </summary>
    /// <param name="sourceLayer">元のアイテムのレイヤー。</param>
    /// <param name="source">元の表情。立ち絵アイテムから抜き出すときは null。</param>
    /// <param name="others">元のアイテムと時間が重なる、ほかの表情。</param>
    /// <param name="parts">抜き出す部位。</param>
    /// <param name="isRemoved">元のアイテムから外すか。</param>
    /// <param name="isFree">そのレイヤーに置けるか。</param>
    /// <returns>置けるレイヤーがなければ null。</returns>
    public static PartExtractionPlace? Find(int sourceLayer, TimelineFace? source, IReadOnlyList<TimelineFace> others, HashSet<PartKind> parts, bool isRemoved, Func<int, bool> isFree)
    {
        PartExtractionPlace? fallback = null;
        // 元の表情アイテムより上（番号が小さい）なら、いちばん下の表情アイテムが替わらないので、先に探す
        var layers = Enumerable.Range(0, sourceLayer).Reverse().Concat(Enumerable.Range(sourceLayer + 1, LayerLimit - sourceLayer));
        foreach (var layer in layers)
        {
            if (!isFree(layer))
                continue;
            bool isPrimary = source != null && layer > sourceLayer;
            if (IsPreserved(layer))
                return new(layer, true, isPrimary);
            fallback ??= new(layer, false, isPrimary);
        }
        return fallback;

        bool IsPreserved(int layer)
        {
            foreach (var other in others)
            {
                bool hasPart = other.Parts.Overlaps(parts);
                if (source == null)
                {
                    // 立ち絵アイテムの設定は、どの表情よりも優先が低い
                    if (other.Layer < layer && (hasPart || !other.IsNeutral))
                        return false;
                }
                else if (layer < sourceLayer)
                {
                    // 元のアイテムより優先が低い表情が、同じ部位に出てこないようにする
                    if (isRemoved && hasPart && other.Layer < sourceLayer && other.Layer > layer)
                        return false;
                }
                else if (other.Layer > sourceLayer && other.Layer < layer && (hasPart || !other.IsNeutral || !source.IsNeutral))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
