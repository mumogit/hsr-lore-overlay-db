using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace DbBuilder;

/// <summary>1つのYAMLファイルを読みながら、型や値を確かめてエラーを記録する。</summary>
internal sealed class YamlContext(string file, Reporter reporter)
{
    public string File { get; } = file;

    public SourceRef At(YamlNode node) => SourceRef.Of(File, node);
    public void Error(YamlNode node, string message) => reporter.Error(At(node), message);
    public void Warning(YamlNode node, string message) => reporter.Warning(At(node), message);

    /// <summary>ファイルを読み、ルートのノードを返す。読めなければエラーを記録して null。</summary>
    public static YamlNode? LoadRoot(string fullPath, string displayPath, Reporter reporter)
    {
        try
        {
            using var reader = new StreamReader(fullPath);
            var stream = new YamlStream();
            stream.Load(reader);

            switch (stream.Documents.Count)
            {
                case 0:
                    reporter.Error(SourceRef.WholeFile(displayPath), "ファイルが空です");
                    return null;
                case > 1:
                    reporter.Error(SourceRef.WholeFile(displayPath), "1つのファイルに書けるYAML文書は1つだけです（「---」で区切らないでください）");
                    return null;
                default:
                    return stream.Documents[0].RootNode;
            }
        }
        catch (YamlException ex)
        {
            var at = new SourceRef(displayPath, (int)ex.Start.Line, (int)ex.Start.Column);
            reporter.Error(at, $"YAMLとして読めません（{ex.Message}）");
            return null;
        }
    }

    public Fields? Mapping(YamlNode node, string what, params string[] allowedKeys)
    {
        if (IsNull(node))
        {
            Error(node, $"{what}の値が空です");
            return null;
        }
        if (node is not YamlMappingNode map)
        {
            Error(node, $"{what}は「項目名: 値」の形で書いてください");
            return null;
        }
        return new Fields(this, map, what, allowedKeys);
    }

    public YamlSequenceNode? Sequence(YamlNode node, string what)
    {
        if (IsNull(node))
        {
            Error(node, $"{what}の値が空です");
            return null;
        }
        if (node is not YamlSequenceNode seq)
        {
            Error(node, $"{what}は「- 」で始まるリストで書いてください");
            return null;
        }
        return seq;
    }

    /// <summary>空でない文字列。前後の空白は残す（解説の本文はあとで整形する）。</summary>
    public string? String(YamlNode node, string what)
    {
        if (node is not YamlScalarNode scalar)
        {
            Error(node, $"{what}は文字列で書いてください");
            return null;
        }
        if (IsNull(scalar) || string.IsNullOrWhiteSpace(scalar.Value))
        {
            Error(node, $"{what}が空です");
            return null;
        }
        return scalar.Value;
    }

    public string? Id(YamlNode node, string what)
    {
        var value = String(node, what)?.Trim();
        if (value is null) return null;
        if (!Rules.IdPattern().IsMatch(value))
        {
            Error(node, $"{what}「{value}」は英小文字・数字・ハイフンで書いてください（例: stellaron-hunters）");
            return null;
        }
        return value;
    }

    public string? OneOf(YamlNode node, string what, string[] allowed)
    {
        var value = String(node, what)?.Trim();
        if (value is null) return null;
        if (Array.IndexOf(allowed, value) < 0)
        {
            Error(node, $"{what}に「{value}」は使えません（使える値: {string.Join("、", allowed)}）");
            return null;
        }
        return value;
    }

    public bool? Bool(YamlNode node, string what)
    {
        if (node is YamlScalarNode { Style: ScalarStyle.Plain, Value: { } v })
        {
            switch (v)
            {
                case "true" or "True" or "TRUE": return true;
                case "false" or "False" or "FALSE": return false;
            }
        }
        Error(node, $"{what}は true か false で書いてください（引用符は付けない）");
        return null;
    }

    /// <summary>言語別の文字列（ja は必須）。</summary>
    public LocalizedText? Localized(YamlNode node, string what)
    {
        var fields = Mapping(node, what, Rules.Languages);
        if (fields is null) return null;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var lang in Rules.Languages)
        {
            if (fields.Optional(lang) is not { } valueNode) continue;
            if (String(valueNode, $"{what}.{lang}") is { } value) values[lang] = value;
        }

        if (fields.Optional(Rules.BaseLanguage) is null)
        {
            Error(node, $"{what}に {Rules.BaseLanguage}（日本語）がありません");
            return null;
        }
        return values.ContainsKey(Rules.BaseLanguage) ? new LocalizedText(values, At(node)) : null;
    }

    private static bool IsNull(YamlNode node) =>
        node is YamlScalarNode { Style: ScalarStyle.Plain, Value: null or "" or "~" or "null" or "Null" or "NULL" };
}

/// <summary>マッピング（項目名: 値）の項目。知らない項目名はエラーにする。</summary>
internal sealed class Fields
{
    private readonly YamlContext _context;
    private readonly YamlMappingNode _node;
    private readonly string _what;
    private readonly Dictionary<string, YamlNode> _values = new(StringComparer.Ordinal);

    public Fields(YamlContext context, YamlMappingNode node, string what, string[] allowedKeys)
    {
        _context = context;
        _node = node;
        _what = what;

        foreach (var (keyNode, valueNode) in node.Children)
        {
            if (keyNode is not YamlScalarNode { Value: { Length: > 0 } key })
            {
                context.Error(keyNode, $"{what}の項目名が正しくありません");
                continue;
            }
            if (Array.IndexOf(allowedKeys, key) < 0)
            {
                context.Error(keyNode, $"{what}に「{key}」という項目はありません（使える項目: {string.Join("、", allowedKeys)}）");
                continue;
            }
            _values[key] = valueNode;
        }
    }

    public YamlNode? Optional(string key) => _values.GetValueOrDefault(key);

    public YamlNode? Required(string key)
    {
        if (_values.TryGetValue(key, out var value)) return value;
        _context.Error(_node, $"{_what}に必須の項目「{key}」がありません");
        return null;
    }
}
