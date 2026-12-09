using YamlDotNet.RepresentationModel;

namespace DbBuilder;

/// <summary>stages.yaml と terms/ を読み、1ファイルの中で分かる誤りを記録する。</summary>
internal static class Loader
{
    public const string StagesFile = "stages.yaml";
    public const string TermsFolder = "terms";
    public const string RemovedFile = "removed.yaml";

    public static List<StageDef> LoadStages(string root, Reporter reporter)
    {
        var stages = new List<StageDef>();
        var node = YamlContext.LoadRoot(Path.Combine(root, StagesFile), StagesFile, reporter);
        if (node is null) return stages;

        var ctx = new YamlContext(StagesFile, reporter);
        if (ctx.Sequence(node, StagesFile) is not { } items) return stages;

        var seen = new Dictionary<string, SourceRef>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (ctx.Mapping(item, "段階", "id", "chapter", "arc", "title", "version") is not { } f) continue;

            var idNode = f.Required("id");
            var id = idNode is null ? null : ctx.Id(idNode, "段階の id");
            var chapter = Read(f.Required("chapter"), n => ctx.Localized(n, "chapter"));
            var arc = Read(f.Required("arc"), n => ctx.Localized(n, "arc"));
            var title = Read(f.Required("title"), n => ctx.Localized(n, "title"));
            var versionNode = f.Required("version");
            var version = versionNode is null ? null : ctx.String(versionNode, "version")?.Trim();

            if (version is not null && !Rules.VersionPattern().IsMatch(version))
            {
                ctx.Error(versionNode!, $"version「{version}」は \"2.1\" のように書いてください");
                version = null;
            }

            if (id is not null && !seen.TryAdd(id, ctx.At(idNode!)))
            {
                ctx.Error(idNode!, $"段階の id「{id}」が重複しています（最初の定義: {seen[id]}）");
                continue;
            }

            if (id is null || chapter is null || arc is null || title is null || version is null) continue;
            stages.Add(new StageDef(id, chapter, arc, title, version, ctx.At(item)));
        }

