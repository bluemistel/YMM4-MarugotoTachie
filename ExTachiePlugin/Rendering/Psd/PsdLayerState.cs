using System.Collections.Immutable;

namespace ExTachie.Rendering.Psd;

/// <summary>PSD の見せ方。</summary>
/// <param name="PresetItems">プリセットで表示するレイヤーとフォルダの ID。null なら PSD に保存されている表示状態。</param>
/// <param name="Overrides">レイヤーごとの表示・非表示の変更。後ろにあるものを優先する。</param>
internal sealed record PsdAppearance(ImmutableList<string>? PresetItems, IReadOnlyList<PsdLayerOverride> Overrides, PsdFlip Flip)
{
    /// <summary>表示するレイヤーが同じになるか。</summary>
    public bool HasSameLayers(PsdAppearance? other)
        => other != null && ReferenceEquals(PresetItems, other.PresetItems) && Overrides.SequenceEqual(other.Overrides);
}

/// <summary>PSD の見せ方と PSDTool の記法から、表示するレイヤーを決める。</summary>
internal static class PsdLayerState
{
    /// <summary>
    /// 表示にするレイヤーとフォルダ。上の階層のフォルダが非表示なら、含まれていても表示されない。
    /// プリセットは YMM4 で作った見た目を変えないよう、「!」「*」による補正をしない。
    /// </summary>
    public static HashSet<PsdNode> Resolve(PsdDocument document, PsdAppearance appearance)
    {
        var enabled = appearance.PresetItems is { } items
            ? FromIds(document, items.ToHashSet())
            : [.. document.InitialState];
        foreach (var change in appearance.Overrides)
        {
            if (document.FindByPath(change.Path) is not { } node)
                continue;
            if (change.IsVisible)
                Show(node, enabled);
            else
                enabled.Remove(node);
        }
        return enabled;
    }

    /// <summary>表示にする。「*」の付いたものなら、同じフォルダのほかの「*」を非表示にする。</summary>
    public static void Show(PsdNode node, HashSet<PsdNode> enabled)
    {
        if (node.Notation.IsRadio)
        {
            foreach (var sibling in node.Parent!.Children)
            {
                if (sibling.Notation.IsRadio)
                    enabled.Remove(sibling);
            }
        }
        enabled.Add(node);
    }

    /// <summary>
    /// 表示・非表示の変更を加える。
    /// </summary>
    /// <param name="keepsSame">変更しなくても同じ状態になるものも残すか。土台の表示が分からないときに使う。</param>
    /// <param name="resolve">変更の一覧から、表示にするレイヤーとフォルダを求める処理。</param>
    public static ImmutableList<PsdLayerOverride> Change(
        ImmutableList<PsdLayerOverride> overrides,
        IEnumerable<(PsdNode Node, bool IsVisible)> changes,
        Func<ImmutableList<PsdLayerOverride>, HashSet<PsdNode>> resolve,
        bool keepsSame = false)
    {
        foreach (var (node, isVisible) in changes)
        {
            bool isExclusive = isVisible && node.Notation.IsRadio;
            var replaced = isExclusive
                ? node.Parent!.Children.Where(x => x.Notation.IsRadio).Select(x => x.Path).ToHashSet()
                : [node.Path];
            overrides = overrides.RemoveAll(x => replaced.Contains(x.Path));
            if (keepsSame)
            {
                overrides = overrides.Add(new PsdLayerOverride(node.Path, isVisible));
                continue;
            }
            var state = resolve(overrides);
            bool isSame = state.Contains(node) == isVisible
                && !(isExclusive && node.Parent!.Children.Any(x => x != node && x.Notation.IsRadio && state.Contains(x)));
            if (!isSame)
                overrides = overrides.Add(new PsdLayerOverride(node.Path, isVisible));
        }
        return overrides;
    }

    /// <summary>
    /// 変更によって、土台から表示・非表示が変わっているものの場所。
    /// プリセットを変えたときなどは、土台と同じ状態の変更が残ることがあるので、それを除く。
    /// </summary>
    /// <param name="baseState">変更を加える前に、表示になるレイヤーとフォルダ。</param>
    /// <param name="enabled">変更を加えたあとに、表示になるレイヤーとフォルダ。</param>
    public static HashSet<string> GetChangedPaths(PsdDocument document, IEnumerable<PsdLayerOverride> overrides, HashSet<PsdNode> baseState, HashSet<PsdNode> enabled)
        => [.. overrides.Select(x => x.Path).Where(x => document.FindByPath(x) is { } node && baseState.Contains(node) != enabled.Contains(node))];

    static HashSet<PsdNode> FromIds(PsdDocument document, HashSet<string> ids)
        => [.. document.AllNodes.Where(x => ids.Contains(x.Id))];

