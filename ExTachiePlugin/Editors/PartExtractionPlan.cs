namespace ExTachie.Editors;

/// <summary>
/// タイムラインに重なっている表情（表情アイテムとボイスアイテム）。
/// IsNeutral は、エフェクトがなく、目と口のアニメーションが既定であること。いちばん下に来る表情が替わっても、見た目が変わらない。
/// </summary>
/// <param name="Settings">エフェクトと、目と口のアニメーションを引き継ぐときのコピー元。引き継げなければ null。</param>
internal sealed record TimelineFace(int Layer, int Start, int End, HashSet<PartKind> Parts, bool IsNeutral, object? Settings)
{
    public bool Overlaps(int start, int end) => Start < end && start < End;
}

/// <summary>抜き出した表情アイテムを置くレイヤー。</summary>
/// <param name="IsPreserved">見た目が変わらない位置か。</param>
/// <param name="Primary">元の表情アイテムより下に置くときに、設定を引き継ぐ表情。まばたき・口・エフェクトは、いちばん下の表情アイテムのものが使われる。</param>
internal readonly record struct PartExtractionPlace(int Layer, bool IsPreserved, TimelineFace? Primary);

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
        // 下（番号が大きい）ほど優先されるので、下から先に探す。上に置くと、間にある立ち絵アイテムに隠れて見つけにくい
        var layers = Enumerable.Range(sourceLayer + 1, LayerLimit - sourceLayer).Concat(Enumerable.Range(0, sourceLayer).Reverse());
        foreach (var layer in layers)
        {
            if (!isFree(layer))
                continue;
            var primary = source != null && layer > sourceLayer ? FindPrimary(layer) : null;
            if (IsPreserved(layer, primary))
                return new(layer, true, primary);
            fallback ??= new(layer, false, primary);
        }
        return fallback;

        // 元のアイテムとの間に、同じ区間の表情アイテム（前に抜き出したものなど）があれば、いま使われているのはその設定
        TimelineFace FindPrimary(int layer)
            => others.Where(x => x.Layer > sourceLayer && x.Layer < layer).MaxBy(x => x.Layer) is { Settings: not null } lowest && lowest.Start == source.Start && lowest.End == source.End
                ? lowest : source;

        bool IsPreserved(int layer, TimelineFace? primary)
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
                else if (other.Layer > sourceLayer && other.Layer < layer && (hasPart || (primary == source && (!other.IsNeutral || !source.IsNeutral))))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
