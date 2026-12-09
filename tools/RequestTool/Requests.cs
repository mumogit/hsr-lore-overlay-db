using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace RequestTool;

/// <summary>Issue（申請）の中身。</summary>
internal sealed record IssueInput(int Number, string Title, string Body, IReadOnlyCollection<string> Labels);

/// <summary>triage の結果（Issue が立った・直されたとき）。</summary>
internal sealed record TriageResult(
    string? Kind,
    bool Readable,
    List<string> AddLabels,
    List<string> RemoveLabels,
    string? ProblemComment,
    string? WaitingComment);

/// <summary>apply の結果（「受付」が付いたとき）。</summary>
internal sealed record ApplyResult(
    string Status,              // ok: PR を作る / stop: 止める（Comment を Issue に書く） / noted: 報告を受け付けた（PR は作らず、Comment を Issue に書く。「受付」は外さない）
    string? Comment,
    string? Branch,
    string? PrTitle,
    string? PrBody,
    string? CommitMessage,
    List<string> Files);

internal sealed partial class Requests(string root)
{
    public const int MaxNameLength = 50;
    public const int MaxTextLength = 300;
    public const int MaxAliases = 20;

    /// <summary>Issue のコメントの目印（Actions が書いたコメントを見つけて、書き直すため）。</summary>
    public const string ProblemMarker = "<!-- request-tool:problems -->";
    public const string WaitingMarker = "<!-- request-tool:waiting -->";

    private readonly List<Stage> _stages = Repo.LoadStages(root);
    private Dictionary<string, int> Order => _stages.ToDictionary(s => s.Id, s => s.Order);

    // ---------------------------------------------------------------- 本文の確かめ

    /// <summary>本文の誤り（直してもらうこと）。見出しの名前だけを出し、利用者の書いた文字は出さない。</summary>
    public List<string> Check(RequestKind kind, IssueBody body)
    {
        var problems = new List<string>(body.Problems);
        if (body.Problems.Count > 0 && !Fields.Required(kind).Any(body.Has)) return problems;

        foreach (var field in Fields.Required(kind))
        {
            if (field == Fields.Consent) continue;
            if (body.Get(field).Length == 0) problems.Add($"「{field}」が空です");
        }
        if (!body.Consented()) problems.Add($"「{Fields.Consent}」にチェックがありません");

        foreach (var field in Fields.SingleLine)
        {
            if (body.Get(field).Contains('\n')) problems.Add($"「{field}」は1行で書いてください");
        }
        if (Text.Length(body.Get(Fields.Name)) > MaxNameLength) problems.Add($"「{Fields.Name}」が長すぎます（{MaxNameLength}字まで）");
        if (Text.Length(body.Get(Fields.Which)) > MaxNameLength) problems.Add($"「{Fields.Which}」が長すぎます（{MaxNameLength}字まで）");

        var termId = body.Get(Fields.TermId);
        if (termId.Length > 0 && !Repo.IdPattern().IsMatch(termId)) problems.Add($"「{Fields.TermId}」の形が違います（英小文字・数字・ハイフン）");

        CheckStage(body, Fields.Progress, allowUnknown: false, problems);
        switch (kind)
        {
            case RequestKind.Add:
                CheckStage(body, Fields.FirstStage, allowUnknown: true, problems);
                var k = body.Get(Fields.Kind);
                if (k.Length > 0 && Fields.KindCategory(k) is null) problems.Add($"「{Fields.Kind}」が選択肢にありません");
                var aliases = Aliases(body);
                if (aliases.Count > MaxAliases) problems.Add($"「{Fields.Aliases}」が多すぎます（{MaxAliases}個まで）");
                if (aliases.Any(a => Text.Length(a) > MaxNameLength)) problems.Add($"「{Fields.Aliases}」に長すぎる行があります（1つ{MaxNameLength}字まで）");
                CheckText(body, Fields.Description, problems);
                break;
            case RequestKind.Edit:
                CheckStage(body, Fields.Stage, allowUnknown: false, problems);
                CheckText(body, Fields.NewText, problems);
                break;
            case RequestKind.Stage:
                CheckStage(body, Fields.CurrentStage, allowUnknown: true, problems);
                CheckStage(body, Fields.CorrectStage, allowUnknown: false, problems);
                var target = body.Get(Fields.Target);
                if (target.Length > 0 && Array.IndexOf(Fields.TargetChoices, target) < 0) problems.Add($"「{Fields.Target}」が選択肢にありません");
                if (target is Fields.TargetAlias && body.Get(Fields.Which).Length == 0) problems.Add($"別名を直すときは、「{Fields.Which}」にその別名を書いてください");
                break;
            case RequestKind.Report:
                CheckStage(body, Fields.SeenStage, allowUnknown: false, problems);
                var concern = body.Get(Fields.Concern);
                if (concern.Length > 0 && Array.IndexOf(Fields.ConcernChoices, concern) < 0) problems.Add($"「{Fields.Concern}」が選択肢にありません");
                CheckText(body, Fields.Detail, problems);
                break;
        }
        return problems.Distinct().ToList();
    }

