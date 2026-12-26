using System.Collections.Immutable;
using ExTachie.Rendering;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.ItemEditor;
using YukkuriMovieMaker.Json;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;

namespace ExTachie.Editors;

/// <summary>
/// 選んでいるアイテムから、部位を別の表情アイテムに抜き出す。
/// YMM4 の本体（YukkuriMovieMaker.dll）の型を使うのは、このクラスだけにする。
/// </summary>
internal sealed class PartExtractor
{
    sealed record Source(IItem Item, ExPartsParameterBase Parameter, Character Character, bool IsVisible)
    {
        public int End => Item.Frame + Item.Length;
    }

    sealed record Addition(Source Source, HashSet<PartKind> Parts, PartExtractionPlace Place);

    readonly Timeline timeline;
    readonly List<Source> sources;
    readonly List<Addition> additions = [];
    bool isRemoved;

    PartExtractor(Timeline timeline, List<Source> sources)
    {
        this.timeline = timeline;
        this.sources = sources;
    }

    /// <summary>抜き出せるアイテムを選んでいなければ null。</summary>
    public static PartExtractor? Create(IEditorInfo editorInfo)
    {
        if (editorInfo is not EditorInfo { EditorType: EditorType.ItemEditor, Item: { } primary, Scene.Timeline: { } timeline })
            return null;
        var sources = new List<Source>();
        foreach (var item in timeline.SelectedItems.Prepend(primary).Distinct())
        {
            if (!timeline.Items.Contains(item))
                continue;
            var (parameter, character) = GetParameter(item);
            // PSD の立ち絵には部位がない
            if (parameter != null && character?.TachieCharacterParameter is ExCharacterParameter cp && cp.GetTachie(TachieEditorHints.GetSlot(cp, parameter)).Kind == SubTachieKind.Folder)
                sources.Add(new Source(item, parameter, character, IsVisible(timeline, item)));
        }
        return sources.Count == 0 ? null : new PartExtractor(timeline, sources);
    }

    static (ExPartsParameterBase? Parameter, Character? Character) GetParameter(IItem item) => item switch
    {
        TachieItem x => (x.TachieItemParameter as ExItemParameter, x.Character),
        TachieFaceItem x => (x.TachieFaceParameter as ExFaceParameter, x.Character),
        VoiceItem x => (x.TachieFaceParameter as ExFaceParameter, x.Character),
        _ => (null, null),
    };

    static bool IsVisible(Timeline timeline, IItem item) => !item.IsHidden && timeline.LayerSettings.IsVisibles[item.Layer];

    static HashSet<PartKind> GetParts(ExPartsParameterBase? parameter) => parameter == null ? [] : [.. TachiePaths.AllParts.Where(x => !string.IsNullOrEmpty(parameter.GetPart(x)))];

    /// <summary>選んでいるアイテムのどれかで、画像を選んでいる部位。</summary>
    public HashSet<PartKind> AvailableParts => [.. sources.SelectMany(x => GetParts(x.Parameter))];

    /// <summary>表情アイテムかボイスアイテムを選んでいるか。立ち絵アイテムは、部位を外すと表情アイテムのない区間で消えるので外さない。</summary>
    public bool CanRemove => sources.Any(x => x.Parameter is ExFaceParameter);

