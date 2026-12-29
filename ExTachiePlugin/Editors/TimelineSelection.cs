using System.ComponentModel;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;
using YukkuriMovieMaker.UndoRedo;

namespace ExTachie.Editors;

/// <summary>
/// 別ウィンドウで編集するアイテム。複数のアイテムを選んでいるときは、設定欄と同じく最初に選んだアイテムだけを対象にする。
/// 別ウィンドウで YMM4 の本体（YukkuriMovieMaker.dll）の型を使うのは、このクラスと <see cref="PartExtractor"/> だけにする。
/// </summary>
internal sealed class TimelineSelection : IItemContext, IDisposable
{
    readonly Timeline timeline;
    readonly UndoRedoManager undoRedoManager;
    IItem? item;
    Character? character;

    /// <summary>編集するアイテムかキャラクターの設定が、別のものに替わった。</summary>
    public event Action? Changed;

    public ExCharacterParameter? CharacterParameter => character?.TachieCharacterParameter as ExCharacterParameter;

    public ExPartsParameterBase? Parameter => PartExtractor.GetParameter(item).Parameter;

    public TimelineSelection(TimelineToolInfo info)
    {
        timeline = info.Timeline;
        undoRedoManager = info.UndoRedoManager;
        timeline.PropertyChanged += OnTimelineChanged;
        Update();
    }

    public void Dispose()
    {
        timeline.PropertyChanged -= OnTimelineChanged;
        SetItem(null, null);
    }

    /// <summary>ここまでの変更を、「元に戻す」の1回分として記録する。</summary>
    public void Record() => undoRedoManager.Record();

    void Update()
    {
        var selected = timeline.SelectedItem;
        SetItem(selected, PartExtractor.GetParameter(selected).Character);
    }

    void SetItem(IItem? newItem, Character? newCharacter)
    {
        if (!ReferenceEquals(item, newItem))
        {
            if (item is INotifyPropertyChanged oldSource)
                oldSource.PropertyChanged -= OnItemChanged;
            item = newItem;
            if (item is INotifyPropertyChanged newSource)
                newSource.PropertyChanged += OnItemChanged;
        }
        if (!ReferenceEquals(character, newCharacter))
        {
            if (character != null)
                character.PropertyChanged -= OnCharacterChanged;
            character = newCharacter;
            if (character != null)
                character.PropertyChanged += OnCharacterChanged;
        }
    }

    void OnTimelineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Timeline.SelectedItem) or nameof(Timeline.SelectedItems))
            Refresh();
    }

    void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        // アイテムをドラッグしている間は位置の通知が続くので、関係するものだけを見る
        if (e.PropertyName is nameof(TachieItem.Character) or nameof(TachieItem.TachieItemParameter) or nameof(TachieFaceItem.TachieFaceParameter))
            Refresh();
    }

    void OnCharacterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Character.TachieCharacterParameter) or nameof(Character.TachieType))
            Refresh();
    }

    void Refresh() => ErrorGuard.RunQuiet("選んでいるアイテムを確認できませんでした。", () =>
    {
        Update();
        Changed?.Invoke();
    });

    // ---------------- IItemContext ----------------

    public bool IsTimelineItem => true;

    public ExItemParameter? FindTachieItem()
    {
        if (item == null)
            return null;
        if (item is TachieItem self)
            return self.TachieItemParameter as ExItemParameter;
        int end = item.Frame + item.Length;
        return timeline.Items
            .OfType<TachieItem>()
            .FirstOrDefault(x => ReferenceEquals(x.Character, character) && !x.IsHidden && x.Frame < end && item.Frame < x.Frame + x.Length)?
            .TachieItemParameter as ExItemParameter;
    }

    public PartExtractor? CreateExtractor() => item == null ? null : PartExtractor.Create(timeline, item);
}
