using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>設定欄に埋め込むほかに、別ウィンドウでも開ける画面。</summary>
internal interface IItemEditorView : IPropertyEditorControl
{
    ExCharacterParameter? CharacterParameter { get; }

    ExPartsParameterBase? Owner { get; }

    IItemContext? Context { get; set; }

    void Attach(ExCharacterParameter? characterParameter, ExPartsParameterBase? owner);

    void Detach();

    void RaiseBeginEdit();

    void RaiseEndEdit();
}
