namespace RequestTool;

/// <summary>申請の形（docs/design.md の10章）。</summary>
internal enum RequestKind { Add, Edit, Stage, Report }

internal static class Kinds
{
    public const string AddLabel = "申請:追加";
    public const string EditLabel = "申請:解説";
    public const string StageLabel = "申請:段階";
    public const string ReportLabel = "申請:報告";
    public const string WaitingLabel = "説明待ち";
    /// <summary>急いで確かめる報告（気になった点が「ネタバレだった」か「リーク・未実装の情報かも」）。</summary>
    public const string UrgentLabel = "急ぎ";
    public const string AcceptedLabel = "受付";
    public const string RejectedLabel = "不受理";

    public static string Label(RequestKind kind) => kind switch
    {
        RequestKind.Add => AddLabel,
        RequestKind.Edit => EditLabel,
        RequestKind.Stage => StageLabel,
        _ => ReportLabel,
    };

    public static string TitlePrefix(RequestKind kind) => kind switch
    {
        RequestKind.Add => "[追加]",
        RequestKind.Edit => "[解説]",
        RequestKind.Stage => "[段階]",
        _ => "[報告]",
    };

    public static string Name(RequestKind kind) => kind switch
    {
        RequestKind.Add => "用語の追加",
        RequestKind.Edit => "解説の編集",
        RequestKind.Stage => "段階の編集",
        _ => "気になる点の報告",
    };

    public static string Code(RequestKind kind) => kind switch
    {
        RequestKind.Add => "add",
        RequestKind.Edit => "edit",
        RequestKind.Stage => "stage",
        _ => "report",
    };

    /// <summary>印を先に見て、なければ題の頭で決める。どちらでもなければ null。</summary>
    public static RequestKind? Detect(IReadOnlyCollection<string> labels, string title)
    {
        foreach (var kind in Enum.GetValues<RequestKind>())
        {
            if (labels.Contains(Label(kind))) return kind;
        }
        var t = title.TrimStart();
        foreach (var kind in Enum.GetValues<RequestKind>())
        {
            if (t.StartsWith(TitlePrefix(kind), StringComparison.Ordinal)) return kind;
        }
        return null;
    }

    public static RequestKind? Parse(string code) => code switch
    {
        "add" => RequestKind.Add,
        "edit" => RequestKind.Edit,
        "stage" => RequestKind.Stage,
        "report" => RequestKind.Report,
        _ => null,
    };
}

/// <summary>
/// 欄の見出し（Issue のフォームの label）。Actions が本文を読む目印なので、一字も変えない
/// （docs/design.md の10章「欄」。アプリ・Issue のフォーム・Google フォームの Apps Script と共通）。
/// </summary>
internal static class Fields
{
    public const string Name = "用語の名前";
    public const string TermId = "用語の id";
    public const string Progress = "進行度";
    public const string Kind = "種類";
    public const string Aliases = "別名";
    public const string FirstStage = "初めて出る段階";
    public const string Description = "説明";
    public const string Stage = "直す段階";
    public const string CurrentText = "今の本文";
    public const string NewText = "直したあとの本文";
    public const string Reason = "直す理由";
    public const string Target = "直すもの";
    public const string Which = "どれを";
    public const string CurrentStage = "今の段階";
    public const string CorrectStage = "正しい段階";
    public const string Where = "どこで出たか";
    public const string SeenStage = "見ていた段階";
    public const string Concern = "気になった点";
    public const string Detail = "くわしく";
    public const string Note = "メモ・出典";
    public const string Versions = "アプリと DB の版";
    public const string Consent = "同意";

    public static readonly string[] All =
    [
        Name, TermId, Progress, Kind, Aliases, FirstStage, Description, Stage, CurrentText, NewText, Reason,
        Target, Which, CurrentStage, CorrectStage, Where, SeenStage, Concern, Detail, Note, Versions, Consent,
    ];

    /// <summary>形ごとの必須の欄。</summary>
    public static string[] Required(RequestKind kind) => kind switch
    {
        RequestKind.Add => [Name, Progress, Consent],
        RequestKind.Edit => [Name, Progress, Stage, NewText, Consent],
        RequestKind.Stage => [Name, Progress, Target, CorrectStage, Consent],
        _ => [Name, Progress, SeenStage, Concern, Consent],
    };

    /// <summary>1行で書く欄。</summary>
    public static readonly string[] SingleLine = [Name, TermId, Progress, Kind, FirstStage, Stage, Target, Which, CurrentStage, CorrectStage, Where, SeenStage, Concern, Versions];

