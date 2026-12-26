namespace ExTachie.Rendering.Psd;

/// <summary>反転用のレイヤー（名前の末尾が :flipx など）が使われる反転。</summary>
[Flags]
internal enum PsdFlipTargets
{
    None = 0,
    X = 1,
    Y = 2,
    XY = 4,
}

/// <summary>
/// PSDTool のレイヤー名の記法。
/// 「!名前」は常に表示、「*名前」は同じフォルダの中で1つだけ表示、「名前:flipx」「名前:flipy」「名前:flipxy」は反転したときだけ使うレイヤー。
/// </summary>
/// <param name="DisplayName">記法を除いた名前。</param>
/// <param name="BaseName">:flipx などを除いた名前。先頭の「!」「*」は残る。反転用のレイヤーと通常のレイヤーは、この名前で対応する。</param>
internal sealed record PsdLayerNotation(string DisplayName, string BaseName, bool IsForced, bool IsRadio, PsdFlipTargets Flip)
{
    public static PsdLayerNotation Parse(string rawName)
    {
        var name = rawName.TrimEnd('\0');
        var flip = PsdFlipTargets.None;
        // 「体:flipx:flipy」のように複数並べられる
        while (name.LastIndexOf(':') is >= 0 and var index)
        {
            var target = name[(index + 1)..] switch
            {
                "flipx" => PsdFlipTargets.X,
                "flipy" => PsdFlipTargets.Y,
                "flipxy" => PsdFlipTargets.XY,
                _ => PsdFlipTargets.None,
            };
            if (target == PsdFlipTargets.None)
                break;
            flip |= target;
            name = name[..index];
        }

        // 記号だけの名前と「!?」は記法として扱わない（PSDTool と同じ）
        bool hasPrefix = rawName.TrimEnd('\0') is { Length: > 1 } and not "!?";
        bool isForced = hasPrefix && name.StartsWith('!');
        bool isRadio = hasPrefix && name.StartsWith('*');
        return new PsdLayerNotation(isForced || isRadio ? name[1..] : name, name, isForced, isRadio, flip);
    }
}
