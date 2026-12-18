#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TokageWorks
{
    /// <summary>
    /// 接続 1 本分の指定。つなぐ先は「位置＝端子が機材の面に当たる点、+Z＝ケーブルが機材から出ていく向き、+Y＝端子の上」。
    /// </summary>
    [Serializable]
    public class CableConnection
    {
        // アセット名・オブジェクト名
        public string name;
        // 端子 Transform の階層パス（シーンのルートからの A/B/C。同名の兄弟は 名前[2] のように 0 始まりの添字で指定）
        public string fromPath;
        public string toPath;
        // CablePresets.ALL の名前の前方一致。空ならプリセットを当てない
        public string preset;
        // 余長。全長 = 経路長 × (1 + slack) ＋ 向き指定に必要な最小余長
        public float slack = 0.2f;
        // 0 より大きければ全長をこの値に固定する（経路や必要最小長より短ければ引き上げる）
        public float length;
        // 0 以下ならプリセットのまま
        public float diameter;
        public int seed = 12345;
        // ワールド座標の中間点（既定ではガイド）
        public Vector3[] waypoints;
        // 省略可。あれば対応する中間点を固定点にする
        public bool[] waypointPinned;
        public bool useFromDirection = true;
        public bool useToDirection = true;
        // CableConnectorType / CableConnectorColor の名前。空ならプリセットのまま
        public string startConnector;
        public string endConnector;
        public string connectorColor;
        // 登録した端子（CableConnectorDefinition）の、アセットの GUID かパス。入れると、その端は「登録した端子」になる
        public string startCustomConnector;
        public string endCustomConnector;
        // CableColor の名前（Black、White、Gray、Red、Blue、Yellow、Green）。ケーブルと端子の胴の色。空なら黒（前に作ったケーブルを作り直すときは、その色のまま）
        public string color;
        // true なら 3 本並び（黄・白・赤の AV ケーブル）にする。RCA の端子に使う。false ならプリセットのまま
        public bool tripleCord;
        // 3 本並びの、端の端子の間隔 (m)。0 ならプリセットのまま
        public float tripleJackPitch;
        // 省略可。"Tape" か "Clip" を入れた中間点は、留める点にする（そこでケーブルを面に留める。留めた所は動かず、留めた間はほぼ張る）。
        // 留める点の waypoints には、面の上の点を入れる（ケーブルは、そこから半径ぶん浮く）
        public string[] waypointFastener;
        // 省略可。留める点の、留めた面の法線。無ければ（ゼロなら）上向きの面
        public Vector3[] waypointNormal;
        // 省略可。0 より大きい中間点は、なじませるあいだも、その点へ引き寄せる（0〜1。1 がいちばん強い）。
        // waypointPinned が true の点と、留める点では使わない
        public float[] waypointPull;
        // 省略可。棒（支柱やスタンドの脚）への巻きつけ。入れる位置は、巻きの中ほどにいちばん近い区間（ウィンドウで足すときと同じ）
        public CableWrapSpec[] wraps;
        // 0 より大きければ、まっすぐ並んだ留める点のあいだを、この間隔 (m) で留める（面が途切れる所には足さない）
        public float fastenInterval;
        // CableFastenerColor の名前（White、Black、Silver）。テープの色。空ならプリセットのまま
        public string fastenTapeColor;
        // 省略可。束ねる相手の、保存したケーブルの階層パス。相手の留める点の横に、太さぶんずらして留める（waypoints は使わない）。
        // 作り直すたびに、相手の今の留める点に合わせ直す
        public string bundleWithPath;
    }

    /// <summary>
    /// 棒への巻きつけ 1 つ分の指定（CableConnection.wraps）。棒の軸の 2 点と、棒の半径を渡す。
    /// </summary>
    [Serializable]
    public class CableWrapSpec
    {
        // 棒の軸の上の 2 点（ワールド座標）。この間に巻く。順はどちらでもよい（ケーブルが来る側から巻き始める）
        public Vector3 axisStart;
        public Vector3 axisEnd;
        // 棒の半径 (m)
        public float rodRadius;
        // 巻き数。0 なら、巻く長さから決める。負なら、逆回りに巻く
        public float turns;
        // 巻きの不ぞろい（0〜1）。0 なら、等間隔にぴったり巻く
        public float jitter = 0.3f;
    }
}
#endif
