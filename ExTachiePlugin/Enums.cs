using System.ComponentModel.DataAnnotations;

namespace ExTachie;

/// <summary>立ち絵の部位。値の順は UI の一覧の順。</summary>
public enum PartKind
{
    [Display(Name = "眉")] Eyebrow,
    [Display(Name = "目")] Eye,
    [Display(Name = "口")] Mouth,
    [Display(Name = "髪")] Hair,
    [Display(Name = "顔色")] Complexion,
    [Display(Name = "体")] Body,
    [Display(Name = "後1")] Back1,
    [Display(Name = "後2")] Back2,
    [Display(Name = "後3")] Back3,
    [Display(Name = "他1")] Etc1,
    [Display(Name = "他2")] Etc2,
    [Display(Name = "他3")] Etc3,
    [Display(Name = "（最前面）")] ExtraFront,
    [Display(Name = "（髪の下）")] ExtraUnderHair,
    [Display(Name = "（体の上）")] ExtraOnBody,
    [Display(Name = "（最背面）")] ExtraBack,
}

/// <summary>
/// アイテムで使う立ち絵。追加した立ち絵は、登録した順の番号（Sub1 が立ち絵2）で区別し、削除した番号は再利用しない。
/// 立ち絵5以降には名前がなく、プロジェクトには数値で保存される。
/// </summary>
public enum TachieSlot
{
    Main,
    Sub1,
    Sub2,
    Sub3,
}

/// <summary>表情アイテムでの立ち絵の切り替え。Main 以降は <see cref="TachieSlot"/> に1を足した値。</summary>
public enum FaceTachieSlot
{
    Keep,
    Main,
    Sub1,
    Sub2,
    Sub3,
}

/// <summary>基本の立ち絵の種類。以前の版で保存した設定には値がないので、既定値の Folder になる。</summary>
public enum MainTachieKind
{
    [Display(Name = "動く立ち絵（フォルダ）")] Folder,
    [Display(Name = "PSD")] Psd,
}

/// <summary>立ち絵の種類。</summary>
public enum SubTachieKind
{
    /// <summary>以前の形式の「使わない」と、登録されていない立ち絵。</summary>
    None,
    [Display(Name = "動く立ち絵（フォルダ）")] Folder,
    [Display(Name = "PSD")] Psd,
}

public enum ExEyeAnimation
{
    [Display(Name = "既定", Description = "アイテムとキャラクターの設定の間隔でまばたきする")] Default,
    [Display(Name = "常に開く")] AlwaysOpen,
    [Display(Name = "常に閉じる")] AlwaysClose,
    [Display(Name = "開始時にまばたき", Description = "表情アイテムの先頭で1回まばたきし、その後は既定の間隔でまばたきする")] BlinkAtStart,
    [Display(Name = "間隔を指定", Description = "表情アイテムの先頭から、指定した間隔でまばたきする")] CustomInterval,
}

public enum ExMouthAnimation
{
    [Display(Name = "音量優先")] VolumeLipSyncPriority,
    [Display(Name = "母音優先")] VowelLipSyncPriority,
    [Display(Name = "常に開く")] AlwaysOpen,
    [Display(Name = "常に閉じる")] AlwaysClose,
}

/// <summary>PSD の立ち絵の反転。</summary>
public enum PsdFlip
{
    [Display(Name = "反転しない")] None,
    [Display(Name = "左右反転")] Horizontal,
    [Display(Name = "上下反転")] Vertical,
    [Display(Name = "上下左右反転")] Both,
}
