using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace RequestTool;

/// <summary>申請をそのまま PR にできないとき（理由は Issue に書く）。</summary>
internal sealed class StopException(string message) : Exception(message);

/// <summary>
/// 今ある用語ファイルを、行の単位で直す（コメントと並びをそのまま残すため）。
/// 直す場所は YamlDotNet で読んだ位置で探し、直したあとにもう一度読んで、思ったとおりに変わったかを確かめる。
/// 形が思っていたのと違うときは、直さずに止める（メンテナが手で直す）。
/// </summary>
internal sealed partial class TermFile
{
    public string FullPath { get; }
    public List<string> Lines { get; }
    private readonly string _newline;
    private readonly bool _finalNewline;

    private TermFile(string fullPath, string text)
    {
        FullPath = fullPath;
        _newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var normalized = text.Replace("\r\n", "\n");
        _finalNewline = normalized.EndsWith('\n');
        if (_finalNewline) normalized = normalized[..^1];
        Lines = [.. normalized.Split('\n')];
    }

    public static TermFile Load(string fullPath) => new(fullPath, File.ReadAllText(fullPath, Encoding.UTF8));

    public string Content => string.Join(_newline, Lines) + (_finalNewline ? _newline : "");

    public YamlMappingNode Parse()
    {
        try
        {
            return Repo.LoadText(string.Join('\n', Lines)) as YamlMappingNode
                ?? throw new StopException("用語ファイルの形が思っていたのと違うので、メンテナが手で直します");
        }
        catch (YamlException)
        {
            throw new StopException("用語ファイルを読めなかったので、メンテナが手で直します");
        }
    }

    public void Save() => File.WriteAllText(FullPath, Content, new UTF8Encoding(false));

    private static int Line(Mark mark) => (int)mark.Line - 1;
    private static int Col(Mark mark) => (int)mark.Column - 1;
    private static string Spaces(int n) => new(' ', n);
    private static bool Blank(string line) => line.Trim().Length == 0;
    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

    [GeneratedRegex(@"^\s*ja:\s*\|\s*(#.*)?$")]
    private static partial Regex LiteralKeyLine();

    /// <summary>今の本文（その段階の解説）。なければ null。</summary>
    public string? StageText(string stageId)
    {
        var item = FindStage(Parse(), stageId);
        return item is not null && Repo.Child(item, "text") is YamlMappingNode t ? Repo.Scalar(t, "ja") : null;
    }

    private static YamlMappingNode? FindStage(YamlMappingNode root, string stageId)
    {
        if (Repo.Child(root, "stages") is not YamlSequenceNode seq) return null;
        return seq.Children.OfType<YamlMappingNode>().FirstOrDefault(m => Repo.Scalar(m, "from") == stageId);
    }

    /// <summary>
    /// 段階の本文を置き換える。その段階の解説がなければ、段階の順の位置に新しく足す。
    /// 戻り値は、足したなら true。
    /// </summary>
    public bool ReplaceStageText(string stageId, string newText, IReadOnlyDictionary<string, int> order, int issue)
    {
        var root = Parse();
        if (Repo.Child(root, "stages") is not YamlSequenceNode seq || seq.Style == SequenceStyle.Flow || seq.Children.Count == 0)
        {
            throw new StopException("用語ファイルの stages の形が思っていたのと違うので、メンテナが手で直します");
        }
        var items = seq.Children.OfType<YamlMappingNode>().ToList();
        var block = Text.ToBlockLines(newText);
        var added = false;

        if (FindStage(root, stageId) is { } item)
        {
            if (Repo.Child(item, "text") is not YamlMappingNode textMap || Repo.KeyNode(textMap, "ja") is not { } jaKey ||
                Repo.Child(textMap, "ja") is not YamlScalarNode jaValue || jaValue.Style != ScalarStyle.Literal ||
                !LiteralKeyLine().IsMatch(Lines[Line(jaKey.Start)]))
            {
                throw new StopException("この段階の本文の書き方が思っていたのと違うので、メンテナが手で直します");
            }
            var keyLine = Line(jaKey.Start);
            var keyIndent = Col(jaKey.Start);
            var last = keyLine;
            for (var i = keyLine + 1; i < Lines.Count && (Blank(Lines[i]) || Indent(Lines[i]) > keyIndent); i++)
            {
                if (!Blank(Lines[i])) last = i;
            }
            Lines.RemoveRange(keyLine + 1, last - keyLine);
            Lines.InsertRange(keyLine + 1, block.Select(l => l.Length == 0 ? "" : Spaces(keyIndent + 2) + l));
        }
        else
        {
            var itemIndent = Col(items[0].Start);
            var dashIndent = itemIndent - 2;
            if (dashIndent < 0 || !Lines[Line(items[0].Start)].AsSpan(dashIndent).StartsWith("- "))
            {
                throw new StopException("用語ファイルの stages の形が思っていたのと違うので、メンテナが手で直します");
            }
            var newOrder = order[stageId];
            var next = items.FirstOrDefault(m => order.GetValueOrDefault(Repo.Scalar(m, "from") ?? "", int.MaxValue) > newOrder);
            int insertAt;
            if (next is not null)
            {
                insertAt = Line(next.Start);
            }
            else
            {
                var keys = root.Children.Keys.OfType<YamlScalarNode>().ToList();
                var index = keys.FindIndex(k => k.Value == "stages");
                insertAt = index + 1 < keys.Count ? Line(keys[index + 1].Start) : Lines.Count;
                // 次の項目の前の空行と、行頭のコメント（次の項目のもの）は飛ばす
                while (insertAt > 0 && (Blank(Lines[insertAt - 1]) || Lines[insertAt - 1].StartsWith('#'))) insertAt--;
            }
            var entry = new List<string>
            {
                $"{Spaces(dashIndent)}- from: {stageId}   # 申請 #{issue} で足した",
                $"{Spaces(itemIndent)}text:",
                $"{Spaces(itemIndent + 2)}ja: |",
            };
            entry.AddRange(block.Select(l => l.Length == 0 ? "" : Spaces(itemIndent + 4) + l));
            Lines.InsertRange(insertAt, entry);
            added = true;
        }

        // 直したあとを読み直して確かめる
        var after = StageText(stageId);
        if (after is null || Text.Display(after) != Text.Display(newText))
        {
            throw new StopException("本文を置き換えたあとの確かめに通らなかったので、メンテナが手で直します");
        }
        return added;
    }

