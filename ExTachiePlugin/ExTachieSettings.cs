using YukkuriMovieMaker.Plugin;

namespace ExTachie;

/// <summary>プラグイン全体の設定。YMM4 の設定フォルダに保存される。</summary>
internal sealed class ExTachieSettings : SettingsBase<ExTachieSettings>
{
    public override SettingsCategory Category => SettingsCategory.Tachie;
    public override string Name => "Marugoto";
    public override bool HasSettingView => false;
    public override object? SettingView => null;

    /// <summary>「部位を表情アイテムに抜き出す」で、前回チェックした部位。</summary>
    public PartKind[] ExtractedParts { get => extractedParts; set => Set(ref extractedParts, value ?? []); }
    PartKind[] extractedParts = [PartKind.Body, PartKind.Back1, PartKind.Back2, PartKind.Back3, PartKind.Etc1, PartKind.Etc2, PartKind.Etc3];

    /// <summary>「部位を表情アイテムに抜き出す」の「元のアイテムから外す」。</summary>
    public bool IsRemovedFromSource { get => isRemovedFromSource; set => Set(ref isRemovedFromSource, value); }
    bool isRemovedFromSource = true;

    public override void Initialize()
    {
    }
}
