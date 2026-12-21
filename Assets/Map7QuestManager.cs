using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hệ thống Nhiệm Vụ Cốt Truyện, Giải Đố & Đấu Trùm Cuối Map 7: Phòng Lõi Trung Tâm & Máy Phóng Đại (ROOM_07_REACTOR_CORE)
/// - Chạy hoàn toàn bằng Code Runtime theo đúng kiến trúc của Map6QuestManager (GIỮ NGUYÊN 100% file room7.unity gốc!).
/// - Tự động đo kích thước phòng room7.unity gốc (sannha*, trannha*, tuong*, dongrac, ongnuoc) để gắn va chạm vật lý chuẩn xác,
///   đặt Máy Phục Hồi Kích Thước ở giữa phòng, 3 Trạm Năng Lượng Phụ, 3 Tia VFX năng lượng nối về máy chính, Nhạc nền Boss & Ending.
/// - Quest Key: QUEST_MAIN_MAP7
///   1. MS_ROOM7_INSERT_CORE      (EXPLORE_SCENE) : Lắp Lõi Kích Hoạt vào Máy Trung Tâm (đặt catalyst_core)
///   2. MS_ROOM7_POWER_NODES      (PUZZLE)        : Khởi động 3 Trạm Năng Lượng Phụ (Sequence & Circuit)
///   3. MS_ROOM7_FINAL_BOSS       (KILL_ENEMY)    : Đánh bại Thủ Lĩnh Đột Biến (Boss_Final x1 — 2 phase)
///   4. MS_ROOM7_ACTIVATE_MACHINE (PUZZLE)        : Kích hoạt Máy Phục Hồi Kích Thước (CodeLock -> Cutscene Ending & Save API)
/// </summary>
public class Map7QuestManager : MonoBehaviour
{
    public static Map7QuestManager Instance { get; private set; }

    public const string QUEST_KEY = "QUEST_MAIN_MAP7";
    public const string ROOM_ID = "ROOM_07_REACTOR_CORE";
    public const string STARTUP_CODE = "0749";
    private const string PREFS_KEY_COMPLETED = "PS_MAP7_QUEST_COMPLETED";

    [System.Serializable]
    public class MissionState
    {
        public string missionKey;
        public string title;
        public string missionType;
        public int currentCount;
        public int targetCount;
        public bool isCompleted;
        public bool forcedByWeb;

        public MissionState(string key, string titleText, string type, int target)
        {
            missionKey = key;
            title = titleText;
            missionType = type;
            currentCount = 0;
            targetCount = target;
            isCompleted = false;
            forcedByWeb = false;
        }
    }

    private class EnergyBeamVfxLink
    {
        public GameObject root;
        public LineRenderer outerGlow;
        public LineRenderer innerCore;
        public Transform[] pulseOrbs;
        public Vector3 startPos;
        public Vector3 endPos;
        public Color beamColor;
        public bool active;
    }

    [Header("Hệ Số Tỷ Lệ Đồng Bộ Với Map Room 7 Gốc (Cao 1.30m, Rộng 5.46m)")]
    [Range(1.5f, 5.5f)]
    public float map7ScaleMultiplier = 3.6f;

    [Tooltip("Hệ số kích thước Thủ Lĩnh Đột Biến (Final Boss) — mặc định nhỉnh hơn nhân vật một chút")]
    [Range(0.8f, 4.5f)]
    public float finalBossSizeMultiplier = 1.52f;

    [Header("Camera 2.5D Góc Cố Định Bám Theo Nhân Vật (Chuẩn Map 1)")]
    public Vector3 cameraBaseOffsetAt1x = new Vector3(0f, 0.0815f, -0.1742f);
    public Vector3 cameraFixedRotation = new Vector3(9.22f, 0f, 0f);
    public float cameraSmoothSpeed = 0.04f;
    public float cameraFov = 60.9f;
    public bool spawnExtraDecorProps = false;

    public Transform sizeRestorerMachineRoot;
    public readonly Transform[] powerNodeRoots = new Transform[3];
    public PowerNodePuzzleUI powerNodePuzzleUI;
    public CodeLockPuzzleUI codeLockPuzzleUI;
    public EndingManager endingManager;
    public FinalBossAI spawnedFinalBoss;

    private readonly List<MissionState> missions = new List<MissionState>();
    private readonly bool[] nodePoweredStates = new bool[3];
    private readonly EnergyBeamVfxLink[] energyBeams = new EnergyBeamVfxLink[3];
    private readonly List<GameObject> spawnedSupportObjects = new List<GameObject>();

    private int activeMissionIndex = 0;
    private bool questFullyCompleted = false;
    private bool showTracker = true;
    private bool showQuickHelp = false;

    // Trạng thái nhiệm vụ Map 7
    private bool coreInserted = false;
    private int poweredNodesCount = 0;
    private bool bossSpawned = false;
    private bool bossDefeated = false;
    private bool machineActivated = false;
    private float mapStartTime = 0f;
    private int totalEnemiesDefeatedInMap7 = 0;

    // Thông số hình học đo tự động từ room7.unity gốc
    private Bounds roomShellBounds;
    private float roomFloorY = 0.042f;
    private float roomCeilY = 1.25f;
    private float roomMinX = 1.48f;
    private float roomMaxX = 6.64f;
    private float roomMinZ = -0.62f;
    private float roomMaxZ = 1.88f;
    private Vector3 centralMachinePos = new Vector3(3.85f, 0.042f, 1.18f);

    // Tham chiếu chi tiết trên Máy Phục Hồi Kích Thước
    private Transform insertedCoreVisual;
    private Renderer socketOrbRenderer;
    private Renderer terminalScreenRenderer;
    private Renderer terminalBeaconRenderer;
    private Renderer collectorApexRenderer;
    private Transform outerQuantumRing;
    private Transform innerQuantumRing;

    // Audio & Prefab Templates
    private AudioSource bgmSource;
    private AudioSource sfxSource;
    private Material sharedBeamMaterial;
    private GameObject cachedAntPrefab;
    private GameObject cachedBeetlePrefab;
    private GameObject cachedSyringePrefab;
    private Camera cachedMainCam;

    // GUIStyles đồng bộ Map 1 & Map 6
    private GUIStyle headerStyle;
    private GUIStyle missionCurrentStyle;
    private GUIStyle missionDoneStyle;
    private GUIStyle missionLockedStyle;
    private GUIStyle hintStyle;
    private GUIStyle mapBannerStyle;
    private GUIStyle worldTagStyle;
    private GUIStyle actionBtnStyle;
    private GUIStyle modalBodyStyle;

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

    public static bool IsMap7SceneName(string sceneName)
    {
        return sceneName == "room7" ||
               sceneName == "Map7" ||
               sceneName == ROOM_ID ||
               sceneName == "ROOM_07_CORE_REACTOR";
    }

    private static void TryInitForScene(Scene scene)
    {
        if (!IsMap7SceneName(scene.name)) return;
        if (FindAnyObjectByType<Map7QuestManager>() != null) return;

        GameObject go = new GameObject("Map7_Quest_Bootstrap");
        go.AddComponent<Map7QuestManager>();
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

        // Để LaserTrapRoom rải đều 4 tia trên toàn bộ phòng thay vì chỉ co vào khung Camera lúc mới vào màn
        LaserTrapRoom[] traps = FindObjectsByType<LaserTrapRoom>(FindObjectsSortMode.None);
        for (int i = 0; i < traps.Length; i++)
        {
            if (traps[i] != null) traps[i].fitToCamera = false;
        }
    }

    void OnEnable()
    {
        EnemyAI.OnEnemyKilled += HandleAnyEnemyKilledInRoom7;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
    }

    void OnDisable()
    {
        EnemyAI.OnEnemyKilled -= HandleAnyEnemyKilledInRoom7;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        mapStartTime = Time.time;
        SetupAudioSources();
        LoadEnemyAndItemTemplates();
        SetupGameplayOnOriginalRoom7();
        ApplyWebQuestOverrides();
        PlayReactorAmbientMusic();

        if (!questFullyCompleted && !bossSpawned)
        {
            ItemPickup.ShowToast("⚛️ MAP 7: Phòng Lõi Trung Tâm — Tiến tới bệ Máy Phóng Đại bấm [E] lắp Lõi Kích Hoạt!");
        }
    }

    private void InitMissions()
    {
        missions.Clear();
        missions.Add(new MissionState("MS_ROOM7_INSERT_CORE", "Lắp Lõi Kích Hoạt vào Máy Trung Tâm", "EXPLORE_SCENE", 1));
        missions.Add(new MissionState("MS_ROOM7_POWER_NODES", "Khởi động 3 Trạm Năng Lượng Phụ", "PUZZLE", 3));
        missions.Add(new MissionState("MS_ROOM7_FINAL_BOSS", "Đánh bại Thủ Lĩnh Đột Biến (Final Boss)", "KILL_ENEMY", 1));
        missions.Add(new MissionState("MS_ROOM7_ACTIVATE_MACHINE", "Kích hoạt Máy Phục Hồi Kích Thước", "PUZZLE", 1));
        missions.Add(new MissionState("MS_ROOM7_COLLECT_USB", "Thu thập USB Dữ Liệu Nghiên Cứu (Mở khóa True Ending)", "COLLECT_ITEM", 1));

        activeMissionIndex = 0;
        questFullyCompleted = false;
        coreInserted = false;
        poweredNodesCount = 0;
        bossSpawned = false;
        bossDefeated = false;
        machineActivated = false;
        totalEnemiesDefeatedInMap7 = 0;

        for (int i = 0; i < 3; i++) nodePoweredStates[i] = false;
        ApplyWebQuestOverrides();
    }

