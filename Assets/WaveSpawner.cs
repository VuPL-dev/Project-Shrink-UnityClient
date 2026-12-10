using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cơ chế Phòng Thủ Máy Ly Tâm Pha Chế (Map 6 - MS_ROOM6_DEFEND_MIXER):
/// - Kích hoạt máy ly tâm chạy trong 45 giây.
/// - Triệu hồi 2 đợt quái tấn công tổng cộng: Ant x4 + Beetle x3 (7 quái):
///   + Đợt 1: 2 Quái Kiến (Ant) + 1 Bọ Cánh Cứng (Beetle).
///   + Đợt 2: 2 Quái Kiến (Ant) + 2 Bọ Cánh Cứng (Beetle).
/// - Hiển thị Thanh tiến độ ly tâm, Độ bền Máy Ly Tâm và Bộ đếm Quái trực tiếp trên HUD.
/// - Quay Rotor 3 lọ hóa chất và bật VFX ánh sáng khi máy đang hoạt động.
/// </summary>
public class WaveSpawner : MonoBehaviour
{
    public static WaveSpawner Instance { get; private set; }

    [Header("1. Cấu Hình Chu Trình Phòng Thủ (45s)")]
    public float defenseDuration = 45f;
    public float mixerMaxHealth = 160f;
    public float mixerCurrentHealth = 160f;

    [Header("2. Số Lượng Quái Mục Tiêu (Ant x4 + Beetle x3)")]
    public int targetAntCount = 4;
    public int targetBeetleCount = 3;

    [Header("3. Prefab Quái & Vật Phẩm Rơi Hỗ Trợ")]
    public GameObject antPrefab;
    public GameObject beetlePrefab;
    public GameObject healthSyringePrefab;

    [Header("4. Tham Chiếu Máy Ly Tâm & Điểm Spawn")]
    public Transform mixerTransform;
    public Transform rotorTransform;
    public GameObject runningVfxRoot;
    public Vector3[] spawnPoints = new Vector3[]
    {
        new Vector3(1.52f, 0.05f, -0.52f),
        new Vector3(1.82f, 0.05f, -0.45f),
        new Vector3(1.50f, 0.05f, 1.58f),
        new Vector3(1.82f, 0.05f, 1.50f)
    };

    public bool IsRunning { get; private set; } = false;
    public bool IsCompleted { get; private set; } = false;
    public int CurrentWave { get; private set; } = 0;
    public int TotalWaves => 2;
    public int AntsKilled { get; private set; } = 0;
    public int BeetlesKilled { get; private set; } = 0;
    public int TotalKilled => AntsKilled + BeetlesKilled;
    public int TotalTargetEnemies => targetAntCount + targetBeetleCount;
    public float ElapsedTime { get; private set; } = 0f;
    public float Progress01 => Mathf.Clamp01(ElapsedTime / Mathf.Max(1f, defenseDuration));

    // Sự kiện báo tiến độ: (totalKilled, totalTarget, antsKilled, beetlesKilled)
    public event Action<int, int, int, int> OnEnemyKillUpdated;
    public event Action OnDefenseCompleted;
    public event Action OnDefenseFailed;

    private readonly List<EnemyAI> spawnedWaveEnemies = new List<EnemyAI>();
    private bool wave1Spawned = false;
    private bool wave2Spawned = false;
    private float damageFlashTimer = 0f;
    private Light vfxLight;

    // GUI Styles
    private GUIStyle hudHeaderStyle;
    private GUIStyle hudSubStyle;
    private GUIStyle barTextStyle;

    void Awake()
    {
        Instance = this;
        mixerCurrentHealth = mixerMaxHealth;
    }

    void OnEnable()
    {
        EnemyAI.OnEnemyKilled += HandleWaveEnemyKilled;
    }

    void OnDisable()
    {
        EnemyAI.OnEnemyKilled -= HandleWaveEnemyKilled;
    }

    public void BindMixerVisuals(Transform mixerRoot)
    {
        if (mixerRoot == null) return;
        mixerTransform = mixerRoot;
        rotorTransform = mixerRoot.Find("RotorAssembly");
        Transform vfx = mixerRoot.Find("RunningVFX");
        if (vfx != null)
        {
            runningVfxRoot = vfx.gameObject;
            vfxLight = runningVfxRoot.GetComponentInChildren<Light>(true);
        }
    }

