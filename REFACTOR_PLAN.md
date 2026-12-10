# リファクタリング計画：ロジックと UI を分ける

- ブランチ：`refactor/logic-ui-split`（`dev` の `5b9af35` から作成。1.0.1 の未コミットの変更を含む）
- 状態：**保留（2026-12-10 にユーザーと決めた）。** Phase 1（調査）は済み、コードは変えていない。先に UI をシンプルにして次の版を出す（[RELEASE_PLAN.md](RELEASE_PLAN.md)）。再開するときは、前半（S1〜S7、S11）から始め、後半（S8〜S10）は次の UI の方向が見えてから。§8 の Q1〜Q5 は再開のときに聞き直す
- 目的：次の UI 作り直しに向けて、生成・データ・Undo・保存を UI から分ける。見た目、操作、生成結果、保存されるデータは変えない
- 対になる文書：[MIGRATION_MAP.md](MIGRATION_MAP.md)（保存されるデータの対応表）

## 進捗

| ステップ | 状態 |
|---|---|
| 準備：ブランチ、fixture（v1.0.0） | 済み（2026-12-10） |
| Phase 1：調査と計画 | 済み（2026-12-10）。保留中（先に次の版を出す） |
| Phase 2：S1〜S10 | 未着手 |
| Phase 3：報告 | 未着手 |

## 0. 依頼の前提と、このプロジェクトの実際の違い

計画はこの違いを前提にしている。

| 依頼の前提 | 実際 | 計画への影響 |
|---|---|---|
| シーンのコンポーネントにデータが保存される | シーンに残るのは `MeshFilter` と `MeshRenderer` だけ。設定と形は `CableData`（ScriptableObject の .asset）にあり、メッシュはそのサブアセット。シーンはメッシュを GUID で参照する | 互換の確認の中心は .asset。再シリアライズの確認も .asset を対象にする |
| 過去の版は v1.x, v2.x… | 公開しているのは **v1.0.0 だけ**（1.1〜1.3 は告知前に 1.0.0 にまとめ直した）。1.0.1 は未公開 | fixture は `v1.0.0` の 1 組。1.0.1 で足した項目は未公開なので互換の義務はないが、ワールドの保存済み 28 本のために同じく守る |
| `[SerializeReference]`、`IEditorOnly`、EditorOnly タグ、Runtime asmdef | どれも無い。asmdef は Editor 専用の 1 つだけ（`includePlatforms: Editor`） | `[MovedFrom]` は不要。ビルドへの混入は、asmdef を Editor 専用のまま保てば起きない |
| `StartAssetEditing` の try/finally | 使っていない | 守る対象が無い。今回は足さない（挙動が変わるため） |
| Undo グループの処理 | `IncrementCurrentGroup`・`CollapseUndoOperations`・`SetCurrentGroupName` は使っていない。`RecordObject` の 1 回が 1 段になる | 「呼ぶ順と回数」を守る。グループの処理は足さない |
| `[MenuItem]` の priority・ショートカット | `Tools/TokageWorks/Cable Generator` の 1 つだけ。priority とショートカットは無し | パスを変えない |
| `Tests/Fixtures/` | 無かったので作った（下） | — |

### 作った fixture

`Assets/CableGeneratorDev/Tests/Fixtures/v1.0.0/`（未コミット）

- タグ `v1.0.0`（291a598）の作業ツリーを別の場所に作り、v1.0.0 のコードを `-executeMethod` で動かして作った。作り方は `tools/fixtures/make_fixtures_v1.0.0.cs` と fixture の README。
- シーン `Fixture_v1.0.0.unity` と、ケーブル 30 本（`Cables/*.asset`）。種類 12 種、置き方 3 種、設定の違い、長さの自動、マテリアル指定、端子 10 種と色 4 色・回転・大きさ、片側だけの端子、中間点（ガイドと固定点）、手で直した形、巻きつけ、ウィンドウでつないだ形、スクリプト（`CableConnection`）で作った形、同梱の電源タップから壁へ。
- 今のコードで EditMode テストを回し、fixture の取り込みでエラーと警告が出ないこと、既存の 125 件が通ることを確かめた。

## 1. ファイル一覧

パッケージの C# は 30 ファイル、13,821 行。すべて `Editor/` にあり、`#if UNITY_EDITOR` で囲んである。

### UI

