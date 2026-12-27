using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>PSD の立ち絵のプリセット（-ymm.json）を選ぶ・保存する・名前を変える・削除する。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PsdPresetSelectorAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new PsdPresetSelector());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not PsdPresetSelector selector)
            return;
        selector.CharacterParameter = CharacterParameter as ExCharacterParameter;
        selector.Owner = propertyOwner as ExPartsParameterBase;
        TachieFormatState.Attach(selector.Owner, selector.CharacterParameter);
        selector.ShowCurrent();
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not PsdPresetSelector selector)
            return;
        selector.CharacterParameter = null;
        selector.Owner = null;
    });
}

internal sealed class PsdPresetSelector : PresetSelectorBase
{
    const string NoneItem = "（なし）";

    string? PsdPath => CharacterParameter?.GetPsdPath(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    // 標準の PSD 立ち絵のプリセットと同じ並び順にする
    protected override IReadOnlyList<string> GetNames() => [NoneItem, .. PsdPresets.Load(PsdPath).Keys.Where(x => x != NoneItem).Order()];

    /// <summary>PSD の読み込みで画面が止まらないように、別スレッドで読んでキャッシュしておく。</summary>
    protected override Task? PrepareAsync() => Owner != null && PsdPath is { Length: > 0 } path ? Task.Run(() => TryLoad(path)) : null;

    /// <summary>読み込めなければ null。原因は「PSDのレイヤー」の欄がログに記録する。</summary>
    static PsdDocument? TryLoad(string? path)
    {
        try
        {
            return File.Exists(path) ? PsdDocument.Load(path) : null;
        }
        catch (Exception ex) when (!ErrorGuard.IsFatal(ex))
        {
            return null;
        }
    }

    protected override PresetState GetState()
    {
        if (Owner == null || CharacterParameter == null)
            return default;
        bool isEmpty = string.IsNullOrWhiteSpace(Owner.PsdPreset) && Owner.PsdLayers.Count == 0;
        // 何も設定していない表情アイテムは、下に重なるアイテムの表示のままなので、プリセットと比べない
        if (isEmpty && Owner is ExFaceParameter)
            return new PresetState(NoneItem, NoneItem, false, false);
        var path = PsdPath;
        if (TryLoad(path) is not { } document)
        {
            // 表示しているレイヤーが分からないので、選んだプリセットの名前を出す
            var item = isEmpty ? NoneItem : Owner.PsdPreset;
            return new PresetState(item, item, true, false);
        }

        var current = GetCurrentLayers(document);
        var matches = PsdPresets.Load(path)
            .Where(x => x.Key != NoneItem && PsdLayerState.Resolve(document, new PsdAppearance(x.Value, [], PsdFlip.None)).SetEquals(current))
            .Select(x => x.Key).Order().ToList();
        return ChooseName(matches, PsdPresets.ResolveName(path!, Owner.PsdPreset)) is { } name ? PresetState.Registered(name)
            // 何も選んでいないことが一覧で分かり、ホイールで続きから送れるようにする
            : isEmpty ? PresetState.Custom with { Item = NoneItem } : PresetState.Custom;
    }

    /// <summary>いま表示しているレイヤーとフォルダ。まばたき・口パクと反転は描画のときに加わるので、含めない。</summary>
    HashSet<PsdNode> GetCurrentLayers(PsdDocument document)
    {
        var appearance = TachieEditorHints.GetPsdBase(CharacterParameter!, Owner!, document.FilePath).Appearance;
        return PsdLayerState.Resolve(document, appearance with { Overrides = [.. appearance.Overrides, .. Owner!.PsdLayers] });
    }

    /// <summary>プリセットのとおりに表示されるように、「PSDのレイヤー」の変更は消す。</summary>
    protected override void Apply(string name) => SetPreset(name == NoneItem ? string.Empty : name);

    void SetPreset(string value)
    {
        if (Owner!.PsdPreset == value && Owner.PsdLayers.Count == 0)
            return;
        Edit(() =>
        {
            Owner.PsdPreset = value;
            Owner.PsdLayers = [];
        });
    }

    protected override string? CheckTarget()
        => File.Exists(PsdPath) ? null : "PSD ファイルが見つかりません。キャラクターの設定で PSD ファイルを指定してください。";

    protected override string? CheckName(string name) => name == NoneItem ? "この名前は使えません。" : null;

    protected override bool Exists(string name) => PsdPresets.Load(PsdPath).ContainsKey(name);

    protected override string GetOverwriteMessage(string name) => $"「{name}」を上書きしますか？\nこのプリセットを使っているほかのアイテムの表示も変わります。";

    protected override string? GetNameWarning(string name, string? renamed)
        => PsdPresets.ResolveName(PsdPath!, name) is { } current && current != renamed
            ? $"「{name}」は「{current}」の変更前の名前です。この名前を使うと、変更前に「{name}」を選んだアイテムの表示が変わることがあります。続けますか？"
            : null;

    protected override void SaveAs(string name)
    {
        var document = PsdDocument.Load(PsdPath!);
        PsdPresets.Save(document, name, GetCurrentLayers(document));
    }

    /// <summary>
    /// 保存したプリセットには「PSDのレイヤー」の変更も入っているので、選び直しても表示は変わらない。
    /// 表情アイテムでは、プリセットを選ぶと下に重なるアイテムの変更が表示されなくなるので、アイテムは変えない。
    /// </summary>
    protected override void OnSaved(string name)
    {
        if (Owner is not ExFaceParameter)
            SetPreset(name);
    }

    protected override void RenameTo(string name, string newName) => PsdPresets.Rename(PsdPath!, name, newName);

    protected override void DeletePreset(string name) => PsdPresets.Delete(PsdPath!, name);

    protected override string? DescribeError(Exception exception) => exception switch
    {
        JsonException => $"{Path.GetFileName(PsdPresets.GetSettingsPath(PsdPath!))} の内容が正しくありません。",
        System.Text.Json.JsonException => $"{Path.GetFileName(PsdSettings.GetFilePath(PsdPath!))} の内容が正しくありません。",
        NotSupportedException => "この形式の PSD には対応していません。",
        IOException or UnauthorizedAccessException => exception.Message,
        _ => null,
    };

    protected override async Task<BitmapSource?> LoadThumbnailAsync(string name, int size, CancellationToken token)
    {
        if (Owner == null || PsdPath is not { } path || name == NoneItem || !PsdPresets.Load(path).TryGetValue(name, out var items))
            return null;
        var flip = (Owner as ExItemParameter ?? TachieEditorHints.FindItem((ExFaceParameter)Owner))?.PsdFlip ?? PsdFlip.None;
        var (document, layers, key) = await Task.Run(() =>
        {
            if (TryLoad(path) is not { } document)
                return default;
            var enabled = PsdLayerState.Resolve(document, new PsdAppearance(items, [], PsdFlip.None));
            var layers = PsdLayerState.GetVisibleLayers(document, enabled);
            PsdLayerState.ApplyFlip(document, layers, enabled, flip);
            var file = new FileInfo(path);
            return (document, layers, Key: $"{path}|{file.LastWriteTimeUtc.Ticks}|{file.Length}|{flip}|{string.Join(',', layers.Order())}");
        }, CancellationToken.None);
        return document == null || token.IsCancellationRequested ? null
            : await PresetThumbnails.GetAsync(key, size, () => PsdPreviewService.Instance.RenderAsync(document, layers, PresetThumbnails.SourceSize, true, flip, token), token);
    }
}
