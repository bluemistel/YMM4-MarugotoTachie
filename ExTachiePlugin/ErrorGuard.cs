using System.IO;
using System.Windows;
using YukkuriMovieMaker.Commons;

namespace ExTachie;

/// <summary>
/// 想定外の例外を YMM4 に伝えずに受け取る。YMM4 は、UI スレッドで処理されなかった例外があると終了する。
/// YMM4 から呼ばれる処理（イベント・タイマー・Dispatcher・設定欄の属性・描画）の入口だけで使う。
/// 例外は YMM4 のログに記録する。
/// </summary>
internal static class ErrorGuard
{
    public const string Caption = "Marugoto";

    const int MaxLoggedErrors = 200;
    static readonly TimeSpan logInterval = TimeSpan.FromMinutes(1);
    static readonly Dictionary<string, (long Time, int Skipped)> logged = [];
    static readonly HashSet<string> notified = [];

    /// <summary>
    /// 続行してはいけない例外。メモリ不足や不正なメモリアクセスのあとは状態を保証できないので、受け取らずに YMM4 に任せる。
    /// StackOverflowException は .NET の仕様でもともと受け取れない。
    /// </summary>
    public static bool IsFatal(Exception exception) => Any(exception, x => x is OutOfMemoryException or AccessViolationException or StackOverflowException);

    /// <summary>GPU のデバイスが失われたときの例外。YMM4 がデバイスを作り直すので、描画では受け取らない。</summary>
    public static bool IsDeviceLost(Exception exception) => Any(exception, x => x is SharpGen.Runtime.SharpGenException && unchecked((uint)x.HResult) is
        0x8899000C    // D2DERR_RECREATE_TARGET
        or 0x887A0005 // DXGI_ERROR_DEVICE_REMOVED
        or 0x887A0006 // DXGI_ERROR_DEVICE_HUNG
        or 0x887A0007 // DXGI_ERROR_DEVICE_RESET
        or 0x887A0020 /* DXGI_ERROR_DRIVER_INTERNAL_ERROR */);

    static bool Any(Exception exception, Func<Exception, bool> predicate)
        => predicate(exception)
            || (exception is AggregateException aggregate ? aggregate.InnerExceptions.Any(x => Any(x, predicate)) : exception.InnerException is { } inner && Any(inner, predicate));

    /// <summary>利用者の操作を実行する。失敗したら案内を出す。</summary>
    /// <param name="failure">何ができなかったかの説明。</param>
    /// <returns>最後まで実行できたか。</returns>
    public static bool Run(string failure, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            Report(failure, ex);
            return false;
        }
    }

    /// <summary>ホイールやドラッグのように続けて発生する操作を実行する。失敗したら、YMM4 の起動中に1回だけ案内を出す。</summary>
    public static void RunOnce(string failure, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            NotifyOnce(failure, ex);
        }
    }

    /// <summary>自動で行う処理を実行する。失敗したらログだけに記録し、onError で画面を失敗したときの表示にする。</summary>
    public static void RunQuiet(string failure, Action action, Action? onError = null)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            Log(failure, ex);
            if (onError != null)
                RunQuiet(failure, onError);
        }
    }

    /// <summary><see cref="RunQuiet"/> の非同期版。async void のメソッドの代わりに使う。</summary>
    public static async void RunAsync(string failure, Func<Task> action, Action? onError = null)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            Log(failure, ex);
            if (onError != null)
                RunQuiet(failure, onError);
        }
    }

    /// <summary>ログに記録して案内を出す。</summary>
    public static void Report(string failure, Exception exception)
    {
        Log(failure, exception);
        MessageBox.Show(CreateMessage(failure, exception), Caption);
    }

    /// <summary>ログに記録する。同じ案内は、YMM4 の起動中に1回だけ出す。どのスレッドからでも呼べて、案内が閉じられるのを待たない。</summary>
    public static void NotifyOnce(string failure, Exception exception)
    {
        Log(failure, exception);
        lock (notified)
        {
            if (!notified.Add(failure))
                return;
        }
        Application.Current?.Dispatcher.BeginInvoke(() => MessageBox.Show(CreateMessage(failure, exception), Caption));
    }

    static string CreateMessage(string failure, Exception exception)
        => $"{failure}\n\n{exception.Message}\n\n詳細は次のフォルダのログに記録しました。\n{AppDirectories.LogDirectory}";

    /// <summary>YMM4 のログに記録する。描画では毎フレーム同じ例外になることがあるので、同じものは1分に1回だけ書く。</summary>
    public static void Log(string message, Exception exception)
    {
        try
        {
            var key = $"{message}|{exception.GetType()}|{exception.Message}";
            var now = Environment.TickCount64;
            int skipped = 0;
            lock (logged)
            {
                if (logged.TryGetValue(key, out var last))
                {
                    if (now - last.Time < logInterval.TotalMilliseconds)
                    {
                        logged[key] = (last.Time, last.Skipped + 1);
                        return;
                    }
                    skipped = last.Skipped;
                }
                else if (logged.Count >= MaxLoggedErrors)
                {
                    logged.Clear();
                }
                logged[key] = (now, 0);
            }
            YukkuriMovieMaker.Commons.Log.Default.Write($"[{Caption}] {message}{(skipped > 0 ? $"（ほかに同じエラーが{skipped}回）" : "")}", exception);
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            // ログに書けないことを知らせる手段はない。元の処理はそのまま続ける
        }
    }
}