    /// <summary>
    /// Bắt đầu chu trình chạy Máy Ly Tâm 45s và triệu hồi 2 đợt quái (Ant x4 + Beetle x3).
    /// </summary>
    public void StartDefenseWaves()
    {
        if (IsRunning || IsCompleted) return;

        CleanupRemainingWaveEnemies();

        IsRunning = true;
        IsCompleted = false;
        CurrentWave = 1;
        AntsKilled = 0;
        BeetlesKilled = 0;
        ElapsedTime = 0f;
        wave1Spawned = false;
        wave2Spawned = false;
        mixerCurrentHealth = mixerMaxHealth;

        if (runningVfxRoot != null)
            runningVfxRoot.SetActive(true);

        // Hiển thị 3 lọ hợp chất phát sáng bên trong Rotor
        if (rotorTransform != null)
        {
            for (int i = 0; i < rotorTransform.childCount; i++)
            {
                Transform ch = rotorTransform.GetChild(i);
                if (ch.name.StartsWith("LoadedVial_"))
                    ch.gameObject.SetActive(true);
            }
        }

        Transform previewCore = mixerTransform != null ? mixerTransform.Find("ChamberCorePreview") : null;
        if (previewCore != null)
        {
            previewCore.gameObject.SetActive(true);
            previewCore.localScale = Vector3.one * 0.12f;
        }

        OnEnemyKillUpdated?.Invoke(0, TotalTargetEnemies, 0, 0);
        GameAudioManager.PlayCentrifugeStart();
        StartCoroutine(WaveScheduleRoutine());
        ItemPickup.ShowToast("🚨 MÁY LY TÂM ĐÃ KÍCH HOẠT! Bảo vệ máy trong 45s trước 2 đợt Côn Trùng Đột Biến!");
    }

