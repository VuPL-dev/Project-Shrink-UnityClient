using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hệ thống Nhiệm Vụ Cốt Truyện & Hướng Dẫn Từng Bước Map 1 (SampleScene - Phòng Mổ Phẫu Thuật):
/// - Nhiệm vụ 1 là Hướng Dẫn Tương Tác Từng Bước:
///   A (trái) -> D (phải) -> W (tiến) -> S (lùi) -> Space (nhảy) -> Chuột trái / J (đánh).
///   Hoàn thành hết 6 bước hướng dẫn mới tích xong Nhiệm vụ 1 và mở sang Nhiệm vụ 2.
/// - Bảng Nhiệm Vụ góc trên trái (ngay dưới thanh máu):
///   + Nhiệm vụ đang làm: Chữ vàng sáng nổi bật (▶).
///   + Nhiệm vụ đã xong: Tích (✔) và chữ mờ đi.
///   + Nhiệm vụ chưa tới: Chữ xám dịu (○).
/// - Phím [F2]: Ẩn/hiện bảng nhiệm vụ | [F1]: Xem lại bảng phím tắt | [F9]: Reset test Map 1.
/// </summary>
public class Map1QuestManager : MonoBehaviour
{
    public static Map1QuestManager Instance { get; private set; }
    /// <summary>
    /// -1: không khóa (di chuyển tự do). 0..7: đang ở bước hướng dẫn tương ứng, chỉ cho phép đúng phím đó.
    /// </summary>
    public static int ActiveTutorialStepLock { get; private set; } = -1;

    [System.Serializable]
    public class MissionState
    {
        public string missionKey;
        public string title;
        public int currentCount;
        public int targetCount;
        public bool isCompleted;
        public bool forcedByWeb;

        public MissionState(string key, string titleText, int target)
        {
            missionKey = key;
            title = titleText;
            currentCount = 0;
            targetCount = target;
            isCompleted = false;
            forcedByWeb = false;
        }
    }

    private const string PREFS_KEY_COMPLETED = "PS_MAP1_QUEST_COMPLETED";
    private static bool sessionQuestCompleted = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSessionState()
    {
        sessionQuestCompleted = false;
        ActiveTutorialStepLock = -1;
    }

    private readonly List<MissionState> missions = new List<MissionState>();
    private int activeMissionIndex = 0;
    private bool questFullyCompleted = false;
    private bool showTracker = true;
    private bool showQuickHelp = false;

    // Tutorial step-by-step (Mission 1: 0..7 -> 8 bước)
    private int tutorialStep = 0;
    private const int TOTAL_TUTORIAL_STEPS = 8;
    private float lastStepAdvanceTime = -1f;

    // Progress flags for later missions
    private bool hasSyringeCollected = false;
    private bool hasToolCrafted = false;
    private int antsKilledCount = 0;
    private bool bossKilled = false;

    // Progressive enemy/boss spawning (chỉ xuất hiện khi tới nhiệm vụ tương ứng)
    private readonly List<EnemyAI> map1Ants = new List<EnemyAI>();
    private readonly List<Vector3> map1AntStartPositions = new List<Vector3>();
    private EnemyAI map1BossBeetle;
    private Vector3 map1BossStartPos;
    private bool antsSpawnedForMission = false;
    private bool bossSpawnedForMission = false;

