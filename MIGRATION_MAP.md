# MIGRATION_MAP（初版・承認待ち）

保存される項目の、旧から新への対応。計画は [REFACTOR_PLAN.md](REFACTOR_PLAN.md)。

**利用者のデータ（.asset と routeJson）は、何も変えない。** 名前・型・順序・列挙型の番号を保つので、移行の手段は要らない。変えるのはウィンドウが自分の中に持つ編集中の状態だけ（下の「ウィンドウの状態」）。

ファイルを Data フォルダへ移すときは .meta ごと動かすので、`CableData.cs`・`CableConnectorDefinition.cs` の GUID は変わらない（保存済みの .asset が参照するのはこの GUID）。

## CableData（ScriptableObject、ケーブルの .asset）

| 旧クラス.旧フィールド | 新クラス.新フィールド | 型変化 | 移行手段 |
|---|---|---|---|
| CableData.settings | 同じ | 無し | 不要 |
| CableData.controlPoints | 同じ | 無し | 不要 |
| CableData.material | 同じ | 無し | 不要 |
| CableData.connectorMaterial | 同じ | 無し | 不要 |
| CableData.initialPositions | 同じ | 無し | 不要 |
| CableData.positions | 同じ | 無し | 不要 |
| CableData.anchorPinned | 同じ | 無し | 不要 |
| CableData.userPinned | 同じ | 無し | 不要 |
| CableData.bakedMesh | 同じ | 無し | 不要 |
| CableData.fromPath | 同じ | 無し | 不要 |
| CableData.toPath | 同じ | 無し | 不要 |
| CableData.autoRouted | 同じ | 無し | 不要 |
| CableData.routeJson | 同じ | 無し | 不要 |
| CableData.autoLength | 同じ | 無し | 不要 |
| CableData.lengthSlack | 同じ | 無し | 不要 |
| CableData.shapeEdited | 同じ | 無し | 不要 |

## CableSettings（[Serializable]、CableData.settings）

すべて「新クラス.新フィールド＝同じ、型変化＝無し、移行手段＝不要」。

- 基本：`cableLength`、`diameter`、`segmentLength`
- 形：`seed`、`meanderStrength`、`meanderWavelength`、`loopAmount`、`loopRadius`、`curlStrength`、`spreadWidth`、`gatherLoops`
- 物理：`bendStiffness`、`shapeMemory`、`gravity`、`friction`、`damping`、`selfCollision`、`environmentCollision`、`collisionMask`、`useFloorPlane`、`floorHeight`、`substeps`、`maxSteps`
- メッシュ：`radialSegments`、`meshSampleSpacing`、`simplifyTolerance`、`maxBendAngle`、`capRings`、`capHeight`、`generateLightmapUv`
- 端子：`startConnector`、`endConnector`、`connectorColor`、`connectorScale`、`startConnectorRoll`、`endConnectorRoll`
- 1.0.1 で足したもの：`startCustomConnector`、`endCustomConnector`、`color`、`coil`、`coilWireDiameter`、`coilPitch`、`coilStraightLength`、`coilPointsPerTurn`、`coilRadialSegments`、`coilNormalMap`、`tripleCord`、`tripleSplitLength`、`tripleJackPitch`

## CableControlPoint（[Serializable]、CableData.controlPoints の要素）

すべて「同じ、無し、不要」：`position`、`pinned`、`useDirection`、`direction`、`surfaceNormal`、`surfacePoint`、`wrap`、`wrapEnd`、`wrapRadius`、`wrapTurns`、`wrapStartDirection`、`wrapJitter`、`followPath`、`followName`、`followSide`

## CableConnection（[Serializable]、routeJson の JSON とスクリプトの API）

ファイルを CableAutoRouter.cs から分けるだけ。項目はすべて「同じ、無し、不要」：`name`、`fromPath`、`toPath`、`preset`、`slack`、`length`、`diameter`、`seed`、`waypoints`、`waypointPinned`、`useFromDirection`、`useToDirection`、`startConnector`、`endConnector`、`connectorColor`、`startCustomConnector`、`endCustomConnector`、`color`、`tripleCord`、`tripleJackPitch`

## CableConnectorDefinition（ScriptableObject、登録した端子の .asset）

すべて「同じ、無し、不要」：`displayName`、`mesh`、`materials`、`meshScale`、`forwardAxis`、`upAxis`、`cableEntry`、`seatLength`、`maxCableDiameter`