    /// <summary>置くレイヤーを決める。まだ何も変えない。</summary>
    /// <returns>見た目が変わる可能性があるときの説明。</returns>
    /// <exception cref="InvalidOperationException">空いているレイヤーがない。</exception>
    public IReadOnlyList<string> Plan(HashSet<PartKind> parts, bool isRemoved)
    {
        this.isRemoved = isRemoved;
        additions.Clear();
        var warnings = new List<string>();
        // 複数のアイテムから抜き出すときは、前のアイテムを抜き出したあとの状態で次のレイヤーを決める
        var faces = new Dictionary<object, (Character Character, TimelineFace Face)>(ReferenceEqualityComparer.Instance);
        foreach (var item in timeline.Items)
        {
            if (!IsVisible(timeline, item))
                continue;
            var (character, parameter, effects) = item switch
            {
                TachieFaceItem x => (x.Character, x.TachieFaceParameter, x.TachieFaceEffects),
                VoiceItem x => (x.Character, x.TachieFaceParameter, x.TachieFaceEffects),
                _ => default,
            };
            if (character == null)
                continue;
            var face = parameter as ExFaceParameter;
            faces[item] = (character, new TimelineFace(item.Layer, item.Frame, item.Frame + item.Length, GetParts(face), effects is null or { Count: 0 } && IsNeutral(face), face == null ? null : item));
        }

        foreach (var source in sources)
        {
            var extracted = GetParts(source.Parameter);
            extracted.IntersectWith(parts);
            if (extracted.Count == 0)
                continue;

            int start = source.Item.Frame, end = source.End;
            var self = faces.TryGetValue(source.Item, out var x) ? x.Face : null;
            var others = faces.Where(x => !ReferenceEquals(x.Key, source.Item) && x.Value.Character == source.Character && x.Value.Face.Overlaps(start, end)).Select(x => x.Value.Face).ToList();
            bool isRemovedHere = isRemoved && source.Parameter is ExFaceParameter;
            // 表示されていないアイテムからは、表示されていない表情アイテムを作る。見た目には関係しない
            var place = PartExtractionPlan.Find(source.Item.Layer, source.IsVisible ? self : null, source.IsVisible ? others : [], extracted, isRemovedHere, IsFree)
                ?? throw new InvalidOperationException("空いているレイヤーがありません。");
            additions.Add(new Addition(source, extracted, place));
            if (source.IsVisible)
            {
                AddWarnings(source, others, place);
                if (isRemovedHere && self != null)
                    faces[source.Item] = (source.Character, self with { Parts = [.. self.Parts.Except(extracted)] });
                faces[additions[^1]] = (source.Character, CreateFace());
            }

            // 上に置くときも、目や口を抜き出すとアニメーションの設定を一緒に移す
            TimelineFace CreateFace() => new(place.Layer, start, end, extracted,
                place.Primary?.IsNeutral ?? (self == null || self.IsNeutral || !extracted.Overlaps([PartKind.Eye, PartKind.Mouth])), place.Primary?.Settings);

            bool IsFree(int layer) => timeline.LayerSettings.IsVisibles[layer]
                && !timeline.Items.Any(x => x.Layer == layer && x.Frame < end && start < x.Frame + x.Length)
                && !additions.Any(x => x.Place.Layer == layer && x.Source.Item.Frame < end && start < x.Source.End);
        }
        return [.. warnings.Distinct()];

        void AddWarnings(Source source, List<TimelineFace> others, PartExtractionPlace place)
        {
            if (!place.IsPreserved)
                warnings.Add("ほかのアイテムと重なっていて、見た目が変わらない位置に空いているレイヤーがありません。");
            foreach (var item in timeline.Items)
            {
                if (item is not TachieItem { TachieItemParameter: ExItemParameter ip } tachie || tachie.Character != source.Character || !IsVisible(timeline, item)
                    || item.Frame >= source.End || source.Item.Frame >= item.Frame + item.Length)
                    continue;
                if (!ip.IsDifferentialComposite)
                    warnings.Add("立ち絵アイテムの「表情を差分合成」がオフです。オフの間は、いちばん下の表情アイテムのパーツだけが使われます。");
                if (source.Parameter is not ExItemParameter)
                    continue;
                if (ip.KeepLastFace && others.Count > 0)
                    warnings.Add("立ち絵アイテムの「最後の表情を維持」がオンです。抜き出した表情アイテムがある間は、終わった表情が維持されなくなります。");
                if (!ReferenceEquals(ip, source.Parameter))
                    warnings.Add("同じキャラクターの立ち絵アイテムがほかにも重なっています。抜き出した部位は、そちらの立ち絵にも反映されます。");
            }
        }
    }