| ファイル | 行 | 責務 | 主な依存 |
|---|---|---|---|
| CableGeneratorWindow.cs | 805 | ウィンドウの寿命、作業データ、段階（Idle・New・Edit）、つなぐ先、生成・なじませの指揮、保存、プレビュー、メッセージ | ほぼ全クラス。Undo、EditorPrefs、Selection、SceneVisibilityManager |
| CableGeneratorWindow.Gui.cs | 1,081 | OnGUI と各節の描画。描画の中で値の変更、Undo、生成も行う | CablePresets、CableShapeInitializer、CableAutoRouter ほか |
| CableGeneratorWindow.Home.cs | 264 | 最初の画面。シーンのケーブル一覧、マテリアルの切り替え、小物、合わせ直し、控えから戻す | CableAutoRouter、CableMaterialLibrary、CableProps、CableBackup |
| CableSceneHandles.cs | 961 | Scene ビューの描画とクリック。モード（`Mode`）を持つ。点の移動などで直接 Undo を記録し、データを書き換える | CableWrap、CableFollow、Physics、`HandleUtility.IntersectRayMesh`（リフレクション） |
| CableConnectorDefinitionEditor.cs | 271 | 登録した端子のインスペクターとプレビュー | 単独で完結 |
| CableLinkGizmos.cs | 133 | `[InitializeOnLoad]`。つなぐ先を選んだときの線とラベル | CableAutoRouter、CableGeneratorWindow.TryGetEditingEnd |
| CableGuiProbe.cs | 41 | ボタンの位置の記録（録画・使いやすさ確認の道具用） | — |

### データ

| ファイル | 行 | 責務 | 主な依存 |
|---|---|---|---|
| CableData.cs | 153 | ScriptableObject。設定、制御点、粒子、メッシュ、つなぐ先の記録 | CableShapeInitializer（AutoLength）、CableWrap |
| CableSettings.cs | 384 | `CableSettings` と `CableControlPoint`（どちらも [Serializable]）。派生値、Validate、Clone | CableConnectorBuilder、CableMeshBuilder（データから生成側へ依存が戻っている） |
| CablePresets.cs | 477 | 種類と置き方の一覧、分類、メニュー | CableSettings |
| CableConnectorDefinition.cs | 114 | 登録した端子（ScriptableObject） | AssetDatabase（Load） |

### 生成（計算）

| ファイル | 行 | 責務 | Unity の Editor API |
|---|---|---|---|
| CableShapeInitializer.cs | 1,218 | 初期形状、長さの計算（UI からも毎フレーム呼ばれる） | 無し（床は関数で受け取る） |
| CableMeshBuilder.cs | 1,425 | 中心線、管、端の処理、3 本並び、カール、サブメッシュ | `Unwrapping.GenerateSecondaryUVSet`（UV2 のときだけ） |
| CableConnectorBuilder.cs | 1,546 | 端子の enum、寸法表、24 種の形、表示名、ポート名からの推測 | 無し |
| CableSimulationSolver.cs | 381 | 粒子のソルバー | 無し。ただし中で CableCollisionSolver を作る |
| CableCollisionSolver.cs | 218 | 周りとの当たり（Physics）、床 | `EditorUtility.CreateGameObjectWithHideFlags`、Physics |
| CableSelfCollision.cs | 214 | 自分との当たり | 無し |
| CableWrap.cs / CableFollow.cs | 217 / 208 | 巻きつけ、ほかのケーブルに沿わせる | CableFollow.TryGetCable だけ AssetDatabase を使う |
| CableMath.cs / CableNoise.cs | 192 / 71 | 幾何とノイズ | 無し |

### 保存・アセット・シーン

