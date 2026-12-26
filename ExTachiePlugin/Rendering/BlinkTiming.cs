namespace ExTachie.Rendering;

/// <summary>まばたきの時刻の設定。フォルダ形式と PSD の立ち絵で共通に使う。</summary>
/// <param name="Time">立ち絵アイテムの先頭からの時刻（秒）。</param>
/// <param name="Mode">表情アイテムの「目のアニメーション」。</param>
/// <param name="FaceStart">表情アイテムの開始時刻（秒）。表情アイテムがなければ null。</param>
/// <param name="IsFaceHeld">表情アイテムが終わったあとに、表情を維持しているか。</param>
internal readonly record struct BlinkTiming(double Time, ExEyeAnimation Mode, double? FaceStart, bool IsFaceHeld, double FaceInterval, double ItemStart, double ItemInterval, double Duration, double CharacterStart, double CharacterInterval)
{
    public static BlinkTiming Create(TimeSpan time, int fps, ExCharacterParameter cp, ExItemParameter ip, ActiveFace? face) => new(
        time.TotalSeconds,
        face?.Parameter.EyeAnimation ?? ExEyeAnimation.Default,
        face == null ? null : (double)face.Start / fps,
        face?.IsHeld ?? false,
        face?.Parameter.BlinkInterval ?? 0,
        ip.BlinkStart,
        ip.BlinkInterval,
        ip.BlinkDuration,
        cp.EyeBlinkStart,
        cp.EyeBlinkInterval);

    /// <summary>
    /// 目の開き具合（1で開いている、0で閉じている）。
    /// 間隔は、表情アイテム、立ち絵アイテム、パーツごとの設定、キャラクターの設定、既定値の順に優先する。0 は設定していないものとして扱う。
    /// 開始も同じ順に優先する。間隔だけが設定されているときは、開始を間隔と同じにする（既定値を使うと、設定した秒数より後に最初のまばたきをする）。
    /// </summary>
    /// <param name="ownStart">パーツごとの設定。</param>
    /// <param name="defaultStart">どこにも設定がないときの値。</param>
    public double GetOpenRate(double ownStart, double ownInterval, double defaultStart, double defaultInterval)
    {
        switch (Mode)
        {
            case ExEyeAnimation.AlwaysOpen:
                return 1;
            case ExEyeAnimation.AlwaysClose:
                return 0;
            case ExEyeAnimation.CustomInterval when FaceStart is { } faceStart:
                return GetBlink(faceStart, FaceInterval);
            case ExEyeAnimation.BlinkAtStart when !IsFaceHeld && FaceStart is { } faceStart && Time >= faceStart && Time < faceStart + Duration:
                return GetBlink(faceStart, double.MaxValue / 4);
        }
        double interval = FirstSet(ItemInterval, ownInterval, CharacterInterval, 0);
        double start = FirstSet(ItemStart, ownStart, CharacterStart, interval > 0 ? interval : defaultStart);
        return GetBlink(start, interval > 0 ? interval : defaultInterval);
    }

    static double FirstSet(double item, double own, double character, double defaultValue)
        => item > 0 ? item : own > 0 ? own : character > 0 ? character : defaultValue;

    /// <summary>YMM4 の動く立ち絵と同じまばたきの曲線。start から interval ごとに、Duration 秒かけて閉じて開く。</summary>
    double GetBlink(double start, double interval)
    {
        double x = (Time - start) % (Duration + interval) / Duration;
        return x switch
        {
            >= 0 and <= 0.5 => 1 - x * 2,
            > 0.5 and <= 1 => (x - 0.5) * 2,
            _ => 1,
        };
    }

    /// <summary>名前ごとに決まる 5～10 秒の値。</summary>
    public static double GetDefaultSeconds(string? name, int index)
    {
        unchecked
        {
            int hash = (int)2166136261;
            foreach (var c in name ?? string.Empty)
                hash = (hash ^ c) * 16777619;
            uint x = (uint)hash * 747796405u + (uint)index * 2891336453u + 1u;
            x ^= x >> 16;
            x *= 0x7feb352d;
            x ^= x >> 15;
            x *= 0x846ca68b;
            x ^= x >> 16;
            return 5 + x / (double)uint.MaxValue * 5;
        }
    }
}
