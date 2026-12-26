// このファイルは部位ごとの繰り返しのプロパティをまとめたもの。設定欄は PartsDummy の FolderPartsView にまとめて出す。
namespace ExTachie;

public abstract partial class ExPartsParameterBase
{
    public string? Eyebrow { get => eyebrow; set => Set(ref eyebrow, value); }
    string? eyebrow;

    public string? Eye { get => eye; set => Set(ref eye, value); }
    string? eye;

    public string? Mouth { get => mouth; set => Set(ref mouth, value); }
    string? mouth;

    public string? Hair { get => hair; set => Set(ref hair, value); }
    string? hair;

    public string? Complexion { get => complexion; set => Set(ref complexion, value); }
    string? complexion;

    public string? Body { get => body; set => Set(ref body, value); }
    string? body;

    public string? Back1 { get => back1; set => Set(ref back1, value); }
    string? back1;

    public string? Back2 { get => back2; set => Set(ref back2, value); }
    string? back2;

    public string? Back3 { get => back3; set => Set(ref back3, value); }
    string? back3;

    public string? Etc1 { get => etc1; set => Set(ref etc1, value); }
    string? etc1;

    public string? Etc2 { get => etc2; set => Set(ref etc2, value); }
    string? etc2;

    public string? Etc3 { get => etc3; set => Set(ref etc3, value); }
    string? etc3;

    public string? ExtraFront { get => extraFront; set => Set(ref extraFront, value); }
    string? extraFront;

    public string? ExtraUnderHair { get => extraUnderHair; set => Set(ref extraUnderHair, value); }
    string? extraUnderHair;

    public string? ExtraOnBody { get => extraOnBody; set => Set(ref extraOnBody, value); }
    string? extraOnBody;

    public string? ExtraBack { get => extraBack; set => Set(ref extraBack, value); }
    string? extraBack;

    /// <summary>部位のファイルのパス。</summary>
    public string? GetPart(PartKind kind) => kind switch
    {
        PartKind.Eyebrow => Eyebrow,
        PartKind.Eye => Eye,
        PartKind.Mouth => Mouth,
        PartKind.Hair => Hair,
        PartKind.Complexion => Complexion,
        PartKind.Body => Body,
        PartKind.Back1 => Back1,
        PartKind.Back2 => Back2,
        PartKind.Back3 => Back3,
        PartKind.Etc1 => Etc1,
        PartKind.Etc2 => Etc2,
        PartKind.Etc3 => Etc3,
        PartKind.ExtraFront => ExtraFront,
        PartKind.ExtraUnderHair => ExtraUnderHair,
        PartKind.ExtraOnBody => ExtraOnBody,
        PartKind.ExtraBack => ExtraBack,
        _ => null,
    };

    /// <summary>部位のファイルのパスを設定する。</summary>
    public void SetPart(PartKind kind, string? value)
    {
        switch (kind)
        {
            case PartKind.Eyebrow: Eyebrow = value; break;
            case PartKind.Eye: Eye = value; break;
            case PartKind.Mouth: Mouth = value; break;
            case PartKind.Hair: Hair = value; break;
            case PartKind.Complexion: Complexion = value; break;
            case PartKind.Body: Body = value; break;
            case PartKind.Back1: Back1 = value; break;
            case PartKind.Back2: Back2 = value; break;
            case PartKind.Back3: Back3 = value; break;
            case PartKind.Etc1: Etc1 = value; break;
            case PartKind.Etc2: Etc2 = value; break;
            case PartKind.Etc3: Etc3 = value; break;
            case PartKind.ExtraFront: ExtraFront = value; break;
            case PartKind.ExtraUnderHair: ExtraUnderHair = value; break;
            case PartKind.ExtraOnBody: ExtraOnBody = value; break;
            case PartKind.ExtraBack: ExtraBack = value; break;
        }
    }
}