| ファイル | 行 | 責務 | Unity の Editor API |
|---|---|---|---|
| CablePipeline.cs | 235 | 生成→なじませ→メッシュの窓口、マテリアルの並び、`CableSimulationRunner`（EditorApplication.update） | EditorApplication |
| CableAssetBaker.cs | 206 | 保存（BakeNew・BakeUpdate）、読み込み、Standard のマテリアル、`EnsureFolder` | AssetDatabase、Undo |
| CableAutoRouter.cs | 1,049 | `CableConnection`、スクリプトからの接続、合わせ直しの計画と実行、つなぐ先の操作、階層パス、確認ダイアログ、進捗バー | AssetDatabase、Undo、EditorUtility、SceneManager、Physics |
| CableMaterialLibrary.cs | 471 | マテリアルの種類（Standard・Light Volumes・Mochie）、切り替え | EditorUserSettings、AssetDatabase、Undo |
| CableConnectorTextures.cs | 751 | 端子のテクスチャを描く、端子のマテリアル | File、AssetDatabase、TextureImporter |
| CableBackup.cs | 164 | 上書き前の控え（Library 下） | File、AssetDatabase、SceneView |
| CableLegacyFolder.cs | 74 | 1.0.0 の保存先からの引っ越し | AssetDatabase |
| CablePaths.cs | 77 | フォルダの場所 | AssetDatabase |
| CableProps.cs | 92 | 同梱の小物を置く | PrefabUtility、Undo |
| CableCoilNormalMap.cs | 114 | カールのノーマルマップ（試作） | File、AssetDatabase |
| CablePenetrationCheck.cs | 214 | 物に食い込んでいる所を探す | Physics |

### パッケージの外でこのコードに頼っているもの

- テスト 3 ファイル（125 件）。`CableSceneHandles.FindNearbyTerminal`・`TryPickRod`・`AddWrap` などの public static を直接呼ぶ。
- 開発用の道具（`Assets/CableGeneratorDev/Demo/Editor`）が、ウィンドウの private フィールドをリフレクションで読む：`scroll`（DemoDirector.cs:483）、`runner`（:882）、`stage`・`working`（UxProbe.cs:854-855）。名前を変えると実行時に初めて壊れる。
- マニュアルが `CableAutoRouter.ConnectAll` と `CableConnection` をスクリプトの使い方として載せている（Manual.md:967-）。

## 2. 保存されるデータ

全項目の一覧は [MIGRATION_MAP.md](MIGRATION_MAP.md)。保存先の種類だけここに書く。

| 保存先 | 中身 |
|---|---|
| ケーブルの .asset（`CableData`） | `settings`（`CableSettings`）、`controlPoints`（`CableControlPoint` のリスト）、粒子の配列、マテリアル、メッシュ、つなぐ先のパス、`routeJson`、長さの自動、手で直した印 |
| `routeJson` の中（JsonUtility） | `CableConnection` の項目名がそのまま JSON のキー |
| 登録した端子の .asset | `CableConnectorDefinition` |
| EditorPrefs | `TokageWorks.CableGenerator.Detailed`（詳細表示の ON・OFF） |
| EditorUserSettings（プロジェクトごと） | `TokageWorks.CableGenerator.MaterialKind`（`CableMaterialKind` の名前を文字列で） |
| Library/TokageWorks/CableBackup | 上書き前の控え（`manifest.json` と .asset の写し） |
| ツールが作るアセット | `Assets/CableGenerator/{Cables,Materials,Connectors,Props}`。マテリアルは名前（`CableRubber_*`、`Connector_*`、`_Mochie`・`_LightVolumes`）でツールのものか見分ける |
| ウィンドウの [SerializeField] | `working`、`editingAsset`、`stage` など 16 項目。ドメインの再読み込みをまたいで編集中の状態を保つ（利用者のプロジェクトには残らない） |

v1.0.0 から今までの変更は、**項目を後ろに足しただけ**（`CableSettings` に色・カール・3 本並び・登録した端子、`CableControlPoint` に沿わせる、enum に端子 16 種と `Custom = 100`、`CableColor`）。名前の変更と番号の変更は無い。移行用の属性やコールバックも今は無い。

## 3. ロジックと UI が混ざっている箇所

