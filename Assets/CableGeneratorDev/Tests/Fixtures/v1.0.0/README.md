# Fixture v1.0.0

公開版 1.0.0（タグ `v1.0.0`、コミット 291a598）のコードで作ったシーンとケーブル。互換の確認に使う。中身は手で直さない。

- `Fixture_v1.0.0.unity`：シーン。ケーブルは `Cables` の下。つなぐ先（`Gear`、`Amp`、`Wall`、電源タップ）もある。
- `Cables/*.asset`：`CableData`。メッシュはサブアセット（1.0.0 が作った結果）。
- `Materials/`：B5 で指定したマテリアル。
- 作った日：2026-12-10。作り方：v1.0.0 の作業ツリーで一時的なスクリプトを `-executeMethod` で実行した。

| ケーブル | 何を確かめるか | 頂点 | ポリゴン数 | サブメッシュ | 粒子 |
|---|---|---|---|---|---|
| A00_Type | 種類: 電源ケーブル（標準） | 2290 | 4176 | 1 | 161 |
| A01_Type | 種類: 電源ケーブル（太・硬い） | 1809 | 3288 | 1 | 129 |
| A02_Type | 種類: マイク・音響ケーブル (XLR) | 2771 | 5064 | 1 | 179 |
| A03_Type | 種類: 細いケーブル (USB・RCA) | 3460 | 6336 | 1 | 268 |
| A04_Type | 種類: RCA ケーブル（両端に端子） | 4053 | 5904 | 2 | 230 |
| A05_Type | 種類: USB ケーブル（Type-A → Type-B） | 2345 | 3810 | 2 | 268 |
| A06_Type | 種類: XLR ケーブル（メス → オス） | 3787 | 5532 | 2 | 179 |
| A07_Type | 種類: フォーンケーブル（両端 6.3mm） | 3720 | 5112 | 2 | 179 |
| A08_Type | 種類: 機材の電源ケーブル（平行 2P → IEC C13） | 2333 | 3619 | 2 | 161 |
| A09_Type | 種類: 延長コード・リール（接地 2P プラグ） | 2725 | 4326 | 2 | 129 |
| A10_Type | 種類: 幹線（C 型 30A、太い） | 2309 | 3558 | 2 | 81 |
| A11_Type | 種類: 太い多芯ケーブル | 1445 | 2616 | 1 | 92 |
| B0_Style | 置き方: きれいめ（ゆるい蛇行） | 3005 | 5496 | 1 | 201 |
| B1_Style | 置き方: 無造作 | 2862 | 5232 | 1 | 201 |
| B2_Style | 置き方: 余りを束ねて置いた | 2719 | 4968 | 1 | 201 |
| B3_Settings | 設定の違い（UV2、床の面、自己衝突 OFF、断面 6、キャップ 0 など） | 1712 | 1836 | 1 | 176 |
| B4_AutoLength | 長さの自動（余り 35 %） | 1770 | 3216 | 1 | 159 |
| B5_CustomMaterials | マテリアルを指定（線は赤、端子は青） | 3416 | 4728 | 2 | 151 |
| C0_Connectors | 端子: Rca → UsbA、色 Red | 3082 | 4641 | 2 | 151 |
| C1_Connectors | 端子: UsbB → XlrMale、色 White | 3375 | 4977 | 2 | 151 |
| C2_Connectors | 端子: XlrFemale → Phone、色 Yellow | 3620 | 5340 | 2 | 151 |
| C3_Connectors | 端子: AcPlug2P → AcPlug2PE、色 Black | 3306 | 4996 | 2 | 151 |
| C4_Connectors | 端子: IecC13 → CType30A、色 Red | 2850 | 4323 | 2 | 151 |
| C5_OneEnd | 片側だけ端子 | 2632 | 4368 | 2 | 151 |
| D0_Waypoints | 中間点（ガイドと固定点、向き指定） | 2979 | 5448 | 1 | 226 |
| D1_EditedShape | 手で直した形（粒子の固定、shapeEdited） | 1497 | 2712 | 1 | 126 |
| D2_Wrap | 巻きつけ（棒の半径 15mm） | 2901 | 5304 | 1 | 226 |
| D3_WindowLink | ウィンドウでつないだ形（fromPath だけ、autoRouted なし） | 2727 | 3456 | 2 | 111 |
| D4_ScriptRoute | スクリプトで作った形（routeJson、中間点 1 つ） | 3676 | 5208 | 2 | 249 |
| D5_PropToWall | 同梱の電源タップから壁へ（プレハブのつなぐ先） | 2088 | 3150 | 2 | 116 |

作り直すときは、`tools/fixtures/make_fixtures_v1.0.0.cs` を v1.0.0 の作業ツリー（`git worktree add --detach <場所> v1.0.0`）の `Assets/FixtureGen/Editor/` に置き、`Unity.exe -batchmode -projectPath <場所> -executeMethod MakeFixtures.Run` を実行する。
