using System.Windows;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>設定欄に埋め込むほかに、別ウィンドウでも開ける画面。</summary>
internal interface IItemEditorView<TSelf> : IPropertyEditorControl where TSelf : FrameworkElement, IItemEditorView<TSelf>
{
    static abstract string WindowTitle { get; }

    static abstract TSelf CreateForWindow();

    /// <summary>別ウィンドウのときに、元になる設定欄。</summary>
    TSelf? Host { get; set; }

    ExCharacterParameter? CharacterParameter { get; }

    ExPartsParameterBase? Owner { get; }

    void Attach(ExCharacterParameter? characterParameter, ExPartsParameterBase? owner);

    void Detach();

    void RaiseBeginEdit();

    void RaiseEndEdit();
}

/// <summary>設定欄の画面を大きく表示するウィンドウ。設定欄で選んだアイテムに合わせて中身が変わる。</summary>
internal sealed class ItemEditorWindow<TView> : Window where TView : FrameworkElement, IItemEditorView<TView>
{
    static ItemEditorWindow<TView>? current;

    readonly TView view = TView.CreateForWindow();

    ItemEditorWindow()
    {
        Title = TView.WindowTitle;
        Width = 420;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        // 派生クラスには暗黙のスタイルが当たらないので、YMM4 のテーマの Window スタイルを明示的に使う
        if (Application.Current?.TryFindResource(typeof(Window)) is Style style)
            Style = style;
        view.Margin = new Thickness(6);
        Content = view;
        // 「元に戻す」の記録は設定欄のコントロールを通して行われる
        view.BeginEdit += (_, _) => view.Host?.RaiseBeginEdit();
        view.EndEdit += (_, _) => view.Host?.RaiseEndEdit();
        Closed += (_, _) =>
        {
            current = null;
            view.Host = null;
            ErrorGuard.RunQuiet("別ウィンドウの後片付けに失敗しました。", view.Detach);
        };
    }

    public static void Open(TView host)
    {
        if (current == null)
        {
            var window = new ItemEditorWindow<TView> { Owner = GetWindow(host) };
            window.Show();
            current = window;
        }
        Follow(host);
        current.Activate();
    }

    public static void Follow(TView host)
    {
        if (current == null)
            return;
        current.view.Host = host;
        current.view.Attach(host.CharacterParameter, host.Owner);
    }

    public static void Release(TView host)
    {
        if (current == null || !ReferenceEquals(current.view.Host, host))
            return;
        current.view.Host = null;
        current.view.Attach(null, null);
    }
}
