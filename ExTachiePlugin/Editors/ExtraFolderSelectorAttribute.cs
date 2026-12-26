using System.IO;
using System.Windows;
using System.Windows.Controls;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Resources.Icons;
using YukkuriMovieMaker.Resources.Localization;

namespace ExTachie.Editors;

/// <summary>追加パーツのフォルダ名を入力するか、立ち絵のフォルダの中から選ぶ。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class ExtraFolderSelectorAttribute : TextEditorAttribute
{
    public ExtraFolderSelectorAttribute()
    {
        AcceptsReturn = false;
        // 「ほかの立ち絵」のフォルダ欄と同じ幅にする
        PropertyEditorSize = PropertyEditorSize.Normal;
    }

    public override FrameworkElement Create() => EditorGuard.Create(() => new ExtraFolderSelector());

    public override void SetBindings(FrameworkElement control, ItemProperty[] itemProperties) => EditorGuard.Bind(() =>
    {
        if (control is not ExtraFolderSelector selector)
            return;
        base.SetBindings(selector.Editor, itemProperties);
        selector.CharacterParameter = itemProperties[0].PropertyOwner as ExCharacterParameter;
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not ExtraFolderSelector selector)
            return;
        base.ClearBindings(selector.Editor);
        selector.CharacterParameter = null;
    });
}

/// <summary>YMM4 の <see cref="DirectorySelector"/> と同じ見た目で、フォルダ名を直接入力することもできる欄。</summary>
internal sealed class ExtraFolderSelector : Grid, IPropertyEditorControl
{
    public TextEditor Editor { get; } = new();

    public ExCharacterParameter? CharacterParameter { get; set; }

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public ExtraFolderSelector()
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        var button = new Button { Padding = new Thickness(3), ToolTip = Texts.DirectorySelectorOpenButtonToolTip };
        button.SetResourceReference(ContentControl.ContentProperty, IconKeys.FolderOpen);
        button.Click += (_, _) => SelectFolder();
        SetColumn(button, 1);
        Children.Add(Editor);
        Children.Add(button);
        Editor.BeginEdit += (_, _) => BeginEdit?.Invoke(this, EventArgs.Empty);
        Editor.EndEdit += (_, _) => EndEdit?.Invoke(this, EventArgs.Empty);
    }

    public void SetFocus() => Editor.SetFocus();

    /// <summary>設定してある立ち絵のフォルダ。追加パーツのフォルダ名は、すべての立ち絵で共通に使う。</summary>
    List<string> GetTachieDirectories()
        => [.. (CharacterParameter?.TachieSlots ?? []).Select(x => CharacterParameter?.GetFolder(x)).OfType<string>().Where(Directory.Exists)];

    /// <summary>ダイアログで最初に開くフォルダ。入力してあるフォルダがなければ、立ち絵のフォルダ。</summary>
    string? GetInitialDirectory()
    {
        var directories = GetTachieDirectories();
        var name = Editor.Text?.Trim();
        return (string.IsNullOrEmpty(name) ? null : directories.Select(x => Path.Combine(x, name)).FirstOrDefault(Directory.Exists))
            ?? directories.FirstOrDefault();
    }

    void SelectFolder() => ErrorGuard.Run("追加パーツのフォルダを選べませんでした。", () =>
    {
        if (GetInitialDirectory() == null)
        {
            MessageBox.Show("立ち絵のフォルダが見つかりません。先に「立ち絵」の「フォルダ」を指定してください。", ErrorGuard.Caption);
            return;
        }
        // YMM4 のフォルダ欄と同じダイアログを開く
        new SelectDirectoryCommand(() => GetInitialDirectory() ?? string.Empty, directory =>
        {
            if (!TrySetFolder(directory))
                MessageBox.Show($"追加パーツのフォルダは、立ち絵のフォルダの中から選んでください。\n\n立ち絵のフォルダ:\n{string.Join('\n', GetTachieDirectories())}", ErrorGuard.Caption);
        }).Execute(null);
    });

    /// <summary>選んだフォルダを、立ち絵のフォルダの中での名前にして入れる。立ち絵のフォルダの外なら、何も変えずに false を返す。</summary>
    internal bool TrySetFolder(string directory)
    {
        if (TachiePaths.ToExtraFolderName(directory, GetTachieDirectories()) is not { } name)
            return false;
        if (name == Editor.Text)
            return true;
        EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => Editor.Text = name, () => EndEdit?.Invoke(this, EventArgs.Empty));
        return true;
    }
}
