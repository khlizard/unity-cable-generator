---
name: procedural-cable-generator
description: Unity のエディター拡張「Procedural Cable Generator」（TokageWorks）で、ケーブルのメッシュを C# のスクリプトから作る。VRChat のワールドなどで「機材をケーブルでつないで」「電源を床に這わせて」「マイクスタンドに巻いて」と頼まれたとき、CableAutoRouter や CableConnection を使うコードを書くとき、作ったケーブルを機材の移動に合わせて作り直すときに使う。
---

# Procedural Cable Generator をスクリプトから使う

床や机に乗ったケーブルのメッシュを作る、Unity のエディター拡張です（Unity 2022.3、エディターでだけ動く）。人はウィンドウ（`Tools > TokageWorks > Cable Generator`）で作りますが、同じことを C# から頼めます。窓口は `TokageWorks.CableAutoRouter` と `TokageWorks.CableConnection` の 2 つです。

1 本のケーブルは、「どこから」「どこへ」「どのプリセットで」を書いた `CableConnection` 1 つです。渡すと、形を作り、重力でなじませ、メッシュをアセットに保存し、シーンに置くところまで行います。

## 進め方

1. シーンを調べる。機材と、つなぐ先（差し込み口の目印）の階層パスを集める。
2. `CableConnection` の配列を書き、`CableAutoRouter.ConnectAllReport` に渡す。
3. 返った `Report` を見る。失敗と知らせを読み、直して、もう一度渡す。
4. シーンを保存する。

## Unity でコードを動かす

スクリプトは `Editor` という名前のフォルダに置きます（例：`Assets/Editor/WireBooth.cs`）。エディター専用のコードなので、ほかの場所に置くとビルドで失敗します。

| 状況 | 動かし方 |
|---|---|
| 人がそのプロジェクトを Unity で開いている | `[MenuItem("Tools/Wire Booth")]` を付けた static メソッドにして、人にメニューを押してもらう。Unity でコードを実行できる道具（MCP など）があれば、それで呼ぶ |
| 開いていない | `Unity.exe -batchmode -quit -projectPath <プロジェクト> -executeMethod WireBooth.Run -logFile <ログ>`。メソッドの中でシーンを開き、最後に保存する（下の例）。結果は `Debug.Log` でログに出す |

同じプロジェクトを Unity で開いているあいだは、バッチモードでは動かせません。人が開いている Unity を、断りなく閉じてはいけません。

## つなぐ先と階層パス

つなぐ先は、機材の差し込み口に置いた空のオブジェクト（Transform だけで、子が無い）です。位置は差し込み口の穴の中心で機材の表面の高さ、+Z はケーブルが機材から出ていく向き、+Y は端子の上です。

- `fromPath`・`toPath` には、シーンのいちばん上からの階層パスを書きます（`Booth/Mixer/Port_Power`）。同じ名前の兄弟があるときは、`名前[1]` のように 0 始まりの番号を付けます。手で書かずに、`CableAutoRouter.GetPath(transform)` で作ると間違えません。
- つなぐ先が無い機材には、先に作ります。`new GameObject("Port_Power")` を機材の子にして、位置と向きを上のとおりに合わせます。名前を `Port` で始めると、ウィンドウの一覧にも出ます。
- 名前に `[hdmi]` のように合う端子を書くと、違う端子のケーブルをつないだときに人に知らせが出ます（`Port_Out [hdmi]`）。書ける名前：`rca`、`usb-a`、`usb-b`、`usb-c`、`xlr-male`、`xlr-female`、`phone`、`mini-plug`、`ac-plug`、`iec-c13`、`iec-c14`、`c-type-30a`、`dc-plug`、`hdmi`、`lan`、`speakon`、`dmx-male`、`dmx-female`、`bnc`、`vga`、`dvi`、`dsub25`、`centronics`。
- ケーブルは、つなぐ先を階層パスで覚えます。作ったあとに名前や親を変えると、作り直せなくなります（変えたときは `CableAutoRouter.RewritePathsReport` でパスを書き換える）。

