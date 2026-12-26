using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Rendering;

/// <summary>動く立ち絵（フォルダ）の部位を重ねる。動画の描画と、設定欄のプレビューで共通に使う。</summary>
internal sealed class FolderCompositor : IDisposable
{
    /// <summary>
    /// 描画順（奥から手前）。髪は顔のパーツの奥と、前髪として顔のパーツの手前の2回描画する（動く立ち絵と同じ）。
    /// 顔色は .ini の placeon で位置が変わるので、ここには含めない。
    /// </summary>
    static readonly PartKind[] BackToFront =
    [
        PartKind.ExtraBack,
        PartKind.Back3, PartKind.Back2, PartKind.Back1,
        PartKind.Body,
        // 顔色（placeon=body）
        PartKind.ExtraOnBody,
        PartKind.ExtraUnderHair,
        PartKind.Hair,
        PartKind.Mouth, PartKind.Eye, PartKind.Eyebrow,
        // 顔色（placeon=face）・前髪・顔色（placeon=hair）
        PartKind.Etc3, PartKind.Etc2, PartKind.Etc1,
        PartKind.ExtraFront,
    ];

    readonly IGraphicsDevicesAndContext devices;
    readonly Dictionary<PartKind, PartRenderer> renderers = [];
    readonly Opacity frontHair;
    readonly ID2D1Image frontHairOutput;
    ID2D1CommandList? commandList;

    public PartRenderer this[PartKind kind] => renderers[kind];

    /// <param name="maxCacheCount">部位ごとに、読み込んだまま残しておく画像の数。</param>
    public FolderCompositor(IGraphicsDevicesAndContext devices, int maxCacheCount = 32)
    {
        this.devices = devices;
        foreach (var kind in TachiePaths.AllParts)
            renderers[kind] = new PartRenderer(devices, maxCacheCount);
        frontHair = new Opacity(devices.DeviceContext);
        frontHair.SetInput(0, renderers[PartKind.Hair].Output, true);
        frontHairOutput = frontHair.Output;
    }

    /// <summary>部位を重ねた画像を作る。返した画像は、次に呼んだときか Dispose で破棄される。</summary>
    public ID2D1Image Compose()
    {
        frontHair.Value = (float)(renderers[PartKind.Hair].Config.Opacity / 100.0);
        commandList?.Dispose();
        commandList = null;
        var dc = devices.DeviceContext;
        commandList = dc.CreateCommandList();
        dc.Target = commandList;
        dc.BeginDraw();
        try
        {
            dc.Clear(null);
            DrawLayers();
        }
        finally
        {
            EndDraw(dc);
        }
        commandList.Close();
        return commandList;
    }

    static void EndDraw(ID2D1DeviceContext dc)
    {
        try
        {
            dc.EndDraw();
        }
        finally
        {
            dc.Target = null;
        }
    }

    void DrawLayers()
    {
        var complexion = renderers[PartKind.Complexion];
        var placeOn = complexion.Config.PlaceOn;
        foreach (var kind in BackToFront)
        {
            if (kind == PartKind.Etc3)
            {
                if (placeOn == "face")
                    DrawPart(complexion);
                // 前髪
                if (renderers[PartKind.Hair].HasImage)
                    DrawImage(frontHairOutput, 0);
                if (placeOn == "hair")
                    DrawPart(complexion);
            }

            DrawPart(renderers[kind]);

            if (kind == PartKind.Body && (string.IsNullOrWhiteSpace(placeOn) || placeOn == "body"))
                DrawPart(complexion);
        }
    }

    void DrawPart(PartRenderer renderer)
    {
        if (renderer.HasImage)
            DrawImage(renderer.Output, renderer.Config.Blend);
    }

    void DrawImage(ID2D1Image image, int blend)
    {
        var dc = devices.DeviceContext;
        switch (blend)
        {
            case 0:
                dc.DrawImage(image);
                break;
            case 1:
                dc.DrawImage(image, InterpolationMode.Linear, CompositeMode.Plus);
                break;
            default:
                var mode = blend switch
                {
                    2 => BlendMode.Subtract,
                    3 => BlendMode.Multiply,
                    4 => BlendMode.Screen,
                    5 => BlendMode.Overlay,
                    6 => BlendMode.Lighten,
                    7 => BlendMode.Darken,
                    8 => BlendMode.Luminosity,
                    9 => BlendMode.Color,
                    10 => BlendMode.LinearBurn,
                    11 => BlendMode.LinearLight,
                    12 => BlendMode.Difference,
                    _ => (BlendMode?)null,
                };
                if (mode is { } m)
                    dc.BlendImage(image, m, null, null, InterpolationMode.Linear);
                else
                    dc.DrawImage(image);
                break;
        }
    }

    public void Dispose()
    {
        commandList?.Dispose();
        commandList = null;
        frontHair.SetInput(0, null, true);
        frontHairOutput.Dispose();
        frontHair.Dispose();
        foreach (var renderer in renderers.Values)
            renderer.Dispose();
        renderers.Clear();
    }
}
