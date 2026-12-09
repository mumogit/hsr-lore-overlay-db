using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace RequestTool;

/// <summary>
/// stages.yaml の1項目。Label はフォームの選択肢の文字（<see cref="Repo.StageLabels"/>）。
/// </summary>
internal sealed record Stage(string Id, string Chapter, string Arc, string Title, string Version, int Order, string Label);

/// <summary>今ある用語（名前で探すためと、重なりを確かめるため）。</summary>
internal sealed record TermInfo(string Id, string File, string Category, string Name, List<string> Aliases, string? RealName);

internal static partial class Repo
{
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    public static partial Regex IdPattern();

    public static List<Stage> LoadStages(string root)
    {
        var items = new List<(string Id, string Chapter, string Arc, string Title, string Version)>();
        var yaml = Load(Path.Combine(root, "stages.yaml"));
        if (yaml is not YamlSequenceNode seq) throw new InvalidDataException("stages.yaml を読めません");
        foreach (var item in seq.Children.OfType<YamlMappingNode>())
        {
            var id = Scalar(item, "id");
            if (id is null) continue;
            items.Add((id, Ja(item, "chapter") ?? "", Ja(item, "arc") ?? "", Ja(item, "title") ?? "", Scalar(item, "version") ?? ""));
        }
        var labels = StageLabels(items.Select(s => (s.Chapter, s.Arc, s.Title)).ToList());
        return items.Select((s, i) => new Stage(s.Id, s.Chapter, s.Arc, s.Title, s.Version, i, labels[i])).ToList();
    }

    public const string InterludeChapter = "幕間";

    [GeneratedRegex("^第.+章$")]
    private static partial Regex NumberedChapter();

    /// <summary>
    /// 段階の選択肢の文字（アプリ・Google フォーム・Issue のフォームで同じ文字にする）。
    /// stages.yaml の chapter・arc・title と並び順だけで作る（アプリも ja.json の stages から同じ決まりで作る）。
    /// - 第〇章: `{arc} 第{n}節「{title}」`。n は、同じ chapter の中での並び順（1から）
    /// - 幕間: `{arc} 幕間{n}「{title}」`。n は、同じ arc の幕間の中での並び順（＝リリース順。1から）
    /// - それ以外（序章・終焉クエスト）: `{arc} {chapter}「{title}」`
    /// 章の名前と Ver. は入れない。同じ文字が2つできたら止める（選択肢から段階を決められなくなるため）。
    /// </summary>
    public static List<string> StageLabels(IReadOnlyList<(string Chapter, string Arc, string Title)> stages)
    {
        var sections = new Dictionary<string, int>();
        var interludes = new Dictionary<string, int>();
        var labels = new List<string>();
        foreach (var (chapter, arc, title) in stages)
        {
            string label;
            if (chapter == InterludeChapter)
            {
                var n = interludes[arc] = interludes.GetValueOrDefault(arc) + 1;
                label = $"{arc} 幕間{n}「{title}」";
            }
            else if (NumberedChapter().IsMatch(chapter))
            {
                var n = sections[chapter] = sections.GetValueOrDefault(chapter) + 1;
                label = $"{arc} 第{n}節「{title}」";
            }
            else
            {
                label = $"{arc} {chapter}「{title}」";
            }
            labels.Add(label);
        }
        var duplicates = labels.GroupBy(l => l).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
            throw new InvalidDataException($"段階の選択肢の文字が重なっています: {string.Join("、", duplicates)}（stages.yaml の arc・title を見直してください）");
        return labels;
    }

    public static List<TermInfo> LoadTerms(string root)
    {
        var terms = new List<TermInfo>();
        var folder = Path.Combine(root, "terms");
        foreach (var full in Directory.EnumerateFiles(folder, "*.yaml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            YamlNode? node;
            try { node = Load(full); }
            catch (Exception) { continue; }   // 壊れたファイルは DbBuilder が知らせる
            if (node is not YamlMappingNode map) continue;
            var id = Scalar(map, "id");
            var name = Ja(map, "name");
            if (id is null || name is null) continue;

            var aliases = new List<string>();
            if (Child(map, "aliases") is YamlMappingNode am && Child(am, "ja") is YamlSequenceNode list)
            {
                foreach (var a in list.Children)
                {
                    var text = a switch
                    {
                        YamlScalarNode s => s.Value,
                        YamlMappingNode m => Scalar(m, "text"),
                        _ => null,
                    };
                    if (!string.IsNullOrWhiteSpace(text)) aliases.Add(text.Trim());
                }
            }

            string? realName = null;
            if (Child(map, "real_name") is YamlMappingNode rm)
            {
                realName = Child(rm, "ja") switch
                {
                    YamlScalarNode s => s.Value,
                    YamlMappingNode m => Scalar(m, "text"),
                    _ => null,
                };
            }

            var rel = Path.GetRelativePath(root, full).Replace('\\', '/');
            terms.Add(new TermInfo(id, rel, Scalar(map, "category") ?? "", name.Trim(), aliases, realName?.Trim()));
        }
        return terms;
    }

    /// <summary>removed.yaml に書いた用語の id（使い直さないため）。</summary>
    public static HashSet<string> LoadRemovedTermIds(string root)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var path = Path.Combine(root, "removed.yaml");
        if (!File.Exists(path)) return ids;
        if (Load(path) is YamlSequenceNode seq)
        {
            foreach (var item in seq.Children.OfType<YamlMappingNode>())
            {
                if (Scalar(item, "kind") == "term" && Scalar(item, "id") is { } id) ids.Add(id);
            }
        }
        return ids;
    }

    public static YamlNode? Load(string path)
    {
        using var reader = new StreamReader(path);
        var stream = new YamlStream();
        stream.Load(reader);
        return stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode;
    }

    public static YamlNode? LoadText(string text)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(text));
        return stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode;
    }

    public static YamlNode? Child(YamlMappingNode map, string key)
    {
        foreach (var (k, v) in map.Children)
        {
            if (k is YamlScalarNode s && s.Value == key) return v;
        }
        return null;
    }

    public static YamlScalarNode? KeyNode(YamlMappingNode map, string key)
    {
        foreach (var k in map.Children.Keys)
        {
            if (k is YamlScalarNode s && s.Value == key) return s;
        }
        return null;
    }

    public static string? Scalar(YamlMappingNode map, string key) => (Child(map, key) as YamlScalarNode)?.Value;

    private static string? Ja(YamlMappingNode map, string key) =>
        Child(map, key) is YamlMappingNode m ? Scalar(m, "ja") : null;
}
