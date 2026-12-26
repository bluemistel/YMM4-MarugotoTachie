using System.IO;
using Vortice.Direct2D1;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;

namespace ExTachie.Rendering.Psd;

/// <summary>PSD の立ち絵を描画する。対応していない形式や読み込めない PSD は、YMM4 標準の処理で描画する。</summary>
internal sealed class PsdTachieRenderer(IGraphicsDevicesAndContext devices) : IDisposable
{
    PsdRenderer? renderer;
    StandardPsdRenderer? standard;
    string? filePath;

    /// <summary>描画結果。<see cref="Update"/> のたびに変わることがある。</summary>
    public ID2D1Image Output => renderer?.Output ?? standard!.Output;

    public void Update(TachieSourceDescription desc, string psdPath, PsdAppearance appearance, PsdMotion motion)
    {
        if (filePath != psdPath)
        {
            Close();
            Open(psdPath);
            filePath = psdPath;
        }
        if (renderer != null)
        {
            try
            {
                renderer.Update(desc, appearance, motion);
                return;
            }
            catch (Exception ex) when (!ErrorGuard.IsDeviceLost(ex) && !renderer.IsUpToDate())
            {
                // 読み込んだあとに PSD が上書き保存された。次の更新で読み直す
                ErrorGuard.Log($"PSD が上書きされたので読み直します: {psdPath}", ex);
                Close();
            }
            catch (Exception ex) when (!ErrorGuard.IsDeviceLost(ex) && !IsUnavailable(ex))
            {
                Fallback(psdPath, ex);
            }
        }
        standard ??= new StandardPsdRenderer(devices);
        // 標準の処理では、レイヤーごとの変更・反転・アイテムのまばたきと口の設定・フォルダ単位の目パチには対応しない
        try
        {
            standard.Update(desc, psdPath, appearance.PresetItems, motion.MouthSensitivity);
        }
        catch
        {
            // 次の更新で最初から読み直す。使用中だったファイルが読めるようになることがある
            Close();
            throw;
        }
    }

    void Open(string psdPath)
    {
        try
        {
            renderer = new PsdRenderer(devices, psdPath);
        }
        catch (Exception ex) when (!ErrorGuard.IsDeviceLost(ex) && !IsUnavailable(ex))
        {
            Fallback(psdPath, ex);
        }
    }

    /// <summary>
    /// ほかのアプリで使用中か、読み取る権限がない。標準の処理でも読めず、あとで読めるようになっても読み直されないので、
    /// 標準の処理には切り替えず、次の更新でもう一度読む。
    /// </summary>
    static bool IsUnavailable(Exception ex) => ex is UnauthorizedAccessException
        || (ex is IOException && unchecked((uint)ex.HResult) is 0x80070020 /* ERROR_SHARING_VIOLATION */ or 0x80070021 /* ERROR_LOCK_VIOLATION */);

    void Fallback(string psdPath, Exception ex)
    {
        ErrorGuard.Log($"PSD を YMM4 標準の処理で描画します: {psdPath}", ex);
        renderer?.Dispose();
        renderer = null;
    }

    void Close()
    {
        renderer?.Dispose();
        renderer = null;
        standard?.Dispose();
        standard = null;
        filePath = null;
    }

    public void Dispose() => Close();
}
