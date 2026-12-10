using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ProjectShrink.AI;

/// <summary>
/// Trí tuệ nhân tạo (AI) cho các chủng loài Quái Vật (Bọ Cánh Cứng, Kiến Khổng Lồ, Quái Map 2, Quái Phòng Thủ & Final Boss Proxy - 0 GC Alloc):
/// - Hỗ trợ Vùng Lãnh Thổ Tuần Tra Riêng, Cảm biến Âm thanh / Thị giác, Phòng thủ Mục tiêu (Map 6) và Proxy cho FinalBossAI (Map 7).
/// </summary>
[RequireComponent(typeof(Collider))]
public class EnemyAI : MonoBehaviour
{
    public static readonly List<EnemyAI> ActiveEnemies = new List<EnemyAI>();
    public static event System.Action<EnemyAI> OnEnemyKilled;

    public enum EnemySpecies { Beetle, Ant, MutantBlueAnt, RhinoBeetle, BlightDrone, FinalBoss }
    public enum EnemyState { Idle, Patrol, Chase, ReturnToTerritory, Attack, Dead }

    [Header("1. Chủng Loài & Chỉ Số Quái Vật")]
    public EnemySpecies species = EnemySpecies.Beetle;
    public bool preserveCustomScale = false;
    public string enemyName = "Bọ Cánh Cứng Độc";
    public float maxHealth = 40f;
    public float currentHealth = 40f;
    public float moveSpeed = 0.22f;
    public float patrolSpeed = 0.14f;
    public float rotationSpeed = 8f;

    [Header("2. Vùng Lãnh Thổ Tuần Tra (Territory & Patrol AI)")]
    public bool useTerritoryPatrol = true;
    public Vector3 territoryCenter;
    public float territoryRadius = 0.46f;
    public float patrolPauseDuration = 1.1f;

    [Header("3. Phạm Vi Chiến Đấu")]
    public float detectionRange = 0.50f;
    public float attackRange = 0.13f;
    public float minStopDistance = 0.085f;
    public float attackDamage = 12f;
    public float attackCooldown = 1.35f;
    public float hitRadiusBonus = 0f;
    public float bodySeparationBonus = 0f;

    [Header("4. Rơi Đồ Khi Chết (Drop Item)")]
    public bool enableDrops = true;
    public GameObject dropItemPrefab;
    public float dropYOffset = 0.05f;

    [Header("5. Thanh Máu Di Chuyển Theo Quái Vật")]
    public bool showHealthBar = true;
    public float healthBarVisibleDistance = 0.65f;
    public float healthBarHeightOffset = 0.095f;

    [Header("6. Tham Chiếu & Mở Rộng (Wave Defense / Boss AI)")]
    public Animator animator;
    public Transform targetPlayer;
    public Transform defenseObjectiveTarget;
    public System.Action<float> onDamageDefenseObjective;
    public bool externalAIControl = false;
    public System.Action<float> onExternalDamaged;
    public System.Action onExternalDeath;

    public bool IsDead => currentState == EnemyState.Dead || currentHealth <= 0f;

    private EnemyState currentState = EnemyState.Patrol;
    private float lastAttackTime = 0f;
    private bool isAttacking = false;
    private Collider enemyCollider;
    private float displayedHealthFill = 1f;
    private float lastDamageTextTime = -10f;
    private float lastDamageAmount = 0f;
    private bool hasTakenDamage = false;
    private GameObject cachedSyringeTemplate;
    private Camera cachedMainCamera;
    private PlayerHealth cachedPlayerHealth;
    private bool isInSampleScene = true;

    [Header("7. Cảm Biến Thị Giác & Thính Giác (Vision & Hearing Sensors)")]
    public float hearingRadius = 0.85f;
    public float viewAngle = 65f;
    public float chaseSpeed { get => moveSpeed; set => moveSpeed = value; }
    public float viewRadius { get => detectionRange; set => detectionRange = value; }

    private readonly Vector3[] patrolWaypoints = new Vector3[3];
    private int currentWaypointIndex = 0;
    private float patrolWaitTimer = 0f;
    private bool isWaitingAtWaypoint = false;
    private string currentPlayedAnim = "";

    private static GUIStyle cachedNameStyle;
    private static GUIStyle cachedNameShadowStyle;
    private static GUIStyle cachedHpTextStyle;
    private static GUIStyle cachedDmgStyle;
    private int lastCachedHpInt = -1;
    private EnemyState lastCachedStateForTitle = EnemyState.Idle;
    private string cachedTitleStr = "";
    private string cachedHpStr = "40 / 40 HP";
    private string cachedDmgStr = "";

    public bool showTopScreenHealthBar = true;
    public bool alwaysShowTopBar = true;
    public EnemyState CurrentState => currentState;
    public Transform[] waypoints;

    void OnEnable()
    {
        if (!ActiveEnemies.Contains(this))
            ActiveEnemies.Add(this);
        SoundEmitter.OnSoundTypeEmitted += HandleSoundHeard;
    }

    void OnDisable()
    {
        ActiveEnemies.Remove(this);
        SoundEmitter.OnSoundTypeEmitted -= HandleSoundHeard;
    }

    private void HandleSoundHeard(Vector3 soundPos, SoundEmitter.SoundType type, float loudness)
    {
        if (externalAIControl) return;
        if (currentState == EnemyState.Dead || currentState == EnemyState.Chase || currentState == EnemyState.Attack) return;
        float dist = Vector3.Distance(transform.position, soundPos);
        if (dist <= hearingRadius + loudness * 0.25f)
        {
            isWaitingAtWaypoint = false;
            SetState(EnemyState.Chase);
            PlayAnim("walk", 0.15f);
        }
    }

