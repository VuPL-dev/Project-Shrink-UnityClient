using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI Thủ Lĩnh Đột Biến — Final Boss Map 7 (MS_ROOM7_FINAL_BOSS - Boss_Final x1):
/// - Phase 1 (100% -> trên 50% HP): Truy đuổi cận chiến uy lực (atack1 / atack2), né vật cản máy trung tâm thông minh.
/// - Phase 2 (Dưới 50% HP)        : Gầm cuồng nộ (rage), bùng phát hào quang đỏ tím, TĂNG TỐC ĐỘ chạy (run) + rút ngắn hồi chiêu
///                                  (atack3 / jump) VÀ TRIỆU HỒI thêm Beetle & Ant con hỗ trợ tấn công!
/// - Tích hợp đồng bộ với EnemyAI & PlayerController, kèm Thanh Máu Boss Điện Ảnh ở chính giữa đỉnh màn hình.
/// </summary>
[RequireComponent(typeof(EnemyAI))]
public class FinalBossAI : MonoBehaviour
{
    public static FinalBossAI ActiveBoss { get; private set; }

    [Header("1. Chỉ Số Thủ Lĩnh Đột Biến (Boss_Final)")]
    public string bossDisplayName = "👑 THỦ LĨNH ĐỘT BIẾN (MUTANT OVERLORD)";
    public float maxHealth = 320f;
    public float phase1MoveSpeed = 0.84f;
    public float phase2MoveSpeed = 1.35f;
    public float phase1AttackDamage = 15f;
    public float phase2AttackDamage = 21f;
    public float phase1AttackCooldown = 1.45f;
    public float phase2AttackCooldown = 0.96f;
    public float attackRange = 0.64f;
    public float minStopDistance = 0.36f;
    public float rotationSpeed = 10f;
    public float bossSizeMultiplier = 1.52f;

    [Header("2. Triệu Hồi Quái Con Phase 2 (Beetle & Ant)")]
    public GameObject antMinionPrefab;
    public GameObject beetleMinionPrefab;
    public GameObject healthSyringePrefab;
    public float summonIntervalPhase2 = 13.5f;
    public int maxAliveMinions = 3;
    public float worldScaleFactor = 3.6f;

    [Header("3. Vùng Đấu Trường Phòng Lõi (Room 7)")]
    public Vector3 centralMachinePos = new Vector3(3.76f, 0.04f, 1.15f);
    public float centralMachineAvoidRadius = 0.68f;
    public float arenaMinX = 1.50f;
    public float arenaMaxX = 6.62f;
    public float arenaMinZ = -0.58f;
    public float arenaMaxZ = 1.88f;
    public float floorY = 0.04f;

    public int CurrentPhase { get; private set; } = 1;
    public bool IsDead => proxyEnemy == null || proxyEnemy.IsDead;
    public int TotalMinionsKilled { get; private set; } = 0;

    public event Action OnBossDefeated;
    public event Action OnPhase2Triggered;

    private EnemyAI proxyEnemy;
    private Animator bossAnimator;
    private Transform targetPlayer;
    private PlayerHealth cachedPlayerHealth;
    private Light bossAuraLight;
    private AudioSource sfxSource;

    private bool isAttacking = false;
    private bool isTransitioningPhase2 = false;
    private bool phase2Activated = false;
    private float lastAttackTime = -10f;
    private float nextSummonTime = 0f;
    private int comboCounter = 0;
    private float displayedHpRatio = 1f;
    private float lastHitFlashTime = -10f;
    private float lastDmgDealtToBoss = 0f;
    private float phase2BannerTimer = 0f;
    private string currentAnim = "";
    private float lockedWorldScale = 0.175f;
    private readonly Collider[] obstacleHits = new Collider[12];

    private readonly List<EnemyAI> summonedMinions = new List<EnemyAI>();

    // Cached GUIStyles
    private GUIStyle bossTitleStyle;
    private GUIStyle bossHpTextStyle;
    private GUIStyle phaseBadgeStyle;
    private GUIStyle dmgPopupStyle;

