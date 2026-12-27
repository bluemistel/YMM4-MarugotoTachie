using System.IO;
using System.Numerics;
using ExTachie.Editors;
using ExTachie.Rendering.Psd;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Tachie;
using YukkuriMovieMaker.Plugin.Voice;

namespace ExTachie.Rendering;

/// <summary>立ち絵の描画。</summary>
internal sealed class ExTachieSource : ITachieSource2
{
    /// <summary>再生中に描画に失敗したあと、もう一度試すまでの時間（ミリ秒）。</summary>
    const long RetryInterval = 1000;

    readonly IGraphicsDevicesAndContext devices;
    readonly FolderCompositor compositor;
    readonly AffineTransform2D output;
    PsdTachieRenderer? psd;
    ID2D1Bitmap? emptyBitmap;

    string? eyeFile;
    int eyePartsCount;
    string? mouthFile;
    int mouthPartsCount;

    string? drawingPath;
    long failedTime = long.MinValue;

    public ID2D1Image Output { get; }

    public ExTachieSource(IGraphicsDevicesAndContext devices)
    {
        this.devices = devices;
        compositor = new FolderCompositor(devices);
        output = new AffineTransform2D(devices.DeviceContext);
        Output = output.Output;
    }

    /// <summary>
    /// 動画の出力中は、立ち絵の欠けた動画ができないように、例外を YMM4 に伝えて出力を失敗させる。
    /// プレビューでは、例外を伝えると YMM4 がプレビュー全体を止めるので、空の画像にして続ける。
    /// </summary>
    public void Update(TachieSourceDescription desc)
    {
        // 再生中に毎フレーム読み直すと、プレビュー全体が遅くなる
        if (desc.Usage == TimelineSourceUsage.Playing && Environment.TickCount64 < failedTime + RetryInterval)
        {
            SetEmpty();
            return;
        }
        try
        {
            UpdateCore(desc);
            failedTime = long.MinValue;
        }
        catch (Exception ex) when (desc.Usage != TimelineSourceUsage.Exporting && !ErrorGuard.IsFatal(ex) && !ErrorGuard.IsDeviceLost(ex))
        {
            failedTime = Environment.TickCount64;
            ErrorGuard.NotifyOnce($"立ち絵を描画できないので、表示していません。画像や PSD が壊れていないか、ほかのアプリで使用中でないかを確認してください。\n{drawingPath}", ex);
            SetEmpty();
        }
    }

    void UpdateCore(TachieSourceDescription desc)
    {
        drawingPath = null;
        if (desc.Tachie.CharacterParameter is not ExCharacterParameter cp
            || desc.Tachie.ItemParameter is not ExItemParameter ip
            || (ip.IsHiddenWhenNoSpeech && desc.VoiceVolume == -1))
        {
            SetEmpty();
            return;
        }

        var faces = FaceResolver.Resolve(desc, ip);
        var slot = FaceResolver.ResolveSlot(faces, ip, cp);
        var (kind, path) = cp.GetTachie(slot);
        drawingPath = path;
        TachieEditorHints.Report(cp, slot, ip);
        TachieEditorHints.ReportFaces(faces, ip);
        switch (kind)
        {
            case SubTachieKind.Psd when !string.IsNullOrWhiteSpace(path) && File.Exists(path):
                psd ??= new PsdTachieRenderer(devices);
                // 前に描いた画像は Update の中で破棄されることがあるので、先に外しておく
                output.SetInput(0, null, true);
                psd.Update(desc, path, FaceResolver.ResolvePsdAppearance(path, faces, ip), new PsdMotion(
                    BlinkTiming.Create(desc.ItemPosition.Time, desc.FPS, cp, ip, FaceResolver.ResolveEyeFace(faces, ip, usesParts: false)),
                    FaceResolver.ResolveMouthFace(faces, ip, usesParts: false)?.Parameter.MouthAnimation ?? ExMouthAnimation.VowelLipSyncPriority,
                    cp.MouthSensitivity));
                output.SetInput(0, psd.Output, true);
                break;
            case SubTachieKind.Folder:
                DrawAnimationTachie(desc, cp, ip, faces, path);
                break;
            default:
                SetEmpty();
                break;
        }
    }