    // Cached GUIStyles
    private GUIStyle headerStyle;
    private GUIStyle missionCurrentStyle;
    private GUIStyle missionDoneStyle;
    private GUIStyle missionLockedStyle;
    private GUIStyle hintStyle;
    private GUIStyle tutTitleStyle;
    private GUIStyle tutStepStyle;
    private GUIStyle tutSubStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapOnLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TryInitForScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryInitForScene(scene);
    }

    private static void TryInitForScene(Scene scene)
    {
        if (scene.name != "SampleScene" && scene.name != "Map1") return;
        if (GameObject.Find("Map1_Quest_Bootstrap") != null) return;

        GameObject go = new GameObject("Map1_Quest_Bootstrap");
        go.AddComponent<Map1QuestManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        InitMissions();

        if (sessionQuestCompleted)
        {
            questFullyCompleted = true;
            tutorialStep = TOTAL_TUTORIAL_STEPS;
            activeMissionIndex = missions.Count;
            foreach (var m in missions)
            {
                m.currentCount = m.targetCount;
                m.isCompleted = true;
            }
        }

        RoomPortalAndMap2Manager.CanLeaveMap1Check = () =>
        {
            if (questFullyCompleted || activeMissionIndex >= 5)
            {
                if (!questFullyCompleted)
                {
                    questFullyCompleted = true;
                    sessionQuestCompleted = true;
                    CompleteActiveAndAdvance("🎉 Hoàn thành Map 1! Đang tiến vào Ống Thông Gió (Map 2)...");
                }
                return true;
            }
            return false;
        };

        ActiveTutorialStepLock = (!questFullyCompleted && activeMissionIndex == 0) ? tutorialStep : -1;
        SetupMap1Enemies();
    }

    void OnEnable()
    {
        EnemyAI.OnEnemyKilled += HandleEnemyKilled;
        InventoryManager.OnItemAdded += HandleItemAdded;
        InventoryManager.OnItemCrafted += HandleItemCrafted;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
    }

    void OnDisable()
    {
        ActiveTutorialStepLock = -1;
        EnemyAI.OnEnemyKilled -= HandleEnemyKilled;
        InventoryManager.OnItemAdded -= HandleItemAdded;
        InventoryManager.OnItemCrafted -= HandleItemCrafted;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
    }

    void Start()
    {
        SyncEnemyVisibilityForCurrentMission(showSpawnToast: false);
    }

    private void SetupMap1Enemies()
    {
        map1Ants.Clear();
        map1AntStartPositions.Clear();
        map1BossBeetle = null;

        EnemyAI[] sceneEnemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        EnemyAI firstAnt = null;

        for (int i = 0; i < sceneEnemies.Length; i++)
        {
            EnemyAI e = sceneEnemies[i];
            if (e == null) continue;
            if (e.gameObject.scene.name != "SampleScene" && e.gameObject.scene.name != "Map1") continue;

            bool isAnt = e.species == EnemyAI.EnemySpecies.Ant
                || e.gameObject.name.IndexOf("Ant", System.StringComparison.OrdinalIgnoreCase) >= 0
                || (!string.IsNullOrEmpty(e.enemyName) && e.enemyName.Contains("Kiến"));

            if (isAnt)
            {
                e.species = EnemyAI.EnemySpecies.Ant;
                map1Ants.Add(e);
                map1AntStartPositions.Add(e.transform.position);
                if (firstAnt == null) firstAnt = e;
            }
            else if (e.species == EnemyAI.EnemySpecies.Beetle
                     || e.gameObject.name.IndexOf("Beetle", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                map1BossBeetle = e;
                map1BossStartPos = e.transform.position;
                ConfigureBossBeetleStats(e);
            }
        }

        // Đảm bảo có đủ số lượng Quái Kiến theo cấu hình Web (mặc định 2) để rơi đủ nguyên liệu Búa Đá
        int targetAntCount = ProjectShrink.Enemies.MapEnemySpawnDirector.GetConfiguredCount(1, "Ant", 2);
        if (targetAntCount < 1) targetAntCount = 0;
        while (map1Ants.Count < targetAntCount && firstAnt != null)
        {
            int idx = map1Ants.Count;
            Vector3 spawnPos = new Vector3(1.50f + (idx - 1) * 0.25f, firstAnt.transform.position.y, 0.55f - (idx - 1) * 0.18f);
            GameObject antGo = Instantiate(firstAnt.gameObject, spawnPos, firstAnt.transform.rotation);
            antGo.name = idx == 1 ? "Enemy_Ant_2" : $"Enemy_Ant_{idx + 1}";
            EnemyAI ant = antGo.GetComponent<EnemyAI>();
            if (ant != null)
            {
                ant.species = EnemyAI.EnemySpecies.Ant;
                ant.territoryCenter = spawnPos;
                ant.currentHealth = ant.maxHealth;
                map1Ants.Add(ant);
                map1AntStartPositions.Add(spawnPos);
            }
            else break;
        }

        // Quái thường (Quái Kiến) xuất hiện sẵn ngay khi vào Map theo số lượng cấu hình để người chơi thấy & tương tác ngay
        antsSpawnedForMission = targetAntCount > 0;
        for (int i = 0; i < map1Ants.Count; i++)
        {
            if (map1Ants[i] != null)
            {
                map1Ants[i].gameObject.SetActive(!questFullyCompleted && i < targetAntCount);
            }
        }

        // RIÊNG QUÁI BOSS (Boss Bọ Cánh Cứng Map 1): giữ nguyên ràng buộc phải hoàn thành xong Nhiệm vụ 1->4 (dù người chơi tự làm hay Admin tích hoàn thành) mới xuất hiện ở Nhiệm vụ 5!
        int targetBeetleCount = ProjectShrink.Enemies.MapEnemySpawnDirector.GetConfiguredCount(1, "Beetle", 1);
        if (map1BossBeetle != null)
        {
            bool unlockBossNow = !questFullyCompleted && !bossKilled && AreBossPrerequisitesDone() && !missions[4].isCompleted && targetBeetleCount > 0;
            bossSpawnedForMission = unlockBossNow;
            map1BossBeetle.gameObject.SetActive(unlockBossNow);
        }
    }

    private bool AreBossPrerequisitesDone()
    {
        return missions.Count >= 5
            && missions[0].isCompleted
            && missions[1].isCompleted
            && missions[2].isCompleted
            && missions[3].isCompleted;
    }

    private void ConfigureBossBeetleStats(EnemyAI boss)
    {
        if (boss == null) return;
        boss.species = EnemyAI.EnemySpecies.Beetle;
        boss.enemyName = "👑 Boss Bọ Cánh Cứng";
        boss.maxHealth = 100f;
        boss.currentHealth = 100f;
        boss.attackDamage = 16f;
        boss.preserveCustomScale = true;
        boss.transform.localScale = new Vector3(0.019f, 0.019f, 0.019f) * 1.35f;
    }

    private void SyncEnemyVisibilityForCurrentMission(bool showSpawnToast)
    {
        if (questFullyCompleted) return;

        // Nhiệm vụ 3 (index 2): Đảm bảo Quái Kiến hiển thị nếu chưa hoàn thành nhiệm vụ diệt kiến
        if (!antsSpawnedForMission && missions.Count > 2 && !missions[2].isCompleted)
        {
            int targetAntCount = ProjectShrink.Enemies.MapEnemySpawnDirector.GetConfiguredCount(1, "Ant", 2);
            antsSpawnedForMission = true;
            for (int i = 0; i < map1Ants.Count; i++)
            {
                EnemyAI ant = map1Ants[i];
                if (ant == null || i >= targetAntCount) continue;
                if (i < map1AntStartPositions.Count)
                {
                    ant.transform.position = map1AntStartPositions[i];
                    ant.territoryCenter = map1AntStartPositions[i];
                }
                ant.currentHealth = ant.maxHealth;
                ant.gameObject.SetActive(true);
            }
            if (showSpawnToast && activeMissionIndex == 2)
            {
                ItemPickup.ShowToast("🐜 2 Quái Kiến đã xuất hiện! Hãy tiêu diệt chúng để lấy nguyên liệu Búa Đá!");
            }
        }

        // Nhiệm vụ 5 (index 4): Ràng buộc xong Nhiệm vụ 1..4 (người chơi tự làm hoặc Admin tích hoàn thành) mới cho Boss Bọ Cánh Cứng xuất hiện
        int configuredBossCount = ProjectShrink.Enemies.MapEnemySpawnDirector.GetConfiguredCount(1, "Beetle", 1);
        bool prereqDone = AreBossPrerequisitesDone();
        bool bossShouldBeActive = prereqDone && !bossKilled && missions.Count > 4 && !missions[4].isCompleted && configuredBossCount > 0;

        if (bossShouldBeActive && !bossSpawnedForMission)
        {
            bossSpawnedForMission = true;
            if (map1BossBeetle != null)
            {
                map1BossBeetle.transform.position = map1BossStartPos;
                map1BossBeetle.territoryCenter = map1BossStartPos;
                ConfigureBossBeetleStats(map1BossBeetle);
                map1BossBeetle.gameObject.SetActive(true);
            }
            if (showSpawnToast)
            {
                ItemPickup.ShowToast("👑 BOSS BỌ CÁNH CỨNG đã xuất hiện! Hãy trang bị Búa Đá và tiêu diệt nó!");
            }
        }
        else if (!bossShouldBeActive && map1BossBeetle != null && map1BossBeetle.gameObject.activeSelf)
        {
            map1BossBeetle.gameObject.SetActive(false);
            if (!prereqDone && !bossKilled)
            {
                bossSpawnedForMission = false;
            }
        }
    }

    private void InitMissions()
    {
        missions.Clear();
        missions.Add(new MissionState("MS_ROOM1_EXPLORE", "Hoàn thành hướng dẫn cơ bản", TOTAL_TUTORIAL_STEPS));
        missions.Add(new MissionState("MS_ROOM1_FIND_SYRINGE", "Nhặt Ống Tiêm Hồi Máu [E]", 1));
        missions.Add(new MissionState("MS_ROOM1_CLEAR_ANTS", "Hạ 2 Quái Kiến (lấy đồ Búa Đá)", 2));
        missions.Add(new MissionState("MS_ROOM1_GATHER_CRAFT", "Nhặt đồ & Chế tạo Búa Đá [C]", 1));
        missions.Add(new MissionState("MS_ROOM1_KILL_BOSS", "Hạ Boss Bọ Cánh Cứng", 1));
        missions.Add(new MissionState("MS_ROOM1_OPEN_VENT", "Tìm Ống Thông Gió sang Map 2 [G]", 1));
        activeMissionIndex = 0;
        tutorialStep = 0;
        ApplyWebQuestOverrides();
    }

    private void ApplyWebQuestOverrides()
    {
        bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP1");
        bool canShowLiveToast = Time.timeSinceLevelLoad > 0.6f;

        for (int i = 0; i < missions.Count; i++)
        {
            MissionState m = missions[i];
            if (m == null) continue;
            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride(m.missionKey, out string t, out int c))
            {
                if (!string.IsNullOrEmpty(t)) m.title = t;
                if (c > 0) m.targetCount = c;
            }

            bool isForced = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted(m.missionKey);
            if (isForced)
            {
                bool newlyCompleted = !m.isCompleted;
                m.forcedByWeb = true;
                m.currentCount = m.targetCount;
                m.isCompleted = true;

                if (m.missionKey == "MS_ROOM1_EXPLORE")
                {
                    tutorialStep = TOTAL_TUTORIAL_STEPS;
                    ActiveTutorialStepLock = -1;
                }
                else if (m.missionKey == "MS_ROOM1_FIND_SYRINGE")
                {
                    hasSyringeCollected = true;
                }
                else if (m.missionKey == "MS_ROOM1_CLEAR_ANTS")
                {
                    antsKilledCount = Mathf.Max(antsKilledCount, m.targetCount);
                    for (int a = 0; a < map1Ants.Count; a++)
                    {
                        if (map1Ants[a] != null) map1Ants[a].gameObject.SetActive(false);
                    }
                }
                else if (m.missionKey == "MS_ROOM1_GATHER_CRAFT")
                {
                    hasToolCrafted = true;
                    if (InventoryManager.Instance != null
                        && !InventoryManager.Instance.HasItem("stone_hammer", 1)
                        && !InventoryManager.Instance.isHammerEquipped)
                    {
                        InventoryManager.Instance.AddItemById("stone_hammer", 1);
                    }
                }
                else if (m.missionKey == "MS_ROOM1_KILL_BOSS")
                {
                    bossKilled = true;
                    if (map1BossBeetle != null) map1BossBeetle.gameObject.SetActive(false);
                }

                if (newlyCompleted && canShowLiveToast)
                {
                    GameAudioManager.PlayMissionComplete();
                    ItemPickup.ShowToast($"✅ Hoàn thành nhiệm vụ: {m.title}!");
                }
            }
            else if (m.forcedByWeb)
            {
                // Admin bỏ tích hoàn thành trên Web -> khôi phục trạng thái nhiệm vụ để test lại trực tiếp
                m.forcedByWeb = false;
                m.isCompleted = false;
                m.currentCount = 0;
                questFullyCompleted = false;
                sessionQuestCompleted = false;

                if (m.missionKey == "MS_ROOM1_EXPLORE") tutorialStep = 0;
                else if (m.missionKey == "MS_ROOM1_FIND_SYRINGE") hasSyringeCollected = false;
                else if (m.missionKey == "MS_ROOM1_CLEAR_ANTS") { antsKilledCount = 0; antsSpawnedForMission = false; }
                else if (m.missionKey == "MS_ROOM1_GATHER_CRAFT") hasToolCrafted = false;
                else if (m.missionKey == "MS_ROOM1_KILL_BOSS") { bossKilled = false; bossSpawnedForMission = false; }
            }

            if (m.currentCount >= m.targetCount) m.isCompleted = true;
        }

        activeMissionIndex = 0;
        while (activeMissionIndex < missions.Count && missions[activeMissionIndex].isCompleted)
        {
            activeMissionIndex++;
        }

        if (activeMissionIndex >= missions.Count || wholeMapForced)
        {
            bool wasCompleted = questFullyCompleted;
            questFullyCompleted = true;
            sessionQuestCompleted = true;
            ActiveTutorialStepLock = -1;
            if (map1BossBeetle != null) map1BossBeetle.gameObject.SetActive(false);
            if (!wasCompleted && canShowLiveToast)
            {
                ItemPickup.ShowToast("🏆 Hoàn thành toàn bộ nhiệm vụ Map 1! Đến Cửa Gió bấm [G] sang Map 2!");
            }
        }
        else
        {
            questFullyCompleted = false;
            ActiveTutorialStepLock = (activeMissionIndex == 0 && missions.Count > 0 && !missions[0].isCompleted) ? tutorialStep : -1;
            SyncEnemyVisibilityForCurrentMission(showSpawnToast: canShowLiveToast);
        }
    }

    private void CompleteActiveAndAdvance(string toastMsg)
    {
        if (activeMissionIndex < 0 || activeMissionIndex >= missions.Count) return;

        MissionState cur = missions[activeMissionIndex];
        if (!cur.isCompleted)
        {
            cur.currentCount = cur.targetCount;
            cur.isCompleted = true;
            GameAudioManager.PlayMissionComplete();
            if (!string.IsNullOrEmpty(toastMsg))
            {
                ItemPickup.ShowToast(toastMsg);
            }
        }

        activeMissionIndex++;
        CheckAutoCompleteNext();
    }

    private void CheckAutoCompleteNext()
    {
        while (activeMissionIndex < missions.Count)
        {
            MissionState next = missions[activeMissionIndex];
            if (next.missionKey == "MS_ROOM1_FIND_SYRINGE" && hasSyringeCollected)
            {
                next.currentCount = next.targetCount;
                next.isCompleted = true;
                activeMissionIndex++;
                continue;
            }
            if (next.missionKey == "MS_ROOM1_CLEAR_ANTS")
            {
                next.currentCount = Mathf.Min(next.targetCount, antsKilledCount);
                if (next.currentCount >= next.targetCount)
                {
                    next.isCompleted = true;
                    activeMissionIndex++;
                    continue;
                }
            }
            if (next.missionKey == "MS_ROOM1_GATHER_CRAFT" && hasToolCrafted)
            {
                next.currentCount = next.targetCount;
                next.isCompleted = true;
                activeMissionIndex++;
                continue;
            }
            if (next.missionKey == "MS_ROOM1_KILL_BOSS" && bossKilled)
            {
                next.currentCount = next.targetCount;
                next.isCompleted = true;
                activeMissionIndex++;
                continue;
            }
            break;
        }

        if (activeMissionIndex == 5 && !missions[5].isCompleted)
        {
            ItemPickup.ShowToast("🌀 Đã hạ Boss! Hãy tìm Cửa Ống Thông Gió cuối phòng và bấm [G] sang Map 2!");
        }

        SyncEnemyVisibilityForCurrentMission(showSpawnToast: true);
    }

    private void SyncWithExistingInventory()
    {
        InventoryManager inv = InventoryManager.Instance;
        if (inv == null) return;

        for (int i = 0; i < inv.items.Count; i++)
        {
            var slot = inv.items[i];
            if (slot.itemId == "health_syringe" && slot.quantity > 0)
                hasSyringeCollected = true;
            if ((slot.itemId == "ladder" || slot.itemId == "stone_hammer" || slot.itemId == "poison_thorn_spear") && slot.quantity > 0)
                hasToolCrafted = true;
        }
    }

    private void HandleItemAdded(string itemId, int qty)
    {
        if (questFullyCompleted) return;
        if (Time.timeSinceLevelLoad < 0.8f) return; // Bỏ qua vật phẩm khởi tạo đầu game

        if (itemId == "health_syringe")
        {
            if (activeMissionIndex == 1)
            {
                hasSyringeCollected = true;
                CompleteActiveAndAdvance("✔ Xong nhiệm vụ 2! Tiếp theo: Hạ 2 Quái Kiến lấy nguyên liệu Búa Đá.");
            }
        }
    }

    private void HandleItemCrafted(string itemId, int qty)
    {
        if (questFullyCompleted) return;

        if (itemId == "stone_hammer" || itemId == "ladder" || itemId == "poison_thorn_spear")
        {
            hasToolCrafted = true;
            if (activeMissionIndex == 3)
            {
                CompleteActiveAndAdvance("✔ Đã chế tạo Búa Đá! Tiếp theo: Hạ Boss Bọ Cánh Cứng!");
            }
        }
    }

    private void HandleEnemyKilled(EnemyAI enemy)
    {
        if (questFullyCompleted || enemy == null) return;

        if (enemy.species == EnemyAI.EnemySpecies.Ant)
        {
            if (enemy.GetComponent<ProjectShrink.Enemies.QuestSpawnedEnemyTag>() == null)
            {
                antsKilledCount++;
                if (activeMissionIndex == 2)
                {
                    MissionState m = missions[2];
                    m.currentCount = Mathf.Min(m.targetCount, antsKilledCount);
                    if (m.currentCount >= m.targetCount)
                    {
                        CompleteActiveAndAdvance("✔ Đã hạ 2 Quái Kiến! Hãy nhặt Đá, Gậy, Dây Thừng và bấm [C] chế tạo Búa Đá.");
                    }
                    else
                    {
                        ItemPickup.ShowToast($"⚔️ Đã hạ Quái Kiến ({m.currentCount}/{m.targetCount})! Nhớ nhặt nguyên liệu rơi ra.");
                    }
                }
            }
        }
        else if (enemy == map1BossBeetle ||
                 (map1BossBeetle == null && enemy.species == EnemyAI.EnemySpecies.Beetle && enemy.GetComponent<ProjectShrink.Enemies.QuestSpawnedEnemyTag>() == null))
        {
            bossKilled = true;
            if (activeMissionIndex == 4)
            {
                CompleteActiveAndAdvance("👑 ĐÃ HẠ BOSS BỌ CÁNH CỨNG! Hãy tìm Ống Thông Gió để sang Map 2 [G]!");
            }
        }
    }

    void Update()
    {
        if (InputCompat.GetKeyDown(KeyCode.F9))
        {
            ResetQuestForTesting();
            return;
        }

        // Nhiệm vụ 1: Hướng dẫn từng bước tương tác (A -> D -> W -> S -> Space -> Đánh -> Túi -> Chế tạo)
        if (activeMissionIndex == 0 && !missions[0].isCompleted)
        {
            ActiveTutorialStepLock = tutorialStep;
            UpdateTutorialStep();
            return;
        }
        else
        {
            ActiveTutorialStepLock = -1;
        }

        if (InputCompat.GetKeyDown(KeyCode.O))
        {
            showTracker = !showTracker;
            if (showTracker) GameAudioManager.PlayUiOpen();
            else GameAudioManager.PlayUiClose();
        }
        if (InputCompat.GetKeyDown(KeyCode.F10))
        {
            showQuickHelp = !showQuickHelp;
            if (showQuickHelp) GameAudioManager.PlayUiOpen();
            else GameAudioManager.PlayUiClose();
        }
    }

    private void UpdateTutorialStep()
    {
        if (Time.time - lastStepAdvanceTime < 0.25f) return;

        bool stepDone = false;
        switch (tutorialStep)
        {
            case 0: // Nhấn A
                stepDone = InputCompat.GetKeyDown(KeyCode.A) || InputCompat.GetKey(KeyCode.A);
                break;
            case 1: // Nhấn D
                stepDone = InputCompat.GetKeyDown(KeyCode.D) || InputCompat.GetKey(KeyCode.D);
                break;
            case 2: // Nhấn W
                stepDone = InputCompat.GetKeyDown(KeyCode.W) || InputCompat.GetKey(KeyCode.W);
                break;
            case 3: // Nhấn S
                stepDone = InputCompat.GetKeyDown(KeyCode.S) || InputCompat.GetKey(KeyCode.S);
                break;
            case 4: // Nhấn Space để Nhảy
                stepDone = InputCompat.GetKeyDown(KeyCode.Space);
                break;
            case 5: // Nhấn Chuột Trái hoặc J để Đánh
                stepDone = InputCompat.GetMouseButtonDown(0) || InputCompat.GetKeyDown(KeyCode.J);
                break;
            case 6: // Nhấn B hoặc Tab để Mở Túi Đồ
                stepDone = InputCompat.GetKeyDown(KeyCode.B) || InputCompat.GetKeyDown(KeyCode.Tab);
                break;
            case 7: // Nhấn C để Mở Bàn Chế Tạo
                stepDone = InputCompat.GetKeyDown(KeyCode.C);
                break;
        }

        if (stepDone)
        {
            lastStepAdvanceTime = Time.time;
            tutorialStep++;
            missions[0].currentCount = tutorialStep;

            if (tutorialStep >= TOTAL_TUTORIAL_STEPS)
            {
                ActiveTutorialStepLock = -1;
                CompleteActiveAndAdvance("✔ Xong nhiệm vụ 1! Tiếp theo: Nhặt Ống Tiêm Hồi Máu [E].");
            }
            else
            {
                ActiveTutorialStepLock = tutorialStep;
            }
        }
    }

    private string GetCurrentTutorialInstruction()
    {
        switch (tutorialStep)
        {
            case 0: return "Nhấn phím <color=#ffe066>[A]</color> để di chuyển sang TRÁI";
            case 1: return "Tốt lắm! Nhấn phím <color=#ffe066>[D]</color> để di chuyển sang PHẢI";
            case 2: return "Nhấn phím <color=#ffe066>[W]</color> để đi TIẾN lên";
            case 3: return "Nhấn phím <color=#ffe066>[S]</color> để đi LÙI lại";
            case 4: return "Nhấn phím <color=#ffe066>[Space]</color> để NHẢY lên";
            case 5: return "Nhấn <color=#ffe066>[Chuột Trái]</color> hoặc <color=#ffe066>[J]</color> để TẤN CÔNG";
            case 6: return "Nhấn phím <color=#ffe066>[B]</color> hoặc <color=#ffe066>[Tab]</color> để MỞ TÚI ĐỒ";
            case 7: return "Nhấn phím <color=#ffe066>[C]</color> để MỞ BÀN CHẾ TẠO";
            default: return "Hoàn thành hướng dẫn!";
        }
    }

    private void ResetQuestForTesting()
    {
        sessionQuestCompleted = false;
        PlayerPrefs.DeleteKey(PREFS_KEY_COMPLETED);
        PlayerPrefs.Save();
        questFullyCompleted = false;
        hasSyringeCollected = false;
        hasToolCrafted = false;
        antsKilledCount = 0;
        bossKilled = false;
        antsSpawnedForMission = false;
        bossSpawnedForMission = false;
        lastStepAdvanceTime = -1f;
        InitMissions();
        ActiveTutorialStepLock = 0;
        for (int i = 0; i < map1Ants.Count; i++)
        {
            if (map1Ants[i] != null) map1Ants[i].gameObject.SetActive(false);
        }
        if (map1BossBeetle != null) map1BossBeetle.gameObject.SetActive(false);
        ItemPickup.ShowToast("🔄 Đã reset nhiệm vụ Map 1!");
    }

    private void EnsureStyles()
    {
        if (headerStyle != null) return;

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        headerStyle.normal.textColor = new Color(0.45f, 0.90f, 1f);

        missionCurrentStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            wordWrap = false
        };
        missionCurrentStyle.normal.textColor = new Color(1f, 0.86f, 0.28f, 1f);

        missionDoneStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Italic,
            wordWrap = false
        };
        missionDoneStyle.normal.textColor = new Color(0.52f, 0.78f, 0.56f, 0.48f);

        missionLockedStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Normal,
            wordWrap = false
        };
        missionLockedStyle.normal.textColor = new Color(0.76f, 0.80f, 0.85f, 0.68f);

        hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 9,
            fontStyle = FontStyle.Italic
        };
        hintStyle.normal.textColor = new Color(0.68f, 0.75f, 0.82f, 0.85f);

        tutTitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        tutTitleStyle.normal.textColor = new Color(0.45f, 0.92f, 1f);

        tutStepStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            richText = true
        };
        tutStepStyle.normal.textColor = Color.white;

        tutSubStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.MiddleCenter
        };
        tutSubStyle.normal.textColor = new Color(0.72f, 0.80f, 0.88f);
    }

    void OnGUI()
    {
        bool isInvOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
        bool isOtherModalOpen =
            (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen;
        if (isOtherModalOpen) return;
        bool isDoingTutorial = (activeMissionIndex == 0 && missions.Count > 0 && !missions[0].isCompleted);
        if (isInvOpen && !isDoingTutorial) return;
        EnsureStyles();

        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float virtualW, out float virtualH);

        // 1. Bảng Nhiệm Vụ Góc Trên Phải: tự động ẩn từng nhiệm vụ đã xong và ẩn toàn bộ bảng khi hoàn thành hết
        int doneCount = 0;
        for (int i = 0; i < missions.Count; i++) if (missions[i].isCompleted) doneCount++;
        int incompleteCount = missions.Count - doneCount;

        if (!isInvOpen && incompleteCount > 0 && !questFullyCompleted)
        {
            if (showTracker)
            {
                float w = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
                float rowH = ProjectShrink.UI.GameHudTheme.QuestRowHeight;
                float h = 40f + incompleteCount * rowH + 26f;
                float x = virtualW - w - 12f;
                float topY = 10f;

                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, topY, w, h), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.88f);

                GUI.Label(new Rect(x + 10f, topY + 6f, w - 76f, 20f), $"NHIỆM VỤ MAP 1 ({doneCount}/{missions.Count})", ProjectShrink.UI.GameHudTheme.HeaderStyle);
                if (GUI.Button(new Rect(x + w - 64f, topY + 6f, 28f, 18f), "?", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showQuickHelp = !showQuickHelp;
                if (GUI.Button(new Rect(x + w - 34f, topY + 6f, 28f, 18f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showTracker = false;

                float progress01 = missions.Count > 0 ? (float)doneCount / missions.Count : 0f;
                ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(x + 10f, topY + 29f, w - 18f, 5f), progress01, ProjectShrink.UI.GameHudTheme.AccentEmerald);

                float y = topY + 38f;
                for (int i = 0; i < missions.Count; i++)
                {
                    MissionState m = missions[i];
                    if (m.isCompleted) continue; // Tự động ẩn nhiệm vụ đã hoàn thành

                    bool isCurrent = (i == activeMissionIndex);
                    if (isCurrent)
                    {
                        ProjectShrink.UI.GameHudTheme.DrawActiveRowHighlight(new Rect(x + 6f, y, w - 12f, rowH));
                    }

                    string prefix = isCurrent ? "▶ " : "• ";
                    GUIStyle style = isCurrent
                        ? ProjectShrink.UI.GameHudTheme.TaskActiveStyle
                        : ProjectShrink.UI.GameHudTheme.TaskLockedStyle;

                    string progress = m.targetCount > 1 ? $" ({m.currentCount}/{m.targetCount})" : "";
                    GUI.Label(new Rect(x + 10f, y, w - 16f, rowH), $"{prefix}{i + 1}. {m.title}{progress}", style);
                    y += rowH;
                }

                GUI.Label(new Rect(x + 10f, y + 3f, w - 16f, 18f), "[O] Ẩn nhiệm vụ  •  [?] Phím tắt", ProjectShrink.UI.GameHudTheme.FooterStyle);
            }
            else
            {
                Rect pillRect = new Rect(virtualW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, 10f, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                ProjectShrink.UI.GameHudTheme.DrawCard(pillRect, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
                if (GUI.Button(pillRect, $"📋 Nhiệm Vụ Map 1 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showTracker = true;
            }
        }

        // 2. Bảng Hướng Dẫn Từng Bước (hiện gọn ở trên giữa khi đang làm Nhiệm vụ 1)
        if (isDoingTutorial)
        {
            float tw = 296f;
            float th = 80f;
            float tx = (virtualW - tw) * 0.5f;
            float ty = 10f;

            ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(tx, ty, tw, th), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.92f);
            GUI.Label(new Rect(tx + 10f, ty + 6f, tw - 20f, 18f), $"HƯỚNG DẪN TÂN THỦ (Bước {tutorialStep + 1}/{TOTAL_TUTORIAL_STEPS})", tutTitleStyle);
            GUI.Label(new Rect(tx + 10f, ty + 24f, tw - 20f, 34f), GetCurrentTutorialInstruction(), tutStepStyle);
            GUI.Label(new Rect(tx + 10f, ty + 59f, tw - 20f, 16f), "Làm theo hướng dẫn trên để hoàn thành NV 1", tutSubStyle);
        }

        // Bảng phím tắt tham khảo khi bấm [?] hoặc F10
        if (showQuickHelp)
        {
            float hw = 270f;
            float hh = 115f;
            float hx = (virtualW - hw) * 0.5f;
            float hy = (virtualH - hh) * 0.5f;
            ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(hx, hy, hw, hh), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.95f);
            GUI.Label(new Rect(hx + 10f, hy + 8f, hw - 20f, 18f), "PHÍM TẮT ĐIỀU KHIỂN", tutTitleStyle);
            GUI.Label(new Rect(hx + 12f, hy + 28f, hw - 24f, 65f),
                "• W/A/S/D: Di chuyển | Shift: Chạy | Space: Nhảy\n" +
                "• Chuột trái / J / K: Đánh quái\n" +
                "• E: Nhặt đồ | F: Mở Keypad | G: Vào Cửa Gió\n" +
                "• B / Tab: Túi đồ | C: Chế tạo | H: Hồi máu | O: Ẩn NV", tutSubStyle);
            if (GUI.Button(new Rect(hx + (hw - 80f) * 0.5f, hy + hh - 24f, 80f, 18f), "Đóng", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                showQuickHelp = false;
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }
}
