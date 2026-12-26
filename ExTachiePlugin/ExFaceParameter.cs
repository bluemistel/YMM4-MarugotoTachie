using ExTachie.Editors;
using System.ComponentModel.DataAnnotations;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Tachie;

namespace ExTachie;

/// <summary>表情アイテムの設定。空欄の部位は立ち絵アイテムの設定を使う。</summary>
public sealed class ExFaceParameter : ExPartsParameterBase, ITachieFaceParameter
{
    const string AnimationGroup = "アニメーション";

    [Display(GroupName = FaceGroup, Name = "立ち絵の切り替え", Description = "この表情アイテムの間だけ別の立ち絵を使う", Order = 90)]
    [TachieSlotSelector]
    public FaceTachieSlot TachieSwitch { get => tachieSwitch; set => Set(ref tachieSwitch, value, nameof(TachieSwitch), nameof(EditorTachieSlot)); }
    FaceTachieSlot tachieSwitch;

    [JsonIgnore]
    public override TachieSlot EditorTachieSlot => SwitchSlot ?? TachieSlot.Main;

    /// <summary>切り替え先の立ち絵。切り替えないなら null。</summary>
    [JsonIgnore]
    public TachieSlot? SwitchSlot => TachieSwitch <= FaceTachieSlot.Keep ? null : (TachieSlot)(TachieSwitch - FaceTachieSlot.Main);

    [Display(GroupName = AnimationGroup, Name = "目のアニメーション", Order = 200)]
    [EnumComboBox]
    public ExEyeAnimation EyeAnimation { get => eyeAnimation; set => Set(ref eyeAnimation, value); }
    ExEyeAnimation eyeAnimation;

    [Display(GroupName = AnimationGroup, Name = "まばたき間隔", Description = "表情アイテムの先頭から、この間隔でまばたきする", Order = 201)]
    [TextBoxSlider("F2", "秒", 0.5, 10)]
    [Range(0.1, 100000)]
    [ShowWhenEquals(nameof(EyeAnimation), ExEyeAnimation.CustomInterval)]
    public double BlinkInterval { get => blinkInterval; set => Set(ref blinkInterval, Math.Max(0.1, value)); }
    double blinkInterval = 3;

    [Display(GroupName = AnimationGroup, Name = "口のアニメーション", Order = 202)]
    [EnumComboBox]
    public ExMouthAnimation MouthAnimation { get => mouthAnimation; set => Set(ref mouthAnimation, value); }
    ExMouthAnimation mouthAnimation = ExMouthAnimation.VowelLipSyncPriority;

    internal bool HasEyeAnimation => EyeAnimation != ExEyeAnimation.Default;

    internal bool HasMouthAnimation => MouthAnimation != ExMouthAnimation.VowelLipSyncPriority;

    protected override IEnumerable<IAnimatable> GetAnimatables() => [];
}
