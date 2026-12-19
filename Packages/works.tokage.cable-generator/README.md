# Procedural Cable Generator

床や机に沿って自然にたるむケーブルを、Unity エディター上で作るツールです。両端をクリックして置き、重力と衝突でなじませて、メッシュとして保存します。

保存したあとシーンに残るのは MeshFilter と MeshRenderer だけです。独自のコンポーネントやスクリプトは残らないので、VRChat のワールドにもそのまま使えます。

## 動作環境

- Unity 2022.3
- Built-in Render Pipeline（同梱のマテリアルは Standard シェーダー）
- ほかのパッケージは要りません
- VRC Light Volumes や Mochie のシェーダーが入っていれば、それらを使ったマテリアルも選べます（ウィンドウの最初の画面の「マテリアル」）

## 使い方

1. Unity のメニューから `Tools > TokageWorks > Cable Generator` を開く
2. 「＋ 新しいケーブルを作る」を押し、ケーブルの種類を選ぶ
3. Scene ビューで始点と終点をクリックする
4. 「重力でなじませる」を押し、形が落ち着いたら「保存」を押す

メッシュは `Assets/CableGenerator/Cables` に保存されます。

照明スタンドの支柱のような棒には、「棒に巻きつける」でケーブルを巻きつけられます。

両端には端子（RCA、XLR、USB、HDMI、LAN、電源プラグ、AC アダプターの本体など 27 種類）を付けられます。一覧に無い端子は、自分のメッシュを登録して使えます（`Create > TokageWorks > Cable Connector`）。

電源タップ（6 口）、家庭用の電源タップ、ケーブルリール、AC アダプター（コードの途中の箱）のモデルも入っています。ウィンドウの最初の画面の「小物を置く」で置くと、差し込み口をケーブルのつなぐ先に使えます。

くわしい説明は [マニュアル](Manual/CableGenerator_Manual.md) にあります。同じ内容の `Manual/CableGenerator_Manual.html` は、ブラウザで開けます。

画面とログは、日本語と英語で出せます（最初の画面のいちばん下の「言語 / Language」。マニュアルは日本語です）。

スクリプトからも作れます（マニュアルの付録 D）。AI のエージェントに配線を頼むときは、最初の画面の「AI 用ガイド」で使っている AI（Claude Code、Codex・Antigravity・Cursor）を選ぶと、AI がガイド（`AI/SKILL.md`）を見つけられるようになります。

## ライセンス

[MIT License](LICENSE.md)
