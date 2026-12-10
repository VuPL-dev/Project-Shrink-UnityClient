using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Quản lý Hệ Thống Nhiệm Vụ Cốt Truyện Map 2 (QUEST_MAIN_MAP2 - ROOM_02_VENTILATION - Bạn 3):
/// 1. MS_ROOM2_CRAFT_TORCH  (COLLECT_ITEM) : Thắp sáng đường ống — torch x1 (nhặt coal + stick để chế tạo Đuốc Phát Sáng)
/// 2. MS_ROOM2_CLEAR_BEETLES (KILL_ENEMY)  : Dọn ổ Bọ Cánh Cứng Độc — Beetle x3 (chắn ngã ba ống, rơi spider_silk)
/// 3. MS_ROOM2_STOP_FAN      (PUZZLE)      : Ngắt nguồn Quạt Thông Gió — Circuit: tìm hộp điện ở nhánh ống bên, nối mạch tắt quạt
/// 4. MS_ROOM2_ESCAPE_VENT   (EXPLORE_SCENE): Vượt qua họng quạt sang Map 3 — Đi qua cánh quạt đã dừng để vào cửa thoát Map 2
/// - Hiển thị bảng HUD Objective Tracker trực quan góc trái màn hình + chỉ dẫn mục tiêu 3D.
/// - Tự động đồng bộ với Backend (/api/v1/game/quests & /api/v1/game/save) khi hoàn thành mỗi Mission.
/// </summary>
public class Map2QuestManager : MonoBehaviour
{
    public static Map2QuestManager Instance { get; private set; }

    [Serializable]
    public class MissionEntry
    {
        public int orderIndex;
        public string missionKey;
        public string title;
        public string missionType;
        public string targetItemId;
        public string detailText;
        public int currentCount;
        public int targetCount;
        public bool isCompleted;
        public bool forcedByWeb;
    }

    [Header("Thông Tin Quest Map 2 (ROOM_02_VENTILATION)")]
    public string sceneKey = "ROOM_02_VENTILATION";
    public string questKey = "QUEST_MAIN_MAP2";
    public string questTitle = "Map 2: Hệ Thống Ống Thông Gió";
    public List<MissionEntry> missions = new List<MissionEntry>();
    public bool isQuestCompleted = false;
    public bool showHudTracker = true;

    [Header("Vị Trí Cửa Thoát Sang Map 3 (Sau Cánh Quạt)")]
    public Vector3 map3ExitPos = new Vector3(1.65f, 0.0467f, 3.36f);
    public float exitInteractRange = 0.28f;

    private readonly List<EnemyAI> trackedMap2Beetles = new List<EnemyAI>();
    private readonly HashSet<int> countedDeadBeetleIds = new HashSet<int>();
    private int initialBaselineTorchCount = 0;
    private bool baselineRecorded = false;
    private float questCompletedTimestamp = -10f;
    private bool showVictoryPopup = false;

    private Renderer exitDoorStatusLed;
    private Light exitDoorLight;
    private Material doorLockedMat;
    private Material doorUnlockedMat;
    private Camera cachedCam;

    private GUIStyle panelTitleStyle;
    private GUIStyle missionTitleStyle;
    private GUIStyle missionCountStyle;
    private GUIStyle hintBoxStyle;
    private GUIStyle bannerStyle;
    private GUIStyle btnStyle;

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
        if (!string.Equals(scene.name, "room2", StringComparison.OrdinalIgnoreCase)) return;
        if (Instance != null || FindAnyObjectByType<Map2QuestManager>() != null) return;