    void DrawAnimationTachie(TachieSourceDescription desc, ExCharacterParameter cp, ExItemParameter ip, IReadOnlyList<ActiveFace> faces, string? tachieDirectory)
    {
        var time = desc.ItemPosition.Time;
        var mouthFace = FaceResolver.ResolveMouthFace(faces, ip, usesParts: true);
        long frame = desc.ItemPosition.Frame;
        long length = desc.ItemDuration.Frame;
        int fps = desc.FPS;

        // 既定のまばたきの時刻はキャラクターごとに変えるので、基本の立ち絵のパスから決める
        var characterPath = cp.GetTachie(TachieSlot.Main).Path;
        double eyeOpenRate = BlinkTiming.Create(time, fps, cp, ip, FaceResolver.ResolveEyeFace(faces, ip, usesParts: true))
            .GetOpenRate(0, 0, BlinkTiming.GetDefaultSeconds(characterPath, 0), BlinkTiming.GetDefaultSeconds(characterPath, 1));

        string? Part(PartKind k) => TachiePaths.MapPart(FaceResolver.ResolvePart(k, faces, ip), tachieDirectory, k, cp);

        // まばたき・口パクのフレームの数は、ファイルが変わったときだけ数え直す
        var eye = Part(PartKind.Eye);
        if (eyeFile != eye)
        {
            eyeFile = eye;
            eyePartsCount = GetPartsCount(eye);
        }
        var mouth = Part(PartKind.Mouth);
        if (mouthFile != mouth)
        {
            mouthFile = mouth;
            mouthPartsCount = GetPartsCount(mouth);
        }

        foreach (var k in TachiePaths.AllParts)
        {
            var path = k switch
            {
                PartKind.Eye => GetAnimatedPartsFile(eyeFile, eyePartsCount, eyeOpenRate),
                PartKind.Mouth => GetMouthFile(desc, cp, mouthFace),
                _ => Part(k),
            };
            var (x, y) = ip.GetOffset(k);
            var offset = ip.IsOffsetEnabled
                ? new Vector2((float)x.GetValue(frame, length, fps), (float)y.GetValue(frame, length, fps))
                : Vector2.Zero;
            compositor[k].Update(path, time, offset, ip.GetEffects(k), desc);
        }

        // 前に描いた画像は Compose の中で破棄されるので、先に外しておく
        output.SetInput(0, null, true);
        output.SetInput(0, compositor.Compose(), true);
    }

    void SetEmpty()
    {
        emptyBitmap ??= devices.DeviceContext.CreateEmptyBitmap();
        output.SetInput(0, emptyBitmap, true);
    }

    // ---------------- 口パク ----------------

    string? GetMouthFile(TachieSourceDescription desc, ExCharacterParameter cp, ActiveFace? face)
    {
        double volume = desc.VoiceVolume * 10.0 * cp.MouthSensitivity / 100.0;
        switch (face?.Parameter.MouthAnimation ?? ExMouthAnimation.VowelLipSyncPriority)
        {
            case ExMouthAnimation.AlwaysOpen:
                return GetAnimatedPartsFile(mouthFile, mouthPartsCount, 1);
            case ExMouthAnimation.AlwaysClose:
                return GetAnimatedPartsFile(mouthFile, mouthPartsCount, 0);
            case ExMouthAnimation.VowelLipSyncPriority:
                var vowelFile = GetVowelPartsPath(mouthFile, MouthShape.A);
                if (vowelFile != null && File.Exists(vowelFile))
                    return GetVowelPartsPath(mouthFile, desc.MouthShape);
                return GetAnimatedPartsFile(mouthFile, mouthPartsCount, volume);
            default:
                return GetAnimatedPartsFile(mouthFile, mouthPartsCount, volume);
        }
    }

    // ---------------- アニメーションのフレーム ----------------

    /// <summary>「名前.0.png」「名前.1.png」… の数に、元の「名前.png」を足した数。</summary>
    static int GetPartsCount(string? filePath)
    {
        int i = 0;
        while (GetAnimationPartsPath(filePath, i) is { } p && File.Exists(p))
            i++;
        return i + 1;
    }

    static string? GetAnimationPartsPath(string? filePath, int num)
        => WithSuffix(filePath, num.ToString(System.Globalization.CultureInfo.InvariantCulture));

    static string? GetVowelPartsPath(string? filePath, MouthShape shape)
        => WithSuffix(filePath, shape switch
        {
            MouthShape.A => "a",
            MouthShape.I => "i",
            MouthShape.U => "u",
            MouthShape.E => "e",
            MouthShape.O => "o",
            _ => "0",
        });

    static string? WithSuffix(string? filePath, string suffix)
    {
        if (string.IsNullOrEmpty(filePath))
            return null;
        var dir = Path.GetDirectoryName(filePath);
        var name = Path.GetFileNameWithoutExtension(filePath);
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(ext))
            return null;
        return Path.Combine(dir, $"{name}.{suffix}{ext}");
    }

    /// <summary>rate（0～1）に応じたアニメーションのフレーム。1に近いほど元のファイル（開いた目・閉じた口）。</summary>
    static string? GetAnimatedPartsFile(string? partsFilePath, int partsCount, double rate)
    {
        int num = Math.Max(0, (int)Math.Floor(partsCount * rate));
        return partsCount - 1 > num ? GetAnimationPartsPath(partsFilePath, num) : partsFilePath;
    }

    public void Dispose()
    {
        output.SetInput(0, null, true);
        Output.Dispose();
        output.Dispose();
        emptyBitmap?.Dispose();
        psd?.Dispose();
        compositor.Dispose();
    }
}
