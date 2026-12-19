# Procedural Cable Generator

床や机に沿って自然にたるむケーブルを、Unity エディター上で作るツール。両端をクリックして置き、重力と衝突でなじませて、メッシュとして保存します。

日本語 | [English](README.en.md)

![床に置いた 1 本の RCA ケーブル](Packages/works.tokage.cable-generator/Manual/Images~/quick_result.jpg)

保存したあとシーンに残るのは MeshFilter と MeshRenderer だけです。独自のコンポーネントやスクリプトは残らないので、VRChat のワールドにもそのまま使えます。

## 必要なもの

- Unity 2022.3
- Built-in Render Pipeline（同梱のマテリアルは Standard シェーダー）

ほかのパッケージは要りません。VRChat SDK が無いプロジェクトでも動きます。

ケーブルを置く床や机には Collider が要ります。Collider を付けていない机や機材には、作るときだけ使う「ケーブル用の Collider」をボタンで付けられます（子に EditorOnly のオブジェクトを作るだけで、物そのものは変えません。アップロードしたワールドには入りません）。

VRC Light Volumes や Mochie のシェーダーが入っていれば、それらを使ったマテリアルも選べます（ウィンドウの最初の画面の「マテリアル」）。

## インストール

次のどれか 1 つで入れます。どれで入れても、プロジェクトの `Packages/works.tokage.cable-generator` に入ります。

