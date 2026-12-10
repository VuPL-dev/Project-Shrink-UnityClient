using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Gameplay
{
    /// <summary>
    /// Hệ thống Checkpoint cho toàn bộ 7 Map:
    /// - Tự động bố trí 3 trụ Checkpoint phát sáng trên mỗi Map (Map 1–7).
    /// - Người chơi lại gần và nhấn [Phím E] (hoặc click nút) để lưu tọa độ hồi sinh gần nhất.
    /// - CHỈ lưu tọa độ + góc xoay hồi sinh; toàn bộ tiến độ nhiệm vụ, vật phẩm trong túi và Xu/Vàng
    ///   giữ nguyên trạng thái chơi thực tế tại thời điểm đó.
    /// - Khi nhân vật chết nhưng Độc < 100% (vẫn còn mạng), hồi sinh ngay tại Checkpoint gần nhất đã lưu.
    /// - Khi Game Over (Độc 100% / hết 3 mạng), xóa toàn bộ Checkpoint để chơi lại từ đầu (Map 1).
    /// </summary>
    public class CheckpointManager : MonoBehaviour
    {
        public struct CheckpointDefinition
        {
            public string id;
            public int mapIndex;
            public string label;
            public Vector3 position;

            public CheckpointDefinition(string id, int mapIndex, string label, float x, float y, float z)
            {
                this.id = id;
                this.mapIndex = mapIndex;
                this.label = label;
                this.position = new Vector3(x, y, z);
            }
        }

        // 14 trụ Checkpoint cố định (đúng 2 trụ / Map x 7 Map) tại các vị trí mặt sàn đi lại thuận tiện
        private static readonly CheckpointDefinition[] s_mapCheckpoints = new CheckpointDefinition[]
        {
            // Map 1: Phòng Mổ Phẫu Thuật (SampleScene)
            new CheckpointDefinition("M1_CP1", 1, "Trạm Đầu Phòng Mổ",         1.62f, 0.05f, -0.20f),
            new CheckpointDefinition("M1_CP2", 1, "Trạm Cổng Ống Thông Gió",   1.62f, 0.05f,  1.18f),

            // Map 2: Hệ Thống Ống Thông Gió (room2 / Room)
            new CheckpointDefinition("M2_CP1", 2, "Trạm Đầu Ống Thông Gió",    1.65f, 0.05f,  0.25f),
            new CheckpointDefinition("M2_CP2", 2, "Trạm Trước Quạt Hút",       1.65f, 0.05f,  1.48f),

            // Map 3: Kho Lưu Trữ Hóa Chất (ROM3 / rom3)
            new CheckpointDefinition("M3_CP1", 3, "Trạm Lối Vào Kho Hóa Chất", -14.32f, 0.00f, 3.18f),
            new CheckpointDefinition("M3_CP2", 3, "Trạm Cuối Dãy Kệ Sắt",      -13.38f, 0.00f, 2.52f),

            // Map 4: Khu Sinh Học & Tổ Nhện (Room4_Security)
            new CheckpointDefinition("M4_CP1", 4, "Trạm Cửa Tổ Nhện",          -0.46f, 0.05f, 0.08f),
            new CheckpointDefinition("M4_CP2", 4, "Trạm Khu Kén Sinh Học",      0.18f, 0.05f, 0.08f),

            // Map 5: Hành Lang An Ninh Laser (Map5)
            new CheckpointDefinition("M5_CP1", 5, "Trạm Đầu Hành Lang Laser",  -0.30f, 0.08f, 0.05f),
            new CheckpointDefinition("M5_CP2", 5, "Trạm Trước Điều Khiển",      0.28f, 0.08f, 0.05f),

            // Map 6: Phòng Nghiên Cứu Huyết Thanh (Map6)
            new CheckpointDefinition("M6_CP1", 6, "Trạm Lối Vào Phòng Lab",    -0.92f, 0.01f, -8.52f),
            new CheckpointDefinition("M6_CP2", 6, "Trạm Khu Máy Ly Tâm",       -0.91f, 0.01f, -8.18f),

            // Map 7: Phòng Lõi Trung Tâm (room7)
            new CheckpointDefinition("M7_CP1", 7, "Trạm Sảnh Vào Phòng Lõi",    2.65f, 0.04f, 0.55f),
            new CheckpointDefinition("M7_CP2", 7, "Trạm Khu Năng Lượng",        4.55f, 0.04f, 1.18f),
        };

        public static CheckpointManager Instance { get; private set; }

        // Trạng thái điểm Checkpoint đã lưu (chỉ lưu tọa độ + góc xoay hồi sinh)
        public static bool HasSavedCheckpoint { get; private set; } = false;
        public static string SavedSceneName { get; private set; } = "";
        public static string SavedCheckpointId { get; private set; } = "";
        public static string SavedCheckpointLabel { get; private set; } = "";
        public static Vector3 SavedPosition { get; private set; } = Vector3.zero;
        public static Quaternion SavedRotation { get; private set; } = Quaternion.identity;

        // Tọa độ xuất phát mặc định của Map hiện tại (dùng nếu người chơi chưa bấm E lưu Checkpoint nào trên Map đó)
        private static string s_sceneStartName = "";
        private static Vector3 s_sceneStartPos = Vector3.zero;
        private static Quaternion s_sceneStartRot = Quaternion.identity;
        private static bool s_hasSceneStart = false;

        private readonly List<CheckpointBeacon> activeBeacons = new List<CheckpointBeacon>();
        private string lastSpawnedSceneName = "";
        private bool pendingInitialPoseCapture = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            ClearAllCheckpoints();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapOnLoad()
        {
            EnsureInstance();
        }

        public static CheckpointManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            GameObject go = new GameObject("CheckpointManager_Global");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CheckpointManager>();
            return Instance;
        }

        public static void ClearAllCheckpoints()
        {
            HasSavedCheckpoint = false;
            SavedSceneName = "";
            SavedCheckpointId = "";
            SavedCheckpointLabel = "";
            SavedPosition = Vector3.zero;
            SavedRotation = Quaternion.identity;
            s_sceneStartName = "";
            s_hasSceneStart = false;

            if (Instance != null)
            {
                Instance.RefreshBeaconVisuals();
            }
        }

        public static int ResolveMapIndex(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return 0;
            if (string.Equals(sceneName, "login", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(sceneName, "SampleScene", StringComparison.OrdinalIgnoreCase) || string.Equals(sceneName, "Map1", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(sceneName, "room2", StringComparison.OrdinalIgnoreCase) || string.Equals(sceneName, "Room", StringComparison.OrdinalIgnoreCase) || sceneName.IndexOf("Map2", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (string.Equals(sceneName, "rom3", StringComparison.OrdinalIgnoreCase) || string.Equals(sceneName, "room3", StringComparison.OrdinalIgnoreCase) || sceneName.IndexOf("Map3", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (sceneName.IndexOf("Room4", StringComparison.OrdinalIgnoreCase) >= 0 || sceneName.IndexOf("Map4", StringComparison.OrdinalIgnoreCase) >= 0) return 4;
            if (sceneName.IndexOf("Map5", StringComparison.OrdinalIgnoreCase) >= 0 || sceneName.IndexOf("Room5", StringComparison.OrdinalIgnoreCase) >= 0) return 5;
            if (sceneName.IndexOf("Map6", StringComparison.OrdinalIgnoreCase) >= 0 || sceneName.IndexOf("Room6", StringComparison.OrdinalIgnoreCase) >= 0) return 6;
            if (sceneName.IndexOf("room7", StringComparison.OrdinalIgnoreCase) >= 0 || sceneName.IndexOf("Map7", StringComparison.OrdinalIgnoreCase) >= 0) return 7;
            return 0;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded;
                Instance = null;
            }
        }

        void Start()
        {
            HandleSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.IsValid()) return;
            string sName = scene.name;

            if (string.Equals(sName, "login", StringComparison.OrdinalIgnoreCase))
            {
                activeBeacons.Clear();
                lastSpawnedSceneName = sName;
                return;
            }

            s_sceneStartName = sName;
            s_hasSceneStart = false;
            pendingInitialPoseCapture = true;

            // Chỉ spawn 1 lần cho mỗi scene load
            lastSpawnedSceneName = sName;
            SpawnCheckpointsForScene(scene);
        }

        void Update()
        {
            if (pendingInitialPoseCapture && PlayerController.Instance != null)
            {
                s_sceneStartPos = PlayerController.Instance.transform.position;
                s_sceneStartRot = PlayerController.Instance.transform.rotation;
                s_hasSceneStart = true;
                pendingInitialPoseCapture = false;

                // Căn lại cao độ Y & tỷ lệ trụ Checkpoint theo PlayerController của Map hiện tại
                ResnapBeaconsToPlayerScale();
            }
        }

        private void SpawnCheckpointsForScene(Scene scene)
        {
            activeBeacons.Clear();
            int mapIdx = ResolveMapIndex(scene.name);
            if (mapIdx <= 0) return;

            GameObject container = GameObject.Find("MapCheckpoints_Container");
            if (container != null) Destroy(container);
            container = new GameObject("MapCheckpoints_Container");
            SceneManager.MoveGameObjectToScene(container, scene);

            for (int i = 0; i < s_mapCheckpoints.Length; i++)
            {
                CheckpointDefinition def = s_mapCheckpoints[i];
                if (def.mapIndex != mapIdx) continue;

                GameObject go = new GameObject($"Checkpoint_{def.id}");
                go.transform.SetParent(container.transform, false);
                go.transform.position = def.position;

                CheckpointBeacon beacon = go.AddComponent<CheckpointBeacon>();
                beacon.Initialize(def.id, def.label, scene.name);
                activeBeacons.Add(beacon);
            }

            ResnapBeaconsToPlayerScale();
            RefreshBeaconVisuals();
        }

        private void ResnapBeaconsToPlayerScale()
        {
            if (activeBeacons.Count == 0) return;
            PlayerController pc = PlayerController.Instance;
            float wScale = pc != null ? Mathf.Clamp(pc.worldScaleMultiplier, 0.85f, 3.0f) : 1f;
            float floorY = pc != null ? pc.groundY : 0f;

            for (int i = 0; i < activeBeacons.Count; i++)
            {
                if (activeBeacons[i] == null) continue;
                Vector3 p = activeBeacons[i].transform.position;
                if (pc != null)
                {
                    p.y = floorY;
                    if (pc.limitToRoom)
                    {
                        p.x = Mathf.Clamp(p.x, pc.minX + 0.05f, pc.maxX - 0.05f);
                        p.z = Mathf.Clamp(p.z, pc.minZ + 0.05f, pc.maxZ - 0.05f);
                    }
                    activeBeacons[i].transform.position = p;
                }
                activeBeacons[i].ApplyWorldScale(wScale);
            }
        }

        public static void SaveCheckpoint(string checkpointId, string label, Vector3 respawnPos, Quaternion respawnRot)
        {
            Scene active = SceneManager.GetActiveScene();
            HasSavedCheckpoint = true;
            SavedSceneName = active.IsValid() ? active.name : "";
            SavedCheckpointId = checkpointId ?? "";
            SavedCheckpointLabel = string.IsNullOrEmpty(label) ? "Trạm Checkpoint" : label;
            SavedPosition = respawnPos;
            SavedRotation = respawnRot;

            if (Instance != null)
            {
                Instance.RefreshBeaconVisuals();
            }

            GameAudioManager.PlayHeal();
            ItemPickup.ShowToast($"📍 Đã lưu Checkpoint: [{SavedCheckpointLabel}]! (Nhiệm vụ, Túi đồ & Xu/Vàng giữ nguyên)");
            Debug.Log($"📍 [CheckpointManager] Saved checkpoint '{SavedCheckpointId}' ({SavedCheckpointLabel}) @ {SavedPosition} in scene '{SavedSceneName}'.");
        }

        public static bool IsCheckpointActive(string checkpointId, string sceneName)
        {
            return HasSavedCheckpoint
                && string.Equals(SavedCheckpointId, checkpointId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(SavedSceneName, sceneName, StringComparison.OrdinalIgnoreCase);
        }

        public static string GetCurrentRespawnLabel()
        {
            Scene active = SceneManager.GetActiveScene();
            if (HasSavedCheckpoint && active.IsValid() && string.Equals(SavedSceneName, active.name, StringComparison.OrdinalIgnoreCase))
            {
                return SavedCheckpointLabel;
            }
            return "Điểm Xuất Phát Map Hiện Tại";
        }

        /// <summary>
        /// Trả về tọa độ hồi sinh gần nhất cho màn chơi hiện tại (chỉ phục vụ đặt lại vị trí nhân vật).
        /// </summary>
        public static bool TryGetRespawnPose(out Vector3 pos, out Quaternion rot, out string label)
        {
            Scene active = SceneManager.GetActiveScene();
            if (HasSavedCheckpoint && active.IsValid() && string.Equals(SavedSceneName, active.name, StringComparison.OrdinalIgnoreCase))
            {
                pos = SavedPosition;
                rot = SavedRotation;
                label = SavedCheckpointLabel;
                return true;
            }

            if (s_hasSceneStart && active.IsValid() && string.Equals(s_sceneStartName, active.name, StringComparison.OrdinalIgnoreCase))
            {
                pos = s_sceneStartPos;
                rot = s_sceneStartRot;
                label = "Điểm Xuất Phát Map Hiện Tại";
                return true;
            }

            if (PlayerController.Instance != null)
            {
                pos = PlayerController.Instance.transform.position;
                rot = PlayerController.Instance.transform.rotation;
                label = "Vị Trí Hiện Tại";
                return true;
            }

            pos = Vector3.zero;
            rot = Quaternion.identity;
            label = "Điểm Hồi Sinh";
            return false;
        }

        public static bool TeleportPlayerToCheckpoint(out string respawnLabel)
        {
            respawnLabel = GetCurrentRespawnLabel();
            PlayerController pc = PlayerController.Instance;
            if (pc == null) return false;
            if (!TryGetRespawnPose(out Vector3 pos, out Quaternion rot, out respawnLabel)) return false;

            // Giữ đúng mặt sàn groundY của PlayerController
            pos.y = pc.groundY;
            if (pc.limitToRoom)
            {
                pos.x = Mathf.Clamp(pos.x, pc.minX + 0.04f, pc.maxX - 0.04f);
                pos.z = Mathf.Clamp(pos.z, pc.minZ + 0.04f, pc.maxZ - 0.04f);
            }

            CharacterController cc = pc.GetComponent<CharacterController>();
            bool ccWasEnabled = cc != null && cc.enabled;
            if (ccWasEnabled) cc.enabled = false;

            pc.transform.position = pos;
            pc.transform.rotation = rot;
            pc.ForceIdleState();

            if (ccWasEnabled) cc.enabled = true;
            return true;
        }

        private void RefreshBeaconVisuals()
        {
            for (int i = 0; i < activeBeacons.Count; i++)
            {
                if (activeBeacons[i] != null)
                {
                    activeBeacons[i].RefreshVisualState();
                }
            }
        }
    }

    /// <summary>
    /// Trụ Checkpoint 3D phát sáng trong màn chơi:
    /// - Đứng gần hiện khung gợi ý bấm [Phím E] để lưu điểm hồi sinh.
    /// - Màu Xanh Lam khi chưa lưu -> chuyển Xanh Ngọc Lục Bảo khi đang là điểm hồi sinh gần nhất.
    /// </summary>
    public class CheckpointBeacon : MonoBehaviour
    {
        public static readonly List<CheckpointBeacon> ActiveBeacons = new List<CheckpointBeacon>();

        public string checkpointId;
        public string checkpointLabel;
        public string ownerSceneName;
        public KeyCode interactKey = KeyCode.E;
        [Tooltip("Khoảng cách tương tác sát trụ (đồng bộ với độ sát của NPC ~0.095f)")]
        public float baseInteractRange = 0.095f;

        private float currentWorldScale = 1f;
        private bool isPlayerInRange = false;
        private Transform visualRoot;
        private Transform haloRing;
        private Transform crystalCore;
        private Renderer[] accentRenderers;
        private Material unsavedMat;
        private Material savedMat;

        private static GUIStyle s_cpTitleStyle;

        void OnEnable()
        {
            if (!ActiveBeacons.Contains(this)) ActiveBeacons.Add(this);
        }

        void OnDisable()
        {
            ActiveBeacons.Remove(this);
        }

        public void Initialize(string id, string label, string sceneName)
        {
            checkpointId = id;
            checkpointLabel = label;
            ownerSceneName = sceneName;
            BuildVisual();
            RefreshVisualState();
        }

        public void ApplyWorldScale(float wScale)
        {
            currentWorldScale = Mathf.Clamp(wScale, 0.85f, 3.0f);
            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one * (0.048f * currentWorldScale);
            }
        }

        private void BuildVisual()
        {
            if (visualRoot != null) return;

            GameObject root = new GameObject("CheckpointTerminalVisual");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;
            visualRoot = root.transform;

            // Bộ vật liệu URP/Lit chuẩn (không lỗi hồng/tím trên URP Unity 6)
            Material darkTitan = ItemModelFactory.MakeMat(new Color(0.15f, 0.18f, 0.24f), 0.42f);
            Material armorTrim = ItemModelFactory.MakeMat(new Color(0.30f, 0.35f, 0.44f), 0.48f);
            Material brassCoil = ItemModelFactory.MakeMat(new Color(0.76f, 0.56f, 0.24f), 0.55f, 0.08f);
            unsavedMat = ItemModelFactory.MakeMat(new Color(0.12f, 0.78f, 1.00f), 0.55f, 0.75f);
            savedMat = ItemModelFactory.MakeMat(new Color(0.12f, 0.94f, 0.52f), 0.58f, 0.85f);

            // 1. Bệ đế công nghệ 2 tầng hình bát giác
            ItemModelFactory.Part(root.transform, "HexBasePlatform", ItemModelFactory.Lathe("CP_HexBase", new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(0.64f, 0f),
                new Vector2(0.60f, 0.09f),
                new Vector2(0.46f, 0.13f),
                new Vector2(0.42f, 0.21f),
                new Vector2(0f, 0.21f)
            }, 8), darkTitan, Vector3.zero, Vector3.zero, Vector3.one);

            // 2. 4 chân chống thép góc 45 độ giữ vững trạm
            for (int k = 0; k < 4; k++)
            {
                float ang = (45f + k * 90f) * Mathf.Deg2Rad;
                Vector3 footPos = new Vector3(Mathf.Cos(ang) * 0.46f, 0.14f, Mathf.Sin(ang) * 0.46f);
                ItemModelFactory.Box(root.transform, "StabilizerFin_" + k, armorTrim, footPos,
                    new Vector3(0f, -(45f + k * 90f), -22f), new Vector3(0.20f, 0.24f, 0.08f));
            }

            // 3. Cặp cột cổng năng lượng đôi hai bên + khớp đồng
            ItemModelFactory.Box(root.transform, "PylonLeft", darkTitan, new Vector3(-0.34f, 0.78f, 0f), new Vector3(0f, 0f, -5f), new Vector3(0.12f, 1.18f, 0.14f));
            ItemModelFactory.Box(root.transform, "PylonRight", darkTitan, new Vector3(0.34f, 0.78f, 0f), new Vector3(0f, 0f, 5f), new Vector3(0.12f, 1.18f, 0.14f));
            ItemModelFactory.Box(root.transform, "CollarLeft", brassCoil, new Vector3(-0.35f, 0.42f, 0f), Vector3.zero, new Vector3(0.16f, 0.09f, 0.18f));
            ItemModelFactory.Box(root.transform, "CollarRight", brassCoil, new Vector3(0.35f, 0.42f, 0f), Vector3.zero, new Vector3(0.16f, 0.09f, 0.18f));

            // Dải đèn LED dọc hai cột
            GameObject stripL = ItemModelFactory.Box(root.transform, "LedStripLeft", unsavedMat, new Vector3(-0.275f, 0.80f, 0f), new Vector3(0f, 0f, -5f), new Vector3(0.032f, 0.82f, 0.055f));
            GameObject stripR = ItemModelFactory.Box(root.transform, "LedStripRight", unsavedMat, new Vector3(0.275f, 0.80f, 0f), new Vector3(0f, 0f, 5f), new Vector3(0.032f, 0.82f, 0.055f));

            // 4. Vòm nối đỉnh + Ăng-ten phát tín hiệu hồi sinh
            ItemModelFactory.Box(root.transform, "TopArchBridge", armorTrim, new Vector3(0f, 1.38f, 0f), Vector3.zero, new Vector3(0.76f, 0.11f, 0.16f));
            ItemModelFactory.Box(root.transform, "TopCrownPlate", brassCoil, new Vector3(0f, 1.46f, 0f), Vector3.zero, new Vector3(0.34f, 0.06f, 0.18f));
            ItemModelFactory.Box(root.transform, "AntennaSpire", darkTitan, new Vector3(0f, 1.62f, 0f), Vector3.zero, new Vector3(0.05f, 0.28f, 0.05f));
            GameObject antennaTip = ItemModelFactory.Ball(root.transform, "AntennaTipOrb", unsavedMat, new Vector3(0f, 1.78f, 0f), new Vector3(0.14f, 0.14f, 0.14f));

            // 5. Vòng định vị phát sáng sát mặt đất
            GameObject groundRing = ItemModelFactory.Ring(root.transform, "GroundWaypointRing", unsavedMat, new Vector3(0f, 0.04f, 0f), Vector3.zero, 0.68f, 0.035f);

            // 6. Tinh thể Kim Cương 2 đầu (Octahedron) lơ lửng giữa cổng + Vòng Hologram xoay
            GameObject diamond = ItemModelFactory.Part(root.transform, "HologramDiamond", ItemModelFactory.Lathe("CP_Diamond", new Vector2[]
            {
                new Vector2(0f, -0.30f),
                new Vector2(0.18f, 0f),
                new Vector2(0f, 0.30f)
            }, 4), unsavedMat, new Vector3(0f, 0.82f, 0f), Vector3.zero, Vector3.one);
            crystalCore = diamond.transform;

            GameObject ring = ItemModelFactory.Ring(root.transform, "OrbitHaloRing", unsavedMat, new Vector3(0f, 0.82f, 0f), new Vector3(26f, 0f, 0f), 0.27f, 0.022f);
            haloRing = ring.transform;

            accentRenderers = new Renderer[]
            {
                stripL.GetComponent<Renderer>(),
                stripR.GetComponent<Renderer>(),
                antennaTip.GetComponent<Renderer>(),
                groundRing.GetComponent<Renderer>(),
                diamond.GetComponent<Renderer>(),
                ring.GetComponent<Renderer>()
            };

            ApplyWorldScale(currentWorldScale);
        }

        public void RefreshVisualState()
        {
            if (accentRenderers == null) return;
            bool isSaved = CheckpointManager.IsCheckpointActive(checkpointId, ownerSceneName);
            Material mat = isSaved ? savedMat : unsavedMat;
            for (int i = 0; i < accentRenderers.Length; i++)
            {
                if (accentRenderers[i] != null && mat != null)
                {
                    accentRenderers[i].sharedMaterial = mat;
                }
            }
        }

        private bool CanInteractNow()
        {
            if (PlayerController.IsInputLockedByUI || PlayerHealth.IsPlayerDownOrGameOver) return false;
            if (Map1QuestManager.ActiveTutorialStepLock >= 0) return false;
            if (InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) return false;
            if (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen) return false;
            if (ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen) return false;
            if (ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen) return false;
            if (InGameSettingsMenu.IsMenuOpen) return false;
            if (ItemPickup.ActivePromptItem != null) return false;
            return true;
        }

        private bool IsClosestInRangeBeacon()
        {
            PlayerController pc = PlayerController.Instance;
            if (pc == null) return false;
            Vector3 pPos = pc.transform.position;
            float myDist = FlatDistSq(pPos, transform.position);

            for (int i = 0; i < ActiveBeacons.Count; i++)
            {
                CheckpointBeacon other = ActiveBeacons[i];
                if (other == null || other == this || !other.isPlayerInRange) continue;
                if (FlatDistSq(pPos, other.transform.position) < myDist) return false;
            }
            return true;
        }

        private static float FlatDistSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        void Update()
        {
            if (crystalCore != null)
            {
                crystalCore.localPosition = new Vector3(0f, 0.82f + Mathf.Sin(Time.time * 2.8f) * 0.06f, 0f);
                crystalCore.Rotate(0f, 55f * Time.deltaTime, 0f, Space.Self);
            }
            if (haloRing != null)
            {
                haloRing.Rotate(0f, -85f * Time.deltaTime, 0f, Space.World);
            }

            PlayerController pc = PlayerController.Instance;
            if (pc == null)
            {
                isPlayerInRange = false;
                return;
            }

            // Phạm vi tương tác chặt: phải đứng sát lại gần trụ Checkpoint mới hiện nút [Phím E]
            float range = Mathf.Clamp(baseInteractRange * currentWorldScale, 0.075f, 0.24f);
            isPlayerInRange = FlatDistSq(pc.transform.position, transform.position) <= range * range;

            if (isPlayerInRange && CanInteractNow() && IsClosestInRangeBeacon())
            {
                if (InputCompat.GetKeyDown(interactKey))
                {
                    TriggerSaveCheckpoint();
                }
            }
        }

        private void TriggerSaveCheckpoint()
        {
            PlayerController pc = PlayerController.Instance;
            Vector3 savePos = pc != null ? pc.transform.position : transform.position;
            Quaternion saveRot = pc != null ? pc.transform.rotation : Quaternion.identity;
            CheckpointManager.SaveCheckpoint(checkpointId, checkpointLabel, savePos, saveRot);
        }

        void OnGUI()
        {
            if (!isPlayerInRange || !CanInteractNow() || !IsClosestInRangeBeacon()) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            bool isActive = CheckpointManager.IsCheckpointActive(checkpointId, ownerSceneName);
            string title = isActive
                ? $"✅ CHECKPOINT ĐÃ LƯU: {checkpointLabel.ToUpper()}"
                : $"📍 CHECKPOINT: {checkpointLabel.ToUpper()}";
            string btnText = isActive
                ? $"🔄 [Phím {interactKey}] Cập Nhật Lại Tọa Độ Hồi Sinh"
                : $"⚡ [Phím {interactKey}] hoặc Click để Lưu Điểm Hồi Sinh";

            if (s_cpTitleStyle == null)
            {
                s_cpTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow
                };
            }
            s_cpTitleStyle.normal.textColor = isActive ? GameHudTheme.AccentEmerald : GameHudTheme.AccentCyan;

            float titleW = s_cpTitleStyle.CalcSize(new GUIContent(title)).x;
            float btnW = GameHudTheme.PillBtnStyle.CalcSize(new GUIContent(btnText)).x;
            float cardW = Mathf.Clamp(Mathf.Max(340f, titleW + 40f, btnW + 48f), 340f, Mathf.Max(344f, vW - 36f));
            float cardH = 66f;
            float cardX = (vW - cardW) * 0.5f;
            float cardY = vH - cardH - 52f;

            Color accent = isActive ? GameHudTheme.AccentEmerald : GameHudTheme.AccentCyan;
            GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), accent, 0.96f);
            GUI.Label(new Rect(cardX + 10f, cardY + 6f, cardW - 20f, 22f), title, s_cpTitleStyle);

            if (GUI.Button(new Rect(cardX + 14f, cardY + 33f, cardW - 28f, 26f), btnText, GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                TriggerSaveCheckpoint();
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
