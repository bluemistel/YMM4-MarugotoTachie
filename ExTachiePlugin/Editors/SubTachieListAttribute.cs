using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Settings;

namespace ExTachie.Editors;

/// <summary>キャラクターの設定で、ほかの立ち絵を追加・削除する。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class SubTachieListAttribute : PropertyEditorAttribute
{
    public override FrameworkElement Create() => EditorGuard.Create(() => new SubTachieListView());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo)
        => EditorGuard.Bind(() => (control as SubTachieListView)?.Attach(propertyOwner as ExCharacterParameter));

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() => (control as SubTachieListView)?.Attach(null));
}

internal sealed class SubTachieListView : StackPanel, IPropertyEditorControl
{
    readonly StackPanel list = new();
    readonly Button addButton = new() { Content = "追加", Padding = new Thickness(12, 2, 12, 2), Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    ExCharacterParameter? owner;

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public SubTachieListView()
    {
        Children.Add(list);
        Children.Add(addButton);
        addButton.Click += (_, _) => ErrorGuard.Run("立ち絵を追加できませんでした。", () => Edit(x => x.AddSubTachie()));
    }

    public void Attach(ExCharacterParameter? owner)
    {
        if (this.owner != null)
            PropertyChangedEventManager.RemoveHandler(this.owner, OnTachiesChanged, nameof(ExCharacterParameter.SubTachies));
        this.owner = owner;
        list.Children.Clear();
        if (owner != null)
            PropertyChangedEventManager.AddHandler(owner, OnTachiesChanged, nameof(ExCharacterParameter.SubTachies));
        Refresh();
    }

    void OnTachiesChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Refresh);

    void Edit(Action<ExCharacterParameter> change)
    {
        if (owner != null)
            EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => change(owner), () => EndEdit?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>登録してある立ち絵に行を合わせる。編集中の欄を作り直さないように、残る行はそのまま使う。</summary>
    void Refresh() => ErrorGuard.RunQuiet("ほかの立ち絵の一覧を更新できませんでした。", () =>
    {
        var rows = list.Children.OfType<Row>().ToDictionary(x => x.Slot);
        var tachies = owner?.SubTachies ?? [];
        foreach (var row in rows.Values.Where(x => tachies.All(y => y.Slot != x.Slot)))
            list.Children.Remove(row);
        for (int i = 0; i < tachies.Count; i++)
        {
            if (!rows.TryGetValue(tachies[i].Slot, out var row))
            {
                row = new Row(this, tachies[i].Slot);
                list.Children.Insert(i, row);
            }
            row.Show(tachies[i]);
        }
    });

    /// <summary>立ち絵1つ分の、種類とパスの欄。</summary>
    sealed class Row : Grid, INotifyPropertyChanged
    {
        static readonly (SubTachieKind Kind, string Name)[] kinds = [(SubTachieKind.Folder, "動く立ち絵（フォルダ）"), (SubTachieKind.Psd, "PSD")];

        readonly SubTachieListView view;
        readonly ComboBox kindBox = new() { ItemsSource = kinds.Select(x => x.Name).ToArray() };
        readonly DirectorySelector directorySelector = new();
        readonly FileSelector psdSelector = new() { FileGroup = FileGroupType.None, FileType = FileType.None, FilterName = "PSD", Filter = "*.psd;*.psb" };
        SubTachie tachie;

        public TachieSlot Slot { get; }

        // 下の2つは、YMM4 の選択欄とバインドする

        public string? TachieDirectory { get => tachie.Directory; set => EditTachie(tachie.Directory, value, x => x with { Directory = value }); }

        public string? PsdPath { get => tachie.PsdPath; set => EditTachie(tachie.PsdPath, value, x => x with { PsdPath = value }); }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Row(SubTachieListView view, TachieSlot slot)
        {
            this.view = view;
            Slot = slot;
            tachie = new SubTachie(slot, SubTachieKind.Folder, null, null);
            Margin = new Thickness(0, 0, 0, 6);
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

            var removeButton = new Button { Content = "削除", Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(4, 0, 0, 2) };
            kindBox.Margin = new Thickness(0, 0, 0, 2);
            Add(new TextBlock { Text = SubTachie.GetName(slot), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }, 0, 0);
            Add(kindBox, 0, 1);
            Add(removeButton, 0, 2);
            Add(directorySelector, 1, 1, 2);
            Add(psdSelector, 1, 1, 2);

            directorySelector.SetBinding(DirectorySelector.ValueProperty, new Binding(nameof(TachieDirectory)) { Source = this });
            psdSelector.SetBinding(FileSelector.ValueProperty, new Binding(nameof(PsdPath)) { Source = this });
            foreach (IPropertyEditorControl selector in new IPropertyEditorControl[] { directorySelector, psdSelector })
            {
                selector.BeginEdit += (_, _) => view.BeginEdit?.Invoke(view, EventArgs.Empty);
                selector.EndEdit += (_, _) => view.EndEdit?.Invoke(view, EventArgs.Empty);
            }
            kindBox.SelectionChanged += (_, _) => ErrorGuard.Run("立ち絵の種類を変更できませんでした。", ApplyKind);
            removeButton.Click += (_, _) => ErrorGuard.Run("立ち絵を削除できませんでした。", () => view.Edit(x => x.RemoveSubTachie(slot)));
        }

        void Add(FrameworkElement element, int row, int column, int span = 1)
        {
            SetRow(element, row);
            SetColumn(element, column);
            SetColumnSpan(element, span);
            Children.Add(element);
        }

        public void Show(SubTachie value)
        {
            var old = tachie;
            tachie = value;
            kindBox.SelectedIndex = Array.FindIndex(kinds, x => x.Kind == value.Kind);
            directorySelector.Visibility = value.Kind == SubTachieKind.Folder ? Visibility.Visible : Visibility.Collapsed;
            psdSelector.Visibility = value.Kind == SubTachieKind.Psd ? Visibility.Visible : Visibility.Collapsed;
            if (old.Directory != value.Directory)
                OnPropertyChanged(nameof(TachieDirectory));
            if (old.PsdPath != value.PsdPath)
            {
                // 一覧には、選んでいるファイルと同じフォルダの PSD を出す
                psdSelector.DirectoryPath = string.IsNullOrEmpty(value.PsdPath) ? null : Path.GetDirectoryName(value.PsdPath);
                OnPropertyChanged(nameof(PsdPath));
            }
        }

        void ApplyKind()
        {
            if (kindBox.SelectedIndex < 0 || kinds[kindBox.SelectedIndex].Kind is var kind && kind == tachie.Kind)
                return;
            view.Edit(x => x.EditSubTachie(Slot, y => y with { Kind = kind }));
        }

        /// <summary>選択欄で選んだパスを記録する。「元に戻す」の区切りは、選択欄の BeginEdit と EndEdit で付く。</summary>
        void EditTachie(string? current, string? value, Func<SubTachie, SubTachie> edit)
        {
            if (current != value)
                ErrorGuard.Run("立ち絵のパスを変更できませんでした。", () => view.owner?.EditSubTachie(Slot, edit));
        }

        void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
