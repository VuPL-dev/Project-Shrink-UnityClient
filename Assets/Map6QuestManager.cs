using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hệ thống Nhiệm Vụ Cốt Truyện & Giải Đố Map 6: Phòng Nghiên Cứu Huyết Thanh (ROOM_06_SERUM_LAB)
/// - Chạy hoàn toàn bằng Code Runtime theo đúng kiến trúc của Map1QuestManager (GIỮ NGUYÊN 100% bản đồ Map6.unity đã dựng sẵn!).
/// - Tự động đo kích thước phòng Map 6 gốc (da31c1fafa28cb61f2b5251795a3ce22 & 41299fac415b837826d65a1ae6a90f82)
///   để đặt nhân vật, camera 2.5D nội thất, 3 Lọ Hợp Chất, Máy Ly Tâm, 2 đợt Quái và Ổ Khóa Cửa sang Map 7 khớp chính xác bên trong phòng.
/// - Quest Key: QUEST_MAIN_MAP6
///   1. MS_ROOM6_FIND_VIALS     (COLLECT_ITEM)  : Thu thập 3 Lọ Hợp Chất (serum_vial x3)
///   2. MS_ROOM6_DEFEND_MIXER   (KILL_ENEMY)    : Bảo vệ máy ly tâm pha chế (Ant x4 + Beetle x3 — 2 đợt trong 45s)
///   3. MS_ROOM6_STABILIZE_CORE (PUZZLE)        : Ổn định áp suất Lõi Kích Hoạt (Slider vùng xanh 3 lần -> lấy catalyst_core)
///   4. MS_ROOM6_ENTER_REACTOR  (EXPLORE_SCENE) : Mở cổng vào Phòng Lõi Trung Tâm (Đặt catalyst_core vào ổ khóa sang Map 7)
/// </summary>
public class Map6QuestManager : MonoBehaviour
{
    public static Map6QuestManager Instance { get; private set; }

    public const string QUEST_KEY = "QUEST_MAIN_MAP6";
    public const string ROOM_ID = "ROOM_06_SERUM_LAB";
    private const string PREFS_KEY_COMPLETED = "PS_MAP6_QUEST_COMPLETED";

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

    [Header("Camera 2.5D Ngang Tầm Mắt Bám Theo Nhân Vật (Chuẩn Map 1 & Map 7)")]
    public Vector3 map6CameraOffset = new Vector3(0f, 0.088f, -0.174f);
    public Vector3 map6CameraFixedRotation = new Vector3(9.22f, 0f, 0f);
    public float map6CameraSmoothSpeed = 0.04f;
    public float map6CameraFov = 60.9f;

    public Transform centrifugeMixerRoot;
    public Transform reactorDoorRoot;
    public WaveSpawner waveSpawner;
    public StabilizerSliderUI sliderPuzzleUI;

    private readonly List<MissionState> missions = new List<MissionState>();
    private readonly List<GameObject> spawnedVials = new List<GameObject>();
    private int activeMissionIndex = 0;
    private bool questFullyCompleted = false;
    private bool showTracker = true;
    private bool showQuickHelp = false;
    private bool showMap7VictoryModal = false;

    // Tọa độ phòng Map 6 tự động nhận diện từ mô hình phòng có sẵn trong Scene
    private bool hasDetectedBoundsOnce = false;
    private Bounds detectedRoomBounds;
    private Vector3 interiorAnchor = new Vector3(-0.9250147f, 0f, -8.4061f);
    private float roomFloorY = 0.008f;
    private float roomMinX = -1.26f;
    private float roomMaxX = -0.60f;
    private float roomMinZ = -8.68f;
    private float roomMaxZ = -8.05f;

    // Tiến độ giải đố
    private int vialsCollectedCount = 0;
    private bool vialsInsertedIntoMixer = false;
    private bool mixerDefenseFinished = false;
    private int sliderStabilizedHits = 0;
    private bool catalystCoreObtained = false;
    private bool reactorDoorUnlocked = false;
    private bool doorOpeningAnimDone = false;

    private Transform insertedSocketCore;
    private Transform leftDoorLeaf;
    private Transform rightDoorLeaf;
    private Renderer doorBeaconRenderer;
    private Camera cachedMainCam;

    // GUIStyles chuẩn Map1QuestManager
    private GUIStyle headerStyle;
    private GUIStyle missionCurrentStyle;
    private GUIStyle missionDoneStyle;
    private GUIStyle missionLockedStyle;
    private GUIStyle hintStyle;
    private GUIStyle mapBannerStyle;
    private GUIStyle worldTagStyle;
    private GUIStyle actionBtnStyle;
    private GUIStyle modalTitleStyle;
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

    private static void TryInitForScene(Scene scene)
    {
        if (scene.name != "Map6" && scene.name != ROOM_ID) return;
        if (FindAnyObjectByType<Map6QuestManager>() != null) return;

        GameObject go = new GameObject("Map6_Quest_Bootstrap");
        go.AddComponent<Map6QuestManager>();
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
    }

    void OnEnable()
    {
        InventoryManager.OnItemAdded += HandleItemAdded;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
    }

    void OnDisable()
    {
        InventoryManager.OnItemAdded -= HandleItemAdded;
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
        if (waveSpawner != null)
        {
            waveSpawner.OnEnemyKillUpdated -= HandleWaveKillProgress;
            waveSpawner.OnDefenseCompleted -= HandleDefenseCompleted;
            waveSpawner.OnDefenseFailed -= HandleDefenseFailed;
        }
    }

    void Start()
    {
        SetupGameplayOnOriginalMap6();
        ApplyWebQuestOverrides();
        if (!questFullyCompleted)
        {
            ItemPickup.ShowToast("🧪 MAP 6: Phòng Nghiên Cứu Huyết Thanh — Hãy thu thập đủ 3 Lọ Hợp Chất [E]!");
        }
    }

    private void InitMissions()
    {
        missions.Clear();
        missions.Add(new MissionState("MS_ROOM6_FIND_VIALS", "Thu thập 3 Lọ Hợp Chất [E]", "COLLECT_ITEM", 3));
        missions.Add(new MissionState("MS_ROOM6_DEFEND_MIXER", "Bảo vệ máy ly tâm pha chế", "KILL_ENEMY", 7));
        missions.Add(new MissionState("MS_ROOM6_STABILIZE_CORE", "Ổn định áp suất Lõi Kích Hoạt", "PUZZLE", 3));
        missions.Add(new MissionState("MS_ROOM6_ENTER_REACTOR", "Mở cổng vào Phòng Lõi Trung Tâm", "EXPLORE_SCENE", 1));

        activeMissionIndex = 0;
        questFullyCompleted = false;
        vialsCollectedCount = 0;
        vialsInsertedIntoMixer = false;
        mixerDefenseFinished = false;
        sliderStabilizedHits = 0;
        catalystCoreObtained = false;
        reactorDoorUnlocked = false;
        doorOpeningAnimDone = false;
        showMap7VictoryModal = false;
        ApplyWebQuestOverrides();
    }

    private int GetRequiredVialsCount()
    {
        return (missions != null && missions.Count > 0 && missions[0] != null && missions[0].targetCount > 0)
            ? missions[0].targetCount
            : 3;
    }

