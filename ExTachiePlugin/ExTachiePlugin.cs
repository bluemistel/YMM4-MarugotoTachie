using ExTachie.Rendering;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Plugin.Update;

namespace ExTachie;

/// <summary>
/// 動く立ち絵の形式（透過 PNG を部位ごとのフォルダにまとめたもの）に、追加パーツ・パーツの位置調整・
/// 部位ごとのエフェクト・表情の維持・複数の立ち絵（PSD を含む）を足した立ち絵プラグイン。
/// </summary>
public sealed class ExTachiePlugin : ITachiePlugin
{
    // 立ち絵の種類やプラグインの一覧に出る表示名。保存データは型名とアセンブリ名で記録されるので、名前空間・クラス名・アセンブリ名は変えない
    public string Name => "Marugoto 立ち絵 (動く立ち絵拡張+PSD)";

    /// <summary>素材の一覧に表示される作者名。</summary>
    public PluginDetailsAttribute? Details { get; } = new() { AuthorName = "あおもや" };

    // プラグインポータルのアップデート確認。GitHub の Releases のタグ（v0.1.0 など）と、csproj の Version を比べる。
    // 生成しただけでは通信しない。Updater は YMM4 の Beta 版の API なので、CS0618 の警告を止める
#pragma warning disable CS0618
    public IPluginUpdater? Updater { get; } = new GitHubReleasesPluginUpdater<ExTachiePlugin>("bluemistel", "YMM4-MarugotoTachie");
#pragma warning restore CS0618

    public bool HasScriptFile => false;

    public ITachieCharacterParameter CreateCharacterParameter() => new ExCharacterParameter();

    public ITachieItemParameter CreateItemParameter() => new ExItemParameter();

    public ITachieFaceParameter CreateFaceParameter() => new ExFaceParameter();

    public ITachieSource CreateTachieSource(IGraphicsDevicesAndContext devices) => new ExTachieSource(devices);

    // AviUtl 向けの exo 出力には対応しない
    public IEnumerable<ExoItem> CreateExoItems(int FPS, IEnumerable<TachieItemExoDescription> tachieItemDescriptions, IEnumerable<TachieFaceItemExoDescription> faceItemDescriptions, IEnumerable<TachieVoiceItemExoDescription> voiceDescriptions) => [];

    public void CreateScriptFile(string scriptDirectoryPath)
    {
    }
}
