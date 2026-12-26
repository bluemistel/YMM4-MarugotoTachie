using System.Numerics;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;

namespace ExTachie.Rendering.Psd;

/// <summary>1つの PSD を描画する。表示するレイヤーが変わったときだけ画像を作り直す。</summary>
internal sealed class PsdRenderer : IDisposable
{
    readonly PsdDocument document;
    readonly PsdCompositor compositor;
    readonly PsdLayerAnimation animation;
    readonly AffineTransform2D centering;
    ID2D1Bitmap? bitmap;
    HashSet<string>? renderedLayers;
    PsdAppearance? appliedAppearance;
    HashSet<string>? visibleLayers;
    HashSet<PsdNode> enabledNodes = [];
    HashSet<PsdNode> contentNodes = [];

    public ID2D1Image Output { get; }

    public PsdRenderer(IGraphicsDevicesAndContext devices, string filePath)
    {
        document = PsdDocument.Load(filePath);
        PsdSettings.Reload(filePath);
        animation = new PsdLayerAnimation(document);
        compositor = new PsdCompositor(devices, document);
        centering = new AffineTransform2D(devices.DeviceContext);
        Output = centering.Output;
    }

    /// <summary>読み込んだあとに PSD が上書き保存されていないか。</summary>
    public bool IsUpToDate() => document.IsUpToDate();

    public void Update(TachieSourceDescription desc, PsdAppearance appearance, PsdMotion motion)
    {
        if (visibleLayers == null || !appearance.HasSameLayers(appliedAppearance))
        {
            enabledNodes = PsdLayerState.Resolve(document, appearance);
            visibleLayers = PsdLayerState.GetVisibleLayers(document, enabledNodes);
            contentNodes = PsdFrameState.GetContents(document, appearance, enabledNodes);
        }
        if (appliedAppearance?.Flip != appearance.Flip)
        {
            centering.TransformMatrix = Matrix3x2.CreateTranslation(-document.Width / 2f, -document.Height / 2f)
                * Matrix3x2.CreateScale(
                    appearance.Flip is PsdFlip.Horizontal or PsdFlip.Both ? -1 : 1,
                    appearance.Flip is PsdFlip.Vertical or PsdFlip.Both ? -1 : 1);
        }
        appliedAppearance = appearance;

        double mouthRate = desc.VoiceVolume == -1 ? 0 : Math.Clamp(desc.VoiceVolume * 10 * motion.MouthSensitivity / 100, 0, 1);
        var layers = animation.Apply(visibleLayers, enabledNodes, contentNodes, motion, mouthRate, desc.MouthShape);
        PsdLayerState.ApplyFlip(document, layers, enabledNodes, appearance.Flip);
        if (renderedLayers != null && renderedLayers.SetEquals(layers))
            return;

        var rendered = compositor.Render(layers);
        centering.SetInput(0, rendered, true);
        bitmap?.Dispose();
        bitmap = rendered;
        renderedLayers = layers;
    }

    public void Dispose()
    {
        centering.SetInput(0, null, true);
        Output.Dispose();
        centering.Dispose();
        bitmap?.Dispose();
        compositor.Dispose();
    }
}