| 場所 | 行 | UI 以外にしていること | 移す先（案） |
|---|---|---|---|
| Gui.cs `OnGUI` | 30-71 | `ExitToIdle`・`RefreshHome` を描画中に呼ぶ。値の検証、`lengthSlack` の 0〜5 への丸め、作り直し | `CableEditSession.OnSettingsEdited` |
| Gui.cs `DrawType` | 135-240 | 種類の適用（Undo「Apply Cable Preset」→作り直し）、太さや硬さを変えたら「カスタム」に戻す、経路の長さの計算 | `ApplyType`、`MarkCustomType`、長さの問い合わせ |
| Gui.cs `DrawColor` | 284-325 | 色の書き込みとマテリアルの差し替え | `SetColor` |
| Gui.cs `DrawEndpoint` | 368-596 | つなぐ先の設定と解除、端を合わせる、つなぐ先を動かす（Undo を直接記録）、向きの ON・OFF と面への置き直し | `CableTerminalService`、`SetUseDirection` |
| Gui.cs `DrawLExitButtons` | 602-633 | L 字の出る向きの計算と回転の書き込み | 計算は CableConnectorBuilder、書き込みは `SetConnectorRoll` |
| Gui.cs `DrawConnectorSuggestion` | 639-669 | 端子の適用、種類の当て直し | `SetConnector` |
| Gui.cs `DrawWaypoints`・`DrawWrap` | 677-814 | 中間点の削除・編集、巻きつけの値の丸め | `RemoveControlPoint`、`SetWrap` |
| Gui.cs `DrawStyle` | 821-860 | 置き方の適用、乱数の振り直し | `ApplyStyle`、`Randomize` |
| Gui.cs `DrawFinish` | 924-995 | ボタンを押せるかの判断、状態の文 | `CanGenerate`、`StatusText`、`CanSave` |
| Gui.cs `DrawBakeFolder` | 997-1015 | フォルダのパスを Assets 相対に直す | `CablePaths.ToAssetsRelative` |
| Gui.cs `DrawGrabTools` | 1017-1048 | 粒子の固定を直接書き換え、Undo を直接記録 | `TogglePin`、`UnpinAll` |
| Gui.cs `DrawInfo`・`DrawMessages` | 1050-1078 | 長さの計算、検証、どのメッセージを出すかの判断 | 問い合わせ（`Stats`、`CurrentMessage`） |
| Home.cs `RefreshHome` | 41-77 | シーンの走査、合わせ直しの計画、表示用の文 | `CableSceneInventory.Scan` |
| Home.cs `DrawMaterialKind` | 88-142 | 確認ダイアログ→一括切り替え | `CableMaterialService`（確認は UI から渡す） |
| Home.cs `DrawHome` | 170-261 | 合わせ直しの実行。成否を**ログの文字列**（「失敗」「やめました」）で判断（:230） | 結果を型で返す |
| Window.cs `OnInspectorUpdate` | 211-225 | つなぐ先のずれを 10 回/秒で測って作り直す | `Tick` |
| Window.cs `ResolveHeldEnd`・`SetTerminal`・`SyncTerminals` | 239-334 | つなぐ先の記録と Undo（ウィンドウ自身も記録） | `CableTerminalService` |
| Window.cs `OnFollowPicked` | 340-371 | ダイアログで流れを決め、沿わせる経路を当てる | `ApplyFollow`（確認は UI から渡す） |
| Window.cs `ExitToIdle`・`StartNew`・`LoadSelected`・`Cancel` | 439-545 | 作業データの初期化（同じ処理が 2 か所）、読み込み、確認ダイアログ | `CableEditSession` |
| Window.cs `Generate`〜`OnSimulationFinished` | 570-682 | 生成、食い込みの確認、なじませの開始と結果の取り込み | `CableEditSession` |
| Window.cs `BakeNew`・`BakeUpdate` | 700-741 | 確認ダイアログ、控え、保存、選択の切り替え | `CableBakeService`（ダイアログと選択は UI に残す） |
| SceneHandles.cs `DrawControlPoints`・`DrawDirectionHandle`・`DrawRollHandle` | 223-435 | ハンドルを動かすと、描画の中で Undo を記録して書き換える | 意図（「点 i をここへ」）を返し、セッションが書き換える |
| SceneHandles.cs `HandlePlacement` | 492-559 | クリック位置の取得、点の追加、つなぐ先の検出、モードの遷移 | 取得は `CableSceneQueries`、追加は `PlacePoint` |
| SceneHandles.cs `HandleWrapPick`・`DrawGrab` | 660-722、892-939 | 巻きつけの追加、つまんで動かす | `AddWrap`、`MoveGrabbed` |
| AutoRouter.cs `ConfirmByDialog`・`RegenerateAll` | 615-635 | ダイアログと進捗バー（ロジックの中） | 既定の動きは残し、UI から確認と進捗を渡せるようにする |

## 4. 問題点

重要度は「UI の作り直しを妨げる度合い」と「不具合の起きやすさ」で付けた。リスクは「直すと挙動が変わるおそれ」。

