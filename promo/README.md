# 告知の素材（Booth・SNS・紹介動画）

Booth の商品ページ、SNS の投稿、紹介動画に使う文と画像と動画は、このフォルダにまとめてあります。

リポジトリに入っているのは、この一覧とコンテ（`video/storyboard.md`）だけです。画像・動画・文案は手元にだけ置き、リポジトリには入れません（`.gitignore` で外してあります）。作るスクリプトは `tools/promo/` と `tools/record-demo.ps1` にあります。

## 場所

| 場所 | 中身 | リポジトリ |
|---|---|---|
| `booth/BOOTH.local.md` | Booth の出品文、タグ、商品画像の並び | 入れない |
| `booth/images/v1.1.0/` | 1.1.0 の商品画像（出す順の番号つき、1080×1080） | 入れない |
| `booth/images/` | 1.0.0 の商品画像と、その素材の写真。`connectors_src/` は端子の一覧の元、`_make_slides.py` は 1.0.0 のスライドを作るスクリプト | 入れない |
| `sns/SNS.local.md` | SNS の投稿文案と、添付する画像・動画の指定 | 入れない |
| `sns/images/` | SNS 用の画像 | 入れない |
| `video/storyboard.md` | 紹介動画のコンテと、撮り方・作り方の手順 | 入っている |
| `video/promo30_*.mp4` | できあがった紹介動画（`v110` が 1.1.0 用） | 入れない |
| `video/recordings/` | 画面を録画した素材（`tools/record-demo.ps1` の出力先） | 入れない |

## 作り直すとき

手順は `video/storyboard.md` にあります。使うスクリプトは次のとおりです。

| 作るもの | スクリプト |
|---|---|
| 写真と動画のコマ | `PromoShots.ShootAll`・`PromoShots.ShootVideo`（`Assets/CableGeneratorDev/Demo/Editor/PromoShots.cs`。バッチモードで動かす） |
| Booth の商品画像 | `python tools/promo/booth_slides.py <撮った画像> promo/booth/images/connectors_src <出力>` |
| SNS の画像 | `python tools/promo/sns_images.py <撮った画像> <出力>` |
| 紹介動画 | `python tools/promo/promo_video.py <コマのフォルダ> <カスタマイズの画面の画像> <表紙の画像> <出力.mp4>` |
| 画面の録画（1.0.0 の動画の素材） | `pwsh tools/record-demo.ps1 -Cut 4`（全カットは `-All`） |
