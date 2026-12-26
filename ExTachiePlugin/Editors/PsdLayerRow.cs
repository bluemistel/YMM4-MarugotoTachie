using System.Windows;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

/// <summary>PSD のレイヤーのツリーの1行。</summary>
internal sealed class PsdLayerRow(PsdNode node, int depth, Func<HashSet<string>, Task<BitmapSource?>?> loadThumbnail) : PsdThumbnailItem(loadThumbnail)
{
    const double IndentWidth = 14;

    public PsdNode Node { get; } = node;

    public string Name => Node.Notation.DisplayName;

    public Thickness Indent { get; } = new(depth * IndentWidth, 0, 0, 0);

    public Visibility ExpanderVisibility => Node.IsFolder && Node.Children.Count > 0 ? Visibility.Visible : Visibility.Hidden;
    public Visibility RadioVisibility => ToVisibility(Node.Notation.IsRadio);
    public Visibility PinVisibility => ToVisibility(Node.Notation.IsForced);
    public Visibility CheckVisibility => ToVisibility(!Node.Notation.IsRadio && !Node.Notation.IsForced);

    public bool IsExpanded { get; private set => Set(ref field, value); }

    /// <summary>表示になっているか。</summary>
    public bool IsChecked { get; private set => Set(ref field, value); }

    /// <summary>お気に入りの組にするために選んでいるか。</summary>
    public bool IsSelected { get; private set => Set(ref field, value); }

    public Visibility ChangedVisibility { get; private set => Set(ref field, value); } = Visibility.Collapsed;

    /// <summary>お気に入りに登録しているか。</summary>
    public bool IsFavorite { get; private set => Set(ref field, value); }

    /// <summary>お気に入りの「フォルダ」のタブにあるか。</summary>
    public Visibility FolderMarkVisibility { get; private set => Set(ref field, value); } = Visibility.Collapsed;

    /// <summary>☆を出すか。「!」は常に表示なので登録できない。</summary>
    public Visibility StarVisibility { get; private set => Set(ref field, value); } = Visibility.Collapsed;

    /// <param name="isChanged">このアイテムで変更しているか。</param>
    public void Update(bool isChecked, bool isParentVisible, bool isChanged, bool isFavorite, bool isInFolderTab, bool canRegister, bool isSelected, bool isExpanded, HashSet<string> thumbnailLayers)
    {
        IsChecked = isChecked;
        ItemOpacity = isParentVisible ? 1 : 0.5;
        ChangedVisibility = ToVisibility(isChanged);
        IsFavorite = isFavorite;
        FolderMarkVisibility = ToVisibility(isInFolderTab);
        StarVisibility = ToVisibility(canRegister && !Node.Notation.IsForced);
        IsSelected = isSelected;
        IsExpanded = isExpanded;
        SetThumbnailLayers(thumbnailLayers);
    }
}
