using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace RequestTool;

/// <summary>
/// 用語の申請（GitHub の Issue）を扱うツール（docs/design.md の10章）。GitHub Actions の request.yml と stage-options.yml から呼ぶ。
/// Issue の本文は誰でも書けるデータとして扱う。命令として読まず、決まった欄の値だけを取り出して確かめる。
/// </summary>
internal static class Program
{
    private const string Usage = """
        使い方:
          RequestTool triage --issue-json <file> --out <フォルダ> [--root <フォルダ>]
              Issue が立った・直されたとき。本文を確かめ、付ける印・外す印・コメントを <out>/result.json に書く
          RequestTool apply --issue-json <file> --out <フォルダ> [--root <フォルダ>] [--run-url <URL>]
              「受付」が付いたとき。用語の YAML を作るか直し、<out>/result.json と <out>/pr-body.md を書く
              （気になる点の報告は PR にせず、status を noted にして、Issue に書くことを <out>/comment.md に書く）
          RequestTool stage-options [--root <フォルダ>]
              stages.yaml から、Issue のフォームの段階の選択肢と requests/stage-options.json を作り直す
          RequestTool fence <file>
              ファイルの中身を Markdown のコードブロックで囲んで表示する（Issue のコメントに貼るため）

        --issue-json の代わりに、--body <file> --kind add|edit|stage|report [--number <番号>] [--title <題>] [--labels <印,...>] でも渡せる（手元で試すため）
        """;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        var command = args[0];
        var opts = new Dictionary<string, string>(StringComparer.Ordinal);
        var positional = new List<string>();
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                if (i + 1 >= args.Length) return Fail($"{args[i]} の値がありません");
                opts[args[i]] = args[++i];
            }
            else
            {
                positional.Add(args[i]);
            }
        }

        var root = Path.GetFullPath(opts.GetValueOrDefault("--root") ?? FindRoot(Directory.GetCurrentDirectory()) ?? ".");
        if (!File.Exists(Path.Combine(root, "stages.yaml"))) return Fail("stages.yaml が見つかりません。--root で用語DBのフォルダを指定してください");

        switch (command)
        {
            case "triage":
            case "apply":
            {
                if (!opts.TryGetValue("--out", out var outDir)) return Fail("--out がありません");
                IssueInput issue;
                RequestKind? forced = null;
                try
                {
                    issue = ReadIssue(opts, out forced);
                }
                catch (Exception ex) when (ex is IOException or JsonException or FormatException or ArgumentException)
                {
                    return Fail($"Issue を読めません: {ex.Message}");
                }

                Directory.CreateDirectory(outDir);
                var requests = new Requests(root);
                if (command == "triage")
                {
                    var r = requests.Triage(issue, forced);
                    WriteJson(Path.Combine(outDir, "result.json"), w =>
                    {
                        w.WriteString("kind", r.Kind);
                        w.WriteBoolean("readable", r.Readable);
                        WriteArray(w, "add_labels", r.AddLabels);
                        WriteArray(w, "remove_labels", r.RemoveLabels);
                    });
                    WriteText(Path.Combine(outDir, "problem-comment.md"), r.ProblemComment);
                    WriteText(Path.Combine(outDir, "waiting-comment.md"), r.WaitingComment);
                    Console.WriteLine($"申請の種類: {r.Kind ?? "（申請ではない）"}、読めた: {r.Readable}、付ける印: {string.Join(",", r.AddLabels)}、外す印: {string.Join(",", r.RemoveLabels)}");
                }
                else
                {
                    var r = requests.Apply(issue, forced, opts.GetValueOrDefault("--run-url") ?? "");
                    WriteJson(Path.Combine(outDir, "result.json"), w =>
                    {
                        w.WriteString("status", r.Status);
                        w.WriteString("branch", r.Branch);
                        w.WriteString("pr_title", r.PrTitle);
                        w.WriteString("commit_message", r.CommitMessage);
                        WriteArray(w, "files", r.Files);
                    });
                    WriteText(Path.Combine(outDir, "comment.md"), r.Comment);
                    WriteText(Path.Combine(outDir, "pr-body.md"), r.PrBody);
                    // 利用者の書いた文字は表示しない（Actions のログの命令として読まれないように）
                    Console.WriteLine(r.Status switch
                    {
                        "ok" => $"PR にします: ブランチ {r.Branch}、ファイル {string.Join(", ", r.Files)}",
                        "noted" => "報告を受け付けます（PR は作らない。Issue に書くことは comment.md）",
                        _ => "PR にしません（理由は comment.md）",
                    });
                }
                return 0;
            }
            case "stage-options":
            {
                var changed = StageOptions.Update(root);
                Console.WriteLine(changed.Count == 0 ? "段階の選択肢は変わりませんでした" : "作り直しました: " + string.Join(", ", changed));
                return 0;
            }
            case "fence":
            {
                if (positional.Count != 1) return Fail("fence にはファイルを1つ渡してください");
                Console.WriteLine(Text.Fence(Text.Sanitize(File.ReadAllText(positional[0], Encoding.UTF8))));
                return 0;
            }
            default:
                return Fail($"知らないコマンドです: {command}");
        }
    }

    private static IssueInput ReadIssue(Dictionary<string, string> opts, out RequestKind? forced)
    {
        forced = null;
        if (opts.TryGetValue("--kind", out var k))
        {
            forced = Kinds.Parse(k) ?? throw new ArgumentException($"--kind に「{k}」は使えません（add、edit、stage、report）");
        }

        if (opts.TryGetValue("--issue-json", out var jsonPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(jsonPath));
            var root = doc.RootElement;
            var labels = new List<string>();
            if (root.TryGetProperty("labels", out var ls) && ls.ValueKind == JsonValueKind.Array)
            {
                foreach (var l in ls.EnumerateArray())
                {
                    if (l.ValueKind == JsonValueKind.String) labels.Add(l.GetString()!);
                    else if (l.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String) labels.Add(n.GetString()!);
                }
            }
            return new IssueInput(
                root.GetProperty("number").GetInt32(),
                Text.Sanitize(Str(root, "title")),
                Text.Sanitize(Str(root, "body")),
                labels);
        }

        if (!opts.TryGetValue("--body", out var bodyPath)) throw new ArgumentException("--issue-json か --body が要ります");
        return new IssueInput(
            int.Parse(opts.GetValueOrDefault("--number") ?? "0"),
            Text.Sanitize(opts.GetValueOrDefault("--title") ?? ""),
            Text.Sanitize(File.ReadAllText(bodyPath, Encoding.UTF8)),
            (opts.GetValueOrDefault("--labels") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static void WriteJson(string path, Action<Utf8JsonWriter> body)
    {
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using var stream = File.Create(path);
        using var w = new Utf8JsonWriter(stream, options);
        w.WriteStartObject();
        body(w);
        w.WriteEndObject();
    }

    private static void WriteArray(Utf8JsonWriter w, string name, IEnumerable<string> values)
    {
        w.WriteStartArray(name);
        foreach (var v in values) w.WriteStringValue(v);
        w.WriteEndArray();
    }

    /// <summary>中身がなければファイルを消す（ワークフローは、ファイルがあるかで決める）。</summary>
    private static void WriteText(string path, string? text)
    {
        if (text is null)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        File.WriteAllText(path, text.EndsWith('\n') ? text : text + "\n", new UTF8Encoding(false));
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine();
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "stages.yaml"))) return dir.FullName;
        }
        return null;
    }
}
