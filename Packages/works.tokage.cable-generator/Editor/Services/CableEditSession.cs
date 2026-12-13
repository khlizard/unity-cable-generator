#if UNITY_EDITOR
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルを 1 本作っている（または編集している）あいだの状態。
    /// ケーブル生成ウィンドウが 1 つ持つ。Undo に記録するので、ウィンドウとは別のオブジェクトにしてある
    /// （シーンにもアセットにも保存しない。ドメインリロードには耐える）。
    /// </summary>
    internal sealed class CableEditSession : ScriptableObject
    {
        /// <summary>段階。待機中は最初の画面を出し、Scene ビューにも何も出さない</summary>
        public enum Stage
        {
            // 何も編集していない
            Idle,
            // 新しいケーブルを作っている
            New,
            // 保存済みのケーブルを編集している
            Edit,
        }

        // 作業中のケーブル（シーンにもアセットにも保存しない。Undo とドメインリロードには耐える）
        public CableData working;
        // 再編集中の保存済みアセットと、そのオブジェクト
        public CableData editingAsset;
        public GameObject editingObject;
        // つなぐ先（指定した端は、位置・向き・回転がこれに従う）。保存するときは階層パスにして CableData に書く
        public Transform startTerminal;
        public Transform endTerminal;
        public string bakeFolder = CableAssetBaker.DEFAULT_FOLDER;
        public string bakeName = CableAssetBaker.DEFAULT_NAME;
        public bool autoGenerate = true;
        // 「種類」の選択。0 はカスタム、1 以上は CablePresets.TYPES の番号 + 1
        // 初めは「電源ケーブル（標準）」。作業用のケーブルを作るときに、この種類を当てる
        public int typeIndex = 1;
        // 読み込んだケーブルの端がつなぐ先とずれていたら true。どちらへ合わせるか決めるまで、その端は自動で合わせない
        public bool holdStart;
        public bool holdEnd;
        public Stage stage;
        // 新規・読み込みのあとに何か変えたら true（やめるときに確かめるため）
        public bool changed;
        // 画面の表示の状態（スクロールの位置と、折りたたみ）。前からウィンドウの状態と一緒に Undo で戻るので、ここに置く
        public Vector2 scroll;
        public bool showPhysics;
        public bool showMesh;
    }
}
#endif