## 列挙型

ファイルを分けるだけ。名前と番号を変えない。

| 列挙型 | 値 | 保存のされ方 |
|---|---|---|
| CableConnectorType | None 0 … CType30A 10（1.0.0）、Hdmi 11 … MiniPhoneL 26、Custom 100 | .asset に番号。CableConnection には名前 |
| CableConnectorColor | Red 0、White 1、Yellow 2、Black 3（番号は暗黙） | .asset に番号。CableConnection には名前 |
| CableColor | Black 0、White 1、Gray 2、Red 3、Blue 4、Yellow 5、Green 6 | .asset に番号。CableConnection には名前 |
| CableConnectorAxis | PlusX 0 … MinusZ 5 | 登録した端子の .asset に番号 |
| CableMaterialKind | Auto 0、Standard 1、LightVolumes 2、Mochie 3 | EditorUserSettings に名前。マテリアル名の後ろにも名前（`_Mochie` など） |

## 設定と控え

| 旧 | 新 | 型変化 | 移行手段 |
|---|---|---|---|
| EditorPrefs `TokageWorks.CableGenerator.Detailed` | 同じ | 無し | 不要 |
| EditorUserSettings `TokageWorks.CableGenerator.MaterialKind` | 同じ | 無し | 不要 |
| Library/TokageWorks/CableBackup（`manifest.json` の `label`・`time`・`assetPaths`・`files`） | 同じ | 無し | 不要 |

## ウィンドウの状態（変える所）

`CableGeneratorWindow` が [SerializeField] で持つ編集中の状態を、新しい `CableEditSession`（ScriptableObject、DontSave、ウィンドウが [SerializeField] で持つ）へ移す。利用者のプロジェクトには残らないが、編集中にドメインが読み直されたとき（スクリプトの更新、パッケージの更新）に続きから編集できるよう、旧フィールドを残して写す。

移行手段は、旧フィールドを `[SerializeField, HideInInspector]` で残し、`OnEnable` でセッションが無ければ作って旧フィールドから写し、写したら旧フィールドを空にする。ウィンドウは EditorWindow なので `ISerializationCallbackReceiver` の中では ScriptableObject を作れない。そのため写すのは `OnEnable` で行う。旧フィールドと写す処理は消さずに残す。

| 旧クラス.旧フィールド | 新クラス.新フィールド | 型変化 | 移行手段 |
|---|---|---|---|
| CableGeneratorWindow.working | CableEditSession.working | 無し | 旧フィールドを残し、OnEnable で写す |
| CableGeneratorWindow.editingAsset | CableEditSession.editingAsset | 無し | 同上 |
| CableGeneratorWindow.editingObject | CableEditSession.editingObject | 無し | 同上 |
| CableGeneratorWindow.startTerminal | CableEditSession.startTerminal | 無し | 同上 |
| CableGeneratorWindow.endTerminal | CableEditSession.endTerminal | 無し | 同上 |
| CableGeneratorWindow.bakeFolder | CableEditSession.bakeFolder | 無し | 同上 |
| CableGeneratorWindow.bakeName | CableEditSession.bakeName | 無し | 同上 |
| CableGeneratorWindow.autoGenerate | CableEditSession.autoGenerate | 無し | 同上 |
| CableGeneratorWindow.typeIndex | CableEditSession.typeIndex | 無し | 同上 |
| CableGeneratorWindow.holdStart | CableEditSession.holdStart | 無し | 同上 |
| CableGeneratorWindow.holdEnd | CableEditSession.holdEnd | 無し | 同上 |
| CableGeneratorWindow.stage | CableEditSession.stage | 無し（`Stage` 列挙型をセッション側へ移す。番号は同じ） | 同上（番号で写す） |
| CableGeneratorWindow.changed | CableEditSession.changed | 無し | 同上 |
| CableGeneratorWindow.scroll | 同じ（ウィンドウに残す） | 無し | 不要 |
| CableGeneratorWindow.showPhysics | 同じ（ウィンドウに残す） | 無し | 不要 |
| CableGeneratorWindow.showMesh | 同じ（ウィンドウに残す） | 無し | 不要 |

スクロールと折りたたみは画面の状態なのでウィンドウに残す。開発用の道具（DemoDirector・UxProbe）がリフレクションで読む `stage`・`working` は、S8 で道具の側も直す。