    private void CheckStage(IssueBody body, string field, bool allowUnknown, List<string> problems)
    {
        var value = body.Get(field);
        if (value.Length == 0) return;
        var id = StageId(value);
        if (id == Fields.Unknown && allowUnknown) return;
        if (!_stages.Any(s => s.Id == id)) problems.Add($"「{field}」の段階が、段階の一覧（stages.yaml）にありません");
    }

    private static void CheckText(IssueBody body, string field, List<string> problems)
    {
        if (Text.Length(Text.Display(body.Get(field))) > MaxTextLength) problems.Add($"「{field}」が長すぎます（{MaxTextLength}字まで）");
    }

    /// <summary>
    /// 段階の欄の答えを段階の id にする。空なら ""、「分からない」なら <see cref="Fields.Unknown"/>。
    /// 今の選択肢（例: `二相楽園 第4節「生者、彼岸へ渡りて」`）は段階の一覧の Label と突き合わせる。
    /// 前の選択肢（`<id> <章>「<題>」（Ver.X.Y）`、`unknown 分からない`）は先頭の id を読む
    /// （前のフォームから来た Issue と、選択肢が作り直される前に送られた答えのため）。
    /// どれにも当たらなければ、先頭の語をそのまま返す（段階の一覧にないので CheckStage が知らせる）。
    /// </summary>
    public string StageId(string value)
    {
        var t = WhiteSpace().Replace(value.Trim(), " ");
        if (t.Length == 0) return "";
        if (t == StageOptions.UnknownLabel) return Fields.Unknown;
        if (_stages.FirstOrDefault(s => s.Label == t) is { } stage) return stage.Id;
        var end = t.IndexOf(' ');
        return end < 0 ? t : t[..end];   // 前の形（id か unknown で始まる）
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    private static List<string> Aliases(IssueBody body) =>
        body.Get(Fields.Aliases).Split('\n')
            .Select(l => l.Trim())
            .Select(l => l.StartsWith("- ") || l.StartsWith("・") ? l[(l.StartsWith("- ") ? 2 : 1)..].Trim() : l)
            .Where(l => l.Length > 0)
            .Distinct()
            .ToList();

    // ---------------------------------------------------------------- Issue が立った・直されたとき

    public TriageResult Triage(IssueInput issue, RequestKind? forced)
    {
        var kind = forced ?? Kinds.Detect(issue.Labels, issue.Title);
        if (kind is null) return new TriageResult(null, false, [], [], null, null);

        var add = new List<string>();
        var remove = new List<string>();
        if (!issue.Labels.Contains(Kinds.Label(kind.Value))) add.Add(Kinds.Label(kind.Value));

        var body = IssueBody.Parse(issue.Body);
        var problems = Check(kind.Value, body);
        string? problemComment = null;
        if (problems.Count > 0)
        {
            problemComment = ProblemMarker + "\n" + ProblemText(problems) +
                "\n\n本文を直すと、もう一度読みます。フォームの見出し（`### 用語の名前` など）は消したり変えたりしないでください。";
        }

        string? waitingComment = null;
        if (kind == RequestKind.Add && problems.Count == 0)
        {
            var waiting = body.Get(Fields.Description).Length == 0;
            if (waiting && !issue.Labels.Contains(Kinds.WaitingLabel))
            {
                add.Add(Kinds.WaitingLabel);
                waitingComment = WaitingMarker + "\n" +
                    "説明がまだないので、「説明待ち」の印を付けました。\n\n" +
                    "この用語の説明が分かる人は、この Issue にコメントで書いてください（その段階までに公式に明かされたことを、自分の言葉で。300字まで）。" +
                    "メンテナが本文の「説明」の欄に写すと、印が外れます。";
            }
            if (!waiting && issue.Labels.Contains(Kinds.WaitingLabel)) remove.Add(Kinds.WaitingLabel);
        }

        // ネタバレ・リークの報告は「急ぎ」の印を付ける（ほかの欄が読めなくても、気になった点が選択肢どおりなら付ける）。
        // 気になった点が直されても、印は外さない（メンテナが確かめてから外す）
        if (kind == RequestKind.Report && Array.IndexOf(Fields.UrgentConcerns, body.Get(Fields.Concern)) >= 0 &&
            !issue.Labels.Contains(Kinds.UrgentLabel))
        {
            add.Add(Kinds.UrgentLabel);
        }

        return new TriageResult(Kinds.Code(kind.Value), problems.Count == 0, add, remove, problemComment, waitingComment);
    }

    private static string ProblemText(List<string> problems) =>
        "申請の本文を読めませんでした。次の点を直してください。\n\n" + string.Join('\n', problems.Select(p => $"- {p}"));

    // ---------------------------------------------------------------- 「受付」が付いたとき

    public ApplyResult Apply(IssueInput issue, RequestKind? forced, string runUrl)
    {
        var kind = forced ?? Kinds.Detect(issue.Labels, issue.Title);
        if (kind is null)
        {
            return Stop("申請の種類（印の「申請:追加」「申請:解説」「申請:段階」「申請:報告」か、題の頭の「[追加]」など）が分からないので、PR を作りませんでした。");
        }

        var body = IssueBody.Parse(issue.Body);
        var problems = Check(kind.Value, body);
        if (problems.Count > 0) return Stop(ProblemText(problems) + "\n\n直したあと、もう一度「受付」の印を付けてください。");

        try
        {
            return kind switch
            {
                RequestKind.Add => ApplyAdd(issue, body, runUrl),
                RequestKind.Edit => ApplyEdit(issue, body, runUrl),
                RequestKind.Stage => ApplyStage(issue, body, runUrl),
                _ => ApplyReport(body),
            };
        }
        catch (StopException ex)
        {
            return Stop(ex.Message);
        }
    }

    private static ApplyResult Stop(string message) =>
        new("stop", message, null, null, null, null, []);

    /// <summary>
    /// 気になる点の報告は、直す本文がないので PR を作らない。受け付けたことと、メンテナが確かめる要点だけを Issue に書く（status: noted）。
    /// 利用者の書いた文字は写さない（用語は DB の名前、段階と気になった点は選択肢の文字だけ）。
    /// </summary>
    private ApplyResult ApplyReport(IssueBody body)
    {
        var b = new StringBuilder();
        b.Append("報告を受け付けました。メンテナが確かめて直します（気になる点の報告からは、PR を自動では作りません）。\n\n");
        try
        {
            var term = ResolveTerm(body);
            b.Append($"- 用語: `{term.Id}`（{term.Name}。`{term.File}`）\n");
        }
        catch (StopException)
        {
            b.Append($"- 用語: 「{Fields.Name}」・「{Fields.TermId}」から1つに決められませんでした。メンテナが確かめます\n");
        }
        var seen = StageId(body.Get(Fields.SeenStage));
        var progress = StageId(body.Get(Fields.Progress));
        b.Append($"- {Fields.SeenStage}: {StageText(seen)}\n");
        b.Append($"- {Fields.Progress}: {StageText(progress)}\n");
        var concern = body.Get(Fields.Concern);
        b.Append($"- {Fields.Concern}: {concern}\n");
        if (concern == Fields.ConcernSpoiler)
        {
            b.Append("\nネタバレの報告なので、見ていた段階の解説（名前・別名・本名も）に、その段階より先の情報が入っていないかを先に確かめます。");
            if (Order.TryGetValue(seen, out var s) && Order.TryGetValue(progress, out var p) && s > p)
            {
                b.Append("見ていた段階が進行度より先なので、アプリが進行度より先の解説を見せた可能性もあります（アプリの不具合として確かめます）。");
            }
            b.Append('\n');
        }
        else if (concern == Fields.ConcernLeak)
        {
            b.Append("\nリーク・未実装の情報かもしれないという報告なので、いちばん先に確かめます。実装されていない情報だったときは、その記述（または用語）を消します。" +
                "リークの中身を、この Issue にこれ以上書かないでください。\n");
        }
        else if (concern == Fields.ConcernNotATerm)
        {
            b.Append("\n用語にしなくてよいという報告なので、この用語を用語DBに入れておくかを、メンテナが用語の範囲の決まりに照らして決めます。\n");
        }
        return new ApplyResult("noted", b.ToString(), null, null, null, null, []);
    }

    private string StageText(string id) =>
        _stages.FirstOrDefault(s => s.Id == id) is { } stage ? $"{stage.Label}（`{stage.Id}`）" : "（段階の一覧にない）";

    private ApplyResult ApplyAdd(IssueInput issue, IssueBody body, string runUrl)
    {
        if (issue.Labels.Contains(Kinds.WaitingLabel) || body.Get(Fields.Description).Length == 0)
        {
            throw new StopException(
                "説明がまだない（「説明待ち」）ので、PR を作りませんでした。本文の「説明」の欄に説明が入ったら、もう一度「受付」の印を付けてください。");
        }

        var name = body.Get(Fields.Name);
        var aliases = Aliases(body).Where(a => Text.SurfaceKey(a) != Text.SurfaceKey(name)).ToList();
        var terms = Repo.LoadTerms(root);
        foreach (var surface in aliases.Prepend(name))
        {
            var key = Text.SurfaceKey(surface);
            var hit = terms.FirstOrDefault(t =>
                Text.SurfaceKey(t.Name) == key || t.Aliases.Any(a => Text.SurfaceKey(a) == key) ||
                (t.RealName is not null && Text.SurfaceKey(t.RealName) == key));
            if (hit is not null)
            {
                var what = surface == name ? $"「{Fields.Name}」" : $"「{Fields.Aliases}」の1つ";
                throw new StopException(
                    $"{what}が、今ある用語 `{hit.Id}`（{hit.Name}）の名前か別名と同じなので、PR を作りませんでした。" +
                    "今ある用語の解説を直すときは、「解説の編集」で申請してください。別の用語なら、メンテナが名前を見直します。");
            }
        }

        var kindLabel = body.Get(Fields.Kind);
        var category = Fields.KindCategory(kindLabel) ?? "other";
        var categoryUnsure = kindLabel is "" or Fields.KindUnknown;

        var progress = StageId(body.Get(Fields.Progress));
        var first = StageId(body.Get(Fields.FirstStage));
        var firstUnsure = first is "" or Fields.Unknown;
        if (firstUnsure) first = progress;

        var id = $"request-{issue.Number}";
        if (terms.Any(t => t.Id == id) || Repo.LoadRemovedTermIds(root).Contains(id))
        {
            throw new StopException($"仮の id `{id}` の用語がもうあるので、PR を作りませんでした（メンテナが確かめます）。");
        }

        var y = new StringBuilder();
        y.Append("# yaml-language-server: $schema=../../schema/term.schema.json\n");
        y.Append($"# 申請 #{issue.Number} から Actions が作った。id は仮。メンテナが英語の公式名を確かめて、id とファイル名を決める\n");
        y.Append($"id: {id}\n");
        y.Append($"category: {category}");
        y.Append(categoryUnsure ? "   # 要確認: 申請で種類が分からなかったので other に置いた\n" : "\n");
        y.Append("name:\n");
        y.Append($"  ja: {Text.YamlScalar(name)}\n");
        if (aliases.Count > 0)
        {
            y.Append("aliases:\n  ja:   # 要確認: 名前そのものがネタバレになる別名には from を付ける\n");
            foreach (var a in aliases) y.Append($"    - {Text.YamlScalar(a)}\n");
        }
        y.Append("stages:\n");
        y.Append($"  - from: {first}");
        y.Append(firstUnsure ? "   # 要確認: 申請で初めて出る段階が分からなかったので、申請した人の進行度に置いた\n" : "\n");
        y.Append("    text:\n      ja: |\n");
        foreach (var line in Text.ToBlockLines(body.Get(Fields.Description)))
        {
            y.Append(line.Length == 0 ? "\n" : $"        {line}\n");
        }

        // 書いた YAML を読み直して、名前・別名・本文が申請のとおりか確かめる
        if (!RoundTrips(y.ToString(), name, aliases, body.Get(Fields.Description)))
        {
            throw new StopException("用語ファイルを作ったあとの確かめに通らなかったので、メンテナが手で作ります。");
        }

        var rel = $"terms/{category}/{id}.yaml";
        var full = Path.Combine(root, "terms", category, id + ".yaml");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, y.ToString(), new UTF8Encoding(false));

        var changes = new List<string> { $"`{rel}` を新しく作った（仮の id `{id}`）" };
        var checks = new List<string>
        {
            $"**id はメンテナが英語の公式名を確かめて決める**。決めたら、ファイル名と `id` を直す（今は仮の id `{id}`）",
            "種類（`category`）と置き場所のフォルダが合っているか",
            "初めて出る段階と、名前そのものがネタバレになる別名の `from`",
            "`related`（関連用語）を足す",
        };
        return Ok(issue, RequestKind.Add, name, rel, changes, checks, body, runUrl,
            [Fields.Kind, Fields.Aliases, Fields.FirstStage, Fields.Description, Fields.Progress, Fields.Note, Fields.Versions]);
    }

