using ExTachie.Rendering;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Plugin.Tachie;

namespace ExTachie;

/// <summary>
/// 動く立ち絵の形式（透過 PNG を部位ごとのフォルダにまとめたもの）に、追加パーツ・パーツの位置調整・
/// 部位ごとのエフェクト・表情の維持・複数の立ち絵（PSD を含む）を足した立ち絵プラグイン。
/// </summary>
public sealed class ExTachiePlugin : ITachiePlugin
{
    // 表示名。保存データは型名とアセンブリ名で記録されるので、名前空間・クラス名・アセンブリ名は変えない
    public string Name => "Marugoto";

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
