using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RequestTool;

internal static partial class Text
{
    /// <summary>本文の1行の長さの目安（今の用語ファイルに合わせる）。</summary>
    public const int WrapWidth = 40;

    /// <summary>
    /// 誰でも書ける文字列から、YAML や画面で困る文字を取り除く。
    /// 改行は \n にそろえ、制御文字（改行を除く）・向きを変える文字・ゼロ幅の文字・壊れたサロゲートを消す。タブは空白にする。
    /// </summary>
    public static string Sanitize(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var s = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    sb.Append(c).Append(s[i + 1]);
                    i++;
                }
                continue;
            }
            if (char.IsLowSurrogate(c)) continue;
            if (c == '\n') { sb.Append(c); continue; }
            if (c == '\t') { sb.Append(' '); continue; }
            if (char.IsControl(c)) continue;
            if (c is '\uFEFF' or '\uFFFE' or '\uFFFF') continue;
            if (c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u200E' or '\u200F') continue;
            // \u30BC\u30ED\u5E45\u306E\u6587\u5B57\uFF08Google \u30D5\u30A9\u30FC\u30E0\u306E Apps Script \u306F\u3001\u901A\u77E5\u3092\u9632\u3050\u305F\u3081 \uFF20 \u306E\u3042\u3068\u306B U+200B \u3092\u5165\u308C\u308B\uFF09
            if (c is '\u200B' or '\u200C' or '\u200D' or '\u2060') continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>見た目の文字数（改行は数えない）。DbBuilder の TextUtil.Length と同じ数え方。</summary>
    public static int Length(string text) => new StringInfo(text.Replace("\n", "")).LengthInTextElements;

    /// <summary>表記を比べるための文字列。DbBuilder の Rules.SurfaceKey と同じ（全角・半角、空白、英字の大小を無視）。</summary>
    public static string SurfaceKey(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (!char.IsWhiteSpace(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>
    /// 本文を、用語ファイルの解説（ja: | の下）に書く行にする。
    /// 1つの改行は画面ではつながるので、段落ごとにつなげてから WrapWidth で折り返す。空行（段落の区切り）は残す。
    /// 英数字の途中では折り返さない（画面で空白が入るため。CONTRIBUTING.md の「本文の改行」）。
    /// </summary>
    public static List<string> ToBlockLines(string text)
    {
        var result = new List<string>();
        foreach (var paragraph in Paragraphs(text))
        {
            if (result.Count > 0) result.Add("");
            result.AddRange(Wrap(paragraph, WrapWidth));
        }
        return result;
    }

    /// <summary>DbBuilder の TextUtil.ToDisplay（ja）と同じつなげ方で、段落の一覧にする。</summary>
    public static List<string> Paragraphs(string text)
    {
        var paragraphs = new List<string>();
        var current = new StringBuilder();
        foreach (var raw in Sanitize(text).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (current.Length > 0)
                {
                    paragraphs.Add(current.ToString());
                    current.Clear();
                }
                continue;
            }
            if (current.Length > 0 && char.IsAsciiLetterOrDigit(current[^1]) && char.IsAsciiLetterOrDigit(line[0]))
            {
                current.Append(' ');
            }
            current.Append(line);
        }
        if (current.Length > 0) paragraphs.Add(current.ToString());
        return paragraphs;
    }

    /// <summary>画面に出るときの文章（比べるため）。</summary>
    public static string Display(string text) => string.Join('\n', Paragraphs(text));

    private static IEnumerable<string> Wrap(string paragraph, int width)
    {
        var elements = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(paragraph);
        while (e.MoveNext()) elements.Add((string)e.Current);

        var start = 0;
        while (start < elements.Count)
        {
            if (elements.Count - start <= width)
            {
                yield return Join(elements, start, elements.Count).Trim();
                yield break;
            }

            // 手前へ向かって折り返せる位置を探す。なければ、後ろへ向かって探す（長い英単語など）
            (int LineEnd, int Next)? found = null;
            for (var b = start + width; b > start && found is null; b--) found = BreakAt(elements, start, b);
            for (var b = start + width + 1; b < elements.Count && found is null; b++) found = BreakAt(elements, start, b);
            if (found is not { } at)
            {
                yield return Join(elements, start, elements.Count).Trim();
                yield break;
            }
            yield return Join(elements, start, at.LineEnd);
            start = at.Next;
        }
    }

    /// <summary>
    /// elements[b] の前で折り返せるか。折り返しても画面の文章が変わらない位置だけ認める
    /// （DbBuilder は行をつなぐとき、両側が英数字なら空白を1つ入れ、それ以外は詰める）。
    /// 認めるなら、行の終わり（含まない）と次の行の始まりを返す。
    /// </summary>
    private static (int LineEnd, int Next)? BreakAt(List<string> e, int start, int b)
    {
        var left = b - 1;
        while (left >= start && e[left] == " ") left--;
        var right = b;
        while (right < e.Count && e[right] == " ") right++;
        if (left < start || right >= e.Count) return null;

        var spaces = right - left - 1;
        var ok = spaces switch
        {
            // 英数字や Ver.2.1 の途中、句読点や閉じかっこの前では折り返さない
            0 => !(IsWordChar(e[left]) && IsWordChar(e[right])) && !NoLineStart.Contains(e[right]),
            1 => IsAsciiAlnum(e[left]) && IsAsciiAlnum(e[right]),   // 空白1つは、つなぐときに戻る
            _ => false,
        };
        return ok ? (left + 1, right) : null;
    }

    private const string NoLineStart = "。、，．・：；？！」』）］｝〉》】〕ー…‥ぁぃぅぇぉっゃゅょァィゥェォッャュョ";

    private static bool IsAsciiAlnum(string element) => element.Length == 1 && char.IsAsciiLetterOrDigit(element[0]);

    private static bool IsWordChar(string element) => element.Length == 1 && (char.IsAsciiLetterOrDigit(element[0]) || element[0] is '.' or '_' or '-' or '%');

    private static string Join(List<string> elements, int from, int to)
    {
        var sb = new StringBuilder();
        for (var i = from; i < to; i++) sb.Append(elements[i]);
        return sb.ToString();
    }

    /// <summary>
    /// YAML の1行の値。安全なときだけそのまま書き、それ以外は二重引用符で囲む。
    /// </summary>
    public static string YamlScalar(string value)
    {
        if (PlainSafe().IsMatch(value) && !value.Contains(": ") && !value.Contains(" #") && !value.EndsWith(':') &&
            !LooksTyped().IsMatch(value))
        {
            return value;
        }
        var sb = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }

    // 先頭が記号でなく、前後に空白がなく、YAML の特別な記号を含まない
    [GeneratedRegex(@"^[^\s\-?:,\[\]{}#&*!|>'""%@`][^\n""'\\{}\[\],&*!|>%@`]*(?<!\s)$")]
    private static partial Regex PlainSafe();

    // 真偽値・null・数として読まれうる値
    [GeneratedRegex(@"^(?i:true|false|yes|no|on|off|y|n|null|~|[-+]?[0-9][0-9_.,:eE+-]*|\.inf|\.nan)$")]
    private static partial Regex LooksTyped();

    /// <summary>
    /// Markdown のコードブロックで囲む。中身にある ` の連なりより長い囲みにするので、中身から抜け出せない。
    /// 中身の @ や # はコードブロックの中では通知・リンクにならない。
    /// </summary>
    public static string Fence(string content)
    {
        var longest = 0;
        var run = 0;
        foreach (var c in content)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        var fence = new string('`', Math.Max(3, longest + 1));
        return $"{fence}text\n{content.TrimEnd()}\n{fence}";
    }
}
