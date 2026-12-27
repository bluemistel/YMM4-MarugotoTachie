using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ExTachie.Rendering.Psd;
using Newtonsoft.Json;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>PSD の立ち絵のプリセット（-ymm.json）を選ぶ・保存する。</summary>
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

internal sealed class PsdPresetSelector : Grid, IPropertyEditorControl
{
    const string NoneItem = "（なし）";
    readonly SearchableComboBox comboBox = new() { NoMatchMessage = "一致するプリセットがありません" };
    readonly Button saveButton = new() { Content = "保存", Padding = new Thickness(8, 0, 8, 0) };

    public ExCharacterParameter? CharacterParameter { get; set; }

    public ExPartsParameterBase? Owner
    {
        get => owner;
        set
        {
            if (owner != null)
                PropertyChangedEventManager.RemoveHandler(owner, OnPresetChanged, nameof(ExPartsParameterBase.PsdPreset));
            owner = value;
            comboBox.StopWheelSelection();
            if (owner != null)
                PropertyChangedEventManager.AddHandler(owner, OnPresetChanged, nameof(ExPartsParameterBase.PsdPreset));
        }
    }
    ExPartsParameterBase? owner;

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public PsdPresetSelector()
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(saveButton, 1);
        Children.Add(comboBox);
        Children.Add(saveButton);
        comboBox.ItemsLoader = LoadNames;
        comboBox.Committed += Apply;
        saveButton.Click += (_, _) => Save();
    }

    string? PsdPath => CharacterParameter?.GetPsdPath(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    /// <summary>「元に戻す」などで変わったプリセットを表示する。</summary>
    void OnPresetChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(ShowCurrent);

    public void ShowCurrent() => comboBox.SelectedItem = string.IsNullOrEmpty(Owner?.PsdPreset) ? NoneItem : Owner.PsdPreset;

    IReadOnlyList<string>? LoadNames()
    {
        IReadOnlyList<string>? result = null;
        ErrorGuard.Run("PSD のプリセットの一覧を読み込めませんでした。", () =>
        {
            ShowCurrent();
            // 標準の PSD 立ち絵のプリセットと同じ並び順にする
            var names = PsdPresets.Load(PsdPath).Keys.Order().Prepend(NoneItem);
            // PSD のファイル設定から消えたプリセットでも、選んでいるものは出す
            result = [.. (Owner?.PsdPreset is { Length: > 0 } current ? names.Append(current) : names).Distinct()];
        });
        return result;
    }

    void Apply(string name) => ErrorGuard.Run("PSD のプリセットを変更できませんでした。", () =>
    {
        var value = name == NoneItem ? string.Empty : name;
        if (Owner == null || value == Owner.PsdPreset)
            return;
        EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => Owner.PsdPreset = value, () => EndEdit?.Invoke(this, EventArgs.Empty));
    });

    void Save() => ErrorGuard.Run("プリセットを保存できませんでした。", () =>
    {
        var path = PsdPath;
        if (Owner == null || CharacterParameter == null || !File.Exists(path))
        {
            MessageBox.Show("PSD ファイルが見つかりません。キャラクターの設定で PSD ファイルを指定してください。", ErrorGuard.Caption);
            return;
        }
        var name = NameInputDialog.Show(Window.GetWindow(this), "プリセット名", Owner.PsdPreset)?.Trim();
        if (name == null)
            return;
        if (name.Length == 0 || name == NoneItem)
        {
            MessageBox.Show("プリセット名を入力してください。", ErrorGuard.Caption);
            return;
        }
        if (PsdPresets.Load(path).ContainsKey(name)
            && MessageBox.Show($"「{name}」を上書きしますか？\nこのプリセットを使っているほかのアイテムの表示も変わります。", ErrorGuard.Caption, MessageBoxButton.OKCancel) != MessageBoxResult.OK)
            return;
        try
        {
            SaveCurrent(path, name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            ErrorGuard.Log($"PSD のプリセットを保存できませんでした: {path}", ex);
            MessageBox.Show(ex switch
            {
                JsonException => $"{Path.GetFileName(PsdPresets.GetSettingsPath(path))} の内容が正しくないので、保存できませんでした。",
                NotSupportedException => "この形式の PSD には、プリセットを保存できません。",
                _ => $"{Path.GetFileName(PsdPresets.GetSettingsPath(path))} に保存できませんでした。\n{ex.Message}",
            }, ErrorGuard.Caption);
            return;
        }
        if (Owner is ExFaceParameter)
        {
            // 表情アイテムでプリセットを選ぶと、下に重なるアイテムの変更が表示されなくなるので、アイテムは変えない
            MessageBox.Show($"「{name}」を保存しました。", ErrorGuard.Caption);
            return;
        }
        // 保存したプリセットには「PSDのレイヤー」の変更も入っているので、選び直しても表示は変わらない
        if (Owner.PsdPreset != name || Owner.PsdLayers.Count > 0)
        {
            EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () =>
            {
                Owner.PsdPreset = name;
                Owner.PsdLayers = [];
            }, () => EndEdit?.Invoke(this, EventArgs.Empty));
        }
    });

    /// <summary>いま表示しているレイヤーを保存する。まばたき・口パクと反転は描画のときに加わるので、含めない。</summary>
    void SaveCurrent(string path, string name)
    {
        var document = PsdDocument.Load(path);
        var appearance = TachieEditorHints.GetPsdBase(CharacterParameter!, Owner!, path).Appearance;
        PsdPresets.Save(document, name, PsdLayerState.Resolve(document, appearance with { Overrides = [.. appearance.Overrides, .. Owner!.PsdLayers] }));
    }
}