    /// <summary>用語が初めて出る段階（first_appears、なければ最初の解説の段階）。</summary>
    public string? FirstAppears()
    {
        var root = Parse();
        if (Repo.Scalar(root, "first_appears") is { } fa) return fa;
        return Repo.Child(root, "stages") is YamlSequenceNode seq
            ? seq.Children.OfType<YamlMappingNode>().Select(m => Repo.Scalar(m, "from")).FirstOrDefault()
            : null;
    }

    /// <summary>別名（ja）の from を直す。newStage が用語の初めて出る段階以前なら、from を外す。戻り値は前の from。</summary>
    public string? SetAliasFrom(string which, string newStage, bool removeFrom, int issue)
    {
        var root = Parse();
        if (Repo.Child(root, "aliases") is not YamlMappingNode am || Repo.Child(am, "ja") is not YamlSequenceNode list)
        {
            throw new StopException("この用語には別名がありません。「どれを」の欄の別名を確かめてください");
        }
        var key = Text.SurfaceKey(which);
        var item = list.Children.FirstOrDefault(n => n switch
        {
            YamlScalarNode s => Text.SurfaceKey(s.Value ?? "") == key,
            YamlMappingNode m => Text.SurfaceKey(Repo.Scalar(m, "text") ?? "") == key,
            _ => false,
        }) ?? throw new StopException("「どれを」の欄の別名が、この用語の別名に見つかりません");

        string? before;
        if (item is YamlScalarNode scalar)
        {
            before = null;
            if (removeFrom) throw new StopException("この別名は、もう用語が初めて出る段階から出ています（直すところがありません）");
            ToMappingWithFrom(scalar, "- ", newStage, issue);
        }
        else
        {
            before = SetFromInMapping((YamlMappingNode)item, newStage, removeFrom, issue);
        }

        var check = Parse();
        var after = (Repo.Child(check, "aliases") as YamlMappingNode) is { } am2 && Repo.Child(am2, "ja") is YamlSequenceNode l2
            ? l2.Children.OfType<YamlMappingNode>().FirstOrDefault(m => Text.SurfaceKey(Repo.Scalar(m, "text") ?? "") == key)
            : null;
        var ok = removeFrom
            ? after is null || Repo.Child(after, "from") is null
            : after is not null && Repo.Scalar(after, "from") == newStage;
        if (!ok) throw new StopException("別名を直したあとの確かめに通らなかったので、メンテナが手で直します");
        return before;
    }

