using System.Windows;

namespace ExTachie.Editors;

/// <summary>お気に入りタブの1マス。<see cref="FavoriteListView"/> の表示に使うものをまとめる。</summary>
internal interface IFavoriteTile
{
    /// <summary>複数選択で1件と数えるもの。同じものを表すマスは、一緒に選択される。null なら選択できない。</summary>
    object? SelectionKey { get; }

    /// <summary>まとめて外すために選択しているか。</summary>
    bool IsSelected { get; set; }

    /// <summary>名前を入力しているか。</summary>
    bool IsRenaming { get; set; }

    /// <summary>いまの状態を登録するためのマスか。</summary>
    bool IsAdd { get; }

    /// <summary>絵の下に出す名前。null なら出さない。</summary>
    string? Label { get; }

    /// <summary>名前の前にフォルダのアイコンを出すか。</summary>
    Visibility IconVisibility { get; }

    Visibility TileVisibility { get; }
}

/// <summary>お気に入りタブの、見出しとマスのまとまり。</summary>
internal interface IFavoriteGroup
{
    /// <summary>一覧を作り直しても変わらない、まとまりを見分けるための文字列。</summary>
    string Key { get; }

    string Title { get; }

    IReadOnlyList<IFavoriteTile> Items { get; }

    string ToolTip { get; }
}

/// <summary>お気に入りタブで、マスの下に並べる ON/OFF の項目。</summary>
internal sealed class FavoriteToggle(string name, string toolTip, object source) : ObservableItem
{
    public string Name { get; } = name;

    public string ToolTip { get; } = toolTip;

    public object Source { get; } = source;

    public bool IsChecked { get; set => Set(ref field, value); }
}
