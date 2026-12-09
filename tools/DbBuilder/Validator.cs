namespace DbBuilder;

/// <summary>ファイルをまたぐチェック（参照先の存在、段階の順番、表記の重複など）。</summary>
internal static class Validator
{
    public static void Check(IReadOnlyList<StageDef> stages, IReadOnlyList<TermDef> terms, IReadOnlyList<RemovedDef> removed, Reporter reporter)
    {
        CheckRemoved(stages, terms, removed, reporter);

        var stageIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < stages.Count; i++) stageIndex[stages[i].Id] = i;

        // stages.yaml が読めなかったときは、段階の参照チェックをしない（エラーが大量に出るだけなので）
        var checkStageRefs = stageIndex.Count > 0;

        var termById = new Dictionary<string, TermDef>(StringComparer.Ordinal);
        foreach (var term in terms)
        {
            if (!termById.TryAdd(term.Id.Id, term))
            {
                reporter.Error(term.Id.At, $"id「{term.Id.Id}」は {termById[term.Id.Id].File} でも使われています");
            }
        }

        var surfaceOwners = new Dictionary<(string Language, string Key), TermDef>();

        foreach (var term in terms)
        {
            if (checkStageRefs) CheckStageRefs(term, stageIndex, reporter);
            CheckRelated(term, termById, reporter);
            CheckLanguages(term, reporter);
            CheckSurfaces(term, surfaceOwners, reporter);
            CheckTextLength(term, reporter);
        }
    }

    /// <summary>
    /// removed.yaml に書いた（消した）id を、段階や用語でまた使っていないこと。
    /// 別の意味で使い直すと、消す前の id を保存しているアプリが取り違える。
    /// </summary>
    private static void CheckRemoved(IReadOnlyList<StageDef> stages, IReadOnlyList<TermDef> terms, IReadOnlyList<RemovedDef> removed, Reporter reporter)
    {
        var stageIds = stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var termIds = terms.Select(t => t.Id.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var r in removed)
        {
            var (exists, where) = r.Kind == RemovedDef.Stage
                ? (stageIds.Contains(r.Id), $"段階「{r.Id}」が {Loader.StagesFile} にあります")
                : (termIds.Contains(r.Id), $"用語「{r.Id}」が {Loader.TermsFolder}/ にあります");
            if (!exists) continue;
            reporter.Error(r.At, $"{where}が、{Loader.RemovedFile} では消したことになっています。消した id を別の意味で使い直さないでください" +
                $"（消したものをそのまま戻すときは、{Loader.RemovedFile} の行も消してください）");
        }
    }

    private static void CheckStageRefs(TermDef term, Dictionary<string, int> stageIndex, Reporter reporter)
    {
        int? Resolve(IdRef stage)
        {
            if (stageIndex.TryGetValue(stage.Id, out var index)) return index;
            reporter.Error(stage.At, $"段階「{stage.Id}」は stages.yaml にありません");
            return null;
        }

        // 解説は古い順・重複なし
        int? firstStage = null;
        string? firstStageId = null;
        var explained = new HashSet<int>();
        int? previous = null;
        IdRef? previousRef = null;
        foreach (var stage in term.Stages)
        {
            if (Resolve(stage.From) is not { } index) continue;
            firstStage ??= index;
            firstStageId ??= stage.From.Id;
            explained.Add(index);

            if (previous is { } prev)
            {
                if (index == prev)
                {
                    reporter.Error(stage.From.At, $"同じ段階「{stage.From.Id}」の解説が2つあります。1つにまとめてください");
                }
                else if (index < prev)
                {
                    reporter.Error(stage.From.At, $"stages は古い順に並べてください（「{stage.From.Id}」は「{previousRef!.Id}」より前の段階です）");
                }
            }
            previous = index;
            previousRef = stage.From;
        }

        // first_appears は最初の解説と同じか、それより前
        int? firstAppears = firstStage;
        var firstAppearsId = firstStageId;
        if (term.FirstAppears is { } fa && Resolve(fa) is { } faIndex)
        {
            firstAppears = faIndex;
            firstAppearsId = fa.Id;
            if (firstStage is { } fs && faIndex > fs)
            {
                reporter.Error(fa.At, $"first_appears「{fa.Id}」が、最初の解説の段階「{term.Stages[0].From.Id}」より後になっています");
            }
        }

        // 別名の from
        foreach (var alias in term.Aliases)
        {
            if (alias.From is not { } from || Resolve(from) is not { } fromIndex) continue;
            if (firstAppears is { } first && fromIndex <= first)
            {
                reporter.Warning(from.At, $"別名「{alias.Text}」の from が、用語が初めて出てくる段階と同じか前なので、指定しても効果がありません");
            }
        }

        // 本名が明かされる段階（from。なければ first_appears）は、first_appears と同じかそれより後で、解説の段階があること。
        // アプリは、表示している解説の段階が本名の from 以上のときだけ本名を出す（解説のない段階だと、いつまでも出ないかずれる）
        foreach (var realName in term.RealNames)
        {
            if (realName.From is { } from)
            {
                if (Resolve(from) is not { } fromIndex) continue;
                if (firstAppears is { } first && fromIndex < first)
                {
                    reporter.Error(from.At, $"本名「{realName.Text}」の from「{from.Id}」が、用語が初めて出てくる段階（first_appears）より前になっています");
                }
                else if (!explained.Contains(fromIndex))
                {
                    reporter.Error(from.At, $"本名「{realName.Text}」が明かされる段階「{from.Id}」（from）に、解説の段階がありません。" +
                        $"stages に「{from.Id}」の解説を足すか、本名の from を解説のある段階にしてください");
                }
            }
            else if (firstAppears is { } first && !explained.Contains(first))
            {
                reporter.Error(realName.At, $"本名「{realName.Text}」は from がないので、first_appears の段階「{firstAppearsId}」から明かされるものとしますが、その段階に解説がありません。" +
                    $"stages に「{firstAppearsId}」の解説を足すか、本名の from を解説のある段階にしてください");
            }
        }
    }

    private static void CheckRelated(TermDef term, Dictionary<string, TermDef> termById, Reporter reporter)
    {
        foreach (var related in term.Related)
        {
            if (related.Id == term.Id.Id)
            {
                reporter.Error(related.At, "related に自分自身は書けません");
            }
            else if (!termById.ContainsKey(related.Id))
            {
                reporter.Error(related.At, $"related の用語「{related.Id}」がありません");
            }
        }
    }

    /// <summary>解説・別名・本名を書いた言語には、名前もあること。</summary>
    private static void CheckLanguages(TermDef term, Reporter reporter)
    {
        var used = term.Stages.SelectMany(s => s.Text.Values.Keys)
            .Concat(term.Aliases.Select(a => a.Language))
            .Concat(term.RealNames.Select(r => r.Language))
            .Distinct();

        foreach (var lang in used)
        {
            if (term.Name.Get(lang) is null)
            {
                reporter.Error(term.Name.At, $"{lang} の解説・別名・本名があるのに、name に {lang} がありません");
            }
        }
    }

    /// <summary>正式名・別名・本名（配信の JSON の surfaces に入るもの）が、用語の中でも用語の間でも重複しないこと。</summary>
    private static void CheckSurfaces(TermDef term, Dictionary<(string, string), TermDef> owners, Reporter reporter)
    {
        // 本名は最後に並べる（正式名・別名と同じなら、本名の側でエラーにする）
        // 正式名の ocr は match.ocr（false なら検索だけに使うので、短い表記の警告も出さない）
        var surfaces = term.Name.Values.Select(kv => (Language: kv.Key, Text: kv.Value.Trim(), Ocr: term.NameOcr, At: term.Name.At, Kind: SurfaceKind.Name))
            .Concat(term.Aliases.Select(a => (a.Language, a.Text, a.Ocr, a.At, Kind: SurfaceKind.Alias)))
            .Concat(term.RealNames.Select(r => (r.Language, r.Text, Ocr: true, r.At, Kind: SurfaceKind.RealName)));

        var own = new HashSet<(string, string)>();
        foreach (var (lang, text, ocr, at, kind) in surfaces)
        {
            var isRealName = kind == SurfaceKind.RealName;
            var key = TextUtil.SurfaceKey(text);

            if (!own.Add((lang, key)))
            {
                reporter.Error(at, isRealName
                    ? $"本名「{text}」が、同じ言語（{lang}）の name か別名と同じです。本名なら別名から消し、表示名を長くしただけのフルネームなら本名の欄には書かずに別名にしてください"
                    : $"表記「{text}」が同じ用語の中で重複しています");
                continue;
            }
            if (owners.TryGetValue((lang, key), out var other))
            {
                reporter.Error(at, $"表記「{text}」は用語「{other.Id.Id}」（{other.File}）にも登録されています");
                continue;
            }
            owners[(lang, key)] = term;

            // match.mode: strict を明示していれば、確認済みとみなして警告しない
            if (ocr && term.MatchMode != "strict" && TextUtil.Length(key) <= Rules.ShortSurfaceLength)
            {
                // 本名には ocr を書けないので、match.mode: strict だけを勧める。正式名は match.ocr で検索だけにできる
                reporter.Warning(at, kind switch
                {
                    SurfaceKind.RealName =>
                        $"本名「{text}」は{Rules.ShortSurfaceLength}文字以下なので、画面の別の文字に誤って一致しやすい。" +
                        "問題がなければ match.mode: strict を明示してください（警告が消えます）",
                    SurfaceKind.Name =>
                        $"表記「{text}」は{Rules.ShortSurfaceLength}文字以下なので、画面の別の文字に誤って一致しやすい。" +
                        "一般的な言葉と重なるなら match.ocr: false（検索だけに使う）に、固有の言葉なら match.mode: strict を明示してください（警告が消えます）",
                    _ =>
                        $"表記「{text}」は{Rules.ShortSurfaceLength}文字以下なので、画面の別の文字に誤って一致しやすい。" +
                        "一般的な言葉なら ocr: false に、固有の言葉なら match.mode: strict を明示してください（警告が消えます）",
                });
            }
        }
    }

    private enum SurfaceKind { Name, Alias, RealName }

    private static void CheckTextLength(TermDef term, Reporter reporter)
    {
        foreach (var stage in term.Stages)
        {
            foreach (var (lang, raw) in stage.Text.Values)
            {
                var length = TextUtil.Length(TextUtil.ToDisplay(raw, lang));
                if (length > Rules.LongStageTextLength)
                {
                    reporter.Warning(stage.Text.At, $"段階「{stage.From.Id}」の解説（{lang}）が{length}字あります。{Rules.LongStageTextLength}字以内を目安に分けるか短くしてください");
                }
            }
        }
    }
}
