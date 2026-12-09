using YamlDotNet.RepresentationModel;

namespace DbBuilder;

internal enum Severity { Error, Warning }

/// <summary>ファイル内の位置。行・列は1始まり。0なら位置なし（ファイル全体）。</summary>
internal readonly record struct SourceRef(string File, int Line, int Column)
{
    public static SourceRef Of(string file, YamlNode node) =>
        new(file, (int)node.Start.Line, (int)node.Start.Column);

    public static SourceRef WholeFile(string file) => new(file, 0, 0);

    public override string ToString() => Line > 0 ? $"{File}:{Line}:{Column}" : File;
}

internal sealed record Diagnostic(Severity Severity, SourceRef At, string Message);

internal sealed class Reporter
{
    private readonly List<Diagnostic> _items = [];

    public int ErrorCount => _items.Count(d => d.Severity == Severity.Error);
    public int WarningCount => _items.Count(d => d.Severity == Severity.Warning);

    public void Error(SourceRef at, string message) => _items.Add(new(Severity.Error, at, message));
    public void Warning(SourceRef at, string message) => _items.Add(new(Severity.Warning, at, message));

    /// <summary>位置順に表示する。GitHub Actions 上では、Pull Request の該当行に注釈も付ける。</summary>
    public void Print(TextWriter writer)
    {
        var github = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        var sorted = _items
            .OrderBy(d => d.At.File, StringComparer.Ordinal)
            .ThenBy(d => d.At.Line)
            .ThenBy(d => d.At.Column);

        foreach (var d in sorted)
        {
            var label = d.Severity == Severity.Error ? "エラー" : "警告";
            writer.WriteLine($"{d.At}: {label}: {d.Message}");

            if (github)
            {
                var command = d.Severity == Severity.Error ? "error" : "warning";
                var props = $"file={EscapeProperty(d.At.File)}";
                if (d.At.Line > 0) props += $",line={d.At.Line},col={d.At.Column}";
                writer.WriteLine($"::{command} {props}::{EscapeData(d.Message)}");
            }
        }
    }

    private static string EscapeData(string s) =>
        s.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

    private static string EscapeProperty(string s) =>
        EscapeData(s).Replace(":", "%3A").Replace(",", "%2C");
}
