# hsr-lore-overlay-db

[hsr-lore-overlay](https://github.com/mumogit/hsr-lore-overlay) で使う、『崩壊：スターレイル』の用語DBです。**非公式・ファンメイド**です。
世界観の用語とキャラクター名の解説を、物語の進行度ごとの段階に分けて収録します。アプリは開拓者の進行度に合わせて、その段階までの解説だけを見せます。

> 序章から第五章（二相楽園）の Ver.4.7 までの開拓クエストと幕間の用語、運命と星神を収録しています。解説の本文は Claude が下書きしたものです。最初から完璧は目指さず、誤りや抜けは開拓者のみなさんと一緒に直していきます。気づいた点は、下の「追加・修正」の申請で知らせてください。

> [!WARNING]
> **ネタバレの注意**: [Issue](https://github.com/mumogit/hsr-lore-overlay-db/issues)（用語の申請）と、用語ファイル（[terms/](terms)。1つのファイルに、すべての段階の解説とメモが入っています）には、物語の後の章のネタバレ（人物の本名・正体、後の章で登場する人物など）が含まれることがあります。まだ進めていない章のネタバレを避けたい開拓者は、開かないでください。

## 構成

| 場所 | 内容 |
|---|---|
| [stages.yaml](stages.yaml) | 進行度の段階（開拓クエストと幕間のパート）の一覧 |
| [terms/](terms) | 用語。1用語1ファイル（`terms/<種類>/<id>.yaml`）。種類は「人物・個体」「種族・生命体」「組織・勢力」「場所・天体」「概念・法則」「物品・装備」「出来事・歴史」「称号・役職」「その他」の9つ（[CONTRIBUTING.md](CONTRIBUTING.md#用語ファイル)） |
| [removed.yaml](removed.yaml) | 一度配信したあとで消した段階・用語の `id` の一覧 |
| [schema/](schema) | ファイル形式の定義（JSON Schema。エディタの入力補完用） |
| [tools/DbBuilder/](tools/DbBuilder) | 検証と、配信用の JSON の生成 |
| [tools/RequestTool/](tools/RequestTool) | 用語の申請（Issue）を読み、用語ファイルを作る・直す（GitHub Actions で使う） |
| [.github/ISSUE_TEMPLATE/](.github/ISSUE_TEMPLATE) | 申請のフォーム（用語の追加・解説の編集・段階の編集・気になる点の報告） |
| [requests/](requests) | 申請のフォームの段階の選択肢の一覧（自動で作る） |
| [docs/design.md](docs/design.md) | 設計 |

## 追加・修正

用語辞典は、開拓者のみなさんと一緒に作っていきます。方法は、**申請する**（手軽）と、**Pull Request を送る**の2つです。

### 申請する

申請は4種類です。YAML を書く必要はありません。

| 申請 | こんなときに | Issue のフォーム |
|---|---|---|
| 用語の追加 | 載っていない用語を足したい（名前だけでもよい） | [用語の追加](https://github.com/mumogit/hsr-lore-overlay-db/issues/new?template=add.yml) |
| 解説の編集 | 解説の本文を直したい | [解説の編集](https://github.com/mumogit/hsr-lore-overlay-db/issues/new?template=edit.yml) |
| 段階の編集 | 別名・本名・解説が明かされる段階（ネタバレの区切り）を直したい | [段階の編集](https://github.com/mumogit/hsr-lore-overlay-db/issues/new?template=stage.yml) |
| 気になる点の報告 | 正しい本文は分からないが、解説が分かりにくい・間違っていそう・ネタバレだった・リークや未実装の情報かもしれない。用語にしなくてよいと思う | [気になる点の報告](https://github.com/mumogit/hsr-lore-overlay-db/issues/new?template=report.yml) |

申請は、次の3つのどこからでも送れます。

- アプリの申請の画面（用語の名前や進行度が入った状態で開きます）
- Google フォーム（アプリを使わない開拓者向け）
- GitHub の Issue のフォーム（上の表のリンク。GitHub のアカウントが要ります）

送る前に、次のことを知っておいてください。

- どこから送っても、GitHub の Issue になります。**Issue は公開されます**。申請した開拓者の名前や連絡先は聞きません。書かないでください
- 送った内容は CC BY-SA 4.0 で公開されます
- 「段階」の欄は、`二相楽園 第4節「生者、彼岸へ渡りて」` のように、舞台の名前と節（幕間なら `仙舟「羅浮」 幕間1「狐斎志異」`）で選びます
- 「気になる点の報告」は、気になった点（分かりにくい・間違っていそう・ネタバレだった・リーク・未実装の情報かも・用語にしなくてよい・その他）を選ぶだけで送れます。くわしく書くのは任意です

### 申請を送ったあと

1. GitHub Actions が Issue の本文を確かめます。読めないところがあれば、何を直すかを Issue のコメントに書きます（本文を直すと、もう一度読みます）
2. メンテナが申請を確かめて「受付」の印を付けると、Actions が用語ファイルを作るか直し、自動チェックを通してから Pull Request を作ります。Issue には、その Pull Request へのリンクが書かれます
3. メンテナが Pull Request で中身（新しい用語の `id`、ネタバレの段階、文章）を確かめてから取り込みます。取り込まれると Issue は閉じ、新しい版が自動で配信されます（下の「配信」）

次の2つは、Actions が Pull Request を作らず、メンテナが確かめて手で直します。

- 「気になる点の報告」: 直す本文がないため。「受付」の印が付くと、Actions が受け付けたことを Issue に書きます
- 「段階の編集」のうち、解説の段階を直すもの（事実を別の段階へ移すもの）: 本文の書き直しが要るため

Issue に付く印の意味は次のとおりです。

| 印 | 意味 |
|---|---|
| `申請:追加` | 用語の追加の申請（名前だけの申請も含む） |
| `申請:解説` | 解説の本文を直す申請 |
| `申請:段階` | 別名・本名・解説が明かされる段階（ネタバレの区切り）を直す申請 |
| `申請:報告` | 気になる点の報告（分かりにくい・間違っていそう・ネタバレだった・リーク・未実装の情報かも・用語にしなくてよい・その他） |
| `説明待ち` | 名前だけで、説明がまだない申請。**説明が分かる開拓者は、その Issue にコメントで書いてください**（その段階までに公式に明かされたことを、自分の言葉で。300字まで）。メンテナが本文に写すと、印が外れます |
| `急ぎ` | 気になる点の報告のうち、「ネタバレだった」「リーク・未実装の情報かも」のもの。メンテナが先に確かめます |
| `受付` | メンテナが受け付けた申請。Actions が Pull Request を作ります（気になる点の報告では、受け付けたことを Issue に書くだけです） |
| `不受理` | 取り込まない申請。理由を書いて閉じます |

- [「説明待ち」の申請の一覧](https://github.com/mumogit/hsr-lore-overlay-db/issues?q=is%3Aissue%20is%3Aopen%20label%3A%E8%AA%AC%E6%98%8E%E5%BE%85%E3%81%A1)は、開拓者のみなさんが説明を書ける用語の一覧です
- フォームの「段階」の選択肢は、物語の段階（[stages.yaml](stages.yaml)）が増えると、Actions が自動で作り直します（Issue のフォームと、Google フォームが読む [requests/stage-options.json](requests/stage-options.json)）

詳しい流れは [CONTRIBUTING.md](CONTRIBUTING.md#申請するとき) と [docs/design.md](docs/design.md) の10章にあります。

### Pull Request を送る

用語ファイルを直接書いて、Pull Request で送ることもできます。書き方とルールは [CONTRIBUTING.md](CONTRIBUTING.md) を見てください。要点は次のとおりです（申請の文章も同じです）。

- 公式に明かされた事実だけを、自分の言葉で書く（ゲーム内のテキストの引用は最小限にする。wiki などの文章を写さない）
- 未実装の情報やリーク情報は扱わない（実装済みの内容だけ）
- その段階より先の情報は書かない
- ゲームの画像・ロゴ・音声は使わない

## 検証と JSON の生成

.NET 10 SDK が必要です。

```
dotnet run --project tools/DbBuilder -- --check     # 検証だけ
dotnet run --project tools/DbBuilder -- --pretty    # 検証して dist/ja.json を生成
```

Pull Request と main への push のたびに、GitHub Actions で同じ検証が走ります。

ツール（DbBuilder・RequestTool）・申請のフォーム・Actions を変えたときと、リリースの前に確かめる項目と手順は、[docs/test-plan.md](docs/test-plan.md)（テスト項目書）にあります。

## 配信

main に用語・段階の変更が入ると、GitHub Actions が検証してから [GitHub Releases](https://github.com/mumogit/hsr-lore-overlay-db/releases) に新しい版を置きます（タグは `db-<版>`、添付は `manifest-v1.json` と `ja-v1.json`）。アプリは起動したときに新しい版があるか確かめて自動で取得し、次に呼び出したときから使います（アプリの設定で止められます）。形式と決まりは [docs/design.md](docs/design.md) の7章にあります。

一度配信した段階と用語の `id` は、変えられません。消せるのは、メンテナが決めて [removed.yaml](removed.yaml) に書いた `id` だけです（それ以外の `id` を変えたり消したりすると、Pull Request の自動チェックでエラーになります）。

## ライセンス

このリポジトリは、部分ごとに次のライセンスで提供しています。著作権者は mumo と hsr-lore-overlay-db の貢献者です。

| 対象 | ライセンス |
|---|---|
| 用語と解説の文章、段階の一覧などのデータと文書（`terms/`、`stages.yaml`、`removed.yaml`、`requests/`、`docs/`、申請のフォームと Pull Request のテンプレート（`.github/ISSUE_TEMPLATE/`、`.github/pull_request_template.md`）、README などの文書。GitHub Releases で配信する JSON を含む） | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/deed.ja)（クリエイティブ・コモンズ 表示 - 継承 4.0 国際）。全文は [LICENSE](LICENSE) |
| コード（`tools/`、`schema/`、`.github/workflows/`） | MIT。全文は [LICENSE-CODE](LICENSE-CODE) |

- CC BY-SA 4.0 の部分を使うときは、出典（hsr-lore-overlay-db）とライセンスを示してください
- 手を加えたものを配るときは、同じ CC BY-SA 4.0 で配ってください
- 申請（アプリ・Google フォーム・Issue）と Pull Request で送られた追加・修正も、同じ CC BY-SA 4.0 で提供されます（コードへの追加・修正は MIT）

『崩壊：スターレイル』のゲームの名称・用語・キャラクター名などの権利は COGNOSPHERE に帰属し、どちらのライセンスの対象にも含まれません（次の節）。

## 非公式であることと権利の表記

本DBは非公式のファンメイド作品であり、HoYoverse / COGNOSPHERE とは関係ありません。

『崩壊：スターレイル』のゲームの名称・用語・キャラクター名などの権利は COGNOSPHERE に帰属します。

Copyright © COGNOSPHERE. All Rights Reserved.

## 応援

HSR Lore Overlay と用語DBは、無料・非営利で作っています。開発や用語DBの維持を応援していただける方は、OFUSE からどうぞ（任意です）。いただいた応援は、開発を続ける大きな励みになります。

https://ofuse.me/bcc52237

応援の有無で、使える機能や申請の扱いは変わりません。

<h2 align="center">この旅が、いつか群星に辿り着かんことを。</h2>
