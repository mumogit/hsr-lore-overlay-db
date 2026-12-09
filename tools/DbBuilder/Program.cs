using System.Globalization;
using System.Text;

namespace DbBuilder;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (OptionsException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine();
            Console.Error.WriteLine(Options.Usage);
            return 2;
        }

        if (options.ShowHelp)
        {
            Console.WriteLine(Options.Usage);
            return 0;
        }

        var root = options.Root ?? FindRoot(Directory.GetCurrentDirectory());
        if (root is null || !File.Exists(Path.Combine(root, Loader.StagesFile)))
        {
            Console.Error.WriteLine($"{Loader.StagesFile} が見つかりません。--root で用語DBのフォルダを指定してください。");
            return 2;
        }

        var reporter = new Reporter();
        var stages = Loader.LoadStages(root, reporter);
        var terms = Loader.LoadTerms(root, reporter);
        var removed = Loader.LoadRemoved(root, reporter);
        Validator.Check(stages, terms, removed, reporter);

        reporter.Print(Console.Out);
        Console.WriteLine($"段階 {stages.Count} 件、用語 {terms.Count} 件を読みました（エラー {reporter.ErrorCount} 件、警告 {reporter.WarningCount} 件）");

        if (reporter.ErrorCount > 0)
        {
            Console.WriteLine("エラーがあるので、JSONは出力しません。");
            return 1;
        }
        if (options.CheckOnly && options.Previous is null) return 0;

        var dbVersion = options.DbVersion ?? DateTime.UtcNow.ToString(Rules.DbVersionFormat, CultureInfo.InvariantCulture);
        var dbs = options.Languages.Select(language => Exporter.Build(language, dbVersion, stages, terms)).ToList();

        // 前のリリースと比べる（段階・用語の id が消えていないか。消してよいのは removed.yaml に書いた id だけ。
        // リリースのときは、版が大きくなっているかも）
        if (options.Previous is { } previousDir)
        {
            var compare = new Reporter();
            var result = Release.ComparePrevious(previousDir, dbs, removed, dbVersion, checkVersion: options.Release, compare);
            compare.Print(Console.Out);
            if (compare.ErrorCount > 0)
            {
                Console.WriteLine($"前のリリースとの比較でエラーが {compare.ErrorCount} 件あるので、JSONは出力しません。");
                return 1;
            }
            if (result.Removed.Count == 0)
            {
                Console.WriteLine($"前のリリース（{result.PreviousVersion}）と比べました。段階と用語の id は消えていません。");
            }
            else
            {
                var list = string.Join("、", result.Removed.Select(r => $"{(r.Kind == RemovedDef.Stage ? "段階" : "用語")}「{r.Id}」"));
                Console.WriteLine($"前のリリース（{result.PreviousVersion}）と比べました。消えた id は {Loader.RemovedFile} に書いたものだけです（{list}）。");
            }
        }
        if (options.CheckOnly) return 0;

        var outDir = options.Out ?? (options.Release ? Path.Combine(root, "dist", "release") : Path.Combine(root, "dist"));
        Directory.CreateDirectory(outDir);

        if (options.Release)
        {
            var manifest = Release.Write(outDir, dbVersion, dbs, options.Pretty);
            foreach (var db in dbs)
            {
                var file = manifest.Files[db.Language];
                Console.WriteLine($"出力しました: {Path.Combine(outDir, file.Name)}（{db.Language}、段階 {db.Stages.Count} 件、用語 {db.Terms.Count} 件、{file.Size} バイト、SHA-256 {file.Sha256}）");
            }
            Console.WriteLine($"出力しました: {Path.Combine(outDir, Release.ManifestFileName)}（版 {dbVersion}）");
            return 0;
        }

        foreach (var db in dbs)
        {
            var path = Path.Combine(outDir, $"{db.Language}.json");
            Exporter.Write(path, db, options.Pretty);
            Console.WriteLine($"出力しました: {path}（{db.Language}、段階 {db.Stages.Count} 件、用語 {db.Terms.Count} 件、版 {dbVersion}）");
        }
        return 0;
    }

    /// <summary>今のフォルダから上にたどって、stages.yaml があるフォルダを探す。</summary>
    private static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, Loader.StagesFile))) return dir.FullName;
        }
        return null;
    }
}

internal sealed class OptionsException(string message) : Exception(message);

internal sealed class Options
{
    public string? Root { get; private set; }
    public string? Out { get; private set; }
    public List<string> Languages { get; private set; } = [Rules.BaseLanguage];
    public string? DbVersion { get; private set; }
    public bool Pretty { get; private set; }
    public bool CheckOnly { get; private set; }
    public bool Release { get; private set; }
    public string? Previous { get; private set; }
    public bool ShowHelp { get; private set; }

    public const string Usage = """
        使い方: DbBuilder [オプション]

        用語DB（stages.yaml、terms/、removed.yaml）を検証し、配信用のJSONを <出力先>/<言語>.json に書き出します。
        エラーがあれば終了コード 1 を返し、JSONは書き出しません（警告だけなら書き出します）。

        オプション:
          --root <フォルダ>      用語DBのフォルダ（既定: 今のフォルダから上にたどって stages.yaml を探す）
          --out <フォルダ>       出力先（既定: <root>/dist。--release のときは <root>/dist/release）
          --lang <言語,...>      書き出す言語（既定: ja。使える値: ja, en, ko, zh-hans, zh-hant）
          --db-version <版>      JSONに書く版。形式は yyyy.MM.dd.HHmm（既定: 今のUTCの日時）
          --pretty               JSONを読みやすく整形する
          --check                検証だけして、JSONは書き出さない
          --release              GitHub Releases に置く形で書き出す。ファイル名に形式の版を入れ
                                 （<言語>-v1.json）、manifest-v1.json も書く
          --previous <フォルダ>  前のリリースのファイル（manifest-v*.json と言語のファイル）があるフォルダ。
                                 段階・用語の id が消えていればエラーにする（removed.yaml に書いた id は
                                 除く）。--release のときは、版が前のリリースより大きいことも確かめる
          -h, --help             この説明を表示する
        """;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string Value() => i + 1 < args.Length ? args[++i] : throw new OptionsException($"{arg} の値がありません");

            switch (arg)
            {
                case "--root": o.Root = Path.GetFullPath(Value()); break;
                case "--out": o.Out = Path.GetFullPath(Value()); break;
                case "--db-version":
                    o.DbVersion = Value();
                    if (!Rules.IsDbVersion(o.DbVersion))
                    {
                        throw new OptionsException($"--db-version「{o.DbVersion}」は yyyy.MM.dd.HHmm の形（例: 2026.12.07.0300）で書いてください");
                    }
                    break;
                case "--pretty": o.Pretty = true; break;
                case "--check": o.CheckOnly = true; break;
                case "--release": o.Release = true; break;
                case "--previous": o.Previous = Path.GetFullPath(Value()); break;
                case "-h" or "--help": o.ShowHelp = true; break;
                case "--lang":
                    var languages = Value().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    foreach (var lang in languages)
                    {
                        if (Array.IndexOf(Rules.Languages, lang) < 0)
                        {
                            throw new OptionsException($"--lang に「{lang}」は使えません（使える値: {string.Join(", ", Rules.Languages)}）");
                        }
                    }
                    if (languages.Length == 0) throw new OptionsException("--lang の値がありません");
                    o.Languages = languages.Distinct().ToList();
                    break;
                default:
                    throw new OptionsException($"知らないオプションです: {arg}");
            }
        }
        if (o.CheckOnly && o.Release) throw new OptionsException("--check と --release は一緒に使えません");
        return o;
    }
}
