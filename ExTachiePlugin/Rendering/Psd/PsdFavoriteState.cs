namespace ExTachie.Rendering.Psd;

/// <summary>お気に入りを選んだときに、どのレイヤーの表示を変えるかを決める。</summary>
internal static class PsdFavoriteState
{
    /// <summary>
    /// お気に入りの1つに替えるための変更。登録していないレイヤーは、「*」の入れ替えを除いて変えない。
    /// </summary>
    /// <param name="selected">選んだお気に入りのレイヤー。</param>
    /// <param name="favorites">同じフォルダにあるすべてのお気に入り。</param>
    public static List<(PsdNode Node, bool IsVisible)> GetChanges(IReadOnlyList<PsdNode> selected, IEnumerable<IReadOnlyList<PsdNode>> favorites, HashSet<PsdNode> enabled)
    {
        // 「*」だけを選んだときに「頬染め」のような独立したレイヤーまで消えないよう、「*」と組にして登録したものだけを非表示にする
        bool hasNormal = selected.Any(x => !x.Notation.IsRadio);
        return [.. favorites
            .Where(x => hasNormal || x.Any(node => node.Notation.IsRadio))
            .SelectMany(x => x)
            .Distinct()
            .Where(x => !x.Notation.IsRadio && !x.Notation.IsForced && enabled.Contains(x) && !selected.Contains(x))
            .Select(x => (x, false)),
            .. selected.Where(x => !x.Notation.IsForced).Select(x => (x, true))];
    }

    /// <summary>表示中のお気に入りか。組の一部だけを登録したものは、組が表示中なら含めない。</summary>
    public static bool IsActive(IReadOnlyList<PsdNode> favorite, IEnumerable<IReadOnlyList<PsdNode>> favorites, HashSet<PsdNode> enabled)
        => favorite.All(enabled.Contains)
            && !favorites.Any(x => x.Count > favorite.Count && x.All(enabled.Contains) && favorite.All(x.Contains));

    /// <summary>1つの組にまとめられるか。「*」は同じフォルダで1つしか表示できない。</summary>
    public static bool CanCombine(PsdNode a, PsdNode b)
        => a != b && a.Parent == b.Parent && !(a.Notation.IsRadio && b.Notation.IsRadio);
}