## いちばん小さい例：機材どうしをつなぐ

```csharp
using TokageWorks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WireBooth
{
    [MenuItem("Tools/Wire Booth")]
    public static void ConnectDevices()
    {
        var list = new[]
        {
            new CableConnection
            {
                name = "Rca_Player_Mixer",
                fromPath = "Booth/Player/Port_Out",
                toPath = "Booth/Mixer/Port_In1",
                preset = "rca",
                slack = 0.2f,
            },
            new CableConnection
            {
                name = "Pwr_Mixer",
                fromPath = "Booth/PowerStrip/Port_Outlet1",
                toPath = "Booth/Mixer/Port_Power",
                preset = "power-2p-iec",
            },
        };
        // 作ったケーブルを入れる親（null ならシーンのいちばん上）
        GameObject parent = GameObject.Find("Booth/Cables");
        CableAutoRouter.Report report = CableAutoRouter.ConnectAllReport(
            list, "Assets/CableGenerator/Cables", parent != null ? parent.transform : null, true);
        Log(report);
    }

    // うまくいったかは、文の中の言葉ではなく型で見分ける
    static bool Log(CableAutoRouter.Report report)
    {
        foreach (CableAutoRouter.Result r in report.results)
        {
            if (r.Failed) Debug.LogError(r.line);                               // 何も作っていない
            else if (!string.IsNullOrEmpty(r.message)) Debug.LogWarning(r.line); // 作ったが、知らせがある
            else Debug.Log(r.line);
        }
        return report.Ok;
    }
}
```

保存先のフォルダは、無ければ作られます。`ConnectAllReport` の最後の引数が `true` なら、先に作ったケーブルの上に、次のケーブルが乗ります。プリセットの始点側の端子が `fromPath` に、終点側の端子が `toPath` に付きます（`power-2p-iec` なら、`fromPath` がコンセント、`toPath` が機材）。

バッチモードで動かすときは、シーンを開いてから呼び、最後に保存します。

```csharp
    public static void RunInBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Booth.unity");
        ConnectDevices();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
    }
```

## CableConnection の項目

| 項目 | 内容 |
|---|---|
| `name` | ケーブルの名前（オブジェクトとアセットの名前になる） |
| `fromPath`・`toPath` | 始点・終点のつなぐ先の階層パス |
| `preset` | プリセットの英数字の名前（下の表）。空なら直径 8 mm の端子なしのケーブル |
| `slack` | たるみ。0.2 で経路より 20 % 長い（書かなければ 0.2） |
| `length` | 全長 (m)。入れると `slack` より優先する。足りなければ引き上げて、知らせを返す |
| `waypoints` | 通したい所（ワールド座標）。`fromPath` の側から `toPath` の側へ、通る順に書く。机から床へ下りる所のように、物の角を回る所には書かなくてよい（なじませると、角に沿って下りる） |
| `waypointPinned` | `true` の点は必ず通る（固定）。書かなければ、はじめの形を寄せるだけ（ガイド） |
| `waypointPull` | 0〜1。0 より大きい点は、なじませるあいだもその点へ引き寄せる（重さや机に負ければ離れる） |
| `waypointFastener`・`waypointNormal` | `"Tape"` か `"Clip"` を入れた点は、面に留める。その点の `waypoints` には面の上の点を入れる。`waypointNormal` は面の法線で、書かなければ上向きの面（床や机） |
| `fastenInterval` | 0 より大きければ、まっすぐ並んだ留める点のあいだを、この間隔 (m) で留める |
| `fastenTapeColor` | テープの色。`White`、`Black`、`Silver` |
| `wraps` | 棒への巻きつけ（`CableWrapSpec` の配列）。`axisStart`・`axisEnd`（棒の軸の上の 2 点）、`rodRadius`（棒の半径）、`turns`（巻き数。0 なら長さから決める。負なら逆回り）、`jitter`（不ぞろい 0〜1。書かなければ 0.3） |
| `bundleWithPath` | 束ねる相手の、保存したケーブルの階層パス。相手の留める点の横に並べて留める。入れると `waypoints` は使わない |
| `startConnector`・`endConnector` | 端子の上書き（下の一覧） |
| `connectorColor` | 端子の帯の色。`Red`、`White`、`Yellow`、`Black` |
| `color` | ケーブルの色。`Black`、`White`、`Gray`、`Red`、`Blue`、`Yellow`、`Green` |
| `tripleCord` | `true` で 3 本並び（黄・白・赤の AV ケーブル） |
| `useFromDirection`・`useToDirection` | つなぐ先の向き（+Z）へまっすぐ出すか（書かなければ true） |
| `diameter`・`seed` | 直径 (m) の上書きと、乱数の種（同じ種なら同じ形） |

