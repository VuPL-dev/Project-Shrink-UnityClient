using System.Collections.Generic;
using UnityEngine;
using ProjectShrink.AI;

namespace ProjectShrink.Security
{
    /// <summary>
    /// Robot Chuồn Chuồn An Ninh (Dragonfly Security Drone - Phòng 4):
    /// - Sử dụng mô hình 3D Dragon_Flycore_robot_dragonfly.glb kèm hệ thống Animation gốc:
    ///   + 00_Idle_Perched_Wings_Folded_Scanning (Lơ lửng quét tại điểm tuần tra)
    ///   + 01_Cruise_90pct_Speed (Đập cánh bay tuần tra / truy đuổi)
    ///   + 04_Vertical_Boost_Legs_Down (Dựng thân khóa mục tiêu bắn Laser)
    ///   + 02_Wing_Fold_Tail_Jet_Dash (Gập cánh phóng phản lực đuôi đâm xuyên)
    /// - Hiển thị trực quan Nón Tầm Nhìn (Vision Cone) dưới mặt sàn có cắt theo vật cản (Tủ/Kệ sắt).
    /// - Khi phát hiện Player, sử dụng 2 đòn tấn công hợp lý theo cấu tạo Chuồn Chuồn Máy:
    ///   1. [Khóa Quang Học & Bắn Tia Laser Nhiệt]: Chiếu tia ngắm đỏ (0.85s) rồi bắn tia Laser năng lượng cao.
    ///   2. [Gập Cánh Phóng Phản Lực (Jet-Dash Dive)]: Gập 4 cánh, kích hoạt động cơ phản lực đuôi lao vút qua vị trí Player,
    ///      sau đó hạ thấp độ cao để tản nhiệt (Cooldown 1.25s) tạo cơ hội cho Player áp sát đánh trả.
    /// </summary>
    public class SecurityDroneAI : MonoBehaviour
    {
        public static readonly List<SecurityDroneAI> ActiveDrones = new List<SecurityDroneAI>();

        public enum DroneState
        {
            Patrol,
            Alert,
            Aiming,
            JetDashWindup,
            JetDashing,
            Cooldown,
            Destroyed
        }

        [Header("1. Thông Tin & Máu")]
        public string droneName = "Robot Chuồn Chuồn (Dragonfly)";
        public float maxHealth = 60f;
        public float currentHealth = 60f;
        public GameObject dropItemPrefab;

        [Header("2. Bay & Tuần Tra")]
        public float patrolSpeed = 0.24f;
        public float chaseSpeed = 0.36f;
        public float turnSpeed = 8f;
        public float hoverBobAmplitude = 0.010f;
        public float hoverBobSpeed = 3.5f;
        public Vector3 territoryCenter;
        public float territoryRadius = 0.38f;
        public Transform[] waypoints;

        [Header("3. Tầm Nhìn Nhất Định (Vision Cone) & Thính Giác")]
        public float viewRadius = 0.36f;
        [Range(20f, 160f)]
        public float viewAngle = 44f;
        public float hearingRadius = 0.65f;
        public LayerMask obstacleMask = ~0;
        public bool showVisionCone = true;

        [Header("4. Chiến Đấu: Tia Laser & Phóng Phản Lực (Jet-Dash)")]
        public float attackRange = 0.46f;
        public float preferredCombatDist = 0.24f;
        public float aimDuration = 0.85f;
        public float fireDisplayDuration = 0.24f;
        public float attackCooldown = 1.25f;
        public float laserDamage = 16f;
        public float jetDashWindupDuration = 0.65f;
        public float jetDashSpeed = 1.45f;
        public float jetDashDamage = 22f;

        [Header("5. Tham Chiếu Visual & Animation")]
        public Transform rotorLeft;
        public Transform rotorRight;
        public Transform muzzleTransform;
        public Light scannerLight;
        public Renderer eyeRenderer;
        public LineRenderer laserLine;
        public LineRenderer visionConeLine;
        public Animation legacyAnimation;

        [Header("6. Trạng Thái (Read Only)")]
        [SerializeField] private DroneState currentState = DroneState.Patrol;

        private float baseHoverY;
        private int waypointIndex = 0;
        private float patrolPauseTimer = 0f;
        private Vector3 alertTargetPos;
        private float alertTimer = 0f;
        private float aimTimer = 0f;
        private float fireShowTimer = 0f;
        private float cooldownTimer = 0f;
        private float dashWindupTimer = 0f;
        private Vector3 lockedTargetPoint;
        private Vector3 dashStartPos;
        private Vector3 dashEndPos;
        private bool dashHasDealtDamage = false;
        private int attackCounter = 0;
        private string currentAnimClip = "";
        private float displayedHpRatio = 1f;
        private Camera mainCamera;

