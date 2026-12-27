using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Resources.Icons;

namespace ExTachie.Editors;

/// <summary>プリセットの欄に出す内容。アイテムのいまの設定から決める。</summary>
/// <param name="Text">欄に出す文字。</param>
/// <param name="Item">一覧の中で選択状態にする項目。</param>
internal readonly record struct PresetState(string? Text, string? Item, bool CanSave, bool IsRegistered)
{
    /// <summary>登録済みのどのプリセットとも違う。</summary>
    public static PresetState Custom => new("カスタム", null, true, false);

    public static PresetState Registered(string name) => new(name, name, false, true);
}

/// <summary>プリセットを選ぶ欄と、名前の変更・保存・削除のボタン。動く立ち絵と PSD で共通の部分。</summary>
internal abstract class PresetSelectorBase : Grid, IPropertyEditorControl
{
    protected readonly SearchableComboBox comboBox = new() { Margin = new Thickness(0, 0, 4, 0), EmptyMessage = "プリセットがありません", NoMatchMessage = "一致するプリセットがありません" };
    protected readonly Button renameButton;
    protected readonly Button saveButton;
    /// <summary>登録済みのプリセットの名前を表示しているときに、保存のボタンと入れ替わる。</summary>
    protected readonly Button deleteButton;

    ExCharacterParameter? characterParameter;
    ExPartsParameterBase? owner;
    bool isUpdateRequested;
    int updateVersion;

    public ExCharacterParameter? CharacterParameter
    {
        get => characterParameter;
        set
        {
            Observe(characterParameter, value);
            characterParameter = value;
        }
    }

    public ExPartsParameterBase? Owner
    {
        get => owner;
        set
        {
            Observe(owner, value);
            owner = value;
            LastName = null;
            comboBox.StopWheelSelection();
        }
    }

    /// <summary>このアイテムで最後に選んだか保存したプリセット。同じ内容のプリセットが複数あるときに、どれを表示するかを決めるために使う。</summary>
    protected string? LastName { get; private set; }

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    protected PresetSelectorBase()
    {
        renameButton = AddButton(IconKeys.Pencil, "名前の変更", Rename);
        saveButton = AddButton(IconKeys.ContentSave, "保存", Save);
        deleteButton = AddButton(IconKeys.Delete, "削除", Delete);
        deleteButton.Visibility = Visibility.Collapsed;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(renameButton, 1);
        SetColumn(saveButton, 2);
        SetColumn(deleteButton, 2);
        Children.Add(comboBox);
        Children.Add(renameButton);
        Children.Add(saveButton);
        Children.Add(deleteButton);
        comboBox.ItemsLoader = LoadNames;
        comboBox.ThumbnailLoader = LoadThumbnailAsync;
        comboBox.Committed += OnCommitted;
        MainWindowMonitor.Watch(PsdPreviewService.Instance.Shutdown);
    }

    static Button AddButton(string icon, string toolTip, Action action)
    {
        var button = new Button { Width = 26, Padding = new Thickness(3), ToolTip = toolTip, IsEnabled = false };
        ToolTipService.SetShowOnDisabled(button, true);
        button.SetResourceReference(ContentControl.ContentProperty, icon);
        button.Click += (_, _) => action();
        return button;
    }

    // ---------------- 動く立ち絵と PSD で違う部分 ----------------

    /// <summary>失敗の案内に添える、確認してほしいこと。</summary>
    protected virtual string Hint => string.Empty;

    protected abstract IReadOnlyList<string> GetNames();

    /// <summary>アイテムのいまの設定を、登録済みのプリセットと比べる。アイテムは変えない。</summary>
    protected abstract PresetState GetState();

    /// <summary><see cref="GetState"/> の前に、時間のかかる読み込みを別スレッドで済ませる。</summary>
    protected virtual Task? PrepareAsync() => null;

    protected abstract void Apply(string name);

    /// <summary>保存や名前の変更ができなければ、その理由を返す。</summary>
    protected abstract string? CheckTarget();

    /// <summary>名前に問題があれば、その理由を返す。</summary>
    protected abstract string? CheckName(string name);

    protected abstract bool Exists(string name);

    /// <summary>まだない名前でも、使うとほかのアイテムの表示が変わるなら、その説明を返す。</summary>
    /// <param name="renamed">名前を変えるプリセット。保存のときは null。</param>
    protected virtual string? GetNameWarning(string name, string? renamed) => null;

    protected abstract string GetOverwriteMessage(string name);

    protected abstract void SaveAs(string name);

    /// <summary>保存したあとに、アイテムの設定を保存した内容に合わせる。</summary>
    protected virtual void OnSaved(string name)
    {
    }

    protected abstract void RenameTo(string name, string newName);

    protected abstract void DeletePreset(string name);

    /// <summary>ファイルを読み書きできなかったときの説明。想定していない例外なら null。</summary>
    protected abstract string? DescribeError(Exception exception);

    /// <summary>プリセットを選んだときの見た目。作れなければ null。</summary>
    protected abstract Task<BitmapSource?> LoadThumbnailAsync(string name, int size, CancellationToken token);

    // ---------------- 表示 ----------------

    void Observe(INotifyPropertyChanged? current, INotifyPropertyChanged? next)
    {
        if (current != null)
            PropertyChangedEventManager.RemoveHandler(current, OnSourceChanged, string.Empty);
        if (next != null)
            PropertyChangedEventManager.AddHandler(next, OnSourceChanged, string.Empty);
    }