    void Awake()
    {
        ActiveBoss = this;
        proxyEnemy = GetComponent<EnemyAI>();
        bossAnimator = GetComponentInChildren<Animator>();

        if (transform.localScale.x > 0.08f)
            lockedWorldScale = transform.localScale.x;

        // Thiết lập Proxy ngay trong Awake() để chặn tuyệt đối EnemyAI.Start() của prefab gốc ghi đè localScale về 0.019!
        ConfigureProxyEnemy();

        sfxSource = gameObject.GetComponent<AudioSource>();
        if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0f;
        sfxSource.volume = 0.72f;
    }

    void OnEnable()
    {
        EnemyAI.OnEnemyKilled += HandleMinionKilled;
    }

    void OnDisable()
    {
        EnemyAI.OnEnemyKilled -= HandleMinionKilled;
        if (ActiveBoss == this) ActiveBoss = null;
    }

    void Start()
    {
        ConfigureProxyEnemy();
        EnforceBossScale();
        EnsureBossAuraLight();
        PlayBossAnim("rage", 0.1f);
        GameAudioManager.PlayBossRoar();
    }

    void LateUpdate()
    {
        EnforceBossScale();
    }

    private void EnforceBossScale()
    {
        if (lockedWorldScale > 0.05f)
        {
            Vector3 desired = Vector3.one * lockedWorldScale;
            if ((transform.localScale - desired).sqrMagnitude > 0.000001f)
            {
                transform.localScale = desired;
            }
        }
    }

    public void SetBossWorldScale(float worldScale, float sizeMultiplier)
    {
        lockedWorldScale = Mathf.Max(0.05f, worldScale);
        transform.localScale = Vector3.one * lockedWorldScale;
        ApplyBossScaleTuning(sizeMultiplier);
    }

    public void ApplyBossScaleTuning(float sizeMultiplier)
    {
        bossSizeMultiplier = Mathf.Max(0.5f, sizeMultiplier);
        float scaleRatio = bossSizeMultiplier / 1.52f;

        minStopDistance = 0.36f * scaleRatio;
        attackRange = 0.64f * scaleRatio;
        centralMachineAvoidRadius = Mathf.Max(0.62f, 0.68f * Mathf.Lerp(1f, scaleRatio, 0.65f));

        if (proxyEnemy != null)
        {
            proxyEnemy.species = EnemyAI.EnemySpecies.FinalBoss;
            proxyEnemy.preserveCustomScale = true;
            proxyEnemy.hitRadiusBonus = 0.28f * scaleRatio;
            proxyEnemy.bodySeparationBonus = 0.08f * scaleRatio;
        }
    }

    private bool hasServerDropConfig = false;
    private string serverDropItemId = "";
    private float serverDropRate = 1f;

    public void ApplyServerConfig()
    {
        if (InventoryManager.ServerEnemyCache == null) return;

        InventoryManager.ServerEnemyInfo matched = null;
        foreach (var kvp in InventoryManager.ServerEnemyCache)
        {
            var cfg = kvp.Value;
            if (cfg == null || string.IsNullOrEmpty(cfg.enemyId)) continue;
            string low = cfg.enemyId.ToLowerInvariant().Trim();
            if (low == "boss_final" || low == "finalboss")
            {
                matched = cfg;
                break;
            }
            if (matched == null && low.Contains("boss") && !low.Contains("spider"))
            {
                matched = cfg;
            }
        }

        if (matched != null)
        {
            hasServerDropConfig = true;
            serverDropItemId = (matched.dropItemId ?? "").Trim();
            serverDropRate = matched.dropRate;

            float oldMax = maxHealth;
            if (matched.hp >= 50f) maxHealth = matched.hp;
            if (matched.damage > 0f)
            {
                phase1AttackDamage = matched.damage;
                phase2AttackDamage = matched.damage * 1.35f;
            }
            if (matched.speed > 0f)
            {
                phase1MoveSpeed = matched.speed;
                phase2MoveSpeed = matched.speed * 1.55f;
            }
            if (matched.attackRange > 0f) attackRange = matched.attackRange;

            if (proxyEnemy != null)
            {
                bool undamaged = Mathf.Abs(proxyEnemy.currentHealth - oldMax) < 1f;
                proxyEnemy.maxHealth = maxHealth;
                proxyEnemy.currentHealth = undamaged ? maxHealth : Mathf.Clamp(proxyEnemy.currentHealth, 0f, maxHealth);
            }
        }
    }