| # | 重要度 | リスク | 問題 | 根拠 |
|---|---|---|---|---|
| P1 | 高 | 中〜高 | ウィンドウが God クラス（3 ファイル 2,150 行）。段階、データの変更、つなぐ先、生成、なじませ、保存、プレビューを持つ。描画の中から `Edit`・`RefreshShape`・Undo を直接呼ぶので、UI だけを差し替えられない | §3 の表 |
| P2 | 高 | 中 | Scene のハンドルが、描画の中でデータを書き換えて Undo を記録する（8 か所）。ウィンドウは後から通知を受けるだけで、間に入れない | SceneHandles.cs:263, 274, 293, 361, 422, 512, 715, 935 |
| P3 | 高 | 中 | CableAutoRouter が God クラス（1,049 行）。公開 API、合わせ直しの計画と実行、つなぐ先の操作、階層パス、ダイアログと進捗バーが同居 | AutoRouter.cs 全体、:615-635 |
| P4 | 高 | 中 | Undo の記録の仕方が操作ごとに違う。ウィンドウ自身を記録するのは 4 操作（:244, 302, 481, 516）だけで、`Edit` は `working` だけ。`changed`・`typeIndex`・メッセージ・Scene のモードは Undo で戻らない | Window.cs:430 ほか |
| P5 | 中 | 低 | 粒子の固定・解除で `changed` が立たない。この操作だけをして「やめる」と、確認が出ない | Gui.cs:1031-1044 |
| P6 | 中 | 低 | 合わせ直しの成否をログの文字列で判断している | Home.cs:230 |
| P7 | 中 | 中 | データ → 生成への依存の逆流。`CableSettings` が CableConnectorBuilder と CableMeshBuilder を、`CableData` が CableShapeInitializer と CableWrap を呼ぶ | CableSettings.cs:133-190、CableData.cs:60, 124 |
| P8 | 中 | 低 | `CableData.CopyTo` が項目を 1 つずつ写す。項目を足して写し忘れると、保存や読み込みで黙って消える。守るテストが無い | CableData.cs:99-117 |
| P9 | 中 | 低 | 描画のたびの重い計算と割り当て。`Validate` を 1 回の OnGUI で最大 3 回、経路の長さの計算（巻きつけがあると経路を毎回作り直す）、`BuildTypeMenu`、`Enum.GetValues`、文字列の組み立て。Scene では長いケーブルで `Handles.Button` を粒子の数だけ | Gui.cs:141, 197-198, 288, 837, 928, 1070、ShapeInitializer.cs:112-119、SceneHandles.cs:900-911 |
| P10 | 中 | 低 | 例外の握りつぶし：`CableBackup.Read` が `catch (Exception) { return null; }`。壊れた manifest のとき、控えのフォルダを黙って消す | CableBackup.cs:152-155 |
| P11 | 中 | 低 | 生成ロジックが日本語の文と UI の名前（「重力でなじませる」「詳細の「3 置き方」」）を持っている。UI の名前を変えると案内の文がずれる | ShapeInitializer.cs:250-330、CableFollow.cs:76-132、Window.cs:278, 537 |
| P12 | 中 | 中 | ソルバーが中で当たり判定（シーンにオブジェクトを作る）を作るので、差し替えの口が無い | CableSimulationSolver.cs:116、CableCollisionSolver.cs:39 |
| P13 | 低 | 低 | 同じ処理の重複：作業データの初期化（Window.cs:443-451 と 482-487）、距離の書式（3 か所）、色の定数（2 か所）、Catmull-Rom（3 か所）、点と線分の距離（3 か所）、マテリアルを作って保存して読み直す流れ（5 か所） | 各所 |
| P14 | 低 | 低 | マジックナンバーと文字列：光線の長さ `2000f`（4 か所）、巻き数の範囲 `0.25f`〜`30f`（4 か所）、Undo の名前の重複、シェーダー名とプロパティ名約 25 個 | SceneHandles.cs:568 ほか、Gui.cs:770 ほか |
| P15 | 低 | 低 | 内部メソッド `HandleUtility.IntersectRayMesh` をリフレクションで呼ぶ。見つからないと黙って Collider に切り替わる | SceneHandles.cs:806-828 |
| P16 | 低 | 低 | static な状態：`CableGeneratorWindow.active`（窓が 2 つあると後の方）、メッシュ生成の作業用リスト約 30 個（再入できない）、`CablePipeline.customMaterials` | Window.cs:83、MeshBuilder.cs:64-88 |
| P17 | 低 | 低 | マテリアルを「取得」すると、アセットを作ることがある（カールのノーマルマップ） | CablePipeline.cs:129 |

