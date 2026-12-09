using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DbBuilder;

/// <summary>DBの決まりごと（docs/design.md）。</summary>
internal static partial class Rules
{
    public const string BaseLanguage = "ja";
    public static readonly string[] Languages = ["ja", "en", "ko", "zh-hans", "zh-hant"];
    public static readonly string[] Categories = ["character", "species", "faction", "place", "concept", "item", "event", "title", "other"];
    public static readonly string[] MatchModes = ["auto", "strict", "loose"];

    /// <summary>この文字数以下の表記は誤検出しやすいので警告する。</summary>
    public const int ShortSurfaceLength = 2;

    /// <summary>1段階の解説がこの文字数を超えたら警告する。</summary>
    public const int LongStageTextLength = 400;

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    public static partial Regex IdPattern();

    [GeneratedRegex("^[0-9]+\\.[0-9]+$")]
    public static partial Regex VersionPattern();

    /// <summary>db_version の形式。UTC の日時で桁数は固定なので、文字列の大小で新旧を比べられる。</summary>
    public const string DbVersionFormat = "yyyy.MM.dd.HHmm";

    public static bool IsDbVersion(string value) =>
        DbVersionPattern().IsMatch(value) &&
        DateTime.TryParseExact(value, DbVersionFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex("^[0-9]{4}\\.[0-9]{2}\\.[0-9]{2}\\.[0-9]{4}$")]
    private static partial Regex DbVersionPattern();

    /// <summary>removed.yaml の date の形（yyyy-MM-dd）。</summary>
    public static bool IsDate(string value) =>
        DatePattern().IsMatch(value) &&
        DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}$")]
    private static partial Regex DatePattern();
}

internal static class TextUtil
{
    /// <summary>
    /// YAMLに書いた解説を表示用の文章にする。
    /// 改行はつなげ（日本語・中国語は詰めて、英語・韓国語は空白を挟む）、空行は段落の区切りとして残す。
    /// </summary>
    public static string ToDisplay(string raw, string language)
    {
        var spaced = language is "en" or "ko";
        var paragraphs = new List<string>();
        var current = new StringBuilder();

        foreach (var rawLine in raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                if (current.Length > 0)
                {
                    paragraphs.Add(current.ToString());
                    current.Clear();
                }
                continue;
            }

            if (current.Length > 0 &&
                (spaced || (char.IsAsciiLetterOrDigit(current[^1]) && char.IsAsciiLetterOrDigit(line[0]))))
            {
                current.Append(' ');
            }
            current.Append(line);
        }

        if (current.Length > 0) paragraphs.Add(current.ToString());
        return string.Join('\n', paragraphs);
    }

    /// <summary>見た目の文字数（改行は数えない）。</summary>
    public static int Length(string text) =>
        new StringInfo(text.Replace("\n", "")).LengthInTextElements;

    /// <summary>表記の重複を見つけるための比較用の文字列。全角・半角、空白、英字の大小を無視する。</summary>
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
}
