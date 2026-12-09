#!/usr/bin/env bash
# 申請のサンプル（このフォルダの *.md。docs/design.md の10章「欄」の形の Issue の本文）で、
# tools/RequestTool を手元で試す。用語DBの写しを一時フォルダに作り、サンプルごとに
# triage（Issue が立ったとき）と apply（「受付」が付いたとき）を動かして、
# PR にする申請は DbBuilder の --check と --previous（今の用語DBから作ったリリースと比べる）に通るかを確かめる。
# 期待と違う結果が1つでもあれば、終了コード 1 で終わる。
#
# 使い方（リポジトリのどこからでも）: bash tools/RequestTool/samples/run.sh [-v]
#   -v  作った・直した用語ファイルの差分と、PR の本文・Issue のコメントも表示する
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
verbose=${1:-}
dotnet=${DOTNET:-dotnet}
command -v "$dotnet" > /dev/null || dotnet="/c/Program Files/dotnet/dotnet.exe"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

echo "ツールを作ります..."
"$dotnet" build "$root/tools/RequestTool" -c Release -o "$work/rt" > "$work/build-rt.log" || { cat "$work/build-rt.log"; exit 1; }
"$dotnet" build "$root/tools/DbBuilder" -c Release -o "$work/db" > "$work/build-db.log" || { cat "$work/build-db.log"; exit 1; }
rt() { "$dotnet" "$work/rt/RequestTool.dll" "$@"; }
python=$(command -v python || command -v python3)
export PYTHONIOENCODING=utf-8
# result.json の値（配列はカンマでつなぐ）。jq のない Windows でも動くように python で読む
val() { "$python" -c 'import json,sys; v=json.load(open(sys.argv[1],encoding="utf-8")).get(sys.argv[2]); print(",".join(v) if isinstance(v,list) else ("" if v is None else str(v).lower() if isinstance(v,bool) else v))' "$1" "$2"; }
db() { "$dotnet" "$work/db/DbBuilder.dll" "$@"; }

# 今の用語DBを「最新のリリース」とみなして、--previous で比べる
db --root "$root" --release --out "$work/previous" > /dev/null

# サンプル 種類 印（カンマ区切り） triage の期待（readable / waiting / unreadable） apply の期待（ok / stop / noted。noted は気になる点の報告を受け付けて PR を作らない） 検証の期待（pass / fail / -）
# 置き場所の期待（apply が ok のとき、新しい用語ファイルを置くフォルダ terms/<category>/。確かめないときは -）
# 段階の期待（apply が ok のとき、作った・直した用語ファイルに `from: <id>` の行があるか。段階の欄の答えを id に読めたかを見る。確かめないときは -）
# 段階の欄は、今の形（`二相楽園 第4節「…」`・`分からない`）の見本と、前の形（`<id> <章>「<題>」（Ver.X.Y）`・`unknown 分からない`）の見本の両方がある
cases=(
  "a-add.md                 add   申請:追加            readable    ok    pass  faction  penacony-1"
  "a-add-species.md         add   申請:追加            readable    ok    pass  species  interlude-luofu-3"
  "a-name-only.md           add   申請:追加            waiting     stop  -     -        -"
  "a-name-only-filled.md    add   申請:追加,説明待ち   readable    ok    pass  other    penacony-finale"
  "a-duplicate.md           add   申請:追加            readable    stop  -     -        -"
  "b-edit.md                edit  申請:解説            readable    ok    pass  -        -"
  "b-edit-new-stage.md      edit  申請:解説            readable    ok    pass  -        penacony-3"
  "c-alias.md               stage 申請:段階            readable    ok    pass  -        penacony-3"
  "c-real-name-remove.md    stage 申請:段階            readable    ok    pass  -        -"
  "c-real-name-invalid.md   stage 申請:段階            readable    ok    fail  -        -"
  "c-text.md                stage 申請:段階            readable    stop  -     -        -"
  "broken-headings.md       add   申請:追加            unreadable  stop  -     -        -"
  "broken-fields.md         add   申請:追加            unreadable  stop  -     -        -"
  "broken-stage-label.md    add   申請:追加            unreadable  stop  -     -        -"
  "malicious-values.md      add   申請:追加            readable    ok    pass  other    -"
  "malicious-spoof.md       add   申請:追加            unreadable  stop  -     -        -"
  "malicious-path.md        edit  申請:解説            unreadable  stop  -     -        -"
  "a-zero-width.md          add   申請:追加            readable    ok    pass  concept  -"
  "d-report.md              report 申請:報告           readable    noted -     -        -"
  "d-report-name-only.md    report 申請:報告           readable    noted -     -        -"
  "d-report-leak.md         report 申請:報告           readable    noted -     -        -"
  "d-report-not-a-term.md   report 申請:報告           readable    noted -     -        -"
  "d-report-broken.md       report 申請:報告           unreadable  stop  -     -        -"
)

