using System.Collections.Immutable;
using Vortice.Direct2D1;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Plugin.Tachie.Psd;

namespace ExTachie.Rendering.Psd;

/// <summary>
/// YMM4 標準の PSD 立ち絵プラグインで描画する。<see cref="PsdRenderer"/> が対応していない形式（PSB・CMYK など）の PSD に使う。
/// </summary>
internal sealed class StandardPsdRenderer : IDisposable
{
    static readonly PsdTachiePlugin plugin = new();

    readonly ITachieSource2 source;
    readonly PsdTachieCharacterParameter characterParameter;
    readonly ITachieItemParameter itemParameter;
    public ID2D1Image Output => source.Output;

    public StandardPsdRenderer(IGraphicsDevicesAndContext devices)
    {
        source = (ITachieSource2)plugin.CreateTachieSource(devices);
        characterParameter = (PsdTachieCharacterParameter)plugin.CreateCharacterParameter();
        itemParameter = plugin.CreateItemParameter();
    }

    /// <param name="enabledItems">表示するレイヤーとフォルダの ID。null なら PSD に保存されている表示状態で描画する。</param>
    public void Update(TachieSourceDescription desc, string psdPath, ImmutableList<string>? enabledItems, double mouthSensitivity)
    {
        characterParameter.FilePath = psdPath;
        characterParameter.MouthSensitivity = mouthSensitivity;
        // FilePath がキャラクターの設定と違うと、PSD に保存されている表示状態で描画される
        var item = (IPsdTachieParameter)itemParameter;
        item.FilePath = enabledItems == null ? null : psdPath;
        item.EnableLayers = enabledItems ?? [];
        source.Update(desc with { Tachie = new TachieDescription(characterParameter, itemParameter, []) });
    }

    public void Dispose() => source.Dispose();
}