| 方法 | 手順 |
|---|---|
| VCC（VRChat Creator Companion、ALCOM） | 一覧 `https://tokage-works.github.io/vpm/index.json` を追加し、プロジェクトの管理画面で「Procedural Cable Generator」を追加する |
| unitypackage | [Releases](https://github.com/tokage-works/unity-cable-generator/releases) から `.unitypackage` を取り、Unity のウィンドウにドラッグする |
| Unity の Package Manager | 「Add package from git URL」に `https://github.com/tokage-works/unity-cable-generator.git?path=/Packages/works.tokage.cable-generator` を入れる |

2026年12月13日に、リポジトリと VCC の一覧を khlizard から tokage-works へ移しました。前の URL（`https://khlizard.github.io/vpm/index.json` など）もそのまま使えます。

## 使い方

1. Unity のメニューから `Tools > TokageWorks > Cable Generator` を開く
2. 「＋ 新しいケーブルを作る」を押し、プリセットを選ぶ
3. Scene ビューで始点と終点をクリックする
4. 「重力でなじませる」を押し、形が落ち着いたら「保存」を押す

メッシュは `Assets/CableGenerator/Cables` に保存されます。保存したケーブルは、ウィンドウの一覧の「編集」で直せます。

床や壁に沿ってまっすぐ通すときは、「テープで留める」「クリップで留める」で、テープやクリップで留める所をクリックしていきます。留めた所は動かず、留めた間は重さで少しだけ緩みます。

照明スタンドの支柱のような棒には、「棒に巻きつける」でケーブルを巻きつけられます。何本かをまとめて這わせるときは、「ほかのケーブルと束ねる」で、留めて保存したケーブルの横に、同じ所で留めて並べられます（机の脚や縁をまとめて通すとき）。先に保存したケーブルと交わる所では、あとから作ったケーブルが上に乗ります。

ケーブルと端子の色（黒・白・グレー・赤・青・黄・緑）、ヘッドホンのようならせん状のカール、3 本を平たく並べて両端で黄・白・赤の端子に分けた AV ケーブル、根元で曲がった L 字のプラグ（DC・ミニプラグ）も選べます。ケーブルが机や機材を突き抜けていると、ウィンドウと Scene ビューに印が出ます。

自分の機材に差し込み口（つなぐ先）を作るとき、自分のメッシュを端子として登録するとき、Collider の無い机や機材にケーブル用の Collider をまとめて付けるときは、別のウィンドウ `Tools > TokageWorks > Ports and Custom Connectors` を使います。ケーブルを作るだけなら、開かなくてかまいません。

くわしい説明は [マニュアル](Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md) にあります。図の多い版は <https://tokage-works.github.io/unity-cable-generator/> で読めます。

### 同梱の小物

電源タップ（6 口）、家庭用の電源タップ（5 口＋端に 1 口）、ケーブルリール、AC アダプター（コードの途中の箱）のモデルが入っています。ウィンドウの最初の画面の「小物を置く」で置くと、差し込み口をケーブルのつなぐ先に使えます。置いた小物にはケーブル用の Collider が付くので、ケーブルが小物の上に乗ります。自分の機材にも、空のオブジェクトを子に置けば、つなぐ先にできます（名前に `[HDMI]` のように端子を書くと、違う端子をつないだときに知らせが出ます）。

![同梱の電源タップ、家庭用タップ、ケーブルリール](Packages/works.tokage.cable-generator/Manual/Images~/props.jpg)

## 開発

このリポジトリは、そのまま Unity 2022.3 で開けるプロジェクトです。

| フォルダ | 中身 |
|---|---|
| `Packages/works.tokage.cable-generator` | 配布するパッケージ |
| `Assets/CableGeneratorDev` | テスト、動作確認用のシーン、紹介動画の撮影用のシーンと演出（配布物には入らない）。`Tests/Fixtures` には、公開した版で作ったシーンとケーブルを、互換の確認用に置いている |
| `promo` | Booth・SNS・紹介動画の素材の置き場（[場所の一覧](promo/README.md)）。リポジトリに入っているのはコンテと一覧だけで、画像・動画・文案は手元にだけ置く |
| `tools` | `.unitypackage` を作るスクリプト、マニュアルの HTML を作るスクリプト（`tools/manual` に図と骨組み）、紹介動画を録画するスクリプト、fixture を作るスクリプト（`tools/fixtures`） |

パッケージのコード（`Packages/works.tokage.cable-generator/Editor`）は、役割ごとのフォルダに分けてあります。上のフォルダが下のフォルダを使い、逆向きには使いません。

| フォルダ | 中身 |
|---|---|
| `UI` | ウィンドウ、Scene ビューのハンドル、インスペクター。描いて、入力を受けて、下の `Services` を呼ぶ |
| `Services` | 保存、差し込み口、マテリアル、控え、合わせ直しなど、Unity のシーンやアセットを読み書きする処理。ケーブルを 1 本作っているあいだの状態と操作、画面に出す文やボタンを押せるかの判断（`CableEditSession`）、Scene ビューでの書き換え（`CableSceneEdits`）と調べる処理（`CableSceneQueries`）もここにあり、ウィンドウを開かずにテストから呼べる |
| `Core` | 形とメッシュを作る計算（初期形状、なじませ、巻きつけ、留め具、端子） |
| `Data` | 保存するデータ（`CableData`、`CableSettings`）、列挙型、プリセット |
| `Text` | 画面に出す文の仕組み（`L`） |

`Editor` の直下の `CableAutoRouter.cs` と `CablePipeline.cs` は、スクリプトから呼ぶ窓口です。パッケージの `AI/SKILL.md` は、AI のエージェントにスクリプトで配線を頼むためのガイドです（項目・プリセット・端子の一覧が実装と合っていることと、例のコードがコンパイルできることを、テスト `CableAiGuideTests` が見ます。例を直したら、`CABLE_GOLDEN_RECORD=1` で `Tests/CableAiGuideExamples.cs` を写し直します）。利用者は、ウィンドウの最初の画面の「AI 用ガイド」（メニューは `Tools > TokageWorks > AI Guide`）から、このガイドを指す短いファイルを、AI が読む場所（プロジェクトの `.claude/skills`・`.agents/skills`）に入れられます（`CableAiGuide`）。

画面とログに出す文は、日本語のまま `L.T("文")`、値を入れる文は `L.F("{0}が {1} cm 動きます", 名前, 長さ)` と書きます。訳は `Editor/Text/<言語>.tsv`（日本語・文脈・訳をタブで区切った表）にあり、英語（`en.tsv`）が入っています。表を足すと、その言語でも出ます。包み忘れと訳の抜けは、テスト（`CableTextGuardTests`）が見つけます。文を足したら、`CABLE_GOLDEN_RECORD=1` を付けてテストを回すと表に行が足されるので、訳を入れます。テストは、PC の言語の設定に関係なく日本語で回ります。

テストは、Test Runner の EditMode で実行します。コマンドで実行するときは次のとおりです。

```
Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml
```

`Tests/Golden` には、生成される形（プリセット・置き方・端子などの 76 場面）、fixture のケーブルを読んだ結果、公開している型とメンバーの一覧、操作ごとの Undo（名前と、1 回で戻る範囲）を記録してあり、テストはそれと比べます。わざと変えたときは、環境変数 `CABLE_GOLDEN_RECORD=1` を付けて実行すると記録し直します。

紹介動画は、`pwsh tools/record-demo.ps1 -Cut 4`（全カットは `-All`）で、Unity を自動で操作しながら録画します。Windows と ffmpeg が要ります。カットの内容は [コンテ](promo/video/storyboard.md) にあります。 1.1.0 の動画と告知の画像は、画面を録画せずに作ります。`PromoShots.ShootAll`（写真）と `PromoShots.ShootVideo`（動画のコマ）をバッチモードで動かし、`tools/promo/` の `booth_slides.py`・`sns_images.py`・`promo_video.py` でまとめます（手順はコンテにあります）。Booth の画像のうち画面を見せる 3 枚は、Unity の画面を `tools/ux-probe.ps1` で撮り、`booth_two_clicks.py`・`booth_refit.py`・`booth_slides.py` に渡して作ります。

`pwsh tools/ux-probe.ps1 shot`（ほかに `click X Y` など）は、開いている Unity の画面を画像で返し、カーソルを動かさずに操作します。使い方を知らない AI エージェントに操作させて、迷う所を調べるのに使いました。命令の一覧はスクリプトの先頭にあります。

マニュアルは md を直してから、`python tools/build-manual-html.py` で HTML を作り直します。HTML だけにある図は `tools/manual/figures.html` にあり、md の `<!-- fig:名前 -->` の所に入ります。部の区切り（`<!-- part: … -->`）、折りたたみ（`<details>`）、「1.1.0 で追加」の札（見出しの末尾の `<!-- new -->`）などの書き方は、スクリプトの冒頭にあります。行き先の無いページ内リンクは、ビルドの最後に警告が出ます。 ウィンドウの写真は、UxProbe で撮った画面から `python tools/manual/shots.py <撮った画像のフォルダ>` で切り出します。 `main` に入ったマニュアルの HTML は、`.github/workflows/pages.yml` が GitHub Pages に出します（リポジトリの Settings > Pages で、Source を「GitHub Actions」にしてあるとき）。

小物「AC アダプター」（`Props/AcAdapterBrick`）のメッシュとプレハブは、`Unity.exe -batchmode -quit -projectPath . -executeMethod TokageWorks.AcAdapterBrickBuilder.Build` で作り直します（形は `Assets/CableGeneratorDev/Demo/Editor/AcAdapterBrickBuilder.cs` に書いてあります。ほかの小物は Blender で作った fbx です）。

マニュアルの「最初の画面」の写真は、`Unity.exe -projectPath . -executeMethod TokageWorks.ManualShots.Run` で撮ります（`recordings/manual-shots/win_home.png` にでき、Unity は自動で閉じます）。

リリースは、`package.json` の `version` と `CHANGELOG.md` を更新し、`v1.0.0` の形のタグを push すると作られます。VCC の一覧は [tokage-works/vpm](https://github.com/tokage-works/vpm) が 1 日 1 回作り直します。すぐ載せるときは `gh workflow run build-listing.yml -R tokage-works/vpm` を実行します。

## ライセンス

[MIT License](LICENSE)

このツールで作ったケーブルは、自分のアセットに入れて配布しても販売してもかまいません。使う人のプロジェクトにも、このツールを入れてもらってください（入っていないと、マテリアルが外れ、ケーブルを直せません）。くわしくは [マニュアルの 9 章](Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md#自分のアセットにケーブルを入れて配布する) にあります。