    private void ApplyWebQuestOverrides()
    {
        bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP7");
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

                if (m.missionKey == "MS_ROOM7_INSERT_CORE")
                {
                    coreInserted = true;
                    if (insertedCoreVisual != null) insertedCoreVisual.gameObject.SetActive(true);
                    if (socketOrbRenderer != null)
                        socketOrbRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.36f), 0.35f, 0.26f);
                }
                else if (m.missionKey == "MS_ROOM7_POWER_NODES")
                {
                    coreInserted = true;
                    poweredNodesCount = 3;
                    for (int n = 0; n < 3; n++)
                    {
                        nodePoweredStates[n] = true;
                        SetPowerNodeVisualActive(n, true);
                        if (energyBeams[n] != null && energyBeams[n].root != null)
                        {
                            energyBeams[n].active = true;
                            energyBeams[n].root.SetActive(true);
                        }
                    }
                    if (collectorApexRenderer != null)
                        collectorApexRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.42f), 0.36f, 0.28f);
                }
                else if (m.missionKey == "MS_ROOM7_FINAL_BOSS")
                {
                    bossDefeated = true;
                    if (spawnedFinalBoss != null) spawnedFinalBoss.gameObject.SetActive(false);
                    if (FinalBossAI.ActiveBoss != null) FinalBossAI.ActiveBoss.gameObject.SetActive(false);
                }
                else if (m.missionKey == "MS_ROOM7_ACTIVATE_MACHINE")
                {
                    bossDefeated = true;
                    machineActivated = true;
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
                questFullyCompleted = false;
                if (m.missionKey == "MS_ROOM7_INSERT_CORE") coreInserted = false;
                else if (m.missionKey == "MS_ROOM7_POWER_NODES")
                {
                    poweredNodesCount = 0;
                    for (int n = 0; n < 3; n++) nodePoweredStates[n] = false;
                }
                else if (m.missionKey == "MS_ROOM7_FINAL_BOSS") { bossDefeated = false; bossSpawned = false; }
                else if (m.missionKey == "MS_ROOM7_ACTIVATE_MACHINE") machineActivated = false;
            }

            if (m.currentCount >= m.targetCount) m.isCompleted = true;
        }

        activeMissionIndex = 0;
        while (activeMissionIndex < missions.Count && missions[activeMissionIndex].isCompleted)
        {
            activeMissionIndex++;
        }

        questFullyCompleted = (activeMissionIndex >= missions.Count || wholeMapForced);

        // Nếu Nhiệm vụ 1 & 2 đã xong (do người chơi hoặc Admin tích) và Nhiệm vụ 3 (Final Boss) chưa xong -> Tự động triệu hồi Final Boss!
        if (!questFullyCompleted
            && missions.Count >= 3
            && missions[0].isCompleted
            && missions[1].isCompleted
            && !missions[2].isCompleted
            && !bossDefeated
            && !bossSpawned
            && sizeRestorerMachineRoot != null)
        {
            StartCoroutine(SpawnFinalBossSequenceRoutine());
        }
    }

    private void SetupAudioSources()
    {
        bgmSource = gameObject.AddComponent<AudioSource>();
        bgmSource.playOnAwake = false;
        bgmSource.loop = true;
        bgmSource.spatialBlend = 0f;
        bgmSource.volume = 0.45f;

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.spatialBlend = 0f;
        sfxSource.volume = 0.72f;
    }

    private void PlayReactorAmbientMusic()
    {
        if (bgmSource != null && bgmSource.isPlaying) bgmSource.Stop();
        GameAudioManager.PlayGameplayBgm(Map7AudioHelper.GetReactorAmbientClip(), channelScale: 0.36f, fadeSec: 0.50f);
    }

    private void PlayBossBattleMusic(bool phase2Intensified)
    {
        if (bgmSource != null && bgmSource.isPlaying) bgmSource.Stop();
        GameAudioManager.PlayGameplayBgm(
            Map7AudioHelper.GetBossBattleClip(),
            channelScale: phase2Intensified ? 0.56f : 0.46f,
            fadeSec: 0.35f
        );
    }

    private void LoadEnemyAndItemTemplates()
    {
        cachedAntPrefab = Resources.Load<GameObject>("Enemy_Ant");
#if UNITY_EDITOR
        if (cachedAntPrefab == null)
            cachedAntPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Ant.prefab");
        if (cachedBeetlePrefab == null)
            cachedBeetlePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Beetle.prefab");
        if (cachedBeetlePrefab == null)
            cachedBeetlePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/prefab/Nightmare Beetle.prefab");
        if (cachedSyringePrefab == null)
            cachedSyringePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/HealthSyringe.prefab");
#endif
        if (cachedAntPrefab == null)
        {
            EnemyAI sceneEnemy = FindAnyObjectByType<EnemyAI>();
            if (sceneEnemy != null && sceneEnemy.species == EnemyAI.EnemySpecies.Ant)
            {
                cachedAntPrefab = Instantiate(sceneEnemy.gameObject);
                cachedAntPrefab.name = "Map7_HiddenAntTemplate";
                cachedAntPrefab.SetActive(false);
            }
        }
    }

    // =========================================================================
    // KHỞI TẠO GAMEPLAY TRỰC TIẾP TRÊN BẢN ĐỒ room7.unity GỐC (KHÔNG SỬA FILE SCENE)
    // =========================================================================
    private void SetupGameplayOnOriginalRoom7()
    {
        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();

        // 1. Đo chính xác mặt sàn (sannha*), trần (trannha*) và tường (tuong*) của room7.unity
        DetectPrebuiltRoom7Bounds(roots);

        // 2. Tạo mặt sàn va chạm + tường bao + BoxCollider cho đống rác (dongrac) và ống nước (ongnuoc) có sẵn
        BuildSolidRoomAndPropColliders(roots);

        // 3. Trang trí thêm đèn an ninh & bàn thí nghiệm sẵn có trong Repo dọc tường Bắc (không chắn lối đi)
        SpawnOptionalRepoLabAccents();

        // 4. Đảm bảo Nhân Vật player_v2 + Camera 2.5D nội thất mượt mà trong Phòng Lõi
        EnsurePlayerAndCameraInRoom7();

        // 5. Đặt Máy Phục Hồi Kích Thước khổng lồ ở chính giữa Phòng Lõi Trung Tâm
        SpawnCentralSizeRestorerMachine();

        // 6. Đặt 3 Trạm Năng Lượng Phụ ở 3 góc chiến thuật quanh phòng + 3 Tia VFX nối về đỉnh Máy Chính
        SpawnThreeAuxiliaryPowerNodesAndBeams();

        // 7. Hỗ trợ vật phẩm khi test trực tiếp room7.unity (cấp sẵn Lõi Kích Hoạt & Vũ khí nếu chưa mang từ Map 6 sang)
        EnsurePlayerQuestItemsAndSupportSyringes();

        // 8. Gắn các bộ UI Giải đố (Sequence & Circuit + CodeLock) & EndingManager
        if (powerNodePuzzleUI == null)
        {
            powerNodePuzzleUI = FindAnyObjectByType<PowerNodePuzzleUI>();
            if (powerNodePuzzleUI == null) powerNodePuzzleUI = gameObject.AddComponent<PowerNodePuzzleUI>();
        }

        if (codeLockPuzzleUI == null)
        {
            codeLockPuzzleUI = FindAnyObjectByType<CodeLockPuzzleUI>();
            if (codeLockPuzzleUI == null) codeLockPuzzleUI = gameObject.AddComponent<CodeLockPuzzleUI>();
        }

        if (endingManager == null)
        {
            endingManager = FindAnyObjectByType<EndingManager>();
            if (endingManager == null) endingManager = gameObject.AddComponent<EndingManager>();
        }
        endingManager.BindReferences(sizeRestorerMachineRoot, bgmSource, ResetMap7QuestForTesting);

        // Điều chỉnh con Enemy_Ant có sẵn trong room7.unity nằm gọn trong biên sàn phòng
        AdjustPreplacedSceneEnemies(roots);

        OptimizeSceneRenderers(roots);
        Physics.SyncTransforms();
    }

    private void DetectPrebuiltRoom7Bounds(GameObject[] roots)
    {
        bool hasFloor = false, hasCeil = false, hasAll = false;
        Bounds floorB = new Bounds(), ceilB = new Bounds(), allB = new Bounds();

        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;
            string n = go.name.ToLowerInvariant();
            bool isFloor = n.StartsWith("sannha");
            bool isCeil = n.StartsWith("trannha") || n.StartsWith("tannhar");
            bool isWall = n.StartsWith("tuong");

            if (!isFloor && !isCeil && !isWall) continue;

            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < rs.Length; r++)
            {
                if (rs[r] == null || rs[r] is LineRenderer || rs[r] is ParticleSystemRenderer) continue;
                Bounds b = rs[r].bounds;
                if (!hasAll) { allB = b; hasAll = true; } else allB.Encapsulate(b);
                if (isFloor)
                {
                    if (!hasFloor) { floorB = b; hasFloor = true; } else floorB.Encapsulate(b);
                }
                else if (isCeil)
                {
                    if (!hasCeil) { ceilB = b; hasCeil = true; } else ceilB.Encapsulate(b);
                }
            }
        }

        if (hasFloor && floorB.size.x > 1.0f && floorB.size.z > 1.0f)
        {
            roomFloorY = floorB.max.y + 0.004f;
            roomMinX = floorB.min.x + 0.12f;
            roomMaxX = floorB.max.x - 0.14f;
            roomMinZ = floorB.min.z + 0.14f;
            roomMaxZ = Mathf.Min(floorB.max.z - 0.14f, (hasAll ? allB.max.z : floorB.max.z) - 0.16f);
            roomCeilY = hasCeil ? Mathf.Max(roomFloorY + 0.6f, ceilB.min.y) : (roomFloorY + 1.22f);
            roomShellBounds = new Bounds(
                new Vector3((roomMinX + roomMaxX) * 0.5f, (roomFloorY + roomCeilY) * 0.5f, (roomMinZ + roomMaxZ) * 0.5f),
                new Vector3(roomMaxX - roomMinX, roomCeilY - roomFloorY, roomMaxZ - roomMinZ));
        }
        else
        {
            roomFloorY = 0.042f;
            roomCeilY = 1.25f;
            roomMinX = 1.48f;
            roomMaxX = 6.64f;
            roomMinZ = -0.62f;
            roomMaxZ = 1.88f;
            roomShellBounds = new Bounds(new Vector3(4.06f, 0.65f, 0.63f), new Vector3(5.16f, 1.21f, 2.50f));
        }

        // Tâm đặt Máy Phục Hồi Kích Thước ngay chính diện khung hình Camera cố định (cách thoáng khối dongrac 4.91, 0.56)
        centralMachinePos = new Vector3(3.92f, roomFloorY, 1.18f);
    }

    private void BuildSolidRoomAndPropColliders(GameObject[] roots)
    {
        GameObject oldRoot = GameObject.Find("Map7_RuntimeRoomColliders");
        if (oldRoot != null) Destroy(oldRoot);

        GameObject colRoot = new GameObject("Map7_RuntimeRoomColliders");
        float cx = (roomMinX + roomMaxX) * 0.5f;
        float cz = (roomMinZ + roomMaxZ) * 0.5f;
        float sx = (roomMaxX - roomMinX) + 0.8f;
        float sz = (roomMaxZ - roomMinZ) + 0.8f;

        // Mặt sàn đặc
        AddWorldSolidBox(colRoot.transform, "Room7_FloorCollider",
            new Vector3(cx, roomFloorY - 0.03f, cz),
            new Vector3(sx, 0.06f, sz));

        // Quét sâu toàn bộ cây phân cấp (kể cả object con bên trong sannha / Tuong) để gắn BoxCollider rắn cho dongrac, ongnuoc...
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject rootGo = roots[i];
            if (rootGo == null) continue;
            Transform[] allTrs = rootGo.GetComponentsInChildren<Transform>(true);
            for (int t = 0; t < allTrs.Length; t++)
            {
                Transform tr = allTrs[t];
                if (tr == null) continue;
                string low = tr.name.ToLowerInvariant();
                if (!low.Contains("dongrac") && !low.Contains("ongnuoc")) continue;

                // Tránh tạo trùng nếu cha của node này cũng tên dongrac/ongnuoc
                bool parentAlreadyMatched = false;
                Transform p = tr.parent;
                while (p != null)
                {
                    string pl = p.name.ToLowerInvariant();
                    if (pl.Contains("dongrac") || pl.Contains("ongnuoc"))
                    {
                        parentAlreadyMatched = true;
                        break;
                    }
                    p = p.parent;
                }
                if (parentAlreadyMatched) continue;

                Renderer[] rs = tr.GetComponentsInChildren<Renderer>(true);
                if (rs != null && rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    for (int k = 1; k < rs.Length; k++)
                    {
                        if (rs[k] != null) b.Encapsulate(rs[k].bounds);
                    }
                    Vector3 solidCenter = new Vector3(b.center.x, roomFloorY + 0.68f, b.center.z);
                    Vector3 solidSize = new Vector3(
                        Mathf.Max(0.14f, b.size.x * 0.84f),
                        1.40f,
                        Mathf.Max(0.14f, b.size.z * 0.84f));
                    AddWorldSolidBox(colRoot.transform, "PropCollider_" + tr.name, solidCenter, solidSize);
                }
            }
        }

        // Tắt hoàn toàn Realtime Shadow Cascades trên Directional Light (tránh URP dựng bóng đổ cho hàng triệu đa giác mỗi frame!)
        Light[] allLights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < allLights.Length; i++)
        {
            if (allLights[i] == null) continue;
            allLights[i].shadows = LightShadows.None;
            if (allLights[i].type == LightType.Directional)
            {
                allLights[i].intensity = 0.56f;
                allLights[i].color = new Color(0.80f, 0.84f, 0.90f);
            }
        }

        // Xóa cụm PointLight phủ rộng toàn phòng để loại bỏ hoàn toàn chi phí Multi-Light Forward Pass trên 80 mảnh tường/sàn
        GameObject oldLights = GameObject.Find("Map7_ReactorInteriorLights");
        if (oldLights != null) Destroy(oldLights);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.35f, 0.38f, 0.43f);
    }

    private void SpawnOptionalRepoLabAccents()
    {
        if (!spawnExtraDecorProps) return;
#if UNITY_EDITOR
        // Tận dụng thêm BanThiNghiem.glb & denanninh.glb có sẵn trong Repo đặt sát tường Bắc làm bàn hậu cần & đèn báo động
        GameObject benchAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetStorage/itemInRoom/BanThiNghiem.glb");
        if (benchAsset != null && GameObject.Find("Map7_BackWallLabBench") == null)
        {
            GameObject bench = Instantiate(benchAsset);
            bench.name = "Map7_BackWallLabBench";
            bench.transform.position = new Vector3(2.92f, roomFloorY, roomMaxZ - 0.08f);
            bench.transform.rotation = Quaternion.identity;
            bench.transform.localScale = Vector3.one * 0.45f;
            ItemModelFactory.ToneDownObjectMaterials(bench, 0.72f, 0.28f, 0.12f);
            EnsureFittedSolidCollider(bench);
            spawnedSupportObjects.Add(bench);
        }

        GameObject secLightAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AssetStorage/itemInRoom/denanninh.glb");
        if (secLightAsset != null && GameObject.Find("Map7_SecurityWallLamp") == null)
        {
            GameObject lamp = Instantiate(secLightAsset);
            lamp.name = "Map7_SecurityWallLamp";
            lamp.transform.position = new Vector3(centralMachinePos.x, roomFloorY + 0.95f, roomMaxZ + 0.02f);
            lamp.transform.localScale = Vector3.one * 0.38f;
            ItemModelFactory.ToneDownObjectMaterials(lamp, 0.72f, 0.28f, 0.15f);
            spawnedSupportObjects.Add(lamp);
        }
#endif
    }

    private void EnsurePlayerAndCameraInRoom7()
    {
        PlayerController pc = PlayerController.Instance;
        if (pc == null) pc = FindAnyObjectByType<PlayerController>();

        if (pc == null)
        {
            GameObject prefab = Resources.Load<GameObject>("Player_V2_Template");
            GameObject playerGo = prefab != null
                ? Instantiate(prefab)
                : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            playerGo.name = "player_v2";
            playerGo.tag = "Player";
            if (prefab == null)
                playerGo.transform.localScale = new Vector3(0.038f, 0.038f, 0.042f);

            pc = playerGo.GetComponent<PlayerController>();
            if (pc == null) pc = playerGo.AddComponent<PlayerController>();

            PlayerHealth ph = playerGo.GetComponent<PlayerHealth>();
            if (ph == null) ph = playerGo.AddComponent<PlayerHealth>();
            ph.showHealthUI = true;

            InventoryManager inv = playerGo.GetComponent<InventoryManager>();
            if (inv == null) inv = playerGo.AddComponent<InventoryManager>();
        }
        else
        {
            // Xóa bản sao dư nếu nhân vật mang từ Map 6 sang qua DontDestroyOnLoad
            PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < allPlayers.Length; i++)
            {
                if (allPlayers[i] != null && allPlayers[i] != pc)
                    Destroy(allPlayers[i].gameObject);
            }
        }

        PlayerController.IsInputLockedByUI = false;
        pc.gameObject.SetActive(true);
        pc.enabled = true;
        // Đồng bộ kích thước, tốc độ bước chân & tầm đánh của nhân vật khớp tỷ lệ không gian lớn của room7.unity (3.6x)
        pc.ApplyWorldScale(map7ScaleMultiplier);
        pc.overrideRoomBounds = true;
        pc.limitToRoom = true;
        pc.minX = roomMinX + 0.08f;
        pc.maxX = roomMaxX - 0.08f;
        pc.minZ = roomMinZ + 0.08f;
        pc.maxZ = roomMaxZ - 0.08f;
        pc.groundY = roomFloorY;
        pc.lockToGroundY = true;
        pc.ceilingY = roomCeilY - 0.25f;

        PlayerHealth playerHealth = pc.GetComponent<PlayerHealth>();
        if (playerHealth != null)
        {
            playerHealth.showHealthUI = true;
            playerHealth.currentHealth = playerHealth.maxHealth;
            playerHealth.ResetDamageStats();
        }

        // Đặt nhân vật ở trung tâm phía trước phòng, hướng thẳng về Máy Phục Hồi Kích Thước
        Vector3 startPos = new Vector3(centralMachinePos.x, roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.16f));
        pc.transform.position = startPos;
        pc.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

        Camera mainCam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        if (mainCam != null)
        {
            CameraFollow25D follow = mainCam.GetComponent<CameraFollow25D>();
            if (follow == null) follow = mainCam.gameObject.AddComponent<CameraFollow25D>();

            // Camera 2.5D góc nhìn cố định bám mượt theo nhân vật y hệt Map 1 (không xoay nghiêng góc, không khựng biên)
            Vector3 scaledMap1Offset = cameraBaseOffsetAt1x * Mathf.Max(1f, map7ScaleMultiplier);
            follow.enabled = true;
            follow.target = pc.transform;
            follow.lockCurrentSceneView = false;
            follow.useCameraBounds = false;
            follow.keepTargetVisibleWhenClamped = false;
            follow.offset = scaledMap1Offset;
            follow.fixedRotation = cameraFixedRotation;
            follow.smoothSpeed = cameraSmoothSpeed;

            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);
            mainCam.nearClipPlane = 0.03f;
            mainCam.farClipPlane = 25f;
            mainCam.fieldOfView = cameraFov;
            mainCam.allowMSAA = false;
            mainCam.allowHDR = false;
            mainCam.useOcclusionCulling = false;

            Component urpCam = mainCam.GetComponent("UniversalAdditionalCameraData");
            if (urpCam != null)
            {
                System.Type t = urpCam.GetType();
                t.GetProperty("renderShadows")?.SetValue(urpCam, false);
                t.GetProperty("renderPostProcessing")?.SetValue(urpCam, false);
            }

            follow.SnapImmediately();

            pc.cameraTransform = mainCam.transform;
            cachedMainCam = mainCam;
        }
    }

    private void SpawnCentralSizeRestorerMachine()
    {
        if (sizeRestorerMachineRoot == null)
        {
            GameObject existing = GameObject.Find("SizeRestorerMachine");
            if (existing != null) sizeRestorerMachineRoot = existing.transform;
        }

        if (sizeRestorerMachineRoot == null)
        {
            GameObject machineGo = LoadOrBuildPrefab(
                "Assets/Prefabs/Map7/SizeRestorerMachine.prefab",
                () => ItemModelFactory.BuildSizeRestorerMachine());
            machineGo.name = "SizeRestorerMachine";
            sizeRestorerMachineRoot = machineGo.transform;
        }

        sizeRestorerMachineRoot.position = centralMachinePos;
        sizeRestorerMachineRoot.rotation = Quaternion.identity;
        sizeRestorerMachineRoot.localScale = Vector3.one * 0.74f;

        // BoxCollider rắn cao kín trần cho thân trụ giữa máy và 2 bệ điều khiển phía trước (ngăn đi xuyên & nhảy lọt lòng máy)
        BoxCollider bc = sizeRestorerMachineRoot.GetComponent<BoxCollider>();
        if (bc == null) bc = sizeRestorerMachineRoot.gameObject.AddComponent<BoxCollider>();
        bc.isTrigger = false;
        bc.center = new Vector3(0f, 0.85f, 0.04f);
        bc.size = new Vector3(0.92f, 1.75f, 0.88f);

        Transform socketPedTr = sizeRestorerMachineRoot.Find("CoreSocketPedestal");
        if (socketPedTr != null)
        {
            BoxCollider sCol = socketPedTr.GetComponent<BoxCollider>();
            if (sCol == null) sCol = socketPedTr.gameObject.AddComponent<BoxCollider>();
            sCol.isTrigger = false;
            sCol.center = new Vector3(0f, 0.75f, 0f);
            sCol.size = new Vector3(0.24f, 1.55f, 0.24f);
        }

        Transform codeTermTr = sizeRestorerMachineRoot.Find("CodeLockTerminal");
        if (codeTermTr != null)
        {
            BoxCollider cCol = codeTermTr.GetComponent<BoxCollider>();
            if (cCol == null) cCol = codeTermTr.gameObject.AddComponent<BoxCollider>();
            cCol.isTrigger = false;
            cCol.center = new Vector3(0f, 0.75f, 0f);
            cCol.size = new Vector3(0.26f, 1.55f, 0.24f);
        }

        insertedCoreVisual = FindDeep(sizeRestorerMachineRoot, "InsertedCatalystCore");
        outerQuantumRing = FindDeep(sizeRestorerMachineRoot, "OuterQuantumRing");
        innerQuantumRing = FindDeep(sizeRestorerMachineRoot, "InnerQuantumRing");

        Transform socketOrb = FindDeep(sizeRestorerMachineRoot, "SocketStatusOrb");
        if (socketOrb != null) socketOrbRenderer = socketOrb.GetComponent<Renderer>();

        Transform termScreen = FindDeep(sizeRestorerMachineRoot, "TerminalScreen");
        if (termScreen != null) terminalScreenRenderer = termScreen.GetComponent<Renderer>();

        Transform termBeacon = FindDeep(sizeRestorerMachineRoot, "StatusBeacon");
        if (termBeacon != null) terminalBeaconRenderer = termBeacon.GetComponent<Renderer>();

        Transform apex = FindDeep(sizeRestorerMachineRoot, "BeamCollectorApex");
        if (apex != null) collectorApexRenderer = apex.GetComponent<Renderer>();
    }

    private void SpawnThreeAuxiliaryPowerNodesAndBeams()
    {
        Vector3[] nodePositions =
        {
            new Vector3(Mathf.Max(roomMinX + 0.50f, 2.08f), roomFloorY, Mathf.Min(roomMaxZ - 0.35f, 1.48f)), // Trạm 1: Tây Bắc (Alpha)
            new Vector3(Mathf.Max(roomMinX + 0.55f, 2.18f), roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.28f)), // Trạm 2: Tây Nam (Beta)
            new Vector3(Mathf.Min(roomMaxX - 1.10f, 5.42f), roomFloorY, Mathf.Min(roomMaxZ - 0.38f, 1.42f))  // Trạm 3: Đông Bắc (Gamma - thoáng khỏi dongrac & ongnuoc)
        };

        string[] prefabPaths =
        {
            "Assets/Prefabs/Map7/AuxiliaryPowerNode_Alpha.prefab",
            "Assets/Prefabs/Map7/AuxiliaryPowerNode_Beta.prefab",
            "Assets/Prefabs/Map7/AuxiliaryPowerNode_Gamma.prefab"
        };

        Color[] beamColors =
        {
            new Color(0.20f, 0.56f, 0.64f),
            new Color(0.62f, 0.48f, 0.20f),
            new Color(0.46f, 0.28f, 0.58f)
        };

        if (sharedBeamMaterial == null)
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            sharedBeamMaterial = new Material(sh);
        }

        Transform apexTr = sizeRestorerMachineRoot != null ? FindDeep(sizeRestorerMachineRoot, "BeamCollectorApex") : null;
        Vector3 beamTargetWorld = apexTr != null
            ? apexTr.position
            : centralMachinePos + Vector3.up * 0.56f;

        for (int i = 0; i < 3; i++)
        {
            string goName = "Map7_PowerNode_" + (i + 1);
            GameObject existing = GameObject.Find(goName);
            if (existing == null)
            {
                int capturedIdx = i;
                existing = LoadOrBuildPrefab(prefabPaths[i], () => ItemModelFactory.BuildAuxiliaryPowerNode(capturedIdx));
                existing.name = goName;
            }

            existing.transform.position = nodePositions[i];
            existing.transform.rotation = Quaternion.identity;
            existing.transform.localScale = Vector3.one * 0.58f;
            powerNodeRoots[i] = existing.transform;

            BoxCollider nCol = existing.GetComponent<BoxCollider>();
            if (nCol == null) nCol = existing.AddComponent<BoxCollider>();
            nCol.isTrigger = false;
            nCol.center = new Vector3(0f, 0.90f, -0.02f);
            nCol.size = new Vector3(0.54f, 1.85f, 0.56f);

            // Tạo VFX Tia Năng Lượng nối từ đỉnh Trạm Phụ về đỉnh Máy Phục Hồi Kích Thước
            Transform tip = FindDeep(existing.transform, "BeamEmitterTip");
            Vector3 startWorld = tip != null ? tip.position : (nodePositions[i] + Vector3.up * 0.52f);

            if (energyBeams[i] != null && energyBeams[i].root != null)
                Destroy(energyBeams[i].root);

            energyBeams[i] = CreateEnergyBeamVfx(i, startWorld, beamTargetWorld, beamColors[i]);
        }
    }

    private EnergyBeamVfxLink CreateEnergyBeamVfx(int index, Vector3 startWorld, Vector3 endWorld, Color beamCol)
    {
        GameObject root = new GameObject($"Map7_EnergyBeamVFX_{index + 1}");
        root.transform.SetParent(transform, false);

        LineRenderer glow = CreateLine(root.transform, "OuterPlasmaGlow", 0.095f,
            new Color(beamCol.r, beamCol.g, beamCol.b, 0.20f), 0);
        LineRenderer core = CreateLine(root.transform, "InnerCoreBeam", 0.028f,
            new Color(Mathf.Min(1f, beamCol.r * 1.18f), Mathf.Min(1f, beamCol.g * 1.18f), Mathf.Min(1f, beamCol.b * 1.18f), 0.65f), 1);

        glow.SetPosition(0, startWorld);
        glow.SetPosition(1, endWorld);
        core.SetPosition(0, startWorld);
        core.SetPosition(1, endWorld);

        Material orbMat = ItemModelFactory.MakeMat(beamCol, 0.36f, 0.26f);
        Transform[] orbs = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            GameObject orb = ItemModelFactory.Ball(root.transform, "PulseOrb_" + k, orbMat, startWorld, Vector3.one * 0.082f);
            orbs[k] = orb.transform;
        }

        root.SetActive(false);

        return new EnergyBeamVfxLink
        {
            root = root,
            outerGlow = glow,
            innerCore = core,
            pulseOrbs = orbs,
            startPos = startWorld,
            endPos = endWorld,
            beamColor = beamCol,
            active = false
        };
    }

    private LineRenderer CreateLine(Transform parent, string name, float width, Color c, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = sharedBeamMaterial;
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.startWidth = width;
        lr.endWidth = width * 0.85f;
        lr.startColor = c;
        lr.endColor = c;
        lr.sortingOrder = order;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.alignment = LineAlignment.View;
        return lr;
    }

    private void EnsurePlayerQuestItemsAndSupportSyringes()
    {
        if (InventoryManager.Instance != null)
        {
            // Cấp sẵn Lõi Kích Hoạt nếu người chơi mở trực tiếp Scene room7 để test ngay Mission 1
            if (!coreInserted && !InventoryManager.Instance.HasItem("catalyst_core", 1))
            {
                InventoryManager.Instance.AddItem(
                    "catalyst_core",
                    "Lõi Kích Hoạt (Catalyst Core)",
                    "Lõi năng lượng huyết thanh mang từ Phòng Nghiên Cứu Map 6 sang để lắp vào Máy Phục Hồi Kích Thước.",
                    1, 0f, "Quest");
            }

            // Trang bị vũ khí hỗ trợ chiến đấu với Thủ Lĩnh Đột Biến nếu túi đồ chưa có vũ khí
            if (!InventoryManager.Instance.HasItem(ItemModelFactory.IdPoisonSpear, 1) &&
                !InventoryManager.Instance.HasItem(ItemModelFactory.IdStoneHammer, 1))
            {
                InventoryManager.Instance.AddItem(
                    ItemModelFactory.IdPoisonSpear,
                    "Giáo Gai Độc",
                    "Vũ khí cận chiến tầm xa (+25 DMG) hỗ trợ quyết chiến với Thủ Lĩnh Đột Biến.",
                    1, 0f, "Weapon");
                InventoryManager.Instance.isSpearEquipped = true;
            }
        }

        // Đặt 2 Ống Tiêm Sinh Lực dự phòng nằm gọn trong khung Camera cố định phục vụ trận đánh Final Boss
        SpawnSupportSyringe("Map7_SupportSyringe_West", new Vector3(3.12f, roomFloorY + 0.025f, 0.42f));
        SpawnSupportSyringe("Map7_SupportSyringe_East", new Vector3(4.82f, roomFloorY + 0.025f, 1.38f));
    }

    private void SpawnSupportSyringe(string objName, Vector3 pos)
    {
        if (GameObject.Find(objName) != null) return;

        float syrScale = 0.035f * Mathf.Max(1f, map7ScaleMultiplier * 0.80f);
        GameObject go;
        if (cachedSyringePrefab != null)
        {
            go = Instantiate(cachedSyringePrefab, pos + Vector3.up * 0.03f, Quaternion.Euler(45f, 0f, 0f));
            go.transform.localScale = Vector3.one * syrScale;
            ItemModelFactory.ToneDownObjectMaterials(go, 0.54f, 0.24f, 0.10f);
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.transform.position = pos + Vector3.up * 0.03f;
            go.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            go.transform.localScale = new Vector3(0.65f, 1.0f, 0.65f) * syrScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.18f, 0.48f, 0.30f), 0.30f, 0.18f);
        }

        go.name = objName;
        SphereCollider sc = go.GetComponent<SphereCollider>();
        if (sc == null) sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 1.5f;

        ItemPickup ip = go.GetComponent<ItemPickup>();
        if (ip == null) ip = go.AddComponent<ItemPickup>();
        ip.itemType = ItemPickup.ItemType.Health;
        ip.healAmount = 35f;
        ip.preserveCustomScale = true;
        ip.requireConfirmation = true;
        ip.pickupRange = 0.65f;
        ip.verticalPickupRange = 0.85f;

        spawnedSupportObjects.Add(go);
    }

    private void AdjustPreplacedSceneEnemies(GameObject[] roots)
    {
        float enemyMul = Mathf.Max(1f, map7ScaleMultiplier * 0.88f);
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            EnemyAI e = roots[i].GetComponent<EnemyAI>();
            if (e != null && e.species != EnemyAI.EnemySpecies.FinalBoss)
            {
                e.preserveCustomScale = true;
                e.transform.localScale = (e.species == EnemyAI.EnemySpecies.Ant
                    ? new Vector3(0.0475f, 0.0475f, 0.0475f)
                    : new Vector3(0.019f, 0.019f, 0.019f)) * enemyMul;
                e.moveSpeed = 0.22f * enemyMul;
                e.patrolSpeed = 0.14f * enemyMul;
                e.attackRange = 0.14f * enemyMul;
                e.minStopDistance = 0.09f * enemyMul;
                e.detectionRange = 0.50f * enemyMul;
                e.territoryRadius = 0.40f * enemyMul;
                e.healthBarHeightOffset = 0.06f * enemyMul;
                e.healthBarVisibleDistance = 0.95f * enemyMul;

                Vector3 p = e.transform.position;
                p.x = Mathf.Clamp(p.x, roomMinX + 0.25f, roomMaxX - 0.25f);
                p.z = Mathf.Clamp(p.z, roomMinZ + 0.22f, roomMaxZ - 0.22f);
                p.y = roomFloorY;
                e.transform.position = p;
                e.territoryCenter = p;
                e.RebuildWaypoints();
            }
        }
    }

    // =========================================================================
    // ĐIỀU PHỐI 4 MISSION CỦA QUEST_MAIN_MAP7
    // =========================================================================
    void Update()
    {
        if (InputCompat.GetKeyDown(KeyCode.O)) showTracker = !showTracker;
        if (InputCompat.GetKeyDown(KeyCode.F10)) showQuickHelp = !showQuickHelp;
        if (InputCompat.GetKeyDown(KeyCode.F9))
        {
            ResetMap7QuestForTesting();
            return;
        }

        AnimateReactorAndBeams();

        if (endingManager != null && endingManager.IsEndingActive) return;
        if (PowerNodePuzzleUI.IsPuzzleOpen || CodeLockPuzzleUI.IsPuzzleOpen) return;
        if (InventoryManager.Instance != null &&
            (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen))
            return;

        if (PlayerController.Instance == null) return;
        Vector3 playerPos = PlayerController.Instance.transform.position;

        // Đồng bộ cờ thu thập USB Dữ Liệu Nghiên Cứu (Mục 3)
        if (InventoryManager.Instance != null &&
            InventoryManager.Instance.HasItem(ItemModelFactory.IdResearchUsb, 1))
        {
            if (missions.Count > 4 && !missions[4].isCompleted)
            {
                missions[4].currentCount = 1;
                missions[4].isCompleted = true;
            }
            if (PlayerPrefs.GetInt("PS_USB_COLLECTED", 0) == 0)
            {
                PlayerPrefs.SetInt("PS_USB_COLLECTED", 1);
                PlayerPrefs.Save();
                ItemPickup.ShowToast("💾 Hoàn thành mục tiêu: [USB Dữ Liệu Nghiên Cứu] — Đã mở khóa True Ending!");
            }
        }

        if (InputCompat.GetKeyDown(KeyCode.E))
        {
            TryHandleContextualInteract(playerPos);
        }
    }

    private void AnimateReactorAndBeams()
    {
        // Quay vòng lượng tử trên Máy Chính (nhanh dần theo số Trạm Năng Lượng đã bật)
        float speedFactor = coreInserted ? (1f + poweredNodesCount * 0.85f) : 0.25f;
        if (outerQuantumRing != null)
            outerQuantumRing.Rotate(0f, 55f * speedFactor * Time.deltaTime, 18f * speedFactor * Time.deltaTime, Space.Self);
        if (innerQuantumRing != null)
            innerQuantumRing.Rotate(35f * speedFactor * Time.deltaTime, -75f * speedFactor * Time.deltaTime, 0f, Space.Self);

        if (coreInserted && insertedCoreVisual != null && insertedCoreVisual.gameObject.activeSelf)
            insertedCoreVisual.Rotate(0f, 130f * Time.deltaTime, 0f, Space.Self);

        // Quay vòng tụ & dịch chuyển hạt xung dọc 3 Tia VFX nối về Máy Chính
        for (int i = 0; i < 3; i++)
        {
            if (powerNodeRoots[i] != null && nodePoweredStates[i])
            {
                Transform cap = powerNodeRoots[i].Find("CapacitorRing");
                if (cap != null) cap.Rotate(0f, 220f * Time.deltaTime, 0f, Space.Self);
            }

            EnergyBeamVfxLink beam = energyBeams[i];
            if (beam != null && beam.active && beam.root != null)
            {
                float pulseWidth = 0.095f + Mathf.Sin(Time.time * 10f + i * 1.5f) * 0.022f;
                beam.outerGlow.startWidth = pulseWidth;
                beam.outerGlow.endWidth = pulseWidth * 0.85f;

                if (beam.pulseOrbs != null)
                {
                    for (int k = 0; k < beam.pulseOrbs.Length; k++)
                    {
                        if (beam.pulseOrbs[k] == null) continue;
                        float t = Mathf.Repeat(Time.time * 1.35f + k * 0.5f + i * 0.25f, 1f);
                        beam.pulseOrbs[k].position = Vector3.Lerp(beam.startPos, beam.endPos, t);
                    }
                }
            }
        }
    }

    private void TryHandleContextualInteract(Vector3 playerPos)
    {
        // 1. Kiểm tra Bệ Lắp Lõi Kích Hoạt (Mission 1)
        Vector3 socketPos = GetCoreSocketWorldPos();
        if (!coreInserted && HorizontalDist(playerPos, socketPos) <= 0.82f)
        {
            InteractWithCoreSocket();
            return;
        }

        // 2. Kiểm tra 3 Trạm Năng Lượng Phụ (Mission 2)
        int nearestNode = GetNearestInteractablePowerNode(playerPos, 0.85f);
        if (nearestNode >= 0)
        {
            InteractWithPowerNode(nearestNode);
            return;
        }

        // 3. Kiểm tra Bảng Khóa CodeLock Máy Phục Hồi Kích Thước (Mission 4)
        Vector3 termPos = GetCodeTerminalWorldPos();
        if (HorizontalDist(playerPos, termPos) <= 0.85f)
        {
            InteractWithCodeLockTerminal();
        }
    }

    // --- MISSION 1: MS_ROOM7_INSERT_CORE ---
    public void InteractWithCoreSocket()
    {
        if (coreInserted)
        {
            ItemPickup.ShowToast("✔ Lõi Kích Hoạt đã được lắp vào Máy Trung Tâm!");
            return;
        }

        bool hasCore = InventoryManager.Instance == null || InventoryManager.Instance.HasItem("catalyst_core", 1);
        if (!hasCore)
        {
            ItemPickup.ShowToast("🔒 Cần [Lõi Kích Hoạt - Catalyst Core] để lắp vào bệ Máy Trung Tâm!");
            return;
        }

        if (InventoryManager.Instance != null)
            InventoryManager.Instance.RemoveItem("catalyst_core", 1);

        coreInserted = true;
        missions[0].currentCount = 1;
        missions[0].isCompleted = true;
        activeMissionIndex = 1;

        if (insertedCoreVisual != null)
            insertedCoreVisual.gameObject.SetActive(true);

        if (socketOrbRenderer != null)
            socketOrbRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.36f), 0.35f, 0.26f);

        GameAudioManager.PlayMissionComplete();
        ItemPickup.ShowToast("💎 ĐÃ LẮP LÕI KÍCH HOẠT! Máy báo thiếu áp — Hãy khởi động 3 Trạm Năng Lượng Phụ [E]!");
    }

    // --- MISSION 2: MS_ROOM7_POWER_NODES ---
    public void InteractWithPowerNode(int nodeIndex)
    {
        if (nodeIndex < 0 || nodeIndex >= 3) return;

        if (!coreInserted)
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast("⚠️ Hãy lắp [Lõi Kích Hoạt] vào bệ Máy Trung Tâm ở giữa phòng trước!");
            return;
        }

        if (nodePoweredStates[nodeIndex])
        {
            ItemPickup.ShowToast($"✔ Trạm Năng Lượng Phụ #{nodeIndex + 1} đã hoạt động và đang truyền tia năng lượng!");
            return;
        }

        if (powerNodePuzzleUI != null)
        {
            powerNodePuzzleUI.OpenNodePuzzle(nodeIndex, OnPowerNodeSolved);
        }
    }

    private void OnPowerNodeSolved(int nodeIndex)
    {
        if (nodeIndex < 0 || nodeIndex >= 3 || nodePoweredStates[nodeIndex]) return;

        nodePoweredStates[nodeIndex] = true;
        poweredNodesCount = Mathf.Clamp(poweredNodesCount + 1, 0, 3);
        missions[1].currentCount = poweredNodesCount;

        GameAudioManager.PlayMissionComplete();

        // Chuyển màu Trạm Năng Lượng sang trạng thái Đã Kích Hoạt & Bật Tia Năng Lượng VFX nối về Máy Chính
        SetPowerNodeVisualActive(nodeIndex, true);
        if (energyBeams[nodeIndex] != null && energyBeams[nodeIndex].root != null)
        {
            energyBeams[nodeIndex].active = true;
            energyBeams[nodeIndex].root.SetActive(true);
        }

        if (poweredNodesCount >= 3)
        {
            missions[1].isCompleted = true;
            activeMissionIndex = 2;

            if (collectorApexRenderer != null)
                collectorApexRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.42f), 0.36f, 0.28f);

            StartCoroutine(SpawnFinalBossSequenceRoutine());
        }
        else
        {
            ItemPickup.ShowToast($"⚡ Đã cấp điện Trạm Năng Lượng ({poweredNodesCount}/3)! Tiếp tục khởi động trạm còn lại!");
        }
    }

    private void SetPowerNodeVisualActive(int idx, bool active)
    {
        Transform node = powerNodeRoots[idx];
        if (node == null) return;

        Color activeCol = idx == 0
            ? new Color(0.18f, 0.48f, 0.56f)
            : (idx == 1 ? new Color(0.56f, 0.44f, 0.18f) : new Color(0.42f, 0.24f, 0.54f));

        Material mat = active
            ? ItemModelFactory.MakeMat(activeCol, 0.36f, 0.25f)
            : ItemModelFactory.MakeMat(new Color(0.54f, 0.16f, 0.16f), 0.34f, 0.22f);

        Transform panel = FindDeep(node, "ControlPanel");
        if (panel != null && panel.GetComponent<Renderer>() != null)
            panel.GetComponent<Renderer>().sharedMaterial = mat;

        Transform tip = FindDeep(node, "BeamEmitterTip");
        if (tip != null && tip.GetComponent<Renderer>() != null)
            tip.GetComponent<Renderer>().sharedMaterial = mat;

        Transform plasma = FindDeep(node, "PlasmaCore");
        if (plasma != null && plasma.GetComponent<Renderer>() != null)
            plasma.GetComponent<Renderer>().sharedMaterial = mat;

        Transform ptTr = FindDeep(node, "NodePointLight");
        if (ptTr != null && ptTr.GetComponent<Light>() != null)
        {
            Light pt = ptTr.GetComponent<Light>();
            pt.enabled = false;
        }
    }

    // --- MISSION 3: MS_ROOM7_FINAL_BOSS ---
    private IEnumerator SpawnFinalBossSequenceRoutine()
    {
        if (bossSpawned) yield break;
        bossSpawned = true;

        ItemPickup.ShowToast("🚨 ĐÃ KẾT NỐI ĐỦ 3 TIA NĂNG LƯỢNG! CẢNH BÁO: THỦ LĨNH ĐỘT BIẾN XUẤT HIỆN!");
        PlayBossBattleMusic(false);

        yield return new WaitForSeconds(0.85f);

        Vector3 bossSpawnPos = new Vector3(
            centralMachinePos.x - 1.05f,
            roomFloorY,
            Mathf.Lerp(roomMinZ, roomMaxZ, 0.44f));

        float bossScale = 0.032f * Mathf.Max(0.5f, finalBossSizeMultiplier) * Mathf.Max(1f, map7ScaleMultiplier);
        GameObject bossGo = LoadOrBuildFinalBossObject();
        bossGo.name = "Boss_Final_MutantOverlord";
        bossGo.transform.position = bossSpawnPos;
        bossGo.transform.localScale = Vector3.one * bossScale;
        if (PlayerController.Instance != null)
        {
            Vector3 toPlayer = PlayerController.Instance.transform.position - bossSpawnPos;
            toPlayer.y = 0f;
            bossGo.transform.rotation = toPlayer.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(toPlayer.normalized)
                : Quaternion.Euler(0f, 180f, 0f);
        }
        else
        {
            bossGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        }
        bossGo.SetActive(true);

        FinalBossAI bossAI = bossGo.GetComponent<FinalBossAI>();
        if (bossAI == null) bossAI = bossGo.AddComponent<FinalBossAI>();

        bossAI.worldScaleFactor = map7ScaleMultiplier;
        bossAI.centralMachinePos = centralMachinePos;
        bossAI.arenaMinX = roomMinX + 0.22f;
        bossAI.arenaMaxX = roomMaxX - 0.22f;
        bossAI.arenaMinZ = roomMinZ + 0.20f;
        bossAI.arenaMaxZ = roomMaxZ - 0.22f;
        bossAI.floorY = roomFloorY;
        bossAI.antMinionPrefab = cachedAntPrefab;
        bossAI.beetleMinionPrefab = cachedBeetlePrefab;
        bossAI.healthSyringePrefab = cachedSyringePrefab;
        bossAI.SetBossWorldScale(bossScale, finalBossSizeMultiplier);

        bossAI.OnPhase2Triggered -= HandleBossEnteredPhase2;
        bossAI.OnPhase2Triggered += HandleBossEnteredPhase2;
        bossAI.OnBossDefeated -= HandleFinalBossDefeated;
        bossAI.OnBossDefeated += HandleFinalBossDefeated;

        spawnedFinalBoss = bossAI;
    }

    private GameObject LoadOrBuildFinalBossObject()
    {
        float bossScale = 0.032f * Mathf.Max(0.5f, finalBossSizeMultiplier) * Mathf.Max(1f, map7ScaleMultiplier);
        GameObject built = CreateRuntimeFinalBossInstance(cachedBeetlePrefab);
        built.transform.localScale = Vector3.one * bossScale;
        return built;
    }

    public static GameObject CreateRuntimeFinalBossInstance(GameObject beetleTemplate)
    {
        GameObject bossRoot;
        if (beetleTemplate != null)
        {
            bossRoot = Instantiate(beetleTemplate);
            bossRoot.transform.localScale = Vector3.one * 0.175f; // Tỷ lệ Thủ Lĩnh Đột Biến nhỉnh hơn nhân vật vừa đẹp
        }
        else
        {
            bossRoot = new GameObject("Boss_Final_Fallback");
            Material carapace = ItemModelFactory.MakeMat(new Color(0.16f, 0.08f, 0.22f), 0.30f, 0.08f);
            ItemModelFactory.Ball(bossRoot.transform, "Thorax", carapace, new Vector3(0f, 1.0f, 0f), new Vector3(2.2f, 1.6f, 2.8f));
            ItemModelFactory.Ball(bossRoot.transform, "Head", carapace, new Vector3(0f, 1.1f, 1.4f), new Vector3(1.4f, 1.2f, 1.4f));
            bossRoot.transform.localScale = Vector3.one * 0.22f;
        }

        // Khóa ngay species = FinalBoss & preserveCustomScale = true trước khi EnemyAI.Start() chạy (ngăn prefab gốc ép scale về 0.019!)
        EnemyAI ai = bossRoot.GetComponent<EnemyAI>();
        if (ai == null) ai = bossRoot.AddComponent<EnemyAI>();
        ai.species = EnemyAI.EnemySpecies.FinalBoss;
        ai.preserveCustomScale = true;
        ai.externalAIControl = true;
        ai.showHealthBar = false;

        // Chất liệu vỏ giáp đột biến tím than trầm đồng bộ ánh sáng Phòng Lõi
        Renderer[] bodyRenderers = bossRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            Renderer r = bodyRenderers[i];
            if (r == null || r.sharedMaterial == null) continue;
            Material bossMat = new Material(r.sharedMaterial);
            bossMat.color = new Color(0.28f, 0.16f, 0.35f);
            if (bossMat.HasProperty("_BaseColor"))
                bossMat.SetColor("_BaseColor", new Color(0.28f, 0.16f, 0.35f));
            if (bossMat.HasProperty("_Smoothness"))
                bossMat.SetFloat("_Smoothness", 0.28f);
            if (bossMat.HasProperty("_EmissionColor"))
            {
                bossMat.EnableKeyword("_EMISSION");
                bossMat.SetColor("_EmissionColor", new Color(0.08f, 0.02f, 0.06f));
            }
            r.sharedMaterial = bossMat;
        }

        // Gắn Vương Miện Gai Tinh Thể Đột Biến ôm sát mai lưng Boss (tương thích chuẩn với hệ xương 0.01 của Nightmare Beetle)
        if (bossRoot.transform.Find("MutantBossCrownAndSpines") == null)
        {
            GameObject crown = ItemModelFactory.BuildFinalBossArmorAttachment();
            crown.transform.SetParent(bossRoot.transform, false);
            crown.transform.localPosition = new Vector3(0f, 0.52f, -0.08f);
            crown.transform.localScale = Vector3.one * 0.88f;
        }

        FinalBossAI bossComp = bossRoot.GetComponent<FinalBossAI>();
        if (bossComp == null) bossComp = bossRoot.AddComponent<FinalBossAI>();
        bossComp.SetBossWorldScale(bossRoot.transform.localScale.x, 1.52f);

        return bossRoot;
    }

    private void HandleBossEnteredPhase2()
    {
        PlayBossBattleMusic(true);
    }

    private void HandleFinalBossDefeated()
    {
        if (bossDefeated) return;
        bossDefeated = true;

        missions[2].currentCount = 1;
        missions[2].isCompleted = true;
        activeMissionIndex = 3;

        PlayReactorAmbientMusic();

        // Mở khóa Bảng Điều Khiển CodeLock trên Máy Phục Hồi Kích Thước
        Material readyMat = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.36f), 0.35f, 0.26f);
        if (terminalScreenRenderer != null) terminalScreenRenderer.sharedMaterial = readyMat;
        if (terminalBeaconRenderer != null) terminalBeaconRenderer.sharedMaterial = readyMat;

        // Rơi item cốt lõi USB Dữ Liệu Nghiên Cứu gần bệ Máy Trung Tâm để người chơi nhặt xét 4 Ending
        Vector3 usbDropPos = sizeRestorerMachineRoot != null
            ? sizeRestorerMachineRoot.position + new Vector3(0.18f, 0.02f, -0.18f)
            : new Vector3(0f, 0.02f, 0f);
        ItemPickup.CreateWorldDropById(ItemModelFactory.IdResearchUsb, usbDropPos);
        ItemPickup.ShowToast("💾 Boss rơi [USB Dữ Liệu Nghiên Cứu] gần Máy Trung Tâm! Hãy nhặt USB trước khi kích hoạt máy.");
    }

    private void HandleAnyEnemyKilledInRoom7(EnemyAI killed)
    {
        if (killed == null) return;
        totalEnemiesDefeatedInMap7++;
    }

    // --- MISSION 4: MS_ROOM7_ACTIVATE_MACHINE ---
    public void InteractWithCodeLockTerminal()
    {
        if (machineActivated) return;

        if (!coreInserted)
        {
            ItemPickup.ShowToast("🔒 Máy chưa có Lõi Kích Hoạt! Hãy lắp Lõi vào bệ bên trái trước!");
            return;
        }

        if (poweredNodesCount < 3)
        {
            ItemPickup.ShowToast($"🔒 Chưa đủ nguồn điện! Hãy khởi động đủ 3/3 Trạm Năng Lượng Phụ ({poweredNodesCount}/3)!");
            return;
        }

        if (!bossDefeated)
        {
            ItemPickup.ShowToast("⚔️ Thủ Lĩnh Đột Biến đang phong tỏa bảng điều khiển! Hãy tiêu diệt Boss trước!");
            return;
        }

        if (!PlayerHealth.usedAntidote)
        {
            ItemPickup.ShowToast("🧪 Lưu ý: Bạn chưa uống [Thuốc Giải Độc Hóa Lớn] — kích hoạt ngay sẽ vào nhánh Ending khác!");
        }

        if (codeLockPuzzleUI != null)
        {
            codeLockPuzzleUI.OpenCodeLock(STARTUP_CODE, OnMachineCodeUnlocked);
        }
    }

    private void OnMachineCodeUnlocked()
    {
        if (machineActivated) return;
        machineActivated = true;

        missions[3].currentCount = 1;
        missions[3].isCompleted = true;
        activeMissionIndex = missions.Count;
        questFullyCompleted = true;

        PlayerPrefs.SetInt(PREFS_KEY_COMPLETED, 1);
        PlayerPrefs.Save();

        float elapsedSec = Mathf.Max(1f, Time.time - mapStartTime);
        if (endingManager != null)
        {
            endingManager.StartEndingSequence(elapsedSec, Mathf.Max(1, totalEnemiesDefeatedInMap7));
        }
    }

    public void ResetMap7QuestForTesting()
    {
        StopAllCoroutines();
        PlayerPrefs.DeleteKey(PREFS_KEY_COMPLETED);
        PlayerPrefs.DeleteKey("PS_USB_COLLECTED");
        PlayerPrefs.Save();

        if (powerNodePuzzleUI != null) powerNodePuzzleUI.ClosePuzzle();
        if (codeLockPuzzleUI != null) codeLockPuzzleUI.CloseCodeLock();
        if (endingManager != null) endingManager.ResetEndingState();

        if (spawnedFinalBoss != null)
        {
            spawnedFinalBoss.CleanupAllBossEntities();
            Destroy(spawnedFinalBoss.gameObject);
            spawnedFinalBoss = null;
        }

        InitMissions();
        mapStartTime = Time.time;

        if (insertedCoreVisual != null) insertedCoreVisual.gameObject.SetActive(false);

        Material standbyRed = ItemModelFactory.MakeMat(new Color(0.54f, 0.16f, 0.16f), 0.35f, 0.24f);
        if (socketOrbRenderer != null) socketOrbRenderer.sharedMaterial = standbyRed;
        if (terminalScreenRenderer != null) terminalScreenRenderer.sharedMaterial = standbyRed;
        if (terminalBeaconRenderer != null) terminalBeaconRenderer.sharedMaterial = standbyRed;
        if (collectorApexRenderer != null) collectorApexRenderer.sharedMaterial = standbyRed;

        for (int i = 0; i < 3; i++)
        {
            SetPowerNodeVisualActive(i, false);
            if (energyBeams[i] != null && energyBeams[i].root != null)
            {
                energyBeams[i].active = false;
                energyBeams[i].root.SetActive(false);
            }
        }

        EnsurePlayerAndCameraInRoom7();
        EnsurePlayerQuestItemsAndSupportSyringes();
        PlayReactorAmbientMusic();

        ItemPickup.ShowToast("🔄 Đã Reset nhiệm vụ Map 7 (QUEST_MAIN_MAP7)!");
    }

    // =========================================================================
    // TIỆN ÍCH & HUD GIAO DIỆN ĐỒNG BỘ MAP 1 & MAP 6
    // =========================================================================
    private Vector3 GetCoreSocketWorldPos()
    {
        if (sizeRestorerMachineRoot == null) return centralMachinePos;
        Transform ped = sizeRestorerMachineRoot.Find("CoreSocketPedestal");
        return ped != null ? ped.position : sizeRestorerMachineRoot.position;
    }

    private Vector3 GetCodeTerminalWorldPos()
    {
        if (sizeRestorerMachineRoot == null) return centralMachinePos;
        Transform term = sizeRestorerMachineRoot.Find("CodeLockTerminal");
        return term != null ? term.position : sizeRestorerMachineRoot.position;
    }

    private int GetNearestInteractablePowerNode(Vector3 playerPos, float maxDist)
    {
        int best = -1;
        float bestD = maxDist;
        for (int i = 0; i < 3; i++)
        {
            if (powerNodeRoots[i] == null) continue;
            float d = HorizontalDist(playerPos, powerNodeRoots[i].position);
            if (d <= bestD)
            {
                bestD = d;
                best = i;
            }
        }
        return best;
    }

    private string GetActiveGuidanceText()
    {
        if (questFullyCompleted)
            return "🏆 Đã kích hoạt Máy Phục Hồi Kích Thước — Chiến dịch hoàn tất!";

        switch (activeMissionIndex)
        {
            case 0:
                return "💡 Tới bệ bên trái Máy Phóng Đại giữa phòng bấm [E] lắp Lõi Kích Hoạt";
            case 1:
                return $"⚡ Tới 3 Trạm Năng Lượng Phụ quanh phòng bấm [E] giải mạch ({poweredNodesCount}/3)";
            case 2:
                return "⚔️ Tiêu diệt Thủ Lĩnh Đột Biến (dưới 50% HP Boss tăng tốc & gọi quái!)";
            case 3:
                return $"🔐 Tới Bảng CodeLock bên phải Máy Chính bấm [E] nhập mã [{STARTUP_CODE}]";
            default:
                return "[F2] Ẩn/Hiện | [F1] Phím tắt";
        }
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
        headerStyle.normal.textColor = new Color(0.45f, 0.94f, 1f);

        missionCurrentStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Bold,
            wordWrap = false
        };
        missionCurrentStyle.normal.textColor = new Color(1f, 0.88f, 0.28f, 1f);

        missionDoneStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Italic,
            wordWrap = false
        };
        missionDoneStyle.normal.textColor = new Color(0.52f, 0.85f, 0.60f, 0.60f);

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
            fontStyle = FontStyle.Italic,
            wordWrap = true
        };
        hintStyle.normal.textColor = new Color(0.72f, 0.92f, 0.98f, 0.94f);

        mapBannerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleRight,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        mapBannerStyle.normal.textColor = new Color(0.65f, 0.96f, 1f, 0.95f);

        worldTagStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 10
        };
        worldTagStyle.normal.textColor = new Color(0.42f, 0.96f, 1f);

        actionBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        actionBtnStyle.normal.textColor = new Color(1f, 0.95f, 0.42f);

        modalBodyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 11,
            wordWrap = true
        };
        modalBodyStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (endingManager != null && endingManager.IsEndingActive) return;
        if ((ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen) return;
        EnsureStyles();

        float uiScale = ProjectShrink.UI.GameHudTheme.GetUiScale();
        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

        int doneCount = 0;
        for (int i = 0; i < missions.Count; i++) if (missions[i].isCompleted) doneCount++;
        int incompleteCount = missions.Count - doneCount;

        if (incompleteCount > 0 && !questFullyCompleted)
        {
            if (showTracker)
            {
                float w = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
                float rowH = ProjectShrink.UI.GameHudTheme.QuestRowHeight;
                float h = 40f + incompleteCount * rowH + 34f;
                float x = vW - w - 12f;
                float topY = 10f;

                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, topY, w, h), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.88f);

                GUI.Label(new Rect(x + 10f, topY + 6f, w - 76f, 20f), $"NHIỆM VỤ MAP 7 ({doneCount}/{missions.Count})", ProjectShrink.UI.GameHudTheme.HeaderStyle);
                if (GUI.Button(new Rect(x + w - 64f, topY + 6f, 28f, 18f), "?", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showQuickHelp = !showQuickHelp;
                if (GUI.Button(new Rect(x + w - 34f, topY + 6f, 28f, 18f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showTracker = false;

                float prog01 = missions.Count > 0 ? (float)doneCount / missions.Count : 0f;
                ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(x + 10f, topY + 29f, w - 18f, 5f), prog01, ProjectShrink.UI.GameHudTheme.AccentEmerald);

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
                    GUIStyle st = isCurrent
                        ? ProjectShrink.UI.GameHudTheme.TaskActiveStyle
                        : ProjectShrink.UI.GameHudTheme.TaskLockedStyle;
                    string prog = m.targetCount > 1 ? $" ({m.currentCount}/{m.targetCount})" : "";
                    GUI.Label(new Rect(x + 10f, y, w - 16f, rowH), $"{prefix}{i + 1}. {m.title}{prog}", st);
                    y += rowH;
                }

                GUI.Label(new Rect(x + 10f, y + 3f, w - 16f, 28f), GetActiveGuidanceText(), ProjectShrink.UI.GameHudTheme.FooterStyle);
            }
            else
            {
                Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, 10f, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
                if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 7 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showTracker = true;
            }
        }

        if (!PowerNodePuzzleUI.IsPuzzleOpen && !CodeLockPuzzleUI.IsPuzzleOpen &&
            (InventoryManager.Instance == null || (!InventoryManager.Instance.isInventoryOpen && !InventoryManager.Instance.isCraftingOpen)))
        {
            DrawWorldInteractions(vW, vH, uiScale);
        }

        if (showQuickHelp)
        {
            float hw = 330f;
            float hh = 148f;
            float hx = (vW - hw) * 0.5f;
            float hy = (vH - hh) * 0.5f;
            GUI.color = new Color(0.05f, 0.08f, 0.13f, 0.96f);
            GUI.DrawTexture(new Rect(hx, hy, hw, hh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(hx + 10f, hy + 8f, hw - 20f, 20f), "⌨️ PHÍM TẮT MAP 7 (PHÒNG LÕI TRUNG TÂM)", worldTagStyle);
            GUI.Label(new Rect(hx + 14f, hy + 30f, hw - 28f, 86f),
                "• W/A/S/D: Di chuyển | Shift: Chạy & Né đòn | Space: Nhảy\n" +
                "• Chuột trái / J / K / L / F: Đánh bại Thủ Lĩnh Đột Biến\n" +
                "• E: Lắp Lõi Kích Hoạt / Giải 3 Trạm Năng Lượng / Nhập CodeLock\n" +
                "• B: Túi đồ | H: Dùng Ống Máu | F2: Ẩn/Hiện Quest | F9: Reset test", modalBodyStyle);
            if (GUI.Button(new Rect(hx + (hw - 88f) * 0.5f, hy + hh - 28f, 88f, 22f), "Đóng [F1]"))
                showQuickHelp = false;
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    private void DrawWorldInteractions(float vW, float vH, float uiScale)
    {
        if (PlayerController.Instance == null) return;
        if (cachedMainCam == null) cachedMainCam = Camera.main;
        if (cachedMainCam == null) return;

        Vector3 playerPos = PlayerController.Instance.transform.position;

        // 1. Nhãn nổi trên Máy Phục Hồi Kích Thước & 2 Bệ Tương Tác
        if (sizeRestorerMachineRoot != null)
        {
            Vector3 socketPos = GetCoreSocketWorldPos();
            Vector3 termPos = GetCodeTerminalWorldPos();
            float dSocket = HorizontalDist(playerPos, socketPos);
            float dTerm = HorizontalDist(playerPos, termPos);
            float dCenter = HorizontalDist(playerPos, sizeRestorerMachineRoot.position);

            if (dCenter <= 2.40f && !(bossSpawned && !bossDefeated))
            {
                string machineLabel = !coreInserted
                    ? "⚛️ Máy Phục Hồi Kích Thước (Chưa lắp Lõi [E])"
                    : (poweredNodesCount < 3
                        ? $"⚛️ Máy Phóng Đại: Đang nạp nguồn ({poweredNodesCount}/3 Trạm)"
                        : "🔐 Bảng CodeLock đã sẵn sàng [E]!");

                DrawFloatingWorldBadge(sizeRestorerMachineRoot.position + Vector3.up * 0.92f, machineLabel, vW, vH, uiScale);
            }

            if (!coreInserted && dSocket <= 0.85f)
            {
                DrawBottomRightActionCard(
                    "💎 BỆ LẮP LÕI MÁY PHỤC HỒI KÍCH THƯỚC",
                    "⚡ [Phím E] Đặt Lõi Kích Hoạt (Catalyst Core)",
                    vW, vH, () => InteractWithCoreSocket());
                return;
            }

            if (bossDefeated && !machineActivated && dTerm <= 0.88f)
            {
                DrawBottomRightActionCard(
                    "🔐 KHÓA SỐ KHỞI ĐỘNG MÁY PHÓNG ĐẠI",
                    $"🎛️ [Phím E] Nhập Mã Khởi Động ({STARTUP_CODE})",
                    vW, vH, () => InteractWithCodeLockTerminal());
                return;
            }
        }

        // 2. Nhãn nổi & Nút bấm ở 3 Trạm Năng Lượng Phụ
        string[] stationNames = { "Trạm Phụ #1 (Alpha)", "Trạm Phụ #2 (Beta)", "Trạm Phụ #3 (Gamma)" };
        char[] stationDigits = { '0', '7', '4' };
        for (int i = 0; i < 3; i++)
        {
            if (powerNodeRoots[i] == null) continue;
            float dNode = HorizontalDist(playerPos, powerNodeRoots[i].position);
            if (dNode <= 2.15f)
            {
                string badge = nodePoweredStates[i]
                    ? $"✔ {stationNames[i]} — ĐÃ CẤP ĐIỆN [Mã: {stationDigits[i]}]"
                    : $"⚡ {stationNames[i]} — Chờ khởi động [E]";
                DrawFloatingWorldBadge(powerNodeRoots[i].position + Vector3.up * 0.56f, badge, vW, vH, uiScale);
            }

            if (dNode <= 0.86f && !nodePoweredStates[i])
            {
                int captured = i;
                string btnText = coreInserted
                    ? $"🔌 [Phím E] Giải Mạch Khởi Động {stationNames[i]}"
                    : "🔒 Hãy lắp Lõi Kích Hoạt vào Máy Chính trước";
                DrawBottomRightActionCard($"⚡ {stationNames[i].ToUpper()}", btnText, vW, vH, () => InteractWithPowerNode(captured));
                return;
            }
        }
    }

    private void DrawFloatingWorldBadge(Vector3 worldPos, string text, float vW, float vH, float uiScale)
    {
        Vector3 sp = cachedMainCam.WorldToScreenPoint(worldPos);
        if (sp.z <= 0.05f) return;

        float lw = Mathf.Max(180f, text.Length * 5.5f + 16f);
        float lh = 20f;
        float sx = Mathf.Clamp((sp.x / uiScale) - lw * 0.5f, 12f, vW - lw - 12f);
        float sy = Mathf.Clamp(((Screen.height - sp.y) / uiScale) - lh * 0.5f, 32f, vH - lh - 76f);

        GUI.color = new Color(0.04f, 0.08f, 0.14f, 0.84f);
        GUI.DrawTexture(new Rect(sx, sy, lw, lh), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(sx, sy, lw, lh), text, worldTagStyle);
    }

    private void DrawBottomRightActionCard(string title, string buttonLabel, float vW, float vH, System.Action onClick)
    {
        float boxW = 282f;
        float boxH = 56f;
        float boxX = vW - boxW - 14f;
        float boxY = vH - boxH - 14f;

        GUI.color = new Color(0.20f, 0.88f, 1.0f, 0.92f);
        GUI.DrawTexture(new Rect(boxX - 1.5f, boxY - 1.5f, boxW + 3f, boxH + 3f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.95f);
        GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(boxX + 6f, boxY + 4f, boxW - 12f, 20f), title, worldTagStyle);
        if (GUI.Button(new Rect(boxX + 12f, boxY + 26f, boxW - 24f, 23f), buttonLabel, actionBtnStyle))
        {
            onClick?.Invoke();
        }
    }

    // =========================================================================
    // HÀM HỖ TRỢ DỰNG VA CHẠM & TẢI PREFAB
    // =========================================================================
    private GameObject LoadOrBuildPrefab(string assetPath, System.Func<GameObject> fallbackBuilder)
    {
        if (fallbackBuilder != null)
            return fallbackBuilder();

        GameObject prefab = null;
#if UNITY_EDITOR
        prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
#endif
        if (prefab != null)
            return Instantiate(prefab);
        return new GameObject("FallbackProp");
    }

    private static void AddWorldSolidBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = false;
        bc.size = size;
    }

    private static void EnsureFittedSolidCollider(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs == null || rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            if (rs[i] != null) b.Encapsulate(rs[i].bounds);
        }
        BoxCollider bc = go.GetComponent<BoxCollider>();
        if (bc == null) bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = false;
        bc.center = go.transform.InverseTransformPoint(b.center);
        Vector3 ls = go.transform.lossyScale;
        bc.size = new Vector3(
            b.size.x / Mathf.Max(0.001f, ls.x),
            b.size.y / Mathf.Max(0.001f, ls.y),
            b.size.z / Mathf.Max(0.001f, ls.z));
    }

    private static void CreateInteriorPointLight(Transform parent, string name, Vector3 pos, Color col, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light pt = go.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = col;
        pt.intensity = intensity;
        pt.range = range;
        pt.shadows = LightShadows.None;
    }

    private static Transform FindDeep(Transform root, string exactName)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == exactName) return all[i];
        }
        return null;
    }

    private static float HorizontalDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static void OptimizeSceneRenderers(GameObject[] roots)
    {
        Application.targetFrameRate = 120;
        QualitySettings.vSyncCount = 0;
        QualitySettings.shadows = ShadowQuality.Disable;
        QualitySettings.antiAliasing = 0;

        GameObject[] currentRoots = SceneManager.GetActiveScene().GetRootGameObjects();

        // 1. Giảm 99.7% đa giác (từ 123 triệu tam giác xuống ~250k tam giác), ẩn tấm trần khuất Camera & gộp GPU Instancing
        Map7RuntimeMeshOptimizer.OptimizeRoom7Scene(currentRoots, 1.15f);

        // 2. Tắt toàn bộ Shadow / Probe / MotionVector trên cả mô hình tĩnh lẫn vật phẩm tạo mới ở Runtime
        for (int i = 0; i < currentRoots.Length; i++)
        {
            if (currentRoots[i] == null) continue;
            Renderer[] rs = currentRoots[i].GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < rs.Length; r++)
            {
                Renderer rd = rs[r];
                if (rd == null) continue;
                rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rd.receiveShadows = false;
                rd.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                rd.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                rd.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
        }
    }
}
