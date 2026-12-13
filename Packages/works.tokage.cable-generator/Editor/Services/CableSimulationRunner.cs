#if UNITY_EDITOR
using System;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// シミュレーションを EditorApplication.update で少しずつ進める。
    /// 1 回の更新で使う時間を区切るので、エディターが固まらない。
    /// </summary>
    public class CableSimulationRunner
    {
        // 1 回の更新で使う時間 (ms)
        private const long BUDGET_MS = 12;

        public bool IsRunning { get; private set; }
        public CableSimulationSolver Solver { get; private set; }
        // 形が進むたびに呼ぶ
        public event Action Updated;
        // 止まったとき（収束・打ち切り・手動停止）に呼ぶ
        public event Action Finished;

        private readonly Stopwatch stopwatch = new Stopwatch();

        public void Start(CableSimulationSolver solver)
        {
            Stop();
            if (solver == null) return;
            Solver = solver;
            IsRunning = true;
            EditorApplication.update += OnUpdate;
        }

        public void Stop()
        {
            if (!IsRunning) return;
            IsRunning = false;
            EditorApplication.update -= OnUpdate;
            if (Updated != null) Updated();
            if (Finished != null) Finished();
            if (Solver != null) Solver.Dispose();
            Solver = null;
        }

        private void OnUpdate()
        {
            if (!IsRunning || Solver == null) return;
            stopwatch.Restart();
            do
            {
                Solver.Step();
            }
            while (!Solver.Finished && stopwatch.ElapsedMilliseconds < BUDGET_MS);

            if (Solver.Finished) Stop();
            else if (Updated != null) Updated();
        }
    }
}
#endif
