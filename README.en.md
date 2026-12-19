# Procedural Cable Generator

A Unity editor tool that creates cables which sag naturally over floors and desks. Click the two ends, let gravity and collision settle the shape, and save it as a mesh.

[日本語](README.md) | English

![An RCA cable lying on the floor](Packages/works.tokage.cable-generator/Manual/Images~/quick_result.jpg)

After saving, only a MeshFilter and a MeshRenderer stay in the scene. No custom components or scripts are left behind, so the cables work in VRChat worlds as they are.

The window and its log lines are in Japanese or English: choose with "言語 / Language" at the bottom of the window's first screen ("Auto" is English unless Unity itself is set to Japanese). The manual is in Japanese, so this page gives the Japanese button labels next to the English ones. To let an AI agent wire a scene by script, choose your agent (Claude Code; Codex, Antigravity, Cursor) under "AI guide" on the same screen or in `Tools > TokageWorks > AI Guide`: it puts a short pointer file where the agent reads skills, inside this project only.

## Requirements

- Unity 2022.3
- Built-in Render Pipeline (the bundled materials use the Standard shader)

No other packages are needed. It also works in projects without the VRChat SDK.

The floor and furniture you lay cables on need colliders. For a desk or device that has none, a button adds a "Cable Collider" used only while authoring: a child object tagged EditorOnly, so the object itself is unchanged and nothing is added to the uploaded world.

If your project has the VRC Light Volumes or Mochie shaders, you can choose materials that use them from "マテリアル" (Material) on the first screen of the window.

## Installation

Use any one of these. Each of them installs the tool to `Packages/works.tokage.cable-generator`.