        private static GUIStyle s_hpLabelStyle;
        private readonly Vector3[] autoPatrolPoints = new Vector3[4];
        private const int VisionArcSegments = 18;

        public bool IsAlive => currentState != DroneState.Destroyed && currentHealth > 0f;

        void Awake()
        {
            if (!ActiveDrones.Contains(this)) ActiveDrones.Add(this);
            currentHealth = maxHealth;
            displayedHpRatio = 1f;
            baseHoverY = transform.position.y;
            if (territoryCenter == Vector3.zero) territoryCenter = transform.position;
            BuildAutoPatrolPoints();
            SetupLaserLine();
            SetupVisionConeLine();
            SetupAnimations();
        }

        void OnDestroy()
        {
            ActiveDrones.Remove(this);
        }

        void OnEnable()
        {
            if (!ActiveDrones.Contains(this)) ActiveDrones.Add(this);
            SoundEmitter.OnSoundEmitted += HandleSoundHeard;
        }

        void OnDisable()
        {
            ActiveDrones.Remove(this);
            SoundEmitter.OnSoundEmitted -= HandleSoundHeard;
        }

        void Start()
        {
            mainCamera = Camera.main;
            if (SecurityAlarmSystem.Instance != null)
                SecurityAlarmSystem.Instance.RegisterDrone(this);

            ApplyServerConfig();
            ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureDroneColored(this);
            UpdateVisualState(new Color(1f, 0.12f, 0.12f));
            PlayDragonflyAnimation("01_Cruise_90pct_Speed");
        }

        private bool hasServerDropConfig = false;
        private string serverDropItemId = "";
        private float serverDropRate = 1f;

        public void ApplyServerConfig()
        {
            if (InventoryManager.ServerEnemyCache == null) return;
            foreach (var kvp in InventoryManager.ServerEnemyCache)
            {
                var cfg = kvp.Value;
                if (cfg == null || string.IsNullOrEmpty(cfg.enemyId)) continue;
                string low = cfg.enemyId.ToLowerInvariant().Trim();
                if (low == "securitydrone" || low.Contains("dragonfly") || low == "drone")
                {
                    hasServerDropConfig = true;
                    serverDropItemId = (cfg.dropItemId ?? "").Trim();
                    serverDropRate = cfg.dropRate;
                    if (cfg.hp > 0f)
                    {
                        bool undamaged = Mathf.Abs(currentHealth - maxHealth) < 0.5f;
                        maxHealth = cfg.hp;
                        currentHealth = undamaged ? maxHealth : Mathf.Clamp(currentHealth, 0f, maxHealth);
                    }
                    if (cfg.damage > 0f)
                    {
                        laserDamage = cfg.damage;
                        jetDashDamage = cfg.damage * 1.35f;
                    }
                    if (cfg.speed > 0f)
                    {
                        chaseSpeed = cfg.speed;
                        patrolSpeed = cfg.speed * 0.67f;
                    }
                    if (cfg.attackRange > 0f) attackRange = cfg.attackRange;
                    if (cfg.detectionRange > 0f) viewRadius = cfg.detectionRange;
                    break;
                }
            }
        }

        void SetupAnimations()
        {
            if (legacyAnimation == null)
                legacyAnimation = GetComponentInChildren<Animation>(true);

            if (legacyAnimation != null)
            {
                legacyAnimation.playAutomatically = true;
                legacyAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
                foreach (AnimationState state in legacyAnimation)
                {
                    if (state != null)
                    {
                        state.wrapMode = WrapMode.Loop;
                    }
                }
            }
        }

        void PlayDragonflyAnimation(string preferredClipSubstring)
        {
            if (legacyAnimation == null || currentAnimClip == preferredClipSubstring) return;

            foreach (AnimationState state in legacyAnimation)
            {
                if (state != null && state.name.Contains(preferredClipSubstring))
                {
                    currentAnimClip = preferredClipSubstring;
                    state.wrapMode = WrapMode.Loop;
                    legacyAnimation.CrossFade(state.name, 0.18f);
                    return;
                }
            }
        }