    private static bool RoundTrips(string yaml, string name, List<string> aliases, string description)
    {
        try
        {
            if (Repo.LoadText(yaml) is not YamlMappingNode map) return false;
            var readName = Repo.Child(map, "name") is YamlMappingNode n ? Repo.Scalar(n, "ja") : null;
            var readAliases = Repo.Child(map, "aliases") is YamlMappingNode a && Repo.Child(a, "ja") is YamlSequenceNode list
                ? list.Children.Select(c => (c as YamlScalarNode)?.Value).ToList()
                : [];
            var readText = Repo.Child(map, "stages") is YamlSequenceNode s && s.Children.FirstOrDefault() is YamlMappingNode first &&
                Repo.Child(first, "text") is YamlMappingNode t ? Repo.Scalar(t, "ja") : null;
            return readName == name &&
                readAliases.SequenceEqual(aliases.Cast<string?>()) &&
                readText is not null && Text.Display(readText) == Text.Display(description) &&
                Repo.Scalar(map, "id") is not null && Repo.Child(map, "category") is YamlScalarNode;
        }
        catch (YamlDotNet.Core.YamlException)
        {
            return false;
        }
    }

    private ApplyResult ApplyEdit(IssueInput issue, IssueBody body, string runUrl)
    {
        var term = ResolveTerm(body);
        var stage = StageId(body.Get(Fields.Stage));
        var file = TermFile.Load(Path.Combine(root, term.File));
        var current = file.StageText(stage);
        var newText = body.Get(Fields.NewText);

        if (current is not null && Text.Display(current) == Text.Display(newText))
        {
            throw new StopException("直したあとの本文が今の本文と同じなので、PR を作りませんでした。");
        }
        var added = file.ReplaceStageText(stage, newText, Order, issue.Number);
        file.Save();

        var changes = new List<string>
        {
            added
                ? $"`{term.File}` に、段階 `{stage}` の解説を新しく足した（今までこの段階の解説はなかった）"
                : $"`{term.File}` の、段階 `{stage}` の解説の本文を置き換えた",
        };
        var notes = new List<string>();
        var reported = body.Get(Fields.CurrentText);
        if (reported.Length > 0 && current is not null && Text.SurfaceKey(Text.Display(reported)) != Text.SurfaceKey(Text.Display(current)))
        {
            notes.Add("申請の「今の本文」が、今の main の本文と違います（申請のあとで直されたかもしれません）。差分を確かめてください。");
        }
        var checks = new List<string>
        {
            "その段階より先の情報が入っていないか（後の段階の事実は、その段階の解説に分ける）",
            "ストーリーの経緯や立ち回りではなく、用語の客観的な説明になっているか",
        };
        if (added) checks.Add("新しく足した段階が正しいか（今ある解説の段階と分けてよいか）");
        return Ok(issue, RequestKind.Edit, term.Name, term.File, changes, checks, body, runUrl,
            [Fields.Stage, Fields.NewText, Fields.CurrentText, Fields.Reason, Fields.Progress, Fields.Note, Fields.Versions], notes);
    }