| Method | Steps |
|---|---|
| VCC (VRChat Creator Companion, ALCOM) | Add the listing `https://tokage-works.github.io/vpm/index.json`, then add "Procedural Cable Generator" on the project's manage screen |
| unitypackage | Download the `.unitypackage` from [Releases](https://github.com/tokage-works/unity-cable-generator/releases) and drag it into the Unity window |
| Unity Package Manager | Enter `https://github.com/tokage-works/unity-cable-generator.git?path=/Packages/works.tokage.cable-generator` in "Add package from git URL" |

On 2026-12-13 the repository and the VCC listing moved from khlizard to tokage-works. The previous URLs (such as `https://khlizard.github.io/vpm/index.json`) still work.

## Usage

1. Open `Tools > TokageWorks > Cable Generator` from the Unity menu
2. Press "＋ 新しいケーブルを作る" (+ New cable) and choose a preset from "プリセット" (Preset)
3. Click the start point and the end point in the Scene view
4. Press "重力でなじませる" (Settle with gravity), and when the shape has settled, press "保存" (Save)

Meshes are saved to `Assets/CableGenerator/Cables`. To change a saved cable, press "編集" (Edit) in the list in the window.

Other buttons you will use often:

| Label | Meaning |
|---|---|
| きれいめ / 無造作 / 輪にして置く | Lay style: Neat / Casual / Coil |
| 別の形にする | Try another shape |
| 離れているケーブルを合わせ直す | Re-fit cables whose equipment has been moved |
| 床や壁に這わせる / テープで留める・クリップで留める | Run straight along a floor or wall: click where the run starts, turns and ends. The cable is fastened there with tape or clips (also every 50 cm in between) and sags only slightly between them |
| 棒に巻きつける / 棒を 2 か所クリックして追加 | Wrap around a pole: click the pole twice (where the wrap starts and ends) |
| 区間 1, 区間 2, … | Rows for fastened points in the simple view: one row per straight run on one surface, with the name of the object it is fastened to, its count, a length field and × (remove that run) |
| …にケーブル用の Collider を付ける | Shown when a click or the cable passes through an object without a collider: adds an EditorOnly "Cable Collider" child so cables can rest on it. Manage them in the "ケーブル用の Collider" tab of `Tools > TokageWorks > Ports and Custom Connectors` |
| ほかのケーブルと束ねる / Scene でケーブルをクリック | Fasten beside a saved cable that is fastened with tape or clips: click that cable, and this cable gets the same fastened points shifted sideways by the cable widths (for running several cables together down a desk leg or around an edge) |
| 色 | Color of the cable and plug bodies: black, white, gray, red, blue, yellow, green |
| カール | Coiled cord, like headphone or guitar cables |
| 3 本並び | Three cords side by side that split into yellow, white and red plugs at each end (AV cable) |
| ケーブルの出る向き（上・下・左・右） | Which way the cable leaves an L-shaped plug (DC, 3.5 mm mini) |
| たるみ (%) | Slack: extra length added to the path, in percent |
| 点をつまんで直す | Grab points on the cable and drag them |
| 突き抜け | Red mark in the Scene view where the cable passes through a collider |
| ケーブル同士の衝突 | Collision between cables (on by default): a cable does not pass through itself, and a new cable rests on top of saved cables it crosses |

A second window, `Tools > TokageWorks > Ports and Custom Connectors`, is for things you prepare yourself. You do not need it just to make cables.

| Label | Meaning |
|---|---|
| 差し込み口（つなぐ先） / Scene でクリックして作る | Ports: click a face of your own equipment to create a socket marker there, so cable ends snap to it |
| 名前 / 合う端子 | Rename a port, or set which plug fits it. Cables already connected to the port stay connected |
| 登録した端子 / ＋ 新しい端子を登録する | Custom plugs: register your own mesh as a plug, with a preview for aligning it |

Details are in the [manual](Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md) (Japanese, with pictures). A version with more figures is at <https://tokage-works.github.io/unity-cable-generator/>.

### Bundled props

The package includes four models: a 6-outlet power strip, a black household power strip (5 outlets on top and 1 on the end), a cable reel, and an AC adapter brick (the box in the middle of a laptop-style power cord). Place them with "小物を置く" (Place props) on the first screen of the window: "電源タップ" is the power strip, "家庭用タップ" is the household power strip, "ケーブルリール" is the cable reel, and "AC アダプター" is the adapter brick (plug a power cable into `Port_AC`, and start the DC cord from `Port_DC`). Their outlets carry markers (`Port_Outlet1` and so on) that you can set as the "つなぐ先" (Connect to) of a cable end. For your own equipment, add an empty child object where the socket is (+Z pointing out) and it works as a marker too. Put the expected connector in its name, such as `Port_In [HDMI]`, and the window warns you when a cable with a different connector is connected. Props placed this way get a "Cable Collider" (EditorOnly), so cables rest on them.

![The bundled power strip, household power strip, and cable reel](Packages/works.tokage.cable-generator/Manual/Images~/props.jpg)

## Development

This repository is a project that opens directly in Unity 2022.3.

| Folder | Contents |
|---|---|
| `Packages/works.tokage.cable-generator` | The package that is distributed |
| `Assets/CableGeneratorDev` | Tests, scenes for checking behavior, and the scene and direction scripts for the demo video (not included in releases). `Tests/Fixtures` holds a scene and cables made with a released version, for compatibility checks |
| `promo` | Where the Booth, SNS and demo-video materials live ([index](promo/README.md), Japanese). Only the storyboard and the index are in the repository; images, videos and draft texts are kept locally |
| `tools` | A script that builds the `.unitypackage`, a script that builds the HTML manual (figures and page skeleton in `tools/manual`), a script that records the demo video, and a script that makes the fixtures (`tools/fixtures`) |

The package code (`Packages/works.tokage.cable-generator/Editor`) is split into folders by role. A folder uses the ones below it, never the other way round.

| Folder | Contents |
|---|---|
| `UI` | Windows, Scene view handles, inspectors. They draw, take input, and call `Services` below |
| `Services` | Things that read and write Unity scenes and assets: saving, ports, materials, backups, refitting. The state and operations of the cable being made, plus what the window shows and whether its buttons are enabled (`CableEditSession`), the Scene view edits (`CableSceneEdits`) and scene lookups (`CableSceneQueries`) also live here, so tests can call them without opening the window |
| `Core` | The math that builds the shape and the mesh (initial shape, settling, wrapping, fasteners, connectors) |
| `Data` | Saved data (`CableData`, `CableSettings`), enums, presets |
| `Text` | The mechanism for on-screen text (`L`) |

`CableAutoRouter.cs` and `CablePipeline.cs`, directly under `Editor`, are the entry points for scripts. `AI/SKILL.md` in the package is a guide (Japanese; `SKILL.en.md` is the English one) for asking an AI agent to wire a scene by script. The test `CableAiGuideTests` checks that its lists of fields, presets and connectors match the code and that its examples compile; after editing an example, re-record `Tests/CableAiGuideExamples.cs` with `CABLE_GOLDEN_RECORD=1`. Users can install a short file that points to this guide into the folder their agent reads (`.claude/skills`, `.agents/skills` in the project) from "AI guide" on the window's first screen or `Tools > TokageWorks > AI Guide` (`CableAiGuide`).

Text shown in windows and logs is written in Japanese as `L.T("text")`, or `L.F("{0}が {1} cm 動きます", name, length)` when it takes values. Translations live in `Editor/Text/<language>.tsv` (a tab-separated table of Japanese, context and translation); English (`en.tsv`) is included, and adding another table makes the tool show that language. Tests (`CableTextGuardTests`) catch text that is not wrapped and text that has no translation; after adding text, run the tests with `CABLE_GOLDEN_RECORD=1` to add the new rows to the tables, then fill in the translations. Tests always run in Japanese, whatever the language setting of the PC.

Run the tests in the Test Runner (EditMode). From the command line:

```
Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml
```

`Tests/Golden` records the generated shapes (76 cases across presets, layouts, connectors and so on), the result of reading the fixture cables, the list of public types and members, and the undo of each operation (its name and what one undo restores); the tests compare against those records. After an intended change, run with the environment variable `CABLE_GOLDEN_RECORD=1` to record them again.

The demo video is recorded with `pwsh tools/record-demo.ps1 -Cut 4` (`-All` for every cut), which operates Unity automatically while recording. It needs Windows and ffmpeg. The cuts are described in the [storyboard](promo/video/storyboard.md) (Japanese). The 1.1.0 video and promo images are made without screen recording: run `PromoShots.ShootAll` (stills) and `PromoShots.ShootVideo` (video frames) in batch mode, then assemble them with `booth_slides.py`, `sns_images.py` and `promo_video.py` in `tools/promo/` (steps are in the storyboard). The three Booth images that show the editor are built from Unity screenshots taken with `tools/ux-probe.ps1`, passed to `booth_two_clicks.py`, `booth_refit.py` and `booth_slides.py`.

Edit the manual in Markdown, then rebuild the HTML with `python tools/build-manual-html.py`. Figures that only the HTML has live in `tools/manual/figures.html` and go where the Markdown has `<!-- fig:name -->`. The Markdown conventions the build understands (parts with `<!-- part: … -->`, collapsible `<details>`, the "added in 1.1.0" badge with `<!-- new -->` at the end of a heading, and so on) are listed at the top of the script. The build warns about in-page links with no target. Window screenshots are cropped from UxProbe captures with `python tools/manual/shots.py <capture folder>`. When the manual HTML lands on `main`, `.github/workflows/pages.yml` publishes it to GitHub Pages (once Settings > Pages > Source is set to "GitHub Actions").

The mesh and prefab of the "AC アダプター" prop (`Props/AcAdapterBrick`) are rebuilt with `Unity.exe -batchmode -quit -projectPath . -executeMethod TokageWorks.AcAdapterBrickBuilder.Build` (the shape is written in `Assets/CableGeneratorDev/Demo/Editor/AcAdapterBrickBuilder.cs`; the other props are FBX files made in Blender).

The "first screen" picture in the manual is taken with `Unity.exe -projectPath . -executeMethod TokageWorks.ManualShots.Run` (it writes `recordings/manual-shots/win_home.png` and closes Unity by itself).

To make a release, update `version` in `package.json` and `CHANGELOG.md`, then push a tag in the form `v1.0.0`. The VCC listing is rebuilt once a day by [tokage-works/vpm](https://github.com/tokage-works/vpm); to list a new release right away, run `gh workflow run build-listing.yml -R tokage-works/vpm`.

## License

[MIT License](LICENSE)

Cables made with this tool may be included in your own assets, free or paid. Ask the people who use your asset to install this tool too: without it, some materials go missing and the cables cannot be edited. See [chapter 9 of the manual](Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md#自分のアセットにケーブルを入れて配布する) (Japanese).
