using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.IO;
using ExTachie.Editors;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.UndoRedo;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Project;

namespace ExTachie;

/// <summary>立ち絵アイテムと表情アイテムに共通の、部位のファイルの設定。</summary>
public abstract partial class ExPartsParameterBase : Animatable, IFileItem, IResourceItem
{
    internal const string FaceGroup = "表情";

    [Display(GroupName = FaceGroup, Name = "プリセット", Description = "立ち絵のフォルダの preset.ini に保存した表情を呼び出す・保存する", Order = 100)]
    [PresetSelector]
    [ShowForTachie(TachieFormat.Folder)]
    [JsonIgnore]
    public object? PresetDummy => null;

    [Display(GroupName = FaceGroup, Name = "PSDのプリセット", Description = "立ち絵が PSD のときに使う、PSD のファイル設定（-ymm.json）に保存した表情を選ぶ・保存する", Order = 101)]
    [PsdPresetSelector]
    [ShowForTachie(TachieFormat.Psd)]
    public string PsdPreset { get => psdPreset; set => Set(ref psdPreset, value ?? string.Empty); }
    string psdPreset = string.Empty;

    [Display(GroupName = FaceGroup, Name = "PSDのレイヤー", Description = "立ち絵が PSD のときに、レイヤーごとに表示・非表示を変える。変えたレイヤーだけがプリセットから変わる", Order = 102)]
    [PsdLayerTree(PropertyEditorSize = PropertyEditorSize.FullWidth)]
    [ShowForTachie(TachieFormat.Psd)]
    public ImmutableList<PsdLayerOverride> PsdLayers { get => psdLayers; set => Set(ref psdLayers, value ?? []); }
    ImmutableList<PsdLayerOverride> psdLayers = [];

    [Display(GroupName = FaceGroup, Name = "", Order = 110)]
    [FolderParts(PropertyEditorSize = PropertyEditorSize.FullWidth)]
    [ShowForTachie(TachieFormat.Folder)]
    [JsonIgnore]
    public object? PartsDummy => null;

    /// <summary>以前の形式で保存されたプロジェクトを読み込む。</summary>
    [Obsolete("PsdLayers を使う")]
    public ImmutableList<PsdPartSelection> PsdParts { set => PsdLayers = [.. (value ?? []).OfType<PsdPartSelection>().Select(x => new PsdLayerOverride(x.Layer, true))]; }

    /// <summary>
    /// 目パチ・口パクの設定を保存したときに、プレビューを描き直す。アイテムの内容は変わらない。
    /// YMM4 は PropertyChanged では描き直さず、「元に戻す」の記録が作られたときに描き直すので、値の変わらない記録を作る。
    /// </summary>
    internal void RequestRedraw() => InvokeUndoRedoCommandCreatedEvent(
        new UndoRedoEventArgs(new UndoRedoPropertyChangedCommand<UndoRedoable, ImmutableList<PsdLayerOverride>>(this, nameof(PsdLayers), PsdLayers, PsdLayers)));

    /// <summary>エディターでパーツの一覧を出す立ち絵。</summary>
    [JsonIgnore]
    public abstract TachieSlot EditorTachieSlot { get; }

    /// <summary>preset.ini の内容を反映する。追加パーツは preset.ini にキーがあるときだけ変更する。</summary>
    internal void ApplyPreset(IReadOnlyDictionary<PartKind, string?> parts)
    {
        foreach (var kind in TachiePaths.StandardParts)
            SetPart(kind, parts.TryGetValue(kind, out var value) ? value : null);
        foreach (var kind in TachiePaths.ExtraParts)
        {
            if (parts.TryGetValue(kind, out var value))
                SetPart(kind, value);
        }
    }

    public IEnumerable<string> GetFiles()
        => TachiePaths.AllParts.Select(GetPart).OfType<string>().Where(x => !string.IsNullOrWhiteSpace(x));

    public void ReplaceFile(string from, string to)
    {
        foreach (var kind in TachiePaths.AllParts)
        {
            if (GetPart(kind) == from)
                SetPart(kind, to);
        }
    }

    public IEnumerable<TimelineResource> GetResources()
    {
        // パーツのファイルの2つ上（立ち絵のフォルダ）を素材として扱う
        var dirs = GetFiles()
            .Select(Path.GetDirectoryName)
            .Select(x => string.IsNullOrEmpty(x) ? null : Path.GetDirectoryName(x))
            .OfType<string>()
            .Distinct();
        foreach (var dir in dirs)
        {
            if (TimelineResource.TryParseFromPath(dir, TimelineResourceType.Tachie, out var resource))
                yield return resource;
        }
    }
}
