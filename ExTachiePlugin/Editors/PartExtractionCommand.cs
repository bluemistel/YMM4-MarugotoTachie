using System.Runtime.CompilerServices;
using System.Windows;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>「部位を表情アイテムに抜き出す」のボタンの処理。</summary>
internal static class PartExtractionCommand
{
    /// <param name="beginEdit">「元に戻す」の記録を始める処理。endEdit までの変更が、1回分の記録になる。</param>
    public static void Execute(Window? owner, IEditorInfo? editorInfo, Action beginEdit, Action endEdit)
    {
        try
        {
            ExecuteCore(owner, editorInfo, beginEdit, endEdit);
        }
        catch (PartExtractionRollbackException ex)
        {
            ErrorGuard.Report("部位の抜き出しに失敗し、途中までの変更が残っています。「元に戻す」を1回実行して、元に戻ったか確認してください。", ex);
        }
        catch (Exception ex) when (ex is TypeLoadException or MissingMemberException or System.IO.FileNotFoundException or System.IO.FileLoadException or InvalidCastException)
        {
            // YMM4 の更新で本体のクラスが変わったとき
            ErrorGuard.Report("この YMM4 のバージョンでは、部位を表情アイテムに抜き出せません。アイテムは変更していません。", ex);
        }
        catch (Exception ex) when (!ErrorGuard.IsFatal(ex))
        {
            ErrorGuard.Report("部位を抜き出せませんでした。アイテムは変更していません。", ex);
        }
    }

    // YMM4 の本体の型を読み込めないときの例外を Execute で受け取れるように、インライン化させない
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void ExecuteCore(Window? owner, IEditorInfo? editorInfo, Action beginEdit, Action endEdit)
    {
        if (editorInfo == null || PartExtractor.Create(editorInfo) is not { } extractor)
        {
            MessageBox.Show("動く立ち絵（フォルダ）を使う立ち絵アイテム・表情アイテム・ボイスアイテムを選択してください。", ErrorGuard.Caption);
            return;
        }

        var settings = ExTachieSettings.Default;
        var dialog = new PartExtractionDialog(extractor.AvailableParts, extractor.CanRemove, settings.ExtractedParts, settings.IsRemovedFromSource) { Owner = owner };
        if (dialog.ShowDialog() != true)
            return;
        var warnings = extractor.Plan([.. dialog.CheckedParts], dialog.IsRemovedFromSource);
        if (warnings.Count > 0
            && MessageBox.Show($"見た目が変わる可能性があります。続けますか？\n\n{string.Join("\n", warnings)}", ErrorGuard.Caption, MessageBoxButton.OKCancel) != MessageBoxResult.OK)
            return;

        bool isApplied = false, isPlaced = true;
        try
        {
            EditorGuard.Edit(beginEdit, () =>
            {
                isPlaced = extractor.Apply();
                isApplied = true;
            }, endEdit);
        }
        catch (Exception ex) when (isApplied && !ErrorGuard.IsFatal(ex))
        {
            ErrorGuard.Report("部位を抜き出しましたが、「元に戻す」の記録に失敗しました。タイムラインを確認してください。", ex);
            return;
        }

        // ここから先で失敗しても、抜き出しは終わっている
        ErrorGuard.RunQuiet("抜き出す部位のチェックを保存できませんでした。", () =>
        {
            settings.ExtractedParts = dialog.CheckedParts;
            if (extractor.CanRemove)
                settings.IsRemovedFromSource = dialog.IsRemovedFromSource;
            settings.Save();
        });
        if (!isPlaced)
            MessageBox.Show("部位を抜き出しましたが、予定と違う位置に置かれました。見た目が変わっていないか確認してください。\n変わっていたら、「元に戻す」を1回実行すると抜き出す前に戻ります。", ErrorGuard.Caption);
    }
}

/// <summary>部位の抜き出しに失敗し、途中までの変更を取り消すこともできなかった。</summary>
internal sealed class PartExtractionRollbackException(Exception innerException) : Exception(innerException.Message, innerException);
