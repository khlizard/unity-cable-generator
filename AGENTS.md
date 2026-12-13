# Procedural Cable Generator（開発の決まり）

VRChat ワールド向けに、床や机に沿ったケーブルのメッシュを作る Unity エディター拡張です。

- Unity 2022.3.22f1、Built-in Render Pipeline。配布するのは `Packages/works.tokage.cable-generator` で、エディターでだけ動く（実行時のコードは無い）。
- 名前空間は `TokageWorks`。コメント、画面の文言、マニュアルは日本語。
- フォルダの中身と、テスト・録画・リリースのコマンドは、README の「開発」の節にある。
- `HANDOFF.local.md`（git 管理外）があれば、作業の前に「いまの状態」と最後の節を読む。いま何を出してよいか、未確認のことは何かが書いてある。

## いちばん大事にすること：自然さ・直感的さ

使う人が、名前や見た目から結果を予想できることを、実装のしやすさや内部の都合より優先する。
設計を決める前と、作業の完了を報告する前に、次を確かめる。気になった点は、頼まれた作業の外でも報告する。

- **名前どおりに動くか。** 例：「〜ケーブル」という種類なら、両端に端子が付く。
- **ふつうの道具の作法に合っているか。** 例：種類（プリセット）は、選んだときに値を読み込むだけ。保存したケーブルの中身を、あとから種類の名前で決めない。
- **初めて使う人が、マニュアルを読まずに結果を予想できるか。** 予想と違う結果になる所は、画面に理由を出す。
- **内部の都合が、使う人に見える形で出ていないか。** 保存の形式や互換のための制約を画面や手順に持ち込むときは、先にユーザーに相談する。

## 互換を壊さない

- 前の版で保存したケーブル（`CableData`）は、更新後もそのまま開けて、形もマテリアルも変わらない。
- 保存される enum（`CableConnectorType`、`CableColor` など）の番号を変えない。
- 種類（`CablePresets.TYPES`）の並びを変えない（ウィンドウが番号で覚えている）。名前も変えない（スクリプトの `CableConnection.preset` が名前の先頭で呼ぶ）。新しい種類は最後に足し、英数字の `id` と分類（`category`）を定義に書く。
- `CableConnection` の項目名を変えない。スクリプトで作ったケーブルを作り直すときは、作ったときの設定のまま、経路と長さだけを決め直す。

## 変更したら

- テストを `Assets/CableGeneratorDev/Tests` に足し、EditMode をバッチモードで回す。テストが 0 件のときや回せなかったときは、成功と扱わない。
  - `"C:/Program Files/Unity/Hub/Editor/2022.3.22f1/Editor/Unity.exe" -batchmode -projectPath <このフォルダ> -runTests -testPlatform EditMode -testResults <xml> -logFile <log>`
  - このプロジェクトを Unity で開いていると回せない。ほかのプロジェクトの Unity は開いていてよい。
- マニュアルは `Manual/CableGenerator_Manual.md` を直し、`python tools/build-manual-html.py` で `.html` を作り直す（HTML は手で直さない）。画像は `Manual/Images~`、HTML だけの図は `tools/manual/figures.html`。
- 画面やログに出す文は、日本語のまま `L.T("文")` か `L.F("{0} 本", 数)` で包む（`$"…"` や `+` でつながない）。メソッドの外に作り置く名前は `L.N("文")` で印を付け、出す所で `L.T` を通す。保存するデータや比較に使う名前は訳さない。成否は文の中の言葉で判断せず、型（`CableAutoRouter.Result` など）で返す。
- 生成される形や公開している型をわざと変えたときは、`CABLE_GOLDEN_RECORD=1` を付けてテストを回し、`Tests/Golden` を記録し直す（差分を見て、意図した変更だけか確かめる）。
- 操作（データの書き換え）は、画面のコード（`UI`）に書かず、`CableEditSession`（ウィンドウの操作）か `CableSceneEdits`（Scene ビューの操作）に足して、画面からはそれを呼ぶ。Undo の記録もそこで行い、テストから直接呼んで確かめる。画面の判断（ボタンを押せるか、出す文、長さの集計）も画面のコードに書かず、`CableEditSession.Screen.cs` に足す。Undo の名前や戻る範囲をわざと変えたときは、`Tests/Golden/undo.txt` を記録し直す。
- `CHANGELOG.md` の開発中の節に書く。種類・端子・ボタンの一覧が変わったら、リポジトリ直下の `README.md`・`README.en.md` も直す。
- パッケージに足したファイルとフォルダには `.meta` を付ける（`bash tools/check-meta.sh Packages/works.tokage.cable-generator`）。

## 作業のしかた

- ユーザーの PC でキー入力を合成しない。窓の操作はマウスだけで行う（Alt を押して常駐ツールが動いたことがある）。カーソルを動かす作業は、始める前に確認を取る。
- 写真を撮るときは、一時的な static メソッドを置き、`Unity.exe -batchmode -quit -projectPath <このフォルダ> -executeMethod <メソッド>` で撮る。開いているシーンは触らず、`EditorSceneManager.NewPreviewScene` の中に作る。撮り終えたら、メソッドと `.meta` を消す。
- 初めて使う人が迷う所は、スキル `first-use-usability-test` で調べられる（Unity 用の受け口は `tools/ux-probe.ps1` と `Assets/CableGeneratorDev/Demo/Editor/UxProbe.cs`）。
- 紹介動画や SNS の画像のテロップは、スキル `core-message-writing` を読んでから書く。です・ます、読点はなるべく入れない。表示が 2〜4 秒しかない所は崩して短くしてよい。数字の前後に半角スペースを入れない。