## 5. 分ける形（案）

asmdef は今の 1 つのまま。名前空間も `TokageWorks` のまま。フォルダで層を分ける。

```
Editor/
  Data/       CableData, CableSettings, CableControlPoint, CableConnection, 列挙型, CablePresets, CableConnectorDefinition
  Core/       生成の計算（Shape, Mesh, Connector, Solver, SelfCollision, Wrap, Follow の計算部分, Math, Noise）
  Services/   Undo と保存とシーンを扱う所
              CableEditSession（編集の状態と操作。Undo はここで記録）
              CableBakeService（保存・上書き・控え）
              CableTerminalService（つなぐ先）
              CableRegenerator（合わせ直しの計画と実行）
              CableSceneQueries（クリック位置、棒の測定、ケーブルを拾う）
              CableSceneInventory（最初の画面の一覧）
              CableMaterialLibrary, CableConnectorTextures, CableBackup, CablePaths, CableProps …
  UI/         CableGeneratorWindow(.Gui/.Home), CableSceneHandles, CableLinkGizmos, CableConnectorDefinitionEditor, CableGuiProbe
  CableAutoRouter.cs, CablePipeline.cs  ← 公開 API の窓口として残す（中身は Services へ転送）
```

依存の向きは UI → Services → Core → Data。P7 の逆流（Data → Core）は、今回は残す（切ると公開しているプロパティが変わるため）。

### 主なクラスと API

**CableEditSession**（ScriptableObject、DontSave。ウィンドウが [SerializeField] で持つ）

- 状態：`Stage`、`Working`、`EditingAsset`、`EditingObject`、`StartTerminal`・`EndTerminal`、`HoldStart`・`HoldEnd`、`TypeIndex`、`BakeFolder`・`BakeName`、`AutoGenerate`、`Changed`、`SceneMode`（今の `CableSceneHandles.mode`）、メッセージ
- 操作：`StartNew()`、`Load(GameObject)`、`ExitToIdle()`、`Cancel(Func<string,bool> confirm)`、`ApplyType(int)`、`ApplyStyle(int)`、`SetConnector(bool isStart, CableConnectorType)`、`SetColor(CableColor)`、`PlacePoint(...)`、`MoveControlPoint(i, pos)`、`RemoveControlPoint(i)`、`AddWrap(...)`、`ApplyFollow(GameObject, confirm)`、`SetTerminal(bool, Transform)`、`ResolveHeldEnd(bool, how)`、`Generate()`、`Randomize()`、`ResetShape()`、`StartSimulation()`・`StopSimulation()`、`TogglePin(i)`・`UnpinAll()`、`MoveGrabbed(...)`、`SaveNew(confirm)`・`SaveOver(confirm)`、`Tick()`
- 問い合わせ：`CanGenerate`・`ValidationError`、`CanSave`、`IsEditingExisting`、`StatusText`、`CurrentMessage`（文と種類）、`LengthSummary`（経路・最小・実際）、`EndInfo(bool isStart)`（つなぐ先、ずれ、端子の提案、L 字の候補）、`Waypoints`（種類・固定・巻きつけ・沿わせる）、`CanEnter(SceneMode)`
- 通知：`Changed`、`MessageChanged`、`StageChanged`、`SimulationUpdated`・`SimulationFinished`
- Undo：`{session, working}` を記録する。今「ウィンドウ自身」を記録している 4 操作は、ウィンドウの代わりにセッションを記録する。それ以外は今と同じく `working` だけ（P4 は直さない）

**CableBakeService**：`SaveNew(working, folder, name) → BakeResult`、`SaveOver(working, asset, go) → BakeResult`（控えの作成を含む）。中身は今の `CableAssetBaker.BakeNew`・`BakeUpdate` と同じ順序。

**CableSceneHandles**：描画と入力だけにする。点を動かした、クリックした、などを「意図」として返し、セッションが書き換える。Undo の名前と順序は今と同じにする。

### 次の UI の要件をどう満たすか