    private IEnumerator WaveScheduleRoutine()
    {
        yield return new WaitForSeconds(0.8f);
        if (!IsRunning) yield break;

        // ĐỢT 1: Ant x2 + Beetle x1
        wave1Spawned = true;
        CurrentWave = 1;
        ItemPickup.ShowToast("⚠️ ĐỢT 1/2: 2 Quái Kiến & 1 Bọ Cánh Cứng đang lao tới Máy Ly Tâm!");

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Ant, spawnPoints[0], "Kiến Đột Biến [Đợt 1]", false);
        yield return new WaitForSeconds(0.9f);
        if (!IsRunning) yield break;

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Ant, spawnPoints[3], "Kiến Đột Biến [Đợt 1]", true);
        yield return new WaitForSeconds(1.1f);
        if (!IsRunning) yield break;

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Beetle, spawnPoints[2], "Bọ Cánh Cứng [Đợt 1]", false);

        // Chờ tới mốc 19s HOẶC khi người chơi đã diệt hết Đợt 1 (tối thiểu sau 8s)
        while (IsRunning && ElapsedTime < 19f)
        {
            if (ElapsedTime >= 8f && GetAliveWaveEnemyCount() == 0)
            {
                yield return new WaitForSeconds(1.5f);
                break;
            }
            yield return new WaitForSeconds(0.25f);
        }

        if (!IsRunning) yield break;

        // ĐỢT 2: Ant x2 + Beetle x2 (Tổng 2 đợt = Ant x4 + Beetle x3 = 7 quái)
        wave2Spawned = true;
        CurrentWave = 2;
        ItemPickup.ShowToast("🔥 ĐỢT 2/2: 2 Quái Kiến & 2 Bọ Cánh Cứng hung hãn tấn công từ 2 đầu phòng!");

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Ant, spawnPoints[1], "Kiến Đột Biến [Đợt 2]", false);
        yield return new WaitForSeconds(0.8f);
        if (!IsRunning) yield break;

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Beetle, spawnPoints[0], "Bọ Cánh Cứng [Đợt 2]", true);
        yield return new WaitForSeconds(1.0f);
        if (!IsRunning) yield break;

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Ant, spawnPoints[2], "Kiến Đột Biến [Đợt 2]", false);
        yield return new WaitForSeconds(1.0f);
        if (!IsRunning) yield break;

        SpawnSingleWaveEnemy(EnemyAI.EnemySpecies.Beetle, spawnPoints[3], "Bọ Cánh Cứng Giáp Thép [Đợt 2]", true);
    }

    void Update()
    {
        if (damageFlashTimer > 0f)
            damageFlashTimer -= Time.deltaTime;

        if (!IsRunning) return;

        // Nếu đã hạ sạch cả 7 quái ở cả 2 đợt, máy ly tâm tự tăng tốc hoàn tất phần thời gian còn lại mượt mà
        bool allWaveEnemiesCleared = wave1Spawned && wave2Spawned && TotalKilled >= TotalTargetEnemies;
        float timeRate = allWaveEnemiesCleared ? 3.5f : 1.0f;
        ElapsedTime = Mathf.Min(defenseDuration, ElapsedTime + Time.deltaTime * timeRate);

        // Quay Rotor ly tâm tốc độ cao & hiệu ứng đèn xung nhịp
        if (rotorTransform != null)
        {
            float rpmDeg = Mathf.Lerp(320f, 760f, Progress01);
            rotorTransform.Rotate(0f, rpmDeg * Time.deltaTime, 0f, Space.Self);
        }

        if (runningVfxRoot != null)
        {
            runningVfxRoot.transform.Rotate(0f, -140f * Time.deltaTime, 0f, Space.Self);
            if (vfxLight != null)
            {
                vfxLight.intensity = 0.14f + Mathf.Sin(Time.time * 8f) * 0.04f;
                vfxLight.color = damageFlashTimer > 0f
                    ? new Color(0.65f, 0.20f, 0.18f)
                    : Color.Lerp(new Color(0.18f, 0.50f, 0.58f), new Color(0.22f, 0.54f, 0.38f), Progress01);
            }
        }

        if (mixerTransform != null)
        {
            Transform previewCore = mixerTransform.Find("ChamberCorePreview");
            if (previewCore != null)
            {
                float s = Mathf.Lerp(0.12f, 0.28f, Progress01);
                previewCore.localScale = Vector3.one * s;
                previewCore.Rotate(25f * Time.deltaTime, 120f * Time.deltaTime, 0f, Space.Self);
            }
        }

        // Hoàn thành khi: Máy chạy đủ 45s (100%) VÀ tiêu diệt đủ Ant x4 + Beetle x3 (7 quái)
        if (ElapsedTime >= defenseDuration && TotalKilled >= TotalTargetEnemies)
        {
            CompleteDefenseSuccess();
        }
    }

    private int GetAliveWaveEnemyCount()
    {
        int alive = 0;
        for (int i = spawnedWaveEnemies.Count - 1; i >= 0; i--)
        {
            if (spawnedWaveEnemies[i] == null || spawnedWaveEnemies[i].IsDead)
                spawnedWaveEnemies.RemoveAt(i);
            else
                alive++;
        }
        return alive;
    }

    private void SpawnSingleWaveEnemy(EnemyAI.EnemySpecies species, Vector3 spawnPos, string customName, bool dropSyringe)
    {
        GameObject template = species == EnemyAI.EnemySpecies.Ant ? antPrefab : beetlePrefab;
        GameObject enemyGo = null;

        if (template != null)
        {
            enemyGo = Instantiate(template, spawnPos, Quaternion.identity);
        }
        else
        {
            enemyGo = BuildFallbackWaveInsect(species);
            enemyGo.transform.position = spawnPos;
        }

        enemyGo.SetActive(true);
        enemyGo.name = $"Wave_{CurrentWave}_{species}_{spawnedWaveEnemies.Count + 1}";

        // Chuẩn hóa kích thước & tốc độ phù hợp không gian Phòng Huyết Thanh Map 6
        if (species == EnemyAI.EnemySpecies.Ant)
            enemyGo.transform.localScale = new Vector3(0.038f, 0.038f, 0.038f);
        else
            enemyGo.transform.localScale = new Vector3(0.016f, 0.016f, 0.016f);

        Collider col = enemyGo.GetComponent<Collider>();
        if (col == null)
        {
            SphereCollider sc = enemyGo.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 1.1f;
        }
        else
        {
            col.isTrigger = true;
        }

        EnemyAI ai = enemyGo.GetComponent<EnemyAI>();
        if (ai == null) ai = enemyGo.AddComponent<EnemyAI>();

        ai.species = species;
        ai.preserveCustomScale = true;
        ai.enemyName = customName;
        ai.maxHealth = species == EnemyAI.EnemySpecies.Ant ? 36f : 52f;
        ai.currentHealth = ai.maxHealth;
        ai.moveSpeed = species == EnemyAI.EnemySpecies.Ant ? 0.19f : 0.15f;
        ai.chaseSpeed = species == EnemyAI.EnemySpecies.Ant ? 0.21f : 0.17f;
        ai.patrolSpeed = 0.16f;
        ai.attackDamage = species == EnemyAI.EnemySpecies.Ant ? 9f : 12f;
        ai.attackRange = species == EnemyAI.EnemySpecies.Ant ? 0.14f : 0.20f;
        ai.minStopDistance = 0.085f;
        ai.detectionRange = 2.5f;
        ai.useTerritoryPatrol = false;
        ai.showHealthBar = true;
        ai.healthBarVisibleDistance = 1.6f;
        ai.healthBarHeightOffset = species == EnemyAI.EnemySpecies.Ant ? 0.06f : 0.085f;
        ai.enableDrops = dropSyringe;
        ai.dropItemPrefab = dropSyringe ? healthSyringePrefab : null;
        ai.defenseObjectiveTarget = mixerTransform;
        ai.onDamageDefenseObjective = HandleMixerDamaged;

        if (ai.animator == null)
            ai.animator = enemyGo.GetComponentInChildren<Animator>();

        // Xoay hướng ban đầu về phía Máy Ly Tâm
        if (mixerTransform != null)
        {
            Vector3 dir = mixerTransform.position - spawnPos;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                enemyGo.transform.rotation = Quaternion.LookRotation(dir.normalized);
        }

        spawnedWaveEnemies.Add(ai);
    }

    private GameObject BuildFallbackWaveInsect(EnemyAI.EnemySpecies species)
    {
        GameObject root = new GameObject("WaveInsect");
        Color bodyCol = species == EnemyAI.EnemySpecies.Ant
            ? new Color(0.85f, 0.22f, 0.16f)
            : new Color(0.22f, 0.16f, 0.35f);
        Material mat = ItemModelFactory.MakeMat(bodyCol, 0.55f, 0.15f);

        ItemModelFactory.Ball(root.transform, "Abdomen", mat, new Vector3(0f, 0.5f, -0.6f), new Vector3(0.9f, 0.7f, 1.2f));
        ItemModelFactory.Ball(root.transform, "Thorax", mat, new Vector3(0f, 0.5f, 0.2f), new Vector3(0.7f, 0.6f, 0.8f));
        ItemModelFactory.Ball(root.transform, "Head", mat, new Vector3(0f, 0.55f, 0.85f), new Vector3(0.6f, 0.5f, 0.6f));
        return root;
    }

    private void HandleMixerDamaged(float dmg)
    {
        if (!IsRunning || IsCompleted) return;

        mixerCurrentHealth = Mathf.Max(0f, mixerCurrentHealth - dmg);
        damageFlashTimer = 0.35f;

        if (mixerCurrentHealth <= 0f)
        {
            FailDefenseAndReset();
        }
    }

    private void HandleWaveEnemyKilled(EnemyAI enemy)
    {
        if (!IsRunning || enemy == null) return;
        if (!spawnedWaveEnemies.Contains(enemy)) return;

        spawnedWaveEnemies.Remove(enemy);

        if (enemy.species == EnemyAI.EnemySpecies.Ant)
            AntsKilled = Mathf.Min(targetAntCount, AntsKilled + 1);
        else
            BeetlesKilled = Mathf.Min(targetBeetleCount, BeetlesKilled + 1);

        OnEnemyKillUpdated?.Invoke(TotalKilled, TotalTargetEnemies, AntsKilled, BeetlesKilled);

        if (ElapsedTime >= defenseDuration && TotalKilled >= TotalTargetEnemies)
        {
            CompleteDefenseSuccess();
        }
    }

    private void CompleteDefenseSuccess()
    {
        if (!IsRunning || IsCompleted) return;
        IsRunning = false;
        IsCompleted = true;

        CleanupRemainingWaveEnemies();
        GameAudioManager.PlayMissionComplete();
        ItemPickup.ShowToast("✅ Đã bảo vệ thành công Máy Ly Tâm! Hãy bấm [E] vào máy để Ổn Định Áp Suất Lõi!");
        OnDefenseCompleted?.Invoke();
    }

    private void FailDefenseAndReset()
    {
        IsRunning = false;
        StopAllCoroutines();
        CleanupRemainingWaveEnemies();

        if (runningVfxRoot != null)
            runningVfxRoot.SetActive(false);

        mixerCurrentHealth = mixerMaxHealth;
        ElapsedTime = 0f;
        AntsKilled = 0;
        BeetlesKilled = 0;

        GameAudioManager.PlayDefeat();
        ItemPickup.ShowToast("💥 Máy Ly Tâm bị quá tải do quái cắn phá! Lại gần máy bấm [E] để khởi động lại chu trình!");
        OnDefenseFailed?.Invoke();
    }

    public void ResetForTesting()
    {
        StopAllCoroutines();
        CleanupRemainingWaveEnemies();
        IsRunning = false;
        IsCompleted = false;
        CurrentWave = 0;
        AntsKilled = 0;
        BeetlesKilled = 0;
        ElapsedTime = 0f;
        mixerCurrentHealth = mixerMaxHealth;
        if (runningVfxRoot != null) runningVfxRoot.SetActive(false);
    }

    private void CleanupRemainingWaveEnemies()
    {
        for (int i = 0; i < spawnedWaveEnemies.Count; i++)
        {
            if (spawnedWaveEnemies[i] != null)
                Destroy(spawnedWaveEnemies[i].gameObject);
        }
        spawnedWaveEnemies.Clear();
    }

    private void EnsureHudStyles()
    {
        if (hudHeaderStyle != null) return;

        hudHeaderStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        hudHeaderStyle.normal.textColor = new Color(0.38f, 0.95f, 1f);

        hudSubStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 10,
            richText = true
        };
        hudSubStyle.normal.textColor = Color.white;

        barTextStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 9
        };
        barTextStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!IsRunning) return;
        if (InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) return;

        EnsureHudStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float panelW = 330f;
        float panelH = 80f;
        float px = (vW - panelW) * 0.5f;
        float py = 12f;

        Color borderCol = damageFlashTimer > 0f
            ? new Color(1f, 0.25f, 0.22f, 0.95f)
            : new Color(0.22f, 0.88f, 1f, 0.92f);

        GUI.color = borderCol;
        GUI.DrawTexture(new Rect(px - 1.5f, py - 1.5f, panelW + 3f, panelH + 3f), Texture2D.whiteTexture);
        GUI.color = new Color(0.04f, 0.08f, 0.13f, 0.92f);
        GUI.DrawTexture(new Rect(px, py, panelW, panelH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(px + 8f, py + 3f, panelW - 16f, 16f),
            $"⚗️ BẢO VỆ MÁY LY TÂM — ĐỢT {CurrentWave}/{TotalWaves}", hudHeaderStyle);

        // 1. Thanh Tiến Độ Pha Chế 45s
        float barX = px + 14f;
        float barW = panelW - 28f;
        float bar1Y = py + 22f;
        GUI.color = new Color(0.14f, 0.18f, 0.24f, 0.95f);
        GUI.DrawTexture(new Rect(barX, bar1Y, barW, 14f), Texture2D.whiteTexture);
        GUI.color = new Color(0.16f, 0.86f, 0.96f, 0.96f);
        GUI.DrawTexture(new Rect(barX, bar1Y, barW * Progress01, 14f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        int remainSec = Mathf.CeilToInt(Mathf.Max(0f, defenseDuration - ElapsedTime));
        string timerLabel = ElapsedTime < defenseDuration
            ? $"Tiến độ tổng hợp: {Mathf.RoundToInt(Progress01 * 100f)}% (còn {remainSec}s)"
            : "Chu kỳ 100% — Hãy tiêu diệt nốt quái còn lại!";
        GUI.Label(new Rect(barX, bar1Y - 1f, barW, 15f), timerLabel, barTextStyle);

        // 2. Thanh Độ Bền Máy Ly Tâm
        float bar2Y = py + 40f;
        float hpRatio = Mathf.Clamp01(mixerCurrentHealth / Mathf.Max(1f, mixerMaxHealth));
        GUI.color = new Color(0.14f, 0.18f, 0.24f, 0.95f);
        GUI.DrawTexture(new Rect(barX, bar2Y, barW, 13f), Texture2D.whiteTexture);
        GUI.color = hpRatio > 0.35f ? new Color(0.25f, 0.88f, 0.45f, 0.95f) : new Color(0.95f, 0.25f, 0.20f, 0.95f);
        GUI.DrawTexture(new Rect(barX, bar2Y, barW * hpRatio, 13f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(barX, bar2Y - 1f, barW, 14f),
            $"Độ bền Máy Ly Tâm: {Mathf.CeilToInt(mixerCurrentHealth)} / {Mathf.CeilToInt(mixerMaxHealth)} HP", barTextStyle);

        // 3. Bộ đếm Quái: Ant x4 + Beetle x3
        GUI.Label(new Rect(px + 8f, py + 57f, panelW - 16f, 18f),
            $"⚔️ Đã diệt: <color=#ffe066>{TotalKilled}/{TotalTargetEnemies}</color>  " +
            $"(Kiến: <color=#88ffaa>{AntsKilled}/{targetAntCount}</color> | Bọ Cánh Cứng: <color=#88e5ff>{BeetlesKilled}/{targetBeetleCount}</color>)",
            hudSubStyle);

        GUI.matrix = prev;
    }
}
