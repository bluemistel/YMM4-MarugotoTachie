using ExTachie.Editors;
using System.ComponentModel.DataAnnotations;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Tachie;

namespace ExTachie;

/// <summary>立ち絵アイテムの設定。</summary>
public sealed partial class ExItemParameter : ExPartsParameterBase, ITachieItemParameter
{
    const double PositionLimit = 100000;
    const string TachieGroup = "立ち絵";
    const string BlinkGroup = "まばたき";
    const string OffsetGroup = "パーツの位置";
    const string EffectGroup = "部位ごとのエフェクト";

    // ---------------- 立ち絵 ----------------

    [Display(GroupName = TachieGroup, Name = "立ち絵", Description = "このアイテムで使う立ち絵。ほかの立ち絵はキャラクターの設定で追加する", Order = 0)]
    [TachieSlotSelector]
    public TachieSlot TachieSlot { get => tachieSlot; set => Set(ref tachieSlot, value, nameof(TachieSlot), nameof(EditorTachieSlot)); }
    TachieSlot tachieSlot;

    [Display(GroupName = TachieGroup, Name = "喋る時のみ表示", Order = 1)]
    [ToggleSlider]
    public bool IsHiddenWhenNoSpeech { get => isHiddenWhenNoSpeech; set => Set(ref isHiddenWhenNoSpeech, value); }
    bool isHiddenWhenNoSpeech;

    [Display(GroupName = TachieGroup, Name = "表情を差分合成", Description = "表情アイテムが重なったとき、部位ごとに設定のある表情アイテムのパーツを使う。複数の表情アイテムに設定がある部位は、タイムラインでいちばん下の表情アイテムのパーツを使う", Order = 2)]
    [ToggleSlider]
    public bool IsDifferentialComposite { get => isDifferentialComposite; set => Set(ref isDifferentialComposite, value); }
    bool isDifferentialComposite = true;

    [Display(GroupName = TachieGroup, Name = "最後の表情を維持", Description = "表情アイテムが終わったあとも、次の表情アイテムまで最後の表情を表示する", Order = 3)]
    [ToggleSlider]
    public bool KeepLastFace { get => keepLastFace; set => Set(ref keepLastFace, value); }
    bool keepLastFace;

    [Display(GroupName = TachieGroup, Name = "PSDの反転", Description = "PSD の立ち絵を反転する。名前の末尾が「:flipx」などのレイヤーがあれば、反転用のレイヤーに入れ替える。描画の「左右反転」では入れ替わらない", Order = 4)]
    [EnumComboBox]
    [ShowForTachie(TachieFormat.Psd)]
    public PsdFlip PsdFlip { get => psdFlip; set => Set(ref psdFlip, value); }
    PsdFlip psdFlip;

    [JsonIgnore]
    public override TachieSlot EditorTachieSlot => TachieSlot;

    // ---------------- まばたき ----------------

    [Display(GroupName = BlinkGroup, Name = "まばたき開始", Description = "最初にまばたきする時間。0のときはキャラクターの設定を使う。キャラクターの設定も0なら「まばたき間隔」と同じ", Order = 200)]
    [TextBoxSlider("F2", "秒", 0, 10)]
    [Range(0, 100000)]
    public double BlinkStart { get => blinkStart; set => Set(ref blinkStart, Math.Max(0, value)); }
    double blinkStart;

    [Display(GroupName = BlinkGroup, Name = "まばたき間隔", Description = "0のときはキャラクターの設定を使う。表情アイテムの「目のアニメーション」で途中から変更できる", Order = 201)]
    [TextBoxSlider("F2", "秒", 0, 10)]
    [Range(0, 100000)]
    public double BlinkInterval { get => blinkInterval; set => Set(ref blinkInterval, Math.Max(0, value)); }
    double blinkInterval;

    [Display(GroupName = BlinkGroup, Name = "目を閉じる時間", Description = "1回のまばたきで目を閉じて開くまでの時間", Order = 202)]
    [TextBoxSlider("F2", "秒", 0.05, 1)]
    [Range(0.01, 10)]
    public double BlinkDuration { get => blinkDuration; set => Set(ref blinkDuration, Math.Clamp(value, 0.01, 10)); }
    double blinkDuration = 0.3;

    // ---------------- パーツの位置 ----------------

    [Display(GroupName = OffsetGroup, Name = "パーツの位置をずらす", Description = "オンにすると、部位ごとに画像の位置をずらす設定を表示する", Order = 300)]
    [ToggleSlider]
    [ShowForTachie(TachieFormat.Folder)]
    public bool IsOffsetEnabled { get => isOffsetEnabled; set => Set(ref isOffsetEnabled, value, nameof(IsOffsetEnabled), nameof(VisibleOffsetTarget)); }
    bool isOffsetEnabled;

    [Display(GroupName = OffsetGroup, Name = "調整する部位", Order = 301)]
    [EnumComboBox]
    [ShowForTachie(TachieFormat.Folder, nameof(IsOffsetEnabled), true)]
    public PartKind OffsetTarget { get => offsetTarget; set => Set(ref offsetTarget, value, nameof(OffsetTarget), nameof(VisibleOffsetTarget)); }
    PartKind offsetTarget = PartKind.Hair;

    /// <summary>位置の設定を表示する部位。「パーツの位置をずらす」がオフなら null。</summary>
    [JsonIgnore]
    public PartKind? VisibleOffsetTarget => IsOffsetEnabled ? OffsetTarget : null;

    // ---------------- 部位ごとのエフェクト ----------------

    [Display(GroupName = EffectGroup, Name = "エフェクトを設定する部位", Description = "部位ごとのエフェクトは、立ち絵の部位を描画する順に処理される", Order = 400)]
    [EnumComboBox]
    [ShowForTachie(TachieFormat.Folder)]
    public PartKind EffectTarget { get => effectTarget; set => Set(ref effectTarget, value); }
    PartKind effectTarget = PartKind.Hair;

    protected override IEnumerable<IAnimatable> GetAnimatables() => GetPartAnimatables();
}