### プリセット

| 名前 | 中身 |
|---|---|
| `power-standard`・`power-heavy` | 電源ケーブル（端子なし。標準／太くて硬い） |
| `power-2p-iec` | 機材の電源ケーブル（平行 2P → IEC C13） |
| `iec-extension` | 電源の延長（IEC C14 → C13） |
| `extension-reel` | 延長コード（接地 2P プラグ） |
| `mains-c30` | 幹線（C 型 30A、太い） |
| `dc-adapter`・`dc-adapter-angled` | AC アダプターのコード（片側だけ DC プラグ。まっすぐ／L字） |
| `ac-adapter-wall` | AC アダプター（コンセントに挿す本体 → DC プラグ） |
| `rca`・`av-rca` | RCA（1 本／3 色の 3 本並び） |
| `xlr`・`mic-xlr-phone` | XLR（メス → オス）／マイク用（XLR → フォーン） |
| `phone`・`mini-plug`・`speakon` | フォーン 6.3 mm／ミニプラグ 3.5 mm／スピコン（両端） |
| `headphone-curl`・`guitar-curl` | カールコード（ミニプラグ／フォーン） |
| `dmx`・`bnc` | DMX（5 ピン）／BNC（同軸） |
| `hdmi`・`vga`・`dvi` | 映像のケーブル（両端） |
| `usb-a-b`・`usb-c`・`thin-usb-a-c`・`lan`・`printer` | USB、LAN、プリンター |
| `multicore` | 太い多芯ケーブル（端子なし） |
| `neat`・`casual`・`gathered` | 置き方だけのプリセット（きれいめ／無造作／余りを束ねて置いた） |

### 端子

`Rca`、`UsbA`、`UsbB`、`UsbC`、`XlrMale`、`XlrFemale`、`Xlr5Male`、`Xlr5Female`、`Phone`、`MiniPhone`、`MiniPhoneL`、`Speakon`、`Bnc`、`Hdmi`、`Vga`、`Dvi`、`DSub25`、`Centronics36`、`Rj45`、`AcPlug2P`、`AcPlug2PE`、`AcAdapter`、`IecC13`、`IecC14`、`CType30A`、`DcPlug`、`DcPlugL`、`None`

## 例：電源を床に這わせて留める

留める点には、面の上の点を入れます。床の高さは、`Physics.Raycast` で上から下へ調べると確かです。

```csharp
    [MenuItem("Tools/Wire Floor Power")]
    public static void FloorPower()
    {
        var c = new CableConnection
        {
            name = "Pwr_Floor",
            fromPath = "Room/WallOutlet/Port_Outlet1",
            toPath = "Booth/PowerStrip/Port_Cord",
            preset = "power-standard",
            // 壁ぎわに下ろしてから、床の上をまっすぐ進む
            waypoints = new[] { OnFloor(0.2f, 3.0f), OnFloor(2.6f, 3.0f), OnFloor(2.6f, 1.2f) },
            waypointFastener = new[] { "Tape", "Tape", "Tape" },
            fastenInterval = 0.6f,
            fastenTapeColor = "Black",
        };
        Log(CableAutoRouter.ConnectAllReport(new[] { c }, "Assets/CableGenerator/Cables", null, true));
    }

    // (x, z) の真下にある床の上の点
    static Vector3 OnFloor(float x, float z)
    {
        RaycastHit hit;
        if (Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out hit, 10f)) return hit.point;
        return new Vector3(x, 0f, z);
    }
```

