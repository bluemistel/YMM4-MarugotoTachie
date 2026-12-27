using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>立ち絵のフォルダの preset.ini から表情を呼び出す・保存する・名前を変える。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PresetSelectorAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new PresetSelector());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not PresetSelector selector)
            return;
        selector.CharacterParameter = CharacterParameter as ExCharacterParameter;
        selector.Owner = propertyOwner as ExPartsParameterBase;
        TachieFormatState.Attach(selector.Owner, selector.CharacterParameter);
        selector.ShowCurrent();
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not PresetSelector selector)
            return;
        selector.CharacterParameter = null;
        selector.Owner = null;
    });
}

internal sealed class PresetSelector : PresetSelectorBase
{
    protected override string Hint => "立ち絵のフォルダの preset.ini を確認してください。";

    string? TachieDirectory => Owner == null ? null : CharacterParameter?.GetFolder(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    /// <summary>名前 → 値。同じ名前が複数あれば、選んだときに使う最初のものだけにする。</summary>
    Dictionary<string, IReadOnlyDictionary<string, string>> LoadPresets()
        => PresetIni.Load(TachieDirectory).DistinctBy(x => x.Name).ToDictionary(x => x.Name, x => x.Values);

    // 標準の動く立ち絵のプリセットと同じ並び順にする
    static IEnumerable<string> Sort(IEnumerable<string> names) => names.Order(new NaturalComparer());

    protected override IReadOnlyList<string> GetNames()
    {
        presets = LoadPresets();
        return [.. Sort(presets.Keys)];
    }

    /// <summary>一覧を開いたときの内容。サムネイルを作るときに、行ごとに読み直さないために使う。</summary>
    Dictionary<string, IReadOnlyDictionary<string, string>> presets = [];

    protected override PresetState GetState()
    {
        // 何も設定していない表情アイテムは、下に重なるアイテムの表示のままなので、プリセットと比べない
        if (Owner == null || CharacterParameter == null || (Owner is ExFaceParameter && !Owner.GetFiles().Any()))
            return default;
        var dir = TachieDirectory;
        if (!Directory.Exists(dir))
            return new PresetState(null, null, true, false);

        var parts = TachiePaths.AllParts
            .Select(kind => (Kind: kind, Key: TachiePaths.GetIniKey(kind, CharacterParameter), Path: GetCurrentPath(kind, dir)))
            .Where(x => x.Key != null)
            .ToList();
        var loaded = LoadPresets();
        var matches = Sort(loaded.Where(x => parts.All(part => IsSame(part.Kind, part.Path, x.Value.GetValueOrDefault(part.Key!), dir))).Select(x => x.Key)).ToList();
        // 追加パーツは、プリセットに書かれていなければ選んでも変わらないので、同じものとして名前を出す。書き足して保存することはできるようにする
        var complete = matches.Where(x => !HasUnsavedPart(loaded[x])).ToList();
        return ChooseName(matches, complete.FirstOrDefault()) is { } name ? PresetState.Registered(name, !complete.Contains(name)) : PresetState.Custom;

        bool HasUnsavedPart(IReadOnlyDictionary<string, string> values) => parts.Any(x => x.Path != null && !values.ContainsKey(x.Key!));
    }

    /// <summary>設定してある部位のファイル。ほかの立ち絵のファイルなら、描画と同じくこの立ち絵のものに読み替える。</summary>
    string? GetCurrentPath(PartKind kind, string dir)
        => Owner!.GetPart(kind) is { } path && !string.IsNullOrWhiteSpace(path) ? TachiePaths.MapPart(path, dir, kind, CharacterParameter!) ?? path : null;

    /// <summary>プリセットを選んでも、部位のファイルが変わらないか。</summary>
    bool IsSame(PartKind kind, string? path, string? value, string dir)
    {
        if (value == null)
            return path == null || TachiePaths.ExtraParts.Contains(kind);
        // ファイルの有無を調べる前に、名前で絞り込む
        return path != null
            && string.Equals(Path.GetFileName(path), Path.GetFileName(value), StringComparison.OrdinalIgnoreCase)
            && TachiePaths.ResolvePresetFile(dir, kind, CharacterParameter!, value) is { } file
            && string.Equals(Path.GetFullPath(path), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase);
    }

    protected override void Apply(string name)
    {
        if (TachieDirectory is not { } dir || !LoadPresets().TryGetValue(name, out var values))
            return;
        var parts = PresetIni.ToParts(values, dir, CharacterParameter!);
        Edit(() => Owner!.ApplyPreset(parts));
    }

    protected override string? CheckTarget()
        => Directory.Exists(TachieDirectory) ? null : "立ち絵のフォルダが見つかりません。キャラクターの設定で立ち絵のフォルダを指定してください。";

    protected override string? CheckName(string name) => PresetIni.IsValidName(name) ? null : "プリセット名に [ ] = ; と改行は使えません。";

    protected override bool Exists(string name) => LoadPresets().ContainsKey(name);

    protected override string GetOverwriteMessage(string name) => $"「{name}」を上書きしますか？";

    protected override void SaveAs(string name) => PresetIni.Save(TachieDirectory!, name, Owner!, CharacterParameter!);

    protected override void RenameTo(string name, string newName) => PresetIni.Rename(TachieDirectory!, name, newName);

    protected override string? DescribeError(Exception exception) => exception switch
    {
        IOException or UnauthorizedAccessException => exception.Message,
        System.Text.DecoderFallbackException => "preset.ini の文字コードが UTF-8 ではありません。",
        _ => null,
    };

    // ---------------- サムネイル ----------------

    protected override async Task<BitmapSource?> LoadThumbnailAsync(string name, int size, CancellationToken token)
    {
        if (Owner == null || CharacterParameter == null || TachieDirectory is not { } dir || !presets.TryGetValue(name, out var values))
            return null;
        var parts = GetThumbnailParts(values, dir);
        var key = await Task.Run(() => string.Join('|', parts.Select(GetKey)), CancellationToken.None);
        return token.IsCancellationRequested ? null
            : await PresetThumbnails.GetAsync(key, size, () => PsdPreviewService.Instance.RenderFolderAsync(parts, PresetThumbnails.SourceSize, token), token);
    }

    List<FolderPart> GetThumbnailParts(IReadOnlyDictionary<string, string> values, string dir)
    {
        var item = Owner as ExItemParameter ?? TachieEditorHints.FindItem((ExFaceParameter)Owner!);
        var parts = PresetIni.ToParts(values, dir, CharacterParameter!);
        return [.. TachiePaths.AllParts.Select(kind =>
        {
            // 追加パーツは、プリセットに書かれていなければ変わらない
            var path = parts.GetValueOrDefault(kind) ?? (TachiePaths.ExtraParts.Contains(kind) ? Owner!.GetPart(kind) : null);
            // 表情アイテムに設定がない部位は、下に重なるアイテムのものになる
            if (string.IsNullOrEmpty(path) && Owner is ExFaceParameter face)
                path = TachieEditorHints.ResolveBasePart(kind, face);
            return FolderPart.Create(kind, TachiePaths.MapPart(path, dir, kind, CharacterParameter!), item);
        })];
    }

    static string GetKey(FolderPart part) => part.Path == null ? string.Empty
        : $"{part.Kind}:{part.Path}:{File.GetLastWriteTimeUtc(part.Path).Ticks}:{File.GetLastWriteTimeUtc(Path.ChangeExtension(part.Path, ".ini")).Ticks}:{part.Offset}";
}
