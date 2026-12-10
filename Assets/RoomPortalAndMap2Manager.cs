using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Quản lý Cổng Dịch Chuyển (Scene Transition - Phương Án B) giữa Map 1 (SampleScene) và Map 2 (room2 - Đường Ống Thông Gió):
/// - Tự động khởi chạy ở Runtime (không cần chỉnh sửa file SampleScene.unity, bảo toàn 100% những gì đã làm ở Scene 1).
/// - Tại Map 1 (SampleScene): Tạo 1 Cổng Ống Thông Gió ở cuối phòng (1.66, 0.05, 1.78). Bấm [G] hoặc đi vào cổng để sang Map 2.
/// - Mang toàn bộ Nhân Vật (player_v2), Máu (PlayerHealth), Túi Đồ & Vũ Khí Trang Bị (InventoryManager) sang Map 2.
/// - Tại Map 2 (room2): Đồng bộ tỷ lệ đường ống thông gió, gắn CameraFollow25D, tạo cổng quay về Map 1,
///   và triệu hồi 3 chủng loài Quái Vật mới đặc trưng của Map 2:
///   1. [Kiến Băng Đột Biến] (MutantBlueAnt)
///   2. [Bọ Tê Giác Hắc Ám] (RhinoBeetle)
///   3. [Nhện Quỷ Ống Gió] (BlightDrone)
/// </summary>
public class RoomPortalAndMap2Manager : MonoBehaviour
{
    private static RoomPortalAndMap2Manager instance;
    private static bool isTransitioning = false;
    private static float lastTransitionTime = -10f;
    public static System.Func<bool> CanLeaveMap1Check;

    [Header("Thông Số Cổng Dịch Chuyển")]
    public string targetSceneName = "room2";
    public string portalTitle = "🌀 CỬA ỐNG THÔNG GIÓ -> MAP 2";
    public string portalSubtitle = "Bấm phím [G] hoặc Click vào đây để chui vào Đường Ống Thông Gió";
    public Vector3 portalWorldPos = new Vector3(1.66f, 0.05f, 1.78f);
    public float interactDistance = 0.28f;
    public float autoEnterDistance = 0.085f;

    private Transform portalVisualRoot;
    private Transform portalRingTransform;
    private Camera cachedMainCam;
    private bool cachedIsRoom2 = false;
    private GUIStyle titleStyle;
    private GUIStyle subStyle;
    private GUIStyle btnStyle;
    private GUIStyle mapBannerStyle;
    private float sceneEnterTime = 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapOnSceneLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedHandler;
        SceneManager.sceneLoaded += OnSceneLoadedHandler;

        SetupForScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoadedHandler(Scene scene, LoadSceneMode mode)
    {
        isTransitioning = false;
        lastTransitionTime = Time.time;
        SetupForScene(scene);
    }

    private static void SetupForScene(Scene scene)
    {
        s_map3EastForegroundWallRenderers.Clear();
        s_map3OccludingPropRenderers.Clear();

        if (scene.name == "SampleScene")
        {
            SetupMap1Portal();
            OptimizeScenePerformance(scene);
        }
        else if (scene.name == "room2")
        {
            SetupMap2EnvironmentAndGameplay();
            OptimizeScenePerformance(scene);
        }
        else if (scene.name == "rom3" || scene.name == "ROM3")
        {
            SetupMap3EnvironmentAndGameplay();
            OptimizeScenePerformance(scene);
        }
    }

    // =========================================================================================
    // 1. THIẾT LẬP CỔNG DỊCH CHUYỂN TẠI MAP 1 (SampleScene) - ĐẶT SÁT TƯỜNG CUỐI PHÒNG
    // =========================================================================================
    private static float GetMap1EndWallInnerZ()
    {
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform wall2 = FindDeep(roots, "wall1 (2)");
        if (wall2 != null)
        {
            Renderer[] rs = wall2.GetComponentsInChildren<Renderer>(true);
            if (rs != null && rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                if (b.min.z > 1.80f && b.min.z < 1.98f)
                {
                    return b.min.z;
                }
            }
        }
        return 1.898f;
    }

    private static void SetupMap1Portal()
    {
        float wallInnerZ = GetMap1EndWallInnerZ();

        // Nếu nhân vật player_v2 được giữ lại từ Map 2 quay về Map 1, xoá bản trùng lặp chưa dùng và đặt vị trí hợp lý
        PlayerController persistentPlayer = PlayerController.Instance;
        if (persistentPlayer != null && persistentPlayer.gameObject.scene.name == "DontDestroyOnLoad")
        {
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != persistentPlayer.gameObject && roots[i].name == "player_v2")
                {
                    Destroy(roots[i]);
                }
            }

            persistentPlayer.overrideRoomBounds = false;
            persistentPlayer.limitToRoom = true;
            persistentPlayer.minX = 1.32f;
            persistentPlayer.maxX = 1.98f;
            persistentPlayer.minZ = -0.75f;
            persistentPlayer.maxZ = Mathf.Max(1.888f, wallInnerZ - 0.015f);
            persistentPlayer.groundY = 0.0467f;
            persistentPlayer.ceilingY = float.MaxValue;

            // Đặt nhân vật đứng ngay trước cửa ống thông gió khi từ Map 2 trở về
            if (Time.time - lastTransitionTime < 2.5f)
            {
                persistentPlayer.transform.position = new Vector3(1.65f, 0.0467f, wallInnerZ - 0.22f);
                persistentPlayer.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            BindCameraToPlayer(persistentPlayer.transform);
        }
        else if (persistentPlayer != null)
        {
            persistentPlayer.maxZ = Mathf.Max(1.888f, wallInnerZ - 0.015f);
        }

        if (GameObject.Find("Room1_To_Room2_Portal") != null) return;