## 例：マイクスタンドに巻く

```csharp
    [MenuItem("Tools/Wire Mic Stand")]
    public static void MicStand()
    {
        Transform stand = GameObject.Find("Stage/MicStand/Pole").transform;
        var c = new CableConnection
        {
            name = "Mic_1",
            fromPath = "Stage/Mixer/Port_Mic1",
            toPath = "Stage/MicStand/Port_Mic",
            preset = "xlr",
            wraps = new[]
            {
                new CableWrapSpec
                {
                    // 棒の軸の上の 2 点（表面ではなく、棒の中心）
                    axisStart = stand.position + Vector3.up * 0.2f,
                    axisEnd = stand.position + Vector3.up * 1.3f,
                    rodRadius = 0.012f,
                },
            },
        };
        Log(CableAutoRouter.ConnectAllReport(new[] { c }, "Assets/CableGenerator/Cables", null, true));
    }
```

## 結果の読み方

| 見る所 | 内容 |
|---|---|
| `report.Ok` | 失敗が無い |
| `report.results[i]` | 渡した順の、1 本ごとの結果 |
| `result.kind` | `Made`（作った）、`Rebuilt`（作り直した）、`Nudged`（端だけ寄せた）、`Rewritten`、`Unchanged`、`Skipped`、`Failed`、`Held`（確認が要るので止めた） |
| `result.cable` | 作ったケーブルの GameObject。失敗なら null |
| `result.line`・`result.message` | 1 行の文と、理由や知らせ |

## よくある失敗

| 起きること | わけと直し方 |
|---|---|
| 「つなぐ先が見つかりません」 | 階層パスが違う。`CableAutoRouter.GetPath(transform)` で作り直す。非アクティブな親の下にないかも見る |
| 「プリセットが見つかりません」 | 上の表の名前を使う |
| ケーブルが机や機材を突き抜けて落ちる（知らせに物の名前が出る） | その物に Collider が無い。`CableProxyCollider.Add(物, new CableSettings().collisionMask)` で、ケーブル用の Collider（ビルドに入らない）を付けてから作り直す |
| 留める点が増えない | `fastenInterval` は、同じ面でまっすぐ並んだ留める点のあいだにだけ足す。面に Collider が要る |
| 端子が逆を向く・機材に埋まる | つなぐ先の +Z が、機材から外へ出ていない |
| 全長が引き上げられた、と知らせが出る | `length` が経路より短い。`length` を外して `slack` に任せる |
| 「束ねる相手のケーブルが見つかりません」 | `bundleWithPath` には、保存したケーブル（このツールで作ったもの）の階層パスを入れる |

## 作ったあと

- 機材を動かしたら、`CableAutoRouter.RegenerateUnderReport(親, null)` で、親の下のケーブルをつなぐ先に合わせて作り直せます。太さ・端子・色は作ったときのまま、経路と長さだけ決め直します。
- 同じ `name` でもう一度作ると、別のケーブルがもう 1 本でき、アセットは `名前 1.asset` のように番号が付きます（前のアセットは上書きしない）。やり直すときは、前のオブジェクトとアセットを消してから作ります。
- シーンに残るのは `MeshFilter` と `MeshRenderer` だけです。つなぐ先のパスや中間点は、保存先のアセット（`CableData`）が覚えています。中身を確かめるときは、`CableAssetBaker.TryFindAsset(ケーブル, out CableData data)` で取り、`data.controlPoints`（留める点は `fastener` が `None` でない）や `data.settings.cableLength` を見ます。
- RCA の左右のように口が 2 つずつあるときは、1 本ずつ 2 本作ります（`av-rca` は、3 つの端子が 1 本にまとまったケーブル）。
- 人がウィンドウで開いて保存したケーブルは、以後、ウィンドウで保存した形から作り直されます。
- くわしい説明は、パッケージの `Manual/CableGenerator_Manual.md` の付録 D にあります。
