namespace ExTachie;

/// <summary>キャラクターの設定で追加した立ち絵。種類を切り替えても元のパスに戻せるように、フォルダと PSD のパスを両方持つ。</summary>
public sealed record SubTachie(TachieSlot Slot, SubTachieKind Kind, string? Directory, string? PsdPath)
{
    /// <summary>画面に出す名前。番号は Slot で決まるので、ほかの立ち絵を削除しても変わらない。</summary>
    public static string GetName(TachieSlot slot) => slot == TachieSlot.Main ? "基本の立ち絵" : $"立ち絵{(int)slot + 1}";
}
