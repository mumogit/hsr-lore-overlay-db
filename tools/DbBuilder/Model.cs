namespace DbBuilder;

internal sealed record LocalizedText(IReadOnlyDictionary<string, string> Values, SourceRef At)
{
    public string? Get(string language) => Values.GetValueOrDefault(language);
    public string Base => Values[Rules.BaseLanguage];
}

internal sealed record IdRef(string Id, SourceRef At);

/// <summary>stages.yaml の1項目。</summary>
internal sealed record StageDef(
    string Id,
    LocalizedText Chapter,
    LocalizedText Arc,
    LocalizedText Title,
    string Version,
    SourceRef At);

/// <summary>別名。From を指定すると、その段階より前のユーザーには検索候補に出さない。</summary>
internal sealed record AliasDef(string Language, string Text, IdRef? From, bool Ocr, SourceRef At);

/// <summary>本名（キャラクターだけ）。From がなければ first_appears から明かされているものとする。</summary>
internal sealed record RealNameDef(string Language, string Text, IdRef? From, SourceRef At);

/// <summary>解説の1段階。</summary>
internal sealed record TermStageDef(IdRef From, LocalizedText Text);

/// <summary>removed.yaml の1項目。一度リリースしたあとで消した段階・用語の id。</summary>
internal sealed record RemovedDef(string Id, string Kind, string Date, string Reason, SourceRef At)
{
    public const string Stage = "stage";
    public const string Term = "term";
    public static readonly string[] Kinds = [Stage, Term];
}

/// <summary>用語ファイル1つ。</summary>
internal sealed record TermDef(
    string File,
    IdRef Id,
    string Category,
    LocalizedText Name,
    IReadOnlyList<AliasDef> Aliases,
    IReadOnlyList<RealNameDef> RealNames,
    IdRef? FirstAppears,
    IReadOnlyList<TermStageDef> Stages,
    IReadOnlyList<IdRef> Related,
    string MatchMode,
    bool NameOcr);   // false なら、正式名（name）を画面の照合に使わず、検索だけに使う（match.ocr）