    void Start()
    {
        string scName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        isInSampleScene = (scName == "SampleScene" || scName == "Map1");

        if (species == EnemySpecies.FinalBoss || GetComponent<FinalBossAI>() != null || gameObject.name.Contains("Boss_Final"))
        {
            species = EnemySpecies.FinalBoss;
            preserveCustomScale = true;
            if (string.IsNullOrEmpty(enemyName) || enemyName == "Bọ Cánh Cứng Độc")
                enemyName = "👑 Thủ Lĩnh Đột Biến";
        }
        else if (gameObject.name.Contains("Spider_Boss") || enemyName.Contains("NHỆN KHỔNG LỒ"))
        {
            preserveCustomScale = true;
        }
        else if (species == EnemySpecies.MutantBlueAnt || gameObject.name.Contains("BlueAnt") || enemyName.Contains("Kiến Băng"))
        {
            species = EnemySpecies.MutantBlueAnt;
            if (string.IsNullOrEmpty(enemyName) || enemyName == "Bọ Cánh Cứng Độc") enemyName = "Kiến Băng Đột Biến";
        }
        else if (species == EnemySpecies.RhinoBeetle || gameObject.name.Contains("Rhino") || enemyName.Contains("Tê Giác"))
        {
            species = EnemySpecies.RhinoBeetle;
            if (string.IsNullOrEmpty(enemyName) || enemyName == "Bọ Cánh Cứng Độc") enemyName = "Bọ Tê Giác Hắc Ám";
        }
        else if (species == EnemySpecies.BlightDrone || gameObject.name.Contains("Blight") || gameObject.name.Contains("Drone") || enemyName.Contains("Nhện Quỷ"))
        {
            species = EnemySpecies.BlightDrone;
            if (string.IsNullOrEmpty(enemyName) || enemyName == "Bọ Cánh Cứng Độc") enemyName = "Nhện Quỷ Ống Gió";
        }
        else if (gameObject.name.Contains("Ant") || enemyName.Contains("Kiến"))
        {
            species = EnemySpecies.Ant;
            if (string.IsNullOrEmpty(enemyName) || enemyName == "Bọ Cánh Cứng Độc") enemyName = "Kiến Khổng Lồ";
        }
        else
        {
            species = EnemySpecies.Beetle;
            if (string.IsNullOrEmpty(enemyName)) enemyName = "Bọ Cánh Cứng Độc";
        }

        if (maxHealth <= 0f) maxHealth = 40f;
        if (!hasTakenDamage) currentHealth = maxHealth;
        displayedHealthFill = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 1f;

        if (!preserveCustomScale && species != EnemySpecies.FinalBoss)
        {
            moveSpeed = 0.22f;
            patrolSpeed = 0.14f;

            if (species == EnemySpecies.Ant || species == EnemySpecies.MutantBlueAnt)
            {
                transform.localScale = new Vector3(0.0475f, 0.0475f, 0.0475f);
                healthBarHeightOffset = 0.058f;
                territoryRadius = 0.45f;
                detectionRange = 0.48f;
                attackRange = 0.12f;
                minStopDistance = 0.085f;
            }
            else
            {
                transform.localScale = new Vector3(0.019f, 0.019f, 0.019f);
                healthBarHeightOffset = 0.052f;
                territoryRadius = 0.48f;
                detectionRange = 0.52f;
                attackRange = 0.13f;
                minStopDistance = 0.085f;
            }
        }
        if (healthBarVisibleDistance <= 0.1f) healthBarVisibleDistance = 0.65f;
        dropYOffset = 0.03f;

        if (species != EnemySpecies.FinalBoss && (string.IsNullOrEmpty(enemyName) || !enemyName.Contains("Boss")))
        {
            ApplyServerConfig();
        }

        cachedMainCamera = Camera.main;

        if (territoryCenter.sqrMagnitude < 0.001f)
        {
            territoryCenter = transform.position;
        }
        BuildTerritoryWaypoints();

        Collider[] allCols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < allCols.Length; i++)
        {
            allCols[i].isTrigger = true;
        }

