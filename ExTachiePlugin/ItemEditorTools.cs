using System.ComponentModel;
using ExTachie.Editors;
using YukkuriMovieMaker.Plugin;

namespace ExTachie;

// YMM4 のレイアウトには、ViewModel の完全な型名（ExTachie.FolderPartsToolViewModel と ExTachie.PsdLayersToolViewModel）が保存される。
// 変えると利用者のウィンドウの配置が失われるので、名前空間とクラス名は変えない。

/// <summary>「別ウィンドウ」で開く「立ち絵のパーツ」。YMM4 のほかのパネルとドッキングできる。</summary>
public sealed class FolderPartsToolPlugin : IToolPlugin
{
    internal const string WindowTitle = "立ち絵のパーツ";

    public string Name => WindowTitle;

    public PluginDetailsAttribute? Details { get; } = new() { AuthorName = "あおもや" };

    public Type ViewModelType => typeof(FolderPartsToolViewModel);

    public Type ViewType => typeof(FolderPartsToolView);

    public bool AllowMultipleInstances => false;
}

public sealed class FolderPartsToolViewModel : ItemEditorToolViewModel
{
    public override string Title => FolderPartsToolPlugin.WindowTitle;
}

public sealed class FolderPartsToolView : ItemEditorToolView
{
    private protected override SubTachieKind Kind => SubTachieKind.Folder;

    private protected override IItemEditorView CreateView() => FolderPartsView.CreateForWindow();
}

/// <summary>「別ウィンドウ」で開く「PSDのレイヤー」。YMM4 のほかのパネルとドッキングできる。</summary>
public sealed class PsdLayersToolPlugin : IToolPlugin
{
    internal const string WindowTitle = "PSDのレイヤー";

    public string Name => WindowTitle;

    public PluginDetailsAttribute? Details { get; } = new() { AuthorName = "あおもや" };

    public Type ViewModelType => typeof(PsdLayersToolViewModel);

    public Type ViewType => typeof(PsdLayersToolView);

    public bool AllowMultipleInstances => false;
}

public sealed class PsdLayersToolViewModel : ItemEditorToolViewModel
{
    public override string Title => PsdLayersToolPlugin.WindowTitle;
}

public sealed class PsdLayersToolView : ItemEditorToolView
{
    private protected override SubTachieKind Kind => SubTachieKind.Psd;

    private protected override IItemEditorView CreateView() => PsdLayerTreeView.CreateForWindow();
}

/// <summary>「別ウィンドウ」で開くウィンドウに共通の ViewModel。</summary>
public abstract class ItemEditorToolViewModel : ITimelineToolViewModel, IDisposable
{
    const string PlacedState = "placed";

    public abstract string Title { get; }

    public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

    public event EventHandler<CreateNewToolViewRequestedEventArgs>? CreateNewToolViewRequested { add { } remove { } }

    internal TimelineToolInfo? TimelineInfo { get; private set; }

    /// <summary>開いているプロジェクトかシーンが変わった。</summary>
    internal event Action? TimelineInfoChanged;

    /// <summary>一度でも表示したか。はじめて開くときだけ、大きさと位置を決める。</summary>
    internal bool IsPlaced { get; set; }

    public void SetTimelineToolInfo(TimelineToolInfo info)
    {
        TimelineInfo = info;
        TimelineInfoChanged?.Invoke();
    }

    public ToolState SaveState() => new() { Title = Title, SavedState = IsPlaced ? PlacedState : null };

    public void LoadState(ToolState state) => IsPlaced = state?.SavedState == PlacedState;

    public void Dispose()
    {
        TimelineInfo = null;
        TimelineInfoChanged?.Invoke();
    }
}
