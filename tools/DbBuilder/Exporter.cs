using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbBuilder;

// 配信用JSONの形（docs/design.md の7章）。段階の参照は stages 配列の番号にする。
internal sealed record DistDb(int SchemaVersion, string DbVersion, string Language, IReadOnlyList<DistStage> Stages, IReadOnlyList<DistTerm> Terms);
internal sealed record DistStage(string Id, string Chapter, string Arc, string Title, string Version);
internal sealed record DistTerm(
    string Id,
    string Category,
    string Name,
    // その言語の本名がなければ、項目ごと出さない
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DistRealName? RealName,
    IReadOnlyList<DistSurface> Surfaces,
    string Match,
    int FirstAppears,
    IReadOnlyList<DistTermStage> Stages,
    IReadOnlyList<string> Related);
internal sealed record DistRealName(string Text, int From);
internal sealed record DistSurface(string Text, int From, bool Ocr);
internal sealed record DistTermStage(int From, string Text);

internal static class Exporter
{
    public const int SchemaVersion = 1;

    /// <summary>
    /// 1言語分のDBを作る。検証でエラーがないことが前提。
    /// その言語の名前がない用語は入れない。段階のラベルは、その言語がなければ日本語で代用する。
    /// </summary>
    public static DistDb Build(string language, string dbVersion, IReadOnlyList<StageDef> stages, IReadOnlyList<TermDef> terms)
    {
        var stageIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < stages.Count; i++) stageIndex[stages[i].Id] = i;

        var distStages = stages
            .Select(s => new DistStage(
                s.Id,
                s.Chapter.Get(language) ?? s.Chapter.Base,
                s.Arc.Get(language) ?? s.Arc.Base,
                s.Title.Get(language) ?? s.Title.Base,
                s.Version))
            .ToList();

        var included = terms
            .Where(t => t.Name.Get(language) is not null)
            .OrderBy(t => t.Id.Id, StringComparer.Ordinal)
            .ToList();
        var includedIds = included.Select(t => t.Id.Id).ToHashSet(StringComparer.Ordinal);

        var distTerms = included.Select(t =>
        {
            var firstAppears = stageIndex[(t.FirstAppears ?? t.Stages[0].From).Id];
            var name = t.Name.Get(language)!.Trim();

            // 正式名の ocr は match.ocr（既定 true）。false なら、アプリは画面の照合に使わず、検索だけに使う
            var surfaces = new List<DistSurface> { new(name, firstAppears, t.NameOcr) };
            surfaces.AddRange(t.Aliases
                .Where(a => a.Language == language)
                .Select(a => new DistSurface(a.Text, a.From is { } f ? stageIndex[f.Id] : firstAppears, a.Ocr)));

            // 本名は surfaces にも入れる（照合と検索に使う。本名の欄を知らない古いアプリでも検索とハイライトに使える）
            DistRealName? realName = null;
            if (t.RealNames.FirstOrDefault(r => r.Language == language) is { } rn)
            {
                realName = new DistRealName(rn.Text, rn.From is { } from ? stageIndex[from.Id] : firstAppears);
                surfaces.Add(new DistSurface(realName.Text, realName.From, true));
            }

            var termStages = t.Stages
                .Where(s => s.Text.Get(language) is not null)
                .Select(s => new DistTermStage(stageIndex[s.From.Id], TextUtil.ToDisplay(s.Text.Get(language)!, language)))
                .ToList();

            var related = t.Related.Select(r => r.Id).Where(includedIds.Contains).ToList();

            return new DistTerm(t.Id.Id, t.Category, name, realName, surfaces, t.MatchMode, firstAppears, termStages, related);
        }).ToList();

        return new DistDb(SchemaVersion, dbVersion, language, distStages, distTerms);
    }

    public static void Write(string path, DistDb db, bool pretty) => WriteJson(path, db, pretty);

    /// <summary>項目名を snake_case にして、BOM のない UTF-8 で書く。</summary>
    public static void WriteJson<T>(string path, T value, bool pretty)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = pretty,
            // 日本語をエスケープせずに書く（サイズが小さくなり、人が読める）
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var json = JsonSerializer.Serialize(value, options);
        File.WriteAllText(path, json + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
