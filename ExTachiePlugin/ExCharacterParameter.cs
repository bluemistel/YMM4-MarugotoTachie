using ExTachie.Editors;
using System.Collections.Immutable;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Settings;

namespace ExTachie;

/// <summary>キャラクターの設定にある立ち絵の設定。</summary>
public sealed class ExCharacterParameter : Animatable, ITachieCharacterParameter, IFileItem, IResourceItem
{
    const string BaseGroup = "立ち絵";
    const string ExtraGroup = "追加パーツのフォルダ";
    const string SubGroup = "ほかの立ち絵";

    // ---------------- 基本の立ち絵 ----------------

    [Display(GroupName = BaseGroup, Name = "種類", Description = "基本の立ち絵の種類", Order = 0)]
    [EnumComboBox]
    public MainTachieKind MainKind { get => mainKind; set => Set(ref mainKind, value, nameof(MainKind), nameof(HasFolderTachie)); }
    MainTachieKind mainKind;

    [Display(GroupName = BaseGroup, Name = "フォルダ", Description = "眉・目・口などのフォルダが入った動く立ち絵のフォルダ", Order = 1)]
    [DirectorySelector]
    [ShowWhenEquals(nameof(MainKind), MainTachieKind.Folder)]
    public string? Directory { get => directory; set => Set(ref directory, value); }
    string? directory;

    [Display(GroupName = BaseGroup, Name = "PSDファイル", Description = "立ち絵の PSD ファイル", Order = 2)]
    [FileSelector(FileGroupType.None, FileType = FileType.None, CustomFilterName = "PSD", CustomFilterValue = "*.psd;*.psb")]
    [ShowWhenEquals(nameof(MainKind), MainTachieKind.Psd)]
    public string? MainPsdPath { get => mainPsdPath; set => Set(ref mainPsdPath, value); }
    string? mainPsdPath;

    [Display(GroupName = BaseGroup, Name = "まばたき開始", Description = "最初にまばたきする時間。0のときは「まばたき間隔」と同じ。「まばたき間隔」も0なら、キャラクターごとに5～10秒の間で決まる", Order = 3)]
    [TextBoxSlider("F2", "秒", 0, 10)]
    [Range(0, 100000)]
    [DefaultValue(0.0)]
    public double EyeBlinkStart { get => eyeBlinkStart; set => Set(ref eyeBlinkStart, value); }
    double eyeBlinkStart;

    [Display(GroupName = BaseGroup, Name = "まばたき間隔", Description = "まばたきの間隔。0のときはキャラクターごとに5～10秒の間で決まる。立ち絵アイテム・表情アイテムで変更できる", Order = 4)]
    [TextBoxSlider("F2", "秒", 0, 10)]
    [Range(0, 100000)]
    [DefaultValue(0.0)]
    public double EyeBlinkInterval { get => eyeBlinkInterval; set => Set(ref eyeBlinkInterval, value); }
    double eyeBlinkInterval;

    [Display(GroupName = BaseGroup, Name = "口パク感度", Order = 5)]
    [TextBoxSlider("F1", "%", 0, 100)]
    [Range(0, 100000)]
    [DefaultValue(100.0)]
    public double MouthSensitivity { get => mouthSensitivity; set => Set(ref mouthSensitivity, value); }
    double mouthSensitivity = 100;

    // ---------------- 追加パーツ ----------------

    [Display(GroupName = ExtraGroup, Name = "最前面", Description = "立ち絵のフォルダの中で、いちばん手前に重ねるパーツのフォルダ名。空欄なら使わない", Order = 10)]
    [ExtraFolderSelector, ShowWhenEquals(nameof(HasFolderTachie), true)]
    public string ExtraFrontFolder { get => extraFrontFolder; set => Set(ref extraFrontFolder, value ?? string.Empty); }
    string extraFrontFolder = string.Empty;

    [Display(GroupName = ExtraGroup, Name = "髪の下", Description = "髪のすぐ後ろに重ねるパーツのフォルダ名。空欄なら使わない", Order = 11)]
    [ExtraFolderSelector, ShowWhenEquals(nameof(HasFolderTachie), true)]
    public string ExtraUnderHairFolder { get => extraUnderHairFolder; set => Set(ref extraUnderHairFolder, value ?? string.Empty); }
    string extraUnderHairFolder = string.Empty;

    [Display(GroupName = ExtraGroup, Name = "体の上", Description = "体のすぐ手前に重ねるパーツのフォルダ名。空欄なら使わない", Order = 12)]
    [ExtraFolderSelector, ShowWhenEquals(nameof(HasFolderTachie), true)]
    public string ExtraOnBodyFolder { get => extraOnBodyFolder; set => Set(ref extraOnBodyFolder, value ?? string.Empty); }
    string extraOnBodyFolder = string.Empty;

