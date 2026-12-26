using System.Numerics;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Rendering.Psd;

/// <summary>
/// 表示するレイヤーを重ねて、キャンバス全体の画像を作る。
/// 見た目は YMM4 標準の PSD の描画に合わせる。標準の処理との違いは次のとおり。
/// ・レイヤーの画像を GPU に置いたまま使い続ける
/// ・作業用の画像は、まとめて合成しないと結果が変わるフォルダだけに、必要な大きさで作る
/// </summary>
internal sealed class PsdCompositor : IDisposable
{
    readonly IGraphicsDevicesAndContext devices;
    readonly PsdDocument document;
    readonly PsdTextureCache textures;
    readonly Opacity opacityEffect;
    readonly ID2D1Image opacityOutput;
    readonly AlphaMask clippingEffect;
    readonly ID2D1Image clippingOutput;
    readonly AffineTransform2D clippingOffset;

    /// <summary>クリッピングの基準になる画像。Bitmap が null なら、基準のレイヤーに表示される部分がない。</summary>
    readonly record struct ClipBase(ID2D1Bitmap? Bitmap, Vector2 Position);

    public const long DefaultTextureLimit = 256L * 1024 * 1024;

    public PsdCompositor(IGraphicsDevicesAndContext devices, PsdDocument document, long textureLimit = DefaultTextureLimit)
    {
        this.devices = devices;
        this.document = document;
        textures = new PsdTextureCache(devices, document, textureLimit);
        var dc = devices.DeviceContext;
        opacityEffect = new Opacity(dc);
        opacityOutput = opacityEffect.Output;
        clippingEffect = new AlphaMask(dc);
        clippingOutput = clippingEffect.Output;
        clippingOffset = new AffineTransform2D(dc);
        using var offsetOutput = clippingOffset.Output;
        clippingEffect.SetInput(1, offsetOutput, true);
    }

    /// <summary>
    /// 表示するレイヤーを重ねた画像を新しく作る。
    /// 前に返した画像は、ほかの描画から参照されていることがあるので描き換えない。
    /// </summary>
    public ID2D1Bitmap Render(IReadOnlySet<string> activeLayerIds)
    {
        var plan = new Plan(document, activeLayerIds);
        textures.Prepare(plan.Textures);

        var dc = devices.DeviceContext;
        var canvas = CreateTarget(document.Width, document.Height);
        var temporaries = new List<ID2D1Bitmap>();
        var transform = dc.Transform;
        try
        {
            dc.Target = canvas;
            dc.BeginDraw();
            try
            {
                dc.Transform = Matrix3x2.Identity;
                dc.Clear(null);
                DrawItems(plan, document.Root, canvas, Vector2.Zero, 1f, temporaries);
            }
            finally
            {
                dc.Transform = transform;
                try
                {
                    dc.EndDraw();
                }
                finally
                {
                    dc.Target = null;
                }
            }
            return canvas;
        }
        catch
        {
            canvas.Dispose();
            throw;
        }
        finally
        {
            opacityEffect.SetInput(0, null, true);
            clippingEffect.SetInput(0, null, true);
            clippingOffset.SetInput(0, null, true);
            foreach (var bitmap in temporaries)
                bitmap.Dispose();
        }
    }

    ID2D1Bitmap1 CreateTarget(int width, int height)
        => devices.DeviceContext.CreateBitmap(new SizeI(width, height), 0, 0,
            new BitmapProperties1(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target));

    /// <summary>フォルダの中身を奥から順に target へ描く。origin は target の左上のキャンバス上の位置。</summary>
    void DrawItems(Plan plan, PsdNode folder, ID2D1Bitmap target, Vector2 origin, float opacity, List<ID2D1Bitmap> temporaries)
    {
        ClipBase? clipBase = null;
        for (int i = folder.Children.Count - 1; i >= 0; i--)
        {
            var node = folder.Children[i];
            if (!plan.IsActive(node))
            {
                if (!node.IsClipping)
                    clipBase = null;
                continue;
            }

            float nodeOpacity = node.Opacity / 255f * opacity;
            var clip = node.IsClipping ? clipBase : null;
            ClipBase? ownBase;
            if (!node.IsFolder)
            {
                var texture = textures.Get(node, node.Mask != null);
                if (texture.Bitmap != null)
                    Draw(texture.Bitmap, new Vector2(texture.X, texture.Y), origin, nodeOpacity, node.Blend, clip);
                ownBase = plan.IsClipBase(node) ? CreateClipBase(textures.Get(node, false)) : null;
            }
            else if (node.Blend == PsdBlend.PassThrough)
            {
                DrawItems(plan, node, target, origin, nodeOpacity, temporaries);
                // 標準の処理と同じく、通過のフォルダはクリッピングの基準にならず、クリッピング中ならここで基準がなくなる
                clipBase = null;
                continue;
            }
            else if (plan.CanDrawDirectly(node))
            {
                DrawItems(plan, node, target, origin, 1f, temporaries);
                ownBase = null;
            }
            else
            {
                ownBase = DrawIsolated(plan, node, target, origin, nodeOpacity, clip, temporaries);
            }

            if (!node.IsClipping)
                clipBase = ownBase;
        }
    }