    private void ApplyWebQuestOverrides()
    {
        bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP6");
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

                if (m.missionKey == "MS_ROOM6_FIND_VIALS")
                {
                    vialsCollectedCount = Mathf.Max(vialsCollectedCount, GetRequiredVialsCount());
                    vialsInsertedIntoMixer = true;
                    for (int v = 0; v < spawnedVials.Count; v++)
                    {
                        if (spawnedVials[v] != null) spawnedVials[v].SetActive(false);
                    }
                }
                else if (m.missionKey == "MS_ROOM6_DEFEND_MIXER")
                {
                    vialsInsertedIntoMixer = true;
                    mixerDefenseFinished = true;
                    if (waveSpawner != null && waveSpawner.IsRunning)
                    {
                        waveSpawner.ResetForTesting();
                    }
                }
                else if (m.missionKey == "MS_ROOM6_STABILIZE_CORE")
                {
                    mixerDefenseFinished = true;
                    catalystCoreObtained = true;
                    if (!reactorDoorUnlocked && InventoryManager.Instance != null && !InventoryManager.Instance.HasItem("catalyst_core", 1))
                    {
                        InventoryManager.Instance.AddItemById("catalyst_core", 1);
                    }
                }
                else if (m.missionKey == "MS_ROOM6_ENTER_REACTOR")
                {
                    catalystCoreObtained = true;
                    reactorDoorUnlocked = true;
                    doorOpeningAnimDone = true;
                    if (insertedSocketCore != null) insertedSocketCore.gameObject.SetActive(true);
                    if (doorBeaconRenderer != null)
                        doorBeaconRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.35f), 0.34f, 0.28f);
                    if (leftDoorLeaf != null) leftDoorLeaf.localPosition = new Vector3(-0.175f, 0.135f, -0.002f);
                    if (rightDoorLeaf != null) rightDoorLeaf.localPosition = new Vector3(0.175f, 0.135f, -0.002f);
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
                if (m.missionKey == "MS_ROOM6_FIND_VIALS") { vialsCollectedCount = 0; vialsInsertedIntoMixer = false; }
                else if (m.missionKey == "MS_ROOM6_DEFEND_MIXER") mixerDefenseFinished = false;
                else if (m.missionKey == "MS_ROOM6_STABILIZE_CORE") catalystCoreObtained = false;
                else if (m.missionKey == "MS_ROOM6_ENTER_REACTOR") { reactorDoorUnlocked = false; doorOpeningAnimDone = false; }
            }

            if (m.currentCount >= m.targetCount) m.isCompleted = true;
        }

        activeMissionIndex = 0;
        while (activeMissionIndex < missions.Count && missions[activeMissionIndex].isCompleted)
        {
            activeMissionIndex++;
        }

        questFullyCompleted = (activeMissionIndex >= missions.Count || wholeMapForced);
    }

    // =========================================================================
    // KHỞI TẠO GAMEPLAY TRỰC TIẾP TRÊN BẢN ĐỒ MAP 6 GỐC ĐÃ BUILD SẴN
    // =========================================================================
    private void SetupGameplayOnOriginalMap6()
    {
        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();

        // 1. Đo chính xác kích thước mô hình phòng Map 6 đã dựng sẵn
        DetectPrebuiltMap6RoomBounds(roots);

        // 2. Xóa 2 khối thùng ở dãy giữa (hòa phẳng thành nền bê tông liền mạch) & gắn BoxCollider cứng cho toàn bộ các dãy thùng hai bên
        RebuildCenterCratesAndSolidColliders(roots);

        // 3. Tạo mặt sàn va chạm vô hình khớp đúng cao độ sàn của mô hình phòng .glb và đèn chiếu sáng nội thất
        EnsureRoomFloorColliderAndInteriorLight();

        // 4. Tận dụng HealthSyringe & Enemy_Beetle có sẵn trong Map6.unity đưa vào đúng lòng phòng thoáng
        GameObject sceneBeetleTemplate = null;
        GameObject sceneSyringe = null;
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            if (roots[i].name == "Enemy_Beetle")
            {
                sceneBeetleTemplate = roots[i];
                sceneBeetleTemplate.SetActive(false); // Làm template cho WaveSpawner khi bật Máy Ly Tâm
            }
            else if (roots[i].name == "HealthSyringe")
            {
                sceneSyringe = roots[i];
            }
        }

        if (sceneSyringe != null)
        {
            Vector3 syringePos = new Vector3(
                interiorAnchor.x + 0.055f,
                roomFloorY + 0.020f,
                Mathf.Lerp(roomMinZ, roomMaxZ, 0.10f));
            sceneSyringe.transform.position = syringePos;
            sceneSyringe.transform.localScale = new Vector3(0.032f, 0.032f, 0.032f);
            ItemModelFactory.ToneDownObjectMaterials(sceneSyringe, 0.54f, 0.24f, 0.10f);
            ItemPickup syrPickup = sceneSyringe.GetComponent<ItemPickup>();
            if (syrPickup != null)
            {
                syrPickup.requireConfirmation = true;
                syrPickup.pickupRange = 0.22f;
                syrPickup.RefreshBasePosition(syringePos);
            }
        }

        // 5. Đảm bảo Nhân Vật player_v2 + Camera 2.5D nội thất bám mượt bên trong phòng Map 6
        EnsurePlayerAndInteriorCamera();

        // 6. Đặt 3 Lọ Hợp Chất Phát Sáng (Đỏ / Xanh / Vàng) lên 2 dãy thùng sắt cứng hai bên
        SpawnThreeSerumVialsInRoom(roots);

        // 7. Đặt Máy Ly Tâm Pha Chế ngay CHÍNH GIỮA TRUNG TÂM MAP 6 (chỗ 2 dãy thùng giữa vừa dọn trống)
        Vector3 centerRoom = new Vector3(
            interiorAnchor.x - 0.039f,
            roomFloorY,
            interiorAnchor.z);

        if (centrifugeMixerRoot == null)
        {
            GameObject existingMixer = GameObject.Find("CentrifugeMixer");
            if (existingMixer != null) centrifugeMixerRoot = existingMixer.transform;
        }
        if (centrifugeMixerRoot == null)
        {
            GameObject mixerGo = LoadOrBuildPrefab("Assets/Prefabs/Map6/CentrifugeMixer.prefab", () => ItemModelFactory.BuildCentrifugeMixer());
            mixerGo.name = "CentrifugeMixer";
            mixerGo.transform.position = centerRoom;
            mixerGo.transform.rotation = Quaternion.identity;
            mixerGo.transform.localScale = Vector3.one * 0.122f;
            centrifugeMixerRoot = mixerGo.transform;
        }
        else
        {
            centrifugeMixerRoot.position = centerRoom;
            centrifugeMixerRoot.localScale = Vector3.one * 0.122f;
        }
        EnsureSolidCollider(centrifugeMixerRoot.gameObject, new Vector3(0f, 1.30f, 0f), new Vector3(0.88f, 2.70f, 0.88f));

        // 8. Đặt Ổ Khóa & Cổng Phòng Lõi Trung Tâm (sang Map 7) sát mặt trong cửa Bắc (+Z) của phòng Map 6
        Vector3 northDoorPos = new Vector3(
            interiorAnchor.x - 0.065f,
            roomFloorY,
            detectedRoomBounds.max.z - 0.055f);

        if (reactorDoorRoot == null)
        {
            GameObject existingDoor = GameObject.Find("ReactorDoorLock");
            if (existingDoor != null) reactorDoorRoot = existingDoor.transform;
        }
        if (reactorDoorRoot == null)
        {
            GameObject doorGo = LoadOrBuildPrefab("Assets/Prefabs/Map6/ReactorDoorLock.prefab", () => ItemModelFactory.BuildReactorDoorAndSocket());
            doorGo.name = "ReactorDoorLock";
            doorGo.transform.position = northDoorPos;
            doorGo.transform.rotation = Quaternion.identity;
            doorGo.transform.localScale = Vector3.one * 0.78f;
            reactorDoorRoot = doorGo.transform;
        }
        Transform doorPed = reactorDoorRoot != null ? reactorDoorRoot.Find("CoreSocketPedestal") : null;
        if (doorPed != null)
        {
            EnsureSolidCollider(doorPed.gameObject, new Vector3(0f, 0.20f, 0f), new Vector3(0.08f, 0.42f, 0.08f));
        }
        BindReactorDoorParts();

        // 8. Khởi tạo WaveSpawner (4 góc phòng bên trong Map 6) + StabilizerSliderUI
        if (waveSpawner == null)
        {
            waveSpawner = FindAnyObjectByType<WaveSpawner>();
            if (waveSpawner == null) waveSpawner = gameObject.AddComponent<WaveSpawner>();
        }
        ConfigureWaveSpawnerForRoom(sceneBeetleTemplate, sceneSyringe);

        if (sliderPuzzleUI == null)
        {
            sliderPuzzleUI = FindAnyObjectByType<StabilizerSliderUI>();
            if (sliderPuzzleUI == null) sliderPuzzleUI = gameObject.AddComponent<StabilizerSliderUI>();
        }

        // Trang bị sẵn Búa Đá Chiến nếu vào test trực tiếp Map 6
        if (InventoryManager.Instance != null &&
            !InventoryManager.Instance.HasItem(ItemModelFactory.IdStoneHammer) &&
            !InventoryManager.Instance.HasItem(ItemModelFactory.IdPoisonSpear))
        {
            InventoryManager.Instance.AddItem(
                ItemModelFactory.IdStoneHammer,
                "Búa Đá Chiến",
                "Vũ khí cận chiến (+18 DMG) hỗ trợ bảo vệ Máy Ly Tâm.",
                1, 0f, "Weapon");
            InventoryManager.Instance.isHammerEquipped = true;
        }

        OptimizeRenderersWithoutHidingRoom(roots);
        Physics.SyncTransforms();
    }

    private void DetectPrebuiltMap6RoomBounds(GameObject[] roots)
    {
        if (hasDetectedBoundsOnce) return;

        // Ưu tiên lấy đúng khung vỏ tường & trần phòng (da31c1fafa28cb61f2b5251795a3ce22 - cao ~0.44m)
        bool hasShellBounds = false;
        Bounds shellBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasAnyBounds = false;
        Bounds fallbackCombined = new Bounds(Vector3.zero, Vector3.zero);

        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;
            if (go.GetComponent<Camera>() != null || go.GetComponent<Light>() != null) continue;
            if (go.GetComponent<EnemyAI>() != null || go.GetComponent<ItemPickup>() != null) continue;
            if (go.GetComponent<PlayerController>() != null) continue;

            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs == null || rs.Length == 0) continue;

            Bounds objBounds = rs[0].bounds;
            for (int r = 1; r < rs.Length; r++)
            {
                if (rs[r] != null) objBounds.Encapsulate(rs[r].bounds);
            }

            if (!hasAnyBounds) { fallbackCombined = objBounds; hasAnyBounds = true; }
            else { fallbackCombined.Encapsulate(objBounds); }

            // Khung vỏ phòng kín có vách + trần cao >= 0.30m (da31 cao ~0.444m, trong khi bàn nội thất 4129 chỉ cao ~0.184m)
            if (objBounds.size.y >= 0.30f && objBounds.size.x > 0.25f && objBounds.size.z > 0.25f)
            {
                if (!hasShellBounds || objBounds.size.y > shellBounds.size.y)
                {
                    shellBounds = objBounds;
                    hasShellBounds = true;
                }
            }
        }

        Bounds chosen = hasShellBounds ? shellBounds : fallbackCombined;
        if ((hasShellBounds || hasAnyBounds) && chosen.size.x > 0.2f && chosen.size.z > 0.2f)
        {
            detectedRoomBounds = chosen;
            roomFloorY = chosen.min.y + 0.008f;
            roomMinX = chosen.min.x + 0.085f;
            roomMaxX = chosen.max.x - 0.145f; // Tránh vách hốc tường phía Đông (+X)
            roomMinZ = chosen.min.z + 0.105f; // Nằm gọn phía trong vách Nam (-Z)
            roomMaxZ = chosen.max.z - 0.095f; // Dừng ngay trước cửa Bắc (+Z)
        }
        else
        {
            detectedRoomBounds = new Bounds(new Vector3(-0.928f, 0.222f, -8.367f), new Vector3(0.829f, 0.444f, 0.784f));
            roomFloorY = 0.008f;
            roomMinX = -1.258f;
            roomMaxX = -0.659f;
            roomMinZ = -8.654f;
            roomMaxZ = -8.070f;
        }
        hasDetectedBoundsOnce = true;
    }

    private void RebuildCenterCratesAndSolidColliders(GameObject[] roots)
    {
        GameObject interiorGo = null;
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;
            if (go.name.Contains("41299fac"))
            {
                interiorGo = go;
                break;
            }
        }

        if (interiorGo == null)
        {
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject go = roots[i];
                if (go == null || go.GetComponent<Camera>() != null || go.GetComponent<Light>() != null) continue;
                if (go.GetComponent<EnemyAI>() != null || go.GetComponent<ItemPickup>() != null || go.GetComponent<PlayerController>() != null) continue;
                MeshFilter testMf = go.GetComponentInChildren<MeshFilter>(true);
                Renderer testRd = go.GetComponentInChildren<Renderer>(true);
                if (testMf != null && testRd != null && testRd.bounds.size.y >= 0.10f && testRd.bounds.size.y < 0.28f)
                {
                    interiorGo = go;
                    break;
                }
            }
        }

        if (interiorGo != null)
        {
            interiorAnchor = interiorGo.transform.position;
            MeshFilter mf = interiorGo.GetComponentInChildren<MeshFilter>(true);
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable && !mf.sharedMesh.name.EndsWith("_CenterCleared"))
            {
                Mesh cloned = Instantiate(mf.sharedMesh);
                cloned.name = mf.sharedMesh.name + "_CenterCleared";

                Vector3[] verts = cloned.vertices;
                Vector3[] norms = cloned.normals;
                Vector2[] uvs = cloned.uv;
                bool hasNorms = norms != null && norms.Length == verts.Length;
                bool hasUvs = uvs != null && uvs.Length == verts.Length;

                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                Matrix4x4 w2l = mf.transform.worldToLocalMatrix;
                Vector3 localUp = mf.transform.InverseTransformDirection(Vector3.up).normalized;

                Vector3 p0 = interiorAnchor;
                float floorU = 0.165f;
                float floorV = 0.178f;

                // Lấy mẫu UV nền bê tông thật ngay lối đi bên cạnh để lát liền mạch khu trung tâm
                if (hasUvs)
                {
                    float sumU = 0f, sumV = 0f;
                    int uvCnt = 0;
                    for (int i = 0; i < verts.Length; i += 16)
                    {
                        Vector3 v = verts[i];
                        float wx = l2w.m00 * v.x + l2w.m01 * v.y + l2w.m02 * v.z + l2w.m03;
                        float wy = l2w.m10 * v.x + l2w.m11 * v.y + l2w.m12 * v.z + l2w.m13;
                        float wz = l2w.m20 * v.x + l2w.m21 * v.y + l2w.m22 * v.z + l2w.m23;
                        if (wx >= p0.x - 0.150f && wx <= p0.x - 0.115f &&
                            wz >= p0.z - 0.045f && wz <= p0.z + 0.035f &&
                            wy <= p0.y + 0.006f)
                        {
                            sumU += uvs[i].x;
                            sumV += uvs[i].y;
                            uvCnt++;
                        }
                    }
                    if (uvCnt > 0)
                    {
                        floorU = sumU / uvCnt;
                        floorV = sumV / uvCnt;
                    }
                }

                float clearMinX = p0.x - 0.1845f;
                float clearMaxX = p0.x + 0.0150f;
                float clearMinZ = p0.z - 0.2120f;
                float clearMaxZ = p0.z + 0.2120f;
                float cutMinY = p0.y + 0.0042f;
                float flatFloorY = p0.y + 0.0022f;

                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    float wx = l2w.m00 * v.x + l2w.m01 * v.y + l2w.m02 * v.z + l2w.m03;
                    if (wx < clearMinX || wx > clearMaxX) continue;

                    float wz = l2w.m20 * v.x + l2w.m21 * v.y + l2w.m22 * v.z + l2w.m23;
                    if (wz < clearMinZ || wz > clearMaxZ) continue;

                    float wy = l2w.m10 * v.x + l2w.m11 * v.y + l2w.m12 * v.z + l2w.m13;
                    if (wy <= cutMinY) continue;

                    wy = flatFloorY;
                    verts[i] = new Vector3(
                        w2l.m00 * wx + w2l.m01 * wy + w2l.m02 * wz + w2l.m03,
                        w2l.m10 * wx + w2l.m11 * wy + w2l.m12 * wz + w2l.m13,
                        w2l.m20 * wx + w2l.m21 * wy + w2l.m22 * wz + w2l.m23);

                    if (hasNorms) norms[i] = localUp;
                    if (hasUvs)
                    {
                        float du = Mathf.PingPong((wx - p0.x + 0.25f) * 0.10f, 0.012f) - 0.006f;
                        float dv = Mathf.PingPong((wz - p0.z + 0.35f) * 0.10f, 0.012f) - 0.006f;
                        uvs[i] = new Vector2(floorU + du, floorV + dv);
                    }
                }

                cloned.vertices = verts;
                if (hasNorms) cloned.normals = norms;
                if (hasUvs) cloned.uv = uvs;
                cloned.RecalculateBounds();
                mf.sharedMesh = cloned;
            }
        }

        // Mở mặt cắt tường Nam (-Z) ở Runtime (giống hộp phòng cắt ngang của Map 1 & Map 7, không sửa file gốc)
        // để Camera 2.5D ngang tầm mắt trượt phía sau nhân vật không bao giờ bị vách Nam che khuất
        ApplySouthWallCutawayForHorizontalCamera(roots);

        // Tạo BoxCollider rắn cao kín trần (isTrigger = false) khớp từng milimet cho toàn bộ dãy thùng & bàn sát tường (ngăn cả đi xuyên lẫn nhảy lọt lòng thùng)
        GameObject existingColRoot = GameObject.Find("Map6_CrateColliders");
        if (existingColRoot != null) Destroy(existingColRoot);

        GameObject colRoot = new GameObject("Map6_CrateColliders");
        Vector3 a = interiorAnchor;
        AddSolidWorldBox(colRoot.transform, "Left_Crate_Front",  a + new Vector3(-0.218f, 0.21f, -0.142f), new Vector3(0.062f, 0.42f, 0.126f));
        AddSolidWorldBox(colRoot.transform, "Left_Crate_Back",   a + new Vector3(-0.215f, 0.21f, +0.089f), new Vector3(0.064f, 0.42f, 0.228f));
        AddSolidWorldBox(colRoot.transform, "West_Side_SubCrate", a + new Vector3(-0.285f, 0.21f, -0.165f), new Vector3(0.066f, 0.42f, 0.116f));
        AddSolidWorldBox(colRoot.transform, "Right_Crate_Full",  a + new Vector3(+0.134f, 0.21f, -0.001f), new Vector3(0.060f, 0.42f, 0.408f));
        AddSolidWorldBox(colRoot.transform, "West_Wall_Counter", a + new Vector3(-0.333f, 0.21f, -0.204f), new Vector3(0.110f, 0.42f, 0.145f));
        AddSolidWorldBox(colRoot.transform, "East_Wall_Bench",   a + new Vector3(+0.288f, 0.21f, -0.082f), new Vector3(0.082f, 0.42f, 0.144f));
        AddSolidWorldBox(colRoot.transform, "NorthEast_Counter", a + new Vector3(+0.210f, 0.21f, +0.331f), new Vector3(0.238f, 0.42f, 0.138f));
    }

    private void ApplySouthWallCutawayForHorizontalCamera(GameObject[] roots)
    {
        float southCutZ = roomMinZ - 0.004f;
        float keepFloorMaxY = roomFloorY + 0.012f;

        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null) continue;
            if (go.GetComponent<Camera>() != null || go.GetComponent<Light>() != null) continue;
            if (go.GetComponent<EnemyAI>() != null || go.GetComponent<ItemPickup>() != null || go.GetComponent<PlayerController>() != null) continue;

            if (go.name.Contains("da31c1fa") || go.name.Contains("41299fac"))
            {
                MeshFilter[] mfs = go.GetComponentsInChildren<MeshFilter>(true);
                for (int m = 0; m < mfs.Length; m++)
                {
                    StripSouthWallOnMeshFilter(mfs[m], southCutZ, keepFloorMaxY);
                }
            }
        }
    }

    private static void StripSouthWallOnMeshFilter(MeshFilter mf, float southCutZ, float keepFloorMaxY)
    {
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
        if (mf.sharedMesh.name.Contains("_SouthCutaway")) return;

        Mesh mesh = mf.sharedMesh.name.Contains("_CenterCleared")
            ? mf.sharedMesh
            : Instantiate(mf.sharedMesh);
        mesh.name = mesh.name + "_SouthCutaway";

        Vector3[] verts = mesh.vertices;
        int vLen = verts.Length;
        Matrix4x4 l2w = mf.transform.localToWorldMatrix;

        bool[] cut = new bool[vLen];
        int cutCount = 0;
        for (int i = 0; i < vLen; i++)
        {
            Vector3 v = verts[i];
            float wz = l2w.m20 * v.x + l2w.m21 * v.y + l2w.m22 * v.z + l2w.m23;
            if (wz < southCutZ)
            {
                float wy = l2w.m10 * v.x + l2w.m11 * v.y + l2w.m12 * v.z + l2w.m13;
                if (wy > keepFloorMaxY)
                {
                    cut[i] = true;
                    cutCount++;
                }
            }
        }

        if (cutCount > 0)
        {
            int subCount = mesh.subMeshCount;
            for (int s = 0; s < subCount; s++)
            {
                int[] tris = mesh.GetTriangles(s);
                int[] kept = new int[tris.Length];
                int k = 0;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    if (cut[i0] || cut[i1] || cut[i2]) continue;
                    kept[k++] = i0;
                    kept[k++] = i1;
                    kept[k++] = i2;
                }
                mesh.SetTriangles(kept, 0, k, s, false);
            }
            mesh.RecalculateBounds();
        }

        mf.sharedMesh = mesh;
    }

    private static void AddSolidWorldBox(Transform parent, string name, Vector3 worldCenter, Vector3 worldSize)
    {
        GameObject boxGo = new GameObject(name);
        boxGo.transform.SetParent(parent, false);
        boxGo.transform.position = worldCenter;
        BoxCollider bc = boxGo.AddComponent<BoxCollider>();
        bc.isTrigger = false;
        bc.size = worldSize;
    }

    private void EnsureRoomFloorColliderAndInteriorLight()
    {
        if (GameObject.Find("Map6_RuntimeFloorCollider") == null)
        {
            GameObject floorColGo = new GameObject("Map6_RuntimeFloorCollider");
            floorColGo.transform.position = new Vector3(detectedRoomBounds.center.x, roomFloorY - 0.025f, detectedRoomBounds.center.z);
            BoxCollider bc = floorColGo.AddComponent<BoxCollider>();
            bc.size = new Vector3(detectedRoomBounds.size.x + 0.5f, 0.05f, detectedRoomBounds.size.z + 0.5f);
        }

        // Hạ độ gắt của Directional Light có sẵn để toàn bộ vật phẩm & nhân vật không bị lóa trắng
        Light[] allLights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < allLights.Length; i++)
        {
            if (allLights[i] != null && allLights[i].type == LightType.Directional)
            {
                allLights[i].intensity = 0.48f;
                allLights[i].color = new Color(0.78f, 0.82f, 0.88f);
            }
        }

        GameObject lightGo = GameObject.Find("Map6_InteriorLabLight");
        if (lightGo == null)
        {
            lightGo = new GameObject("Map6_InteriorLabLight");
            lightGo.AddComponent<Light>();
        }
        lightGo.transform.position = new Vector3(
            detectedRoomBounds.center.x,
            Mathf.Min(detectedRoomBounds.max.y - 0.06f, roomFloorY + 0.34f),
            detectedRoomBounds.center.z);
        Light pt = lightGo.GetComponent<Light>();
        pt.type = LightType.Point;
        pt.color = new Color(0.75f, 0.82f, 0.88f);
        pt.intensity = 0.10f;
        pt.range = Mathf.Max(2.2f, detectedRoomBounds.size.magnitude * 1.5f);
        pt.shadows = LightShadows.None;

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.28f, 0.31f, 0.35f);
    }

    private void EnsurePlayerAndInteriorCamera()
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
            PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            for (int i = 0; i < allPlayers.Length; i++)
            {
                if (allPlayers[i] != null && allPlayers[i] != pc)
                    Destroy(allPlayers[i].gameObject);
            }
        }

        pc.gameObject.SetActive(true);
        pc.enabled = true;
        pc.ApplyWorldScale(1.0f);
        pc.overrideRoomBounds = true;
        pc.limitToRoom = true;
        pc.minX = roomMinX;
        pc.maxX = roomMaxX;
        pc.minZ = roomMinZ;
        pc.maxZ = roomMaxZ;
        pc.groundY = roomFloorY;
        pc.lockToGroundY = true;
        pc.ceilingY = Mathf.Max(roomFloorY + 0.25f, detectedRoomBounds.max.y - 0.08f);

        // Đặt nhân vật ở trung tâm phía Nam sảnh phòng thí nghiệm, nhìn thẳng vào Máy Ly Tâm ở chính giữa bản đồ
        Vector3 startPos = new Vector3(
            interiorAnchor.x - 0.039f,
            roomFloorY,
            Mathf.Lerp(roomMinZ, roomMaxZ, 0.16f));
        pc.transform.position = startPos;
        pc.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

        // Camera 2.5D góc ngang tầm mắt bám mượt theo nhân vật đồng nhất với Map 1 & Map 7 (không nhìn từ trên xuống)
        Camera mainCam = Camera.main;
        if (mainCam == null) mainCam = FindAnyObjectByType<Camera>();
        if (mainCam != null)
        {
            CameraFollow25D follow = mainCam.GetComponent<CameraFollow25D>();
            if (follow == null) follow = mainCam.gameObject.AddComponent<CameraFollow25D>();

            follow.enabled = true;
            follow.target = pc.transform;
            follow.lockCurrentSceneView = false;
            follow.useCameraBounds = false;
            follow.keepTargetVisibleWhenClamped = false;
            follow.offset = map6CameraOffset;
            follow.fixedRotation = map6CameraFixedRotation;
            follow.smoothSpeed = map6CameraSmoothSpeed;

            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);
            mainCam.nearClipPlane = 0.01f;
            mainCam.farClipPlane = 50f;
            mainCam.fieldOfView = map6CameraFov;
            follow.SnapImmediately();

            pc.cameraTransform = mainCam.transform;
            cachedMainCam = mainCam;
        }
    }

    private void SpawnThreeSerumVialsInRoom(GameObject[] roots)
    {
        for (int i = 0; i < spawnedVials.Count; i++)
        {
            if (spawnedVials[i] != null) Destroy(spawnedVials[i]);
        }
        spawnedVials.Clear();

        // Đặt 3 Lọ Hợp Chất phát sáng nằm chuẩn trên nắp 2 dãy thùng sắt cứng hai bên phòng (hoặc BanThiNghiem / banphauthuat nếu có riêng)
        Transform ban1 = FindNamedInRoots(roots, "BanThiNghiem");
        Transform ban2 = FindNamedInRoots(roots, "banphauthuat");

        float crateTopVialY = roomFloorY + 0.106f;
        Vector3 posRed = ban1 != null
            ? GetTopOfTransform(ban1)
            : new Vector3(interiorAnchor.x - 0.218f, crateTopVialY, interiorAnchor.z - 0.142f);

        Vector3 posBlue = ban2 != null
            ? GetTopOfTransform(ban2)
            : new Vector3(interiorAnchor.x - 0.215f, crateTopVialY, interiorAnchor.z + 0.095f);

        Vector3 posYellow = new Vector3(
            interiorAnchor.x + 0.134f,
            crateTopVialY,
            interiorAnchor.z + 0.005f);

        SpawnSingleSerumVial(0, "Lọ Hợp Chất Đỏ (Crimson Serum)", posRed);
        SpawnSingleSerumVial(1, "Lọ Hợp Chất Xanh (Cryo Serum)", posBlue);
        SpawnSingleSerumVial(2, "Lọ Hợp Chất Vàng (Amber Serum)", posYellow);
    }

    private void SpawnSingleSerumVial(int variant, string displayName, Vector3 worldPos)
    {
        string prefabPath = variant == 1
            ? "Assets/Prefabs/Map6/SerumVial_Blue.prefab"
            : (variant == 2 ? "Assets/Prefabs/Map6/SerumVial_Yellow.prefab" : "Assets/Prefabs/Map6/SerumVial_Red.prefab");

        GameObject vialGo = LoadOrBuildPrefab(prefabPath, () => ItemModelFactory.BuildSerumVial(variant));
        vialGo.name = $"Quest_SerumVial_{variant}";
        vialGo.transform.position = worldPos;
        vialGo.transform.rotation = Quaternion.Euler(0f, 0f, 14f);
        vialGo.transform.localScale = Vector3.one * 0.048f;

        SphereCollider sc = vialGo.GetComponent<SphereCollider>();
        if (sc == null) sc = vialGo.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 1.6f;

        ItemPickup pickup = vialGo.GetComponent<ItemPickup>();
        if (pickup == null) pickup = vialGo.AddComponent<ItemPickup>();
        pickup.itemType = ItemPickup.ItemType.SerumVial;
        pickup.customItemId = "serum_vial";
        pickup.customItemName = displayName;
        pickup.customCategory = "Quest";
        pickup.requireConfirmation = true;
        pickup.pickupRange = 0.24f;
        pickup.verticalPickupRange = 0.25f;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.005f;
        pickup.rotationSpeed = 72f;
        pickup.preserveCustomScale = true;

        Transform existingGlow = vialGo.transform.Find("VialGlowLight");
        Light pt = existingGlow != null ? existingGlow.GetComponent<Light>() : null;
        if (pt == null)
        {
            GameObject lightGo = new GameObject("VialGlowLight");
            lightGo.transform.SetParent(vialGo.transform, false);
            pt = lightGo.AddComponent<Light>();
        }
        pt.type = LightType.Point;
        pt.color = variant == 1
            ? new Color(0.20f, 0.52f, 0.62f)
            : (variant == 2 ? new Color(0.62f, 0.48f, 0.20f) : new Color(0.58f, 0.20f, 0.22f));
        pt.intensity = 0.025f;
        pt.range = 0.12f;
        pt.shadows = LightShadows.None;

        spawnedVials.Add(vialGo);
    }

    private void ConfigureWaveSpawnerForRoom(GameObject sceneBeetleTemplate, GameObject sceneSyringe)
    {
        if (waveSpawner == null) return;

        waveSpawner.antPrefab = Resources.Load<GameObject>("Enemy_Ant");
#if UNITY_EDITOR
        if (waveSpawner.antPrefab == null)
            waveSpawner.antPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Ant.prefab");
        if (waveSpawner.beetlePrefab == null)
            waveSpawner.beetlePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Beetle.prefab");
        if (waveSpawner.healthSyringePrefab == null)
            waveSpawner.healthSyringePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/HealthSyringe.prefab");
#endif
        if (waveSpawner.beetlePrefab == null && sceneBeetleTemplate != null)
            waveSpawner.beetlePrefab = sceneBeetleTemplate;
        if (waveSpawner.healthSyringePrefab == null && sceneSyringe != null)
            waveSpawner.healthSyringePrefab = sceneSyringe;

        // 4 điểm xuất hiện quái bao quanh sảnh trung tâm (tránh toàn bộ các dãy thùng sắt hai bên)
        waveSpawner.spawnPoints = new Vector3[]
        {
            new Vector3(interiorAnchor.x - 0.135f, roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.08f)),
            new Vector3(interiorAnchor.x + 0.055f, roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.08f)),
            new Vector3(interiorAnchor.x - 0.145f, roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.86f)),
            new Vector3(interiorAnchor.x + 0.045f, roomFloorY, Mathf.Lerp(roomMinZ, roomMaxZ, 0.84f))
        };

        waveSpawner.BindMixerVisuals(centrifugeMixerRoot);
        waveSpawner.OnEnemyKillUpdated -= HandleWaveKillProgress;
        waveSpawner.OnEnemyKillUpdated += HandleWaveKillProgress;
        waveSpawner.OnDefenseCompleted -= HandleDefenseCompleted;
        waveSpawner.OnDefenseCompleted += HandleDefenseCompleted;
        waveSpawner.OnDefenseFailed -= HandleDefenseFailed;
        waveSpawner.OnDefenseFailed += HandleDefenseFailed;
    }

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

    private void OptimizeRenderersWithoutHidingRoom(GameObject[] roots)
    {
        Application.targetFrameRate = 120;
        QualitySettings.vSyncCount = 0;
        QualitySettings.shadows = ShadowQuality.Disable;

        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            Renderer[] rs = roots[i].GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < rs.Length; r++)
            {
                if (rs[r] == null) continue;
                rs[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rs[r].receiveShadows = false;
            }
        }
    }

    private void BindReactorDoorParts()
    {
        if (reactorDoorRoot == null) return;
        leftDoorLeaf = FindDeepTransform(reactorDoorRoot, "LeftDoorLeaf");
        rightDoorLeaf = FindDeepTransform(reactorDoorRoot, "RightDoorLeaf");
        insertedSocketCore = FindDeepTransform(reactorDoorRoot, "InsertedCatalystCore");
        Transform beacon = FindDeepTransform(reactorDoorRoot, "StatusBeacon");
        if (beacon != null) doorBeaconRenderer = beacon.GetComponent<Renderer>();
    }

    // =========================================================================
    // ĐIỀU PHỐI LOGIC 4 MISSION (QUEST_MAIN_MAP6)
    // =========================================================================
    private void HandleItemAdded(string itemId, int qty)
    {
        if (questFullyCompleted) return;

        if (itemId == "serum_vial")
        {
            int reqVials = GetRequiredVialsCount();
            vialsCollectedCount = Mathf.Min(reqVials, vialsCollectedCount + qty);
            missions[0].currentCount = vialsCollectedCount;

            if (activeMissionIndex == 0)
            {
                if (vialsCollectedCount >= reqVials)
                {
                    missions[0].isCompleted = true;
                    activeMissionIndex = 1;
                    GameAudioManager.PlayMissionComplete();
                    ItemPickup.ShowToast($"✔ Đã thu thập đủ {reqVials}/{reqVials} Lọ Hợp Chất! Tới Máy Ly Tâm bấm [E] để pha chế!");
                }
                else
                {
                    ItemPickup.ShowToast($"🧪 Đã thu thập Lọ Hợp Chất ({vialsCollectedCount}/{reqVials})!");
                }
            }
        }
        else if (itemId == "catalyst_core")
        {
            catalystCoreObtained = true;
            if (activeMissionIndex == 2)
            {
                missions[2].currentCount = 3;
                missions[2].isCompleted = true;
                activeMissionIndex = 3;
                ItemPickup.ShowToast("💎 Đã nhận Lõi Kích Hoạt! Hãy mang tới Ổ Khóa Cửa phía Bắc phòng [E]!");
            }
        }
    }

    private void HandleWaveKillProgress(int totalKilled, int totalTarget, int antsKilled, int beetlesKilled)
    {
        if (questFullyCompleted) return;
        missions[1].currentCount = Mathf.Min(missions[1].targetCount, totalKilled);
    }

    private void HandleDefenseCompleted()
    {
        if (questFullyCompleted) return;
        mixerDefenseFinished = true;
        missions[1].currentCount = missions[1].targetCount;
        missions[1].isCompleted = true;
        if (activeMissionIndex <= 1)
            activeMissionIndex = 2;
    }

    private void HandleDefenseFailed()
    {
        missions[1].currentCount = 0;
    }

    void Update()
    {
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
        if (InputCompat.GetKeyDown(KeyCode.F9))
        {
            ResetMap6QuestForTesting();
            return;
        }

        if (StabilizerSliderUI.IsPuzzleOpen) return;
        if (InventoryManager.Instance != null &&
            (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen))
            return;

        if (PlayerController.Instance == null) return;
        Vector3 playerPos = PlayerController.Instance.transform.position;

        float distMixer = centrifugeMixerRoot != null ? HorizontalDist(playerPos, centrifugeMixerRoot.position) : 999f;
        float distDoorTarget = 999f;
        float distDoor = 999f;
        if (reactorDoorRoot != null)
        {
            Vector3 socketPos = GetSocketWorldPosition();
            distDoor = HorizontalDist(playerPos, reactorDoorRoot.position);
            distDoorTarget = Mathf.Min(HorizontalDist(playerPos, socketPos), distDoor);
        }

        // Ưu tiên đối tượng ở gần hơn khi nhấn phím [E] để không kích hoạt trùng 2 thông báo cùng lúc
        if (InputCompat.GetKeyDown(KeyCode.E))
        {
            bool canMixer = centrifugeMixerRoot != null && distMixer <= 0.23f;
            bool canDoor = reactorDoorRoot != null && !reactorDoorUnlocked && distDoorTarget <= 0.24f;

            if (canMixer && (!canDoor || distMixer <= distDoorTarget || !catalystCoreObtained))
            {
                InteractWithCentrifugeMixer();
            }
            else if (canDoor)
            {
                InteractWithReactorDoorLock();
            }
        }

        if (reactorDoorRoot != null && reactorDoorUnlocked && doorOpeningAnimDone && distDoor <= 0.28f && InputCompat.GetKeyDown(KeyCode.G))
        {
            EnterMap7ReactorPortal();
        }

        if (reactorDoorUnlocked && insertedSocketCore != null && insertedSocketCore.gameObject.activeSelf)
        {
            insertedSocketCore.Rotate(0f, 120f * Time.deltaTime, 0f, Space.Self);
        }
    }

    public void InteractWithCentrifugeMixer()
    {
        if (activeMissionIndex == 0 && !vialsInsertedIntoMixer)
        {
            int reqVials = GetRequiredVialsCount();
            int invVials = InventoryManager.Instance != null ? InventoryManager.Instance.GetItemCount("serum_vial") : vialsCollectedCount;
            if (invVials < reqVials && vialsCollectedCount < reqVials)
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast($"🔒 Máy Ly Tâm cần đủ {reqVials}/{reqVials} Lọ Hợp Chất (Hiện có: {Mathf.Max(invVials, vialsCollectedCount)}/{reqVials})!");
                return;
            }
        }

        if (!mixerDefenseFinished)
        {
            if (waveSpawner != null && waveSpawner.IsRunning)
            {
                ItemPickup.ShowToast("⚗️ Máy Ly Tâm đang chạy! Hãy tiêu diệt hết quái vật để bảo vệ máy!");
                return;
            }

            if (!vialsInsertedIntoMixer)
            {
                if (InventoryManager.Instance != null)
                    InventoryManager.Instance.RemoveItem("serum_vial", 3);

                vialsInsertedIntoMixer = true;
                missions[0].currentCount = 3;
                missions[0].isCompleted = true;
                if (activeMissionIndex < 1) activeMissionIndex = 1;
            }

            if (waveSpawner != null)
                waveSpawner.StartDefenseWaves();
            return;
        }

        if (!catalystCoreObtained && sliderPuzzleUI != null)
        {
            sliderPuzzleUI.OpenPuzzle(
                sliderStabilizedHits,
                onStageHit: (hits) =>
                {
                    sliderStabilizedHits = hits;
                    missions[2].currentCount = hits;
                },
                onCompleted: () =>
                {
                    GrantCatalystCoreAfterStabilize();
                }
            );
            return;
        }

        ItemPickup.ShowToast("✨ Lõi Kích Hoạt đã tổng hợp xong! Hãy mang tới Ổ Khóa Cửa phía Bắc [E]!");
    }

    private void GrantCatalystCoreAfterStabilize()
    {
        sliderStabilizedHits = 3;
        missions[2].currentCount = 3;
        missions[2].isCompleted = true;

        if (centrifugeMixerRoot != null)
        {
            Transform preview = centrifugeMixerRoot.Find("ChamberCorePreview");
            if (preview != null) preview.gameObject.SetActive(false);
        }

        bool addedToInv = false;
        if (InventoryManager.Instance != null)
        {
            addedToInv = InventoryManager.Instance.AddItem(
                "catalyst_core",
                "Lõi Kích Hoạt (Catalyst Core)",
                "Lõi năng lượng huyết thanh đã ổn định áp suất. Dùng đặt vào ổ khóa cổng sang Phòng Lõi Trung Tâm (Map 7).",
                1, 0f, "Quest"
            );
        }

        if (!addedToInv)
        {
            Vector3 dropPos = centrifugeMixerRoot != null
                ? centrifugeMixerRoot.position + new Vector3(0f, 0.04f, -0.10f)
                : PlayerController.Instance.transform.position;

            GameObject coreGo = LoadOrBuildPrefab("Assets/Prefabs/Map6/CatalystCore.prefab", () => ItemModelFactory.BuildCatalystCore());
            coreGo.name = "Synthesized_CatalystCore";
            coreGo.transform.position = dropPos;
            coreGo.transform.localScale = Vector3.one * 0.055f;
            SphereCollider sc = coreGo.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 1.6f;

            ItemPickup ip = coreGo.AddComponent<ItemPickup>();
            ip.itemType = ItemPickup.ItemType.CatalystCore;
            ip.customItemId = "catalyst_core";
            ip.customItemName = "Lõi Kích Hoạt (Catalyst Core)";
            ip.customCategory = "Quest";
            ip.requireConfirmation = true;
            ip.pickupRange = 0.24f;
        }
        else
        {
            catalystCoreObtained = true;
            activeMissionIndex = 3;
            ItemPickup.ShowToast("💎 ĐÃ TỔNG HỢP LÕI KÍCH HOẠT! Mang tới Ổ Khóa Cửa phía Bắc phòng bấm [E] mở cổng Map 7!");
        }
    }

    public void InteractWithReactorDoorLock()
    {
        if (reactorDoorUnlocked) return;

        bool hasCore = catalystCoreObtained ||
                       (InventoryManager.Instance != null && InventoryManager.Instance.HasItem("catalyst_core", 1));

        if (!hasCore)
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast("🔒 Ổ khóa yêu cầu [Lõi Kích Hoạt - Catalyst Core]! Hãy hoàn thành pha chế ở Máy Ly Tâm trước!");
            return;
        }

        if (InventoryManager.Instance != null)
            InventoryManager.Instance.RemoveItem("catalyst_core", 1);

        reactorDoorUnlocked = true;
        missions[3].currentCount = 1;
        missions[3].isCompleted = true;
        activeMissionIndex = missions.Count;
        questFullyCompleted = true;
        GameAudioManager.PlayMapVictory();

        PlayerPrefs.SetInt(PREFS_KEY_COMPLETED, 1);
        PlayerPrefs.Save();

        if (insertedSocketCore != null)
            insertedSocketCore.gameObject.SetActive(true);

        if (doorBeaconRenderer != null)
            doorBeaconRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(0.20f, 0.52f, 0.35f), 0.34f, 0.28f);

        StartCoroutine(OpenReactorBlastDoorsRoutine());
        ItemPickup.ShowToast("🎉 ĐÃ MỞ CỔNG PHÒNG LÕI TRUNG TÂM (MAP 7)! Nhấn [G] để tiến vào!");
    }

    private IEnumerator OpenReactorBlastDoorsRoutine()
    {
        float t = 0f;
        Vector3 leftStart = leftDoorLeaf != null ? leftDoorLeaf.localPosition : Vector3.zero;
        Vector3 rightStart = rightDoorLeaf != null ? rightDoorLeaf.localPosition : Vector3.zero;
        Vector3 leftEnd = leftStart + new Vector3(-0.115f, 0f, 0f);
        Vector3 rightEnd = rightStart + new Vector3(0.115f, 0f, 0f);

        while (t < 1f)
        {
            t += Time.deltaTime * 1.15f;
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            if (leftDoorLeaf != null) leftDoorLeaf.localPosition = Vector3.Lerp(leftStart, leftEnd, smooth);
            if (rightDoorLeaf != null) rightDoorLeaf.localPosition = Vector3.Lerp(rightStart, rightEnd, smooth);
            yield return null;
        }

        doorOpeningAnimDone = true;
    }

    public void EnterMap7ReactorPortal()
    {
        string[] map7SceneNames = { "room7", "Map7", "ROOM_07_REACTOR_CORE", "ROOM_07_CORE_REACTOR" };
        for (int i = 0; i < map7SceneNames.Length; i++)
        {
            if (Application.CanStreamedLevelBeLoaded(map7SceneNames[i]))
            {
                // Cấp lại Lõi Kích Hoạt mang sang Phòng Lõi Trung Tâm (Map 7) để lắp vào bệ máy chính
                if (InventoryManager.Instance != null && !InventoryManager.Instance.HasItem("catalyst_core", 1))
                {
                    InventoryManager.Instance.AddItem(
                        "catalyst_core",
                        "Lõi Kích Hoạt (Catalyst Core)",
                        "Lõi năng lượng huyết thanh mang từ Phòng Nghiên Cứu Map 6 sang để lắp vào Máy Phục Hồi Kích Thước.",
                        1, 0f, "Quest");
                }
                if (PlayerController.Instance != null)
                    DontDestroyOnLoad(PlayerController.Instance.gameObject);
                ProjectShrink.Campaign.Campaign7MapManager.LoadMapBySceneName(map7SceneNames[i]);
                return;
            }
        }

        showMap7VictoryModal = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void ResetMap6QuestForTesting()
    {
        PlayerPrefs.DeleteKey(PREFS_KEY_COMPLETED);
        PlayerPrefs.Save();

        if (waveSpawner != null) waveSpawner.ResetForTesting();
        if (sliderPuzzleUI != null) sliderPuzzleUI.ResetPuzzle();

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.RemoveItem("serum_vial", 99);
            InventoryManager.Instance.RemoveItem("catalyst_core", 99);
        }

        if (centrifugeMixerRoot != null)
        {
            Transform rotor = centrifugeMixerRoot.Find("RotorAssembly");
            if (rotor != null)
            {
                for (int i = 0; i < rotor.childCount; i++)
                {
                    if (rotor.GetChild(i).name.StartsWith("LoadedVial_"))
                        rotor.GetChild(i).gameObject.SetActive(false);
                }
            }
            Transform preview = centrifugeMixerRoot.Find("ChamberCorePreview");
            if (preview != null) preview.gameObject.SetActive(false);
        }

        if (insertedSocketCore != null) insertedSocketCore.gameObject.SetActive(false);
        if (leftDoorLeaf != null) leftDoorLeaf.localPosition = new Vector3(-0.06f, 0.135f, -0.002f);
        if (rightDoorLeaf != null) rightDoorLeaf.localPosition = new Vector3(0.06f, 0.135f, -0.002f);
        if (doorBeaconRenderer != null)
            doorBeaconRenderer.sharedMaterial = ItemModelFactory.MakeMat(new Color(1.0f, 0.20f, 0.22f), 0.85f, 2.0f);

        InitMissions();
        SpawnThreeSerumVialsInRoom(SceneManager.GetActiveScene().GetRootGameObjects());
        ItemPickup.ShowToast("🔄 Đã Reset nhiệm vụ Map 6 (QUEST_MAIN_MAP6)!");
    }

    // =========================================================================
    // TIỆN ÍCH & GIAO DIỆN HUD ĐỒNG BỘ MAP 1
    // =========================================================================
    private static Transform FindNamedInRoots(GameObject[] roots, string partialName)
    {
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            Transform[] all = roots[i].GetComponentsInChildren<Transform>(true);
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k].name.Contains(partialName)) return all[k];
            }
        }
        return null;
    }

    private static Vector3 GetTopOfTransform(Transform tr)
    {
        Renderer[] rs = tr.GetComponentsInChildren<Renderer>(true);
        if (rs == null || rs.Length == 0) return tr.position + Vector3.up * 0.1f;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return new Vector3(b.center.x, b.max.y + 0.02f, b.center.z);
    }

    private Vector3 GetSocketWorldPosition()
    {
        if (reactorDoorRoot == null) return Vector3.zero;
        Transform ped = reactorDoorRoot.Find("CoreSocketPedestal");
        return ped != null ? ped.position : reactorDoorRoot.position;
    }

    private static float HorizontalDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static Transform FindDeepTransform(Transform root, string targetName)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == targetName) return all[i];
        }
        return null;
    }

    private static void EnsureSolidCollider(GameObject go, Vector3 center, Vector3 size)
    {
        BoxCollider bc = go.GetComponent<BoxCollider>();
        if (bc == null) bc = go.AddComponent<BoxCollider>();
        bc.isTrigger = false;
        bc.center = center;
        bc.size = size;
    }

    private string GetActiveGuidanceText()
    {
        if (questFullyCompleted)
            return "✨ Cổng Map 7 đã mở! Tới cửa Bắc bấm [G]";

        switch (activeMissionIndex)
        {
            case 0:
                return "💡 Tới 2 dãy thùng hai bên nhặt đủ 3 Lọ Hợp Chất phát sáng [E]";
            case 1:
                return (waveSpawner != null && waveSpawner.IsRunning)
                    ? "⚔️ Hạ 4 Kiến + 3 Bọ Cánh Cứng bảo vệ Máy Ly Tâm!"
                    : "⚗️ Tới Máy Ly Tâm giữa phòng bấm [E] nạp 3 Lọ & chạy máy";
            case 2:
                return "🎛️ Tới Máy Ly Tâm bấm [E] mở Bảng Trượt Áp Suất [Space]";
            case 3:
                return "🔑 Mang Lõi Kích Hoạt tới Ổ Khóa Cửa phía Bắc bấm [E]";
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
        headerStyle.normal.textColor = new Color(0.45f, 0.92f, 1f);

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
        missionDoneStyle.normal.textColor = new Color(0.52f, 0.82f, 0.58f, 0.55f);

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
        hintStyle.normal.textColor = new Color(0.72f, 0.90f, 0.98f, 0.92f);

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

        modalTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        modalTitleStyle.normal.textColor = new Color(0.38f, 1f, 0.68f);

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

                GUI.Label(new Rect(x + 10f, topY + 6f, w - 76f, 20f), $"NHIỆM VỤ MAP 6 ({doneCount}/{missions.Count})", ProjectShrink.UI.GameHudTheme.HeaderStyle);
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
                    GUIStyle style = isCurrent
                        ? ProjectShrink.UI.GameHudTheme.TaskActiveStyle
                        : ProjectShrink.UI.GameHudTheme.TaskLockedStyle;

                    string progress = m.targetCount > 1 ? $" ({m.currentCount}/{m.targetCount})" : "";
                    GUI.Label(new Rect(x + 10f, y, w - 16f, rowH), $"{prefix}{i + 1}. {m.title}{progress}", style);
                    y += rowH;
                }

                GUI.Label(new Rect(x + 10f, y + 3f, w - 16f, 28f), GetActiveGuidanceText(), ProjectShrink.UI.GameHudTheme.FooterStyle);
            }
            else
            {
                Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, 10f, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
                if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 6 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    showTracker = true;
            }
        }

        if (!StabilizerSliderUI.IsPuzzleOpen &&
            (InventoryManager.Instance == null || (!InventoryManager.Instance.isInventoryOpen && !InventoryManager.Instance.isCraftingOpen)))
        {
            DrawWorldInteractions(vW, vH, uiScale);
        }

        if (showQuickHelp)
        {
            float hw = 300f;
            float hh = 135f;
            float hx = (vW - hw) * 0.5f;
            float hy = (vH - hh) * 0.5f;
            GUI.color = new Color(0.05f, 0.08f, 0.13f, 0.95f);
            GUI.DrawTexture(new Rect(hx, hy, hw, hh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(hx + 10f, hy + 8f, hw - 20f, 20f), "⌨️ PHÍM TẮT MAP 6 (PHÒNG HUYẾT THANH)", worldTagStyle);
            GUI.Label(new Rect(hx + 14f, hy + 30f, hw - 28f, 75f),
                "• W/A/S/D: Di chuyển | Shift: Chạy | Space: Nhảy\n" +
                "• Chuột trái / J / K / L: Tấn công tiêu diệt Côn Trùng\n" +
                "• E: Nhặt Lọ Hợp Chất / Chạy Máy Ly Tâm / Gắn Lõi Kích Hoạt\n" +
                "• Space: Khóa van áp suất vùng xanh | B: Túi đồ | F9: Reset test", modalBodyStyle);
            if (GUI.Button(new Rect(hx + (hw - 88f) * 0.5f, hy + hh - 26f, 88f, 20f), "Đóng [F1]"))
                showQuickHelp = false;
        }

        if (showMap7VictoryModal)
        {
            float mw = 390f;
            float mh = 165f;
            float mx = (vW - mw) * 0.5f;
            float my = (vH - mh) * 0.5f;

            GUI.color = new Color(0.22f, 1f, 0.65f, 0.95f);
            GUI.DrawTexture(new Rect(mx - 2f, my - 2f, mw + 4f, mh + 4f), Texture2D.whiteTexture);
            GUI.color = new Color(0.04f, 0.09f, 0.14f, 0.97f);
            GUI.DrawTexture(new Rect(mx, my, mw, mh), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(mx + 14f, my + 12f, mw - 28f, 24f), "🎉 HOÀN THÀNH QUEST_MAIN_MAP6!", modalTitleStyle);
            GUI.Label(new Rect(mx + 18f, my + 42f, mw - 36f, 68f),
                "Bạn đã tổng hợp thành công Lõi Kích Hoạt (Catalyst Core), bảo vệ Máy Ly Tâm và mở khóa Cổng Phòng Lõi Trung Tâm!\n" +
                "(Scene Map7 hiện chưa thêm vào Build Settings — sẵn sàng chuyển tiếp khi ghép Map 7).", modalBodyStyle);

            if (GUI.Button(new Rect(mx + 22f, my + mh - 36f, 112f, 24f), "🔄 Chơi lại [F9]"))
            {
                showMap7VictoryModal = false;
                ResetMap6QuestForTesting();
            }
            if (GUI.Button(new Rect(mx + 144f, my + mh - 36f, 112f, 24f), "🏠 Về Map 1"))
            {
                showMap7VictoryModal = false;
                if (Application.CanStreamedLevelBeLoaded("Map1"))
                    SceneManager.LoadScene("Map1");
            }
            if (GUI.Button(new Rect(mx + 266f, my + mh - 36f, 102f, 24f), "Đóng"))
            {
                showMap7VictoryModal = false;
            }
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    private void DrawWorldInteractions(float vW, float vH, float uiScale)
    {
        if (PlayerController.Instance == null) return;
        if (cachedMainCam == null) cachedMainCam = Camera.main;
        if (cachedMainCam == null) return;

        Vector3 playerPos = PlayerController.Instance.transform.position;

        if (centrifugeMixerRoot != null)
        {
            float distMixer = HorizontalDist(playerPos, centrifugeMixerRoot.position);
            int reqVials = GetRequiredVialsCount();
            if (distMixer <= 0.75f)
            {
                string tagText = !mixerDefenseFinished
                    ? (waveSpawner != null && waveSpawner.IsRunning ? "⚗️ Máy Ly Tâm (Đang pha chế...)" : $"⚗️ Máy Ly Tâm ({vialsCollectedCount}/{reqVials} Lọ)")
                    : (!catalystCoreObtained ? "🎛️ Máy Ly Tâm: Ổn định áp suất [E]" : "✔ Máy Ly Tâm: Đã tổng hợp Lõi");

                DrawFloatingWorldBadge(centrifugeMixerRoot.position + Vector3.up * 0.16f, tagText, vW, vH, uiScale);
            }

            if (distMixer <= 0.24f && !(waveSpawner != null && waveSpawner.IsRunning) && !catalystCoreObtained)
            {
                string btnLabel = !mixerDefenseFinished
                    ? (vialsCollectedCount >= reqVials || vialsInsertedIntoMixer
                        ? "⚡ [Phím E] Khởi Chạy Máy Ly Tâm (45s)"
                        : $"🔒 Cần đủ {reqVials}/{reqVials} Lọ Hợp Chất ({vialsCollectedCount}/{reqVials})")
                    : "🎛️ [Phím E] Mở Bảng Trượt Ổn Định Áp Suất";

                DrawBottomRightActionCard("⚗️ MÁY LY TÂM PHA CHẾ HUYẾT THANH", btnLabel, vW, vH, () => InteractWithCentrifugeMixer());
                return;
            }
        }

        if (reactorDoorRoot != null)
        {
            Vector3 socketPos = GetSocketWorldPosition();
            float distDoor = Mathf.Min(HorizontalDist(playerPos, socketPos), HorizontalDist(playerPos, reactorDoorRoot.position));

            if (distDoor <= 0.75f)
            {
                string doorBadge = reactorDoorUnlocked
                    ? "🌀 Cổng Phòng Lõi Map 7 (ĐÃ MỞ)"
                    : "🔒 Cổng Phòng Lõi Trung Tâm -> Map 7";
                DrawFloatingWorldBadge(reactorDoorRoot.position + Vector3.up * 0.22f, doorBadge, vW, vH, uiScale);
            }

            if (distDoor <= 0.26f)
            {
                if (!reactorDoorUnlocked)
                {
                    string lockBtn = catalystCoreObtained
                        ? "💎 [Phím E] Đặt Lõi Kích Hoạt Mở Cổng Map 7"
                        : "🔒 Cần Lõi Kích Hoạt (Catalyst Core)";
                    DrawBottomRightActionCard("🚪 Ổ KHÓA CỔNG PHÒNG LÕI TRUNG TÂM", lockBtn, vW, vH, () => InteractWithReactorDoorLock());
                }
                else if (doorOpeningAnimDone)
                {
                    DrawBottomRightActionCard("🌀 CỔNG PHÒNG LÕI TRUNG TÂM (MAP 7)", "⚡ [Phím G] Tiến vào Phòng Lõi Trung Tâm", vW, vH, () => EnterMap7ReactorPortal());
                }
            }
        }
    }

    private void DrawFloatingWorldBadge(Vector3 worldPos, string text, float vW, float vH, float uiScale)
    {
        Vector3 sp = cachedMainCam.WorldToScreenPoint(worldPos);
        if (sp.z <= 0.05f) return;

        float lw = Mathf.Max(175f, text.Length * 5.6f + 16f);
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
        float boxW = 265f;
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
}