    [Display(GroupName = ExtraGroup, Name = "最背面", Description = "いちばん奥に重ねるパーツのフォルダ名。空欄なら使わない", Order = 13)]
    [ExtraFolderSelector, ShowWhenEquals(nameof(HasFolderTachie), true)]
    public string ExtraBackFolder { get => extraBackFolder; set => Set(ref extraBackFolder, value ?? string.Empty); }
    string extraBackFolder = string.Empty;

    // ---------------- ほかの立ち絵 ----------------

    [Display(GroupName = SubGroup, Name = "", Order = 20)]
    [SubTachieList(PropertyEditorSize = PropertyEditorSize.FullWidth)]
    public ImmutableList<SubTachie> SubTachies
    {
        get => subTachies;
        set
        {
            // 手で書き換えられた設定などで、番号のない項目や重複した項目があれば取り除く
            var valid = (value ?? []).OfType<SubTachie>().Where(x => x.Slot > TachieSlot.Main).DistinctBy(x => x.Slot).ToImmutableList();
            var next = value != null && valid.Count == value.Count ? value : valid;
            // Set が呼ぶイベントの中でも使われるので、先に作る
            SubTachiesKey = string.Join('|', next.Select(x => $"{x.Slot}|{x.Kind}|{x.Directory}|{x.PsdPath}"));
            Set(ref subTachies, next, nameof(SubTachies), nameof(HasFolderTachie));
        }
    }
    ImmutableList<SubTachie> subTachies = [];

    /// <summary>ほかの立ち絵の内容が同じかを比べるための文字列。描画で毎フレーム使うので、変更したときに作っておく。</summary>
    [JsonIgnore]
    internal string SubTachiesKey { get; private set; } = string.Empty;

    /// <summary>動く立ち絵を登録してあるか。追加パーツのフォルダは動く立ち絵だけの設定なので、なければ欄を隠す。</summary>
    [JsonIgnore]
    public bool HasFolderTachie => MainKind == MainTachieKind.Folder || SubTachies.Any(x => x.Kind == SubTachieKind.Folder);

    /// <summary>これまでに登録した最後の番号。削除した立ち絵を参照するアイテムが、あとで追加した立ち絵を参照しないようにする。</summary>
    public TachieSlot LastSubTachieSlot { get => lastSubTachieSlot; set => Set(ref lastSubTachieSlot, value); }
    TachieSlot lastSubTachieSlot;

    internal void AddSubTachie()
    {
        var slot = subTachies.Select(x => x.Slot).Append(LastSubTachieSlot).Max() + 1;
        LastSubTachieSlot = slot;
        SubTachies = SubTachies.Add(new SubTachie(slot, SubTachieKind.Folder, null, null));
    }

    internal void RemoveSubTachie(TachieSlot slot)
    {
        // 以前の形式から読み込んだ立ち絵の番号も、再利用しないように記録する
        LastSubTachieSlot = subTachies.Select(x => x.Slot).Append(LastSubTachieSlot).Max();
        SubTachies = SubTachies.RemoveAll(x => x.Slot == slot);
    }

    internal void EditSubTachie(TachieSlot slot, Func<SubTachie, SubTachie> edit) => SubTachies = [.. SubTachies.Select(x => x.Slot == slot ? edit(x) : x)];

    // ---------------- 以前の形式（3つに固定）で保存された設定を読み込む ----------------

    const string UseSubTachies = "SubTachies を使う";

    [Obsolete(UseSubTachies)] public SubTachieKind Sub1Kind { set => SetLegacy(TachieSlot.Sub1, x => x with { Kind = value }); }
    [Obsolete(UseSubTachies)] public string? Sub1Directory { set => SetLegacy(TachieSlot.Sub1, x => x with { Directory = value }); }
    [Obsolete(UseSubTachies)] public string? Sub1PsdPath { set => SetLegacy(TachieSlot.Sub1, x => x with { PsdPath = value }); }
    [Obsolete(UseSubTachies)] public SubTachieKind Sub2Kind { set => SetLegacy(TachieSlot.Sub2, x => x with { Kind = value }); }
    [Obsolete(UseSubTachies)] public string? Sub2Directory { set => SetLegacy(TachieSlot.Sub2, x => x with { Directory = value }); }
    [Obsolete(UseSubTachies)] public string? Sub2PsdPath { set => SetLegacy(TachieSlot.Sub2, x => x with { PsdPath = value }); }
    [Obsolete(UseSubTachies)] public SubTachieKind Sub3Kind { set => SetLegacy(TachieSlot.Sub3, x => x with { Kind = value }); }
    [Obsolete(UseSubTachies)] public string? Sub3Directory { set => SetLegacy(TachieSlot.Sub3, x => x with { Directory = value }); }
    [Obsolete(UseSubTachies)] public string? Sub3PsdPath { set => SetLegacy(TachieSlot.Sub3, x => x with { PsdPath = value }); }

