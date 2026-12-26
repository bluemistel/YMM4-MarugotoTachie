namespace ExTachie.Editors;

/// <summary>外したお気に入りを元の場所に戻す。</summary>
internal static class FavoriteRestorer
{
    /// <summary>
    /// <paramref name="original"/> で前にあったもののうち、いちばん近いもののすぐ後ろに入れる。
    /// 外したあとに登録されたものや、すでに登録し直されたものは変えない。
    /// </summary>
    /// <param name="original">外す前の一覧。</param>
    /// <param name="removed">外したもの。</param>
    public static void Restore<T>(IList<T> current, IReadOnlyList<T> original, IEnumerable<T> removed, Func<T, string> getKey)
    {
        var keys = current.Select(getKey).ToList();
        var removedKeys = removed.Select(getKey).ToHashSet();
        int position = 0;
        foreach (var item in original)
        {
            var key = getKey(item);
            int index = keys.IndexOf(key);
            if (index >= 0)
            {
                position = index + 1;
            }
            else if (removedKeys.Contains(key))
            {
                current.Insert(position, item);
                keys.Insert(position, key);
                position++;
            }
        }
    }
}