        void BuildAutoPatrolPoints()
        {
            float rx = Mathf.Clamp(territoryRadius * 0.72f, 0.14f, 0.28f);
            float rz = Mathf.Max(0.22f, territoryRadius);
            autoPatrolPoints[0] = territoryCenter + new Vector3(-rx, 0f, -rz);
            autoPatrolPoints[1] = territoryCenter + new Vector3(rx, 0f, -rz * 0.35f);
            autoPatrolPoints[2] = territoryCenter + new Vector3(rx, 0f, rz);
            autoPatrolPoints[3] = territoryCenter + new Vector3(-rx, 0f, rz * 0.35f);
        }

        void SetupLaserLine()
        {
            if (laserLine == null) laserLine = GetComponent<LineRenderer>();
            if (laserLine == null) laserLine = gameObject.AddComponent<LineRenderer>();

            laserLine.positionCount = 2;
            laserLine.useWorldSpace = true;
            laserLine.enabled = false;
            laserLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laserLine.receiveShadows = false;

            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            if (s != null)
            {
                Material m = new Material(s);
                m.color = Color.red;
                laserLine.material = m;
            }
        }

        void SetupVisionConeLine()
        {
            if (visionConeLine == null)
            {
                Transform existing = transform.Find("VisionConeVisualizer");
                GameObject vcObj = existing != null ? existing.gameObject : new GameObject("VisionConeVisualizer");
                vcObj.transform.SetParent(transform, false);
                vcObj.transform.localPosition = Vector3.zero;
                visionConeLine = vcObj.GetComponent<LineRenderer>();
                if (visionConeLine == null) visionConeLine = vcObj.AddComponent<LineRenderer>();
            }

            visionConeLine.useWorldSpace = true;
            visionConeLine.loop = true;
            visionConeLine.positionCount = VisionArcSegments + 2;
            visionConeLine.startWidth = 0.0045f;
            visionConeLine.endWidth = 0.0045f;
            visionConeLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visionConeLine.receiveShadows = false;

            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            if (s != null)
            {
                Material m = new Material(s);
                m.color = new Color(1f, 0.12f, 0.12f, 0.75f);
                visionConeLine.material = m;
            }
            Color redCone = new Color(1f, 0.10f, 0.10f, 0.75f);
            visionConeLine.startColor = redCone;
            visionConeLine.endColor = redCone;
        }

        void UpdateVisionConeVisual()
        {
            if (visionConeLine == null) return;
            if (!showVisionCone || !IsAlive)
            {
                visionConeLine.enabled = false;
                return;
            }

            visionConeLine.enabled = true;
            float groundY = 0.049f;
            if (PlayerController.Instance != null)
                groundY = PlayerController.Instance.groundY + 0.003f;

            Vector3 originGround = new Vector3(transform.position.x, groundY, transform.position.z);
            Vector3 eyePos = muzzleTransform != null ? muzzleTransform.position : transform.position;
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            visionConeLine.positionCount = VisionArcSegments + 2;
            visionConeLine.SetPosition(0, originGround);

            float halfAngle = viewAngle * 0.5f;
            for (int i = 0; i <= VisionArcSegments; i++)
            {
                float t = (float)i / VisionArcSegments;
                float ang = Mathf.Lerp(-halfAngle, halfAngle, t);
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * flatForward;
                float reach = viewRadius;

                // Cắt nón tầm nhìn nếu vướng Tường hoặc Kệ Sắt / Tủ
                Vector3 rayStart = new Vector3(eyePos.x, groundY + 0.04f, eyePos.z);
                if (Physics.Raycast(rayStart, dir, out RaycastHit hit, viewRadius, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider != null && hit.collider.transform.root != transform.root && !hit.collider.CompareTag("Player"))
                    {
                        reach = hit.distance;
                    }
                }

                visionConeLine.SetPosition(i + 1, originGround + dir * reach);
            }
        }

        void HandleSoundHeard(Vector3 origin, float radius, GameObject source)
        {
            if (!IsAlive) return;
            if (source == gameObject) return;
            if (currentState == DroneState.Aiming || currentState == DroneState.JetDashWindup || currentState == DroneState.JetDashing)
                return;

            float dist = Vector3.Distance(transform.position, origin);
            if (dist <= hearingRadius + radius * 0.35f)
            {
                NotifySecurityAlert(origin);
            }
        }

        public void NotifySecurityAlert(Vector3 targetPos)
        {
            if (!IsAlive) return;
            alertTargetPos = targetPos;
            alertTimer = 4.0f;

            if (currentState == DroneState.Patrol)
            {
                currentState = DroneState.Alert;
                UpdateVisualState(new Color(1f, 0.58f, 0.12f));
                PlayDragonflyAnimation("01_Cruise_90pct_Speed");
            }
        }

