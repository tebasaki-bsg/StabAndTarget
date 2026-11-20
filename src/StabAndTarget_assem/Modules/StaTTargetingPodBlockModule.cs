using System.Xml.Serialization;
using Modding;
using Modding.Modules;
using Modding.Serialization;
using UnityEngine;
using Vector3 = UnityEngine.Vector3;
using StaTSpace.Api;

namespace StaTSpace.Modules
{
    /// <summary>
    /// TargetingPod（照準ポッド）モジュール。持ち主の照準情報に合わせてブロックの向きを変える。
    /// ManualKey・ToggleManualToggle・UseGravityToggle は省略できる（省略時はその機能を使わない）。
    /// </summary>
    [XmlRoot("StaTTargetingPodBlockModule")]
    [Reloadable]
    public class StaTTargetingPodBlockModule : BlockModule
    {
        [XmlElement("MaxDistanceSlider")]
        [RequireToValidate]
        public MSliderReference MaxDistanceSlider;

        [XmlElement("MinDistanceSlider")]
        [RequireToValidate]
        public MSliderReference MinDistanceSlider;

        [XmlElement("BulletSpeedSlider")]
        [RequireToValidate]
        public MSliderReference BulletSpeedSlider;

        [XmlElement("DamperSlider")]
        [RequireToValidate]
        public MSliderReference DamperSlider;

        [XmlElement("ActivateKey")]
        [RequireToValidate]
        public MKeyReference ActivateKey;

        [XmlElement("IsEnemyToggle")]
        [RequireToValidate]
        public MToggleReference IsEnemyToggle;

        [XmlElement("ManualKey")]
        public MKeyReference ManualKey;

        [XmlElement("ToggleManualToggle")]
        public MToggleReference ToggleManualToggle;

        [XmlElement("UseGravityToggle")]
        public MToggleReference UseGravityToggle;
    }

    /// <summary>
    /// ホストで、起動キーを押している間だけ照準する。狙う先の優先順:
    /// 敵フラグ（最寄りの味方 IFF）→ 手動（カメラ）→ ロック無し（カメラ）→ 一次ロック（目標の位置）→ 二次ロック（偏差射撃）。
    /// </summary>
    public class StaTTargetingPodBlockModuleBehaviour : BlockModuleBehaviour<StaTTargetingPodBlockModule>
    {
        private const int EnemySearchInterval = 11;   //敵フラグ時の最寄り探索の間隔 [FixedUpdate 回]
        private const int GravityIterations = 3;
        private static readonly int RayLayerMask = (1 << 0) | (1 << 12) | (1 << 14) | (1 << 25) | (1 << 26);

        internal float maxDistance;
        internal float minDistance;
        internal float bulletSpeed;
        internal float damper;
        internal bool isEnemy;
        internal bool toggleManual;
        internal bool useGravity;

        internal MKey activateKey;
        internal MKey manualKey;

        internal Rigidbody podRigidbody;
        internal ushort ownerPlayerId;

        internal int enemyTargetId = StaTTargeting.NoID;
        internal int enemySearchCount;

        internal bool manualMode;
        internal bool manualWasHeld;

        internal Vector3 targetPosition;

        public override void OnSimulateStart()
        {
            base.OnSimulateStart();

            maxDistance = GetSlider(Module.MaxDistanceSlider).Value;
            minDistance = GetSlider(Module.MinDistanceSlider).Value;
            bulletSpeed = GetSlider(Module.BulletSpeedSlider).Value;
            damper = GetSlider(Module.DamperSlider).Value;
            activateKey = GetKey(Module.ActivateKey);
            isEnemy = GetToggle(Module.IsEnemyToggle).IsActive;

            manualKey = Module.ManualKey != null ? GetKey(Module.ManualKey) : null;
            toggleManual = Module.ToggleManualToggle != null && GetToggle(Module.ToggleManualToggle).IsActive;
            useGravity = Module.UseGravityToggle != null && GetToggle(Module.UseGravityToggle).IsActive;

            podRigidbody = GetComponent<Rigidbody>();
            if (podRigidbody != null)
            {
                podRigidbody.angularDrag = damper;
                podRigidbody.inertiaTensor = new Vector3(10f, 10f, 10f);
            }

            ownerPlayerId = StaTSim.PlayerIdOf(BlockBehaviour);

            enemyTargetId = StaTTargeting.NoID;
            enemySearchCount = 0;
            manualMode = false;
            manualWasHeld = false;
        }

        public override void SimulateFixedUpdateHost()
        {
            base.SimulateFixedUpdateHost();
            if (podRigidbody == null) return;

            UpdateManualMode();

            if (!(activateKey.IsHeld || activateKey.EmulationHeld()))
            {
                return;
            }

            if (!FindTargetPosition(out targetPosition))
            {
                return;
            }

            Vector3 direction = targetPosition - transform.position;
            if (direction.sqrMagnitude < 1e-6f)
            {
                return;
            }

            if (podRigidbody.IsSleeping())
            {
                podRigidbody.WakeUp();
            }
            ApplyAim(direction);
        }

        /// <summary>手動キー。トグル OFF は押している間、ON は押すたびに切り替え。</summary>
        private void UpdateManualMode()
        {
            if (manualKey == null)
            {
                manualMode = false;
                return;
            }
            bool held = manualKey.IsHeld || manualKey.EmulationHeld();
            if (toggleManual)
            {
                if (held && !manualWasHeld) manualMode = !manualMode;
            }
            else
            {
                manualMode = held;
            }
            manualWasHeld = held;
        }

