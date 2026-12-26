using ExTachie.Editors;
// このファイルは部位ごとの繰り返しのプロパティをまとめたもの。
using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Effects;

namespace ExTachie;

public sealed partial class ExItemParameter
{
    [Display(GroupName = OffsetGroup, Name = "眉 X", Description = "部位の画像を横にずらす量", Order = 320)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Eyebrow)]
    public Animation EyebrowOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "眉 Y", Description = "部位の画像を縦にずらす量", Order = 321)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Eyebrow)]
    public Animation EyebrowOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "目 X", Description = "部位の画像を横にずらす量", Order = 322)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Eye)]
    public Animation EyeOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "目 Y", Description = "部位の画像を縦にずらす量", Order = 323)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Eye)]
    public Animation EyeOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "口 X", Description = "部位の画像を横にずらす量", Order = 324)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Mouth)]
    public Animation MouthOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "口 Y", Description = "部位の画像を縦にずらす量", Order = 325)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Mouth)]
    public Animation MouthOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "髪 X", Description = "部位の画像を横にずらす量", Order = 326)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Hair)]
    public Animation HairOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "髪 Y", Description = "部位の画像を縦にずらす量", Order = 327)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Hair)]
    public Animation HairOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "顔色 X", Description = "部位の画像を横にずらす量", Order = 328)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Complexion)]
    public Animation ComplexionOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "顔色 Y", Description = "部位の画像を縦にずらす量", Order = 329)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Complexion)]
    public Animation ComplexionOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "体 X", Description = "部位の画像を横にずらす量", Order = 330)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Body)]
    public Animation BodyOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "体 Y", Description = "部位の画像を縦にずらす量", Order = 331)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Body)]
    public Animation BodyOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後1 X", Description = "部位の画像を横にずらす量", Order = 332)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back1)]
    public Animation Back1OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後1 Y", Description = "部位の画像を縦にずらす量", Order = 333)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back1)]
    public Animation Back1OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後2 X", Description = "部位の画像を横にずらす量", Order = 334)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back2)]
    public Animation Back2OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後2 Y", Description = "部位の画像を縦にずらす量", Order = 335)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back2)]
    public Animation Back2OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後3 X", Description = "部位の画像を横にずらす量", Order = 336)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back3)]
    public Animation Back3OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "後3 Y", Description = "部位の画像を縦にずらす量", Order = 337)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Back3)]
    public Animation Back3OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他1 X", Description = "部位の画像を横にずらす量", Order = 338)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc1)]
    public Animation Etc1OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他1 Y", Description = "部位の画像を縦にずらす量", Order = 339)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc1)]
    public Animation Etc1OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他2 X", Description = "部位の画像を横にずらす量", Order = 340)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc2)]
    public Animation Etc2OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他2 Y", Description = "部位の画像を縦にずらす量", Order = 341)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc2)]
    public Animation Etc2OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他3 X", Description = "部位の画像を横にずらす量", Order = 342)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc3)]
    public Animation Etc3OffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "他3 Y", Description = "部位の画像を縦にずらす量", Order = 343)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.Etc3)]
    public Animation Etc3OffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（最前面） X", Description = "部位の画像を横にずらす量", Order = 344)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraFront)]
    public Animation ExtraFrontOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（最前面） Y", Description = "部位の画像を縦にずらす量", Order = 345)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraFront)]
    public Animation ExtraFrontOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（髪の下） X", Description = "部位の画像を横にずらす量", Order = 346)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraUnderHair)]
    public Animation ExtraUnderHairOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（髪の下） Y", Description = "部位の画像を縦にずらす量", Order = 347)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraUnderHair)]
    public Animation ExtraUnderHairOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（体の上） X", Description = "部位の画像を横にずらす量", Order = 348)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraOnBody)]
    public Animation ExtraOnBodyOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（体の上） Y", Description = "部位の画像を縦にずらす量", Order = 349)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraOnBody)]
    public Animation ExtraOnBodyOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（最背面） X", Description = "部位の画像を横にずらす量", Order = 350)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraBack)]
    public Animation ExtraBackOffsetX { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = OffsetGroup, Name = "（最背面） Y", Description = "部位の画像を縦にずらす量", Order = 351)]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowForTachie(TachieFormat.Folder, nameof(VisibleOffsetTarget), PartKind.ExtraBack)]
    public Animation ExtraBackOffsetY { get; } = new(0, -PositionLimit, PositionLimit);

    [Display(GroupName = EffectGroup, Name = "眉", Order = 420)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Eyebrow)]
    public ImmutableList<IVideoEffect> EyebrowEffects { get => eyebrowEffects; set => Set(ref eyebrowEffects, value ?? []); }
    ImmutableList<IVideoEffect> eyebrowEffects = [];

    [Display(GroupName = EffectGroup, Name = "目", Order = 421)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Eye)]
    public ImmutableList<IVideoEffect> EyeEffects { get => eyeEffects; set => Set(ref eyeEffects, value ?? []); }
    ImmutableList<IVideoEffect> eyeEffects = [];

    [Display(GroupName = EffectGroup, Name = "口", Order = 422)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Mouth)]
    public ImmutableList<IVideoEffect> MouthEffects { get => mouthEffects; set => Set(ref mouthEffects, value ?? []); }
    ImmutableList<IVideoEffect> mouthEffects = [];

    [Display(GroupName = EffectGroup, Name = "髪", Order = 423)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Hair)]
    public ImmutableList<IVideoEffect> HairEffects { get => hairEffects; set => Set(ref hairEffects, value ?? []); }
    ImmutableList<IVideoEffect> hairEffects = [];

    [Display(GroupName = EffectGroup, Name = "顔色", Order = 424)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Complexion)]
    public ImmutableList<IVideoEffect> ComplexionEffects { get => complexionEffects; set => Set(ref complexionEffects, value ?? []); }
    ImmutableList<IVideoEffect> complexionEffects = [];

    [Display(GroupName = EffectGroup, Name = "体", Order = 425)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Body)]
    public ImmutableList<IVideoEffect> BodyEffects { get => bodyEffects; set => Set(ref bodyEffects, value ?? []); }
    ImmutableList<IVideoEffect> bodyEffects = [];

    [Display(GroupName = EffectGroup, Name = "後1", Order = 426)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Back1)]
    public ImmutableList<IVideoEffect> Back1Effects { get => back1Effects; set => Set(ref back1Effects, value ?? []); }
    ImmutableList<IVideoEffect> back1Effects = [];

    [Display(GroupName = EffectGroup, Name = "後2", Order = 427)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Back2)]
    public ImmutableList<IVideoEffect> Back2Effects { get => back2Effects; set => Set(ref back2Effects, value ?? []); }
    ImmutableList<IVideoEffect> back2Effects = [];

    [Display(GroupName = EffectGroup, Name = "後3", Order = 428)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Back3)]
    public ImmutableList<IVideoEffect> Back3Effects { get => back3Effects; set => Set(ref back3Effects, value ?? []); }
    ImmutableList<IVideoEffect> back3Effects = [];

    [Display(GroupName = EffectGroup, Name = "他1", Order = 429)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Etc1)]
    public ImmutableList<IVideoEffect> Etc1Effects { get => etc1Effects; set => Set(ref etc1Effects, value ?? []); }
    ImmutableList<IVideoEffect> etc1Effects = [];

    [Display(GroupName = EffectGroup, Name = "他2", Order = 430)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Etc2)]
    public ImmutableList<IVideoEffect> Etc2Effects { get => etc2Effects; set => Set(ref etc2Effects, value ?? []); }
    ImmutableList<IVideoEffect> etc2Effects = [];

    [Display(GroupName = EffectGroup, Name = "他3", Order = 431)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.Etc3)]
    public ImmutableList<IVideoEffect> Etc3Effects { get => etc3Effects; set => Set(ref etc3Effects, value ?? []); }
    ImmutableList<IVideoEffect> etc3Effects = [];

    [Display(GroupName = EffectGroup, Name = "（最前面）", Order = 432)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.ExtraFront)]
    public ImmutableList<IVideoEffect> ExtraFrontEffects { get => extraFrontEffects; set => Set(ref extraFrontEffects, value ?? []); }
    ImmutableList<IVideoEffect> extraFrontEffects = [];

    [Display(GroupName = EffectGroup, Name = "（髪の下）", Order = 433)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.ExtraUnderHair)]
    public ImmutableList<IVideoEffect> ExtraUnderHairEffects { get => extraUnderHairEffects; set => Set(ref extraUnderHairEffects, value ?? []); }
    ImmutableList<IVideoEffect> extraUnderHairEffects = [];

    [Display(GroupName = EffectGroup, Name = "（体の上）", Order = 434)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.ExtraOnBody)]
    public ImmutableList<IVideoEffect> ExtraOnBodyEffects { get => extraOnBodyEffects; set => Set(ref extraOnBodyEffects, value ?? []); }
    ImmutableList<IVideoEffect> extraOnBodyEffects = [];

    [Display(GroupName = EffectGroup, Name = "（最背面）", Order = 435)]
    [VideoEffectSelector]
    [ShowForTachie(TachieFormat.Folder, nameof(EffectTarget), PartKind.ExtraBack)]
    public ImmutableList<IVideoEffect> ExtraBackEffects { get => extraBackEffects; set => Set(ref extraBackEffects, value ?? []); }
    ImmutableList<IVideoEffect> extraBackEffects = [];

    /// <summary>部位をずらす量のアニメーション。</summary>
    public (Animation X, Animation Y) GetOffset(PartKind kind) => kind switch
    {
        PartKind.Eyebrow => (EyebrowOffsetX, EyebrowOffsetY),
        PartKind.Eye => (EyeOffsetX, EyeOffsetY),
        PartKind.Mouth => (MouthOffsetX, MouthOffsetY),
        PartKind.Hair => (HairOffsetX, HairOffsetY),
        PartKind.Complexion => (ComplexionOffsetX, ComplexionOffsetY),
        PartKind.Body => (BodyOffsetX, BodyOffsetY),
        PartKind.Back1 => (Back1OffsetX, Back1OffsetY),
        PartKind.Back2 => (Back2OffsetX, Back2OffsetY),
        PartKind.Back3 => (Back3OffsetX, Back3OffsetY),
        PartKind.Etc1 => (Etc1OffsetX, Etc1OffsetY),
        PartKind.Etc2 => (Etc2OffsetX, Etc2OffsetY),
        PartKind.Etc3 => (Etc3OffsetX, Etc3OffsetY),
        PartKind.ExtraFront => (ExtraFrontOffsetX, ExtraFrontOffsetY),
        PartKind.ExtraUnderHair => (ExtraUnderHairOffsetX, ExtraUnderHairOffsetY),
        PartKind.ExtraOnBody => (ExtraOnBodyOffsetX, ExtraOnBodyOffsetY),
        PartKind.ExtraBack => (ExtraBackOffsetX, ExtraBackOffsetY),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>部位の映像エフェクト。</summary>
    public ImmutableList<IVideoEffect> GetEffects(PartKind kind) => kind switch
    {
        PartKind.Eyebrow => EyebrowEffects,
        PartKind.Eye => EyeEffects,
        PartKind.Mouth => MouthEffects,
        PartKind.Hair => HairEffects,
        PartKind.Complexion => ComplexionEffects,
        PartKind.Body => BodyEffects,
        PartKind.Back1 => Back1Effects,
        PartKind.Back2 => Back2Effects,
        PartKind.Back3 => Back3Effects,
        PartKind.Etc1 => Etc1Effects,
        PartKind.Etc2 => Etc2Effects,
        PartKind.Etc3 => Etc3Effects,
        PartKind.ExtraFront => ExtraFrontEffects,
        PartKind.ExtraUnderHair => ExtraUnderHairEffects,
        PartKind.ExtraOnBody => ExtraOnBodyEffects,
        PartKind.ExtraBack => ExtraBackEffects,
        _ => [],
    };

    IEnumerable<IAnimatable> GetPartAnimatables()
    {
        yield return EyebrowOffsetX;
        yield return EyebrowOffsetY;
        yield return EyeOffsetX;
        yield return EyeOffsetY;
        yield return MouthOffsetX;
        yield return MouthOffsetY;
        yield return HairOffsetX;
        yield return HairOffsetY;
        yield return ComplexionOffsetX;
        yield return ComplexionOffsetY;
        yield return BodyOffsetX;
        yield return BodyOffsetY;
        yield return Back1OffsetX;
        yield return Back1OffsetY;
        yield return Back2OffsetX;
        yield return Back2OffsetY;
        yield return Back3OffsetX;
        yield return Back3OffsetY;
        yield return Etc1OffsetX;
        yield return Etc1OffsetY;
        yield return Etc2OffsetX;
        yield return Etc2OffsetY;
        yield return Etc3OffsetX;
        yield return Etc3OffsetY;
        yield return ExtraFrontOffsetX;
        yield return ExtraFrontOffsetY;
        yield return ExtraUnderHairOffsetX;
        yield return ExtraUnderHairOffsetY;
        yield return ExtraOnBodyOffsetX;
        yield return ExtraOnBodyOffsetY;
        yield return ExtraBackOffsetX;
        yield return ExtraBackOffsetY;
        foreach (var effect in EyebrowEffects) yield return effect;
        foreach (var effect in EyeEffects) yield return effect;
        foreach (var effect in MouthEffects) yield return effect;
        foreach (var effect in HairEffects) yield return effect;
        foreach (var effect in ComplexionEffects) yield return effect;
        foreach (var effect in BodyEffects) yield return effect;
        foreach (var effect in Back1Effects) yield return effect;
        foreach (var effect in Back2Effects) yield return effect;
        foreach (var effect in Back3Effects) yield return effect;
        foreach (var effect in Etc1Effects) yield return effect;
        foreach (var effect in Etc2Effects) yield return effect;
        foreach (var effect in Etc3Effects) yield return effect;
        foreach (var effect in ExtraFrontEffects) yield return effect;
        foreach (var effect in ExtraUnderHairEffects) yield return effect;
        foreach (var effect in ExtraOnBodyEffects) yield return effect;
        foreach (var effect in ExtraBackEffects) yield return effect;
    }
}