        void Update()
        {
            if (currentState == DroneState.Destroyed) return;

            if (mainCamera == null) mainCamera = Camera.main;

            // Thanh máu mượt
            float targetRatio = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
            displayedHpRatio = Mathf.Lerp(displayedHpRatio, targetRatio, 10f * Time.deltaTime);

            // Chuyển động lơ lửng của Chuồn Chuồn Máy
            AnimateHoverAndRotors();

            // Cập nhật nón tầm nhìn dưới mặt sàn
            UpdateVisionConeVisual();

            // Đang hiện tia bắn sau khi khai hỏa
            if (fireShowTimer > 0f)
            {
                fireShowTimer -= Time.deltaTime;
                if (fireShowTimer <= 0f && laserLine != null && currentState != DroneState.Aiming && currentState != DroneState.JetDashWindup)
                {
                    laserLine.enabled = false;
                }
            }

            if (PlayerHealth.IsPlayerDownOrGameOver) return;

            PlayerController pc = PlayerController.Instance;
            bool canSeePlayer = CanSeePlayer(pc);

            switch (currentState)
            {
                case DroneState.Patrol:
                    TickPatrol(canSeePlayer);
                    break;
                case DroneState.Alert:
                    TickAlert(canSeePlayer, pc);
                    break;
                case DroneState.Aiming:
                    TickAiming(canSeePlayer, pc);
                    break;
                case DroneState.JetDashWindup:
                    TickJetDashWindup(pc);
                    break;
                case DroneState.JetDashing:
                    TickJetDashing(pc);
                    break;
                case DroneState.Cooldown:
                    TickCooldown(canSeePlayer, pc);
                    break;
            }
        }

        void AnimateHoverAndRotors()
        {
            if (currentState == DroneState.JetDashing) return;

            Vector3 p = transform.position;
            // Khi đang Cooldown (tản nhiệt sau cú Jet-Dash), Chuồn Chuồn hạ thấp độ cao giúp Player dễ đánh trúng hơn
            float targetHeightOffset = (currentState == DroneState.Cooldown) ? -0.045f : 0f;
            float desiredY = baseHoverY + targetHeightOffset + Mathf.Sin(Time.time * hoverBobSpeed) * hoverBobAmplitude;
            p.y = Mathf.Lerp(p.y, desiredY, 8f * Time.deltaTime);
            transform.position = p;

            float spin = 1100f * Time.deltaTime;
            if (rotorLeft != null) rotorLeft.Rotate(Vector3.up, spin, Space.Self);
            if (rotorRight != null) rotorRight.Rotate(Vector3.up, -spin, Space.Self);
        }

        void TickPatrol(bool canSeePlayer)
        {
            if (canSeePlayer)
            {
                if (SecurityAlarmSystem.Instance != null && PlayerController.Instance != null)
                {
                    SecurityAlarmSystem.Instance.TriggerAlarm(PlayerController.Instance.transform.position, droneName);
                }
                BeginCombatAttack();
                return;
            }

            if (patrolPauseTimer > 0f)
            {
                patrolPauseTimer -= Time.deltaTime;
                PlayDragonflyAnimation("00_Idle_Perched_Wings_Folded_Scanning");
                // Quét nhẹ đầu qua lại khi dừng tại điểm tuần tra
                transform.Rotate(0f, Mathf.Sin(Time.time * 3.2f) * 28f * Time.deltaTime, 0f, Space.World);
                return;
            }

            PlayDragonflyAnimation("01_Cruise_90pct_Speed");

            Vector3 target = (waypoints != null && waypoints.Length > 0 && waypoints[waypointIndex] != null)
                ? waypoints[waypointIndex].position
                : autoPatrolPoints[waypointIndex % autoPatrolPoints.Length];

            MoveHorizontalToward(target, patrolSpeed);

            Vector3 flatDiff = target - transform.position;
            flatDiff.y = 0f;
            if (flatDiff.sqrMagnitude <= 0.012f)
            {
                int count = (waypoints != null && waypoints.Length > 0) ? waypoints.Length : autoPatrolPoints.Length;
                waypointIndex = (waypointIndex + 1) % count;
                patrolPauseTimer = 0.65f;
            }
        }

        void TickAlert(bool canSeePlayer, PlayerController pc)
        {
            if (canSeePlayer)
            {
                BeginCombatAttack();
                return;
            }

            PlayDragonflyAnimation("01_Cruise_90pct_Speed");
            MoveHorizontalToward(alertTargetPos, chaseSpeed);
            alertTimer -= Time.deltaTime;

            if (alertTimer <= 0f)
            {
                currentState = DroneState.Patrol;
                UpdateVisualState(new Color(1f, 0.12f, 0.12f));
            }
        }