    /// <summary>プリセットを選ぶと複数の設定が続けて変わるので、まとめて1回だけ更新する。</summary>
    void OnSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (isUpdateRequested)
            return;
        isUpdateRequested = true;
        Dispatcher.BeginInvoke(() =>
        {
            isUpdateRequested = false;
            ShowCurrent();
        });
    }

    /// <summary>アイテムのいまの設定を欄に表示する。</summary>
    public void ShowCurrent() => ErrorGuard.RunAsync("プリセットの欄を更新できませんでした。", async () =>
    {
        int version = ++updateVersion;
        if (PrepareAsync() is { } task)
        {
            await task;
            if (version != updateVersion)
                return;
        }
        Refresh();
    });

    void Refresh()
    {
        updateVersion++;
        // 読み取れないときは、保存を押したときに案内できるようにしておく
        var state = new PresetState(null, null, true, false);
        ErrorGuard.RunQuiet("プリセットの欄を更新できませんでした。", () => state = GetState());
        comboBox.Show(state.Text, state.Item);
        saveButton.IsEnabled = state.CanSave;
        renameButton.IsEnabled = deleteButton.IsEnabled = state.IsRegistered;
        saveButton.Visibility = state.IsRegistered ? Visibility.Collapsed : Visibility.Visible;
        deleteButton.Visibility = state.IsRegistered ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>同じ内容のプリセットのうち、表示するものを選ぶ。</summary>
    protected string? ChooseName(IReadOnlyList<string> matches, params IEnumerable<string?> preferred)
        => preferred.Prepend(LastName).FirstOrDefault(x => x != null && matches.Contains(x)) ?? matches.FirstOrDefault();

    // ---------------- 操作 ----------------

    protected void Edit(Action change) => EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), change, () => EndEdit?.Invoke(this, EventArgs.Empty));

    protected IReadOnlyList<string>? LoadNames()
    {
        IReadOnlyList<string>? result = null;
        ErrorGuard.Run($"プリセットの一覧を読み込めませんでした。{Hint}", () =>
        {
            result = GetNames();
            Refresh();
        });
        return result;
    }

    void OnCommitted(string name)
    {
        ErrorGuard.Run($"プリセットを適用できませんでした。{Hint}", () =>
        {
            if (Owner == null || CharacterParameter == null)
                return;
            Apply(name);
            LastName = name;
        });
        Refresh();
    }

    protected void Save() => ErrorGuard.Run($"プリセットを保存できませんでした。{Hint}", () =>
    {
        if (!CanEdit() || AskName(string.Empty) is not { } name)
            return;
        var warning = Exists(name) ? GetOverwriteMessage(name) : GetNameWarning(name, null);
        if (!Confirm(warning) || !TryWrite("プリセットを保存できませんでした。", () => SaveAs(name)))
            return;
        LastName = name;
        OnSaved(name);
        Refresh();
    });

    protected void Rename() => ErrorGuard.Run($"プリセットの名前を変更できませんでした。{Hint}", () =>
    {
        if (!CanEdit() || comboBox.SelectedItem is not { } name || AskName(name) is not { } newName || newName == name)
            return;
        if (Exists(newName))
        {
            MessageBox.Show($"「{newName}」はすでにあります。別の名前を入力してください。", ErrorGuard.Caption);
            return;
        }
        if (!Confirm(GetNameWarning(newName, name)) || !TryWrite("プリセットの名前を変更できませんでした。", () => RenameTo(name, newName)))
            return;
        LastName = newName;
        Refresh();
    });

    protected void Delete() => ErrorGuard.Run($"プリセットを削除できませんでした。{Hint}", () =>
    {
        if (!CanEdit() || comboBox.SelectedItem is not { } name)
            return;
        // 保存のボタンと同じ場所にあるので、続けて押しても削除されないように「いいえ」を既定にする
        if (MessageBox.Show($"「{name}」を削除しますか？", ErrorGuard.Caption, MessageBoxButton.YesNo, MessageBoxImage.None, MessageBoxResult.No) != MessageBoxResult.Yes
            || !TryWrite("プリセットを削除できませんでした。", () => DeletePreset(name)))
            return;
        LastName = null;
        comboBox.StopWheelSelection();
        Refresh();
    });

    bool CanEdit()
    {
        var problem = Owner == null || CharacterParameter == null ? "アイテムを選択してください。" : CheckTarget();
        if (problem != null)
            MessageBox.Show(problem, ErrorGuard.Caption);
        return problem == null;
    }

    string? AskName(string initial)
    {
        var name = NameInputDialog.Show(Window.GetWindow(this), "プリセット名", initial)?.Trim();
        if (name == null)
            return null;
        if ((name.Length == 0 ? "プリセット名を入力してください。" : CheckName(name)) is not { } problem)
            return name;
        MessageBox.Show(problem, ErrorGuard.Caption);
        return null;
    }

    static bool Confirm(string? message)
        => message == null || MessageBox.Show(message, ErrorGuard.Caption, MessageBoxButton.OKCancel) == MessageBoxResult.OK;

    bool TryWrite(string failure, Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception ex) when (DescribeError(ex) is { } description)
        {
            ErrorGuard.Log(failure, ex);
            MessageBox.Show($"{failure}\n{description}", ErrorGuard.Caption);
            return false;
        }
    }
}