        GameObject go = new GameObject("Map2_Quest_Bootstrap");
        go.AddComponent<Map2QuestManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        InitializeMap2Missions();
    }

    void OnEnable()
    {
        EnemyAI.OnEnemyKilled += HandleAnyMap2EnemyKilled;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
    }

    void OnDisable()
    {
        EnemyAI.OnEnemyKilled -= HandleAnyMap2EnemyKilled;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
    }

    private void HandleAnyMap2EnemyKilled(EnemyAI enemy)
    {
        if (enemy == null) return;
        if (!string.Equals(SceneManager.GetActiveScene().name, "room2", StringComparison.OrdinalIgnoreCase)) return;
        if (missions.Count < 2) return;
        MissionEntry m2 = missions[1];
        if (m2.isCompleted) return;

        int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(enemy);
        if (!countedDeadBeetleIds.Add(id)) return;

        m2.currentCount = Mathf.Min(m2.targetCount, countedDeadBeetleIds.Count);
        if (m2.currentCount >= m2.targetCount)
        {
            m2.isCompleted = true;
            GameAudioManager.PlayMissionComplete();
            ItemPickup.ShowToast("✅ Hoàn thành Nhiệm vụ 2 [MS_ROOM2_CLEAR_BEETLES]: Đã dọn sạch ổ Bọ Cánh Cứng Độc (3/3)!");
            SaveMissionProgressToBackend("MS_ROOM2_CLEAR_BEETLES", "Room2_Beetles_Cleared");
        }
        else
        {
            ItemPickup.ShowToast($"⚔️ [MS_ROOM2_CLEAR_BEETLES] Đã tiêu diệt Bọ Cánh Cứng Độc: {m2.currentCount}/{m2.targetCount}!");
        }
    }

    void Start()
    {
        if (exitDoorStatusLed == null)
        {
            BuildMap3ExitDoorVisuals(transform, map3ExitPos);
        }
        StartCoroutine(FetchMap2QuestFromBackendRoutine());
    }

    public void InitializeMap2Missions()
    {
        missions.Clear();

        missions.Add(new MissionEntry
        {
            orderIndex = 1,
            missionKey = "MS_ROOM2_CRAFT_TORCH",
            title = "1. Chế tạo Đuốc thắp sáng",
            missionType = "COLLECT_ITEM",
            targetItemId = "torch",
            detailText = "Nhặt Than + Cành Cây -> Bấm [C] chế Đuốc",
            currentCount = 0,
            targetCount = 1,
            isCompleted = false
        });

        missions.Add(new MissionEntry
        {
            orderIndex = 2,
            missionKey = "MS_ROOM2_CLEAR_BEETLES",
            title = "2. Diệt 3 Bọ Cánh Cứng",
            missionType = "KILL_ENEMY",
            targetItemId = "Beetle",
            detailText = "Đánh hạ 3 Bọ Cánh Cứng Độc trong ống",
            currentCount = 0,
            targetCount = 3,
            isCompleted = false
        });

        missions.Add(new MissionEntry
        {
            orderIndex = 3,
            missionKey = "MS_ROOM2_STOP_FAN",
            title = "3. Nối mạch tắt Quạt Gió",
            missionType = "PUZZLE",
            targetItemId = "PUZZLE_ROOM2_FAN_CIRCUIT",
            detailText = "Tới Hộp Điện cạnh quạt -> Bấm [E] nối dây",
            currentCount = 0,
            targetCount = 1,
            isCompleted = false
        });

        missions.Add(new MissionEntry
        {
            orderIndex = 4,
            missionKey = "MS_ROOM2_ESCAPE_VENT",
            title = "4. Qua quạt tới Cửa Map 3",
            missionType = "EXPLORE_SCENE",
            targetItemId = "ROOM_03_STORAGE_LAB",
            detailText = "Đi xuyên qua quạt tới Cửa Thoát cuối ống",
            currentCount = 0,
            targetCount = 1,
            isCompleted = false
        });

        ApplyWebQuestOverrides();
    }

    public void ApplyWebQuestOverrides()
    {
        if (missions == null) return;
        bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP2");
        bool canShowLiveToast = Time.timeSinceLevelLoad > 0.6f;

        foreach (var m in missions)
        {
            if (m == null || string.IsNullOrEmpty(m.missionKey)) continue;
            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride(m.missionKey, out string webTitle, out int webCount))
            {
                if (webCount > 0)
                    m.targetCount = webCount;
                if (!string.IsNullOrEmpty(webTitle))
                    m.title = webTitle;
            }

            bool isForced = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted(m.missionKey);
            if (isForced)
            {
                bool newlyCompleted = !m.isCompleted;
                m.forcedByWeb = true;
                m.currentCount = m.targetCount;
                m.isCompleted = true;

                if (m.missionKey == "MS_ROOM2_CRAFT_TORCH")
                {
                    if (InventoryManager.Instance != null
                        && !InventoryManager.Instance.HasItem("torch", 1)
                        && !InventoryManager.Instance.isTorchEquipped)
                    {
                        InventoryManager.Instance.AddItemById("torch", 1);
                    }
                }
                else if (m.missionKey == "MS_ROOM2_CLEAR_BEETLES")
                {
                    for (int b = 0; b < trackedMap2Beetles.Count; b++)
                    {
                        if (trackedMap2Beetles[b] != null) trackedMap2Beetles[b].gameObject.SetActive(false);
                    }
                }
                else if (m.missionKey == "MS_ROOM2_STOP_FAN")
                {
                    if (FanHazard.Instance != null && !FanHazard.Instance.IsStopped)
                    {
                        FanHazard.Instance.StopFan();
                    }
                    if (exitDoorStatusLed != null && doorUnlockedMat != null)
                        exitDoorStatusLed.sharedMaterial = doorUnlockedMat;
                    if (exitDoorLight != null)
                    {
                        exitDoorLight.color = new Color(0.20f, 1f, 0.48f);
                        exitDoorLight.intensity = 1.35f;
                    }
                }
                else if (m.missionKey == "MS_ROOM2_ESCAPE_VENT")
                {
                    isQuestCompleted = true;
                }

                if (newlyCompleted && canShowLiveToast)
                {
                    GameAudioManager.PlayMissionComplete();
                    ItemPickup.ShowToast($"✅ Hoàn thành nhiệm vụ: {m.title}!");
                }
            }
            else if (m.forcedByWeb)
            {
                m.forcedByWeb = false;
                m.isCompleted = false;
                m.currentCount = 0;
                isQuestCompleted = false;
            }
        }

        bool allDone = missions.Count > 0;
        for (int i = 0; i < missions.Count; i++)
        {
            if (!missions[i].isCompleted) { allDone = false; break; }
        }

        if (wholeMapForced || allDone)
        {
            isQuestCompleted = true;
            if (FanHazard.Instance != null && !FanHazard.Instance.IsStopped)
                FanHazard.Instance.StopFan();
            if (exitDoorStatusLed != null && doorUnlockedMat != null)
                exitDoorStatusLed.sharedMaterial = doorUnlockedMat;
        }
    }

    public void RegisterMap2Beetle(EnemyAI beetle)
    {
        if (beetle != null && !trackedMap2Beetles.Contains(beetle))
        {
            trackedMap2Beetles.Add(beetle);
        }
    }

    public void BuildMap3ExitDoorVisuals(Transform parent, Vector3 exitPos)
    {
        map3ExitPos = exitPos;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material frameMat = new Material(sh) { color = new Color(0.24f, 0.28f, 0.34f) };
        if (frameMat.HasProperty("_Metallic")) frameMat.SetFloat("_Metallic", 0.85f);
        if (frameMat.HasProperty("_Smoothness")) frameMat.SetFloat("_Smoothness", 0.60f);

        Material hatchMat = new Material(sh) { color = new Color(0.14f, 0.18f, 0.22f) };
        doorLockedMat = new Material(sh) { color = new Color(1f, 0.22f, 0.18f) };
        if (doorLockedMat.HasProperty("_EmissionColor"))
        {
            doorLockedMat.EnableKeyword("_EMISSION");
            doorLockedMat.SetColor("_EmissionColor", new Color(2.5f, 0.25f, 0.18f));
        }

        doorUnlockedMat = new Material(sh) { color = new Color(0.18f, 1f, 0.45f) };
        if (doorUnlockedMat.HasProperty("_EmissionColor"))
        {
            doorUnlockedMat.EnableKeyword("_EMISSION");
            doorUnlockedMat.SetColor("_EmissionColor", new Color(0.25f, 2.6f, 0.65f));
        }

        GameObject doorRoot = new GameObject("Map2_To_Map3_ExitDoor");
        if (parent != null) doorRoot.transform.SetParent(parent, false);
        doorRoot.transform.position = exitPos;

        // Khung cửa thoát sang Map 3 ở cuối ống thông gió
        CreateSimpleBox("ExitFrameOuter", doorRoot.transform, new Vector3(0f, 0.085f, 0f), new Vector3(0.22f, 0.175f, 0.016f), frameMat);
        CreateSimpleBox("ExitHatchCavity", doorRoot.transform, new Vector3(0f, 0.085f, -0.004f), new Vector3(0.18f, 0.145f, 0.008f), hatchMat);

        GameObject led = CreateSimpleBox("ExitDoorStatusBar", doorRoot.transform, new Vector3(0f, 0.162f, -0.008f), new Vector3(0.14f, 0.012f, 0.010f), doorLockedMat);
        exitDoorStatusLed = led.GetComponent<Renderer>();

        GameObject lGo = new GameObject("ExitDoorPointLight");
        lGo.transform.SetParent(doorRoot.transform, false);
        lGo.transform.localPosition = new Vector3(0f, 0.10f, -0.05f);
        exitDoorLight = lGo.AddComponent<Light>();
        exitDoorLight.type = LightType.Point;
        exitDoorLight.color = new Color(1f, 0.25f, 0.20f);
        exitDoorLight.intensity = 1.1f;
        exitDoorLight.range = 0.45f;
        exitDoorLight.shadows = LightShadows.None;
    }

    private static GameObject CreateSimpleBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        Collider c = go.GetComponent<Collider>();
        if (c != null) { c.enabled = false; Destroy(c); }
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return go;
    }

    void Update()
    {
        if (SceneManager.GetActiveScene().name != "room2") return;

        // Phím [J] bật/tắt nhanh bảng HUD Nhiệm Vụ Map 2
        if (InputCompat.GetKeyDown(KeyCode.O))
        {
            showHudTracker = !showHudTracker;
            if (showHudTracker) GameAudioManager.PlayUiOpen();
            else GameAudioManager.PlayUiClose();
        }

        // 1. Kiểm tra Mission 1: MS_ROOM2_CRAFT_TORCH (Chế tạo hoặc cầm Đuốc Phát Sáng torch x1)
        CheckMission1Torch();

        // 2. Kiểm tra Mission 2: MS_ROOM2_CLEAR_BEETLES (Tiêu diệt 3 Bọ Cánh Cứng Độc)
        CheckMission2Beetles();

        // 3. Kiểm tra Mission 3: MS_ROOM2_STOP_FAN (Ngắt nguồn Quạt Thông Gió qua CircuitUI)
        if (FanHazard.Instance != null && FanHazard.Instance.IsStopped)
        {
            NotifyFanStopped();
        }

        // 4. Kiểm tra bấm phím [E] hoặc [G] tại Cửa Thoát Map 3 (không tự động mở bảng khi chỉ đi tới gần)
        if (PlayerController.Instance != null && !showVictoryPopup)
        {
            float distToExit = Vector3.Distance(
                new Vector3(PlayerController.Instance.transform.position.x, 0f, PlayerController.Instance.transform.position.z),
                new Vector3(map3ExitPos.x, 0f, map3ExitPos.z)
            );
            if (distToExit <= 0.35f && (InputCompat.GetKeyDown(KeyCode.E) || InputCompat.GetKeyDown(KeyCode.G)))
            {
                if (!ArePrerequisiteMissionsDone())
                {
                    ItemPickup.ShowToast("🔒 Cần hoàn thành đủ Nhiệm vụ 1, 2, 3 trước khi mở Cửa sang Map 3!");
                }
                else
                {
                    if (!isQuestCompleted)
                    {
                        TriggerEscapeToMap3Completed();
                    }
                    else
                    {
                        showVictoryPopup = true;
                    }
                }
            }
        }
    }

    private bool ArePrerequisiteMissionsDone()
    {
        if (missions.Count < 3) return false;
        bool fanOk = FanHazard.Instance == null || FanHazard.Instance.IsStopped;
        return missions[0].isCompleted && missions[1].isCompleted && missions[2].isCompleted && fanOk;
    }

    private void CheckMission1Torch()
    {
        MissionEntry m1 = missions[0];
        if (m1.isCompleted) return;

        InventoryManager inv = InventoryManager.Instance;
        if (inv == null) return;

        if (!baselineRecorded)
        {
            baselineRecorded = true;
            initialBaselineTorchCount = inv.GetItemCount("torch");
        }

        int currentTorch = inv.GetItemCount("torch");
        if (inv.isTorchEquipped || currentTorch > initialBaselineTorchCount || (currentTorch >= 1 && initialBaselineTorchCount == 0))
        {
            NotifyTorchCraftedOrEquipped();
        }
    }

    public void NotifyTorchCraftedOrEquipped()
    {
        if (missions.Count < 1) return;
        MissionEntry m1 = missions[0];
        if (m1.isCompleted) return;

        m1.currentCount = 1;
        m1.isCompleted = true;
        GameAudioManager.PlayMissionComplete();
        ItemPickup.ShowToast("✅ Hoàn thành Nhiệm vụ 1 [MS_ROOM2_CRAFT_TORCH]: Thắp sáng đường ống (1/1)!");
        SaveMissionProgressToBackend("MS_ROOM2_CRAFT_TORCH", "Room2_Torch_Lit");
    }

    private void CheckMission2Beetles()
    {
        if (missions.Count < 2) return;
        MissionEntry m2 = missions[1];
        if (m2.isCompleted) return;

        int newlyDead = 0;
        for (int i = 0; i < trackedMap2Beetles.Count; i++)
        {
            EnemyAI b = trackedMap2Beetles[i];
            if (b == null || b.currentHealth <= 0f)
            {
                int key = b != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b) : -(i + 1);
                if (countedDeadBeetleIds.Add(key))
                {
                    newlyDead++;
                }
            }
        }

        if (newlyDead > 0)
        {
            m2.currentCount = Mathf.Min(m2.targetCount, m2.currentCount + newlyDead);
            if (m2.currentCount >= m2.targetCount)
            {
                m2.currentCount = m2.targetCount;
                m2.isCompleted = true;
                ItemPickup.ShowToast("✅ Hoàn thành Nhiệm vụ 2 [MS_ROOM2_CLEAR_BEETLES]: Đã dọn sạch ổ Bọ Cánh Cứng Độc (3/3)!");
                SaveMissionProgressToBackend("MS_ROOM2_CLEAR_BEETLES", "Room2_Beetles_Cleared");
            }
            else
            {
                ItemPickup.ShowToast($"⚔️ [MS_ROOM2_CLEAR_BEETLES] Đã tiêu diệt Bọ Cánh Cứng Độc: {m2.currentCount}/{m2.targetCount}!");
            }
        }
    }

    public void NotifyFanStopped()
    {
        if (missions.Count < 3) return;
        MissionEntry m3 = missions[2];
        if (m3.isCompleted) return;

        m3.currentCount = 1;
        m3.isCompleted = true;

        // Mở khóa đèn cửa thoát sang Map 3
        if (exitDoorStatusLed != null && doorUnlockedMat != null)
        {
            exitDoorStatusLed.sharedMaterial = doorUnlockedMat;
        }
        if (exitDoorLight != null)
        {
            exitDoorLight.color = new Color(0.20f, 1f, 0.48f);
            exitDoorLight.intensity = 1.35f;
        }

        ItemPickup.ShowToast("✅ Hoàn thành Nhiệm vụ 3 [MS_ROOM2_STOP_FAN]: Đã ngắt nguồn Quạt Thông Gió! Hãy vượt qua họng quạt!");
        SaveMissionProgressToBackend("MS_ROOM2_STOP_FAN", "Room2_Fan_Stopped");
    }

    private void CheckMission4EscapeVent()
    {
        if (missions.Count < 4) return;
        MissionEntry m4 = missions[3];
        if (m4.isCompleted) return;

        // Chỉ cho phép hoàn thành vượt họng quạt khi Quạt Thông Gió đã dừng
        if (FanHazard.Instance != null && !FanHazard.Instance.IsStopped) return;

        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        float dist = Vector3.Distance(
            new Vector3(pc.transform.position.x, 0f, pc.transform.position.z),
            new Vector3(map3ExitPos.x, 0f, map3ExitPos.z)
        );

        // Khi nhân vật đã đi xuyên qua cánh quạt đã dừng (Z > 2.85f) và tới sát Cửa Thoát Map 3
        if (dist <= exitInteractRange || pc.transform.position.z >= map3ExitPos.z - 0.14f)
        {
            TriggerEscapeToMap3Completed();
        }
    }

    public void TriggerEscapeToMap3Completed()
    {
        if (missions.Count < 4) return;
        MissionEntry m4 = missions[3];
        if (m4.isCompleted) return;

        m4.currentCount = 1;
        m4.isCompleted = true;
        isQuestCompleted = true;
        showVictoryPopup = true;
        questCompletedTimestamp = Time.time;
        GameAudioManager.PlayMapVictory();

        ItemPickup.ShowToast("🏆 HOÀN THÀNH QUEST_MAIN_MAP2: Đã vượt qua Hệ Thống Ống Thông Gió và mở lối sang Map 3!");
        SaveMissionProgressToBackend("MS_ROOM2_ESCAPE_VENT", "Room2_Completed_To_Map3");
    }

    private MissionEntry GetCurrentActiveMission()
    {
        for (int i = 0; i < missions.Count; i++)
        {
            if (!missions[i].isCompleted) return missions[i];
        }
        return null;
    }

    private Vector3 GetCurrentObjectiveWorldTarget()
    {
        MissionEntry active = GetCurrentActiveMission();
        if (active == null) return map3ExitPos;

        if (active.missionKey == "MS_ROOM2_CRAFT_TORCH")
        {
            return new Vector3(1.65f, 0.06f, -0.15f);
        }
        if (active.missionKey == "MS_ROOM2_CLEAR_BEETLES")
        {
            for (int i = 0; i < trackedMap2Beetles.Count; i++)
            {
                if (trackedMap2Beetles[i] != null && trackedMap2Beetles[i].currentHealth > 0f)
                {
                    return trackedMap2Beetles[i].transform.position + Vector3.up * 0.08f;
                }
            }
            return new Vector3(1.65f, 0.08f, 1.18f);
        }
        if (active.missionKey == "MS_ROOM2_STOP_FAN")
        {
            if (CircuitUI.Instance != null) return CircuitUI.Instance.transform.position;
            return new Vector3(1.48f, 0.16f, 2.22f);
        }
        return map3ExitPos + Vector3.up * 0.09f;
    }

    // =========================================================================
    // ĐỒNG BỘ API BACKEND (/api/v1/game/quests & /api/v1/game/save)
    // =========================================================================
    private IEnumerator FetchMap2QuestFromBackendRoutine()
    {
        string url = "http://localhost:3000/api/v1/game/quests?questKey=QUEST_MAIN_MAP2";
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.timeout = 4;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("[Map2QuestManager] Đã đồng bộ thông tin QUEST_MAIN_MAP2 từ Backend Server.");
            }
        }
    }

    private void SaveMissionProgressToBackend(string completedMissionKey, string checkpointName)
    {
        PlayerPrefs.SetInt("QUEST_MAP2_" + completedMissionKey, 1);
        PlayerPrefs.Save();

        if (gameObject.activeInHierarchy)
        {
            StartCoroutine(PostGameSaveRoutine(completedMissionKey, checkpointName));
        }
    }

    private IEnumerator PostGameSaveRoutine(string completedMissionKey, string checkpointName)
    {
        PlayerController pc = PlayerController.Instance;
        PlayerHealth ph = pc != null ? pc.GetComponent<PlayerHealth>() : null;
        float hp = ph != null ? Mathf.Round(ph.currentHealth) : 100f;
        Vector3 pos = pc != null ? pc.transform.position : Vector3.zero;

        string token = PlayerPrefs.GetString("AuthToken", "");
        if (string.IsNullOrEmpty(token)) token = PlayerPrefs.GetString("jwt_token", "");

        string jsonBody =
            "{" +
            $"\"lastCheckpoint\":\"{checkpointName}\"," +
            $"\"playerStats\":{{\"hp\":{hp.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"stamina\":100}}," +
            $"\"coordinates\":{{\"x\":{pos.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"y\":{pos.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"z\":{pos.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}," +
            "\"questProgress\":{" +
                $"\"questKey\":\"{questKey}\"," +
                $"\"sceneKey\":\"{sceneKey}\"," +
                $"\"lastCompletedMission\":\"{completedMissionKey}\"," +
                $"\"MS_ROOM2_CRAFT_TORCH\":{(missions[0].isCompleted ? "true" : "false")}," +
                $"\"MS_ROOM2_CLEAR_BEETLES\":{missions[1].currentCount}," +
                $"\"MS_ROOM2_STOP_FAN\":{(missions[2].isCompleted ? "true" : "false")}," +
                $"\"MS_ROOM2_ESCAPE_VENT\":{(missions[3].isCompleted ? "true" : "false")}," +
                $"\"isQuestCompleted\":{(isQuestCompleted ? "true" : "false")}" +
            "}," +
            "\"environmentState\":{" +
                $"\"fanStopped\":{((FanHazard.Instance != null && FanHazard.Instance.IsStopped) ? "true" : "false")}" +
            "}" +
            "}";

        using (UnityWebRequest req = new UnityWebRequest("http://localhost:3000/api/v1/game/save", "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrEmpty(token))
            {
                req.SetRequestHeader("Authorization", "Bearer " + token);
            }
            req.timeout = 4;
            yield return req.SendWebRequest();
        }
    }

    // =========================================================================
    // GIAO DIỆN HUD OBJECTIVE TRACKER GỌN GÀNG, CHỮ TO RÕ, DỄ ĐỌC (GÓC PHẢI TRÊN)
    // =========================================================================
    private void EnsureStyles()
    {
        if (panelTitleStyle != null) return;

        panelTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        panelTitleStyle.normal.textColor = new Color(0.40f, 0.96f, 1.0f, 1f);

        missionTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            richText = true
        };
        missionTitleStyle.normal.textColor = Color.white;

        missionCountStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleRight,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            richText = true
        };
        missionCountStyle.normal.textColor = Color.white;

        hintBoxStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            wordWrap = false,
            richText = true
        };
        hintBoxStyle.normal.textColor = new Color(1f, 0.92f, 0.45f, 1f);

        bannerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13
        };
        bannerStyle.normal.textColor = new Color(0.42f, 1f, 0.65f, 1f);

        btnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        btnStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (SceneManager.GetActiveScene().name != "room2") return;
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CircuitUI.Instance != null && CircuitUI.Instance.isPuzzleOpen) return;
        if ((ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen) return;

        EnsureStyles();

        float uiScale = ProjectShrink.UI.GameHudTheme.GetUiScale();
        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

        // 1. Bảng HUD Nhiệm Vụ Map 2 gọn gàng ở góc trên bên phải (không chắn tầm nhìn hay đè thanh máu)
        DrawQuestTrackerHud(vW, vH);

        // 2. Nhãn 3D tại Cửa Thoát Map 2 sang Map 3 (chỉ hiện khi đứng gần cửa thoát)
        DrawMap3ExitDoorOverlay(uiScale, vW, vH);

        // 3. Bảng chúc mừng hoàn thành trọn bộ Nhiệm Vụ Map 2
        if (showVictoryPopup)
        {
            DrawQuestVictoryModal(vW, vH);
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    private void DrawQuestTrackerHud(float vW, float vH)
    {
        int completedCount = 0;
        for (int i = 0; i < missions.Count; i++)
        {
            if (missions[i].isCompleted) completedCount++;
        }
        int incompleteCount = missions.Count - completedCount;

        // Tự động ẩn bảng nhiệm vụ khi đã hoàn thành toàn bộ nhiệm vụ Map 2
        if (incompleteCount <= 0 || isQuestCompleted) return;

        float w = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
        float x = vW - w - 12f;
        float y = 10f;

        if (!showHudTracker)
        {
            Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, y, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
            ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
            if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 2 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
            {
                showHudTracker = true;
            }
            return;
        }

        float h = 44f + incompleteCount * 29f + 38f;

        ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, y, w, h), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.88f);

        GUI.Label(new Rect(x + 10f, y + 6f, w - 50f, 20f), $"NHIỆM VỤ MAP 2 ({completedCount}/{missions.Count})", ProjectShrink.UI.GameHudTheme.HeaderStyle);
        if (GUI.Button(new Rect(x + w - 34f, y + 6f, 28f, 18f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
        {
            showHudTracker = false;
        }

        ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(x + 10f, y + 29f, w - 18f, 5f), (float)completedCount / Mathf.Max(1, missions.Count), ProjectShrink.UI.GameHudTheme.AccentEmerald);

        MissionEntry currentActive = GetCurrentActiveMission();
        float rowY = y + 39f;
        float rowH = 27f;

        for (int i = 0; i < missions.Count; i++)
        {
            MissionEntry m = missions[i];
            if (m.isCompleted) continue; // Tự động ẩn nhiệm vụ đã hoàn thành

            bool isCurrent = (currentActive == m);

            if (isCurrent)
            {
                GUI.color = new Color(1f, 0.85f, 0.25f, 0.16f);
                GUI.DrawTexture(new Rect(x + 6f, rowY - 1f, w - 12f, rowH), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            string icon = isCurrent ? "<color=#ffe055>▶</color>" : "<color=#778ca3>•</color>";
            string textCol = isCurrent ? "#ffffff" : "#95afc0";
            string countCol = isCurrent ? "#ffe055" : "#778ca3";

            GUI.Label(
                new Rect(x + 12f, rowY, w - 68f, rowH),
                $"{icon} <color={textCol}>{m.title}</color>",
                missionTitleStyle
            );

            GUI.Label(
                new Rect(x + w - 58f, rowY, 46f, rowH),
                $"<color={countCol}>{m.currentCount}/{m.targetCount}</color>",
                missionCountStyle
            );

            rowY += 29f;
        }

        // 1 dòng hướng dẫn duy nhất, chữ rõ, không rườm rà
        Rect hintRect = new Rect(x + 8f, y + h - 32f, w - 16f, 25f);
        GUI.color = new Color(0.09f, 0.16f, 0.24f, 0.95f);
        GUI.DrawTexture(hintRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        string shortHint = currentActive != null ? $"👉 {currentActive.detailText}" : "";
        GUI.Label(hintRect, shortHint, hintBoxStyle);
    }

    private void DrawMap3ExitDoorOverlay(float uiScale, float vW, float vH)
    {
        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        if (cachedCam == null) cachedCam = Camera.main;
        if (cachedCam == null) return;

        float dist = Vector3.Distance(pc.transform.position, map3ExitPos);
        if (dist > 1.40f) return;

        bool readyToExit = ArePrerequisiteMissionsDone();
        Vector3 sp = cachedCam.WorldToScreenPoint(map3ExitPos + Vector3.up * 0.18f);
        if (sp.z > 0f)
        {
            float w = 250f;
            float h = 24f;
            float sx = Mathf.Clamp((sp.x / uiScale) - w * 0.5f, 12f, vW - w - 12f);
            float sy = Mathf.Clamp(((Screen.height - sp.y) / uiScale) - h, 32f, vH - h - 42f);

            GUI.color = new Color(0.04f, 0.08f, 0.14f, 0.92f);
            GUI.DrawTexture(new Rect(sx, sy, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            bannerStyle.normal.textColor = readyToExit
                ? new Color(0.40f, 1f, 0.65f, 1f)
                : new Color(1f, 0.55f, 0.35f, 1f);

            string doorLabel = readyToExit
                ? "🚪 [Phím E / G] MỞ CỬA SANG MAP 3"
                : "🔒 CỬA MAP 3 (XONG NV 1-3 TRƯỚC)";
            GUI.Label(new Rect(sx, sy, w, h), doorLabel, bannerStyle);
        }
    }

    private void DrawQuestVictoryModal(float vW, float vH)
    {
        // Lớp phủ mờ nền để bảng tổng kết nổi bật, không bị rối mắt bởi cảnh phía sau
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);

        float boxW = 510f;
        float boxH = 306f;
        float boxX = (vW - boxW) * 0.5f;
        float boxY = (vH - boxH) * 0.5f;

        // Khung viền xanh ngọc phát sáng & nền thẻ tối hiện đại
        GUI.color = new Color(0.24f, 0.95f, 0.58f, 0.98f);
        GUI.DrawTexture(new Rect(boxX - 2f, boxY - 2f, boxW + 4f, boxH + 4f), Texture2D.whiteTexture);

        GUI.color = new Color(0.05f, 0.09f, 0.14f, 0.98f);
        GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);

        // Dải header trên cùng
        GUI.color = new Color(0.08f, 0.22f, 0.18f, 0.95f);
        GUI.DrawTexture(new Rect(boxX, boxY, boxW, 44f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        bannerStyle.fontSize = 15;
        bannerStyle.normal.textColor = new Color(0.42f, 1f, 0.68f, 1f);
        GUI.Label(new Rect(boxX + 16f, boxY + 10f, boxW - 32f, 24f), "🏆 HOÀN THÀNH NHIỆM VỤ MAP 2", bannerStyle);
        bannerStyle.fontSize = 13;

        // Danh sách 4 thẻ nhiệm vụ đã hoàn thành (tách dòng thoáng đãng, không có mã kỹ thuật)
        string[] rowTitles = new string[]
        {
            "1. Chế tạo Đuốc thắp sáng đường ống",
            "2. Tiêu diệt ổ Bọ Cánh Cứng Độc",
            "3. Nối mạch Hộp Điện tắt Quạt Thông Gió",
            "4. Vượt qua quạt tới Cửa Thoát Map 3"
        };
        string[] rowCounts = new string[]
        {
            "✔ HOÀN THÀNH  (1/1)",
            "✔ HOÀN THÀNH  (3/3)",
            "✔ HOÀN THÀNH  (1/1)",
            "✔ HOÀN THÀNH  (1/1)"
        };

        float rowStartX = boxX + 22f;
        float rowW = boxW - 44f;
        float rowH = 34f;
        float rowY = boxY + 56f;

        for (int i = 0; i < 4; i++)
        {
            GUI.color = new Color(0.09f, 0.15f, 0.21f, 0.96f);
            GUI.DrawTexture(new Rect(rowStartX, rowY, rowW, rowH), Texture2D.whiteTexture);

            // Vạch màu xanh lá bên trái mỗi thẻ
            GUI.color = new Color(0.28f, 0.95f, 0.56f, 1f);
            GUI.DrawTexture(new Rect(rowStartX, rowY, 4f, rowH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(
                new Rect(rowStartX + 14f, rowY, rowW - 175f, rowH),
                $"<color=#ffffff>{rowTitles[i]}</color>",
                missionTitleStyle
            );

            GUI.Label(
                new Rect(rowStartX + rowW - 165f, rowY, 155f, rowH),
                $"<color=#52ff88>{rowCounts[i]}</color>",
                missionCountStyle
            );

            rowY += 40f;
        }

        // Khung trạng thái chuyển sang Map 3
        Rect nextMapRect = new Rect(rowStartX, boxY + 220f, rowW, 28f);
        GUI.color = new Color(0.10f, 0.24f, 0.30f, 0.95f);
        GUI.DrawTexture(nextMapRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(nextMapRect, "<color=#ffe066>🚪 Đã mở khóa lối sang Map 3: Phòng Kho Hóa Chất</color>", hintBoxStyle);

        // Hàng nút bấm dưới cùng
        Color prevBg = GUI.backgroundColor;
        float btnY = boxY + boxH - 46f;

        GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f, 1f);
        if (GUI.Button(new Rect(boxX + 42f, btnY, 225f, 34f), "🚀 Tiếp Tục Sang Map 3", btnStyle))
        {
            showVictoryPopup = false;
            if (PlayerController.Instance != null)
            {
                DontDestroyOnLoad(PlayerController.Instance.gameObject);
            }
            ProjectShrink.Campaign.Campaign7MapManager.LoadMapBySceneName("ROM3");
        }

        GUI.backgroundColor = new Color(0.22f, 0.62f, 0.88f, 1f);
        if (GUI.Button(new Rect(boxX + 282f, btnY, 186f, 34f), "🔄 Ở Lại Map 2", btnStyle))
        {
            showVictoryPopup = false;
        }

        GUI.backgroundColor = prevBg;
    }
}
