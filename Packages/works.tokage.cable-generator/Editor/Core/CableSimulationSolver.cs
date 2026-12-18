#if UNITY_EDITOR
using System;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルを粒子の列として解くソルバー。
    /// 距離（伸びない）・曲げ・重力・減衰・固定点を扱い、衝突は CableCollisionSolver と CableSelfCollision に任せる。
    /// 曲げだけは全体を連立方程式として一度に解く。粒子を順に動かす方法では硬さが遠くまで伝わらず、
    /// 太く硬いケーブルでも根元で折れてしまうため。
    /// 目的は「落ち着いた形」を得ることなので、速度に上限を付けて安定を優先している。
    /// </summary>
    public class CableSimulationSolver : IDisposable
    {
        public const float FIXED_DT = 1f / 60f;
        // この速さ (m/s) を下回った状態が続いたら止まったとみなす
        private const float SLEEP_SPEED = 0.004f;
        private const int SLEEP_STEPS = 20;
        private const int MIN_STEPS = 30;
        private const int ANNEAL_START = 150;

        public int Count { get; private set; }
        public Vector3[] Pos { get; private set; }
        public Vector3[] Prev { get; private set; }
        public Vector3[] Vel { get; private set; }
        public float[] InvMass { get; private set; }

        public int StepCount { get; private set; }
        public float MaxSpeed { get; private set; }
        public float AverageSpeed { get; private set; }
        public bool Converged { get; private set; }
        public int MaxSteps => settings.maxSteps;
        public bool Finished => Converged || StepCount >= settings.maxSteps;

        private readonly CableSettings settings;
        private readonly float radius;
        private readonly float restLength;
        // 曲げの静止量（前後の粒子の中点からのずれ × 2。曲率 × 粒子間隔の 2 乗にあたる）
        private readonly float[] bendRest;
        private readonly Vector3[] bendTarget;
        // 曲げの連立方程式（5 本の帯だけを持つ対称行列）を分解したもの
        private readonly double[] bandD;
        private readonly double[] bandL1;
        private readonly double[] bandL2;
        // 固定した粒子が右辺に与えるぶん
        private readonly double[][] pinRhs;
        private readonly double[][] solveBuffer;
        private readonly float bendCoef;
        // 同じ連立方程式に入れる「長さを保つ」項の強さ。曲げが強いほど、縮めようとする力に負けないよう強くする。
        // 柔らかいケーブルで強くしすぎると、長さの余りが粒子単位のジグザグになる
        private readonly float stretchCoef;
        // 縮みを戻す強さ（0〜1）。曲げが弱いケーブルで縮みを固く戻すと、長さの余りが粒子単位のジグザグになるので弱める。
        // 曲げが強いケーブルは、曲げがジグザグを抑えるかわりに全体を縮めようとするので、強く戻す
        private readonly float compressionStiffness;
        private readonly Vector3[] stretchTarget;
        private readonly Vector3[] predicted;
        // 向きを取り直して解き直す回数
        private const int GLOBAL_ITERATIONS = 2;
        private readonly int neighborSkip;
        private CableCollisionSolver environment;
        private readonly CableSelfCollision self;
        private readonly CableNeighbors neighbors;
        private readonly float halfWidth;
        private int calmSteps;
        // 面に当たった粒子の「面の向き × めり込み量」
        private readonly Vector3[] contactBuffer;

        /// <param name="positions">今の粒子位置（ここから解き始める）</param>
        /// <param name="pinned">固定する粒子</param>
        /// <param name="restShape">曲げの静止形状（null なら直線）</param>
        /// <param name="neighbors">ほかの保存したケーブル（重なった所から押し出す。null なら相手にしない）</param>
        /// <param name="tether">固定した粒子からの道のりより遠くへ行かせない（留める点のあるケーブル。重さで伸びて、留めた間が設定より垂れるのを防ぐ）</param>
        public CableSimulationSolver(CableSettings settings, Vector3[] positions, bool[] pinned, Vector3[] restShape, bool tether = false, CableNeighbors neighbors = null)
            : this(settings, positions, pinned, restShape, tether, neighbors, null)
        {
        }

        /// <summary>粒子を、目標の位置へばねのように引き寄せる指定（「引き寄せる」の中間点）</summary>
        public struct Pull
        {
            public int particle;
            public Vector3 target;
            // 0〜1。大きいほど強く引く
            public float strength;
        }

        // 引き寄せるばねの強さ（質量あたり。1/s²）。strength 0 でこの値、1 でこの PULL_RANGE 倍。
        // 釣り合う位置のずれは、支える重さ × 重力 ÷ この値。弱いと自重で数十 cm 垂れ、強いとほぼ動かない
        private const float PULL_BASE = 500f;
        private const float PULL_RANGE = 60f;
        // 粒子ごとの、引き寄せの係数（式の対角に足す）と目標。引き寄せる粒子が無ければ null
        private double[] pullCoef;
        private Vector3[] pullTarget;
        // 引き寄せる粒子が当たっている面（向きと、当たった位置）。当たっていなければ向きはゼロ
        private Vector3[] pullBlockNormal;
        private Vector3[] pullBlockPoint;

        /// <param name="pulls">目標の位置へ引き寄せる粒子（null なら無し）。固定した粒子への指定は使わない</param>
        public CableSimulationSolver(CableSettings settings, Vector3[] positions, bool[] pinned, Vector3[] restShape, bool tether, CableNeighbors neighbors, Pull[] pulls)
        {
            if (tether) BuildTethers(positions.Length, pinned);
            this.settings = settings.Clone();
            Count = positions.Length;
            Pos = (Vector3[])positions.Clone();
            Prev = (Vector3[])positions.Clone();
            Vel = new Vector3[Count];
            InvMass = new float[Count];
            for (int i = 0; i < Count; i++) InvMass[i] = pinned != null && i < pinned.Length && pinned[i] ? 0f : 1f;

            radius = settings.Radius;
            restLength = settings.cableLength / Mathf.Max(Count - 1, 1);
            neighborSkip = Mathf.Max(2, Mathf.CeilToInt(2.5f * settings.diameter / restLength));

            bendRest = new float[Count];
            if (restShape != null && restShape.Length == Count && settings.shapeMemory > 0f)
            {
                // きつすぎる曲がりは癖として覚えさせない
                float maxRest = restLength * restLength / settings.MinBendRadius;
                for (int i = 1; i < Count - 1; i++)
                {
                    Vector3 a = restShape[i] - restShape[i - 1];
                    Vector3 b = restShape[i + 1] - restShape[i];
                    // 机の縁から落ちる角のような、高さ方向の折れは癖にしない（硬さに応じて丸まるように）
                    if (Mathf.Abs(a.y) > restLength * 0.5f || Mathf.Abs(b.y) > restLength * 0.5f) continue;
                    bendRest[i] = settings.shapeMemory * Mathf.Min((b - a).magnitude, maxRest);
                }
            }

            // 曲げ: (I + c DtD) x = x* + c Dt r を毎サブステップ解く。D は 2 階差分、r は癖の曲がり。
            // c は粒子間隔の 4 乗で割るので、間隔を変えても同じ硬さになる
            bendTarget = new Vector3[Count];
            float subH = FIXED_DT / Mathf.Clamp(settings.substeps, 1, 32);
            bendCoef = Count >= 3 ? subH * subH * settings.BendResistance / Mathf.Pow(restLength, 4f) : 0f;
            stretchCoef = Mathf.Max(2f, bendCoef * 4f);
            compressionStiffness = Mathf.Clamp(bendCoef * 1.5f, 0.1f, 1f);
            stretchTarget = new Vector3[Count];
            contactBuffer = new Vector3[Count];
            predicted = new Vector3[Count];
            bandD = new double[Count];
            bandL1 = new double[Count];
            bandL2 = new double[Count];
            pinRhs = new[] { new double[Count], new double[Count], new double[Count] };
            solveBuffer = new[] { new double[Count], new double[Count], new double[Count] };
            if (pulls != null)
            {
                foreach (Pull pull in pulls)
                {
                    if (pull.particle < 0 || pull.particle >= Count || InvMass[pull.particle] <= 0f || pull.strength <= 0f) continue;
                    if (pullCoef == null)
                    {
                        pullCoef = new double[Count];
                        pullTarget = new Vector3[Count];
                        pullBlockNormal = new Vector3[Count];
                        pullBlockPoint = new Vector3[Count];
                    }
                    double coef = (double)subH * subH * PULL_BASE * Mathf.Pow(PULL_RANGE, Mathf.Clamp01(pull.strength));
                    // 同じ粒子に 2 つ来たら、強いほうを使う
                    if (coef <= pullCoef[pull.particle]) continue;
                    pullCoef[pull.particle] = coef;
                    pullTarget[pull.particle] = pull.target;
                }
            }
            FactorizeBending();

            environment = new CableCollisionSolver(settings);
            self = settings.selfCollision ? new CableSelfCollision() : null;
            this.neighbors = settings.selfCollision ? neighbors : null;
            halfWidth = CableFollow.HalfWidth(settings);
        }

        public void Dispose()
        {
            if (environment != null) environment.Dispose();
            environment = null;
        }

        public float CurrentLength => CableMath.PolylineLength(Pos, Count);

        /// <summary>1 ステップ（1/60 秒）進める</summary>
        public void Step()
        {
            int substeps = Mathf.Clamp(settings.substeps, 1, 32);
            float h = FIXED_DT / substeps;
            // 1 サブステップで半径より大きく動かさない（薄い面のすり抜け防止）
            float maxSpeed = Mathf.Max(0.9f * radius / h, 0.3f);
            // 長引いたら減衰を少しずつ強めて、山になった形でも確実に静める
            float anneal = 1f + Mathf.Max(0, StepCount - ANNEAL_START) / (float)ANNEAL_START;
            float damp = Mathf.Exp(-Mathf.Lerp(0.5f, 25f, settings.damping) * anneal * h);
            float gravityStep = settings.gravity * h;

            if (environment != null && environment.Active)
            {
                float reach = radius + restLength * 0.5f + Mathf.Max(0.02f, MaxSpeed * FIXED_DT * 1.5f);
                environment.RefreshCache(Pos, Count, reach);
            }

            for (int sub = 0; sub < substeps; sub++)
            {
                for (int i = 0; i < Count; i++)
                {
                    Prev[i] = Pos[i];
                    if (InvMass[i] <= 0f)
                    {
                        Vel[i] = Vector3.zero;
                        continue;
                    }
                    Vector3 v = Vel[i];
                    v.y -= gravityStep;
                    v *= damp;
                    float speed = v.magnitude;
                    if (speed > maxSpeed) v *= maxSpeed / speed;
                    Vel[i] = v;
                    Pos[i] += v * h;
                }

                SolveDistance(true);
                SolveDistance(false);
                SolveTethers();
                if (self != null) self.Solve(Pos, Prev, InvMass, Count, radius, neighborSkip, settings.friction);
                if (neighbors != null) neighbors.Solve(Pos, Prev, InvMass, Count, radius, halfWidth, restLength, settings.friction);
                // 曲げは衝突のあとに解く。先に解くと、面に当たっている粒子だけが曲げで沈んでから押し戻されるので、
                // 机の縁などで 1 点だけ折れる。あとに解けば形はなめらかで、面へのめり込みは目に見えない量で済む。
                // 曲げで動いたぶんにも、あとから面との摩擦をかける
                bool collided = environment != null &&
                    environment.Solve(Pos, Prev, InvMass, Count, radius, settings.friction, contactBuffer) > 0;
                SolveBending();
                SolveTethers();
                if (collided)
                {
                    ApplyContactFriction();
                    SolveTethers();
                }

                float invH = 1f / h;
                for (int i = 0; i < Count; i++)
                {
                    if (InvMass[i] <= 0f) continue;
                    Vel[i] = (Pos[i] - Prev[i]) * invH;
                }
            }

            float max = 0f;
            float sum = 0f;
            for (int i = 0; i < Count; i++)
            {
                float sq = Vel[i].sqrMagnitude;
                if (float.IsNaN(sq))
                {
                    // 万一発散したら、その粒子を前の位置へ戻して止める
                    Pos[i] = Prev[i];
                    Vel[i] = Vector3.zero;
                    continue;
                }
                if (sq > max) max = sq;
                sum += Mathf.Sqrt(sq);
            }
            MaxSpeed = Mathf.Sqrt(max);
            AverageSpeed = sum / Mathf.Max(Count, 1);
            StepCount++;

            // どこか 1 点だけが揺れ続けていても、全体がほぼ止まっていれば落ち着いたとみなす
            bool calm = MaxSpeed < SLEEP_SPEED || (StepCount > ANNEAL_START && AverageSpeed < SLEEP_SPEED * 0.15f);
            calmSteps = calm ? calmSteps + 1 : 0;
            if (StepCount >= MIN_STEPS && calmSteps >= SLEEP_STEPS) Converged = true;
        }

        // 粒子ごとの、手前と先の、いちばん近い固定した粒子（無ければ -1）。tether のときだけ作る
        private int[] tetherBack;
        private int[] tetherFront;

        private void BuildTethers(int count, bool[] pinned)
        {
            tetherBack = new int[count];
            tetherFront = new int[count];
            int last = -1;
            for (int i = 0; i < count; i++)
            {
                if (pinned != null && i < pinned.Length && pinned[i]) last = i;
                tetherBack[i] = last;
            }
            last = -1;
            for (int i = count - 1; i >= 0; i--)
            {
                if (pinned != null && i < pinned.Length && pinned[i]) last = i;
                tetherFront[i] = last;
            }
        }

        /// <summary>
        /// 固定した粒子から、ケーブルに沿った道のりより遠くへ行った粒子を引き戻す。
        /// 隣どうしの間隔を戻すだけでは、吊られた区間が重さで 1〜2 % 伸びたまま落ち着く
        /// </summary>
        private void SolveTethers()
        {
            if (tetherBack == null) return;
            for (int i = 0; i < Count; i++)
            {
                if (InvMass[i] <= 0f) continue;
                // 前と後ろの両方から引くと、片方を合わせたときにもう片方から外れる。何度か繰り返して両方に収める
                for (int it = 0; it < TETHER_ITERATIONS; it++)
                {
                    bool moved = PullTo(i, tetherBack[i]);
                    moved |= PullTo(i, tetherFront[i]);
                    if (!moved) break;
                }
            }
        }

        private const int TETHER_ITERATIONS = 6;

        private bool PullTo(int i, int pin)
        {
            if (pin < 0) return false;
            float limit = Mathf.Abs(i - pin) * restLength;
            Vector3 d = Pos[i] - Pos[pin];
            float sq = d.sqrMagnitude;
            if (sq <= limit * limit) return false;
            Pos[i] = Pos[pin] + d * (limit / Mathf.Sqrt(sq));
            return true;
        }

        /// <summary>隣り合う粒子の間隔を静止長に戻す</summary>
        private void SolveDistance(bool forward)
        {
            int n = Count - 1;
            for (int k = 0; k < n; k++)
            {
                int i = forward ? k : n - 1 - k;
                float w0 = InvMass[i];
                float w1 = InvMass[i + 1];
                float w = w0 + w1;
                if (w <= 0f) continue;
                Vector3 d = Pos[i + 1] - Pos[i];
                float len = d.magnitude;
                if (len < 1e-9f) continue;
                float c = len - restLength;
                // 伸びは許さない。縮みは、曲げが弱いケーブルではゆるく戻す
                if (c < 0f) c *= compressionStiffness;
                Vector3 corr = d * (c / (len * w));
                Pos[i] += corr * w0;
                Pos[i + 1] -= corr * w1;
            }
        }

        /// <summary>曲げで動いたぶんに、面との摩擦をかける</summary>
        private void ApplyContactFriction()
        {
            float friction = settings.friction;
            if (friction <= 0f || Count < 3 || bendCoef <= 0f) return;
            for (int i = 0; i < Count; i++)
            {
                if (InvMass[i] <= 0f) continue;
                float depth = contactBuffer[i].magnitude;
                if (depth <= 0f) continue;
                // predicted は曲げを解く直前の位置
                Pos[i] = CableCollisionSolver.ApplyFriction(Pos[i], predicted[i], contactBuffer[i] / depth, depth, friction);
            }
        }

        /// <summary>
        /// 引き寄せる先。面に当たっている粒子は、面の中へは引かない（面に沿う向きにだけ引く）。
        /// 曲げは衝突のあとに解くので、そのまま引くと、机や床の中の点へ引いたときにめり込んだまま落ち着く。
        /// 当たった面は覚えておき、粒子が面から離れるまで使う（当たりは毎回は記録されないので、1 回おきにめり込むのを防ぐ）
        /// </summary>
        private Vector3 PullTargetOutsideSurface(int i, Vector3 position)
        {
            Vector3 target = pullTarget[i];
            float depth = contactBuffer[i].magnitude;
            if (depth > 0f)
            {
                pullBlockNormal[i] = contactBuffer[i] / depth;
                pullBlockPoint[i] = position;
            }
            Vector3 normal = pullBlockNormal[i];
            if (normal == Vector3.zero) return target;
            if (Vector3.Dot(position - pullBlockPoint[i], normal) > radius * 0.5f)
            {
                pullBlockNormal[i] = Vector3.zero;
                return target;
            }
            float into = Vector3.Dot(target - position, normal);
            return into < 0f ? target - normal * into : target;
        }

        /// <summary>行列 I + c DtD + k GtG（曲げと長さ）を作り、固定した粒子を外してから LDLt 分解する</summary>
        private void FactorizeBending()
        {
            int n = Count;
            var a0 = new double[n];
            var a1 = new double[n];
            var a2 = new double[n];
            for (int i = 0; i < n; i++) a0[i] = 1.0;
            double c = bendCoef;
            for (int i = 1; i < n - 1; i++)
            {
                a0[i - 1] += c;
                a0[i] += 4.0 * c;
                a0[i + 1] += c;
                a1[i - 1] -= 2.0 * c;
                a1[i] -= 2.0 * c;
                a2[i - 1] += c;
            }
            double k = stretchCoef;
            for (int i = 0; i < n - 1; i++)
            {
                a0[i] += k;
                a0[i + 1] += k;
                a1[i] -= k;
            }
            // 引き寄せる粒子：目標の位置とのばねを足す（対角に係数、右辺に係数 × 目標）
            if (pullCoef != null)
            {
                for (int i = 0; i < n; i++) a0[i] += pullCoef[i];
            }
            // 固定した粒子は動かさない: 行と列を外し、ほかの粒子への影響は右辺へ移す
            for (int i = 0; i < n; i++)
            {
                if (InvMass[i] > 0f) continue;
                Vector3 p = Pos[i];
                if (i >= 1) { AddPin(i - 1, a1[i - 1], p); a1[i - 1] = 0.0; }
                if (i >= 2) { AddPin(i - 2, a2[i - 2], p); a2[i - 2] = 0.0; }
                if (i + 1 < n) { AddPin(i + 1, a1[i], p); a1[i] = 0.0; }
                if (i + 2 < n) { AddPin(i + 2, a2[i], p); a2[i] = 0.0; }
                a0[i] = 1.0;
            }
            for (int i = 0; i < n; i++)
            {
                double d = a0[i];
                if (i >= 1) d -= bandL1[i - 1] * bandL1[i - 1] * bandD[i - 1];
                if (i >= 2) d -= bandL2[i - 2] * bandL2[i - 2] * bandD[i - 2];
                bandD[i] = d;
                double l1 = a1[i];
                if (i >= 1) l1 -= bandL1[i - 1] * bandL2[i - 1] * bandD[i - 1];
                bandL1[i] = l1 / d;
                bandL2[i] = a2[i] / d;
            }
        }

        private void AddPin(int row, double coefficient, Vector3 pinnedPosition)
        {
            if (InvMass[row] <= 0f) return;
            pinRhs[0][row] -= coefficient * pinnedPosition.x;
            pinRhs[1][row] -= coefficient * pinnedPosition.y;
            pinRhs[2][row] -= coefficient * pinnedPosition.z;
        }

        /// <summary>
        /// 曲げと長さを全体で一度に解く。
        /// 曲げは、曲がりを癖の大きさへ近づける（曲がる向きは今のまま、大きさだけを比べる）。
        /// 長さは、隣どうしの向きは今のまま、間隔を静止長へ近づける。残った伸び縮みは SolveDistance が取る。
        /// </summary>
        private void SolveBending()
        {
            int n = Count;
            if (n < 3 || bendCoef <= 0f) return;
            System.Array.Copy(Pos, predicted, n);
            double[] bx = solveBuffer[0];
            double[] by = solveBuffer[1];
            double[] bz = solveBuffer[2];
            for (int iteration = 0; iteration < GLOBAL_ITERATIONS; iteration++)
            {
                for (int i = 1; i < n - 1; i++)
                {
                    Vector3 bend = Pos[i - 1] - 2f * Pos[i] + Pos[i + 1];
                    float len = bend.magnitude;
                    bendTarget[i] = bendRest[i] > 0f && len > 1e-9f ? bend * (bendRest[i] / len) : Vector3.zero;
                }
                for (int i = 0; i < n - 1; i++)
                {
                    Vector3 d = Pos[i + 1] - Pos[i];
                    float len = d.magnitude;
                    float target = len < restLength ? Mathf.Lerp(len, restLength, compressionStiffness) : restLength;
                    stretchTarget[i] = len > 1e-9f ? d * (target / len) : d;
                }
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = predicted[i];
                    if (InvMass[i] > 0f)
                    {
                        Vector3 t = -2f * bendTarget[i];
                        if (i >= 1) t += bendTarget[i - 1];
                        if (i + 1 < n) t += bendTarget[i + 1];
                        Vector3 u = i >= 1 ? stretchTarget[i - 1] : Vector3.zero;
                        if (i + 1 < n) u -= stretchTarget[i];
                        bx[i] = p.x + (double)bendCoef * t.x + (double)stretchCoef * u.x + pinRhs[0][i];
                        by[i] = p.y + (double)bendCoef * t.y + (double)stretchCoef * u.y + pinRhs[1][i];
                        bz[i] = p.z + (double)bendCoef * t.z + (double)stretchCoef * u.z + pinRhs[2][i];
                        if (pullCoef != null && pullCoef[i] > 0.0)
                        {
                            Vector3 target = PullTargetOutsideSurface(i, p);
                            bx[i] += pullCoef[i] * target.x;
                            by[i] += pullCoef[i] * target.y;
                            bz[i] += pullCoef[i] * target.z;
                        }
                    }
                    else
                    {
                        bx[i] = p.x;
                        by[i] = p.y;
                        bz[i] = p.z;
                    }
                }
                SolveBand(bx);
                SolveBand(by);
                SolveBand(bz);
                for (int i = 0; i < n; i++)
                {
                    if (InvMass[i] <= 0f) continue;
                    Pos[i] = new Vector3((float)bx[i], (float)by[i], (float)bz[i]);
                }
            }
        }

        private void SolveBand(double[] b)
        {
            int n = Count;
            for (int i = 0; i < n; i++)
            {
                if (i >= 1) b[i] -= bandL1[i - 1] * b[i - 1];
                if (i >= 2) b[i] -= bandL2[i - 2] * b[i - 2];
            }
            for (int i = 0; i < n; i++) b[i] /= bandD[i];
            for (int i = n - 1; i >= 0; i--)
            {
                if (i + 1 < n) b[i] -= bandL1[i] * b[i + 1];
                if (i + 2 < n) b[i] -= bandL2[i] * b[i + 2];
            }
        }
    }
}
#endif