    public const string NoResponse = "_No response_";
    public const string Unknown = "unknown";
    public const string ConsentText = "送った内容は CC BY-SA 4.0 で公開されることに同意します";

    public const string KindUnknown = "分からない";

    /// <summary>
    /// 種類の選択肢 → category。「分からない」は other に置き、要確認にする。
    /// 文字列はアプリ・Google フォーム・Issue のフォーム（add.yml）と同じにする。
    /// </summary>
    public static readonly (string Label, string Category)[] KindChoices =
    [
        ("人物・個体", "character"),
        ("種族・生命体", "species"),
        ("組織・勢力", "faction"),
        ("場所・天体", "place"),
        ("概念・法則", "concept"),
        ("物品・装備", "item"),
        ("出来事・歴史", "event"),
        ("称号・役職", "title"),
        ("その他", "other"),
        (KindUnknown, "other"),
    ];

    /// <summary>
    /// 前の版の種類の選択肢。出したままの古いアプリと Google フォームから届くので、読めるように残す。
    /// 星神は character、運命は concept にまとめた。
    /// </summary>
    public static readonly (string Label, string Category)[] OldKindChoices =
    [
        ("人物", "character"),
        ("組織", "faction"),
        ("場所", "place"),
        ("星神", "character"),
        ("運命", "concept"),
        ("概念", "concept"),
        ("出来事", "event"),
    ];

    /// <summary>種類の答えを category に変える。選択肢にないときは null。</summary>
    public static string? KindCategory(string label) =>
        KindChoices.Concat(OldKindChoices).Where(c => c.Label == label).Select(c => c.Category).FirstOrDefault();

    public const string TargetText = "解説の段階";
    public const string TargetAlias = "別名";
    public const string TargetRealName = "本名";
    public static readonly string[] TargetChoices = [TargetText, TargetAlias, TargetRealName];

    public const string ConcernSpoiler = "ネタバレだった";
    public const string ConcernLeak = "リーク・未実装の情報かも";
    public const string ConcernNotATerm = "用語にしなくてよい";
    /// <summary>気になった点の選択肢（アプリ・Google フォーム・Issue のフォームと同じ文字・同じ順）。前に送られた報告も読めるように、今ある選択肢の文字は変えない。</summary>
    public static readonly string[] ConcernChoices = ["分かりにくい", "間違っていそう", ConcernSpoiler, ConcernLeak, ConcernNotATerm, "その他"];
    /// <summary>triage で「急ぎ」の印を付ける気になった点（アプリの約束が破れた知らせと、リークの知らせ）。</summary>
    public static readonly string[] UrgentConcerns = [ConcernSpoiler, ConcernLeak];
}

/// <summary>
/// Issue の本文（`### 見出し` の下に答えが入る形）を読む。
/// 見出しとして扱うのは決まった見出し（Fields.All）だけ。それ以外の `###` の行は、答えの一部として残す。
/// 同じ見出しが2回あれば、読めないものとする（答えの中に見出しを書いて、ほかの欄になりすますのを防ぐ）。
/// </summary>
internal sealed class IssueBody
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    public List<string> Problems { get; } = [];

    public bool Has(string field) => _values.ContainsKey(field);

    /// <summary>欄の答え。なければ、または `_No response_` なら空。</summary>
    public string Get(string field) => _values.GetValueOrDefault(field) ?? "";

    public static IssueBody Parse(string body)
    {
        var result = new IssueBody();
        var lines = Text.Sanitize(body).Split('\n');
        string? current = null;
        var buffer = new List<string>();

        void Flush()
        {
            if (current is null) return;
            var value = string.Join('\n', buffer).Trim();
            if (value == Fields.NoResponse) value = "";
            result._values[current] = value;
            buffer.Clear();
        }

        foreach (var line in lines)
        {
            var t = line.Trim();
            if (t.StartsWith("### ", StringComparison.Ordinal))
            {
                var label = t[4..].Trim();
                if (Array.IndexOf(Fields.All, label) >= 0)
                {
                    Flush();
                    if (result._values.ContainsKey(label))
                    {
                        result.Problems.Add($"見出し「{label}」が2回あります");
                    }
                    current = label;
                    continue;
                }
            }
            if (current is not null) buffer.Add(line);
        }
        Flush();

        if (result._values.Count == 0)
        {
            result.Problems.Add("申請のフォームの見出し（「### 用語の名前」など）が1つもありません");
        }
        return result;
    }

    /// <summary>同意の欄にチェックがあるか（`- [X] ...`）。</summary>
    public bool Consented()
    {
        foreach (var line in Get(Fields.Consent).Split('\n'))
        {
            var t = line.Trim();
            if (t.StartsWith("- [x]", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