    Dictionary<TachieSlot, SubTachie>? legacyTachies;

    /// <summary>値は1つずつ、決まっていない順で渡されるので、立ち絵ごとにためておき、使う設定のものだけを一覧に入れる。</summary>
    void SetLegacy(TachieSlot slot, Func<SubTachie, SubTachie> edit)
    {
        legacyTachies ??= [];
        legacyTachies[slot] = edit(legacyTachies.GetValueOrDefault(slot) ?? new SubTachie(slot, SubTachieKind.None, null, null));
        SubTachies = [.. SubTachies.Where(x => !legacyTachies.ContainsKey(x.Slot)).Concat(legacyTachies.Values.Where(x => x.Kind != SubTachieKind.None)).OrderBy(x => x.Slot)];
    }

    /// <summary>追加パーツのフォルダ名。</summary>
    public string GetExtraFolder(PartKind kind) => kind switch
    {
        PartKind.ExtraFront => ExtraFrontFolder,
        PartKind.ExtraUnderHair => ExtraUnderHairFolder,
        PartKind.ExtraOnBody => ExtraOnBodyFolder,
        PartKind.ExtraBack => ExtraBackFolder,
        _ => string.Empty,
    };

    /// <summary>登録してある立ち絵。</summary>
    internal IEnumerable<TachieSlot> TachieSlots => SubTachies.Select(x => x.Slot).Prepend(TachieSlot.Main);

    /// <summary>登録してある立ち絵か。アイテムは、削除された立ち絵を参照していることがある。</summary>
    internal bool HasTachie(TachieSlot slot) => slot == TachieSlot.Main || FindSubTachie(slot) != null;

    SubTachie? FindSubTachie(TachieSlot slot) => SubTachies.Find(x => x.Slot == slot);

    /// <summary>立ち絵の種類とパス（フォルダか PSD ファイル）。登録されていなければ Kind は None。</summary>
    public (SubTachieKind Kind, string? Path) GetTachie(TachieSlot slot)
    {
        if (slot == TachieSlot.Main)
            return MainKind == MainTachieKind.Psd ? (SubTachieKind.Psd, MainPsdPath) : (SubTachieKind.Folder, Directory);
        return FindSubTachie(slot) switch
        {
            { Kind: SubTachieKind.Folder } x => (x.Kind, x.Directory),
            { Kind: SubTachieKind.Psd } x => (x.Kind, x.PsdPath),
            _ => (SubTachieKind.None, null),
        };
    }

    /// <summary>動く立ち絵のフォルダ。PSD か、登録されていなければ null。</summary>
    public string? GetFolder(TachieSlot slot)
    {
        var (kind, path) = GetTachie(slot);
        return kind == SubTachieKind.Folder ? path : null;
    }

    /// <summary>PSD のパス。PSD でなければ null。</summary>
    public string? GetPsdPath(TachieSlot slot)
    {
        var (kind, path) = GetTachie(slot);
        return kind == SubTachieKind.Psd ? path : null;
    }

    IEnumerable<string?> AllPaths() => SubTachies.SelectMany(x => new[] { x.Directory, x.PsdPath }).Prepend(MainPsdPath).Prepend(Directory);

    public IEnumerable<string> GetFiles() => AllPaths().OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x));

    public void ReplaceFile(string from, string to)
    {
        if (Directory == from) Directory = to;
        if (MainPsdPath == from) MainPsdPath = to;
        if (SubTachies.Any(x => x.Directory == from || x.PsdPath == from))
            SubTachies = [.. SubTachies.Select(x => x with { Directory = x.Directory == from ? to : x.Directory, PsdPath = x.PsdPath == from ? to : x.PsdPath })];
    }

    public IEnumerable<TimelineResource> GetResources()
    {
        foreach (var path in GetFiles())
        {
            if (TimelineResource.TryParseFromPath(path, TimelineResourceType.Tachie, out var resource))
                yield return resource;
        }
    }

    protected override IEnumerable<IAnimatable> GetAnimatables() => [];
}