    private void ConfigureProxyEnemy()
    {
        if (proxyEnemy == null) proxyEnemy = gameObject.AddComponent<EnemyAI>();

        ApplyServerConfig();

        float scaleRatio = Mathf.Max(0.5f, bossSizeMultiplier) / 1.52f;

        proxyEnemy.species = EnemyAI.EnemySpecies.FinalBoss;
        proxyEnemy.preserveCustomScale = true;
        proxyEnemy.externalAIControl = true;
        proxyEnemy.showHealthBar = false; // Vẽ thanh máu Boss lớn ở đỉnh màn hình
        proxyEnemy.enableDrops = false;
        proxyEnemy.enemyName = bossDisplayName;
        proxyEnemy.maxHealth = maxHealth;
        proxyEnemy.currentHealth = maxHealth;
        proxyEnemy.hitRadiusBonus = 0.28f * scaleRatio;
        proxyEnemy.bodySeparationBonus = 0.08f * scaleRatio;
        proxyEnemy.animator = bossAnimator;

        proxyEnemy.onExternalDamaged = HandleBossDamaged;
        proxyEnemy.onExternalDeath = HandleBossDeath;

        SphereCollider sc = GetComponent<SphereCollider>();
        if (sc == null)
        {
            Collider existing = GetComponent<Collider>();
            if (existing == null)
            {
                sc = gameObject.AddComponent<SphereCollider>();
                sc.radius = 1.5f;
            }
            else
            {
                existing.isTrigger = true;
            }
        }
        else
        {
            sc.isTrigger = true;
            sc.radius = 1.5f;
        }
    }

    private void EnsureBossAuraLight()
    {
        Transform existing = transform.Find("BossMutantAuraLight");
        if (existing != null)
        {
            bossAuraLight = existing.GetComponent<Light>();
            return;
        }

        GameObject lightGo = new GameObject("BossMutantAuraLight");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        bossAuraLight = lightGo.AddComponent<Light>();
        bossAuraLight.type = LightType.Point;
        bossAuraLight.color = new Color(0.50f, 0.18f, 0.62f);
        bossAuraLight.intensity = 0.14f;
        bossAuraLight.range = 1.7f;
        bossAuraLight.shadows = LightShadows.None;
    }

    void Update()
    {
        if (proxyEnemy == null) return;

        float actualRatio = maxHealth > 0f ? Mathf.Clamp01(proxyEnemy.currentHealth / maxHealth) : 0f;
        displayedHpRatio = Mathf.Lerp(displayedHpRatio, actualRatio, 10f * Time.deltaTime);

        if (phase2BannerTimer > 0f)
            phase2BannerTimer -= Time.deltaTime;

        if (IsDead) return;
        if (PlayerController.IsInputLockedByUI) return;
        if ((InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) ||
            ItemPickup.ActivePromptItem != null)
        {
            return;
        }

        if (isTransitioningPhase2) return;

        // Kiểm tra ngưỡng dưới 50% HP để kích hoạt Phase 2
        if (!phase2Activated && proxyEnemy.currentHealth <= maxHealth * 0.50f && proxyEnemy.currentHealth > 0f)
        {
            StartCoroutine(EnterPhase2Routine());
            return;
        }

        // Triệu hồi định kỳ thêm Beetle/Ant con trong Phase 2
        if (phase2Activated && Time.time >= nextSummonTime)
        {
            nextSummonTime = Time.time + summonIntervalPhase2;
            if (CountAliveMinions() < maxAliveMinions)
            {
                SpawnMinionWave(false);
            }
        }

        if (targetPlayer == null)
        {
            if (PlayerController.Instance != null)
            {
                targetPlayer = PlayerController.Instance.transform;
                cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
            }
            if (targetPlayer == null) return;
        }

        Vector3 myPos = transform.position;
        Vector3 toPlayer = targetPlayer.position - myPos;
        toPlayer.y = 0f;
        float distToPlayer = toPlayer.magnitude;

        float curSpeed = CurrentPhase == 2 ? phase2MoveSpeed : phase1MoveSpeed;
        float curCooldown = CurrentPhase == 2 ? phase2AttackCooldown : phase1AttackCooldown;

        if (isAttacking)
        {
            if (distToPlayer > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(toPlayer / distToPlayer);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, rotationSpeed * 1.6f * Time.deltaTime);
            }
            return;
        }