        enemyCollider = GetComponent<Collider>();
        if (enemyCollider != null)
        {
            enemyCollider.isTrigger = true;
            if (enemyCollider is CapsuleCollider cc && cc.radius > 1.8f && species != EnemySpecies.FinalBoss)
            {
                cc.radius = 1.6f;
            }
        }

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (targetPlayer == null)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                targetPlayer = player.transform;
                cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
            }
        }

        if (dropItemPrefab == null)
        {
            ItemPickup existingPickup = FindAnyObjectByType<ItemPickup>();
            if (existingPickup != null && existingPickup.itemType == ItemPickup.ItemType.Health)
            {
                cachedSyringeTemplate = Instantiate(existingPickup.gameObject);
                cachedSyringeTemplate.name = "SyringeDropTemplate_Hidden";
                cachedSyringeTemplate.SetActive(false);
            }
        }

        FixMissingMaterials();

        if (!externalAIControl)
        {
            currentState = useTerritoryPatrol ? EnemyState.Patrol : EnemyState.Idle;
            UpdateCachedTitleString();
            PlayAnim(useTerritoryPatrol ? "walk" : "idle1", 0.2f);
        }
    }

    public void RebuildWaypoints()
    {
        BuildTerritoryWaypoints();
    }

    private void BuildTerritoryWaypoints()
    {
        float y = transform.position.y;
        float r = Mathf.Min(territoryRadius * 0.72f, 0.30f);

        float clampMinX = 1.36f, clampMaxX = 1.92f, clampMinZ = -0.65f, clampMaxZ = 1.82f;
        if (!isInSampleScene)
        {
            if (PlayerController.Instance != null && PlayerController.Instance.limitToRoom)
            {
                clampMinX = PlayerController.Instance.minX + 0.03f;
                clampMaxX = PlayerController.Instance.maxX - 0.03f;
                clampMinZ = PlayerController.Instance.minZ + 0.05f;
                clampMaxZ = PlayerController.Instance.maxZ - 0.05f;
            }
            else
            {
                clampMinX = territoryCenter.x - r;
                clampMaxX = territoryCenter.x + r;
                clampMinZ = territoryCenter.z - r;
                clampMaxZ = territoryCenter.z + r;
            }
        }

        patrolWaypoints[0] = new Vector3(
            Mathf.Clamp(territoryCenter.x - r * 0.45f, clampMinX, clampMaxX),
            y,
            Mathf.Clamp(territoryCenter.z - r, clampMinZ, clampMaxZ)
        );
        patrolWaypoints[1] = new Vector3(
            Mathf.Clamp(territoryCenter.x + r * 0.50f, clampMinX, clampMaxX),
            y,
            Mathf.Clamp(territoryCenter.z, clampMinZ, clampMaxZ)
        );
        patrolWaypoints[2] = new Vector3(
            Mathf.Clamp(territoryCenter.x - r * 0.30f, clampMinX, clampMaxX),
            y,
            Mathf.Clamp(territoryCenter.z + r, clampMinZ, clampMaxZ)
        );
    }

    void OnDestroy()
    {
        ActiveEnemies.Remove(this);
        if (cachedSyringeTemplate != null && cachedSyringeTemplate.scene.IsValid())
        {
            Destroy(cachedSyringeTemplate);
        }
    }

    void FixMissingMaterials()
    {
        ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureEnemyColored(this);
    }

    void Update()
    {
        float targetFill = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        if (Mathf.Abs(displayedHealthFill - targetFill) > 0.0005f)
        {
            displayedHealthFill = Mathf.Lerp(displayedHealthFill, targetFill, 12f * Time.deltaTime);
        }
        else
        {
            displayedHealthFill = targetFill;
        }

        if (externalAIControl) return;
        if (currentState == EnemyState.Dead) return;
        if (PlayerController.IsInputLockedByUI) return;
        if (Map1QuestManager.ActiveTutorialStepLock >= 0) return;

        if ((InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) ||
            ItemPickup.ActivePromptItem != null)
        {
            return;
        }

        if (targetPlayer == null)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                targetPlayer = player.transform;
                cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
            }
            if (targetPlayer == null && defenseObjectiveTarget == null) return;
        }

        // Xác định mục tiêu ưu tiên: nếu có defenseObjectiveTarget (Map 6 bảo vệ Máy Ly Tâm), ưu tiên đánh người chơi nếu ở gần, ngược lại lao tới máy
        Transform activeTarget = targetPlayer;
        bool targetingObjective = false;
        if (defenseObjectiveTarget != null)
        {
            float dp = targetPlayer != null ? HorizontalDistance(transform.position, targetPlayer.position) : 999f;
            if (dp > 0.28f)
            {
                activeTarget = defenseObjectiveTarget;
                targetingObjective = true;
            }
        }

        if (activeTarget == null) return;

        float dx = activeTarget.position.x - transform.position.x;
        float dz = activeTarget.position.z - transform.position.z;
        float distToTarget = Mathf.Sqrt(dx * dx + dz * dz);

        float tdx = activeTarget.position.x - territoryCenter.x;
        float tdz = activeTarget.position.z - territoryCenter.z;
        float distTargetToTerritory = Mathf.Sqrt(tdx * tdx + tdz * tdz);

        bool targetInsideTerritory = targetingObjective || (distTargetToTerritory <= territoryRadius) || (distToTarget <= detectionRange);
        float effAttackRange = targetingObjective ? Mathf.Max(attackRange, 0.16f) : attackRange;

        switch (currentState)
        {
            case EnemyState.Idle:
                if (targetInsideTerritory)
                {
                    SetState(EnemyState.Chase);
                    PlayAnim("walk", 0.15f);
                }
                else if (useTerritoryPatrol)
                {
                    SetState(EnemyState.Patrol);
                    PlayAnim("walk", 0.15f);
                }
                break;

            case EnemyState.Patrol:
                if (targetInsideTerritory)
                {
                    isWaitingAtWaypoint = false;
                    SetState(EnemyState.Chase);
                    PlayAnim("walk", 0.15f);
                    break;
                }

                UpdatePatrolMovement();
                break;

            case EnemyState.Chase:
                if (!targetInsideTerritory && distTargetToTerritory > territoryRadius * 1.35f && distToTarget > detectionRange * 1.25f)
                {
                    SetState(useTerritoryPatrol ? EnemyState.Patrol : EnemyState.Idle);
                    PlayAnim(useTerritoryPatrol ? "walk" : "idle1", 0.2f);
                }
                else if (distToTarget <= effAttackRange)
                {
                    SetState(EnemyState.Attack);
                }
                else if (distToTarget > minStopDistance)
                {
                    PlayAnim("walk", 0.15f);
                    Vector3 dir = new Vector3(dx / distToTarget, 0f, dz / distToTarget);
                    Quaternion targetRot = Quaternion.LookRotation(dir);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
                    transform.position += dir * (moveSpeed * Time.deltaTime);
                }
                else
                {
                    Vector3 dir = new Vector3(dx / Mathf.Max(0.001f, distToTarget), 0f, dz / Mathf.Max(0.001f, distToTarget));
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), rotationSpeed * Time.deltaTime);
                    SetState(EnemyState.Attack);
                }
                break;

            case EnemyState.Attack:
                if (distToTarget > effAttackRange * 1.25f && !isAttacking)
                {
                    SetState(EnemyState.Chase);
                    PlayAnim("walk", 0.15f);
                }
                else
                {
                    if (distToTarget > 0.001f)
                    {
                        Vector3 lookDir = new Vector3(dx / distToTarget, 0f, dz / distToTarget);
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), rotationSpeed * 2f * Time.deltaTime);
                    }

                    if (Time.time >= lastAttackTime + attackCooldown && !isAttacking)
                    {
                        StartCoroutine(PerformAttackRoutine(targetingObjective));
                    }
                }
                break;
        }

        if (!isInSampleScene && PlayerController.Instance != null && PlayerController.Instance.limitToRoom)
        {
            Vector3 ep = transform.position;
            ep.x = Mathf.Clamp(ep.x, PlayerController.Instance.minX, PlayerController.Instance.maxX);
            ep.z = Mathf.Clamp(ep.z, PlayerController.Instance.minZ, PlayerController.Instance.maxZ);
            transform.position = ep;
        }

        if (animator == null || animator.runtimeAnimatorController == null)
        {
            if (isAttacking)
            {
                float pitch = Mathf.Sin((Time.time - lastAttackTime) * 18f) * 16f;
                Vector3 eul = transform.eulerAngles;
                transform.eulerAngles = new Vector3(pitch, eul.y, 0f);
            }
            else if (currentState == EnemyState.Chase || (currentState == EnemyState.Patrol && !isWaitingAtWaypoint))
            {
                float sway = Mathf.Sin(Time.time * 22f) * 4.5f;
                Vector3 eul = transform.eulerAngles;
                transform.eulerAngles = new Vector3(0f, eul.y, sway);
            }
            else
            {
                Vector3 eul = transform.eulerAngles;
                transform.eulerAngles = new Vector3(0f, eul.y, 0f);
            }
        }
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private void UpdatePatrolMovement()
    {
        if (isWaitingAtWaypoint)
        {
            PlayAnim("idle1", 0.2f);
            if (Time.time >= patrolWaitTimer)
            {
                isWaitingAtWaypoint = false;
                currentWaypointIndex = (currentWaypointIndex + 1) % patrolWaypoints.Length;
                PlayAnim("walk", 0.15f);
            }
            return;
        }

        Vector3 wp = patrolWaypoints[currentWaypointIndex];
        float wx = wp.x - transform.position.x;
        float wz = wp.z - transform.position.z;
        float wDist = Mathf.Sqrt(wx * wx + wz * wz);

        if (wDist <= 0.035f)
        {
            isWaitingAtWaypoint = true;
            patrolWaitTimer = Time.time + patrolPauseDuration;
            PlayAnim("idle1", 0.2f);
        }
        else
        {
            PlayAnim("walk", 0.15f);
            Vector3 moveDir = new Vector3(wx / wDist, 0f, wz / wDist);
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
            transform.position += moveDir * (patrolSpeed * Time.deltaTime);
        }
    }

    private void SetState(EnemyState newState)
    {
        if (currentState == newState) return;
        bool wasCalm = (currentState == EnemyState.Idle || currentState == EnemyState.Patrol);
        currentState = newState;
        UpdateCachedTitleString();

        if (wasCalm && newState == EnemyState.Chase)
        {
            bool isBoss = this is ProjectShrink.Room4.SpiderBossAI || species == EnemySpecies.FinalBoss || (enemyName != null && enemyName.Contains("Boss"));
            GameAudioManager.PlayEnemyAlert(isBoss);
        }
    }

    private void UpdateCachedTitleString()
    {
        lastCachedStateForTitle = currentState;
        cachedTitleStr = enemyName;
    }

    private static void EnsureStylesInitialized()
    {
        if (cachedNameStyle == null)
        {
            cachedNameStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 14
            };
            cachedNameStyle.normal.textColor = new Color(1f, 0.92f, 0.55f, 1f);
        }

        if (cachedNameShadowStyle == null)
        {
            cachedNameShadowStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 14
            };
            cachedNameShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.92f);
        }

        if (cachedHpTextStyle == null)
        {
            cachedHpTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            cachedHpTextStyle.normal.textColor = Color.white;
        }

        if (cachedDmgStyle == null)
        {
            cachedDmgStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 17
            };
        }
    }

    void OnGUI()
    {
        if (!showHealthBar) return;
        if (PlayerController.IsInputLockedByUI) return;
        if (Event.current.type != EventType.Repaint) return;
        if (currentState == EnemyState.Dead && (Time.time - lastDamageTextTime) > 1.2f) return;

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        if (cachedMainCamera == null) return;

        if (targetPlayer == null)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (player != null)
            {
                targetPlayer = player.transform;
                cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
            }
        }
        if (targetPlayer != null)
        {
            float dx = targetPlayer.position.x - transform.position.x;
            float dz = targetPlayer.position.z - transform.position.z;
            float distToPlayer = Mathf.Sqrt(dx * dx + dz * dz);
            if (distToPlayer > healthBarVisibleDistance) return;
        }

        Vector3 headWorldPos = transform.position + Vector3.up * healthBarHeightOffset;
        Vector3 screenPos = cachedMainCamera.WorldToScreenPoint(headWorldPos);

        if (screenPos.z <= 0f) return;

        EnsureStylesInitialized();

        if (lastCachedStateForTitle != currentState || string.IsNullOrEmpty(cachedTitleStr))
        {
            UpdateCachedTitleString();
        }

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        float virtualW = Screen.width / uiScale;
        float virtualH = Screen.height / uiScale;

        Matrix4x4 prevMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float barWidth = 195f;
        float barHeight = 22f;
        float rawX = (screenPos.x / uiScale) - barWidth * 0.5f;
        float rawY = ((Screen.height - screenPos.y) / uiScale) - barHeight * 0.5f;

        float x = Mathf.Clamp(rawX, 14f, virtualW - barWidth - 14f);
        float y = Mathf.Clamp(rawY, 32f, virtualH - barHeight - 20f);

        GUI.Label(new Rect(x - 27f, y - 22f, barWidth + 56f, 22f), cachedTitleStr, cachedNameShadowStyle);
        GUI.Label(new Rect(x - 28f, y - 23f, barWidth + 56f, 22f), cachedTitleStr, cachedNameStyle);

        GUI.color = new Color(0.05f, 0.05f, 0.05f, 0.95f);
        GUI.DrawTexture(new Rect(x - 2f, y - 2f, barWidth + 4f, barHeight + 4f), Texture2D.whiteTexture);

        GUI.color = new Color(0.20f, 0.14f, 0.14f, 0.95f);
        GUI.DrawTexture(new Rect(x, y, barWidth, barHeight), Texture2D.whiteTexture);

        float delayedWidth = Mathf.Clamp01(displayedHealthFill) * barWidth;
        if (delayedWidth > 0.5f)
        {
            GUI.color = new Color(1f, 0.75f, 0.15f, 0.9f);
            GUI.DrawTexture(new Rect(x, y, delayedWidth, barHeight), Texture2D.whiteTexture);
        }

        float actualFill = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        if (actualFill > 0.001f)
        {
            GUI.color = species == EnemySpecies.Ant
                ? new Color(0.96f, 0.24f, 0.18f, 1f)
                : new Color(0.90f, 0.16f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(x, y, actualFill * barWidth, barHeight), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        int curHpInt = currentState == EnemyState.Dead ? 0 : Mathf.CeilToInt(Mathf.Max(0f, currentHealth));
        if (curHpInt != lastCachedHpInt)
        {
            lastCachedHpInt = curHpInt;
            cachedHpStr = curHpInt <= 0
                ? "ĐÃ HẠ GỤC (0 HP)"
                : $"{curHpInt} / {Mathf.CeilToInt(maxHealth)} HP";
        }
        GUI.Label(new Rect(x, y - 2f, barWidth, barHeight + 4f), cachedHpStr, cachedHpTextStyle);

        float timeSinceHit = Time.time - lastDamageTextTime;
        if (timeSinceHit < 0.80f && lastDamageAmount > 0f)
        {
            float floatUp = timeSinceHit * 34f;
            float alpha = Mathf.Clamp01(1f - (timeSinceHit / 0.80f));
            cachedDmgStyle.normal.textColor = new Color(1f, 0.28f, 0.15f, alpha);
            GUI.Label(new Rect(x, y - 44f - floatUp, barWidth, 24f), cachedDmgStr, cachedDmgStyle);
        }

        GUI.matrix = prevMatrix;
    }

    IEnumerator PerformAttackRoutine(bool attackDefenseObjective = false)
    {
        isAttacking = true;
        lastAttackTime = Time.time;

        currentPlayedAnim = "";
        PlayAnim("atack1", 0.08f);
        bool isBossAtk = this is ProjectShrink.Room4.SpiderBossAI || (enemyName != null && enemyName.Contains("Boss"));
        GameAudioManager.PlayEnemyAttack(isBossAtk);

        yield return new WaitForSeconds(0.4f);

        if (currentState != EnemyState.Dead)
        {
            if (attackDefenseObjective && defenseObjectiveTarget != null)
            {
                float dObj = HorizontalDistance(transform.position, defenseObjectiveTarget.position);
                if (dObj <= Mathf.Max(attackRange, 0.18f) * 1.4f)
                {
                    GameAudioManager.PlayObjectiveDamaged();
                    onDamageDefenseObjective?.Invoke(attackDamage);
                }
            }
            else if (targetPlayer != null)
            {
                float dist = HorizontalDistance(transform.position, targetPlayer.position);
                if (dist <= attackRange * 1.35f)
                {
                    if (PlayerController.Instance != null && PlayerController.Instance.isDodging)
                    {
                        lastDamageAmount = 0.01f;
                        lastDamageTextTime = Time.time;
                        cachedDmgStr = "⚡ NÉ ĐÒN! (MISS)";
                        GameAudioManager.PlayDodgeSuccess();
                    }
                    else
                    {
                        if (cachedPlayerHealth == null)
                        {
                            cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
                            if (cachedPlayerHealth == null) cachedPlayerHealth = targetPlayer.GetComponentInParent<PlayerHealth>();
                        }

                        if (cachedPlayerHealth != null)
                        {
                            // Sát thương trừ thẳng vào HP; Thanh Độc chỉ tăng +10% mỗi lần nhân vật hết máu hồi sinh (9 mạng)
                            cachedPlayerHealth.TakeDamage(attackDamage);
                        }
                    }
                }
            }
        }

        yield return new WaitForSeconds(0.4f);
        isAttacking = false;

        if (currentState != EnemyState.Dead)
        {
            currentPlayedAnim = "";
            PlayAnim("idle1", 0.15f);
        }
    }

    public void TakeDamage(float damage)
    {
        if (currentState == EnemyState.Dead) return;

        hasTakenDamage = true;
        currentHealth = Mathf.Max(0f, currentHealth - damage);
        lastDamageAmount = damage;
        lastDamageTextTime = Time.time;
        cachedDmgStr = $"-{Mathf.CeilToInt(damage)} HP";

        onExternalDamaged?.Invoke(damage);

        if (currentHealth <= 0f)
        {
            Die();
        }
        else if (!externalAIControl)
        {
            if (currentState == EnemyState.Patrol || currentState == EnemyState.Idle)
            {
                SetState(EnemyState.Chase);
            }
            currentPlayedAnim = "";
            PlayAnim("gethit", 0.05f);
        }
    }

    void Die()
    {
        SetState(EnemyState.Dead);

        if (externalAIControl)
        {
            GameAudioManager.PlayEnemyDeath(true);
            if (enemyCollider != null) enemyCollider.enabled = false;
            onExternalDeath?.Invoke();
            OnEnemyKilled?.Invoke(this);
            return;
        }

        bool isBossOrElite = this is ProjectShrink.Room4.SpiderBossAI || species == EnemySpecies.RhinoBeetle || (enemyName != null && enemyName.Contains("Boss"));
        GameAudioManager.PlayEnemyDeath(isBossOrElite);

        // Thưởng Tiền Tệ (Xu) ngay khi tiêu diệt quái + nhân hệ số sự kiện Server + ghi rõ log nguồn kiếm Xu
        bool isActualBoss = this is ProjectShrink.Room4.SpiderBossAI || species == EnemySpecies.FinalBoss || (enemyName != null && enemyName.Contains("Boss"));
        int baseKillCoins = isActualBoss ? 60 : (species == EnemySpecies.RhinoBeetle ? 25 : (species == EnemySpecies.Ant ? 10 : 18));
        int killCoins = Mathf.Max(1, Mathf.RoundToInt(baseKillCoins * ProjectShrink.Config.ServerSystemMonitor.CoinMultiplier));
        string sceneLabel = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        string srcLabel = isActualBoss
            ? $"Hạ Boss: {enemyName} ({sceneLabel})"
            : $"Đánh quái: {enemyName} ({sceneLabel})";
        PlayerHealth.AddCoins(killCoins, showToast: false, recordRewardHistory: true, rewardSource: srcLabel, sourceCategory: isActualBoss ? "BOSS_KILL" : "MONSTER_KILL");

        currentPlayedAnim = "";
        PlayAnim("death", 0.1f);

        if (animator == null || animator.runtimeAnimatorController == null)
        {
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 180f);
        }

        if (enemyCollider != null)
            enemyCollider.enabled = false;

        if (enableDrops)
        {
            SpawnLootDrops();
        }
        else if (dropItemPrefab != null)
        {
            SpawnDroppedSyringeAt(transform.position + Vector3.up * 0.02f);
        }

        OnEnemyKilled?.Invoke(this);
        Destroy(gameObject, 3.0f);
    }

    void SpawnLootDrops()
    {
        float floorItemY = Mathf.Min(transform.position.y + 0.012f, 0.060f);
        if (!isInSampleScene && PlayerController.Instance != null)
            floorItemY = PlayerController.Instance.groundY + 0.018f;

        Vector3 basePos = new Vector3(transform.position.x, floorItemY, transform.position.z);

        // Luôn rơi thêm 1 Đồng Xu Vàng Nano lấp lánh (tự động hút khi lại gần, không tốn ô Túi Đồ)
        int dropCoinBonus = (enemyName != null && enemyName.Contains("Boss")) ? 40 : (species == EnemySpecies.Ant ? 10 : 15);
        ItemPickup.CreateCoinDrop(dropCoinBonus, new Vector3(basePos.x, basePos.y, basePos.z + 0.055f));

        // Boss / quái chưa kịp nhận cấu hình (vd. bị loại khỏi Start) -> nạp lại cấu hình Admin ngay lúc chết
        if (!hasServerDropConfig)
        {
            InventoryManager.ServerEnemyInfo lateCfg = FindServerConfig();
            if (lateCfg != null)
            {
                hasServerDropConfig = true;
                serverDropItemId = (lateCfg.dropItemId ?? "").Trim();
                serverDropRate = lateCfg.dropRate;
            }
        }

        // ƯU TIÊN: Vật phẩm rơi đúng theo Admin Web cấu hình (không rơi thêm đồ cứng khác)
        if (hasServerDropConfig)
        {
            SpawnConfiguredDrop(basePos);

            // Ngoại lệ duy nhất: Kiến cốt truyện Map 1 vẫn rơi nguyên liệu hướng dẫn chế Búa Đá (Đá, Gậy, Dây) để không kẹt tutorial
            bool isMap1StoryAnt = isInSampleScene && species == EnemySpecies.Ant
                && GetComponent<ProjectShrink.Enemies.QuestSpawnedEnemyTag>() == null
                && !(enemyName != null && enemyName.Contains("Boss"));
            if (!isMap1StoryAnt) return;
        }

        float minX = 1.35f, maxX = 1.94f, minZ = -0.70f, maxZ = 1.84f;
        if (!isInSampleScene)
        {
            if (PlayerController.Instance != null && PlayerController.Instance.limitToRoom)
            {
                minX = PlayerController.Instance.minX + 0.03f;
                maxX = PlayerController.Instance.maxX - 0.03f;
                minZ = PlayerController.Instance.minZ + 0.04f;
                maxZ = PlayerController.Instance.maxZ - 0.04f;
            }
            else
            {
                minX = basePos.x - 0.5f;
                maxX = basePos.x + 0.5f;
                minZ = basePos.z - 0.5f;
                maxZ = basePos.z + 0.5f;
            }
        }

        if (isInSampleScene)
        {
            if (species == EnemySpecies.Ant)
            {
                int antsAlive = 0;
                for (int i = 0; i < ActiveEnemies.Count; i++)
                {
                    if (ActiveEnemies[i] != null && ActiveEnemies[i] != this && ActiveEnemies[i].species == EnemySpecies.Ant && ActiveEnemies[i].currentHealth > 0f)
                        antsAlive++;
                }

                if (antsAlive > 0)
                {
                    Vector3 stonePos = new Vector3(Mathf.Clamp(basePos.x - 0.05f, minX, maxX), basePos.y, basePos.z);
                    Vector3 stickPos = new Vector3(Mathf.Clamp(basePos.x + 0.05f, minX, maxX), basePos.y, basePos.z);
                    ItemPickup.CreateWorldDropById("stone", stonePos);
                    ItemPickup.CreateWorldDropById("stick", stickPos);
                    ItemPickup.ShowToast("🪨 Kiến bị hạ! Rơi [Khối Đá] & [Cây Gậy Gỗ]!");
                }
                else
                {
                    Vector3 ropePos = new Vector3(Mathf.Clamp(basePos.x - 0.05f, minX, maxX), basePos.y, basePos.z);
                    ItemPickup.CreateWorldDropById("rope", ropePos);
                    ItemPickup.ShowToast("🪢 Kiến thứ 2 bị hạ! Rơi [Dây Thừng] — Đã đủ đồ chế tạo Búa Đá!");
                }
            }
            else
            {
                Vector3 silkPos = new Vector3(Mathf.Clamp(basePos.x - 0.06f, minX, maxX), basePos.y, basePos.z);
                Vector3 thornPos = new Vector3(Mathf.Clamp(basePos.x + 0.06f, minX, maxX), basePos.y, basePos.z);
                Vector3 syringePos = new Vector3(basePos.x, basePos.y, Mathf.Clamp(basePos.z - 0.06f, minZ, maxZ));
                ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.SpiderSilk, silkPos);
                ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.PoisonThorn, thornPos);
                SpawnDroppedSyringeAt(syringePos);
                ItemPickup.ShowToast("👑 ĐÃ HẠ BOSS BỌ CÁNH CỨNG! Rơi [Mạng Nhện], [Gai Độc] & [Ống Tiêm]!");
            }
            return;
        }

        if (species == EnemySpecies.Ant)
        {
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.LongBone, basePos);
            ItemPickup.ShowToast("🦴 Kiến Khổng Lồ đã bị tiêu diệt! Rơi ra [Xương Dài]!");
        }
        else if (species == EnemySpecies.MutantBlueAnt)
        {
            Vector3 bonePos = new Vector3(Mathf.Clamp(basePos.x - 0.06f, minX, maxX), basePos.y, basePos.z);
            Vector3 silkPos = new Vector3(Mathf.Clamp(basePos.x + 0.06f, minX, maxX), basePos.y, basePos.z);
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.LongBone, bonePos);
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.SpiderSilk, silkPos);
            ItemPickup.ShowToast("❄️ Kiến Băng Đột Biến đã bị tiêu diệt! Rơi ra [Xương Dài] & [Mạng Nhện]!");
        }
        else if (species == EnemySpecies.RhinoBeetle)
        {
            Vector3 thornPos = new Vector3(Mathf.Clamp(basePos.x - 0.075f, minX, maxX), basePos.y, basePos.z);
            Vector3 bonePos = new Vector3(Mathf.Clamp(basePos.x + 0.075f, minX, maxX), basePos.y, basePos.z);
            Vector3 syringePos = new Vector3(basePos.x, basePos.y, Mathf.Clamp(basePos.z - 0.075f, minZ, maxZ));
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.PoisonThorn, thornPos);
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.LongBone, bonePos);
            SpawnDroppedSyringeAt(syringePos);
            ItemPickup.ShowToast("🦏 Bọ Tê Giác Hắc Ám đã bị tiêu diệt! Rơi ra [Gai Độc], [Xương Dài] & [Ống Máu]!");
        }
        else
        {
            Vector3 silkPos = new Vector3(Mathf.Clamp(basePos.x - 0.075f, minX, maxX), basePos.y, basePos.z);
            Vector3 thornPos = new Vector3(Mathf.Clamp(basePos.x + 0.075f, minX, maxX), basePos.y, basePos.z);
            Vector3 syringePos = new Vector3(basePos.x, basePos.y, Mathf.Clamp(basePos.z - 0.075f, minZ, maxZ));

            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.SpiderSilk, silkPos);
            ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.PoisonThorn, thornPos);
            SpawnDroppedSyringeAt(syringePos);

            string msg = species == EnemySpecies.BlightDrone
                ? "🕷️ Nhện Quỷ Ống Gió đã bị tiêu diệt! Rơi ra [Mạng Nhện], [Gai Độc] & [Ống Máu]!"
                : "🕸️ Bọ Cánh Cứng đã bị tiêu diệt! Rơi ra [Mạng Nhện], [Gai Độc] & [Ống Máu]!";
            ItemPickup.ShowToast(msg);
        }
    }

    private void SpawnConfiguredDrop(Vector3 basePos)
    {
        string title = string.IsNullOrEmpty(enemyName) ? "quái vật" : enemyName;
        float chance = serverDropRate > 1f ? Mathf.Clamp01(serverDropRate / 100f) : Mathf.Clamp01(serverDropRate);

        if (string.IsNullOrEmpty(serverDropItemId) || chance <= 0f)
        {
            ItemPickup.ShowToast($"⚔️ Đã hạ {title}!");
            return;
        }

        if (UnityEngine.Random.value > chance)
        {
            ItemPickup.ShowToast($"⚔️ Đã hạ {title}! (Không rơi vật phẩm)");
            return;
        }

        if (string.Equals(serverDropItemId, "health_syringe", System.StringComparison.OrdinalIgnoreCase))
        {
            SpawnDroppedSyringeAt(basePos);
        }
        else
        {
            ItemPickup.CreateWorldDropById(serverDropItemId, basePos);
        }

        string viName = serverDropItemId;
        InventoryManager.GetItemDefinition(serverDropItemId, out string defName, out _, out _, out _);
        if (!string.IsNullOrEmpty(defName)) viName = defName;
        ItemPickup.ShowToast($"🎁 Đã hạ {title}! Rơi ra [{viName}]!");
    }

    public void SpawnDroppedSyringeAt(Vector3 dropPos)
    {
        Quaternion dropRot = Quaternion.Euler(45f, 0f, 0f);
        GameObject template = dropItemPrefab != null ? dropItemPrefab : cachedSyringeTemplate;
        if (template == null)
        {
            template = Resources.Load<GameObject>("HealthSyringe");
#if UNITY_EDITOR
            if (template == null)
            {
                template = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/HealthSyringe.prefab");
            }
#endif
            cachedSyringeTemplate = template;
        }

        float worldMul = PlayerController.Instance != null ? Mathf.Max(1f, PlayerController.Instance.worldScaleMultiplier * 0.82f) : 1f;
        GameObject dropped = null;
        if (template != null)
        {
            dropped = Instantiate(template, dropPos, dropRot);
            dropped.SetActive(true);
            dropped.transform.localScale = new Vector3(0.035f, 0.035f, 0.035f) * worldMul;
            ItemModelFactory.ToneDownObjectMaterials(dropped, 0.54f, 0.24f, 0.10f);
            Renderer[] renderers = dropped.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].enabled = true;
            }
        }
        else
        {
            dropped = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dropped.transform.position = dropPos;
            dropped.transform.rotation = dropRot;
            dropped.transform.localScale = new Vector3(0.022f, 0.035f, 0.022f) * worldMul;
            Renderer r = dropped.GetComponent<Renderer>();
            if (r != null) r.material.color = new Color(0.1f, 0.9f, 0.35f, 1f);
        }

        dropped.name = "HealthSyringe_Dropped";

        SphereCollider sc = dropped.GetComponent<SphereCollider>();
        if (sc == null) sc = dropped.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 1.5f;

        ItemPickup pickup = dropped.GetComponent<ItemPickup>();
        if (pickup == null) pickup = dropped.AddComponent<ItemPickup>();
        pickup.itemType = ItemPickup.ItemType.Health;
        pickup.healAmount = 30f;
        pickup.preserveCustomScale = true;
        pickup.pickupRange = 0.28f * worldMul;
        pickup.verticalPickupRange = 0.35f * worldMul;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.008f;
        pickup.rotationSpeed = 65f;
        pickup.requireConfirmation = true;
        if (Time.timeSinceLevelLoad > 0.5f) GameAudioManager.PlayLootDrop();
    }

    public void PlayAnim(string stateName, float crossFade = 0.1f)
    {
        if (animator == null) return;
        if (currentPlayedAnim == stateName && (stateName == "walk" || stateName == "idle1" || stateName == "run")) return;
        currentPlayedAnim = stateName;
        animator.CrossFade(stateName, crossFade);
    }

    // Cấu hình rơi đồ do Admin Web quy định (ưu tiên tuyệt đối hơn bảng rơi cứng trong code)
    private bool hasServerDropConfig = false;
    private string serverDropItemId = "";
    private float serverDropRate = 1f;

    public virtual void ApplyServerConfig()
    {
        InventoryManager.ServerEnemyInfo matched = FindServerConfig();
        if (matched == null) return;
        ApplyMatchedServerConfig(matched);
    }

    private InventoryManager.ServerEnemyInfo FindServerConfig()
    {
        if (InventoryManager.ServerEnemyCache == null) return null;

        string targetKey;
        string fallbackSub;
        if (this is ProjectShrink.Room4.SpiderBossAI)
        {
            targetKey = "spiderboss";
            fallbackSub = "spider";
        }
        else
        {
            switch (species)
            {
                case EnemySpecies.Ant:
                    targetKey = "ant";
                    fallbackSub = "ant";
                    break;
                case EnemySpecies.MutantBlueAnt:
                    targetKey = "mutantblueant";
                    fallbackSub = "blueant";
                    break;
                case EnemySpecies.RhinoBeetle:
                    targetKey = "rhinobeetle";
                    fallbackSub = "rhino";
                    break;
                case EnemySpecies.BlightDrone:
                    targetKey = "blightdrone";
                    fallbackSub = "blight";
                    break;
                case EnemySpecies.FinalBoss:
                    targetKey = "boss_final";
                    fallbackSub = "finalboss";
                    break;
                default:
                    targetKey = "beetle";
                    fallbackSub = "beetle";
                    break;
            }
        }

        InventoryManager.ServerEnemyInfo matched = null;
        foreach (var kvp in InventoryManager.ServerEnemyCache)
        {
            var cfg = kvp.Value;
            if (cfg == null || string.IsNullOrEmpty(cfg.enemyId)) continue;
            string low = cfg.enemyId.ToLowerInvariant().Trim();
            if (low == targetKey)
            {
                matched = cfg;
                break;
            }
            if (matched == null && low.Contains(fallbackSub))
            {
                // Tránh nhầm Ant với MutantBlueAnt hoặc Beetle với RhinoBeetle
                if ((targetKey == "ant" && low.Contains("blue")) ||
                    (targetKey == "beetle" && low.Contains("rhino")))
                {
                    continue;
                }
                matched = cfg;
            }
        }

        return matched;
    }

    private void ApplyMatchedServerConfig(InventoryManager.ServerEnemyInfo matched)
    {
        if (matched != null)
        {
            hasServerDropConfig = true;
            serverDropItemId = (matched.dropItemId ?? "").Trim();
            serverDropRate = matched.dropRate;

            if (matched.hp > 0f)
            {
                float oldMax = maxHealth;
                maxHealth = matched.hp;
                if (!hasTakenDamage || currentHealth >= oldMax - 0.5f)
                {
                    currentHealth = maxHealth;
                }
                else
                {
                    currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
                }
            }
            if (matched.damage > 0f) attackDamage = matched.damage;
            if (matched.speed > 0f)
            {
                moveSpeed = matched.speed;
                patrolSpeed = matched.speed * 0.65f;
            }
            if (matched.attackRange > 0f) attackRange = matched.attackRange;
            if (matched.detectionRange > 0f) detectionRange = matched.detectionRange;
        }
    }
}
