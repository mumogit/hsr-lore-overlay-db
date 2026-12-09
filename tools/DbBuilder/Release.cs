using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbBuilder;

// リリースに添付する manifest の形（docs/design.md の7章）。アプリはこれを最初に取り、db_version が新しければ言語のファイルを取る。
internal sealed record Manifest(int SchemaVersion, string DbVersion, IReadOnlyDictionary<string, ManifestFile> Files);
internal sealed record ManifestFile(string Name, long Size, [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>GitHub Releases に置くファイルの書き出しと、前のリリースとの比較（docs/design.md の7章）。</summary>
internal static class Release
{
    /// <summary>言語のファイル名。形式の版を入れる（ja-v1.json）。</summary>
    public static string LanguageFileName(string language) => $"{language}-v{Exporter.SchemaVersion}.json";

    /// <summary>manifest のファイル名。形式の版を入れる（manifest-v1.json）。</summary>
    public static string ManifestFileName => $"manifest-v{Exporter.SchemaVersion}.json";

    /// <summary>言語のファイルと manifest を書き出す。size と sha256 は、書き出したファイルそのものから求める。</summary>
    public static Manifest Write(string outDir, string dbVersion, IReadOnlyList<DistDb> dbs, bool pretty)
    {
        var files = new Dictionary<string, ManifestFile>(StringComparer.Ordinal);
        foreach (var db in dbs)
        {
            var name = LanguageFileName(db.Language);
            var path = Path.Combine(outDir, name);
            Exporter.Write(path, db, pretty);

            var bytes = File.ReadAllBytes(path);
            files[db.Language] = new ManifestFile(name, bytes.LongLength, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }

        var manifest = new Manifest(Exporter.SchemaVersion, dbVersion, files);
        // manifest は小さいので、人が読めるように常に整形する
        Exporter.WriteJson(Path.Combine(outDir, ManifestFileName), manifest, pretty: true);
        return manifest;
    }

    /// <summary>前のリリースとの比較の結果。</summary>
    /// <param name="PreviousVersion">前のリリースの db_version。読めなかったときは null。</param>
    /// <param name="Removed">前のリリースから消えていて、removed.yaml に書いてあった id。</param>
    public sealed record CompareResult(string? PreviousVersion, IReadOnlyList<RemovedDef> Removed);

    /// <summary>
    /// 前のリリース（manifest と言語のファイルがあるフォルダ）と比べる。
    /// 一度リリースした段階と用語の id が消えていればエラー（アプリは進行度を段階の id で保存している）。
    /// ただし removed.yaml に書いた id は、消えていてもエラーにしない。
    /// checkVersion なら、db_version が前のリリースより大きいことも確かめる。
    /// </summary>
    public static CompareResult ComparePrevious(string folder, IReadOnlyList<DistDb> dbs, IReadOnlyList<RemovedDef> removed,
        string dbVersion, bool checkVersion, Reporter reporter)
    {
        var allowed = removed.ToDictionary(r => (r.Kind, r.Id));
        var removedNow = new List<RemovedDef>();
        void NoteRemoved(RemovedDef r)
        {
            if (!removedNow.Contains(r)) removedNow.Add(r);
        }

        var display = folder.Replace('\\', '/').TrimEnd('/');
        var manifestPaths = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "manifest-v*.json").Order(StringComparer.Ordinal).ToArray()
            : [];
        if (manifestPaths.Length != 1)
        {
            var found = manifestPaths.Length == 0 ? "ありません" : $"{manifestPaths.Length} 個あります";
            reporter.Error(SourceRef.WholeFile(display + "/"), $"前のリリースの manifest（manifest-v*.json）が{found}。1個だけ置いてください");
            return new CompareResult(null, removedNow);
        }

        var manifestPath = manifestPaths[0];
        var manifestDisplay = $"{display}/{Path.GetFileName(manifestPath)}";
        PreviousManifest previous;
        try
        {
            previous = PreviousManifest.Read(manifestPath);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            reporter.Error(SourceRef.WholeFile(manifestDisplay), $"前のリリースの manifest を読めません（{ex.Message}）");
            return new CompareResult(null, removedNow);
        }

        if (previous.SchemaVersion > Exporter.SchemaVersion)
        {
            reporter.Error(SourceRef.WholeFile(manifestDisplay),
                $"前のリリースの形式の版（{previous.SchemaVersion}）が、この DbBuilder の版（{Exporter.SchemaVersion}）より新しくなっています");
        }

        if (checkVersion && string.CompareOrdinal(dbVersion, previous.DbVersion) <= 0)
        {
            reporter.Error(SourceRef.WholeFile(manifestDisplay),
                $"db_version「{dbVersion}」が、前のリリースの「{previous.DbVersion}」より大きくありません。リリースのたびに版を大きくしてください");
        }

        var byLanguage = dbs.ToDictionary(d => d.Language, StringComparer.Ordinal);
        foreach (var (language, file) in previous.Files)
        {
            var fileDisplay = $"{display}/{file.Name}";
            if (!byLanguage.TryGetValue(language, out var db))
            {
                reporter.Error(SourceRef.WholeFile(fileDisplay), $"前のリリースにあった言語「{language}」を書き出していません（--lang に入れてください）");
                continue;
            }

            var path = Path.Combine(folder, file.Name);
            if (!File.Exists(path))
            {
                reporter.Error(SourceRef.WholeFile(fileDisplay), "前のリリースの言語のファイルがありません");
                continue;
            }
            var bytes = File.ReadAllBytes(path);
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (bytes.LongLength != file.Size || sha256 != file.Sha256)
            {
                reporter.Error(SourceRef.WholeFile(fileDisplay), "前のリリースの言語のファイルが、manifest の size・sha256 と合いません");
                continue;
            }

            PreviousIds ids;
            try
            {
                ids = PreviousIds.Read(bytes);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                reporter.Error(SourceRef.WholeFile(fileDisplay), $"前のリリースの言語のファイルを読めません（{ex.Message}）");
                continue;
            }

            var stageIds = db.Stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var id in ids.StageIds.Where(id => !stageIds.Contains(id)))
            {
                if (allowed.TryGetValue((RemovedDef.Stage, id), out var r))
                {
                    NoteRemoved(r);
                    continue;
                }
                reporter.Error(SourceRef.WholeFile(Loader.StagesFile),
                    $"段階「{id}」が消えています（前のリリース {previous.DbVersion} の {language} にあります）。一度リリースした段階の id は、変えられません。" +
                    $"消すときは {Loader.RemovedFile} に書いてください");
            }

            var termIds = db.Terms.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var (id, category) in ids.Terms.Where(t => !termIds.Contains(t.Id)))
            {
                if (allowed.TryGetValue((RemovedDef.Term, id), out var r))
                {
                    NoteRemoved(r);
                    continue;
                }
                var where = $"前のリリース {previous.DbVersion} の {language} にあります";
                // 日本語以外のJSONには、その言語の name がある用語だけが入る
                if (language != Rules.BaseLanguage) where += $"。{language} の name を消したときもこうなります";
                reporter.Error(SourceRef.WholeFile($"{Loader.TermsFolder}/{category}/{id}.yaml"),
                    $"用語「{id}」が消えています（{where}）。一度リリースした用語の id は、変えられません。" +
                    $"消すときは {Loader.RemovedFile} に書いてください");
            }
        }

        return new CompareResult(previous.DbVersion, removedNow);
    }

    private sealed record PreviousManifest(int SchemaVersion, string DbVersion, IReadOnlyList<KeyValuePair<string, ManifestFile>> Files)
    {
        public static PreviousManifest Read(string path)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = doc.RootElement;
            var files = root.GetProperty("files").EnumerateObject()
                .Select(p => KeyValuePair.Create(p.Name, new ManifestFile(
                    RequiredString(p.Value, "name"),
                    p.Value.GetProperty("size").GetInt64(),
                    RequiredString(p.Value, "sha256"))))
                .ToList();
            foreach (var (_, file) in files)
            {
                // フォルダの外を指すファイル名は受け付けない
                if (file.Name != Path.GetFileName(file.Name)) throw new FormatException($"ファイル名「{file.Name}」にフォルダが含まれています");
            }
            return new PreviousManifest(
                root.GetProperty("schema_version").GetInt32(),
                RequiredString(root, "db_version"),
                files);
        }
    }

    // 比べるのは段階と用語の id だけ。形式の版を上げて stages・terms の形が変わったら、ここも合わせる。
    private sealed record PreviousIds(IReadOnlyList<string> StageIds, IReadOnlyList<(string Id, string Category)> Terms)
    {
        public static PreviousIds Read(byte[] json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var stages = root.GetProperty("stages").EnumerateArray()
                .Select(s => RequiredString(s, "id"))
                .ToList();
            var terms = root.GetProperty("terms").EnumerateArray()
                .Select(t => (RequiredString(t, "id"), RequiredString(t, "category")))
                .ToList();
            return new PreviousIds(stages, terms);
        }
    }

    private static string RequiredString(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new FormatException($"{name} が null です");
}