        // Đặt cửa ống thông gió áp sát trực tiếp vào mặt trong của bức tường cuối phòng (wall1 (2))
        float flushPortalZ = wallInnerZ - 0.004f;
        GameObject portalGo = new GameObject("Room1_To_Room2_Portal");
        RoomPortalAndMap2Manager mgr = portalGo.AddComponent<RoomPortalAndMap2Manager>();
        mgr.targetSceneName = "room2";
        mgr.portalTitle = "🌀 CỬA ỐNG THÔNG GIÓ -> MAP 2 (ROOM 2)";
        mgr.portalSubtitle = "Bấm phím [G] để dịch chuyển sang Map 2 (Hệ Thống Ống Gió)";
        mgr.portalWorldPos = new Vector3(1.65f, 0.0467f, flushPortalZ);
        mgr.interactDistance = 0.30f;
        mgr.autoEnterDistance = 0.075f;
        mgr.sceneEnterTime = Time.time;
        mgr.cachedIsRoom2 = false;
        mgr.BuildPortalVisuals(new Color(0.15f, 0.92f, 1.0f, 1f), false);
    }

    // =========================================================================================
    // 2. THIẾT LẬP ĐẦY ĐỦ MAP 2 (room2) - MÔI TRƯỜNG, NHÂN VẬT, CAMERA & QUÁI VẬT MỚI
    // =========================================================================================

    // Kích thước lòng đường ống Map 2 (theo đúng tỉ lệ nhân vật player_v2 cao 0.068m)
    private const float DuctCenterX = 1.65f;
    private const float DuctHalfWidth = 0.18f;   // lòng ống rộng 0.36m (X: 1.47 -> 1.83)
    private const float DuctHeight = 0.30f;      // lòng ống cao 0.30m
    private const float DuctFloorY = 0.0467f;    // mặt sàn = groundY của Map 1
    private const float DuctZMin = -0.85f;       // đầu ống (cổng quay về Map 1)
    private const float DuctZMax = 3.45f;        // cuối ống
    private const float DuctWallT = 0.03f;       // độ dày vách

    private static float FarWallInnerX { get { return DuctCenterX - DuctHalfWidth; } }
    private static float NearWallInnerX { get { return DuctCenterX + DuctHalfWidth; } }
    private static float CeilingInnerY { get { return DuctFloorY + DuctHeight; } }

    private static void SetupMap2EnvironmentAndGameplay()
    {
        if (GameObject.Find("Map2_Gameplay_Bootstrap") != null) return;

        // 2.1. Dựng đường ống thông gió đặc (có va chạm thật) theo đúng tỉ lệ nhân vật,
        //      tái sử dụng đồ trang trí của room2 và ẩn khối model gốc (quá lớn, ống kín nên camera bị che)
        BuildMap2DuctLevel();

        // 2.2. Đảm bảo Nhân Vật (player_v2) có mặt tại Map 2 với đầy đủ kỹ năng, máu, túi đồ, chế tạo
        PlayerController pc = EnsurePlayerInMap2();

        // 2.3. Gắn CameraFollow25D cho Main Camera của Map 2 với đúng góc nhìn chuẩn của Map 1
        if (pc != null)
        {
            BindCameraToPlayer(pc.transform);
        }

        // 2.4. Tạo Cổng Quay Về Map 1 gắn sát vào vách chắn đầu đường ống (Map2_StartCap)
        GameObject portalBackGo = new GameObject("Map2_Gameplay_Bootstrap");
        RoomPortalAndMap2Manager mgr = portalBackGo.AddComponent<RoomPortalAndMap2Manager>();
        mgr.targetSceneName = "SampleScene";
        mgr.portalTitle = "🌀 CỬA QUAY VỀ PHÒNG THÍ NGHIỆM (MAP 1)";
        mgr.portalSubtitle = "Bấm phím [G] để quay về Map 1 cùng toàn bộ vật phẩm";
        mgr.portalWorldPos = new Vector3(DuctCenterX, DuctFloorY, DuctZMin + 0.004f);
        mgr.interactDistance = 0.30f;
        mgr.autoEnterDistance = 0.075f;
        mgr.sceneEnterTime = Time.time;
        mgr.cachedIsRoom2 = true;
        mgr.BuildPortalVisuals(new Color(0.25f, 1.0f, 0.55f, 1f), true);

        // 2.5. Khởi tạo Hệ Thống Nhiệm Vụ Map 2 (QUEST_MAIN_MAP2 - Bạn 3), Đuốc Phát Sáng (TorchLight),
        //      Quạt Thông Gió Khổng Lồ (FanHazard), Hộp Điện Mạch (CircuitUI) và Cửa Thoát sang Map 3
        Map2QuestManager questMgr = Map2QuestManager.Instance ?? portalBackGo.AddComponent<Map2QuestManager>();
        portalBackGo.AddComponent<TorchLight>();

        GameObject ductLevelObj = GameObject.Find("Map2_DuctLevel");
        Transform ductParent = ductLevelObj != null ? ductLevelObj.transform : null;

        FanHazard.CreateInMap2(ductParent, DuctCenterX, DuctFloorY, DuctHeight, 2.72f);
        CircuitUI.CreateBreakerBoxInMap2(ductParent, FarWallInnerX, DuctFloorY, 2.22f);
        questMgr.BuildMap3ExitDoorVisuals(ductParent, new Vector3(DuctCenterX, DuctFloorY, DuctZMax - 0.015f));

        // 2.6. Triệu hồi ổ 3 Bọ Cánh Cứng Độc (Beetle x3 - MS_ROOM2_CLEAR_BEETLES) chắn đường ống
        SpawnMap2ExclusiveEnemies();

        // 2.7. Rải nguyên liệu Than Đá (coal) + Cành Cây (stick) ở đầu ống để chế tạo Đuốc (MS_ROOM2_CRAFT_TORCH) cùng vật phẩm hỗ trợ
        SpawnMap2WorldItems();

        ItemPickup.ShowToast("🌀 MAP 2 (ROOM_02_VENTILATION): Hãy nhặt Than + Cành Cây chế tạo Đuốc thắp sáng đường ống!");
    }

    private static bool IsKeptRoot(GameObject go)
    {
        string n = go.name;
        if (n == "Main Camera" || n == "Directional Light" || n == "Global Volume" || n == "EventSystem") return true;
        if (n.StartsWith("Map2_") || n.StartsWith("Room1_")) return true;
        if (go.GetComponentInChildren<PlayerController>(true) != null) return true;
        if (go.GetComponentInChildren<EnemyAI>(true) != null) return true;
        if (go.GetComponentInChildren<ItemPickup>(true) != null) return true;
        return false;
    }

    private static Transform FindDeep(GameObject[] roots, string exactName)
    {
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            Transform[] all = roots[i].GetComponentsInChildren<Transform>(true);
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k].name == exactName) return all[k];
            }
        }
        return null;
    }

    private static Material MakeLitMaterial(Color baseColor, float metallic, float smoothness, Color emission)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = baseColor;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (emission.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
        }
        return m;
    }

    private static GameObject BuildBox(string name, Transform parent, Vector3 center, Vector3 size, Material mat,
                                       bool visible, bool withCollider, bool castShadows)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;

        Renderer r = go.GetComponent<Renderer>();
        if (!visible)
        {
            r.enabled = false;
        }
        else
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        if (!withCollider)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                c.enabled = false;
                Destroy(c);
            }
        }
        return go;
    }

    private static void BuildMap2DuctLevel()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        GameObject[] roots = activeScene.GetRootGameObjects();

        // Lấy tham chiếu các đồ trang trí gốc của room2 TRƯỚC khi ẩn khối model gốc
        Transform srcAirCon = FindDeep(roots, "air_conditioner_11");
        Transform srcCobweb = FindDeep(roots, "mangnhen1 1");
        Transform srcGrille = FindDeep(roots, "ventilation_grille");

        GameObject levelRoot = new GameObject("Map2_DuctLevel");
        Transform lr = levelRoot.transform;

        float len = DuctZMax - DuctZMin;
        float midZ = (DuctZMin + DuctZMax) * 0.5f;

        Material wallMat = MakeLitMaterial(new Color(0.46f, 0.50f, 0.54f), 0.85f, 0.55f, Color.black);
        Material floorMat = MakeLitMaterial(new Color(0.33f, 0.35f, 0.37f), 0.75f, 0.35f, Color.black);
        Material ribMat = MakeLitMaterial(new Color(0.30f, 0.33f, 0.36f), 0.90f, 0.65f, Color.black);
        Material lampMat = MakeLitMaterial(new Color(1f, 0.95f, 0.80f), 0f, 0.5f, new Color(2.2f, 2.0f, 1.6f));

        // --- SÀN (kéo rộng ra phía camera để nhìn từ mặt cắt không bị hụt) ---
        float floorMinX = FarWallInnerX - DuctWallT;
        float floorMaxX = NearWallInnerX + 0.30f;
        BuildBox("Map2_Floor", lr,
            new Vector3((floorMinX + floorMaxX) * 0.5f, DuctFloorY - 0.025f, midZ),
            new Vector3(floorMaxX - floorMinX, 0.05f, len + 2f * DuctWallT),
            floorMat, true, true, true);

        // --- VÁCH XA (phía -X, hiển thị) ---
        BuildBox("Map2_FarWall", lr,
            new Vector3(FarWallInnerX - DuctWallT * 0.5f, DuctFloorY + DuctHeight * 0.5f, midZ),
            new Vector3(DuctWallT, DuctHeight, len + 2f * DuctWallT),
            wallMat, true, true, true);

        // --- VÁCH GẦN (phía camera +X): CHỈ CÓ VA CHẠM, KHÔNG HIỂN THỊ -> mặt cắt "ống cắt" để camera nhìn xuyên vào ---
        BuildBox("Map2_NearWall_Collider", lr,
            new Vector3(NearWallInnerX + DuctWallT * 0.5f, DuctFloorY + DuctHeight * 0.5f, midZ),
            new Vector3(DuctWallT, DuctHeight, len + 2f * DuctWallT),
            null, false, true, false);
        // Gờ thấp phía gần để nhìn ra viền ống (không chắn camera)
        BuildBox("Map2_NearLip", lr,
            new Vector3(NearWallInnerX + DuctWallT * 0.5f, DuctFloorY + 0.012f, midZ),
            new Vector3(DuctWallT, 0.024f, len + 2f * DuctWallT),
            ribMat, true, false, false);

        // --- TRẦN (không đổ bóng để ánh sáng vẫn lọt vào lòng ống) ---
        BuildBox("Map2_Ceiling", lr,
            new Vector3(DuctCenterX, CeilingInnerY + DuctWallT * 0.5f, midZ),
            new Vector3(DuctHalfWidth * 2f + DuctWallT * 2f, DuctWallT, len + 2f * DuctWallT),
            wallMat, true, true, false);

        // --- 2 VÁCH CHẮN ĐẦU / CUỐI ỐNG ---
        float capWidth = (NearWallInnerX + DuctWallT) - (FarWallInnerX - DuctWallT);
        float capCenterX = (NearWallInnerX + FarWallInnerX) * 0.5f;
        BuildBox("Map2_StartCap", lr,
            new Vector3(capCenterX, DuctFloorY + DuctHeight * 0.5f, DuctZMin - DuctWallT * 0.5f),
            new Vector3(capWidth, DuctHeight, DuctWallT),
            wallMat, true, true, true);
        BuildBox("Map2_EndCap", lr,
            new Vector3(capCenterX, DuctFloorY + DuctHeight * 0.5f, DuctZMax + DuctWallT * 0.5f),
            new Vector3(capWidth, DuctHeight, DuctWallT),
            wallMat, true, true, true);

        // --- GÂN NỐI ỐNG (chỉ trên vách xa, sàn, trần - không bao giờ chắn camera) ---
        for (float z = DuctZMin + 0.5f; z < DuctZMax - 0.1f; z += 0.6f)
        {
            BuildBox("Map2_Rib_Wall", lr,
                new Vector3(FarWallInnerX + 0.004f, DuctFloorY + DuctHeight * 0.5f, z),
                new Vector3(0.008f, DuctHeight, 0.02f), ribMat, true, false, false);
            BuildBox("Map2_Rib_Ceiling", lr,
                new Vector3(DuctCenterX, CeilingInnerY - 0.004f, z),
                new Vector3(DuctHalfWidth * 2f, 0.008f, 0.02f), ribMat, true, false, false);
            BuildBox("Map2_Rib_Floor", lr,
                new Vector3(DuctCenterX, DuctFloorY + 0.001f, z),
                new Vector3(DuctHalfWidth * 2f, 0.002f, 0.02f), ribMat, true, false, false);
        }

        // --- ĐÈN TRẦN DỌC ĐƯỜNG ỐNG (Tối ưu: chỉ tạo 2 Point Light không chồng lấn để giảm tải GPU) ---
        for (float z = DuctZMin + 0.45f; z < DuctZMax; z += 1.0f)
        {
            BuildBox("Map2_LampFixture", lr,
                new Vector3(DuctCenterX - 0.05f, CeilingInnerY - 0.006f, z),
                new Vector3(0.06f, 0.008f, 0.10f), lampMat, true, false, false);
        }

        float[] lightZPositions = { 0.40f, 2.20f };
        Color[] lampColors = { new Color(0.65f, 0.80f, 0.95f), new Color(0.90f, 0.78f, 0.58f) };
        for (int li = 0; li < lightZPositions.Length; li++)
        {
            GameObject lGo = new GameObject("Map2_DuctLight");
            lGo.transform.SetParent(lr, false);
            lGo.transform.position = new Vector3(DuctCenterX - 0.02f, CeilingInnerY - 0.04f, lightZPositions[li]);
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lampColors[li];
            l.intensity = 0.28f;
            l.range = 1.15f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForceVertex;
        }

        // --- ĐỒ TRANG TRÍ TÁI SỬ DỤNG TỪ ROOM2 (đã bỏ va chạm, không đặt mạng nhện tĩnh để tránh nhầm với vật phẩm Mạng Nhện rơi ra) ---
        PlaceRoom2Prop(srcGrille, lr, new Vector3(0f, DuctFloorY + 0.15f, 1.75f), 0.20f, PropSnap.FarWall);
        PlaceRoom2Prop(srcAirCon, lr, new Vector3(0f, DuctFloorY + 0.10f, 2.55f), 0.18f, PropSnap.FarWallFloor);

        // --- ẨN KHỐI MODEL GỐC CỦA ROOM2 & GIẢM ĐÈN DIRECTIONAL LIGHT VỪA PHẢI ĐỂ ĐUỐC PHÁT HUY TÁC DỤNG ---
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject go = roots[i];
            if (go == null || go == levelRoot) continue;
            if (go.name == "Directional Light")
            {
                Light dl = go.GetComponent<Light>();
                if (dl != null)
                {
                    dl.intensity = 0.22f;
                    dl.color = new Color(0.62f, 0.72f, 0.85f);
                }
                continue;
            }
            if (IsKeptRoot(go)) continue;
            go.SetActive(false);
        }

        // Ánh sáng môi trường đường ống thông gió dịu mờ (vẫn nhìn rõ đường và vật phẩm, khi thắp Đuốc sẽ rực sáng ấm áp)
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.17f, 0.20f, 0.24f);

        Physics.SyncTransforms();
    }

    private enum PropSnap { FarWall, FarWallFloor, FarWallCeiling }

    private static void PlaceRoom2Prop(Transform src, Transform parent, Vector3 anchor, float maxSize, PropSnap snap)
    {
        if (src == null) return;

        GameObject clone = Instantiate(src.gameObject);
        clone.name = "Map2_Prop_" + src.name;
        clone.SetActive(true);
        clone.transform.SetParent(parent, true);

        foreach (Collider c in clone.GetComponentsInChildren<Collider>(true))
        {
            c.enabled = false;
            Destroy(c);
        }
        foreach (Rigidbody rb in clone.GetComponentsInChildren<Rigidbody>(true))
        {
            Destroy(rb);
        }

        Renderer[] rs = clone.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) { Destroy(clone); return; }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim < 0.00001f) { Destroy(clone); return; }
        clone.transform.localScale *= maxSize / maxDim;

        // Đo lại sau khi đổi tỉ lệ
        b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);

        // Không cho đồ trang trí lấn quá 1/3 bề rộng lòng ống (tránh che nhân vật)
        float maxDepth = DuctHalfWidth * 0.66f;
        if (b.size.x > maxDepth)
        {
            clone.transform.localScale *= maxDepth / b.size.x;
            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        }

        Vector3 target = anchor;
        target.x = FarWallInnerX + b.extents.x + 0.003f;
        if (snap == PropSnap.FarWallFloor) target.y = DuctFloorY + b.extents.y + 0.001f;
        else if (snap == PropSnap.FarWallCeiling) target.y = CeilingInnerY - b.extents.y - 0.003f;
        target.y = Mathf.Clamp(target.y, DuctFloorY + b.extents.y, CeilingInnerY - b.extents.y);

        clone.transform.position += target - b.center;

        // Gắn BoxCollider rắn cho vật thể đặt dưới sàn Map 2 để nhân vật không thể đi xuyên qua
        if (snap == PropSnap.FarWallFloor)
        {
            GameObject colGo = new GameObject("Map2_PropCol_" + src.name);
            colGo.transform.SetParent(parent, false);
            colGo.transform.position = target;
            BoxCollider bc = colGo.AddComponent<BoxCollider>();
            bc.size = new Vector3(Mathf.Max(0.04f, b.size.x), Mathf.Max(0.08f, b.size.y), Mathf.Max(0.04f, b.size.z));
        }
    }

    private static GameObject InstantiatePlayerV2Fallback()
    {
        GameObject playerPrefab = Resources.Load<GameObject>("Player_V2_Template");
#if UNITY_EDITOR
        if (playerPrefab == null)
        {
            playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/character_V2/tripo_convert_b0f0bc7c-8966-417d-8980-40dfb7dbabb6@Idle.fbx");
            if (playerPrefab == null)
            {
                string fbxPath = UnityEditor.AssetDatabase.GUIDToAssetPath("8116dedb875bf6e479120a29d390a6b9");
                if (!string.IsNullOrEmpty(fbxPath))
                    playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            }
        }
#endif
        GameObject playerGo;
        if (playerPrefab != null)
        {
            playerGo = Instantiate(playerPrefab);
            playerGo.name = "player_v2";
            playerGo.transform.localScale = new Vector3(0.03841332f, 0.037831157f, 0.04288886f);
#if UNITY_EDITOR
            Animator anim = playerGo.GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController == null)
            {
                var ctrl = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/character_V2/character_v2_anmator.controller");
                if (ctrl == null)
                {
                    string ctrlPath = UnityEditor.AssetDatabase.GUIDToAssetPath("e7fde26a637d4194fbf27ac5790fea40");
                    if (!string.IsNullOrEmpty(ctrlPath))
                        ctrl = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ctrlPath);
                }
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
#endif
        }
        else
        {
            playerGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            playerGo.name = "player_v2";
            playerGo.transform.localScale = new Vector3(0.038f, 0.038f, 0.042f);
        }

        playerGo.tag = "Player";
        return playerGo;
    }

    private static PlayerController EnsurePlayerInMap2()
    {
        PlayerController pc = PlayerController.Instance;
        if (pc == null)
        {
            pc = FindAnyObjectByType<PlayerController>();
        }

        if (pc == null)
        {
            GameObject playerGo = InstantiatePlayerV2Fallback();
            pc = playerGo.GetComponent<PlayerController>();
            if (pc == null) pc = playerGo.AddComponent<PlayerController>();

            PlayerHealth ph = playerGo.GetComponent<PlayerHealth>();
            if (ph == null) ph = playerGo.AddComponent<PlayerHealth>();
            ph.enabled = true;
            ph.showHealthUI = true;

            InventoryManager inv = playerGo.GetComponent<InventoryManager>();
            if (inv == null) inv = playerGo.AddComponent<InventoryManager>();
            inv.enabled = true;
        }

        pc.gameObject.SetActive(true);
        pc.enabled = true;
        pc.ApplyWorldScale(1.0f);
        pc.overrideRoomBounds = true;
        pc.limitToRoom = true;
        // Giới hạn cứng = đúng lòng đường ống (trừ bán kính nhân vật) -> không thể xuyên tường / ra khỏi map
        float r = Mathf.Max(0.025f, pc.playerRadius) + 0.005f;
        pc.minX = FarWallInnerX + r;
        pc.maxX = NearWallInnerX - r;
        pc.minZ = DuctZMin + r;
        pc.maxZ = DuctZMax - r;
        pc.groundY = DuctFloorY;
        pc.lockToGroundY = true;
        pc.ceilingY = CeilingInnerY - pc.playerHeight - 0.005f;

        // Đặt nhân vật ở vị trí xuất phát đầu đường ống thông gió Map 2
        pc.transform.position = new Vector3(DuctCenterX, DuctFloorY, DuctZMin + 0.40f);
        pc.transform.rotation = Quaternion.Euler(0f, 0f, 0f);

        return pc;
    }

    private static void BindCameraToPlayer(Transform playerTransform)
    {
        if (playerTransform == null) return;

        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            mainCam = FindAnyObjectByType<Camera>();
        }
        if (mainCam == null) return;

        // Tắt các object con gắn sẵn trên camera của room2 hoặc rom3
        string activeSceneName = SceneManager.GetActiveScene().name;
        if (activeSceneName == "room2" || activeSceneName == "rom3" || activeSceneName == "ROM3")
        {
            for (int i = 0; i < mainCam.transform.childCount; i++)
            {
                mainCam.transform.GetChild(i).gameObject.SetActive(false);
            }
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.02f, 0.025f, 0.03f, 1f);
            mainCam.farClipPlane = 50f;
        }

        CameraFollow25D follow = mainCam.GetComponent<CameraFollow25D>();
        if (follow == null)
        {
            follow = mainCam.gameObject.AddComponent<CameraFollow25D>();
        }

        // Map 3 là phòng kho rộng: đặt góc Camera nhìn dọc trục -X (offset.z = 0, yaw = -90) và khóa biên minCamZ = 2.16f
        // giúp khi nhân vật đi dọc bờ tường Nam (Z = 2.02f) không bao giờ bị tường Nam che khuất hay lộ phần ngoài map (Hình 6)
        bool isMap3 = (activeSceneName == "rom3" || activeSceneName == "ROM3");
        Vector3 stdOffset = isMap3
            ? new Vector3(0.26f, 0.145f, 0.0f)
            : new Vector3(0.1628f, 0.0815f, -0.0621f);
        Vector3 stdRot = isMap3
            ? new Vector3(14.5f, -90.0f, 0f)
            : new Vector3(9.22f, -74.3f, 0f);

        follow.target = playerTransform;
        follow.lockCurrentSceneView = false;
        follow.offset = stdOffset;
        follow.fixedRotation = stdRot;
        follow.smoothSpeed = 0.08f;
        follow.clampInsideRoomWalls = isMap3;
        if (isMap3)
        {
            follow.maxCamX = -10.66f;
            follow.minCamZ = 2.16f;
            follow.maxCamZ = 4.92f;
        }

        mainCam.transform.position = playerTransform.position + stdOffset;
        mainCam.transform.eulerAngles = stdRot;
        mainCam.nearClipPlane = 0.01f;

        PlayerController pc = playerTransform.GetComponent<PlayerController>();
        if (pc != null)
        {
            pc.cameraTransform = mainCam.transform;
        }
    }

    // =========================================================================================
    // 3. TRIỆU HỒI Ổ 3 BỌ CÁNH CỨNG ĐỘC (Beetle x3 - Nhiệm Vụ MS_ROOM2_CLEAR_BEETLES)
    // =========================================================================================
    private static void SpawnMap2ExclusiveEnemies()
    {
        // Bọ Cánh Cứng Độc #1 (Đoạn đầu ống thông gió, rơi spider_silk)
        GameObject b1 = SpawnMap2Enemy(
            prefabResourceName: "Room2_RhinoBeetle",
            goName: "Enemy_Map2_Beetle_1",
            displayName: "Bọ Cánh Cứng Độc #1",
            species: EnemyAI.EnemySpecies.Beetle,
            position: new Vector3(1.65f, 0.05f, 0.42f),
            scale: new Vector3(0.019f, 0.019f, 0.019f),
            hp: 45f,
            damage: 12f,
            moveSpd: 0.21f,
            territoryRad: 0.38f,
            fallbackColor: new Color(0.35f, 0.22f, 0.15f)
        );

        // Bọ Cánh Cứng Độc #2 (Giữa đường ống thông gió, rơi spider_silk)
        GameObject b2 = SpawnMap2Enemy(
            prefabResourceName: "Room2_RhinoBeetle",
            goName: "Enemy_Map2_Beetle_2",
            displayName: "Bọ Cánh Cứng Độc #2",
            species: EnemyAI.EnemySpecies.Beetle,
            position: new Vector3(1.65f, 0.05f, 1.15f),
            scale: new Vector3(0.019f, 0.019f, 0.019f),
            hp: 45f,
            damage: 12f,
            moveSpd: 0.21f,
            territoryRad: 0.40f,
            fallbackColor: new Color(0.35f, 0.22f, 0.15f)
        );

        // Bọ Cánh Cứng Độc #3 (Chắn trước khu vực Hộp Điện & Quạt Thông Gió, rơi spider_silk)
        GameObject b3 = SpawnMap2Enemy(
            prefabResourceName: "Room2_RhinoBeetle",
            goName: "Enemy_Map2_Beetle_3",
            displayName: "Bọ Cánh Cứng Độc #3",
            species: EnemyAI.EnemySpecies.Beetle,
            position: new Vector3(1.65f, 0.05f, 1.82f),
            scale: new Vector3(0.020f, 0.020f, 0.020f),
            hp: 50f,
            damage: 14f,
            moveSpd: 0.22f,
            territoryRad: 0.38f,
            fallbackColor: new Color(0.38f, 0.20f, 0.14f)
        );

        if (Map2QuestManager.Instance != null)
        {
            if (b1 != null) Map2QuestManager.Instance.RegisterMap2Beetle(b1.GetComponent<EnemyAI>());
            if (b2 != null) Map2QuestManager.Instance.RegisterMap2Beetle(b2.GetComponent<EnemyAI>());
            if (b3 != null) Map2QuestManager.Instance.RegisterMap2Beetle(b3.GetComponent<EnemyAI>());
        }
    }

    private static GameObject SpawnMap2Enemy(
        string prefabResourceName,
        string goName,
        string displayName,
        EnemyAI.EnemySpecies species,
        Vector3 position,
        Vector3 scale,
        float hp,
        float damage,
        float moveSpd,
        float territoryRad,
        Color fallbackColor)
    {
        GameObject srcPrefab = Resources.Load<GameObject>(prefabResourceName);
#if UNITY_EDITOR
        if (srcPrefab == null)
        {
            if (species == EnemyAI.EnemySpecies.Ant || species == EnemyAI.EnemySpecies.MutantBlueAnt)
            {
                srcPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Ant.prefab");
            }
            if (srcPrefab == null)
            {
                srcPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy_Beetle.prefab");
            }
            if (srcPrefab == null)
            {
                string beetleAssetPath = UnityEditor.AssetDatabase.GUIDToAssetPath("a2dfe588a42016e40892b72d31fd1cf6");
                if (!string.IsNullOrEmpty(beetleAssetPath))
                {
                    srcPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(beetleAssetPath);
                }
            }
        }
#endif
        GameObject enemyGo;

        if (srcPrefab != null)
        {
            enemyGo = Instantiate(srcPrefab, position, Quaternion.Euler(0f, 180f, 0f));
        }
        else
        {
            enemyGo = BuildProceduralInsectFallback(species, fallbackColor);
            enemyGo.transform.position = position;
            enemyGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        }

        enemyGo.name = goName;
        enemyGo.transform.localScale = scale;

        // Chuẩn hóa kích cỡ nếu model FBX gốc quá lớn hoặc quá nhỏ
        NormalizeEnemyVisualBounds(enemyGo, species == EnemyAI.EnemySpecies.RhinoBeetle ? 0.12f : 0.10f);

        // Sửa lỗi shader tím/hồng hoặc vật liệu bị gán nhầm Normal Map lên BaseMap (làm bọ biến thành màu xanh tím)
        FixEnemyUrpMaterials(enemyGo, fallbackColor);

        SphereCollider sc = enemyGo.GetComponent<SphereCollider>();
        if (sc == null && enemyGo.GetComponent<Collider>() == null)
        {
            sc = enemyGo.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.8f;
        }
        foreach (Collider c in enemyGo.GetComponentsInChildren<Collider>(true))
        {
            c.isTrigger = true;
        }

        EnemyAI ai = enemyGo.GetComponent<EnemyAI>();
        if (ai == null) ai = enemyGo.AddComponent<EnemyAI>();

        ai.species = species;
        ai.preserveCustomScale = true;
        ai.enemyName = displayName;
        ai.maxHealth = hp;
        ai.currentHealth = hp;
        ai.moveSpeed = moveSpd;
        ai.patrolSpeed = moveSpd * 0.65f;
        ai.attackDamage = damage;
        ai.useTerritoryPatrol = true;
        ai.territoryCenter = position;
        ai.territoryRadius = territoryRad;
        ai.detectionRange = 0.50f;
        ai.attackRange = 0.14f;
        ai.minStopDistance = 0.088f;
        ai.showHealthBar = true;
        ai.healthBarVisibleDistance = 0.34f;
        ai.healthBarHeightOffset = 0.065f;
        ai.animator = enemyGo.GetComponentInChildren<Animator>();
        ai.RebuildWaypoints();

        return enemyGo;
    }

    private static void NormalizeEnemyVisualBounds(GameObject enemyGo, float desiredWorldSize)
    {
        Renderer[] renderers = enemyGo.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim > 0.0001f && (maxDim > desiredWorldSize * 1.65f || maxDim < desiredWorldSize * 0.45f))
        {
            float factor = desiredWorldSize / maxDim;
            enemyGo.transform.localScale *= factor;
        }
    }

    private static GameObject BuildProceduralInsectFallback(EnemyAI.EnemySpecies species, Color bodyColor)
    {
        GameObject root = new GameObject("ProceduralEnemy");
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material mat = new Material(sh);
        mat.color = bodyColor;

        GameObject thorax = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        thorax.transform.SetParent(root.transform, false);
        thorax.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        thorax.transform.localScale = new Vector3(0.75f, 0.55f, 1.15f);
        thorax.GetComponent<Renderer>().sharedMaterial = mat;

        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.transform.SetParent(root.transform, false);
        head.transform.localPosition = new Vector3(0f, 0.42f, 0.65f);
        head.transform.localScale = new Vector3(0.50f, 0.45f, 0.55f);
        head.GetComponent<Renderer>().sharedMaterial = mat;

        if (species == EnemyAI.EnemySpecies.RhinoBeetle)
        {
            GameObject horn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            horn.transform.SetParent(root.transform, false);
            horn.transform.localPosition = new Vector3(0f, 0.68f, 0.92f);
            horn.transform.localRotation = Quaternion.Euler(48f, 0f, 0f);
            horn.transform.localScale = new Vector3(0.14f, 0.45f, 0.14f);
            horn.GetComponent<Renderer>().sharedMaterial = mat;
        }

        return root;
    }

    private static void SpawnMap2WorldItems()
    {
        float itemY = DuctFloorY + 0.012f;

        // 1. Nguyên liệu Nhiệm Vụ 1 (MS_ROOM2_CRAFT_TORCH): Than Đá (coal) + Cành Cây (stick) đặt ngay đầu ống thông gió
        ItemPickup.CreateWorldDropById("coal", new Vector3(1.57f, itemY, -0.22f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(1.73f, itemY, -0.10f));

        // Bổ sung thêm nguyên liệu dự phòng dọc đường ống thông gió
        ItemPickup.CreateWorldDropById("coal", new Vector3(1.57f, itemY, 0.76f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(1.73f, itemY, 0.88f));
        ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.LongBone, new Vector3(1.57f, itemY, 1.50f));
        ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.SpiderSilk, new Vector3(1.72f, itemY, 2.05f));

        // Tạo 1 Ống Tiêm Hồi Máu (HealthSyringe) ở giữa đường ống thông gió bằng đúng Prefab 3D gốc
        GameObject syringePrefab = Resources.Load<GameObject>("HealthSyringe");
#if UNITY_EDITOR
        if (syringePrefab == null)
        {
            syringePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/HealthSyringe.prefab");
            if (syringePrefab == null)
                syringePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/health_syringe.obj");
        }
#endif
        GameObject syringeGo;
        if (syringePrefab != null)
        {
            syringeGo = Instantiate(syringePrefab, new Vector3(1.65f, itemY, 0.38f), Quaternion.Euler(45f, 0f, 0f));
            syringeGo.transform.localScale = new Vector3(0.035f, 0.035f, 0.035f);
        }
        else
        {
            syringeGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            syringeGo.transform.position = new Vector3(1.65f, itemY + 0.008f, 0.38f);
            syringeGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            syringeGo.transform.localScale = new Vector3(0.022f, 0.035f, 0.022f);
        }
        syringeGo.name = "HealthSyringe_Map2";

        SphereCollider sc = syringeGo.GetComponent<SphereCollider>();
        if (sc == null) sc = syringeGo.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 1.5f;

        ItemPickup pickup = syringeGo.GetComponent<ItemPickup>();
        if (pickup == null) pickup = syringeGo.AddComponent<ItemPickup>();
        pickup.itemType = ItemPickup.ItemType.Health;
        pickup.healAmount = 35f;
        pickup.pickupRange = 0.28f;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.006f;
        pickup.rotationSpeed = 65f;
        pickup.requireConfirmation = true;
    }

    // =========================================================================================
    // 3B. THIẾT LẬP MÔI TRƯỜNG & NHIỆM VỤ MAP 3 (rom3 - ROOM_03_STORAGE_LAB - BẠN 3)
    // =========================================================================================
    private const float Map3FloorY = 0.0f;
    private static float s_map3MinX = -15.42f;
    private static float s_map3MaxX = -10.92f;
    private static float s_map3MinZ = 2.02f;
    private static float s_map3MaxZ = 5.08f;
    private static readonly List<Renderer> s_map3EastForegroundWallRenderers = new List<Renderer>();
    private static readonly List<Renderer> s_map3OccludingPropRenderers = new List<Renderer>();

    private static void SetupMap3EnvironmentAndGameplay()
    {
        if (GameObject.Find("Room3_To_Room2_Portal") != null) return;

        // 0. Ẩn / loại bỏ lan can (langcang*) và tường phụ (tuongchuahoachat) chắn giữa map
        RemoveMap3ExtraWallAndRailings();

        // 1. Tạo collider vật lý tối ưu (không tạo hàng chục nghìn BoxCollider con gây lag) + 3 kệ leo
        BuildMap3CollidersAndShelves();
        SetupMap3Lighting();
        Physics.SyncTransforms();

        // 2. Đảm bảo Nhân Vật (player_v2) có mặt tại vị trí trống an toàn ở Map 3 và gắn Camera 2.5D
        PlayerController pc = EnsurePlayerInMap3();
        if (pc != null)
        {
            BindCameraToPlayer(pc.transform);
        }

        // 3. Tạo cổng ống thông gió quay về Map 2 (room2) gắn áp sát tường phía Tây và hướng mặt lưới ra ngoài (+X) như Map 2
        float portalZ = 3.55f;
        float westWallInnerX = DetectMap3WestWallInnerX(portalZ);
        GameObject backPortalGo = new GameObject("Room3_To_Room2_Portal");
        RoomPortalAndMap2Manager mgr = backPortalGo.AddComponent<RoomPortalAndMap2Manager>();
        mgr.targetSceneName = "room2";
        mgr.portalTitle = "🌀 QUAY VỀ MAP 2 (ỐNG THÔNG GIÓ)";
        mgr.portalSubtitle = "Bấm phím [G] hoặc Click để quay lại Đường Ống Thông Gió";
        mgr.portalWorldPos = new Vector3(westWallInnerX + 0.004f, Map3FloorY, portalZ);
        mgr.interactDistance = 0.28f;
        mgr.autoEnterDistance = 0.0f;
        mgr.cachedIsRoom2 = false;
        mgr.sceneEnterTime = Time.time;
        // customYawDegrees = -90f: mặt cửa (louvers) hướng thẳng ra ngoài (+X) vào trong phòng, phần ống âm tường cắm vào tường Tây (-X)
        mgr.BuildPortalVisuals(new Color(0.25f, 0.90f, 0.55f, 1f), false, -90f);

        // 4. Khởi tạo Map3QuestManager (QUEST_MAIN_MAP3)
        if (Map3QuestManager.Instance == null)
        {
            GameObject qGo = new GameObject("Map3_QuestManager");
            qGo.AddComponent<Map3QuestManager>();
        }

        // 5. Triệu hồi 4 côn trùng phục kích (Ant x2 + Beetle x2 - MS_ROOM3_SURVIVE_AMBUSH)
        SpawnMap3AmbushEnemies();

        // 6. Rải nguyên liệu chế tạo Thang Leo / Balo (MS_ROOM3_CRAFT_GEAR) & 3 Mảnh Ghi Chú Mật Mã (MS_ROOM3_FIND_CLUES)
        SpawnMap3ItemsAndClues();

        // 7. Tạo Bảng Khóa Số Điện Tử (CodeLockUI - MS_ROOM3_UNLOCK_DOOR, mã 7492) ngay mặt trong bờ tường Nam (Z=2.04f) cạnh cổng an ninh 'cong'
        Transform congDoor = FindDeep(SceneManager.GetActiveScene().GetRootGameObjects(), "cong");
        Vector3 keypadPos = new Vector3(-12.88f, Map3FloorY, 2.04f);
        CodeLockUI.CreateKeypadAndExitDoor(keypadPos, congDoor);
        Physics.SyncTransforms();
    }

    private static float DetectMap3WestWallInnerX(float sampleZ)
    {
        Vector3 rayOrigin = new Vector3(-14.60f, Map3FloorY + 0.068f, sampleZ);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.left, 1.5f, ~0, QueryTriggerInteraction.Ignore);
        float bestX = -15.38f;
        float minDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null) continue;
            if (h.point.x < -15.10f && h.point.x > -15.65f && h.distance < minDist)
            {
                minDist = h.distance;
                bestX = h.point.x;
            }
        }
        return bestX;
    }

    private static PlayerController EnsurePlayerInMap3()
    {
        PlayerController pc = PlayerController.Instance;
        if (pc == null)
        {
            pc = FindAnyObjectByType<PlayerController>();
        }

        if (pc == null)
        {
            GameObject playerGo = InstantiatePlayerV2Fallback();
            pc = playerGo.GetComponent<PlayerController>();
            if (pc == null) pc = playerGo.AddComponent<PlayerController>();

            PlayerHealth ph = playerGo.GetComponent<PlayerHealth>();
            if (ph == null) ph = playerGo.AddComponent<PlayerHealth>();
            ph.enabled = true;
            ph.showHealthUI = true;

            InventoryManager inv = playerGo.GetComponent<InventoryManager>();
            if (inv == null) inv = playerGo.AddComponent<InventoryManager>();
            inv.enabled = true;
        }

        pc.gameObject.SetActive(true);
        pc.enabled = true;
        pc.ApplyWorldScale(1.0f);
        pc.checkCollisions = true;
        pc.collisionMask = Physics.DefaultRaycastLayers & ~(1 << LayerMask.NameToLayer("Ignore Raycast"));
        pc.playerRadius = 0.025f;
        pc.playerHeight = 0.068f;
        pc.overrideRoomBounds = true;
        pc.limitToRoom = true;
        pc.minX = s_map3MinX;
        pc.maxX = s_map3MaxX;
        pc.minZ = s_map3MinZ;
        pc.maxZ = s_map3MaxZ;
        pc.groundY = Map3FloorY;
        pc.lockToGroundY = true;
        pc.ceilingY = 0.65f;

        // Đặt nhân vật ở lối thông thoáng phía Tây (giữa thùng hóa chất Z<=2.47 và lan can Z>=2.95) để đi thẳng ra toàn map không bị cản
        Vector3 desiredSpawn = new Vector3(-14.70f, Map3FloorY, 2.72f);
        if (Physics.CheckSphere(desiredSpawn + Vector3.up * 0.04f, 0.04f, pc.collisionMask, QueryTriggerInteraction.Ignore))
        {
            Vector3[] fallbacks = new Vector3[]
            {
                new Vector3(-14.55f, Map3FloorY, 2.75f),
                new Vector3(-14.78f, Map3FloorY, 3.55f),
                new Vector3(-14.35f, Map3FloorY, 2.80f),
                new Vector3(-13.50f, Map3FloorY, 3.85f)
            };
            for (int i = 0; i < fallbacks.Length; i++)
            {
                if (!Physics.CheckSphere(fallbacks[i] + Vector3.up * 0.04f, 0.04f, pc.collisionMask, QueryTriggerInteraction.Ignore))
                {
                    desiredSpawn = fallbacks[i];
                    break;
                }
            }
        }

        pc.SafeTeleportTo(desiredSpawn);
        pc.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

        return pc;
    }

    private static bool IsHierarchyMatching(Transform t, params string[] keywords)
    {
        Transform cur = t;
        while (cur != null)
        {
            string lower = cur.name.ToLowerInvariant();
            for (int i = 0; i < keywords.Length; i++)
            {
                if (lower.Contains(keywords[i])) return true;
            }
            cur = cur.parent;
        }
        return false;
    }

    private static void RemoveMap3ExtraWallAndRailings()
    {
        s_map3EastForegroundWallRenderers.Clear();
        s_map3OccludingPropRenderers.Clear();
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;
            string lower = root.name.ToLowerInvariant().Trim();
            // Ẩn toàn bộ lan can (langcang*), cả 2 khối tường phụ (tuongchuahoachat, tuongchuahoachat (2)) và mảng san2 thừa nhô cao giữa phòng
            if (lower.StartsWith("langcang") || lower.StartsWith("tuongchuahoachat") || lower == "san2")
            {
                root.SetActive(false);
            }
        }

        // Cân bằng phẳng tuyệt đối mặt sàn kim loại (sannha) về Y=0.000f và hạ/nâng toàn bộ vật thể chạm khít mặt đất (0mm lơ lửng)
        AlignAndGroundMap3FloorAndProps(roots);
    }

    private static void AlignAndGroundMap3FloorAndProps(GameObject[] roots)
    {
        Transform deongTr = null;
        Transform ongTr = null;

        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null || !root.activeInHierarchy) continue;
            string lower = root.name.ToLowerInvariant().Trim();

            // 1. Cân bằng mặt sàn '20261124093852_40bff1e6' (sannha.glb) bỏ góc nghiêng -3.419 độ để mặt sàn phẳng 100% tại Y = 0.000f
            if (lower.Contains("20261124093852") || lower == "sannha")
            {
                root.transform.rotation = Quaternion.Euler(0f, -89.658f, 0f);
                root.transform.position = new Vector3(-15.729646f, 0.1128f, 3.7727132f);
                continue;
            }

            // 2. Hạ toàn bộ 9 thùng hóa chất (thunghoachat1 & thunghoachat1 (1..8)) chạm khít mặt sàn Y = 0.000f (Hình 1)
            if (lower.StartsWith("thunghoachat"))
            {
                Renderer rootRen = root.GetComponent<Renderer>();
                if (rootRen == null) rootRen = root.GetComponentInChildren<Renderer>();
                if (rootRen != null)
                {
                    float dy = Map3FloorY - rootRen.bounds.min.y;
                    root.transform.position += new Vector3(0f, dy, 0f);
                }

                Renderer[] barrelRens = root.GetComponentsInChildren<Renderer>(true);
                for (int b = 0; b < barrelRens.Length; b++)
                {
                    Renderer br = barrelRens[b];
                    if (br == null) continue;
                    s_map3OccludingPropRenderers.Add(br);
                    if (br.transform == root.transform) continue;
                    float bDy = Map3FloorY - br.bounds.min.y;
                    if (Mathf.Abs(bDy) > 0.0005f)
                    {
                        br.transform.position += new Vector3(0f, bDy, 0f);
                    }
                }
                continue;
            }

            if (lower == "deongnghiem") { deongTr = root.transform; continue; }
            if (lower == "ongthinghiem") { ongTr = root.transform; continue; }

            // 3. Đặt chân Bàn Máy Thí Nghiệm (maythinghiem) chạm khít sàn Y = 0.000f (bù 2.5cm đỉnh rác dưới đáy GLB)
            if (lower == "maythinghiem")
            {
                if (TryGetCombinedBounds(root, out Bounds mb))
                {
                    float actualLegsBottomY = mb.min.y + 0.024f;
                    root.transform.position += new Vector3(0f, Map3FloorY - actualLegsBottomY, 0f);
                }
                continue;
            }

            // 4. Đặt Máy Chủ (maychu), Tủ Máy Đo 1 & 2 (maydo1, maydo2), Trụ Báo Đỏ (cotbaodo), Bảng Cảnh Báo và Dây Cáp chạm khít sàn Y = 0.000f
            // Đồng thời đẩy maydo1 áp sát vào góc tường Đông-Bắc để mở rộng lối đi và không tạo góc kẹt che khuất nhân vật (Hình 5)
            if (lower == "maychu" || lower == "maydo1" || lower == "maydo2" || lower == "cotbaodo" || lower == "bangcanhbao" || lower.StartsWith("day1"))
            {
                if (TryGetCombinedBounds(root, out Bounds pb))
                {
                    float bottomBias = (lower == "maydo1") ? 0.010f : ((lower == "maydo2") ? 0.007f : 0.002f);
                    float actualBottomY = pb.min.y + bottomBias;
                    float shiftX = 0f;
                    float shiftZ = 0f;

                    if (lower == "maydo1")
                    {
                        // Đưa lưng maydo1 áp sát tường Đông (X = -10.00f) và tường Bắc (Z = 5.08f)
                        shiftX = -10.00f - pb.max.x;
                        shiftZ = 5.08f - pb.max.z;
                    }
                    else if (lower == "day1 (2)")
                    {
                        shiftX = 0.24f;
                    }

                    root.transform.position += new Vector3(shiftX, Map3FloorY - actualBottomY, shiftZ);
                }

                if (lower == "maydo1" || lower == "maydo2" || lower == "cotbaodo")
                {
                    Renderer[] mRens = root.GetComponentsInChildren<Renderer>(true);
                    for (int m = 0; m < mRens.Length; m++)
                    {
                        if (mRens[m] != null) s_map3OccludingPropRenderers.Add(mRens[m]);
                    }
                }
                continue;
            }

            // 5. Thu thập các mảnh tường ở rìa phía Đông (hướng về màn hình / Camera, X > -10.85f) để tự động ẩn khi nhân vật đi sát tường (Hình 2)
            if (lower.StartsWith("tuong"))
            {
                Renderer[] wallRens = root.GetComponentsInChildren<Renderer>(true);
                for (int w = 0; w < wallRens.Length; w++)
                {
                    Renderer wr = wallRens[w];
                    if (wr == null) continue;
                    string wn = wr.gameObject.name.ToLowerInvariant();
                    if (wn.Contains("cong")) continue;
                    if (wr.bounds.center.x > -10.85f)
                    {
                        s_map3EastForegroundWallRenderers.Add(wr);
                    }
                }
            }
        }

        // 6. Nâng đồng bộ Đế Ống Nghiệm (deongnghiem) + Ống Thí Nghiệm Xanh (ongthinghiem) chạm khít mặt sàn Y = 0.000f
        if (deongTr != null && TryGetCombinedBounds(deongTr.gameObject, out Bounds deongB))
        {
            float shiftY = Map3FloorY - deongB.min.y;
            deongTr.position += new Vector3(0f, shiftY, 0f);
            if (ongTr != null)
            {
                ongTr.position += new Vector3(0f, shiftY, 0f);
            }
        }
    }

    private static bool TryGetCombinedBounds(GameObject go, out Bounds combined)
    {
        combined = default;
        if (go == null) return false;
        Renderer[] rens = go.GetComponentsInChildren<Renderer>(true);
        bool hasAny = false;
        for (int i = 0; i < rens.Length; i++)
        {
            if (rens[i] == null) continue;
            if (!hasAny)
            {
                combined = rens[i].bounds;
                hasAny = true;
            }
            else
            {
                combined.Encapsulate(rens[i].bounds);
            }
        }
        return hasAny;
    }

    private static void BuildMap3CollidersAndShelves()
    {
        GameObject envRoot = new GameObject("Map3_PhysicsAndShelves");

        // Giới hạn di chuyển về phía màn hình (+X) dừng tại đường kẻ sàn X = -10.92f ngay phía trước máy chủ maychu theo đúng Hình 1
        s_map3MinX = -15.42f;
        s_map3MaxX = -10.92f;
        s_map3MinZ = 2.02f;
        s_map3MaxZ = 5.08f;

        // 1. Tạo 4 tường bao vật lý chuẩn xác
        CreateStaticBoxCollider(envRoot.transform, "Map3_Boundary_West", new Vector3(-15.55f, Map3FloorY + 0.18f, 3.55f), new Vector3(0.22f, 0.40f, 3.80f));
        CreateStaticBoxCollider(envRoot.transform, "Map3_Boundary_East", new Vector3(-10.79f, Map3FloorY + 0.18f, 3.55f), new Vector3(0.22f, 0.40f, 3.80f));
        CreateStaticBoxCollider(envRoot.transform, "Map3_Boundary_North", new Vector3(-12.70f, Map3FloorY + 0.18f, 5.21f), new Vector3(6.00f, 0.40f, 0.22f));
        CreateStaticBoxCollider(envRoot.transform, "Map3_Boundary_South", new Vector3(-12.70f, Map3FloorY + 0.18f, 1.88f), new Vector3(6.00f, 0.40f, 0.22f));

        // 2. Tạo Collider Vật Lý Bám Sát 100% Thân Thực Tế Trong Unity Cho Từng Vật Thể Nội Thất:
        GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();

        // 2A. Cụm 9 Thùng Hóa Chất Trái (thunghoachat1 - Hình 1): Gắn collider ôm sát từng thùng
        Transform barrelRoot = FindDeep(roots, "thunghoachat1");
        if (barrelRoot != null)
        {
            Renderer[] barrelRens = barrelRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < barrelRens.Length; i++)
            {
                Renderer br = barrelRens[i];
                if (br == null) continue;
                Bounds bb = br.bounds;
                CreateStaticBoxCollider(
                    envRoot.transform,
                    "Map3_BarrelCol_" + i,
                    new Vector3(bb.center.x, Map3FloorY + 0.095f, bb.center.z),
                    new Vector3(Mathf.Max(0.115f, bb.size.x - 0.006f), 0.195f, Mathf.Max(0.115f, bb.size.z - 0.006f))
                );
            }
        }

        // 2B. Bàn Máy Thí Nghiệm Giữa Phòng (maythinghiem - Hình 5):
        //     Chỉ bọc đúng 3 tủ chân bàn thực tế X[-12.98..-12.18], Z[2.66..2.88] (loại bỏ hoàn toàn 0.84m đỉnh rác phía trước bàn!)
        CreateStaticBoxCollider(
            envRoot.transform,
            "Map3_PropCol_MayThiNghiem",
            new Vector3(-12.585f, Map3FloorY + 0.115f, 2.77f),
            new Vector3(0.80f, 0.23f, 0.22f)
        );

        // 2C. Bệ Tròn & Ống Trụ Xanh Lá Giữa Phòng (deongnghiem + ongthinghiem - Hình 7):
        //     Lấy trực tiếp tọa độ Renderer.bounds thật trong Unity của deongnghiem và dựng Lăng Trụ Tròn 16 Cạnh Đáy Phẳng
        //     (4 BoxCollider xoay 0°, 45°, 90°, 135° từ Y=0.00f đến Y=0.45f) để nhân vật tí hon 6.8cm và quái vật TUYỆT ĐỐI không thể đi xuyên vào bệ tròn!
        Transform deongRoot = FindDeep(roots, "deongnghiem");
        if (deongRoot != null && TryGetCombinedBounds(deongRoot.gameObject, out Bounds deongBounds))
        {
            float cylRadius = Mathf.Max(deongBounds.extents.x, deongBounds.extents.z);
            BuildFlatBottomCylinderCollider(
                envRoot.transform,
                "Map3_PropCol_DeOngNghiem_Prism",
                new Vector3(deongBounds.center.x, Map3FloorY + 0.21f, deongBounds.center.z),
                cylRadius,
                0.42f
            );
        }
        Transform ongRoot = FindDeep(roots, "ongthinghiem");
        if (ongRoot != null && TryGetCombinedBounds(ongRoot.gameObject, out Bounds ongBounds))
        {
            float glassRadius = Mathf.Max(ongBounds.extents.x, ongBounds.extents.z);
            BuildFlatBottomCylinderCollider(
                envRoot.transform,
                "Map3_PropCol_OngThiNghiem_Prism",
                new Vector3(ongBounds.center.x, Map3FloorY + 0.22f, ongBounds.center.z),
                glassRadius,
                0.44f
            );
        }

        // 2D. Máy Chủ & Bàn Điều Khiển (maychu), Hai Tủ Máy Đo (maydo1, maydo2) và Trụ Báo Đỏ (cotbaodo):
        //     Lấy trực tiếp từ TryGetCombinedBounds thực tế trong Unity sau khi đã căn chỉnh vị trí để collider khớp 100% với hình ảnh 3D!
        string[] exactBoxPropNames = { "maychu", "maydo1", "maydo2", "cotbaodo" };
        for (int p = 0; p < exactBoxPropNames.Length; p++)
        {
            Transform propTr = FindDeep(roots, exactBoxPropNames[p]);
            if (propTr != null && TryGetCombinedBounds(propTr.gameObject, out Bounds pb))
            {
                float colH = Mathf.Max(0.24f, pb.max.y - Map3FloorY);
                CreateStaticBoxCollider(
                    envRoot.transform,
                    "Map3_PropCol_" + exactBoxPropNames[p],
                    new Vector3(pb.center.x, Map3FloorY + colH * 0.5f, pb.center.z),
                    new Vector3(Mathf.Max(0.08f, pb.size.x), colH, Mathf.Max(0.08f, pb.size.z))
                );
            }
        }

        // 2E. Gắn 1 collider chuẩn đúng kích thước thật của cánh cửa 'cong'
        Transform congDoor = FindDeep(roots, "cong");
        if (congDoor != null)
        {
            GameObject doorColGo = new GameObject("Map3_CongDoor_Collider");
            doorColGo.transform.SetParent(congDoor, true);
            doorColGo.transform.position = new Vector3(-12.50f, Map3FloorY + 0.12f, 1.92f);
            doorColGo.transform.rotation = Quaternion.identity;
            BoxCollider doorBc = doorColGo.AddComponent<BoxCollider>();
            doorBc.size = new Vector3(0.50f, 0.24f, 0.18f);
            doorBc.isTrigger = false;
        }

        // 3. Mặt sàn vật lý toàn phòng kho (phẳng tuyệt đối tại Y = 0.000f)
        CreateStaticBoxCollider(envRoot.transform, "Map3_SolidFloor", new Vector3(-12.6f, Map3FloorY - 0.025f, 3.60f), new Vector3(8.5f, 0.05f, 5.5f));

        // 4. Cơ chế Tự Chế Tạo Thang Leo -> Hướng Dẫn Tới Vị Trí Chỉ Định Đặt Thang -> Dựng Thang Sát Mặt Đất & Sát Vật Thể
        // Ẩn hoàn toàn chiếc thang cũ ở đầu Tây bàn thí nghiệm (Hình 2) theo đúng yêu cầu
        Transform sceneLadder = FindDeep(roots, "thang");
        if (sceneLadder != null)
        {
            sceneLadder.gameObject.SetActive(false);
        }

        // Kệ 1 (Nhóm 1): Đặt thang ở mặt ĐÔNG (+X, phía hướng về Camera: X=-14.35f, Z=2.18f) của Cụm Thùng Hóa Chất Trái
        CreateMap3ClimbableShelf(
            envRoot.transform,
            "ShelfPlatform_1_LeftChemicalRack",
            platformCenter: new Vector3(-14.73f, 0.198f, 2.18f),
            platformSize: new Vector3(0.66f, 0.016f, 0.30f),
            ladderPos: new Vector3(-14.35f, Map3FloorY, 2.18f),
            landingPos: new Vector3(-14.54f, 0.206f, 2.18f),
            topY: 0.206f,
            buildVisualLadder: true,
            placementGroupId: 1,
            spotTitle: "Kệ Hóa Chất Trái (#1)"
        );

        // Kệ 2 (Nhóm 2): Đặt lại vị trí thang ở mặt trước Bàn Máy Thí Nghiệm ngay tại chỗ nhân vật đứng ở Hình 1 (X=-12.56f, Z=2.61f)
        // và xóa hoàn toàn vị trí đặt thang ở góc trái Hình 2 (-13.03f, 2.77f)!
        CreateMap3ClimbableShelf(
            envRoot.transform,
            "ShelfPlatform_2_CenterLabTable",
            platformCenter: new Vector3(-12.56f, 0.228f, 2.70f),
            platformSize: new Vector3(0.74f, 0.018f, 0.20f),
            ladderPos: new Vector3(-12.56f, Map3FloorY, 2.60f),
            landingPos: new Vector3(-12.56f, 0.237f, 2.67f),
            topY: 0.237f,
            buildVisualLadder: true,
            placementGroupId: 2,
            spotTitle: "Bàn Máy Thí Nghiệm (#2)"
        );

        // Kệ 3 (Nhóm 3): Đặt vừa khít đỉnh Máy Chủ Khu Đông (maychu), chân thang tại Z=4.70f sát mép trước máy chủ Z=4.74f
        CreateMap3ClimbableShelf(
            envRoot.transform,
            "ShelfPlatform_3_EastServerRack",
            platformCenter: new Vector3(-11.50f, 0.242f, 4.83f),
            platformSize: new Vector3(0.52f, 0.018f, 0.18f),
            ladderPos: new Vector3(-11.50f, Map3FloorY, 4.70f),
            landingPos: new Vector3(-11.50f, 0.251f, 4.82f),
            topY: 0.251f,
            buildVisualLadder: true,
            placementGroupId: 3,
            spotTitle: "Kệ Máy Chủ Đông (#3)"
        );
    }

    /// <summary>
    /// Tạo Lăng Trụ Tròn 16 Cạnh Đáy Phẳng (4 BoxCollider xoay 0°, 45°, 90°, 135°)
    /// giúp chặn 100% nhân vật tí hon (cao 6.8cm) và quái vật ở sát mặt đất mà không bị lọt qua vát cầu như CapsuleCollider (Hình 7)
    /// </summary>
    private static void BuildFlatBottomCylinderCollider(Transform parent, string baseName, Vector3 center, float radius, float height)
    {
        float boxFullLen = radius * 1.96f;
        float boxChordWidth = radius * 0.82f;
        float[] angles = { 0f, 45f, 90f, 135f };
        for (int i = 0; i < angles.Length; i++)
        {
            GameObject go = new GameObject($"{baseName}_{i}");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, angles[i], 0f);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(boxChordWidth, height, boxFullLen);
            bc.isTrigger = false;
        }
    }

    private static void CreateStaticBoxCollider(Transform parent, string name, Vector3 worldCenter, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldCenter;
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = size;
        bc.isTrigger = false;
    }

    private static GameObject BuildPlacementBeaconVisual(Transform parent, float topY)
    {
        GameObject root = new GameObject("PlacementBeaconRoot");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;

        Material ringMat = MakeLitMaterial(new Color(0.20f, 0.96f, 0.62f, 1f), 0.3f, 0.8f, new Color(0.20f, 0.95f, 0.60f) * 2.2f);
        Material pillarMat = MakeLitMaterial(new Color(1.0f, 0.88f, 0.28f, 1f), 0.4f, 0.8f, new Color(1.0f, 0.82f, 0.25f) * 2.0f);

        // Đế tròn phát sáng dưới chân kệ chỉ định vị trí đặt thang
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = "PlacementPad";
        pad.transform.SetParent(root.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.005f, 0f);
        pad.transform.localScale = new Vector3(0.18f, 0.003f, 0.18f);
        Collider padCol = pad.GetComponent<Collider>();
        if (padCol != null) { padCol.enabled = false; Destroy(padCol); }
        Renderer padRen = pad.GetComponent<Renderer>();
        if (padRen != null)
        {
            padRen.sharedMaterial = ringMat;
            padRen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // 2 thanh hologram dựng đứng mô phỏng khung vị trí dựng thang
        for (int s = -1; s <= 1; s += 2)
        {
            GameObject rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = "HologramRail_" + s;
            rail.transform.SetParent(root.transform, false);
            rail.transform.localPosition = new Vector3(s * 0.045f, topY * 0.45f, 0f);
            rail.transform.localScale = new Vector3(0.010f, topY * 0.90f, 0.010f);
            Collider railCol = rail.GetComponent<Collider>();
            if (railCol != null) { railCol.enabled = false; Destroy(railCol); }
            Renderer railRen = rail.GetComponent<Renderer>();
            if (railRen != null)
            {
                railRen.sharedMaterial = pillarMat;
                railRen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        return root;
    }

    private static LadderClimbable CreateExtraLadderZone(
        Transform parent,
        string name,
        Vector3 ladderPos,
        Vector3 landingPos,
        float topY,
        float radius,
        bool buildVisualLadder,
        int placementGroupId = 0,
        bool isPrimarySpot = true,
        string spotTitle = "Kệ Cao")
    {
        GameObject ladderGo = new GameObject(name);
        ladderGo.transform.SetParent(parent, false);
        ladderGo.transform.position = ladderPos;

        LadderClimbable climb = ladderGo.AddComponent<LadderClimbable>();
        climb.ladderHeight = topY - Map3FloorY;
        climb.climbRadius = radius;
        climb.bottomY = Map3FloorY;
        climb.topY = topY;
        climb.hasPlatformLanding = true;
        climb.platformLandingPos = landingPos;
        climb.requiresPlacement = true;
        climb.isPlacedAndErected = false;
        climb.placementGroupId = placementGroupId;
        climb.isPrimaryPlacementSpot = isPrimarySpot;
        climb.placementSpotTitle = spotTitle;
        climb.placementInteractRadius = 0.26f;

        if (buildVisualLadder)
        {
            Vector3 faceDir = new Vector3(landingPos.x - ladderPos.x, 0f, landingPos.z - ladderPos.z);
            if (faceDir.sqrMagnitude < 0.0001f) faceDir = Vector3.forward;
            faceDir.Normalize();

            GameObject model = BuildGroundedTwoRailLadderModel(ladderGo.transform, topY - Map3FloorY, faceDir);
            model.SetActive(false);
            climb.linkedVisualsToActivate.Add(model);
        }

        if (isPrimarySpot)
        {
            climb.placementBeaconVisual = BuildPlacementBeaconVisual(ladderGo.transform, topY);
        }

        return climb;
    }

    /// <summary>
    /// Dựng mô hình Thang Leo 2 thanh dọc + các bậc thang ngang có chân chạm khít mặt đất (localY = 0.000f)
    /// và đỉnh thang nghiêng tựa sát vào mép kệ / máy chủ (Hình 4)
    /// </summary>
    private static GameObject BuildGroundedTwoRailLadderModel(Transform parent, float height, Vector3 faceToShelfDir)
    {
        GameObject root = new GameObject("ShelfLadderModel");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.rotation = Quaternion.LookRotation(faceToShelfDir, Vector3.up);

        // Nghiêng nhẹ thân thang 8 độ tựa vào mép kệ, chân thang luôn đặt khít tại mặt sàn Y = 0.000f
        GameObject tiltPivot = new GameObject("LadderTiltPivot");
        tiltPivot.transform.SetParent(root.transform, false);
        tiltPivot.transform.localPosition = Vector3.zero;
        tiltPivot.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);

        Material railMat = MakeLitMaterial(new Color(0.68f, 0.50f, 0.28f, 1f), 0.35f, 0.4f, Color.black);
        Material rungMat = MakeLitMaterial(new Color(0.80f, 0.64f, 0.36f, 1f), 0.30f, 0.4f, Color.black);

        float ladderW = 0.078f;
        float railH = height + 0.015f;
        float halfW = ladderW * 0.5f;

        for (int s = -1; s <= 1; s += 2)
        {
            GameObject rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = "LadderRail_" + s;
            rail.transform.SetParent(tiltPivot.transform, false);
            rail.transform.localPosition = new Vector3(s * halfW, railH * 0.5f, 0f);
            rail.transform.localScale = new Vector3(0.012f, railH, 0.014f);
            Collider c = rail.GetComponent<Collider>();
            if (c != null) { c.enabled = false; Destroy(c); }
            Renderer r = rail.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = railMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        int rungCount = Mathf.Clamp(Mathf.RoundToInt(height / 0.038f), 4, 7);
        for (int i = 0; i < rungCount; i++)
        {
            float t = (i + 0.65f) / (rungCount + 0.3f);
            float ry = height * t;
            GameObject rung = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rung.name = "LadderRung_" + i;
            rung.transform.SetParent(tiltPivot.transform, false);
            rung.transform.localPosition = new Vector3(0f, ry, 0f);
            rung.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rung.transform.localScale = new Vector3(0.010f, halfW + 0.004f, 0.010f);
            Collider c = rung.GetComponent<Collider>();
            if (c != null) { c.enabled = false; Destroy(c); }
            Renderer r = rung.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = rungMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        return root;
    }

    private static LadderClimbable CreateMap3ClimbableShelf(
        Transform parent,
        string name,
        Vector3 platformCenter,
        Vector3 platformSize,
        Vector3 ladderPos,
        Vector3 landingPos,
        float topY,
        bool buildVisualLadder,
        int placementGroupId = 0,
        string spotTitle = "Kệ Cao")
    {
        GameObject plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plat.name = name;
        plat.transform.SetParent(parent, false);
        plat.transform.position = platformCenter;
        plat.transform.localScale = platformSize;
        Renderer platRen = plat.GetComponent<Renderer>();
        if (platRen != null)
        {
            platRen.sharedMaterial = MakeLitMaterial(new Color(0.18f, 0.24f, 0.30f, 1f), 0.7f, 0.5f, new Color(0.05f, 0.18f, 0.25f));
            platRen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        return CreateExtraLadderZone(parent, name + "_Ladder", ladderPos, landingPos, topY, 0.35f, buildVisualLadder, placementGroupId, true, spotTitle);
    }

    private static void SetupMap3Lighting()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.34f, 0.38f, 0.44f, 1f);

        GameObject lightRoot = new GameObject("Map3_LabLights");
        Vector3[] lightPositions = new Vector3[]
        {
            new Vector3(-13.8f, 0.52f, 3.55f),
            new Vector3(-12.3f, 0.52f, 3.55f),
            new Vector3(-10.8f, 0.52f, 3.85f)
        };
        Color[] lightColors = new Color[]
        {
            new Color(0.75f, 0.90f, 1.0f),
            new Color(1.0f, 0.92f, 0.80f),
            new Color(0.65f, 0.92f, 0.88f)
        };

        for (int i = 0; i < lightPositions.Length; i++)
        {
            GameObject lGo = new GameObject("Map3_PointLight_" + i);
            lGo.transform.SetParent(lightRoot.transform, false);
            lGo.transform.position = lightPositions[i];
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lightColors[i];
            l.intensity = 1.45f;
            l.range = 3.2f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForceVertex;
        }
    }

    private static void SpawnMap3AmbushEnemies()
    {
        // Đặt 4 côn trùng phục kích ở các khoảng sàn thông thoáng bên ngoài bệ ống nghiệm (deongnghiem)
        // 1. 2 Kiến Đột Biến (Ant x2 - Rơi long_bone)
        GameObject ant1 = SpawnMap2Enemy(
            prefabResourceName: "Room2_MutantBlueAnt",
            goName: "Enemy_Map3_Ant_1",
            displayName: "Kiến Phục Kích Kho #1",
            species: EnemyAI.EnemySpecies.Ant,
            position: new Vector3(-13.85f, Map3FloorY, 3.65f),
            scale: new Vector3(0.018f, 0.018f, 0.018f),
            hp: 40f,
            damage: 11f,
            moveSpd: 0.23f,
            territoryRad: 0.42f,
            fallbackColor: new Color(0.18f, 0.55f, 0.85f)
        );

        GameObject ant2 = SpawnMap2Enemy(
            prefabResourceName: "Room2_MutantBlueAnt",
            goName: "Enemy_Map3_Ant_2",
            displayName: "Kiến Phục Kích Kho #2",
            species: EnemyAI.EnemySpecies.Ant,
            position: new Vector3(-11.45f, Map3FloorY, 4.15f),
            scale: new Vector3(0.018f, 0.018f, 0.018f),
            hp: 40f,
            damage: 11f,
            moveSpd: 0.23f,
            territoryRad: 0.36f,
            fallbackColor: new Color(0.18f, 0.55f, 0.85f)
        );

        // 2. 2 Bọ Cánh Cứng (Beetle x2 - Rơi spider_silk)
        GameObject beetle1 = SpawnMap2Enemy(
            prefabResourceName: "Room2_RhinoBeetle",
            goName: "Enemy_Map3_Beetle_1",
            displayName: "Bọ Cánh Cứng Kho #1",
            species: EnemyAI.EnemySpecies.Beetle,
            position: new Vector3(-13.65f, Map3FloorY, 2.32f),
            scale: new Vector3(0.019f, 0.019f, 0.019f),
            hp: 45f,
            damage: 12f,
            moveSpd: 0.21f,
            territoryRad: 0.38f,
            fallbackColor: new Color(0.38f, 0.22f, 0.14f)
        );

        GameObject beetle2 = SpawnMap2Enemy(
            prefabResourceName: "Room2_RhinoBeetle",
            goName: "Enemy_Map3_Beetle_2",
            displayName: "Bọ Cánh Cứng Kho #2",
            species: EnemyAI.EnemySpecies.Beetle,
            position: new Vector3(-11.40f, Map3FloorY, 3.15f),
            scale: new Vector3(0.020f, 0.020f, 0.020f),
            hp: 48f,
            damage: 13f,
            moveSpd: 0.21f,
            territoryRad: 0.36f,
            fallbackColor: new Color(0.38f, 0.22f, 0.14f)
        );

        if (Map3QuestManager.Instance != null)
        {
            if (ant1 != null) Map3QuestManager.Instance.RegisterAmbushEnemy(ant1.GetComponent<EnemyAI>());
            if (ant2 != null) Map3QuestManager.Instance.RegisterAmbushEnemy(ant2.GetComponent<EnemyAI>());
            if (beetle1 != null) Map3QuestManager.Instance.RegisterAmbushEnemy(beetle1.GetComponent<EnemyAI>());
            if (beetle2 != null) Map3QuestManager.Instance.RegisterAmbushEnemy(beetle2.GetComponent<EnemyAI>());
        }
    }

    private static void SpawnMap3ItemsAndClues()
    {
        float y = Map3FloorY + 0.012f;

        // Nguyên liệu chế tạo Thang Leo (7 stick) & Balo 24 Ô (rope + cloth + wood) cho Nhiệm vụ 2 (MS_ROOM3_CRAFT_GEAR)
        ItemPickup.CreateWorldDropById("stick", new Vector3(-13.90f, y, 3.20f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-13.75f, y, 3.85f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-13.25f, y, 4.25f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-13.80f, y, 2.55f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-12.40f, y, 4.15f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-11.45f, y, 2.25f));
        ItemPickup.CreateWorldDropById("stick", new Vector3(-11.40f, y, 4.20f));

        ItemPickup.CreateWorldDropById("rope", new Vector3(-13.60f, y, 2.55f));
        ItemPickup.CreateWorldDropById("cloth", new Vector3(-12.95f, y, 4.55f));
        ItemPickup.CreateWorldDropById("wood", new Vector3(-12.05f, y, 2.20f));
        ItemPickup.CreateWorldDropById("rope", new Vector3(-11.35f, y, 2.95f));

        // 2 Ống Tiêm Hồi Máu hỗ trợ chiến đấu
        ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.Health, new Vector3(-13.50f, y, 3.55f));
        ItemPickup.CreateWorldDropItem(ItemPickup.ItemType.Health, new Vector3(-11.35f, y, 3.55f));

        // 3 Mảnh Ghi Chú Mật Mã (keycard_clue x3 - Nhiệm vụ 3: MS_ROOM3_FIND_CLUES) đặt khớp chính xác trên mặt 3 tầng kệ cao
        NoteClueItem.CreateClueInWorld(
            index: 1,
            pos: new Vector3(-14.70f, 0.212f, 2.18f),
            title: "MẢNH GHI CHÚ MẬT MÃ #1",
            mask: "7 4 _ _",
            body: "Nhật ký Trưởng Phòng Kho Lưu Trữ - Dr. Minh:\n\"Tôi đã đổi hai chữ số đầu tiên của mã khóa Cửa Khu Sinh Học (Map 4) thành [ 7 ] [ 4 ].\nHai chữ số còn lại tôi cất trên Bàn Máy Thí Nghiệm Giữa Phòng và Đỉnh Kệ Máy Chủ Khu Đông.\"",
            location: "Kệ Hóa Chất Trái"
        );

        NoteClueItem.CreateClueInWorld(
            index: 2,
            pos: new Vector3(-12.56f, 0.245f, 2.68f),
            title: "MẢNH GHI CHÚ MẬT MÃ #2",
            mask: "_ _ 9 _",
            body: "Báo cáo Cảnh Báo Sinh Học:\n\"Mẫu côn trùng trong Phòng Hóa Chất đã đột biến kích thước. Chữ số thứ 3 của mã khóa Cửa An Ninh là [ 9 ].\nHãy kiểm tra mảnh giấy cuối cùng trên kệ máy chủ phía Đông trước khi rời khỏi đây!\"",
            location: "Bàn Máy Thí Nghiệm"
        );

        NoteClueItem.CreateClueInWorld(
            index: 3,
            pos: new Vector3(-11.50f, 0.258f, 4.83f),
            title: "MẢNH GHI CHÚ MẬT MÃ #3",
            mask: "_ _ _ 2",
            body: "Ghi chú Khẩn Cấp:\n\"Chữ số thứ 4 cuối cùng của bảng khóa điện tử là [ 2 ].\nTổng hợp cả 3 mảnh ghi chú (#1: 74__, #2: __9_, #3: ___2) -> Mật mã mở cửa sang Map 4 là: 7492.\"",
            location: "Đỉnh Kệ Máy Chủ"
        );
    }

    // =========================================================================================
    // 4. HIỂN THỊ CỔNG DỊCH CHUYỂN 3D (ÁP SÁT TƯỜNG) & TỐI ƯU HÓA HIỆU NĂNG CHỐNG LAG
    // =========================================================================================
    public void BuildPortalVisuals(Color glowColor, bool facePositiveZ = false, float customYawDegrees = float.NaN)
    {
        transform.position = portalWorldPos;

        portalVisualRoot = new GameObject("PortalVisualRoot").transform;
        portalVisualRoot.SetParent(transform, false);
        portalVisualRoot.localPosition = Vector3.zero;
        // Map 1: Tường ở +Z nên cửa quay mặt về -Z (0 độ). Map 2: Tường ở -Z nên cửa quay mặt về +Z (180 độ). Map 3: Tường ở -X nên mặt hướng +X (-90 độ).
        float yaw = float.IsNaN(customYawDegrees) ? (facePositiveZ ? 180f : 0f) : customYawDegrees;
        portalVisualRoot.localRotation = Quaternion.Euler(0f, yaw, 0f);

        Material frameMat = MakeLitMaterial(new Color(0.22f, 0.26f, 0.30f, 1f), 0.85f, 0.55f, Color.black);
        Material darkCavityMat = MakeLitMaterial(new Color(0.03f, 0.04f, 0.05f, 1f), 0.1f, 0.1f, Color.black);
        Material glowMat = MakeLitMaterial(glowColor, 0.2f, 0.7f, glowColor * 2.2f);

        // 1. Ống lồng âm tường (VentWallSleeve) ăn sâu 4.5cm vào trong tường để cửa luôn gắn khít 100% sát mặt tường
        BuildBox("VentWallSleeve", portalVisualRoot,
            new Vector3(0f, 0.068f, 0.022f),
            new Vector3(0.185f, 0.145f, 0.046f),
            frameMat, true, false, false).transform.localPosition = new Vector3(0f, 0.068f, 0.022f);

        // 2. Viền kim loại mặt ngoài mỏng áp sát mặt tường
        BuildBox("VentOuterFrame", portalVisualRoot,
            new Vector3(0f, 0.068f, 0f),
            new Vector3(0.195f, 0.152f, 0.008f),
            frameMat, true, false, false).transform.localPosition = new Vector3(0f, 0.068f, 0f);

        // 3. Hốc tối lòng ống thông gió
        BuildBox("VentDarkCavity", portalVisualRoot,
            new Vector3(0f, 0.068f, -0.003f),
            new Vector3(0.165f, 0.125f, 0.005f),
            darkCavityMat, true, false, false).transform.localPosition = new Vector3(0f, 0.068f, -0.003f);

        // 4. Các thanh nan cửa thông gió ngang (Louvers)
        float[] louverY = { 0.032f, 0.068f, 0.104f };
        for (int i = 0; i < louverY.Length; i++)
        {
            GameObject louver = BuildBox("VentLouver_" + i, portalVisualRoot,
                Vector3.zero,
                new Vector3(0.158f, 0.007f, 0.008f),
                frameMat, true, false, false);
            louver.transform.localPosition = new Vector3(0f, louverY[i], -0.005f);
            louver.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
        }

        // 5. Vòng năng lượng dịch chuyển xoay tròn sát mặt cửa thông gió (đã tắt hiệu ứng phát sáng theo yêu cầu)
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "PortalEnergyRing";
        ring.transform.SetParent(portalVisualRoot, false);
        ring.transform.localPosition = new Vector3(0f, 0.068f, -0.006f);
        ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ring.transform.localScale = new Vector3(0.115f, 0.004f, 0.115f);
        Collider ringCol = ring.GetComponent<Collider>();
        if (ringCol != null) { ringCol.enabled = false; Destroy(ringCol); }
        Renderer ringRen = ring.GetComponent<Renderer>();
        ringRen.sharedMaterial = glowMat;
        ringRen.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ringRen.receiveShadows = false;
        ringRen.enabled = false;
        ring.SetActive(false);
        portalRingTransform = ring.transform;

        // 6. Đèn phát sáng nhẹ tại cửa thông gió (đã tắt hiệu ứng ánh sáng ở cổng ống thông gió)
        GameObject lightGo = new GameObject("PortalPointLight");
        lightGo.transform.SetParent(portalVisualRoot, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.075f, -0.035f);
        Light ptLight = lightGo.AddComponent<Light>();
        ptLight.type = LightType.Point;
        ptLight.color = glowColor;
        ptLight.intensity = 0f;
        ptLight.range = 0.45f;
        ptLight.shadows = LightShadows.None;
        ptLight.enabled = false;
        lightGo.SetActive(false);
    }

    /// <summary>
    /// Tối ưu hóa toàn diện hiệu năng Rendering & Physics cho cả Map 1 (SampleScene) và Map 2 (room2):
    /// - Tắt đổ bóng thời gian thực (ShadowCaster) trên các mô hình phòng .glb 500.000+ đa giác (giảm >70% số tam giác vẽ mỗi frame).
    /// - Tại Map 1: Ẩn trần nhà (trannha ở Y=0.445 nằm cao hơn Camera 2.5D ở Y=0.128, không bao giờ nhìn thấy nhưng tốn hàng triệu đa giác)
    ///   và ẩn các tấm sàn trùng lặp nằm ngoài tầm nhìn phía sau Camera.
    /// - Thay thế mesh 120MB của vật phẩm rơi sẵn trong Scene bằng mô hình 3D nhẹ (<200 đa giác).
    /// </summary>
    private static void OptimizeScenePerformance(Scene scene)
    {
        Application.targetFrameRate = 120;
        QualitySettings.vSyncCount = 0;
        QualitySettings.shadows = ShadowQuality.Disable;
        QualitySettings.antiAliasing = 0;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;

            // Tắt Global Volume (Post-Processing nặng trên GPU tích hợp)
            if (root.name == "Global Volume")
            {
                root.SetActive(false);
                continue;
            }

            // Loại bỏ các object Item_ thừa không gắn script ItemPickup (tránh hiện mô hình mạng nhện/vật phẩm tĩnh không thể nhặt)
            if (root.name.StartsWith("Item_") && root.GetComponent<ItemPickup>() == null)
            {
                root.SetActive(false);
                Destroy(root);
                continue;
            }

            // Tắt bóng đổ thời gian thực và ép Vertex light trên toàn bộ đèn phụ để chống tụt FPS trên scene nhiều đa giác
            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int l = 0; l < lights.Length; l++)
            {
                lights[l].shadows = LightShadows.None;
                if ((scene.name == "rom3" || scene.name == "ROM3") && lights[l].type != LightType.Directional)
                {
                    lights[l].renderMode = LightRenderMode.ForceVertex;
                }
            }

            if (scene.name == "SampleScene" && root.name == "room")
            {
                // 1. Ẩn trần nhà (trannha ở Y=0.445 nằm phía trên Camera Y=0.128, không bao giờ lọt vào khung hình)
                Transform trannha = root.transform.Find("trannha");
                if (trannha != null)
                {
                    trannha.gameObject.SetActive(false);
                }

                // 2. Ẩn các mảnh sàn trùng lặp nằm phía sau lưng Camera (localPosition.x > 2.0f)
                Transform sannha = root.transform.Find("sannha");
                if (sannha != null)
                {
                    for (int c = 0; c < sannha.childCount; c++)
                    {
                        Transform tile = sannha.GetChild(c);
                        if (tile.localPosition.x > 2.0f)
                        {
                            tile.gameObject.SetActive(false);
                        }
                    }
                }
            }

            // 3. Tắt ShadowCasting / ReceiveShadows và Probe trên toàn bộ Renderer tĩnh để tăng FPS tối đa
            // (Không gán đè sharedMaterial.enableInstancing ở Runtime để tránh làm dirty sub-asset .glb gây RefreshV2 crash trong Play Mode)
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer ren = renderers[r];
                if (ren == null) continue;
                ren.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ren.receiveShadows = false;
                ren.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                ren.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
        }
    }

    void Update()
    {
        if (portalRingTransform != null)
        {
            portalRingTransform.Rotate(0f, 95f * Time.deltaTime, 0f, Space.Self);
        }

        if (isTransitioning || Time.time - lastTransitionTime < 1.5f) return;

        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        // Tự động ẩn các tấm tường rìa phía Đông (hướng màn hình) khi nhân vật tiến lại gần để không bao giờ che khuất tầm nhìn Camera (Hình 2)
        if (s_map3EastForegroundWallRenderers.Count > 0)
        {
            bool shouldHideEastForegroundWall = pc.transform.position.x > -10.95f;
            for (int i = 0; i < s_map3EastForegroundWallRenderers.Count; i++)
            {
                Renderer wr = s_map3EastForegroundWallRenderers[i];
                if (wr != null && wr.enabled == shouldHideEastForegroundWall)
                {
                    wr.enabled = !shouldHideEastForegroundWall;
                }
            }
        }

        // Tự động ẩn tạm thời bất kỳ thùng hóa chất / tủ máy đo nào nếu ống kính Camera đang bị vật thể đó chắn trực tiếp trước mặt nhân vật (Hình 1 & Hình 5)
        if (s_map3OccludingPropRenderers.Count > 0)
        {
            if (cachedMainCam == null) cachedMainCam = Camera.main;
            if (cachedMainCam != null)
            {
                Vector3 camPos = cachedMainCam.transform.position;
                Vector3 playerTarget = pc.transform.position + Vector3.up * 0.045f;
                for (int i = 0; i < s_map3OccludingPropRenderers.Count; i++)
                {
                    Renderer pr = s_map3OccludingPropRenderers[i];
                    if (pr == null) continue;
                    Bounds b = pr.bounds;
                    // Vật thể nằm chắn giữa Camera (phía +X) và nhân vật (phía -X) trong cùng dải Z
                    bool blockingLineOfSight =
                        b.max.x > playerTarget.x + 0.02f &&
                        b.min.x < camPos.x + 0.05f &&
                        playerTarget.z >= b.min.z - 0.14f &&
                        playerTarget.z <= b.max.z + 0.14f &&
                        b.max.y > playerTarget.y + 0.02f;

                    if (pr.enabled == blockingLineOfSight)
                    {
                        pr.enabled = !blockingLineOfSight;
                    }
                }
            }
        }

        float dx = pc.transform.position.x - portalWorldPos.x;
        float dz = pc.transform.position.z - portalWorldPos.z;
        float dist = Mathf.Sqrt(dx * dx + dz * dz);

        if (Map1QuestManager.ActiveTutorialStepLock >= 0) return;

        // Chỉ chuyển Map khi người chơi chủ động bấm phím [G] (hoặc click nút trên bảng tương tác), không tự chuyển khi đi tới gần
        if (dist <= interactDistance && InputCompat.GetKeyDown(KeyCode.G))
        {
            TriggerSceneTransition(pc);
        }
    }

    public void TriggerSceneTransition(PlayerController pc)
    {
        if (isTransitioning) return;
        if (!cachedIsRoom2 && SceneManager.GetActiveScene().name == "SampleScene" && CanLeaveMap1Check != null && !CanLeaveMap1Check())
        {
            lastTransitionTime = Time.time;
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast("🔒 Cần hoàn thành các nhiệm vụ Map 1 (hạ Boss Bọ Cánh Cứng) trước khi sang Map 2!");
            return;
        }
        isTransitioning = true;
        lastTransitionTime = Time.time;

        if (pc != null)
        {
            // Giữ nguyên Nhân Vật, Máu, Túi Đồ và Vũ Khí Trang Bị xuyên qua các Scene
            DontDestroyOnLoad(pc.gameObject);
        }

        ProjectShrink.Campaign.Campaign7MapManager.LoadMapBySceneName(targetSceneName);
    }

    private static void FixEnemyUrpMaterials(GameObject root, Color fallbackColor)
    {
        if (root == null) return;
        EnemyAI ai = root.GetComponent<EnemyAI>();
        if (ai != null)
        {
            ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureEnemyColored(ai);
        }
        else
        {
            ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureGameObjectColored(root, fallbackColor, null, null, tintWhiteUntextured: true);
        }
    }

    void EnsureGuiStyles()
    {
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            titleStyle.normal.textColor = new Color(0.35f, 0.96f, 1.0f, 1f);
        }

        if (subStyle == null)
        {
            subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Normal,
                fontSize = 12
            };
            subStyle.normal.textColor = Color.white;
        }

        if (btnStyle == null)
        {
            btnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            btnStyle.normal.textColor = new Color(1f, 0.95f, 0.45f, 1f);
        }

        if (mapBannerStyle == null)
        {
            mapBannerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            mapBannerStyle.normal.textColor = new Color(0.75f, 0.95f, 1f, 0.92f);
        }
    }

    void OnGUI()
    {
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) return;
        if (NoteClueItem.IsPopupOpen) return;

        PlayerController pc = PlayerController.Instance;
        float dist = 999f;
        if (pc != null)
        {
            float dx = pc.transform.position.x - portalWorldPos.x;
            float dz = pc.transform.position.z - portalWorldPos.z;
            dist = Mathf.Sqrt(dx * dx + dz * dz);
        }

        // Khi nhân vật ở xa cổng (không có nút bấm tương tác), chỉ vẽ ở sự kiện Repaint để 0 tốn CPU
        if (dist > interactDistance && Event.current.type != EventType.Repaint) return;

        EnsureGuiStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prevMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        if (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen) return;
        if (ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen) return;
        if (ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen) return;
        if (ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen) return;

        // Hiển thị tên Map hiện tại ở giữa mép trên (tách biệt hoàn toàn khỏi nút [📋 Nhiệm Vụ Map 1 [O]] bên phải)
        if (Map2QuestManager.Instance == null && Map3QuestManager.Instance == null)
        {
            string mapLabel = cachedIsRoom2
                ? "📍 MAP 2: ĐƯỜNG ỐNG THÔNG GIÓ (ROOM 2)"
                : "📍 MAP 1: PHÒNG THÍ NGHIỆM (ROOM 1)";
            bool tutorialVisible = Map1QuestManager.ActiveTutorialStepLock >= 0;
            float bannerY = tutorialVisible ? 94f : 10f;
            float bannerW = 310f;
            float bannerX = Mathf.Max(326f, Mathf.Min(vW - 322f - bannerW, (vW - bannerW) * 0.5f));
            GUI.Label(new Rect(bannerX, bannerY, bannerW, 24f), mapLabel, mapBannerStyle);
        }

        if (cachedMainCam == null) cachedMainCam = Camera.main;

        if (pc != null && cachedMainCam != null)
        {
            // Nhãn 3D nổi phía trên Cổng Dịch Chuyển
            if (dist <= 1.25f)
            {
                Vector3 worldLabelPos = portalWorldPos + Vector3.up * 0.16f;
                Vector3 sp = cachedMainCam.WorldToScreenPoint(worldLabelPos);
                if (sp.z > 0f)
                {
                    float sx = (sp.x / uiScale) - 130f;
                    float sy = ((Screen.height - sp.y) / uiScale) - 18f;
                    GUI.color = new Color(0.04f, 0.08f, 0.14f, 0.88f);
                    GUI.DrawTexture(new Rect(sx, sy, 260f, 24f), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(sx, sy, 260f, 24f), portalTitle, titleStyle);
                }
            }

            // Bảng tương tác bấm [G] hoặc Click chuột khi đứng gần Cổng Dịch Chuyển
            if (dist <= interactDistance)
            {
                float boxW = 420f;
                float boxH = 68f;
                float boxX = (vW - boxW) * 0.5f;
                float boxY = vH - 148f;

                GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.94f);
                GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);
                GUI.color = new Color(0.20f, 0.88f, 1.0f, 0.95f);
                GUI.Box(new Rect(boxX, boxY, boxW, boxH), "");
                GUI.color = Color.white;

                GUI.Label(new Rect(boxX, boxY + 5f, boxW, 22f), portalTitle, titleStyle);
                if (GUI.Button(new Rect(boxX + 35f, boxY + 30f, boxW - 70f, 30f), "⚡ [Bấm Phím G] hoặc Click Để Dịch Chuyển Ngay", btnStyle))
                {
                    TriggerSceneTransition(pc);
                }
            }
        }

        GUI.matrix = prevMatrix;
    }
}