- 画面に出すものは、すべてセッションの問い合わせから取れる。描画のコードは「表示」と「操作を呼ぶ」だけになるので、IMGUI の並べ方を変えても、後で UI Toolkit にしても、セッションはそのまま使える。
- 確認ダイアログは、セッションが `confirm` の関数を受け取る形にする。UI 側でダイアログの代わりに、画面の中の確認欄にもできる。
- 状態の変化は通知で届く。UI Toolkit のように「変わったときだけ描き直す」作りにも合う。
- Scene の操作もセッションを通るので、ウィンドウを閉じた状態の Scene ツール（Overlay など）も同じ API で作れる。

## 6. 進め方（Phase 2 のステップ）

各ステップの後に、バッチモードで EditMode テストを回してコンパイルと結果を確かめる（このプロジェクトの Unity を閉じていれば自分で回せる）。「構造」は移動・分割・名前の変更だけ。「ロジック」は中身の変更。同じステップに混ぜない。

| # | 種類 | 変更 | 影響範囲 | 互換のリスク |
|---|---|---|---|---|
| S1 | テスト | 特性テストを足す。生成（形の粒子位置）、なじませ（N 段後）、メッシュ（頂点数、ポリゴン数、サブメッシュ、境界、代表点の座標・法線・UV、全体のハッシュ）、端子 26 種、巻きつけ、沿わせる。今のコードで値を記録して固定する。床だけ・シーンの Collider なし・UV2 なしで回す | テストだけ | 無し |
| S2 | テスト | fixture のテストを足す。v1.0.0 の 30 本を読み込み、項目の値が欠けていないか（作ったときの値と比べる）、今のコードで保存し直しても値が変わらないか、`CopyTo` で全項目が写るか（P8 の守り） | テストだけ | 無し |
| S3 | テスト | セッションに移す操作の Undo のテスト。操作ごとに Undo の名前と、Undo 1 回で戻る値を記録する | テストだけ | 無し |
| S4 | 構造 | ファイルをフォルダ（Data・Core・Services・UI）へ移す。.meta ごと動かし GUID を保つ | パッケージ内のパスだけ | 低。`CableData.cs` などの GUID は変わらないので、保存済みの .asset はそのまま開ける |
| S5 | 構造 | 大きなファイルから型を別ファイルに出す（列挙型、`CableConnection`、`CableMeshOptions`・`CableMeshStats`、`CableSimulationRunner`）。新しいファイルの .meta は Unity に作らせる | 型の置き場所だけ | 低。ScriptableObject ではないので、保存済みデータは型の置き場所に依存しない |
| S6 | 構造 | CableAutoRouter を分ける（合わせ直し、つなぐ先、階層パス）。CableAutoRouter には今の public メソッドを全部残し、中身を転送する | CableAutoRouter と呼び出し元 | 中。公開 API のシグネチャは変えない |
| S7 | 構造 | 保存を `CableBakeService` に出す（ウィンドウの BakeNew・BakeUpdate の中身を移すだけ） | Window.cs、CableAssetBaker.cs | 中。Undo と SaveAssetIfDirty の順序を保つ |
| S8 | 構造 | `CableEditSession` を作り、ウィンドウの状態を移す。古いフィールドは `[SerializeField, HideInInspector]` で残し、`OnEnable` で一度だけセッションへ写す。開発用の道具（DemoDirector、UxProbe）のリフレクションも同じステップで直す | Window の 3 ファイル、Demo の 2 ファイル | 中。編集中にパッケージを更新した場合の続き（ドメインの再読み込み）を壊さない |
| S9 | 構造 | ウィンドウの操作をセッションへ移す。グループごとに分ける：9a 段階（新規・読み込み・やめる）、9b つなぐ先、9c 生成となじませ、9d 種類・端子・色、9e 中間点・巻きつけ・沿わせる、9f つまむ・固定 | Window の 3 ファイル | 中。本体はそのまま移し、Undo の順序を S3 のテストで確かめる |
| S10 | 構造 | Scene のハンドルを「描画と入力」と「意図」に分け、書き換えはセッションで行う。クリック位置の取得などは `CableSceneQueries` へ | CableSceneHandles.cs | 中。テストが呼ぶ public static（`FindNearbyTerminal`、`TryPickRod`、`AddWrap`）は転送で残す |
| S11 | 構造 | 画面の判断（ボタンを押せるか、出す文、長さの集計）をセッションの問い合わせへ。最初の画面の一覧を `CableSceneInventory` へ | Gui.cs、Home.cs | 低 |