        /// <summary>
        /// Lựa chọn đòn tấn công hợp lý cho Robot Chuồn Chuồn khi phát hiện Player:
        /// - Đòn 1: Khóa mục tiêu & Bắn tia Laser cắt nhiệt từ mắt Gimbal (Aiming).
        /// - Đòn 2: Gập cánh phóng phản lực đuôi đâm xuyên qua vị trí Player (JetDashWindup -> JetDashing).
        /// </summary>
        void BeginCombatAttack()
        {
            attackCounter++;
            if (attackCounter % 2 == 0)
            {
                EnterJetDashWindup();
            }
            else
            {
                EnterAimingState();
            }
        }

        void EnterAimingState()
        {
            currentState = DroneState.Aiming;
            aimTimer = aimDuration;
            UpdateVisualState(new Color(1f, 0.15f, 0.15f));
            PlayDragonflyAnimation("04_Vertical_Boost_Legs_Down");
        }

        void EnterJetDashWindup()
        {
            currentState = DroneState.JetDashWindup;
            dashWindupTimer = jetDashWindupDuration;
            dashHasDealtDamage = false;
            UpdateVisualState(new Color(1f, 0.25f, 0.08f));
            PlayDragonflyAnimation("02_Wing_Fold_Tail_Jet_Dash");

            if (PlayerController.Instance != null)
            {
                Vector3 pPos = PlayerController.Instance.transform.position;
                Vector3 flatDir = pPos - transform.position;
                flatDir.y = 0f;
                if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
                flatDir.Normalize();

                dashStartPos = new Vector3(transform.position.x, baseHoverY - 0.055f, transform.position.z);
                float dashDist = Mathf.Clamp(Vector3.Distance(transform.position, pPos) + 0.18f, 0.28f, 0.72f);
                dashEndPos = new Vector3(
                    Mathf.Clamp(dashStartPos.x + flatDir.x * dashDist, -0.38f, 0.38f),
                    baseHoverY - 0.055f,
                    Mathf.Clamp(dashStartPos.z + flatDir.z * dashDist, -0.35f, 3.10f)
                );
            }
        }

        void TickJetDashWindup(PlayerController pc)
        {
            if (pc == null)
            {
                laserLine.enabled = false;
                currentState = DroneState.Patrol;
                return;
            }

            if (dashWindupTimer > 0.18f)
            {
                Vector3 pPos = pc.transform.position;
                RotateToward(pPos);
                Vector3 flatDir = pPos - transform.position;
                flatDir.y = 0f;
                if (flatDir.sqrMagnitude > 0.001f) flatDir.Normalize();
                float dashDist = Mathf.Clamp(Vector3.Distance(transform.position, pPos) + 0.16f, 0.28f, 0.72f);
                dashStartPos = new Vector3(transform.position.x, baseHoverY - 0.055f, transform.position.z);
                dashEndPos = new Vector3(
                    Mathf.Clamp(dashStartPos.x + flatDir.x * dashDist, -0.38f, 0.38f),
                    baseHoverY - 0.055f,
                    Mathf.Clamp(dashStartPos.z + flatDir.z * dashDist, -0.35f, 3.10f)
                );
            }

            // Hiển thị vệt đường lao phản lực cảnh báo màu cam-đỏ
            laserLine.enabled = true;
            bool flash = Mathf.Repeat(Time.time * 18f, 1f) > 0.3f;
            laserLine.startWidth = 0.010f;
            laserLine.endWidth = 0.003f;
            Color c = flash ? new Color(1f, 0.45f, 0.1f, 0.9f) : new Color(1f, 0.15f, 0.1f, 0.35f);
            laserLine.startColor = c;
            laserLine.endColor = c;
            Vector3 muzzle = muzzleTransform != null ? muzzleTransform.position : transform.position;
            laserLine.SetPosition(0, muzzle);
            laserLine.SetPosition(1, dashEndPos);

            dashWindupTimer -= Time.deltaTime;
            if (dashWindupTimer <= 0f)
            {
                laserLine.enabled = false;
                currentState = DroneState.JetDashing;
            }
        }

