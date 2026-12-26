using System.IO;

namespace ExTachie;

/// <summary>書き込みの途中で失敗しても元のファイルが壊れないように、別のファイルに書いてから置き換える。</summary>
internal static class AtomicFile
{
    public static void Write(string path, Action<string> write)
    {
        var temporary = path + ".tmp";
        try
        {
            write(temporary);
            File.Move(temporary, path, true);
        }
        catch
        {
            // 後片付けの失敗で、保存できなかった原因が分からなくならないようにする
            ErrorGuard.RunQuiet($"一時ファイルを削除できませんでした: {temporary}", () => File.Delete(temporary));
            throw;
        }
    }
}