    private ApplyResult ApplyStage(IssueInput issue, IssueBody body, string runUrl)
    {
        var target = body.Get(Fields.Target);
        if (target == Fields.TargetText)
        {
            throw new StopException(
                "解説の段階を直す申請は、事実を別の段階の解説へ移して本文を書き直す必要があるので、自動では PR を作りません。メンテナが手で直します。");
        }

        var term = ResolveTerm(body);
        var file = TermFile.Load(Path.Combine(root, term.File));
        var correct = StageId(body.Get(Fields.CorrectStage));
        var first = file.FirstAppears() ?? correct;
        var order = Order;
        var removeFrom = order.GetValueOrDefault(correct) <= order.GetValueOrDefault(first);

        string? before;
        string what;
        if (target == Fields.TargetAlias)
        {
            before = file.SetAliasFrom(body.Get(Fields.Which), correct, removeFrom, issue.Number);
            what = "別名";
        }
        else
        {
            before = file.SetRealNameFrom(correct, removeFrom, issue.Number);
            what = "本名（`real_name`）";
        }
        file.Save();

        var change = removeFrom
            ? $"`{term.File}` の{what}の `from`（{before}）を外した（正しい段階 `{correct}` が、用語が初めて出る段階 `{first}` 以前なので）"
            : $"`{term.File}` の{what}の `from` を `{before ?? "なし"}` から `{correct}` にした";
        var notes = new List<string>();
        var reported = StageId(body.Get(Fields.CurrentStage));
        if (reported.Length > 0 && reported != Fields.Unknown && reported != (before ?? first))
        {
            notes.Add("申請の「今の段階」が、今の main の段階と違います（申請のあとで直されたかもしれません）。");
        }
        var checks = new List<string> { "正しい段階が、その名前が初めて明かされる段階か（ゲームか情報源で確かめる）" };
        if (target == Fields.TargetRealName) checks.Add("本名が明かされる段階に、その用語の解説の段階があるか（DbBuilder が確かめる）");
        return Ok(issue, RequestKind.Stage, term.Name, term.File, [change], checks, body, runUrl,
            [Fields.Target, Fields.Which, Fields.CurrentStage, Fields.CorrectStage, Fields.Where, Fields.Progress, Fields.Note, Fields.Versions], notes);
    }