        void TickJetDashing(PlayerController pc)
        {
            PlayDragonflyAnimation("02_Wing_Fold_Tail_Jet_Dash");
            RotateToward(dashEndPos);

            transform.position = Vector3.MoveTowards(transform.position, dashEndPos, jetDashSpeed * Time.deltaTime);

            if (!dashHasDealtDamage && pc != null)
            {
                Vector3 pCenter = pc.transform.position + Vector3.up * (pc.playerHeight * 0.5f);
                float dist = Vector3.Distance(transform.position, pCenter);
                if (dist <= 0.095f)
                {
                    dashHasDealtDamage = true;
                    if (pc.isDodging)
                    {
                        Debug.Log("💨 [DRAGONFLY DASH MISS] Người chơi đã lướt né cú lao phản lực của Robot Chuồn Chuồn!");
                    }
                    else
                    {
                        PlayerHealth ph = pc.GetComponent<PlayerHealth>();
                        if (ph != null)
                        {
                            ph.TakeDamage(jetDashDamage);
                            Debug.Log($"🚀 [DRAGONFLY JET-DASH HIT] Robot Chuồn Chuồn lao trúng người chơi (-{jetDashDamage} HP)!");
                        }
                    }
                }
            }

            if (Vector3.Distance(transform.position, dashEndPos) <= 0.015f)
            {
                currentState = DroneState.Cooldown;
                cooldownTimer = attackCooldown;
                UpdateVisualState(new Color(1f, 0.58f, 0.12f));
                PlayDragonflyAnimation("00_Idle_Perched_Wings_Folded_Scanning");
            }
        }

        void TickAiming(bool canSeePlayer, PlayerController pc)
        {
            if (pc == null || (SecurityAlarmSystem.Instance != null && SecurityAlarmSystem.Instance.IsSecurityHacked && !canSeePlayer))
            {
                laserLine.enabled = false;
                currentState = DroneState.Patrol;
                UpdateVisualState(new Color(1f, 0.12f, 0.12f));
                return;
            }

            Vector3 playerPos = pc.transform.position;
            Vector3 playerTarget = playerPos + Vector3.up * (pc.playerHeight * 0.55f);

            // Luôn xoay mặt về Player
            RotateToward(playerPos);

            // Nếu Player chạy ra xa hơn tầm bắn hoặc khuất tầm nhìn -> bay đuổi theo
            float flatDist = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(playerPos.x, playerPos.z));
            if (flatDist > attackRange || !canSeePlayer)
            {
                PlayDragonflyAnimation("01_Cruise_90pct_Speed");
                MoveHorizontalToward(playerPos, chaseSpeed);
                laserLine.enabled = false;
                aimTimer = Mathf.Min(aimDuration, aimTimer + Time.deltaTime * 0.5f);
                if (flatDist > viewRadius * 1.45f)
                {
                    currentState = DroneState.Alert;
                    alertTargetPos = playerPos;
                    alertTimer = 3.0f;
                    UpdateVisualState(new Color(1f, 0.58f, 0.12f));
                }
                return;
            }

            PlayDragonflyAnimation("04_Vertical_Boost_Legs_Down");

            if (flatDist > preferredCombatDist)
            {
                MoveHorizontalToward(playerPos, patrolSpeed * 0.75f);
            }

            // Chiếu tia Laser ngắm cảnh báo mỏng (màu vàng/đỏ nhấp nháy)
            Vector3 muzzle = muzzleTransform != null ? muzzleTransform.position : transform.position;
            if (aimTimer > 0.18f)
            {
                lockedTargetPoint = playerTarget;
            }

            laserLine.enabled = true;
            bool flash = Mathf.Repeat(Time.time * 16f, 1f) > 0.35f;
            laserLine.startWidth = 0.0025f;
            laserLine.endWidth = 0.0025f;
            Color aimCol = flash ? new Color(1f, 0.35f, 0.1f, 0.85f) : new Color(1f, 0.1f, 0.1f, 0.35f);
            laserLine.startColor = aimCol;
            laserLine.endColor = aimCol;
            laserLine.SetPosition(0, muzzle);
            laserLine.SetPosition(1, lockedTargetPoint);

            aimTimer -= Time.deltaTime;
            if (aimTimer <= 0f)
            {
                FireLaserShot(muzzle, lockedTargetPoint, pc);
            }
        }