failures=0
number=100
for line in "${cases[@]}"; do
  read -r sample kind labels want_triage want_apply want_check want_folder want_from <<< "$line"
  number=$((number + 1))
  copy="$work/repo-$number"
  mkdir -p "$copy"
  cp -r "$root/stages.yaml" "$root/removed.yaml" "$root/terms" "$copy/"
  git -C "$copy" init -q && git -C "$copy" add -A && git -C "$copy" -c user.name=t -c user.email=t@example.com commit -qm base

  # Actions では Issue の JSON（gh api の形）を渡す。ここでは同じ中身を --body・--title・--number・--labels で渡す
  issue=(--body "$here/$sample" --title "[試し] $sample" --number "$number")
  rt triage --root "$copy" "${issue[@]}" --labels "$labels" --out "$work/triage-$number" > /dev/null
  readable=$(val "$work/triage-$number/result.json" readable)
  adds=$(val "$work/triage-$number/result.json" add_labels)
  removes=$(val "$work/triage-$number/result.json" remove_labels)
  got_triage=$([ "$readable" = true ] && { [[ ",$adds," == *",説明待ち,"* ]] && echo waiting || echo readable; } || echo unreadable)
  # 気になる点の報告: 気になった点が「ネタバレだった」「リーク・未実装の情報かも」なら「急ぎ」を付け、ほかでは付けない
  if [ "$kind" = report ]; then
    concern=$(awk '/^### 気になった点$/ { getline; getline; print; exit }' "$here/$sample")
    case "$concern" in ネタバレだった|リーク・未実装の情報かも) want_urgent=yes ;; *) want_urgent=no ;; esac
    got_urgent=$([[ ",$adds," == *",急ぎ,"* ]] && echo yes || echo no)
    [ "$got_urgent" = "$want_urgent" ] || { echo "  !! $sample: 「急ぎ」の印（期待: $want_urgent、結果: $got_urgent。気になった点: $concern）"; failures=$((failures + 1)); }
  fi

  # 「受付」のときは、triage で外した印を外したあとの印で読む（Actions と同じ順）
  apply_labels=$(tr ',' '\n' <<< "$labels" | grep -vxF -e "${removes:-__none__}" | paste -sd, -)
  rt apply --root "$copy" "${issue[@]}" --labels "$apply_labels" --out "$work/apply-$number" --run-url "https://example.invalid/run" > /dev/null
  got_apply=$(val "$work/apply-$number/result.json" status)

  got_check=-
  # 気になる点の報告: ファイルを変えず、受け付けたことを Issue に書くだけ
  if [ "$got_apply" = noted ]; then
    [ -z "$(git -C "$copy" status --porcelain --untracked-files=all)" ] || { echo "  !! 報告なのにファイルが変わった"; failures=$((failures + 1)); }
    [ -z "$(val "$work/apply-$number/result.json" files)" ] || { echo "  !! 報告なのに結果にファイルがある"; failures=$((failures + 1)); }
    grep -q "報告を受け付けました" "$work/apply-$number/comment.md" || { echo "  !! 受け付けたコメントがない"; failures=$((failures + 1)); }
    # 気になった点（見本の本文の答え）がコメントに書かれ、選択肢ごとの一文が入るか
    concern=$(awk '/^### 気になった点$/ { getline; getline; print; exit }' "$here/$sample")
    grep -qF -- "- 気になった点: $concern" "$work/apply-$number/comment.md" || { echo "  !! コメントに気になった点（$concern）がない"; failures=$((failures + 1)); }
    case "$concern" in
      ネタバレだった) note="先の情報が入っていないか" ;;
      リーク・未実装の情報かも) note="いちばん先に確かめます" ;;
      用語にしなくてよい) note="用語の範囲の決まり" ;;
      *) note="" ;;
    esac
    [ -z "$note" ] || grep -qF -- "$note" "$work/apply-$number/comment.md" || { echo "  !! 「$concern」の一文がコメントにない"; failures=$((failures + 1)); }
  fi
  if [ "$got_apply" = ok ]; then
    # 作った・直したのは terms/ の下のファイルだけか
    listed=$(val "$work/apply-$number/result.json" files | tr ',' '\n' | sort)
    while read -r f; do
      [[ "$f" == terms/*.yaml ]] || { echo "  !! terms/ の外のファイル: $f"; failures=$((failures + 1)); }
    done <<< "$listed"
    changed=$(git -C "$copy" status --porcelain --untracked-files=all | awk '{print $2}' | sort)
    [ "$changed" = "$listed" ] || { echo "  !! 変わったファイル（$changed）と結果のファイル（$listed）が違う"; failures=$((failures + 1)); }
    # ゼロ幅の文字（U+200B・U+200C・U+200D・U+2060・U+FEFF）が用語ファイルに残っていないか
    while read -r f; do
      if LC_ALL=C grep -nE $'\xe2\x80[\x8b-\x8d]|\xe2\x81\xa0|\xef\xbb\xbf' "$copy/$f"; then
        echo "  !! ゼロ幅の文字が残っている: $f"; failures=$((failures + 1))
      fi
    done <<< "$listed"
    # 新しい用語ファイルの置き場所（申請の「種類」→ category）
    if [ "$want_folder" != - ] && ! grep -qx "terms/$want_folder/request-$number.yaml" <<< "$listed"; then
      echo "  !! 置き場所が違う（期待: terms/$want_folder/request-$number.yaml、結果: $listed）"; failures=$((failures + 1))
    fi
    if [ "$want_from" != - ]; then
      found=no
      while read -r f; do grep -qE "from: $want_from( |$)" "$copy/$f" && found=yes; done <<< "$listed"
      [ "$found" = yes ] || { echo "  !! 段階が違う（期待: from: $want_from。ファイル: $listed）"; failures=$((failures + 1)); }
    fi
    if db --root "$copy" --check --previous "$work/previous" > "$work/check-$number.log" 2>&1; then got_check=pass; else got_check=fail; fi
  fi

  mark=OK
  if [ "$got_triage" != "$want_triage" ] || [ "$got_apply" != "$want_apply" ] || [ "$got_check" != "$want_check" ]; then
    mark=NG
    failures=$((failures + 1))
  fi
  printf '%-3s %-24s triage=%-10s apply=%-4s 検証=%-4s（期待: %s %s %s）付ける印=[%s] 外す印=[%s]\n' \
    "$mark" "$sample" "$got_triage" "$got_apply" "$got_check" "$want_triage" "$want_apply" "$want_check" "$adds" "$removes"

  if [ -n "$verbose" ] || [ "$mark" = NG ]; then
    [ -f "$work/triage-$number/problem-comment.md" ] && { echo "  --- triage のコメント"; sed 's/^/  | /' "$work/triage-$number/problem-comment.md"; }
    [ -f "$work/apply-$number/comment.md" ] && { echo "  --- apply のコメント"; sed 's/^/  | /' "$work/apply-$number/comment.md"; }
    if [ "$got_apply" = ok ]; then
      echo "  --- 差分"; git -C "$copy" add -A; git -C "$copy" diff --cached | sed 's/^/  | /'
      echo "  --- PR の題: $(val "$work/apply-$number/result.json" pr_title)"
      [ -n "$verbose" ] && { echo "  --- PR の本文"; sed 's/^/  | /' "$work/apply-$number/pr-body.md"; }
      echo "  --- 検証"; grep -v '^::' "$work/check-$number.log" | sed 's/^/  | /'
    fi
  fi
done

echo
if [ "$failures" -gt 0 ]; then
  echo "期待と違う結果が $failures 件ありました"
  exit 1
fi
echo "すべて期待どおりでした（${#cases[@]} 件）"