    static ClipBase CreateClipBase(PsdTexture texture) => new(texture.Bitmap, new Vector2(texture.X, texture.Y));

    /// <summary>フォルダの中身を作業用の画像にまとめてから target へ描く。</summary>
    ClipBase DrawIsolated(Plan plan, PsdNode folder, ID2D1Bitmap target, Vector2 origin, float opacity, ClipBase? clip, List<ID2D1Bitmap> temporaries)
    {
        var bounds = plan.GetBounds(folder);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return new ClipBase(null, Vector2.Zero);

        var dc = devices.DeviceContext;
        var bitmap = CreateTarget(bounds.Width, bounds.Height);
        temporaries.Add(bitmap);
        var position = new Vector2(bounds.Left, bounds.Top);

        dc.Target = bitmap;
        dc.Clear(null);
        DrawItems(plan, folder, bitmap, position, 1f, temporaries);
        var clipBase = bitmap;
        if (folder.Mask != null)
        {
            // 標準の処理と同じく、クリッピングの基準にはマスクを掛ける前の画像を使う
            if (plan.IsClipBase(folder))
            {
                bitmap = CreateTarget(bounds.Width, bounds.Height);
                temporaries.Add(bitmap);
                dc.Target = bitmap;
                dc.Clear(null);
                dc.DrawImage(clipBase);
            }
            ApplyMask(textures.Get(folder, true), folder.Mask, position);
        }
        dc.Target = target;
        Draw(bitmap, position, origin, opacity, folder.Blend, clip);
        return new ClipBase(clipBase, position);
    }

    /// <summary>描画先の画像にフォルダのマスクを掛ける。</summary>
    void ApplyMask(PsdTexture texture, PsdMask mask, Vector2 origin)
    {
        var dc = devices.DeviceContext;
        if (texture.Bitmap == null)
        {
            // マスクの範囲がキャンバスの外にある
            if (mask.IsBlackOutside)
                dc.Clear(null);
            return;
        }
        dc.DrawImage(texture.Bitmap, new Vector2(texture.X, texture.Y) - origin, null, InterpolationMode.NearestNeighbor,
            mask.IsBlackOutside ? CompositeMode.DestinationIn : CompositeMode.DestinationOut);
    }

    void Draw(ID2D1Bitmap bitmap, Vector2 position, Vector2 origin, float opacity, string blend, ClipBase? clip)
    {
        if (clip is { Bitmap: null })
            return;

        var dc = devices.DeviceContext;
        ID2D1Image image = bitmap;
        if (clip is { } c)
        {
            clippingOffset.SetInput(0, c.Bitmap, true);
            clippingOffset.TransformMatrix = Matrix3x2.CreateTranslation(c.Position - position);
            clippingEffect.SetInput(0, image, true);
            image = clippingOutput;
        }
        // 不透明度 0 は、標準の処理と同じく不透明度を掛けずに描く
        if (opacity is not (0f or 1f))
        {
            opacityEffect.SetInput(0, image, true);
            opacityEffect.Value = opacity;
            image = opacityOutput;
        }

        var offset = position - origin;
        if (GetBlendMode(blend) is { } mode)
            dc.BlendImage(image, mode, offset, null, InterpolationMode.Linear);
        else if (blend is PsdBlend.Normal or PsdBlend.PassThrough)
            dc.DrawImage(image, offset);

        // エフェクトは描画が実行されるときの設定で処理される。次のレイヤーのために設定を変える前に、ここまでの描画を確定させる
        if (!ReferenceEquals(image, bitmap))
            dc.Flush(out _, out _);
    }

    static BlendMode? GetBlendMode(string blend) => blend switch
    {
        "diss" => BlendMode.Dissolve,
        "dark" => BlendMode.Darken,
        "mul " => BlendMode.Multiply,
        "idiv" => BlendMode.ColorBurn,
        "lbrn" => BlendMode.LinearBurn,
        "dkCl" => BlendMode.DarkerColor,
        "lite" => BlendMode.Lighten,
        "scrn" => BlendMode.Screen,
        "div " => BlendMode.ColorDodge,
        "lddg" => BlendMode.LinearDodge,
        "lgCl" => BlendMode.LighterColor,
        "over" => BlendMode.Overlay,
        "sLit" => BlendMode.SoftLight,
        "hLit" => BlendMode.HardLight,
        "vLit" => BlendMode.VividLight,
        "lLit" => BlendMode.LinearLight,
        "pLit" => BlendMode.PinLight,
        "hMix" => BlendMode.HardMix,
        "diff" => BlendMode.Difference,
        "smud" => BlendMode.Exclusion,
        "fsub" => BlendMode.Subtract,
        "fdiv" => BlendMode.Division,
        "hue " => BlendMode.Hue,
        "sat " => BlendMode.Saturation,
        "colr" => BlendMode.Color,
        "lum " => BlendMode.Luminosity,
        _ => null,
    };