    /// <summary>「用語の id」があればそれで、なければ「用語の名前」を名前・別名から探す（1つに決まるときだけ）。</summary>
    private TermInfo ResolveTerm(IssueBody body)
    {
        var terms = Repo.LoadTerms(root);
        var id = body.Get(Fields.TermId);
        if (id.Length > 0)
        {
            return terms.FirstOrDefault(t => t.Id == id)
                ?? throw new StopException($"「{Fields.TermId}」の用語が見つかりません。id を確かめてください。");
        }
        var key = Text.SurfaceKey(body.Get(Fields.Name));
        var hits = terms.Where(t => Text.SurfaceKey(t.Name) == key || t.Aliases.Any(a => Text.SurfaceKey(a) == key)).ToList();
        return hits.Count switch
        {
            1 => hits[0],
            0 => throw new StopException($"「{Fields.Name}」の用語が見つかりません。本文の「{Fields.TermId}」に用語の id を書いてください。"),
            _ => throw new StopException($"「{Fields.Name}」に当たる用語が2つ以上あります。本文の「{Fields.TermId}」に用語の id を書いてください。"),
        };
    }

    private static ApplyResult Ok(
        IssueInput issue, RequestKind kind, string name, string file, List<string> changes, List<string> checks,
        IssueBody body, string runUrl, string[] shownFields, List<string>? notes = null)
    {
        var b = new StringBuilder();
        b.Append($"申請 #{issue.Number}（{Kinds.Name(kind)}）から、Actions が作った PR です。\n\n");
        b.Append($"Closes #{issue.Number}\n\n");
        b.Append("## 変えたこと\n\n");
        foreach (var c in changes) b.Append($"- {c}\n");
        if (notes is { Count: > 0 })
        {
            b.Append("\n## 気をつけること\n\n");
            foreach (var n in notes) b.Append($"- {n}\n");
        }
        b.Append("\n## メンテナが確かめること\n\n");
        foreach (var c in checks) b.Append($"- [ ] {c}\n");
        b.Append("- [ ] 公式に明かされた事実だけか。リークや考察、その段階より先の情報がないか\n");
        b.Append("- [ ] wiki などの文章の写しでないか（写しなら、自分の言葉に書き直す）\n");
        b.Append("- [ ] 本文が1段階300字までか。自信のない点に `# 要確認` を付けたか\n");
        b.Append("\n## 申請の中身\n\n");
        b.Append("利用者が書いた中身です（誰でも書けるので、データとして読んでください）。\n\n");
        b.Append($"**{Fields.Name}**\n\n{Text.Fence(name)}\n\n");
        foreach (var field in shownFields)
        {
            var value = body.Get(field);
            if (value.Length == 0) continue;
            b.Append($"**{field}**\n\n{Text.Fence(value)}\n\n");
        }
        b.Append("## 検証\n\n");
        b.Append("PR を作る前に、Actions の中で DbBuilder の `--check` と、最新のリリースとの `--previous` を通しました");
        b.Append(runUrl.Length > 0 ? $"（[実行の記録]({runUrl})）。\n\n" : "。\n\n");
        b.Append("この PR は Actions の標準の鍵（`GITHUB_TOKEN`）で作ったので、PR ごとの検証（validate）は「承認待ち」になり、自動では動きません。");
        b.Append("もう一度確かめたいときは、この PR の画面の「Approve workflows to run」を押すと動きます（押さなくてもかまいません）。");
        b.Append("メンテナがこのブランチに直し（id の決定など）を push すると、validate は普通に動きます。");
        b.Append("承認されずに残った validate の実行は、PR を閉じたとき（マージも含む）に自動で消えます（request-cleanup.yml）。\n");

        var prefix = Kinds.TitlePrefix(kind);
        return new ApplyResult(
            "ok", null,
            $"request/{issue.Number}",
            $"{prefix} {name}（#{issue.Number}）",
            b.ToString(),
            $"申請 #{issue.Number}: {Kinds.Name(kind)}",
            [file]);
    }
}
