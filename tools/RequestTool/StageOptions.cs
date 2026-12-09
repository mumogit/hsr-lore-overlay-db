using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace RequestTool;

/// <summary>
/// 段階の選択肢を stages.yaml から作り直す。
/// - Issue のフォーム（.github/ISSUE_TEMPLATE/*.yml）の、目印の行のあいだの選択肢
/// - Google フォーム（メンテナの Apps Script）が読む一覧 requests/stage-options.json
/// </summary>
internal static class StageOptions
{
    public const string BeginMarker = "# 段階の選択肢ここから";
    public const string UnknownMarker = "分からないつき";
    public const string EndMarker = "# 段階の選択肢ここまで";
    public const string UnknownLabel = "分からない";
    public const string JsonFile = "requests/stage-options.json";
    public const string TemplateFolder = ".github/ISSUE_TEMPLATE";

    /// <summary>作り直して、変わったファイルの一覧を返す。</summary>
    public static List<string> Update(string root)
    {
        var stages = Repo.LoadStages(root);
        var changed = new List<string>();

        var folder = Path.Combine(root, TemplateFolder);
        if (Directory.Exists(folder))
        {
            foreach (var full in Directory.EnumerateFiles(folder, "*.yml").Order(StringComparer.Ordinal))
            {
                var before = File.ReadAllText(full, Encoding.UTF8);
                var after = Rewrite(before, stages);
                if (after == before) continue;
                File.WriteAllText(full, after, new UTF8Encoding(false));
                changed.Add(Path.GetRelativePath(root, full).Replace('\\', '/'));
            }
        }

        var json = Json(stages);
        var jsonPath = Path.Combine(root, JsonFile);
        if (!File.Exists(jsonPath) || File.ReadAllText(jsonPath, Encoding.UTF8) != json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
            File.WriteAllText(jsonPath, json, new UTF8Encoding(false));
            changed.Add(JsonFile);
        }
        return changed;
    }

    private static string Rewrite(string text, List<Stage> stages)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var output = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            output.Add(lines[i]);
            var t = lines[i].TrimStart();
            if (!t.StartsWith(BeginMarker, StringComparison.Ordinal)) continue;

            var indent = lines[i][..(lines[i].Length - t.Length)];
            var end = i + 1;
            while (end < lines.Length && !lines[end].TrimStart().StartsWith(EndMarker, StringComparison.Ordinal)) end++;
            if (end >= lines.Length) throw new InvalidDataException($"「{BeginMarker}」の行のあとに「{EndMarker}」の行がありません");

            foreach (var s in stages) output.Add($"{indent}- {Quote(s.Label)}");
            if (t.Contains(UnknownMarker)) output.Add($"{indent}- {Quote(UnknownLabel)}");
            i = end - 1;   // 次の周で「ここまで」の行を足す
        }
        return string.Join(newline, output);
    }

    /// <summary>選択肢は、いつも二重引用符で囲む（「」や（）が入っても読み違えないように）。</summary>
    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    public static string Json(List<Stage> stages)
    {
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, options))
        {
            w.WriteStartObject();
            w.WriteString("note", "stages.yaml から tools/RequestTool が作る。手で直さない。フォームの「段階」の欄の選択肢。Actions は答えの文字を label と突き合わせて id にする（label の作り方は docs/design.md の10章）");
            w.WriteString("unknown", UnknownLabel);
            w.WriteStartArray("stages");
            foreach (var s in stages)
            {
                w.WriteStartObject();
                w.WriteString("id", s.Id);
                w.WriteString("label", s.Label);
                w.WriteString("chapter", s.Chapter);
                w.WriteString("arc", s.Arc);
                w.WriteString("title", s.Title);
                w.WriteString("version", s.Version);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray()).Replace("\r\n", "\n") + "\n";
    }
}