S1〜S3 を先に済ませ、すべてのステップの後に同じテストが通ることを条件にする。各ステップはコミット 1 つにできる大きさにした。

## 7. 互換の制約に触れそうな所

| 所 | 何に触れるか | 守り方 |
|---|---|---|
| `CableData`・`CableSettings`・`CableControlPoint` の項目 | シリアライズ | 名前・型・順序を変えない（MIGRATION_MAP は「変更なし」） |
| `CableConnection` の項目名 | `routeJson` の JSON のキー、スクリプトの API | 変えない。ファイルを分けるだけ |
| 列挙型の番号と名前 | .asset（番号）、EditorUserSettings（`CableMaterialKind` は名前）、マテリアル名の `_Mochie` など | 変えない。ファイルを分けるだけ |
| `CablePresets.TYPES` の並びと名前 | ウィンドウの番号、`CableConnection.preset` の前方一致 | 触らない |
| ウィンドウの [SerializeField] | 編集中の状態（ドメインの再読み込みをまたぐ） | S8 で古いフィールドを残して写す |
| ウィンドウの private フィールド名 | 開発用の道具のリフレクション | S8 で道具も一緒に直す（配布物ではない） |
| `Undo.RecordObject(this, …)` | Undo で段階やつなぐ先が戻る | `this` の代わりにセッションを記録。S3 のテストで確かめる |
| public の型とメソッド | 利用者のスクリプト | すべて残す。中身を移したものは転送にする |
| `CableAutoRouter.RegenerateUnder`・`RegenerateAll` の既定の確認ダイアログ | 公開 API の挙動 | 既定の動き（ダイアログ、バッチモードでは断る）を残す |
| メッシュ生成の static な作業用リスト | 生成結果の順序依存 | 触らない（今回は移動だけ） |
| `CableWrap.BuildPath` の乱数の順序、ノイズの種のずらし（7919 など） | 生成結果 | 触らない |
| `MENU_PATH`、`PREF_DETAILED`、`SETTING_KEY` | メニューと設定 | 文字列を変えない |
| asmdef | ビルドへの混入 | `includePlatforms: Editor` のまま。新しい asmdef は作らない |
| ワールドのプロジェクト | `file:` でこの作業ツリーを読んでいる。開いている Unity が編集のたびにコンパイルし直す | 下の Q3 |

## 8. 決めてほしいこと

- **Q1 未コミットの 1.0.1 の変更**：このブランチには、3 本並びの直しと「ほかのケーブルに沿わせる」など、コミットしていない変更が載っている。リファクタリングの差分と混ざらないよう、先に `dev` で 1 つのコミットにしてよいか。（おすすめ：する）
- **Q2 コミット**：Phase 2 でステップごとにコミットしてよいか。push はしない。（おすすめ：する）
- **Q3 ワールドへの影響**：ワールドの Unity はこの作業ツリーをそのまま読むので、作業中の変更が開いているワールドに入る。リファクタリングは別の場所の作業ツリー（`git worktree`）で行い、ワールドは `dev` のままにしてよいか。（おすすめ：する。Q1 のコミットが前提）
- **Q4 `[Obsolete]`**：転送で残す public の API に `[Obsolete]` を付けると、利用者のスクリプトに警告が出る。今回は付けずに残すか。（おすすめ：付けない）
- **Q5 見つけた不具合**：P5（固定だけでは「やめる」の確認が出ない）は挙動の変更になるので、今回は直さずに記録だけにするか。（おすすめ：記録だけ。リファクタリングの後に別のコミットで直す）

## 9. 今回は見送ること

- UI Toolkit への移行、画面の並べ方の変更
- P4（Undo で戻らない状態）、P5、P6 の直し（挙動が変わる）
- データ → 生成の逆流（P7）を切ること（公開しているプロパティが変わる）
- `StartAssetEditing` でまとめる、Undo のグループ化（挙動が変わる）
- 生成の中の重複（Catmull-Rom など）をまとめる（浮動小数の順序が変わり、形が少し変わるおそれ）
- メッセージの文を UI 側に持たせる（P11。文の ID 化は API が変わる）