        if (distToPlayer <= attackRange)
        {
            if (distToPlayer > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(toPlayer / distToPlayer);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, rotationSpeed * 2.2f * Time.deltaTime);
            }

            if (Time.time >= lastAttackTime + curCooldown)
            {
                StartCoroutine(PerformBossAttackRoutine());
            }
            else
            {
                PlayBossAnim("idle1", 0.15f);
            }
        }
        else if (distToPlayer > minStopDistance)
        {
            string moveAnim = CurrentPhase == 2 ? "run" : "walk";
            PlayBossAnim(moveAnim, 0.12f);

            Vector3 moveDir = toPlayer / distToPlayer;

            // Lách nhẹ quanh bệ Máy Phục Hồi Kích Thước ở giữa phòng để không kẹt vào cột máy
            Vector3 toMachine = myPos - centralMachinePos;
            toMachine.y = 0f;
            float distMachine = toMachine.magnitude;
            if (distMachine < centralMachineAvoidRadius && distMachine > 0.001f)
            {
                Vector3 pushOut = toMachine / distMachine;
                Vector3 tangent = new Vector3(-pushOut.z, 0f, pushOut.x);
                if (Vector3.Dot(tangent, moveDir) < 0f) tangent = -tangent;
                moveDir = (moveDir * 0.55f + pushOut * 0.65f + tangent * 0.55f).normalized;
            }

            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);

            Vector3 nextPos = myPos + moveDir * (curSpeed * Time.deltaTime);

            // Tách nhẹ khỏi các khối vật cản đặc trong phòng (đống rác dongrac, ống nước ongnuoc, trụ phụ) để Boss không đi xuyên vật cản
            float bossBodyRad = 0.19f * Mathf.Max(0.5f, bossSizeMultiplier / 1.52f);
            int hitCount = Physics.OverlapSphereNonAlloc(nextPos + Vector3.up * 0.30f, bossBodyRad, obstacleHits, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = obstacleHits[i];
                if (col == null || col.isTrigger || col.transform.root == selfRoot) continue;
                Bounds b = col.bounds;
                if (b.max.y <= floorY + 0.08f) continue; // Mặt sàn
                Vector3 sample = new Vector3(nextPos.x, Mathf.Clamp(floorY + 0.30f, b.min.y + 0.01f, b.max.y - 0.01f), nextPos.z);
                Vector3 closest = col.ClosestPoint(sample);
                Vector3 diff = sample - closest;
                diff.y = 0f;
                float dSq = diff.sqrMagnitude;
                if (dSq > 1e-8f)
                {
                    float d = Mathf.Sqrt(dSq);
                    if (d < bossBodyRad)
                        nextPos += (diff / d) * (bossBodyRad - d);
                }
            }

            nextPos.x = Mathf.Clamp(nextPos.x, arenaMinX, arenaMaxX);
            nextPos.z = Mathf.Clamp(nextPos.z, arenaMinZ, arenaMaxZ);
            nextPos.y = floorY;
            transform.position = nextPos;
        }
    }

    private IEnumerator PerformBossAttackRoutine()
    {
        isAttacking = true;
        lastAttackTime = Time.time;
        comboCounter++;

        string atkAnim;
        float windup;
        float dmg = CurrentPhase == 2 ? phase2AttackDamage : phase1AttackDamage;

        if (CurrentPhase == 1)
        {
            atkAnim = (comboCounter % 2 == 0) ? "atack2" : "atack1";
            windup = 0.38f;
        }
        else
        {
            int mod = comboCounter % 3;
            atkAnim = mod == 0 ? "atack3" : (mod == 1 ? "atack2" : "jump");
            if (mod == 0) dmg *= 1.15f;
            windup = 0.30f;
        }

        currentAnim = "";
        PlayBossAnim(atkAnim, 0.08f);
        GameAudioManager.PlayEnemyAttack(true);

        yield return new WaitForSeconds(windup);

        if (!IsDead && atkAnim == "jump")
        {
            GameAudioManager.PlayBossSlam();
        }

        if (!IsDead && targetPlayer != null && !PlayerController.IsInputLockedByUI)
        {
            float dx = targetPlayer.position.x - transform.position.x;
            float dz = targetPlayer.position.z - transform.position.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);

            if (dist <= attackRange * 1.32f)
            {
                if (PlayerController.Instance != null && PlayerController.Instance.isDodging)
                {
                    GameAudioManager.PlayDodgeSuccess();
                    ItemPickup.ShowToast("⚡ Né đòn Thủ Lĩnh thành công!");
                }
                else
                {
                    if (cachedPlayerHealth == null)
                        cachedPlayerHealth = targetPlayer.GetComponent<PlayerHealth>();
                    if (cachedPlayerHealth != null)
                    {
                        cachedPlayerHealth.TakeDamage(dmg);
                    }
                }
            }
        }

        yield return new WaitForSeconds(CurrentPhase == 2 ? 0.30f : 0.42f);
        isAttacking = false;
    }

    // =========================================================================
    // CHUYỂN GIAI ĐOẠN PHASE 2 (< 50% HP): TĂNG TỐC + GỌI BEETLE / ANT CON
    // =========================================================================
    private IEnumerator EnterPhase2Routine()
    {
        phase2Activated = true;
        isTransitioningPhase2 = true;
        isAttacking = false;
        CurrentPhase = 2;
        phase2BannerTimer = 4.2f;

        currentAnim = "";
        PlayBossAnim("rage", 0.08f);
        GameAudioManager.PlayBossRoar();

        // Chuyển sắc thái giáp & hào quang sang Đỏ Huyết Cuồng Nộ
        TintBossPhase2Visuals();
        SpawnRageShockwaveVfx();

        ItemPickup.ShowToast("🔥 CẢNH BÁO: THỦ LĨNH ĐỘT BIẾN VÀO PHASE 2 — TĂNG TỐC & TRIỆU HỒI CÔN TRÙNG!");
        OnPhase2Triggered?.Invoke();

        yield return new WaitForSeconds(0.65f);

        // Gọi đợt Beetle + Ant con hỗ trợ ngay lập tức!
        SpawnMinionWave(true);
        nextSummonTime = Time.time + summonIntervalPhase2;

        yield return new WaitForSeconds(0.55f);
        isTransitioningPhase2 = false;
    }

    private void TintBossPhase2Visuals()
    {
        if (bossAuraLight != null)
        {
            bossAuraLight.color = new Color(0.68f, 0.16f, 0.22f);
            bossAuraLight.intensity = 0.34f;
            bossAuraLight.range = 1.8f;
        }

        if (bossAnimator != null)
        {
            bossAnimator.speed = 1.28f;
        }

        Transform armor = transform.Find("MutantBossCrownAndSpines");
        if (armor != null)
        {
            Material rageMat = ItemModelFactory.MakeMat(new Color(0.58f, 0.14f, 0.20f), 0.36f, 0.32f);
            Renderer[] rs = armor.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] != null && (rs[i].name.Contains("Core") || rs[i].name.Contains("Halo") || rs[i].name.Contains("Tip")))
                {
                    rs[i].sharedMaterial = rageMat;
                }
            }
        }
    }

    private void SpawnRageShockwaveVfx()
    {
        StartCoroutine(AnimateShockwaveRingRoutine());
    }

    private IEnumerator AnimateShockwaveRingRoutine()
    {
        Material ringMat = ItemModelFactory.MakeMat(new Color(0.58f, 0.18f, 0.26f), 0.35f, 0.30f);
        GameObject ringGo = ItemModelFactory.Ring(null, "BossPhase2Shockwave", ringMat,
            new Vector3(transform.position.x, floorY + 0.02f, transform.position.z),
            Vector3.zero, 0.22f, 0.024f);

        float t = 0f;
        while (t < 0.65f && ringGo != null)
        {
            t += Time.deltaTime;
            float s = Mathf.Lerp(0.8f, 4.2f, t / 0.65f);
            ringGo.transform.localScale = new Vector3(s, 1f, s);
            yield return null;
        }
        if (ringGo != null) Destroy(ringGo);
    }

    private int CountAliveMinions()
    {
        int count = 0;
        for (int i = summonedMinions.Count - 1; i >= 0; i--)
        {
            if (summonedMinions[i] == null || summonedMinions[i].IsDead)
                summonedMinions.RemoveAt(i);
            else
                count++;
        }
        return count;
    }

    private void SpawnMinionWave(bool initialBurst)
    {
        if (IsDead) return;

        // Đợt đầu Phase 2 gọi: 1 Beetle + 2 Ant; các đợt tiếp viện sau gọi 1 Beetle + 1 Ant
        Vector3 bPos = transform.position;
        Vector3[] offsets =
        {
            new Vector3(-0.72f, 0f, -0.42f),
            new Vector3(+0.72f, 0f, -0.42f),
            new Vector3(0f, 0f, -0.72f)
        };

        SpawnSingleMinion(EnemyAI.EnemySpecies.Beetle, ClampArenaPos(bPos + offsets[0]), "Bọ Cánh Cứng Cận Vệ", true);
        SpawnSingleMinion(EnemyAI.EnemySpecies.Ant, ClampArenaPos(bPos + offsets[1]), "Kiến Đột Biến Cận Vệ", false);
        if (initialBurst)
        {
            SpawnSingleMinion(EnemyAI.EnemySpecies.Ant, ClampArenaPos(bPos + offsets[2]), "Kiến Đột Biến Cận Vệ", true);
        }
    }

    private Vector3 ClampArenaPos(Vector3 raw)
    {
        return new Vector3(
            Mathf.Clamp(raw.x, arenaMinX + 0.18f, arenaMaxX - 0.18f),
            floorY,
            Mathf.Clamp(raw.z, arenaMinZ + 0.18f, arenaMaxZ - 0.18f));
    }

    private void SpawnSingleMinion(EnemyAI.EnemySpecies species, Vector3 pos, string minionName, bool dropSyringe)
    {
        if (CountAliveMinions() >= maxAliveMinions + 1) return;

        GameObject template = species == EnemyAI.EnemySpecies.Ant ? antMinionPrefab : beetleMinionPrefab;
        GameObject go;

        if (template != null)
        {
            go = Instantiate(template, pos, Quaternion.identity);
        }
        else
        {
            go = new GameObject("BossMinion_" + species);
            go.transform.position = pos;
            Material mat = ItemModelFactory.MakeMat(species == EnemyAI.EnemySpecies.Ant
                ? new Color(0.92f, 0.24f, 0.18f)
                : new Color(0.28f, 0.16f, 0.42f), 0.6f, 0.3f);
            ItemModelFactory.Ball(go.transform, "Body", mat, new Vector3(0f, 0.5f, 0f), new Vector3(0.8f, 0.6f, 1.2f));
        }

        float sm = Mathf.Max(1f, worldScaleFactor * 0.86f);
        go.SetActive(true);
        go.name = $"BossMinion_{species}_{summonedMinions.Count + 1}";
        go.transform.localScale = species == EnemyAI.EnemySpecies.Ant
            ? new Vector3(0.044f, 0.044f, 0.044f) * sm
            : new Vector3(0.0185f, 0.0185f, 0.0185f) * sm;

        Collider col = go.GetComponent<Collider>();
        if (col == null)
        {
            SphereCollider sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 1.2f;
        }
        else
        {
            col.isTrigger = true;
        }

        EnemyAI ai = go.GetComponent<EnemyAI>();
        if (ai == null) ai = go.AddComponent<EnemyAI>();

        ai.species = species;
        ai.preserveCustomScale = true;
        ai.externalAIControl = false;
        ai.enemyName = minionName;
        ai.maxHealth = species == EnemyAI.EnemySpecies.Ant ? 38f : 55f;
        ai.currentHealth = ai.maxHealth;
        ai.moveSpeed = (species == EnemyAI.EnemySpecies.Ant ? 0.23f : 0.19f) * sm;
        ai.patrolSpeed = 0.15f * sm;
        ai.attackDamage = species == EnemyAI.EnemySpecies.Ant ? 9f : 12f;
        ai.attackRange = (species == EnemyAI.EnemySpecies.Ant ? 0.14f : 0.18f) * sm;
        ai.minStopDistance = 0.09f * sm;
        ai.detectionRange = 5.5f;
        ai.territoryCenter = pos;
        ai.territoryRadius = 5.5f;
        ai.useTerritoryPatrol = false;
        ai.showHealthBar = true;
        ai.healthBarVisibleDistance = 3.2f;
        ai.healthBarHeightOffset = (species == EnemyAI.EnemySpecies.Ant ? 0.06f : 0.08f) * sm;
        ai.enableDrops = false;
        ai.dropItemPrefab = dropSyringe ? healthSyringePrefab : null;

        summonedMinions.Add(ai);
    }

    private void HandleMinionKilled(EnemyAI killed)
    {
        if (killed == null || killed == proxyEnemy) return;
        if (summonedMinions.Contains(killed))
        {
            summonedMinions.Remove(killed);
            TotalMinionsKilled++;
        }
    }

    private void HandleBossDamaged(float dmg)
    {
        lastDmgDealtToBoss = dmg;
        lastHitFlashTime = Time.time;

        if (!isAttacking && !isTransitioningPhase2 && !IsDead)
        {
            currentAnim = "";
            PlayBossAnim("gethit", 0.05f);
        }
    }

    private void HandleBossDeath()
    {
        StopAllCoroutines();
        isAttacking = false;
        isTransitioningPhase2 = false;

        currentAnim = "";
        PlayBossAnim("death", 0.1f);

        // Dọn dẹp toàn bộ quái con còn sót khi Thủ Lĩnh ngã xuống
        for (int i = 0; i < summonedMinions.Count; i++)
        {
            if (summonedMinions[i] != null)
                Destroy(summonedMinions[i].gameObject);
        }
        summonedMinions.Clear();

        // Thưởng Xu lớn + nhân hệ số sự kiện Server + ghi log nguồn Hạ Boss cuối
        int bossRewardCoins = Mathf.Max(1, Mathf.RoundToInt(150f * ProjectShrink.Config.ServerSystemMonitor.CoinMultiplier));
        PlayerHealth.AddCoins(bossRewardCoins, showToast: true, recordRewardHistory: true, rewardSource: "Hạ Boss cuối: Thủ Lĩnh Đột Biến (Map 7)", sourceCategory: "BOSS_KILL");
        if (proxyEnemy != null)
        {
            Vector3 bossDropPos = new Vector3(transform.position.x - 0.45f, floorY + 0.02f, transform.position.z - 0.25f);
            if (hasServerDropConfig)
            {
                float chance = serverDropRate > 1f ? Mathf.Clamp01(serverDropRate / 100f) : Mathf.Clamp01(serverDropRate);
                if (!string.IsNullOrEmpty(serverDropItemId) && chance > 0f && UnityEngine.Random.value <= chance)
                {
                    if (string.Equals(serverDropItemId, "health_syringe", System.StringComparison.OrdinalIgnoreCase))
                        proxyEnemy.SpawnDroppedSyringeAt(bossDropPos);
                    else
                        ItemPickup.CreateWorldDropById(serverDropItemId, bossDropPos);
                }
            }
            else
            {
                proxyEnemy.SpawnDroppedSyringeAt(bossDropPos);
            }
        }

        if (bossAuraLight != null)
        {
            bossAuraLight.color = new Color(0.22f, 0.55f, 0.40f);
            bossAuraLight.intensity = 0.18f;
        }

        ItemPickup.ShowToast("👑 ĐÃ ĐÁNH BẠI THỦ LĨNH ĐỘT BIẾN! Mã Khởi Động Cuối Cùng từ Lõi Boss: [ 9 ]!");
        OnBossDefeated?.Invoke();

        Destroy(gameObject, 4.2f);
    }

    public void CleanupAllBossEntities()
    {
        StopAllCoroutines();
        for (int i = 0; i < summonedMinions.Count; i++)
        {
            if (summonedMinions[i] != null)
                Destroy(summonedMinions[i].gameObject);
        }
        summonedMinions.Clear();
    }

    private void PlayBossAnim(string stateName, float fade)
    {
        if (bossAnimator == null) return;
        if (currentAnim == stateName && (stateName == "walk" || stateName == "run" || stateName == "idle1")) return;
        currentAnim = stateName;
        bossAnimator.CrossFade(stateName, fade);
    }

    // =========================================================================
    // THANH MÁU BOSS ĐIỆN ẢNH Ở GIỮA ĐỈNH MÀN HÌNH
    // =========================================================================
    private void EnsureGuiStyles()
    {
        if (bossTitleStyle != null) return;

        bossTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        bossTitleStyle.normal.textColor = new Color(1f, 0.90f, 0.42f);

        bossHpTextStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        bossHpTextStyle.normal.textColor = Color.white;

        phaseBadgeStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13
        };
        phaseBadgeStyle.normal.textColor = new Color(1f, 0.35f, 0.42f);

        dmgPopupStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleRight,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
    }

    void OnGUI()
    {
        if (proxyEnemy == null) return;
        if (PlayerController.IsInputLockedByUI) return;
        if (InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) return;
        if (IsDead && (Time.time - lastHitFlashTime) > 1.8f) return;
        if (Event.current.type != EventType.Repaint) return;

        EnsureGuiStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float barW = 360f;
        float barH = 18f;
        float bx = (vW - barW) * 0.5f;
        float by = 44f;

        // Nền hộp Boss HUD
        Color frameCol = CurrentPhase == 2
            ? new Color(1f, 0.22f, 0.36f, 0.95f)
            : new Color(0.75f, 0.35f, 1f, 0.92f);

        GUI.color = frameCol;
        GUI.DrawTexture(new Rect(bx - 8f, by - 21f, barW + 16f, barH + 28f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.06f, 0.11f, 0.95f);
        GUI.DrawTexture(new Rect(bx - 6.5f, by - 19.5f, barW + 13f, barH + 25f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        string phaseTag = CurrentPhase == 2 ? " [PHASE 2: CUỒNG NỘ]" : " [PHASE 1]";
        bossTitleStyle.normal.textColor = CurrentPhase == 2
            ? new Color(1f, 0.48f, 0.52f)
            : new Color(1f, 0.90f, 0.45f);
        GUI.Label(new Rect(bx - 6f, by - 19f, barW + 12f, 18f), bossDisplayName + phaseTag, bossTitleStyle);

        // Nền thanh máu Boss
        GUI.color = new Color(0.18f, 0.12f, 0.16f, 0.98f);
        GUI.DrawTexture(new Rect(bx, by, barW, barH), Texture2D.whiteTexture);

        // Thanh máu trễ vàng cam
        GUI.color = new Color(1f, 0.78f, 0.20f, 0.92f);
        GUI.DrawTexture(new Rect(bx, by, barW * Mathf.Clamp01(displayedHpRatio), barH), Texture2D.whiteTexture);

        // Thanh máu thực tế của Boss
        float realRatio = maxHealth > 0f ? Mathf.Clamp01(proxyEnemy.currentHealth / maxHealth) : 0f;
        GUI.color = CurrentPhase == 2
            ? new Color(0.96f, 0.14f, 0.28f, 1f)
            : new Color(0.76f, 0.18f, 0.92f, 1f);
        GUI.DrawTexture(new Rect(bx, by, barW * realRatio, barH), Texture2D.whiteTexture);

        // Vạch mốc 50% Phase 2
        GUI.color = new Color(1f, 1f, 1f, 0.65f);
        GUI.DrawTexture(new Rect(bx + barW * 0.5f - 1f, by, 2f, barH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        int hpNow = Mathf.CeilToInt(Mathf.Max(0f, proxyEnemy.currentHealth));
        int hpMax = Mathf.CeilToInt(maxHealth);
        GUI.Label(new Rect(bx, by - 1f, barW, barH + 2f), $"{hpNow} / {hpMax} HP", bossHpTextStyle);

        // Sát thương vừa gây lên Boss
        float dtHit = Time.time - lastHitFlashTime;
        if (dtHit < 0.75f && lastDmgDealtToBoss > 0f)
        {
            dmgPopupStyle.normal.textColor = new Color(1f, 0.92f, 0.32f, Mathf.Clamp01(1f - dtHit / 0.75f));
            GUI.Label(new Rect(bx + barW - 95f, by - 19f, 95f, 18f), $"-{Mathf.CeilToInt(lastDmgDealtToBoss)} DMG", dmgPopupStyle);
        }

        // Biểu ngữ cảnh báo khi Boss chuyển sang Phase 2
        if (phase2BannerTimer > 0f)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 12f);
            GUI.color = new Color(0.18f, 0.03f, 0.06f, 0.90f * pulse);
            GUI.DrawTexture(new Rect((vW - 430f) * 0.5f, 76f, 430f, 24f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect((vW - 430f) * 0.5f, 76f, 430f, 24f),
                "⚠️ PHASE 2 KÍCH HOẠT: TỐC ĐỘ TỐI ĐA & TRIỆU HỒI CÔN TRÙNG CẬN VỆ!", phaseBadgeStyle);
        }

        GUI.matrix = prev;
    }
}