    static bool IsNeutral(ExFaceParameter? face)
        => face == null || (face.EyeAnimation == ExEyeAnimation.Default && face.MouthAnimation == ExMouthAnimation.VowelLipSyncPriority);

    /// <summary>
    /// <see cref="Plan"/> で決めたとおりに、表情アイテムを作って元のアイテムから部位を外す。
    /// 途中で失敗したら、変更を取り消してから例外を発生させる。
    /// </summary>
    /// <returns>決めたとおりの位置に置かれたか。</returns>
    /// <exception cref="PartExtractionRollbackException">変更を取り消せなかった。</exception>
    public bool Apply()
    {
        // 途中で失敗して一部だけ変わらないように、先にすべてのアイテムを作る
        var items = additions.Select(x => (Addition: x, Item: CreateItem(x))).ToList();
        var removed = new List<(ExPartsParameterBase Parameter, PartKind Kind, string? Path)>();
        try
        {
            foreach (var (addition, item) in items)
            {
                if (!timeline.TryAddItems([item], addition.Source.Item.Frame, addition.Place.Layer, false))
                    throw new InvalidOperationException("空いているレイヤーがありません。");
                if (!isRemoved || addition.Source.Parameter is not ExFaceParameter)
                    continue;
                foreach (var kind in addition.Parts)
                {
                    removed.Add((addition.Source.Parameter, kind, addition.Source.Parameter.GetPart(kind)));
                    addition.Source.Parameter.SetPart(kind, null);
                }
            }
        }
        catch (Exception ex) when (!ErrorGuard.IsFatal(ex))
        {
            try
            {
                foreach (var (parameter, kind, path) in Enumerable.Reverse(removed))
                    parameter.SetPart(kind, path);
                timeline.DeleteItems([.. items.Select(x => x.Item).Where(timeline.Items.Contains)]);
            }
            catch (Exception rollback) when (!ErrorGuard.IsFatal(rollback))
            {
                throw new PartExtractionRollbackException(new AggregateException(ex, rollback));
            }
            throw;
        }
        // TryAddItems は、指定したレイヤーに置けないと別のレイヤーに置いて true を返す
        return items.All(x => timeline.Items.Contains(x.Item)
            && x.Item.Layer == x.Addition.Place.Layer && x.Item.Frame == x.Addition.Source.Item.Frame && x.Item.Length == x.Addition.Source.Item.Length);
    }

    static TachieFaceItem CreateItem(Addition addition)
    {
        var (source, parts, place) = addition;
        var parameter = new ExFaceParameter();
        foreach (var kind in parts)
            parameter.SetPart(kind, source.Parameter.GetPart(kind));
        var primary = place.Primary?.Settings as IItem;
        if ((primary == null ? source.Parameter : GetParameter(primary).Parameter) is ExFaceParameter face)
        {
            // まばたき・口の設定は、その部位と一緒に移す。いちばん下に来るときは、いま使われている設定をすべて引き継ぐ
            if (primary != null || parts.Contains(PartKind.Eye))
            {
                parameter.EyeAnimation = face.EyeAnimation;
                parameter.BlinkInterval = face.BlinkInterval;
            }
            if (primary != null || parts.Contains(PartKind.Mouth))
                parameter.MouthAnimation = face.MouthAnimation;
        }

        var item = new TachieFaceItem
        {
            Character = source.Character,
            TachieFaceParameter = parameter,
            TachieFaceEffects = [],
            Frame = source.Item.Frame,
            Length = source.Item.Length,
            Layer = place.Layer,
            IsHidden = !source.IsVisible,
        };
        // 使われるのはいちばん下の表情アイテムのエフェクトだけなので、二重には掛からない
        if (primary != null)
        {
            item.KeyFrames.CopyFrom(primary.KeyFrames);
            var effects = primary switch
            {
                TachieFaceItem x => x.TachieFaceEffects,
                VoiceItem x => x.TachieFaceEffects,
                _ => [],
            };
            item.TachieFaceEffects = [.. effects.Select(x => Json.GetClone(x)).OfType<IVideoEffect>()];
        }
        return item;
    }
}
