using System.Collections.Immutable;
using System.Numerics;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Effects;

namespace ExTachie.Rendering;

/// <summary>
/// 1つの部位を描画する。画像 → 部位の映像エフェクト → 位置のずれ・エフェクトの座標変更 の順に処理する。
/// </summary>
internal sealed class PartRenderer : IDisposable
{
    readonly IGraphicsDevicesAndContext devices;
    readonly PartLayer layer;
    readonly AffineTransform2D transform;
    readonly Opacity opacity;
    readonly List<(IVideoEffect Effect, IVideoEffectProcessor Processor)> processors = [];
    ImmutableList<IVideoEffect>? currentEffects;

    public ID2D1Image Output { get; }

    public PartConfig Config => layer.Config;

    public bool HasImage => layer.HasImage;

    public PartRenderer(IGraphicsDevicesAndContext devices, int maxCacheCount)
    {
        this.devices = devices;
        layer = new PartLayer(devices, maxCacheCount);
        transform = new AffineTransform2D(devices.DeviceContext);
        opacity = new Opacity(devices.DeviceContext);
        using (var transformOutput = transform.Output)
            opacity.SetInput(0, transformOutput, true);
        Output = opacity.Output;
    }

    public void Update(string? path, TimeSpan tachieTime, Vector2 offset, ImmutableList<IVideoEffect> effects, TimelineItemSourceDescription desc)
    {
        layer.Update(path, tachieTime);
        SyncProcessors(effects);

        ID2D1Image image = layer.Output;
        var draw = CreateIdentityDraw();
        if (layer.HasImage)
        {
            foreach (var (effect, processor) in processors)
            {
                if (!effect.IsEnabled)
                    continue;
                processor.SetInput(image);
                draw = processor.Update(new EffectDescription(desc, draw, 0, 1, 0, 1));
                image = processor.Output;
            }
        }

        transform.SetInput(0, image, true);
        transform.TransformMatrix = CreateMatrix(draw, offset);
        opacity.Value = (float)Math.Clamp(draw.Opacity, 0, 1);
    }

    /// <summary>エフェクトなしで、最初の画像を描く。</summary>
    public void Update(string? path, Vector2 offset)
    {
        layer.Update(path, TimeSpan.Zero);
        transform.SetInput(0, layer.Output, true);
        transform.TransformMatrix = Matrix3x2.CreateTranslation(offset);
        opacity.Value = 1;
    }

    static DrawDescription CreateIdentityDraw()
        => new(Vector3.Zero, Vector2.Zero, Vector2.One, Vector3.Zero, Matrix4x4.Identity, InterpolationMode.Linear, 1.0, false, []);

    /// <summary>エフェクトが変えた座標・拡大率・回転・反転と、部位の位置のずれを2Dの変換にまとめる。</summary>
    static Matrix3x2 CreateMatrix(DrawDescription draw, Vector2 offset)
    {
        var center = draw.CenterPoint;
        var zoom = draw.Zoom;
        if (draw.Invert)
            zoom.X = -zoom.X;
        return Matrix3x2.CreateTranslation(-center)
            * Matrix3x2.CreateScale(zoom)
            * Matrix3x2.CreateRotation(draw.Rotation.Z * MathF.PI / 180f)
            * Matrix3x2.CreateTranslation(center + new Vector2(draw.Draw.X, draw.Draw.Y) + offset);
    }

    void SyncProcessors(ImmutableList<IVideoEffect> effects)
    {
        if (ReferenceEquals(effects, currentEffects))
            return;
        // 途中で失敗したら、次の更新で作り直す
        currentEffects = null;

        var reusable = processors.ToDictionary(x => x.Effect, x => x.Processor);
        processors.Clear();
        try
        {
            foreach (var effect in effects)
            {
                if (reusable.Remove(effect, out var processor))
                    processors.Add((effect, processor));
                else
                    processors.Add((effect, effect.CreateVideoEffect(devices)));
            }
            currentEffects = effects;
        }
        finally
        {
            foreach (var processor in reusable.Values)
                DisposeProcessor(processor);
        }
    }

    // ほかのプラグインの処理なので、失敗しても残りの資源を破棄できるようにする
    static void DisposeProcessor(IVideoEffectProcessor processor)
    {
        ErrorGuard.RunQuiet("映像エフェクトの入力を外せませんでした。", processor.ClearInput);
        ErrorGuard.RunQuiet("映像エフェクトを破棄できませんでした。", processor.Dispose);
    }

    public void Dispose()
    {
        transform.SetInput(0, null, true);
        opacity.SetInput(0, null, true);
        foreach (var (_, processor) in processors)
            DisposeProcessor(processor);
        processors.Clear();
        Output.Dispose();
        opacity.Dispose();
        transform.Dispose();
        layer.Dispose();
    }
}