    public void Dispose()
    {
        opacityEffect.SetInput(0, null, true);
        clippingEffect.SetInput(0, null, true);
        clippingEffect.SetInput(1, null, true);
        clippingOffset.SetInput(0, null, true);
        opacityOutput.Dispose();
        opacityEffect.Dispose();
        clippingOutput.Dispose();
        clippingEffect.Dispose();
        clippingOffset.Dispose();
        textures.Dispose();
    }

    /// <summary>1回の描画で、どのレイヤーを使い、どのフォルダに作業用の画像が要るかを先に決めたもの。</summary>
    sealed class Plan
    {
        readonly HashSet<PsdNode> active = [];
        readonly HashSet<PsdNode> clipBases = [];
        readonly HashSet<PsdNode> direct = [];
        readonly PsdDocument document;

        public HashSet<(PsdNode Layer, bool IsMasked)> Textures { get; } = [];

        public Plan(PsdDocument document, IReadOnlySet<string> activeLayerIds)
        {
            this.document = document;
            Activate(document.Root, activeLayerIds);
            Analyze(document.Root);
        }

        public bool IsActive(PsdNode node) => active.Contains(node);

        public bool IsClipBase(PsdNode node) => clipBases.Contains(node);

        /// <summary>作業用の画像を使わずに、中身を親へ直接描いても同じ結果になるフォルダか。</summary>
        public bool CanDrawDirectly(PsdNode folder) => direct.Contains(folder);

        /// <summary>表示するレイヤーが中に1つでもあるフォルダは、フォルダ自身の表示状態によらず描く（標準の処理と同じ）。</summary>
        bool Activate(PsdNode folder, IReadOnlySet<string> ids)
        {
            bool any = false;
            foreach (var node in folder.Children)
            {
                if (node.IsFolder ? Activate(node, ids) : ids.Contains(node.Id))
                {
                    active.Add(node);
                    any = true;
                }
            }
            return any;
        }

        /// <returns>中身の合成モードがすべて通常か。</returns>
        bool Analyze(PsdNode folder)
        {
            FindClipBases(folder);
            bool isAllNormal = true;
            foreach (var node in folder.Children)
            {
                if (!active.Contains(node))
                    continue;
                if (!node.IsFolder)
                {
                    Textures.Add((node, node.Mask != null));
                    if (clipBases.Contains(node))
                        Textures.Add((node, false));
                    isAllNormal &= node.Blend == PsdBlend.Normal;
                    continue;
                }

                bool isContentNormal = Analyze(node);
                if (node.Blend == PsdBlend.PassThrough)
                {
                    isAllNormal &= isContentNormal;
                    continue;
                }
                if (node.Mask != null)
                    Textures.Add((node, true));
                isAllNormal &= node.Blend == PsdBlend.Normal;
                if (isContentNormal && node is { Blend: PsdBlend.Normal, Opacity: 255, IsClipping: false, Mask: null } && !clipBases.Contains(node) && IsParentOpaque(node))
                    direct.Add(node);
            }
            return isAllNormal;
        }

        /// <summary>通過のフォルダの不透明度は、中のフォルダに掛かる。</summary>
        static bool IsParentOpaque(PsdNode node)
        {
            for (var parent = node.Parent; parent is { Blend: PsdBlend.PassThrough }; parent = parent.Parent)
            {
                if (parent.Opacity != 255)
                    return false;
            }
            return true;
        }

        void FindClipBases(PsdNode folder)
        {
            PsdNode? candidate = null;
            for (int i = folder.Children.Count - 1; i >= 0; i--)
            {
                var node = folder.Children[i];
                bool isActive = active.Contains(node);
                if (isActive && node is { IsFolder: true, Blend: PsdBlend.PassThrough })
                    candidate = null;
                else if (!node.IsClipping)
                    candidate = isActive ? node : null;
                else if (isActive && candidate != null)
                    clipBases.Add(candidate);
            }
        }

        /// <summary>フォルダの中で表示するレイヤーを囲む、キャンバス上の範囲。</summary>
        public RectI GetBounds(PsdNode folder)
        {
            int left = document.Width, top = document.Height, right = 0, bottom = 0;
            Add(folder);
            return new RectI(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

            void Add(PsdNode node)
            {
                foreach (var child in node.Children)
                {
                    if (!active.Contains(child))
                        continue;
                    if (child.IsFolder)
                    {
                        Add(child);
                        continue;
                    }
                    if (child.Width <= 0 || child.Height <= 0)
                        continue;
                    left = Math.Min(left, Math.Max(child.Left, 0));
                    top = Math.Min(top, Math.Max(child.Top, 0));
                    right = Math.Max(right, Math.Min(child.Right, document.Width));
                    bottom = Math.Max(bottom, Math.Min(child.Bottom, document.Height));
                }
            }
        }
    }
}