        void FireLaserShot(Vector3 muzzle, Vector3 targetPoint, PlayerController pc)
        {
            Vector3 dir = (targetPoint - muzzle).normalized;
            float maxShotDist = Vector3.Distance(muzzle, targetPoint) + 0.25f;
            Vector3 finalEnd = muzzle + dir * maxShotDist;

            bool blockedByObstacle = false;
            if (Physics.Raycast(muzzle, dir, out RaycastHit hit, maxShotDist, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.transform.root != transform.root)
                {
                    finalEnd = hit.point;
                    if (!hit.collider.CompareTag("Player") && (pc == null || hit.collider.transform.root != pc.transform.root))
                    {
                        blockedByObstacle = true;
                    }
                }
            }

            // Hiển thị chùm tia bắn năng lượng cao to sáng
            laserLine.enabled = true;
            laserLine.startWidth = 0.014f;
            laserLine.endWidth = 0.009f;
            laserLine.startColor = new Color(1f, 0.9f, 0.35f, 1f);
            laserLine.endColor = new Color(1f, 0.1f, 0.1f, 1f);
            laserLine.SetPosition(0, muzzle);
            laserLine.SetPosition(1, finalEnd);
            fireShowTimer = fireDisplayDuration;

            // Kiểm tra trúng Player
            if (!blockedByObstacle && pc != null)
            {
                if (pc.isDodging)
                {
                    Debug.Log("💨 [DRAGONFLY LASER MISS] Người chơi đã né được tia Laser của Robot Chuồn Chuồn!");
                }
                else
                {
                    Vector3 pCenter = pc.transform.position + Vector3.up * (pc.playerHeight * 0.5f);
                    float distToBeam = DistancePointToSegment(pCenter, muzzle, finalEnd);
                    if (distToBeam <= 0.055f)
                    {
                        PlayerHealth ph = pc.GetComponent<PlayerHealth>();
                        if (ph != null)
                        {
                            ph.TakeDamage(laserDamage);
                            Debug.Log($"🔫 [DRAGONFLY LASER HIT] Robot Chuồn Chuồn bắn trúng người chơi (-{laserDamage} HP)!");
                        }
                    }
                }
            }

            currentState = DroneState.Cooldown;
            cooldownTimer = attackCooldown;
            UpdateVisualState(new Color(1f, 0.58f, 0.12f));
            PlayDragonflyAnimation("00_Idle_Perched_Wings_Folded_Scanning");
        }

        void TickCooldown(bool canSeePlayer, PlayerController pc)
        {
            if (pc != null) RotateToward(pc.transform.position);
            cooldownTimer -= Time.deltaTime;
            if (cooldownTimer <= 0f)
            {
                if (canSeePlayer)
                {
                    BeginCombatAttack();
                }
                else
                {
                    currentState = DroneState.Alert;
                    alertTimer = 2.5f;
                }
            }
        }

        bool CanSeePlayer(PlayerController pc)
        {
            if (pc == null) return false;
            Vector3 eye = muzzleTransform != null ? muzzleTransform.position : transform.position;
            Vector3 target = pc.transform.position + Vector3.up * (pc.playerHeight * 0.5f);
            Vector3 diff = target - eye;
            float dist = diff.magnitude;

            if (dist > viewRadius) return false;

            Vector3 flatFwd = transform.forward;
            flatFwd.y = 0f;
            Vector3 flatDiff = diff;
            flatDiff.y = 0f;
            if (flatFwd.sqrMagnitude > 0.0001f && flatDiff.sqrMagnitude > 0.0001f)
            {
                if (Vector3.Angle(flatFwd.normalized, flatDiff.normalized) > viewAngle * 0.5f)
                {
                    return false;
                }
            }

            Vector3 dir = diff / Mathf.Max(0.0001f, dist);
            if (Physics.Raycast(eye, dir, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && hit.collider.transform.root != transform.root && hit.collider.transform.root != pc.transform.root && !hit.collider.CompareTag("Player"))
                {
                    return false;
                }
            }
            return true;
        }

        void MoveHorizontalToward(Vector3 destination, float speed)
        {
            Vector3 diff = destination - transform.position;
            diff.y = 0f;
            if (diff.sqrMagnitude < 0.0004f) return;

            Vector3 dir = diff.normalized;
            Vector3 nextPos = transform.position + dir * (speed * Time.deltaTime);
            nextPos.x = Mathf.Clamp(nextPos.x, -0.38f, 0.38f);
            nextPos.z = Mathf.Clamp(nextPos.z, -0.38f, 3.12f);
            transform.position = nextPos;
            RotateToward(destination);
        }

        void RotateToward(Vector3 target)
        {
            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive) return;

            currentHealth = Mathf.Clamp(currentHealth - amount, 0f, maxHealth);
            Debug.Log($"💥 [DRAGONFLY HIT] {droneName} nhận {amount} sát thương -> Còn {currentHealth}/{maxHealth} HP");