    /// <summary>本名（ja）の from を直す。戻り値は前の from。</summary>
    public string? SetRealNameFrom(string newStage, bool removeFrom, int issue)
    {
        var root = Parse();
        if (Repo.Child(root, "real_name") is not YamlMappingNode rm || Repo.KeyNode(rm, "ja") is not { } jaKey || Repo.Child(rm, "ja") is not { } value)
        {
            throw new StopException("この用語には本名がありません");
        }

        string? before;
        if (value is YamlScalarNode scalar)
        {
            before = null;
            if (removeFrom) throw new StopException("この本名は、もう用語が初めて出る段階から明かされています（直すところがありません）");
            var line = Line(scalar.Start);
            if (Line(jaKey.Start) != line || Line(scalar.End) != line)
            {
                throw new StopException("本名の書き方が思っていたのと違うので、メンテナが手で直します");
            }
            var s = Lines[line];
            var source = s[Col(scalar.Start)..Col(scalar.End)];
            var rest = s[Col(scalar.End)..];
            var indent = Col(jaKey.Start) + 2;
            Lines[line] = s[..Col(scalar.Start)].TrimEnd();
            Lines.Insert(line + 1, $"{Spaces(indent)}text: {source}{rest}");
            Lines.Insert(line + 2, $"{Spaces(indent)}from: {newStage}   # 申請 #{issue} で足した");
        }
        else if (value is YamlMappingNode map)
        {
            before = SetFromInMapping(map, newStage, removeFrom, issue);
        }
        else
        {
            throw new StopException("本名の書き方が思っていたのと違うので、メンテナが手で直します");
        }

        var check = Parse();
        var after = Repo.Child(check, "real_name") is YamlMappingNode rm2 ? Repo.Child(rm2, "ja") : null;
        var ok = removeFrom
            ? after is YamlScalarNode || (after is YamlMappingNode a1 && Repo.Child(a1, "from") is null)
            : after is YamlMappingNode a2 && Repo.Scalar(a2, "from") == newStage;
        if (!ok) throw new StopException("本名を直したあとの確かめに通らなかったので、メンテナが手で直します");
        return before;
    }

    /// <summary>`- サム` を `- text: サム` と `from:` の2行にする。</summary>
    private void ToMappingWithFrom(YamlScalarNode scalar, string dash, string newStage, int issue)
    {
        var line = Line(scalar.Start);
        if (Line(scalar.End) != line || scalar.Style is ScalarStyle.Literal or ScalarStyle.Folded)
        {
            throw new StopException("別名の書き方が思っていたのと違うので、メンテナが手で直します");
        }
        var s = Lines[line];
        var start = Col(scalar.Start);
        if (start < dash.Length || s.Substring(start - dash.Length, dash.Length) != dash)
        {
            throw new StopException("別名の書き方が思っていたのと違うので、メンテナが手で直します");
        }
        var source = s[start..Col(scalar.End)];
        var rest = s[Col(scalar.End)..];
        Lines[line] = $"{s[..start]}text: {source}{rest}";
        Lines.Insert(line + 1, $"{Spaces(start)}from: {newStage}   # 申請 #{issue} で足した");
    }

    /// <summary>{ text, from } の形の from を直す（なければ足す。removeFrom なら外す）。戻り値は前の from。</summary>
    private string? SetFromInMapping(YamlMappingNode map, string newStage, bool removeFrom, int issue)
    {
        if (map.Style == MappingStyle.Flow)
        {
            throw new StopException("書き方が思っていたのと違う（{ } の形）ので、メンテナが手で直します");
        }
        var fromKey = Repo.KeyNode(map, "from");
        var before = Repo.Scalar(map, "from");
        if (fromKey is not null)
        {
            var line = Line(fromKey.Start);
            if (Repo.Child(map, "from") is not YamlScalarNode fv || Line(fv.End) != line)
            {
                throw new StopException("from の書き方が思っていたのと違うので、メンテナが手で直します");
            }
            if (removeFrom)
            {
                Lines.RemoveAt(line);
            }
            else
            {
                if (before == newStage) throw new StopException("今の段階と正しい段階が同じです（直すところがありません）");
                Lines[line] = $"{Spaces(Col(fromKey.Start))}from: {newStage}   # 申請 #{issue} で直した（前は {before}）";
            }
            return before;
        }

        if (removeFrom) throw new StopException("もう用語が初めて出る段階から出ています（直すところがありません）");
        var textKey = Repo.KeyNode(map, "text");
        if (textKey is null || Repo.Child(map, "text") is not YamlScalarNode tv || Line(tv.End) != Line(textKey.Start))
        {
            throw new StopException("書き方が思っていたのと違うので、メンテナが手で直します");
        }
        Lines.Insert(Line(textKey.Start) + 1, $"{Spaces(Col(textKey.Start))}from: {newStage}   # 申請 #{issue} で足した");
        return null;
    }
}