    /// <summary>PSD に保存されている表示状態に、PSDTool と同じ補正をしたもの。</summary>
    public static HashSet<PsdNode> GetInitial(PsdDocument document)
    {
        var enabled = new HashSet<PsdNode>();
        foreach (var node in document.AllNodes)
        {
            if (!node.Notation.IsRadio && (node.Notation.IsForced || node.IsVisibleByDefault))
                enabled.Add(node);
        }
        foreach (var folder in document.AllNodes.Where(x => x.IsFolder).Prepend(document.Root))
        {
            // 複数が表示になっていれば、いちばん上だけを表示する。1つも表示になっていなければ、いちばん上を表示する
            var radios = folder.Children.Where(x => x.Notation.IsRadio);
            if ((radios.FirstOrDefault(x => x.IsVisibleByDefault) ?? radios.FirstOrDefault()) is { } selected)
                enabled.Add(selected);
        }
        // 反転用のレイヤーが表示になっていれば、通常のレイヤーに置き換える
        foreach (var pair in document.FlipPairs)
        {
            if (!enabled.Remove(pair.Flipped))
                continue;
            CopyState(pair.Flipped, pair.Normal, enabled);
            enabled.Add(pair.Normal);
        }
        return enabled;
    }

    /// <summary>名前が同じ子のレイヤーに、表示状態を写す。</summary>
    static void CopyState(PsdNode from, PsdNode to, HashSet<PsdNode> enabled)
    {
        foreach (var (source, target) in MatchChildren(from, to))
        {
            if (enabled.Contains(source))
                enabled.Add(target);
            else
                enabled.Remove(target);
            CopyState(source, target, enabled);
        }
    }

    static IEnumerable<(PsdNode From, PsdNode To)> MatchChildren(PsdNode from, PsdNode to)
    {
        var sources = from.Children.ToDictionary(x => (x.Name, x.Ordinal));
        foreach (var child in to.Children)
        {
            if (sources.TryGetValue((child.Name, child.Ordinal), out var source))
                yield return (source, child);
        }
    }

    /// <summary>自身と、上の階層のフォルダがすべて表示になっているレイヤーの ID。</summary>
    public static HashSet<string> GetVisibleLayers(PsdDocument document, HashSet<PsdNode> enabled)
    {
        var result = new HashSet<string>();
        AddVisibleLayers(document.Root, enabled.Contains, result);
        return result;
    }

    public static void AddVisibleLayers(PsdNode folder, Func<PsdNode, bool> isEnabled, HashSet<string> result)
    {
        foreach (var node in folder.Children)
        {
            if (!isEnabled(node))
                continue;
            if (node.IsFolder)
                AddVisibleLayers(node, isEnabled, result);
            else
                result.Add(node.Id);
        }
    }

    /// <summary>
    /// 表示しているレイヤーを、対応する反転用のレイヤーに入れ替える。
    /// まばたき・口パクで入れ替わったあとのレイヤーに対して行う。
    /// </summary>
    /// <param name="enabled">表示にするレイヤーとフォルダ。片方のフォルダにしかないレイヤーは、この状態に従う。</param>
    public static void ApplyFlip(PsdDocument document, HashSet<string> layers, HashSet<PsdNode> enabled, PsdFlip flip)
    {
        var target = flip switch
        {
            PsdFlip.Horizontal => PsdFlipTargets.X,
            PsdFlip.Vertical => PsdFlipTargets.Y,
            PsdFlip.Both => PsdFlipTargets.XY,
            _ => PsdFlipTargets.None,
        };
        if (target == PsdFlipTargets.None)
            return;
        // プリセットに別の向きの反転用レイヤーが入っていれば、先に通常のレイヤーへ戻す
        foreach (var (normal, flipped) in document.FlipPairs)
        {
            if (!flipped.Notation.Flip.HasFlag(target))
                Move(flipped, normal, layers, enabled);
        }
        foreach (var (normal, flipped) in document.FlipPairs)
        {
            if (flipped.Notation.Flip.HasFlag(target))
                Move(normal, flipped, layers, enabled);
        }
    }

    /// <summary>from で表示しているレイヤーを、to の中の同じ名前のレイヤーに置き換える。</summary>
    static void Move(PsdNode from, PsdNode to, HashSet<string> layers, HashSet<PsdNode> enabled)
    {
        var active = (from.IsFolder ? from.Descendants().Where(x => !x.IsFolder) : [from]).Select(x => x.Id).Where(layers.Contains).ToHashSet();
        if (active.Count == 0)
            return;
        layers.ExceptWith(active);
        if (to.IsFolder)
            AddMatched(from, to);
        else
            layers.Add(to.Id);

        void AddMatched(PsdNode source, PsdNode target)
        {
            var matches = MatchChildren(source, target).ToDictionary(x => x.To, x => x.From);
            foreach (var child in target.Children)
            {
                if (matches.TryGetValue(child, out var matched))
                {
                    if (child.IsFolder)
                    {
                        if (matched.Descendants().Any(x => !x.IsFolder && active.Contains(x.Id)))
                            AddMatched(matched, child);
                    }
                    else if (active.Contains(matched.Id))
                    {
                        layers.Add(child.Id);
                    }
                    continue;
                }
                if (!enabled.Contains(child))
                    continue;
                if (child.IsFolder)
                    AddVisibleLayers(child, enabled.Contains, layers);
                else
                    layers.Add(child.Id);
            }
        }
    }

    /// <summary>上の階層も含めて表示になっているか。</summary>
    public static bool IsVisible(PsdNode node, HashSet<PsdNode> enabled)
    {
        for (var current = node; current.Parent != null; current = current.Parent)
        {
            if (!enabled.Contains(current))
                return false;
        }
        return true;
    }
}