            if (PlayerController.Instance != null)
            {
                NotifySecurityAlert(PlayerController.Instance.transform.position);
            }

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        void Die()
        {
            currentState = DroneState.Destroyed;
            if (laserLine != null) laserLine.enabled = false;
            if (visionConeLine != null) visionConeLine.enabled = false;
            if (scannerLight != null) scannerLight.enabled = false;

            if (hasServerDropConfig)
            {
                Vector3 cfgDropPos = new Vector3(transform.position.x, baseHoverY - 0.04f, transform.position.z);
                float chance = serverDropRate > 1f ? Mathf.Clamp01(serverDropRate / 100f) : Mathf.Clamp01(serverDropRate);
                if (!string.IsNullOrEmpty(serverDropItemId) && chance > 0f && UnityEngine.Random.value <= chance)
                {
                    ItemPickup.CreateWorldDropById(serverDropItemId, cfgDropPos);
                    InventoryManager.GetItemDefinition(serverDropItemId, out string dName, out _, out _, out _);
                    ItemPickup.ShowToast($"🎁 Đã hạ {droneName}! Rơi ra [{(string.IsNullOrEmpty(dName) ? serverDropItemId : dName)}]!");
                }
                else
                {
                    ItemPickup.ShowToast($"⚔️ Đã hạ {droneName}!");
                }
            }
            else if (dropItemPrefab != null)
            {
                Vector3 dropPos = new Vector3(transform.position.x, baseHoverY - 0.04f, transform.position.z);
                Instantiate(dropItemPrefab, dropPos, Quaternion.identity);
            }

            Debug.Log($"💣 [DRAGONFLY DESTROYED] {droneName} đã bị tiêu diệt!");
            Destroy(gameObject, 0.25f);
        }

        void UpdateVisualState(Color c)
        {
            Color redLaserCol = new Color(1f, 0.12f, 0.12f);
            if (scannerLight != null) scannerLight.color = redLaserCol;
            if (eyeRenderer != null && eyeRenderer.material != null)
            {
                eyeRenderer.material.color = c;
                if (eyeRenderer.material.HasProperty("_BaseColor"))
                    eyeRenderer.material.SetColor("_BaseColor", c);
                if (eyeRenderer.material.HasProperty("_EmissionColor"))
                    eyeRenderer.material.SetColor("_EmissionColor", c * 2.5f);
            }
            if (visionConeLine != null && visionConeLine.material != null)
            {
                Color coneCol = new Color(1f, 0.10f, 0.10f, 0.75f);
                visionConeLine.material.color = coneCol;
                visionConeLine.startColor = coneCol;
                visionConeLine.endColor = coneCol;
                if (visionConeLine.material.HasProperty("_BaseColor"))
                    visionConeLine.material.SetColor("_BaseColor", coneCol);
            }
        }

        static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float sqrLen = ab.sqrMagnitude;
            if (sqrLen < 0.000001f) return Vector3.Distance(p, a);
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / sqrLen);
            return Vector3.Distance(p, a + ab * t);
        }

        void OnGUI()
        {
            if (!IsAlive || Event.current.type != EventType.Repaint) return;
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
            if (mainCamera == null) return;

            Vector3 worldPos = transform.position + Vector3.up * 0.052f;
            Vector3 screenPos = mainCamera.WorldToScreenPoint(worldPos);
            if (screenPos.z <= 0f) return;

            if (s_hpLabelStyle == null)
            {
                s_hpLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 11
                };
                s_hpLabelStyle.normal.textColor = Color.white;
            }

            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;
            float w = 104f;
            float h = 10f;
            Rect bgRect = new Rect(guiX - w * 0.5f, guiY - h * 0.5f, w, h);

            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(new Rect(bgRect.x - 1f, bgRect.y - 1f, w + 2f, h + 2f), Texture2D.whiteTexture);

            GUI.color = new Color(0.25f, 0.28f, 0.32f, 0.95f);
            GUI.DrawTexture(bgRect, Texture2D.whiteTexture);

            bool isAttacking = currentState == DroneState.Aiming || currentState == DroneState.JetDashWindup || currentState == DroneState.JetDashing;
            GUI.color = isAttacking ? new Color(1f, 0.2f, 0.2f, 1f) : new Color(0.2f, 0.78f, 1f, 1f);
            GUI.DrawTexture(new Rect(bgRect.x, bgRect.y, w * displayedHpRatio, h), Texture2D.whiteTexture);

            GUI.color = Color.white;
            string statusTag = currentState == DroneState.Cooldown ? " [Quá nhiệt]" : "";
            GUI.Label(new Rect(guiX - 80f, guiY - 22f, 160f, 16f), droneName + statusTag, s_hpLabelStyle);
        }
    }
}