        /// <summary>狙う位置を決める。狙えるものが無ければ false（向きを変えない）。</summary>
        private bool FindTargetPosition(out Vector3 position)
        {
            position = Vector3.zero;

            //敵フラグ: 最寄りの味方 IFF の位置（手動より優先）
            if (isEnemy)
            {
                return FindEnemyModeTarget(out position);
            }

            PlayerTargetingInfo info;
            if (!StaTTargetHost.TryGet(ownerPlayerId, out info))
            {
                return false;   //持ち主の照準情報がまだ届いていない
            }

            Rigidbody aim = info.LockingSomething ? info.CurrentAimRigidbody : null;

            //手動・ロック無し・目標の Rigidbody 無し: カメラの先
            if (manualMode || aim == null || info.LockState == StaTLockState.None)
            {
                position = CameraPoint(info);
                return true;
            }

            //一次ロック: 目標の位置そのまま
            if (info.LockState == StaTLockState.Primary)
            {
                position = aim.transform.position;
                return true;
            }

            //二次ロック: 相対速度と弾速から偏差を加える
            Vector3 relativeVelocity = aim.velocity - podRigidbody.velocity;
            position = PredictPosition(transform.position, aim.transform.position, relativeVelocity, bulletSpeed, useGravity ? Physics.gravity : Vector3.zero);
            return true;
        }

        /// <summary>持ち主のカメラから Ray を飛ばす。(カメラ位置 + 向き × 最小距離) から (最大 − 最小) の長さ。当たらなければ最大距離の点。</summary>
        private Vector3 CameraPoint(PlayerTargetingInfo info)
        {
            Vector3 camPosition, camForward;
            info.GetCamera(out camPosition, out camForward);

            RaycastHit hit;
            if (Physics.Raycast(camPosition + camForward * minDistance, camForward, out hit, maxDistance - minDistance, RayLayerMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
            return camPosition + camForward * maxDistance;
        }

        /// <summary>敵フラグ時: 生存中で敵フラグ OFF の IFF のうち最寄りのもの。一定間隔と、目標を見失ったときに探し直す。</summary>
        private bool FindEnemyModeTarget(out Vector3 position)
        {
            position = Vector3.zero;

            IFFEntry entry;
            bool hasTarget = StaTIFFRegistry.TryGet(enemyTargetId, out entry) && IsEnemyModeTarget(entry);

            enemySearchCount++;
            if (!hasTarget || enemySearchCount >= EnemySearchInterval)
            {
                enemySearchCount = 0;
                enemyTargetId = SearchNearest();
                hasTarget = StaTIFFRegistry.TryGet(enemyTargetId, out entry);
            }
            if (!hasTarget)
            {
                return false;
            }

            position = entry.Rigidbody != null ? entry.Rigidbody.position : entry.Transform.position;
            return true;
        }

        private int SearchNearest()
        {
            Vector3 myPosition = transform.position;
            float bestSqr = float.MaxValue;
            int bestId = StaTTargeting.NoID;

            var entries = StaTIFFRegistry.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                IFFEntry entry = entries[i];
                if (!IsEnemyModeTarget(entry)) continue;
                float sqr = (entry.Transform.position - myPosition).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    bestId = entry.ID;
                }
            }
            return bestId;
        }

        private static bool IsEnemyModeTarget(IFFEntry entry)
        {
            return entry.Block != null && entry.IFF != null && entry.IFF.alive && !entry.IFF.isEnemy;
        }

        /// <summary>目標方向をワールドの向きとして、Rigidbody の回転にそのまま設定する。</summary>
        internal void ApplyAim(Vector3 targetDir)
        {
            podRigidbody.rotation = Quaternion.LookRotation(targetDir);
        }

        /// <summary>
        /// 弾着時の未来位置を予測する。相対速度（敵 − 自分）で迎撃時間を解き、
        /// gravity が 0 でなければ落下分（½gt²）を打ち消す位置へ、迎撃時間を測り直しながら補正する。
        /// 解が無ければ敵の現在位置。
        /// </summary>
        internal static Vector3 PredictPosition(Vector3 myPos, Vector3 enemyPos, Vector3 relativeVelocity, float bulletSpd, Vector3 gravity)
        {
            if (bulletSpd <= 0f) return enemyPos;

            Vector3 toTarget = enemyPos - myPos;

            //二次方程式の係数
            float a = Vector3.Dot(relativeVelocity, relativeVelocity) - bulletSpd * bulletSpd;
            float b = 2f * Vector3.Dot(toTarget, relativeVelocity);
            float c = Vector3.Dot(toTarget, toTarget);

            float t = SolveInterceptTime(a, b, c);
            if (t <= 0f) return enemyPos;

            Vector3 aimPoint = enemyPos + relativeVelocity * t;
            if (gravity.sqrMagnitude > 0f)
            {
                for (int i = 0; i < GravityIterations; i++)
                {
                    aimPoint = enemyPos + relativeVelocity * t - 0.5f * t * t * gravity;
                    t = (aimPoint - myPos).magnitude / bulletSpd;
                }
                aimPoint = enemyPos + relativeVelocity * t - 0.5f * t * t * gravity;
            }
            return aimPoint;
        }

        /// <summary>at^2 + bt + c = 0 の正の最小解。無ければ -1。</summary>
        internal static float SolveInterceptTime(float a, float b, float c)
        {
            if (Mathf.Abs(a) < 0.001f)
            {
                if (Mathf.Abs(b) < 0.001f) return -1f;
                return -c / b;
            }
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return -1f;
            float sqrt = Mathf.Sqrt(discriminant);
            float invDenom = 1f / (2f * a);
            float t1 = (-b + sqrt) * invDenom;
            float t2 = (-b - sqrt) * invDenom;
            float t = Mathf.Min(t1, t2);
            if (t < 0f) t = Mathf.Max(t1, t2);
            return t;
        }
    }
}