        if (items.Children.Count == 0) ctx.Error(items, "段階が1つもありません");
        return stages;
    }

    /// <summary>
    /// removed.yaml（一度リリースしたあとで消した段階・用語の id の一覧）を読む。ファイルがなければ空。
    /// 前のリリースとの比較で、ここに書いた id だけは消えていてもエラーにしない（docs/design.md の7章）。
    /// </summary>
    public static List<RemovedDef> LoadRemoved(string root, Reporter reporter)
    {
        var removed = new List<RemovedDef>();
        var path = Path.Combine(root, RemovedFile);
        if (!File.Exists(path)) return removed;

        var node = YamlContext.LoadRoot(path, RemovedFile, reporter);
        if (node is null) return removed;

        var ctx = new YamlContext(RemovedFile, reporter);
        if (ctx.Sequence(node, RemovedFile) is not { } items) return removed;

        var seen = new Dictionary<(string Kind, string Id), SourceRef>();
        foreach (var item in items)
        {
            if (ctx.Mapping(item, "消した id", "id", "kind", "date", "reason") is not { } f) continue;

            var idNode = f.Required("id");
            var id = idNode is null ? null : ctx.Id(idNode, "id");
            var kindNode = f.Required("kind");
            var kind = kindNode is null ? null : ctx.OneOf(kindNode, "kind", RemovedDef.Kinds);
            var dateNode = f.Required("date");
            var date = dateNode is null ? null : ctx.String(dateNode, "date")?.Trim();
            var reasonNode = f.Required("reason");
            var reason = reasonNode is null ? null : ctx.String(reasonNode, "reason")?.Trim();

            if (date is not null && !Rules.IsDate(date))
            {
                ctx.Error(dateNode!, $"date「{date}」は 2026-12-07 のように書いてください");
                date = null;
            }

            if (id is null || kind is null || date is null || reason is null) continue;
            if (!seen.TryAdd((kind, id), ctx.At(idNode!)))
            {
                ctx.Error(idNode!, $"{kind} の id「{id}」が重複しています（最初の行: {seen[(kind, id)]}）");
                continue;
            }
            removed.Add(new RemovedDef(id, kind, date, reason, ctx.At(idNode!)));
        }

        return removed;
    }

    public static List<TermDef> LoadTerms(string root, Reporter reporter)
    {
        var terms = new List<TermDef>();
        var folder = Path.Combine(root, TermsFolder);
        if (!Directory.Exists(folder))
        {
            reporter.Error(SourceRef.WholeFile(TermsFolder + "/"), "terms フォルダがありません");
            return terms;
        }

        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(full => (Full: full, Rel: Path.GetRelativePath(root, full).Replace('\\', '/')))
            .OrderBy(x => x.Rel, StringComparer.Ordinal);

        foreach (var (full, rel) in files)
        {
            var at = SourceRef.WholeFile(rel);
            var parts = rel.Split('/');
            var fileName = parts[^1];
            var extension = Path.GetExtension(fileName);

            if (fileName == ".gitkeep") continue;
            if (extension == ".yml")
            {
                reporter.Error(at, "拡張子は .yaml にしてください");
                continue;
            }
            if (extension != ".yaml")
            {
                reporter.Warning(at, "用語ファイル（.yaml）ではないので読み飛ばします");
                continue;
            }
            if (parts.Length != 3)
            {
                reporter.Error(at, "用語ファイルは terms/<category>/<id>.yaml に置いてください");
                continue;
            }
            if (Array.IndexOf(Rules.Categories, parts[1]) < 0)
            {
                reporter.Error(at, $"フォルダ「{parts[1]}」はカテゴリ名ではありません（使える名前: {string.Join("、", Rules.Categories)}）");
                continue;
            }

            if (LoadTerm(full, rel, parts[1], Path.GetFileNameWithoutExtension(fileName), reporter) is { } term)
            {
                terms.Add(term);
            }
        }

        return terms;
    }

    private static TermDef? LoadTerm(string fullPath, string file, string folder, string stem, Reporter reporter)
    {
        var root = YamlContext.LoadRoot(fullPath, file, reporter);
        if (root is null) return null;

        var ctx = new YamlContext(file, reporter);
        var f = ctx.Mapping(root, "用語", "id", "category", "name", "aliases", "real_name", "first_appears", "stages", "related", "match");
        if (f is null) return null;

        // id（ファイル名と一致させる）
        IdRef? id = null;
        if (f.Required("id") is { } idNode && ctx.Id(idNode, "id") is { } idValue)
        {
            id = new IdRef(idValue, ctx.At(idNode));
            if (idValue != stem) ctx.Error(idNode, $"id「{idValue}」とファイル名「{stem}.yaml」が一致しません");
        }

        // category（置き場所のフォルダと一致させる）
        string? category = null;
        if (f.Required("category") is { } categoryNode)
        {
            category = ctx.OneOf(categoryNode, "category", Rules.Categories);
            if (category is not null && category != folder)
            {
                ctx.Error(categoryNode, $"category「{category}」と置き場所のフォルダ「terms/{folder}/」が一致しません");
            }
        }

        var name = Read(f.Required("name"), n => ctx.Localized(n, "name"));

        // aliases
        var aliases = new List<AliasDef>();
        if (f.Optional("aliases") is { } aliasesNode && ctx.Mapping(aliasesNode, "aliases", Rules.Languages) is { } byLanguage)
        {
            foreach (var lang in Rules.Languages)
            {
                if (byLanguage.Optional(lang) is not { } listNode) continue;
                if (ctx.Sequence(listNode, $"aliases.{lang}") is not { } list) continue;
                foreach (var item in list)
                {
                    if (LoadAlias(ctx, item, lang) is { } alias) aliases.Add(alias);
                }
            }
        }

        // real_name（本名。キャラクターだけ）
        var realNames = new List<RealNameDef>();
        if (f.Optional("real_name") is { } realNameNode)
        {
            if (category is not null && category != "character")
            {
                ctx.Error(realNameNode, $"real_name（本名）は category が character の用語にだけ書けます（この用語は {category}）");
            }
            if (ctx.Mapping(realNameNode, "real_name", Rules.Languages) is { } realByLanguage)
            {
                foreach (var lang in Rules.Languages)
                {
                    if (realByLanguage.Optional(lang) is not { } valueNode) continue;
                    if (LoadRealName(ctx, valueNode, lang) is { } realName) realNames.Add(realName);
                }
            }
        }

        // first_appears
        IdRef? firstAppears = null;
        if (f.Optional("first_appears") is { } faNode && ctx.Id(faNode, "first_appears") is { } faValue)
        {
            firstAppears = new IdRef(faValue, ctx.At(faNode));
        }

        // stages（解説）
        var stages = new List<TermStageDef>();
        if (f.Required("stages") is { } stagesNode && ctx.Sequence(stagesNode, "stages") is { } stageList)
        {
            if (stageList.Children.Count == 0) ctx.Error(stageList, "stages に解説が1つもありません");
            foreach (var item in stageList)
            {
                if (ctx.Mapping(item, "解説の段階", "from", "text") is not { } sf) continue;
                var fromNode = sf.Required("from");
                var from = fromNode is null ? null : ctx.Id(fromNode, "from");
                var text = Read(sf.Required("text"), n => ctx.Localized(n, "text"));
                if (from is not null && text is not null)
                {
                    stages.Add(new TermStageDef(new IdRef(from, ctx.At(fromNode!)), text));
                }
            }
        }

        // related
        var related = new List<IdRef>();
        if (f.Optional("related") is { } relatedNode && ctx.Sequence(relatedNode, "related") is { } relatedList)
        {
            foreach (var item in relatedList)
            {
                if (ctx.Id(item, "related の id") is not { } value) continue;
                if (related.Any(r => r.Id == value))
                {
                    ctx.Error(item, $"related に「{value}」が2回あります");
                    continue;
                }
                related.Add(new IdRef(value, ctx.At(item)));
            }
        }

        // match（mode: 照合のしかた。ocr: false なら正式名を画面の照合に使わず、検索だけに使う）
        var matchMode = "auto";
        var nameOcr = true;
        if (f.Optional("match") is { } matchNode && ctx.Mapping(matchNode, "match", "mode", "ocr") is { } mf)
        {
            if (mf.Optional("mode") is { } modeNode && ctx.OneOf(modeNode, "match.mode", Rules.MatchModes) is { } mode)
            {
                matchMode = mode;
            }
            if (mf.Optional("ocr") is { } ocrNode && ctx.Bool(ocrNode, "match.ocr") is { } ocr)
            {
                nameOcr = ocr;
            }
        }

        if (id is null || category is null || name is null || stages.Count == 0) return null;
        return new TermDef(file, id, category, name, aliases, realNames, firstAppears, stages, related, matchMode, nameOcr);
    }

    /// <summary>本名は文字列か { text, from }（別名の詳細指定と同じ形。ocr はない）。</summary>
    private static RealNameDef? LoadRealName(YamlContext ctx, YamlNode node, string lang)
    {
        if (node is YamlScalarNode)
        {
            var text = ctx.String(node, $"real_name.{lang}")?.Trim();
            return text is null ? null : new RealNameDef(lang, text, null, ctx.At(node));
        }
        if (node is YamlSequenceNode)
        {
            ctx.Error(node, $"real_name.{lang}は、文字列か「text: 本名」の形で書いてください（本名は言語ごとに1つだけです）");
            return null;
        }

        if (ctx.Mapping(node, $"real_name.{lang}", "text", "from") is not { } f) return null;

        var textNode = f.Required("text");
        var realText = textNode is null ? null : ctx.String(textNode, "text")?.Trim();

        IdRef? from = null;
        var fromOk = true;
        if (f.Optional("from") is { } fromNode)
        {
            var value = ctx.Id(fromNode, "from");
            if (value is null) fromOk = false;
            else from = new IdRef(value, ctx.At(fromNode));
        }

        if (realText is null || !fromOk) return null;
        return new RealNameDef(lang, realText, from, ctx.At(textNode!));
    }

    private static AliasDef? LoadAlias(YamlContext ctx, YamlNode node, string lang)
    {
        if (node is YamlScalarNode)
        {
            var text = ctx.String(node, $"aliases.{lang} の別名")?.Trim();
            return text is null ? null : new AliasDef(lang, text, null, true, ctx.At(node));
        }

        if (ctx.Mapping(node, $"aliases.{lang} の別名", "text", "from", "ocr") is not { } f) return null;

        var textNode = f.Required("text");
        var aliasText = textNode is null ? null : ctx.String(textNode, "text")?.Trim();

        IdRef? from = null;
        var fromOk = true;
        if (f.Optional("from") is { } fromNode)
        {
            var value = ctx.Id(fromNode, "from");
            if (value is null) fromOk = false;
            else from = new IdRef(value, ctx.At(fromNode));
        }

        var ocr = true;
        var ocrOk = true;
        if (f.Optional("ocr") is { } ocrNode)
        {
            var value = ctx.Bool(ocrNode, "ocr");
            if (value is null) ocrOk = false;
            else ocr = value.Value;
        }

        if (aliasText is null || !fromOk || !ocrOk) return null;
        return new AliasDef(lang, aliasText, from, ocr, ctx.At(textNode!));
    }

    private static T? Read<T>(YamlNode? node, Func<YamlNode, T?> read) where T : class =>
        node is null ? null : read(node);
}
