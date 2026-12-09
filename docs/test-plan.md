# 用語DB テスト項目書

用語DB（このリポジトリ）が決めたとおりに動くことを確かめるための項目と手順。対象は、検証と配信用の JSON を作る `tools/DbBuilder`、申請を読む `tools/RequestTool`、Issue のフォーム（`.github/ISSUE_TEMPLATE/`）、GitHub Actions（`.github/workflows/`）、配信（GitHub Releases）と、アプリとの約束。

- 決まりそのものは [design.md](design.md)（7章 配信形式、8章 自動チェック、10章 用語の申請）と [CONTRIBUTING.md](../CONTRIBUTING.md) にある。この文書は、それを**どう確かめるか**だけを書く。食い違ったら design.md が正しい（この文書を直す）
- 用語の中身の正しさ（事実、ネタバレの段階、写した文章）は、ここでは確かめない。Pull Request のレビューで見る（[PR のテンプレート](../.github/pull_request_template.md)のチェックリスト）
- アプリから Google フォーム・Issue・PR までを通して試す項目（E2E）は、アプリの [docs/test-plan.md](https://github.com/mumogit/hsr-lore-overlay/blob/main/docs/test-plan.md) にある。この文書は用語DBの側だけ

## 1. 目的と使い方

### いつ使うか

| とき | やること |
|---|---|
| Pull Request ごと | 下の表で、変えたものに当たる項目。用語だけの PR なら、自動の検証（DB-A-01）が通れば足りる |
| リリースの前（アプリの版の公開、リポジトリの公開） | 4章のチェックリスト |
| Actions（`.github/workflows/`）か `tools/RequestTool` を変えたあと | 下の表の該当する行。GitHub の上でしか確かめられない項目（DB-M-）は、main に入れたあとに試す（ワークフローは main のものが動くため） |
| スキーマ（`schema/`）を変えたあと | 下の表の「スキーマ」の行 |

### 変えたものと、やる項目

| 変えたもの | やる項目 |
|---|---|
| 用語（`terms/`）・`removed.yaml` | DB-L-01、DB-L-02（PR では DB-A-01 が同じことをする）。用語を消したときは DB-L-05 の形になっているか（`removed.yaml` に書いたか） |
| `stages.yaml` | DB-L-01、DB-L-02、DB-L-17（段階の選択肢の番号がずれないか）。マージのあと DB-A-04、DB-A-07、DB-M-14 |
| スキーマ（`schema/`） | DB-L-01、DB-L-18。項目の形を変えたら DB-L-03、DB-L-04、DB-L-20。`schema_version` を上げるとき（design.md 7章「形式の版」）は DB-L-07 とアプリ側の対応も |
| `tools/DbBuilder/` | DB-L-01〜DB-L-09、DB-L-10（RequestTool の見本も DbBuilder で確かめるため）、DB-L-20 |
| `tools/RequestTool/` | DB-L-10〜DB-L-18。マージのあと DB-A-07 と、変えたところに当たる DB-M-04〜DB-M-13 |
| Issue のフォーム（`.github/ISSUE_TEMPLATE/`） | DB-L-10、DB-L-17、DB-L-21、DB-L-22。マージのあと DB-M-03。**欄の見出しは変えない**（Actions・Google フォームのスクリプト・アプリが目印にしている。design.md 10章「欄」） |
| `validate.yml` | DB-A-01、DB-A-02、DB-A-03 |
| `release.yml` | DB-L-06（版の比べ方）、マージのあと DB-A-04、DB-A-05、必要なら DB-A-06 |
| `stage-options.yml` | DB-L-17、マージのあと DB-A-07 |
| `request.yml` | DB-L-10、マージのあと DB-M-04〜DB-M-13 |
| `request-cleanup.yml` | マージのあと DB-A-08 |
| 文書だけ（`docs/`・README など） | なし |

## 2. 環境と準備

| 道具 | 使う項目 | メモ |
|---|---|---|
| .NET 10 SDK | DB-L- のほぼすべて | PATH にないときは `C:\Program Files\dotnet\dotnet.exe`。bash では `export PATH="$PATH:/c/Program Files/dotnet"` |
| bash（Windows なら Git Bash） | DB-L-05〜DB-L-10 | `run.sh` は bash で動く |
| Python 3 | DB-L-04、DB-L-10、DB-L-17 | `run.sh` が結果の JSON を読むのに使う（jq のない Windows でも動くように） |
| GitHub CLI（`gh`） | DB-L-02 などの前のリリースの取得、DB-A-、DB-M- | `gh auth login` 済みで、このリポジトリを読めること。DB-M- の「受付」を付ける項目は書き込み権限が要る |

### 前のリリースのファイルを取る（`--previous` に渡す）

`--previous` には、最新のリリースの `manifest-v1.json` と `ja-v1.json` を置いたフォルダを渡す（design.md 7章「手元で作る」）。Actions（validate・release・request）が使うのも同じもの（タグが `db-` で始まるリリースのうち一番新しいもの）。

```bash
prev=$(mktemp -d)
gh release download --repo mumogit/hsr-lore-overlay-db --pattern "*.json" --dir "$prev"   # 「latest」のリリースを取る
ls "$prev"                                                                                  # manifest-v1.json と ja-v1.json
```

- `--dir` のフォルダは毎回空のものにする（`manifest-v*.json` が2つあると DbBuilder がエラーにする）
- 下の手順の `$prev` はこのフォルダ。`$work` は作業用の空のフォルダ（`work=$(mktemp -d)`）

### 用語DBの写しを作る（失敗する場合を試す項目）

DB-L-05 のように用語を消して試すときは、リポジトリを直接変えず、写しを作って `--root` で渡す。DbBuilder が読むのは `stages.yaml`・`removed.yaml`・`terms/` だけ。

```bash
copy=$(mktemp -d)
cp -r stages.yaml removed.yaml terms "$copy"/
dotnet run --project tools/DbBuilder -- --root "$copy" --check --previous "$prev"
```

## 3. 項目の一覧

項目の ID は `DB-<区分>-<番号>`。区分は次の3つ。番号は一度付けたら使い回さない（項目をなくしたら「欠番」と書いて残す）。

| 区分 | 記号 | 内容 |
|---|---|---|
| 自動・手元 | `L` | 手元のコマンドで確かめる。リポジトリも GitHub も変えない |
| 自動・Actions | `A` | GitHub Actions の実行（PR、main への push、手動の実行）の結果を見て確かめる |
| 手動・GitHub の上 | `M` | GitHub の上で Issue・印・設定を操作して確かめる（DB-M-14 だけは Google フォームの上） |

手順のコマンドは、リポジトリのいちばん上のフォルダで、bash で打つ形で書く。

### 3.1 DbBuilder（検証と配信用の JSON）

#### DB-L-01 検証が通る

- 区分: 自動・手元 ／ 対象: DbBuilder の検証（design.md 8章の表）
- 前提: なし
- 手順: `dotnet run --project tools/DbBuilder -- --check`
- 期待結果: 終了コード 0。最後の行が `段階 N 件、用語 M 件を読みました（エラー 0 件、警告 0 件）`
- 確かめ方: N が `stages.yaml` の段階の数、M が `terms/` の `.yaml` の数（`ls terms/*/*.yaml | wc -l`）と同じ。警告は 0 件が望ましい（警告だけなら JSON は出るが、PR では理由を書く）

#### DB-L-02 最新のリリースから id が消えていない

- 区分: 自動・手元 ／ 対象: `--previous`（id の比較）
- 前提: 2章のとおり `$prev` に最新のリリースを取った
- 手順: `dotnet run --project tools/DbBuilder -- --check --previous "$prev"`
- 期待結果: 終了コード 0。`前のリリース（<版>）と比べました。段階と用語の id は消えていません。`（`removed.yaml` に書いた id を消したときは `消えた id は removed.yaml に書いたものだけです（…）`）
- 確かめ方: 出力の `<版>` が `gh release list --limit 1` の「Latest」の版と同じ

#### DB-L-03 リリース用のファイルを作れる（manifest が合う）

- 区分: 自動・手元 ／ 対象: `--release`、`manifest-v1.json`
- 前提: `$prev` に最新のリリース
- 手順: `dotnet run --project tools/DbBuilder -- --release --previous "$prev" --out "$work/release"`
- 期待結果: 終了コード 0。`$work/release` に `ja-v1.json` と `manifest-v1.json` の2つだけができる。manifest の `schema_version` が `1`、`db_version` が `yyyy.MM.dd.HHmm`（今の UTC）、`files.ja` の `name`・`size`・`sha256` が `ja-v1.json` そのものと合う
- 確かめ方: DB-L-04 のスクリプトが `OK` を出す（manifest の照合も含む）。release.yml の「manifest と添付するファイルを照合する」と同じことを手元でする

#### DB-L-04 配信用の JSON の形がアプリとの約束どおり

- 区分: 自動・手元 ／ 対象: `ja-v1.json` の形（design.md 7章）
- 前提: DB-L-03 で `$work/release` を作った（最新のリリースそのものを確かめるときは `$prev`）
- 手順:

  ```bash
  PYTHONIOENCODING=utf-8 python -I - "$work/release" <<'EOF'
  import hashlib, json, os, sys
  d = sys.argv[1]
  m = json.load(open(os.path.join(d, "manifest-v1.json"), encoding="utf-8"))
  f = m["files"]["ja"]
  raw = open(os.path.join(d, f["name"]), "rb").read()
  assert m["schema_version"] == 1 and f["name"] == "ja-v1.json"
  assert f["size"] == len(raw) and f["sha256"] == hashlib.sha256(raw).hexdigest(), "manifest と合わない"
  j = json.loads(raw)
  assert j["schema_version"] == 1 and j["db_version"] == m["db_version"] and j["language"] == "ja"
  n = len(j["stages"])
  assert all({"id", "chapter", "arc", "title", "version"} <= set(s) for s in j["stages"])
  cats = {"character", "species", "faction", "place", "concept", "item", "event", "title", "other"}
  for t in j["terms"]:
      assert {"id", "category", "name", "surfaces", "match", "first_appears", "stages"} <= set(t), t["id"]
      assert t["category"] in cats, (t["id"], t["category"])
      assert 0 <= t["first_appears"] <= t["stages"][0]["from"] < n, t["id"]
      assert all(0 <= s["from"] < n for s in t["surfaces"] + t["stages"]), t["id"]
      assert "real_name" not in t or t["category"] == "character", t["id"]
  print(f"OK: db_version {j['db_version']}、段階 {n}、用語 {len(j['terms'])}")
  EOF
  ```

- 期待結果: `OK: db_version …、段階 N、用語 M` が出る（N・M は DB-L-01 と同じ）
- 確かめ方: 出力。項目を足したとき（design.md 7章）は、このスクリプトの項目の一覧も足す。アプリが実際に読めるかは DB-L-20

#### DB-L-05 id を消すとエラーになり、`removed.yaml` に書くと通る

- 区分: 自動・手元 ／ 対象: `--previous` の id の比較、`removed.yaml`
- 前提: `$prev` に最新のリリース。2章のとおり写し `$copy` を作った
- 手順:
  1. ほかの用語の `related` から参照されていない用語を1つ選び、写しから消す（例: `rm "$copy/terms/character/hook.yaml"`）
  2. `dotnet run --project tools/DbBuilder -- --root "$copy" --check --previous "$prev"`
  3. 写しの `removed.yaml` に、その id を書き足す（`- id: hook` ／ `kind: term` ／ `date: <今日>` ／ `reason: テスト`）
  4. もう一度 2. を実行する
  5. （段階も試すとき）新しい写しで `stages.yaml` から、どの用語も参照していない段階を1つ消して 2.〜4. と同じことをする（`kind: stage`）
- 期待結果: 2. は終了コード 1、`用語「hook」が消えています（前のリリース <版> の ja にあります）。…消すときは removed.yaml に書いてください`。4. は終了コード 0、`消えた id は removed.yaml に書いたものだけです（用語「hook」）`
- 確かめ方: 出力と終了コード（`echo $?`）。参照されている用語を消すと、先に `related の用語「…」がありません` のエラーになる（それも正しい動き）

#### DB-L-06 版が前のリリースより大きくないとリリースしない（リリースの名前・分が重なったとき）

- 区分: 自動・手元 ／ 対象: `--release --previous` の版の比較。release.yml が同じ分に2回動いたときと同じ状況
- 前提: `$prev` に最新のリリース
- 手順: `ver=$(python -I -c "import json,sys;print(json.load(open(sys.argv[1]))['db_version'])" "$prev/manifest-v1.json")` のあと、`dotnet run --project tools/DbBuilder -- --release --previous "$prev" --db-version "$ver" --out "$work/same"`
- 期待結果: 終了コード 1。`db_version「<版>」が、前のリリースの「<版>」より大きくありません。リリースのたびに版を大きくしてください`。`$work/same` にファイルができない
- 確かめ方: 出力と終了コード。release.yml では `db_version` は `date -u +%Y.%m.%d.%H%M` なので、同じ分に2回動くと2回目がこの形で止まり、リリースは作られない（DB-A-06）

#### DB-L-07 前のリリースの形式の版が新しいとエラー

- 区分: 自動・手元 ／ 対象: `schema_version` の比較（design.md 7章「形式の版」）
- 前提: `$prev` に最新のリリース
- 手順: `$prev` を別のフォルダ（`$work/prev-v2`）に写し、`manifest-v1.json` の `"schema_version": 1` を `2` に書き換えて、`dotnet run --project tools/DbBuilder -- --check --previous "$work/prev-v2"`
- 期待結果: 終了コード 1。`前のリリースの形式の版（2）が、この DbBuilder の版（1）より新しくなっています`
- 確かめ方: 出力と終了コード

#### DB-L-08 前のリリースのファイルが manifest と合わないとエラー

- 区分: 自動・手元 ／ 対象: 前のリリースの `size`・`sha256` の照合
- 前提: `$prev` に最新のリリース
- 手順: `$prev` を `$work/prev-bad` に写し、`printf ' ' >> "$work/prev-bad/ja-v1.json"` で1バイト足して、`dotnet run --project tools/DbBuilder -- --check --previous "$work/prev-bad"`
- 期待結果: 終了コード 1。`前のリリースの言語のファイルが、manifest の size・sha256 と合いません`
- 確かめ方: 出力と終了コード。manifest が `$work/prev-bad` に2つある・ないときは `前のリリースの manifest（manifest-v*.json）が…。1個だけ置いてください` になる

#### DB-L-09 版の形が違うと使い方の誤りになる

- 区分: 自動・手元 ／ 対象: `--db-version` の形
- 前提: なし
- 手順: `dotnet run --project tools/DbBuilder -- --release --db-version 2026-12-09 --out "$work/bad"`
- 期待結果: 終了コード 2。`--db-version「2026-12-09」は yyyy.MM.dd.HHmm の形（例: 2026.12.07.0300）で書いてください` と使い方が出る
- 確かめ方: 出力と終了コード

### 3.2 RequestTool（申請を読む・用語ファイルを作る）

DB-L-10 の `run.sh` が、`tools/RequestTool/samples/` の見本の本文ごとに triage（Issue が立ったとき）と apply（「受付」が付いたとき）を動かし、PR にするものは DbBuilder の `--check` と `--previous`（今の用語DBから作ったリリースと比べる）に通るかを確かめる。用語DBの写しで動かすので、リポジトリは変わらない（design.md 10章「手元で試す」）。DB-L-11〜DB-L-16 は、その見本を申請の種類ごとに分けたもの。1つだけ見たいときも `run.sh` を流して該当する行を見る。

#### DB-L-10 申請の見本がすべて期待どおり

- 区分: 自動・手元 ／ 対象: RequestTool の triage・apply、DbBuilder との組み合わせ
- 前提: .NET 10 SDK、bash、Python 3
- 手順: `bash tools/RequestTool/samples/run.sh`（`-v` を付けると、作った YAML の差分と PR の本文・Issue のコメントも出る）
- 期待結果: 終了コード 0。最後の行が `すべて期待どおりでした（23 件）`。各行の頭が `OK`
- 確かめ方: 出力。見本を足したら件数も変わる（この行の件数を直す）。期待の列の意味は `run.sh` の頭のコメント

#### DB-L-11 用語の追加（A）

- 区分: 自動・手元 ／ 対象: 追加の申請（`申請:追加`）
- 前提・手順: DB-L-10
- 期待結果:

  | 見本 | triage | apply | 検証 | 確かめること |
  |---|---|---|---|---|
  | `a-add.md` | 読める | ok | 通る | `terms/faction/request-<番号>.yaml` ができ、`from: penacony-1` がある（前の形の種類「組織」・段階の答えも読める） |
  | `a-add-species.md` | 読める | ok | 通る | 種類「種族・生命体」→ `terms/species/`、幕間の段階 → `interlude-luofu-3` |
  | `a-name-only.md` | 説明待ち | stop | — | `説明待ち` を付ける。PR にしない |
  | `a-name-only-filled.md` | 読める | ok | 通る | 説明が入ったら `説明待ち` を外す。種類が空 → `terms/other/`、段階「分からない」→ 進行度（`penacony-finale`）に置く |
  | `a-duplicate.md` | 読める | stop | — | 半角カタカナの「ﾎﾀﾙ」を、今ある「ホタル」と同じ名前とみなして止める |

#### DB-L-12 解説の編集（B）

- 区分: 自動・手元 ／ 対象: 解説の申請（`申請:解説`）
- 前提・手順: DB-L-10
- 期待結果: `b-edit.md` は今ある段階の本文を置き換えて検証に通る。`b-edit-new-stage.md` は解説のない段階（`penacony-3`）に、段階の順の位置で新しく足して検証に通る

#### DB-L-13 段階の編集（C）

- 区分: 自動・手元 ／ 対象: 段階の申請（`申請:段階`）
- 前提・手順: DB-L-10
- 期待結果: `c-alias.md` は別名の `from` を `penacony-3` にする。`c-real-name-remove.md` は本名の `from` が初めて出る段階以前になるので `from` を外す。`c-real-name-invalid.md` は apply は ok だが、本名が明かされる段階に解説がないので DbBuilder の検証に通らない（Actions では PR を作らず Issue に書く）。`c-text.md`（解説の段階）は PR にせず止める

#### DB-L-14 気になる点の報告（D）

- 区分: 自動・手元 ／ 対象: 報告の申請（`申請:報告`）
- 前提・手順: DB-L-10（`-v` でコメントも見る）
- 期待結果: `d-report.md`・`d-report-name-only.md`・`d-report-leak.md`・`d-report-not-a-term.md` は apply が `noted`。用語ファイルは1つも変わらず、Issue に書くコメントに「報告を受け付けました」と、用語・見ていた段階・進行度・気になった点（見本の答えの文字のまま）が入る。気になった点ごとの一文も入る（`run.sh` が確かめる）: `d-report.md`（ネタバレだった・見ていた段階が進行度より前）は、先の情報が入っていないかを先に確かめる旨。`d-report-leak.md`（リーク・未実装の情報かも）は、いちばん先に確かめる旨と、リークの中身をこれ以上書かないよう頼む文。`d-report-not-a-term.md`（用語にしなくてよい。用語の id が空で名前から決まる）は、用語の範囲の決まりに照らして決める旨。triage の `急ぎ` の印は、気になった点が「ネタバレだった」「リーク・未実装の情報かも」の見本（`d-report.md`・`d-report-leak.md`）にだけ付き、ほかの報告の見本には付かない（`run.sh` が確かめる）。利用者の書いた「くわしく」「メモ」はコメントに写さない。`d-report-broken.md`（見ていた段階に「分からない」、気になった点が選択肢にない）は読めない

#### DB-L-15 壊れた本文

- 区分: 自動・手元 ／ 対象: triage の「読めない」の判定
- 前提・手順: DB-L-10
- 期待結果: `broken-headings.md`（見出しがない）、`broken-fields.md`（必須の欄が空・段階と種類が選択肢にない・同意がない）、`broken-stage-label.md`（今の形だが一覧にない段階）は、どれも triage が読めない（直すことをコメントに書く）、apply が stop

#### DB-L-16 悪意のある入力

- 区分: 自動・手元 ／ 対象: RequestTool の守り（design.md 10章「安全」）
- 前提・手順: DB-L-10（`-v` で作った YAML と PR の本文も見る）
- 期待結果:

  | 見本 | 中身 | 期待 |
  |---|---|---|
  | `malicious-spoof.md` | 本文の中に同じ見出し（`### 用語の名前`）をもう一度書いて、ほかの欄になりすます | 同じ見出しが2回あるので読めない。stop |
  | `malicious-path.md` | 用語の id に `../../.github/workflows/release` | id の形が違うので読めない。ファイルを探さない。stop |
  | `a-zero-width.md` | 名前・別名・説明にゼロ幅の文字・BOM | 取り除いてから読み、通る。作った YAML に見えない文字が残らない |
  | `malicious-values.md` | `$(…)`・`${{ … }}`・`@` の通知・YAML のタグ・`::set-env`・HTML・制御文字 | 文字列として扱い、通る。YAML では二重引用符などで安全に書かれ、PR の本文ではコードブロックの中に入る。何も実行されない |

- 確かめ方: `-v` の出力で、作った YAML と PR の本文に、上の文字が値としてだけ入っていること

#### DB-L-17 段階の選択肢が `stages.yaml` と合う

- 区分: 自動・手元 ／ 対象: `RequestTool stage-options`、Issue のフォーム4つ、`requests/stage-options.json`
- 前提: なし
- 手順:
  1. `dotnet run --project tools/RequestTool -c Release -- stage-options`
  2. `git status --porcelain -- .github/ISSUE_TEMPLATE requests`
- 期待結果: 1. が `段階の選択肢は変わりませんでした`、2. が何も出さない（`stages.yaml` を変えた PR では、変わったファイルを同じ PR に入れるか、マージのあとの DB-A-07 の PR に任せる）。同じ文の選択肢ができるときは、1. がエラーで止まる
- 確かめ方: 出力。`stages.yaml` を変えたときは、変わった選択肢の文が design.md 10章（「欄」）の形（`{舞台} 第{n}節「{題名}」`・`{舞台} 幕間{n}「{題名}」`・`{舞台} {章}「{題名}」`）になっていることと、**前からある選択肢の文が変わっていない**こと（同じ章の節・同じ舞台の幕間の前に差し込むと、後ろの番号がずれる。design.md 10章「欄」）を `git diff` で見る

#### DB-L-18 種類の一覧がそろっている

- 区分: 自動・手元 ／ 対象: `category` の値（スキーマ・DbBuilder・RequestTool・Issue のフォーム）
- 前提: なし
- 手順: 次の4か所を読み比べる
  - `schema/term.schema.json` の `category` の `enum`
  - `tools/DbBuilder/Rules.cs` の `Categories`
  - `tools/RequestTool/IssueForm.cs` の `KindChoices`（表示名と値の対応）
  - `.github/ISSUE_TEMPLATE/add.yml` の「種類」の選択肢
- 期待結果: 4か所とも同じ9つ（`character`・`species`・`faction`・`place`・`concept`・`item`・`event`・`title`・`other`）。フォームの選択肢は9つの表示名と `分からない`。前の選択肢（`OldKindChoices`）は読めるまま残っている
- 確かめ方: 読み比べ。値を変えたら DB-L-10（置き場所の期待）と DB-L-22 も

### 3.3 アプリとの約束

#### DB-L-19 配信の URL から最新の版を取れる

- 区分: 自動・手元 ／ 対象: `https://github.com/mumogit/hsr-lore-overlay-db/releases/latest/download/manifest-v1.json`（アプリの `DbUpdater.DefaultSource`）
- 前提: リポジトリが公開されている（非公開のあいだは、認証のないアプリからは取れない。`gh` で代わりに確かめる）
- 手順:
  - 公開のあと: `curl -sSL -o "$work/manifest.json" -w '%{http_code}\n' https://github.com/mumogit/hsr-lore-overlay-db/releases/latest/download/manifest-v1.json`。続けて `ja-v1.json` も同じ URL の形で取る
  - 非公開のあいだ: `gh release view --repo mumogit/hsr-lore-overlay-db --json tagName,assets --jq '{tagName,assets:[.assets[].name]}'`（タグを付けないと「Latest」のリリースを見る）
- 期待結果: 公開のあとは `200` で、取れた manifest の `db_version` が「Latest」の版と同じ。非公開のあいだは `tagName` が `gh release list --limit 1` の「Latest」と同じで、添付が `ja-v1.json` と `manifest-v1.json` の2つ
- 確かめ方: 出力。取れた2つを1つのフォルダに置いて DB-L-04 を流す

#### DB-L-20 アプリが配信用の JSON を読める

- 区分: 自動・手元 ／ 対象: `ja-v1.json` とアプリの `TermDb`（`SupportedSchemaVersion`）
- 前提: アプリのリポジトリ（`../hsr-lore-overlay`）がある。アプリのリポジトリでビルドするので、アプリのメンテナが試す
- 手順: アプリのリポジトリで `dotnet run --project tools/check/DialogShot -- <ja-v1.json> <出力フォルダ>`（DB-L-03 で作ったもの、または最新のリリースのもの）
- 期待結果: エラーなく終わり、`stage-choices.txt` に段階の数と同じ件数の選択肢と「分からない」が書かれる。アプリの `TermDb.SupportedSchemaVersion` と、manifest の `schema_version` が同じ
- 確かめ方: 出力。項目を足しただけならアプリは知らない項目を無視する。`schema_version` を上げるときは、アプリ側と同時に決める（design.md 7章）

#### DB-L-21 段階の選択肢の文がアプリ・Issue のフォーム・Google フォームで同じ

- 区分: 自動・手元 ／ 対象: 段階の選択肢の文（アプリの `TermRequest`、`requests/stage-options.json`、Issue のフォーム）
- 前提: DB-L-17 が通っている（Issue のフォームと `requests/stage-options.json` は同じ）。DB-L-20 で `stage-choices.txt` を作った
- 手順: `stage-choices.txt` の各行と、`requests/stage-options.json` の `stages[].label` の並び＋`unknown` を比べる

  ```bash
  PYTHONIOENCODING=utf-8 python -I - requests/stage-options.json <stage-choices.txt> <<'EOF'
  import json, sys
  j = json.load(open(sys.argv[1], encoding="utf-8"))
  want = [s["label"] for s in j["stages"]] + [j["unknown"]]
  got = [l.rstrip("\n") for l in open(sys.argv[2], encoding="utf-8-sig") if l.strip()]
  print("一致" if got == want else f"違う: {[(a, b) for a, b in zip(got, want) if a != b][:5]} 件数 {len(got)}/{len(want)}")
  EOF
  ```

- 期待結果: `一致`
- 確かめ方: 出力。Google フォームの側は DB-M-14

#### DB-L-22 種類・気になった点の選択肢と欄の見出しがアプリと同じ

- 区分: 自動・手元 ／ 対象: アプリの `TermRequest`（`Kinds`、気になった点の選択肢、欄の見出し）と Issue のフォーム
- 前提: アプリのリポジトリがある
- 手順: アプリの `src/HsrLoreOverlay/Request/TermRequest.cs` の種類・気になった点の選択肢・欄の見出しと、`.github/ISSUE_TEMPLATE/add.yml`（種類）・`report.yml`（気になった点）・4つのフォームの `label`（見出し）を読み比べる
- 期待結果: 文字が一字も違わない（種類は DB-L-18 の表示名＋`分からない`、気になった点は `分かりにくい`・`間違っていそう`・`ネタバレだった`・`リーク・未実装の情報かも`・`用語にしなくてよい`・`その他` の6つ、この順）
- 確かめ方: 読み比べ。アプリが Google フォームに答えを事前に入れるとき、一字でも違うとその欄が空で開く

### 3.4 Actions

#### DB-A-01 PR の検証（validate）が通る

- 区分: 自動・Actions ／ 対象: `validate.yml`（`pull_request`）
- 前提: PR を開いた（Actions が作った PR は、PR の画面の「Approve workflows to run」を押したときだけ動く。design.md 10章「検証（GITHUB_TOKEN で作る PR）」）
- 手順: PR の Checks で validate を開く
- 期待結果: 成功。「最新のリリースを取る」に `最新のリリース: db-<版>`、「検証とJSONの生成」に `前のリリース（<版>）と比べました。…`。成果物 `dist`（`ja.json`）が残る
- 確かめ方: `gh pr checks <PR の番号>`、`gh run view <実行の番号> --log`。エラーのときは PR の該当する行に注釈が付く

#### DB-A-02 PR の検証が、消えた id で失敗する

- 区分: 自動・Actions ／ 対象: `validate.yml` の `--previous`
- 前提: `validate.yml` を変えたとき。マージしない試しの PR を作れること
- 手順: 試しのブランチで、どこからも参照されていない用語を1つ消して PR を作る（DB-L-05 と同じ形。`removed.yaml` には書かない）
- 期待結果: validate が失敗し、`用語「…」が消えています` の注釈がその用語のファイルに付く
- 確かめ方: PR の Checks と Files changed の注釈。確かめたら PR を閉じてブランチを消す（3.6）

#### DB-A-03 main への push の検証

- 区分: 自動・Actions ／ 対象: `validate.yml`（`push` の main）
- 前提: PR をマージした
- 手順: `gh run list --workflow validate.yml --branch main --limit 3`
- 期待結果: マージのコミットの validate が成功
- 確かめ方: 一覧の結果

#### DB-A-04 main への push でリリースされる

- 区分: 自動・Actions ／ 対象: `release.yml`
- 前提: `terms/**`・`stages.yaml`・`schema/**`・`tools/DbBuilder/**` のどれかを変えた PR をマージした
- 手順: `gh run list --workflow release.yml --limit 3` で実行を見て、`gh release list --limit 3`
- 期待結果: release が成功し、`db-<版>` のリリースが「Latest」になる。添付は `manifest-v1.json` と `ja-v1.json`。「manifest と添付するファイルを照合する」に `ja-v1.json: … バイト、SHA-256 …（manifest と一致）`
- 確かめ方: 一覧と実行のログ。続けて DB-L-19・DB-L-04 を最新のリリースで流すと確か

#### DB-A-05 対象外の変更ではリリースされない

- 区分: 自動・Actions ／ 対象: `release.yml` の `paths`
- 前提: 文書だけ（`docs/`・README など）、`requests/`、`.github/` だけを変えた PR をマージした
- 手順: `gh run list --workflow release.yml --limit 3`
- 期待結果: そのマージのコミットでは release が動いていない。リリースの一覧も増えない
- 確かめ方: 一覧のコミット

#### DB-A-06 リリースの版（分）が重なったとき

- 区分: 自動・Actions ／ 対象: `release.yml` の `concurrency` と版の比べ方
- 前提: `release.yml` の版の付け方・比べ方を変えたときだけ。ふだんは DB-L-06 で代える。**試すと、中身の同じ新しい版のリリースが1つでき、アプリはそれを取り直す**（害はないが、試すのはリポジトリの公開の前がよい）
- 手順: 同じ分のうちに `gh workflow run release.yml --ref main` を2回続けて打つ
- 期待結果: 2つ目は1つ目が終わるまで待ち（`concurrency: release`）、1つ目がリリースを作る。2つ目は「検証してリリース用のファイルを作る」で `db_version「…」が、前のリリースの「…」より大きくありません` で失敗し、リリースを作らない。「Latest」は1つ目のまま
- 確かめ方: 2つの実行のログと `gh release list`。本当に起きたとき（短い時間に2つの PR をマージしたなど）は、1分以上たってから `gh workflow run release.yml --ref main` で2つ目の変更をリリースし直す

#### DB-A-07 段階の選択肢の作り直し（stage-options）

- 区分: 自動・Actions ／ 対象: `stage-options.yml`
- 前提: `stages.yaml`（または `.github/ISSUE_TEMPLATE/**`・`requests/**`・`tools/RequestTool/**`）を変えた PR をマージした。変えていないときは手動の実行（`gh workflow run stage-options.yml --ref main`）で試す
- 手順: `gh run list --workflow stage-options.yml --limit 3`、`gh pr list --head request/stage-options`
- 期待結果:
  - 選択肢が変わらないとき: 成功し、`段階の選択肢は今のままでよいので、PR は作りません`。PR はできない
  - 変わったとき: ブランチ `request/stage-options` の PR ができる。本文に4つのフォーム（`add.yml`・`edit.yml`・`stage.yml`・`report.yml`）と `requests/stage-options.json` が並ぶ。変わったファイルは、この5つのうちの変わったものだけ。前の PR が開いたままなら、新しい PR を作らずに上書きする
- 確かめ方: 一覧、PR の Files changed（DB-L-17 の「確かめ方」と同じことを見る）。この PR の validate は承認待ちになる（承認は要らない）

#### DB-A-08 承認されずに残った validate の実行が消える（request-cleanup）

- 区分: 自動・Actions ／ 対象: `request-cleanup.yml`
- 前提: Actions が作った PR（ブランチ `request/…`）を、validate を承認しないまま閉じた（マージも含む。DB-M-07 などの後片付けで起きる）
- 手順: `gh run list --workflow request-cleanup.yml --limit 3` と、`gh run list --workflow validate.yml --branch request/<番号>`
- 期待結果: request-cleanup が成功し、ログに `消しました: validate の実行 …（ジョブなし）`。そのブランチの github-actions[bot] の validate で、ジョブのない実行が一覧から消える。承認されて動いた実行と、人の push で動いた実行は `残します` で残る
- 確かめ方: ログと一覧

### 3.5 申請の Actions（GitHub の上）

GitHub の上で Issue を立て、印を付けて試す。Issue の立て方と後片付けは 3.6。どれも main の `request.yml`・RequestTool が動く。

#### DB-M-01 印がそろっている

- 区分: 手動・GitHub の上 ／ 対象: リポジトリの印（label）
- 前提: なし
- 手順: `gh label list --repo mumogit/hsr-lore-overlay-db`
- 期待結果: `申請:追加`・`申請:解説`・`申請:段階`・`申請:報告`・`受付`・`不受理`・`説明待ち`・`急ぎ` の8つがある（名前が一字も違わない）
- 確かめ方: 一覧。足りなければメンテナが作る（Issue のフォームは印がないと付けられない）

#### DB-M-02 Actions が PR を作れる設定になっている

- 区分: 手動・GitHub の上 ／ 対象: リポジトリの設定
- 前提: リポジトリの管理の権限
- 手順: Settings → Actions → General → Workflow permissions を見る
- 期待結果: 「Allow GitHub Actions to create and approve pull requests」が有効
- 確かめ方: 画面。無効だと DB-M-07 で PR を作れずに失敗する（design.md 10章）

#### DB-M-03 Issue のフォームが開け、欄と選択肢がそろっている

- 区分: 手動・GitHub の上 ／ 対象: `.github/ISSUE_TEMPLATE/` の4つ
- 前提: なし
- 手順: README の申請の表の4つのリンク（`issues/new?template=add.yml` など）を開く
- 期待結果: 4つとも開け、題の頭が `[追加] `・`[解説] `・`[段階] `・`[報告] `、印が `申請:…` で入る。段階の欄の選択肢が `requests/stage-options.json` と同じ（「初めて出る段階」と段階の申請の「今の段階」だけ最後に `分からない` がある）。必須の欄が design.md 10章の「欄」のとおり
- 確かめ方: 画面。プルダウンの最初と最後の数件を `requests/stage-options.json` と見比べる

#### DB-M-04 追加の申請が読める（triage）

- 区分: 手動・GitHub の上 ／ 対象: `request.yml` の triage
- 前提: DB-M-01
- 手順: 3.6 のとおり、`a-add.md` を本文にして、題 `[追加] テスト（消す）`、印 `申請:追加` で Issue を立てる
- 期待結果: triage が成功。印は `申請:追加` のまま。コメントは付かない
- 確かめ方: `gh run list --workflow request.yml --limit 3`、Issue の画面

#### DB-M-05 名前だけの申請に「説明待ち」が付き、説明を足すと外れる

- 区分: 手動・GitHub の上 ／ 対象: triage の `説明待ち`
- 前提: DB-M-01
- 手順: `a-name-only.md` を本文にして Issue を立てる。付いたのを見てから、本文の「説明」に説明を書き足して保存する（`a-name-only-filled.md` と同じ形）
- 期待結果: 立てたあと `説明待ち` が付き、説明を頼むコメントが付く。直したあと `説明待ち` が外れる
- 確かめ方: Issue の画面と、2回の triage の実行

#### DB-M-06 読めない申請にコメントが付き、直すとコメントが書き直される

- 区分: 手動・GitHub の上 ／ 対象: triage のコメント
- 前提: DB-M-01
- 手順: `broken-fields.md` を本文にして Issue を立てる。コメントを見てから、本文を `a-add.md` の形に直して保存する
- 期待結果: 立てたあと、何を直すかのコメントが1つ付く。直したあと、新しいコメントは増えず、同じコメントが `（本文が直り、読めるようになりました）` に書き直される
- 確かめ方: Issue のコメントの数と中身。利用者の書いた文字がコメントにそのまま出ていない

#### DB-M-07 「受付」で追加の PR ができる

- 区分: 手動・GitHub の上 ／ 対象: `request.yml` の accept（追加）
- 前提: DB-M-02。DB-M-04 の Issue がある
- 手順: `gh issue edit <番号> --add-label 受付`
- 期待結果: accept が成功。ブランチ `request/<番号>` の PR ができ、変わったファイルは `terms/<category>/request-<番号>.yaml` だけ。PR の本文に `Closes #<番号>`、id を英語の公式名に直す旨、申請の中身（コードブロックの中）。Issue に PR へのリンクのコメントが付く。PR の validate は承認待ちになる
- 確かめ方: Issue と PR の画面、`gh pr view <PR の番号> --json files`。**マージしない**（マージするとリリースされる）。3.6 のとおり片付ける

#### DB-M-08 「受付」で解説・段階の PR ができる

- 区分: 手動・GitHub の上 ／ 対象: accept（解説・段階の別名と本名）
- 前提: DB-M-02
- 手順: `b-edit.md`（題 `[解説] …`、印 `申請:解説`）と `c-alias.md`（題 `[段階] …`、印 `申請:段階`）で Issue を立て、それぞれに `受付` を付ける
- 期待結果: どちらも PR ができ、変わったファイルは今ある用語のファイル1つだけ。直した行のほかのコメントと並びが残っている
- 確かめ方: PR の Files changed。片付けは 3.6

#### DB-M-09 解説の段階を直す申請は PR にしない

- 区分: 手動・GitHub の上 ／ 対象: accept の stop
- 前提: DB-M-02
- 手順: `c-text.md` で Issue を立て、`受付` を付ける
- 期待結果: PR もブランチもできない。Issue に「メンテナが手で直す」旨のコメントが付き、`受付` が外れる
- 確かめ方: Issue の画面、`gh pr list --head request/<番号>` が空

#### DB-M-10 報告は「受付」でコメントだけ

- 区分: 手動・GitHub の上 ／ 対象: 報告の triage と accept（`noted`）
- 前提: DB-M-02
- 手順: `d-report.md` を本文にして、題 `[報告] テスト（消す）`、印 `申請:報告` で Issue を立て、triage を見てから `受付` を付ける
- 期待結果: triage は `急ぎ` を付け（気になった点が「ネタバレだった」のため）、`説明待ち` は付けない。受付のあと、PR もブランチもできず、「報告を受け付けました」と要点（用語・見ていた段階・進行度・気になった点、ネタバレの報告なので先に確かめる旨）のコメントが付く。`受付` は**外れない**。新しい選択肢を変えたときは `d-report-leak.md`・`d-report-not-a-term.md` でも同じことを試し、それぞれの一文が入ることを見る（`急ぎ` は `d-report-leak.md` には付き、`d-report-not-a-term.md` には付かない）
- 確かめ方: Issue の画面、`gh pr list --head request/<番号>` が空

#### DB-M-11 ブランチがもうあるときは止まる

- 区分: 手動・GitHub の上 ／ 対象: accept のブランチの確かめ
- 前提: DB-M-07 の PR とブランチが残っている（片付ける前に試す）
- 手順: その Issue の `受付` を外し、もう一度付ける
- 期待結果: 新しい PR を作らず、ブランチ `request/<番号>` がもうある旨のコメントが付き、`受付` が外れる。前の PR とブランチは変わらない
- 確かめ方: Issue の画面、ブランチの最後のコミットが変わっていない

#### DB-M-12 閉じた Issue・「不受理」の Issue では何もしない

- 区分: 手動・GitHub の上 ／ 対象: accept の Issue の状態の確かめ
- 前提: DB-M-02
- 手順: 追加の申請の Issue を2つ立て、1つは閉じてから、もう1つは `不受理` を付けてから、`受付` を付ける
- 期待結果: どちらも accept が PR を作らずに終わる（成功の扱い）。コメントもブランチもできない
- 確かめ方: accept の実行のログ、`gh pr list --head request/<番号>` が空

#### DB-M-13 書き込み権限のない人の「受付」では PR を作らない

- 区分: 手動・GitHub の上 ／ 対象: accept の権限の確かめ
- 前提: 書き込み権限のない（triage の権限だけの）別のアカウントがある。ないときは飛ばし、記録に理由を書く
- 手順: そのアカウントで、追加の申請の Issue に `受付` を付ける
- 期待結果: accept が「印を付けた人の権限を確かめる」で失敗し、`受付` が外れる。PR もブランチもできない
- 確かめ方: accept の実行のログ（`「受付」を付けた人に書き込み権限がありません`）、Issue の印

#### DB-M-14 Google フォームの段階の選択肢が同じ

- 区分: 手動（Google フォームの上。フォームを管理するメンテナ） ／ 対象: Google フォームの段階の選択肢（Apps Script が毎日4時に `requests/stage-options.json` から作り直す）
- 前提: `requests/stage-options.json` が main で変わってから、Apps Script が1回動いた（すぐ確かめたいときは、フォームを管理するメンテナがスクリプトを手で動かす）
- 手順: 公開中の Google フォームを開き、段階の質問（進行度・初めて出る段階・直す段階・今の段階・正しい段階・見ていた段階）の選択肢を見る
- 期待結果: 件数と文字が `requests/stage-options.json` と同じ。「分からない」は Issue のフォームと同じ質問にだけある（見ていた段階にはない）
- 確かめ方: 最初と最後の数件と件数を見比べる。Google フォームを編集できるのは、フォームを管理するメンテナだけ

アプリから Google フォームで送り、Issue と PR になるまで（E2E）は、アプリの [docs/test-plan.md](https://github.com/mumogit/hsr-lore-overlay/blob/main/docs/test-plan.md) で試す。

### 3.6 GitHub の上で試すときの手順と後片付け

**立てる**: 見本の本文で Issue を立てる。題は種類の頭（`[追加]`・`[解説]`・`[段階]`・`[報告]`）のあとに `テスト（消す）` を入れ、試しだと分かるようにする。

```bash
gh issue create --repo mumogit/hsr-lore-overlay-db --title "[追加] テスト（消す）" --label "申請:追加" --body-file tools/RequestTool/samples/a-add.md
```

- Issue のフォームから立ててもよい（DB-M-03 を兼ねる）。そのときは見本の答えを選ぶ
- リポジトリを公開したあとは、試しの Issue も誰でも見られる。まとめて試すのは公開の前がよい
- 試しの PR は**マージしない**（`terms/` が変わるので、マージするとリリースされる）

**片付ける**: 試し終わったら、次のことをする。

1. Actions が作った PR を、マージせずに閉じてブランチを消す: `gh pr close <PR の番号> --delete-branch --comment "テストの PR です"`
2. 閉じたあと DB-A-08 が動き、承認されずに残った validate の実行が消えたことを見る
3. 試しの Issue を閉じる: `gh issue close <番号> --reason "not planned" --comment "テストの Issue です"`
4. `gh pr list --search "head:request/"` と `git ls-remote --heads origin "request/*"` に、試しの PR・ブランチが残っていないことを見る（`request/stage-options` は DB-A-07 のもの。試しで作ったのでなければ残す）

- Issue の番号は使われたまま残る（Issue を消せるのは管理者だけで、消さなくてよい）

## 4. リリースの前のチェックリスト

### 用語DBのリリース（main へのマージのたび）

ふだんは PR の自動の検証と、マージのあとの自動のリリースで足りる。

- [ ] DB-A-01（PR の validate が通った）
- [ ] DB-A-04（リリースができ、「Latest」になった）
- [ ] `stages.yaml` を変えたとき: DB-A-07（選択肢の PR をマージした）、DB-M-14。アプリに同梱の DB の差し替えは、アプリのメンテナがする

### アプリの版の公開の前（1.0.0 など）・リポジトリの公開の前

前に試してから Actions・RequestTool・Issue のフォームが変わっていなければ、DB-M- は前の結果を使ってよい（記録に、前の日付を書く）。

**手元**
- [ ] DB-L-01、DB-L-02、DB-L-03、DB-L-04（今の main で）
- [ ] DB-L-05〜DB-L-09（DbBuilder が前の確かめから変わったとき）
- [ ] DB-L-10（申請の見本 23 件。DB-L-11〜DB-L-16 を含む）
- [ ] DB-L-17、DB-L-18
- [ ] DB-L-20、DB-L-21、DB-L-22（アプリの版と組み合わせて。アプリのメンテナ）

**GitHub**
- [ ] DB-M-01、DB-M-02、DB-M-03
- [ ] DB-M-04〜DB-M-12（申請の流れを一通り。終わったら 3.6 の後片付けと DB-A-08）
- [ ] DB-M-13（別のアカウントがあるとき）
- [ ] DB-A-03、DB-A-04（最後のマージで）、DB-A-07（手動の実行で、PR ができないこと）
- [ ] DB-M-14（フォームを管理するメンテナ）

**公開のあと**
- [ ] DB-L-19（認証なしで配信の URL から取れる）
- [ ] アプリの [docs/test-plan.md](https://github.com/mumogit/hsr-lore-overlay/blob/main/docs/test-plan.md) の、申請の E2E と自動更新の項目

## 5. 結果の記録のしかた

試した結果は、次の形の表で残す。

| 日付 | ID | 結果 | 試したもの | メモ |
|---|---|---|---|---|
| 2026-12-09 | DB-L-10 | 合格 | `main` `37448a3` | 21 件 |
| 2026-12-09 | DB-M-13 | 飛ばした | — | 書き込み権限のない別のアカウントがない |

- **日付**: 試した日（yyyy-MM-dd）
- **ID**: この文書の項目の ID。1行に1項目（まとめて試したときも分ける）
- **結果**: `合格`・`不合格`・`飛ばした` のどれか。`飛ばした` は理由をメモに書く
- **試したもの**: ブランチとコミット（短い形）、リリースなら `db-<版>`、Actions なら実行の URL
- **メモ**: 不合格のときは、出力の要点と、直した PR か Issue へのリンク。結果が期待と少し違うが合格にしたときは、その違い

残す場所:

- Pull Request ごと: PR の本文に、変えたものに当たる項目（1章の表）の結果を書く
- リリースの前のチェックリスト: リリースの準備の記録（アプリのリリースの Pull Request か、リリースのための Issue）に、チェックリストと結果の表を書く
- 不合格が出たときは、直すまでの Issue を立てる（題に ID を入れる。例: `DB-A-07 が失敗する`）。題を `[追加]` などで始めない（申請と取り違えられる）
