using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>編集しているアイテムの、タイムラインでの情報。</summary>
internal interface IItemContext
{
    /// <summary>タイムラインのアイテムか。キャラクターの設定画面では false。</summary>
    bool IsTimelineItem { get; }

    /// <summary>表情アイテムと一緒に描画される立ち絵アイテム。なければ null。</summary>
    ExItemParameter? FindTachieItem();

    /// <summary>抜き出せるアイテムを選んでいなければ null。</summary>
    PartExtractor? CreateExtractor();
}

/// <summary>YMM4 の設定欄から渡される情報。</summary>
internal sealed class EditorItemContext(IEditorInfo editorInfo) : IItemContext
{
    public bool IsTimelineItem => editorInfo.EditorType == EditorType.ItemEditor;

    public ExItemParameter? FindTachieItem() => editorInfo.Tachie?.ItemParameter as ExItemParameter;

    public PartExtractor? CreateExtractor() => PartExtractor.Create(editorInfo);
}
