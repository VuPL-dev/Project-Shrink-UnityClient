using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectShrink.Room4;
using ProjectShrink.Room5;

namespace ProjectShrink.Campaign
{
    /// <summary>
    /// Bộ quản lý chiến dịch liên hoàn 7 Map (Map 1 -> Map 7) của Project Shrink:
    /// - Tự động khởi chạy trên mọi Scene (DontDestroyOnLoad), không cần kéo vào từng Scene thủ công.
    /// - Nối liền chuyển cảnh Map 1 -> Map 2 -> Map 3 -> Map 4 -> Map 5 -> Map 6 -> Map 7.
    /// - Tự động hiện nút chuyển sang Map tiếp theo ngay khi hoàn thành nhiệm vụ cuối của Map 4 / Map 5.
    /// - Hỗ trợ phím tắt F1..F7 hoặc phím [M] mở Menu Chọn Nhanh Map 1-7 để test/demo mượt mà.
    /// </summary>
    public class Campaign7MapManager : MonoBehaviour
    {
        public static Campaign7MapManager Instance { get; private set; }

        public struct MapInfo
        {
            public int mapNumber;
            public string sceneName;
            public string displayName;

            public MapInfo(int num, string scene, string name)
            {
                mapNumber = num;
                sceneName = scene;
                displayName = name;
            }
        }

        public static readonly MapInfo[] AllMaps = new MapInfo[]
        {
            new MapInfo(1, "SampleScene",    "Map 1: Phòng Mổ Phẫu Thuật"),
            new MapInfo(2, "room2",          "Map 2: Hệ Thống Ống Thông Gió"),
            new MapInfo(3, "ROM3",           "Map 3: Phòng Kho Hóa Chất"),
            new MapInfo(4, "Room4_Security", "Map 4: Khu Nuôi Cấy & Tổ Nhện"),
            new MapInfo(5, "Map5",           "Map 5: Phòng An Ninh & Bẫy Laser"),
            new MapInfo(6, "Map6",           "Map 6: Phòng Nghiên Cứu Huyết Thanh"),
            new MapInfo(7, "room7",          "Map 7: Phòng Lõi Trung Tâm & Final Boss")
        };

        private bool showMapSelector = false;
        private bool currentMapReadyForNext = false;
        private bool showMapVictoryModal = false;
        private string readyNextSceneName = "";
        private string readyNextDisplayName = "";

        // Cổng quay về Map trước cho Map 4 (-> Map 3) và Map 5 (-> Map 4)
        private bool hasReturnPortal = false;
        private bool returnPortalUseLeftWall = false;
        private Vector3 returnPortalPos;
        private string returnPortalSceneName = "";
        private string returnPortalLabel = "";

        // Tối ưu chuyển Map mượt (Async Loading + Thanh tiến trình + Dọn RAM)
        private bool isLoadingScene = false;
        private float loadingProgress = 0f;
        private string loadingDisplayTitle = "";

        // Ghi nhớ danh sách quái đã bị tiêu diệt và vật phẩm đã nhặt xuyên suốt 7 Map để khi quay lại Map cũ không bị respawn
        private static readonly HashSet<string> killedEnemyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> pickedItemKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSessionProgress()
        {
            killedEnemyKeys.Clear();
            pickedItemKeys.Clear();
        }

        public static void ResetCampaignProgressForNewRun()
        {
            killedEnemyKeys.Clear();
            pickedItemKeys.Clear();
        }

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_btnStyle;
        private static GUIStyle s_badgeStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            GameObject go = new GameObject("Campaign7MapManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<Campaign7MapManager>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            WebBarrier.OnWebBarrierBurned += HandleRoom4Completed;
            EnemyAI.OnEnemyKilled += HandleEnemyKilled;
            ItemPickup.OnItemPickedUp += HandleItemPickedUp;
            ItemPickup.IsAlreadyPickedUpCheck = IsItemAlreadyPickedUp;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            WebBarrier.OnWebBarrierBurned -= HandleRoom4Completed;
            EnemyAI.OnEnemyKilled -= HandleEnemyKilled;
            ItemPickup.OnItemPickedUp -= HandleItemPickedUp;
            if (ItemPickup.IsAlreadyPickedUpCheck == IsItemAlreadyPickedUp)
            {
                ItemPickup.IsAlreadyPickedUpCheck = null;
            }
        }

        private void HandleItemPickedUp(ItemPickup item)
        {
            if (item == null) return;
            string sceneName = SceneManager.GetActiveScene().name;
            string key = BuildItemKey(sceneName, item);
            if (pickedItemKeys.Add(key))
            {
                Debug.Log($"🎒 [CAMPAIGN] Đã lưu trạng thái vật phẩm đã nhặt: {key}");
            }
        }

        private static bool IsItemAlreadyPickedUp(ItemPickup item)
        {
            if (item == null || pickedItemKeys.Count == 0) return false;
            string sceneName = SceneManager.GetActiveScene().name;
            string key = BuildItemKey(sceneName, item);
            return pickedItemKeys.Contains(key);
        }

        private static string BuildItemKey(string sceneName, ItemPickup item)
        {
            Vector3 pos = item.PersistencePosition;
            int px = Mathf.RoundToInt(pos.x * 10f);
            int pz = Mathf.RoundToInt(pos.z * 10f);
            return $"{sceneName}::{item.gameObject.name}::{item.itemType}::{px}_{pz}";
        }

        private void HandleEnemyKilled(EnemyAI enemy)
        {
            if (enemy == null) return;
            string key = BuildEnemyKey(SceneManager.GetActiveScene().name, enemy);
            if (killedEnemyKeys.Add(key))
            {
                Debug.Log($"💾 [CAMPAIGN] Đã lưu trạng thái đã tiêu diệt: {key}");
            }
        }

        private static string BuildEnemyKey(string sceneName, EnemyAI enemy)
        {
            return $"{sceneName}::{enemy.gameObject.name}";
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            currentMapReadyForNext = false;
            showMapVictoryModal = false;
            readyNextSceneName = "";
            readyNextDisplayName = "";
            showMapSelector = false;

            if (string.Equals(scene.name, "login", StringComparison.OrdinalIgnoreCase))
            {
                ResetCampaignProgressForNewRun();
                PlayerHealth.ResetRunPoisonState();
                PlayerController pc = PlayerController.Instance;
                if (pc != null && pc.gameObject.scene.name == "DontDestroyOnLoad")
                {
                    Destroy(pc.gameObject);
                }
                return;
            }

            // Tự động gộp Player nếu có nhân vật DontDestroyOnLoad đi từ Map trước sang Map có đặt sẵn Player (Map 4, 5, 6, 7)
            DeduplicatePlayersAndSyncSpawn(scene);

            // Dọn sạch đèn Đuốc (PlayerTorchAuraLight) nếu người chơi không cầm Đuốc
            CleanupStrayTorchAuraLights();

            // Tạo cổng quay về Map trước cho Map 4 (-> Map 3) và Map 5 (-> Map 4)
            SetupReturnPortalForScene(scene.name);

            // Tự động dọn bỏ những con Enemy đã bị tiêu diệt và vật phẩm đã nhặt trước đó khi quay lại Map cũ
            RemoveAlreadyKilledEnemies(scene.name);
            RemoveAlreadyPickedItems(scene.name);
        }

        private void CleanupStrayTorchAuraLights()
        {
            bool torchActive = InventoryManager.Instance != null && InventoryManager.Instance.isTorchEquipped;
            if (torchActive) return;

            PlayerController pc = PlayerController.Instance;
            if (pc != null)
            {
                Light[] lights = pc.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && (lights[i].name.Contains("Torch") || lights[i].name.Contains("Aura")))
                    {
                        lights[i].enabled = false;
                        Destroy(lights[i].gameObject);
                    }
                }
            }

            GameObject eqTorch = GameObject.Find("Equipped_Torch");
            if (eqTorch != null)
            {
                eqTorch.SetActive(false);
            }
        }

        private void SetupReturnPortalForScene(string sceneName)
        {
            hasReturnPortal = false;
            returnPortalUseLeftWall = false;
            returnPortalSceneName = "";
            returnPortalLabel = "";

            if (string.Equals(sceneName, "Room4_Security", StringComparison.OrdinalIgnoreCase))
            {
                returnPortalSceneName = "ROM3";
                returnPortalLabel = "CỬA QUAY VỀ MAP 3";
            }
            else if (string.Equals(sceneName, "Map5", StringComparison.OrdinalIgnoreCase))
            {
                returnPortalSceneName = "Room4_Security";
                returnPortalLabel = "CỬA QUAY VỀ MAP 4";
            }
            else
            {
                return;
            }

            PlayerController pc = PlayerController.Instance ?? FindFirstObjectByType<PlayerController>();
            if (pc == null) return;

            // Dùng đúng cánh cửa / vị trí tường xuất phát khi mới vào Map 4 & Map 5 (không tạo thêm khối tròn xanh)
            if (string.Equals(sceneName, "Room4_Security", StringComparison.OrdinalIgnoreCase))
            {
                returnPortalPos = new Vector3(-0.76f, pc.transform.position.y, 0f);
                returnPortalUseLeftWall = false;
            }
            else
            {
                // Map 5: Đặt ngay tại bức tường vị trí nhân vật vừa spawn khi mới bước vào Map 5
                returnPortalPos = pc.transform.position;
                returnPortalUseLeftWall = false;
            }
            hasReturnPortal = true;
        }

        private bool IsPlayerNearReturnPortal(PlayerController pc)
        {
            if (!hasReturnPortal || pc == null) return false;
            float dx = pc.transform.position.x - returnPortalPos.x;
            float dz = pc.transform.position.z - returnPortalPos.z;
            return Mathf.Sqrt(dx * dx + dz * dz) <= 0.34f;
        }

        private void DeduplicatePlayersAndSyncSpawn(Scene loadedScene)
        {
            PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            if (allPlayers == null || allPlayers.Length < 2) return;

            PlayerController carried = null;
            PlayerController scenePlayer = null;
            for (int i = 0; i < allPlayers.Length; i++)
            {
                PlayerController p = allPlayers[i];
                if (p == null) continue;
                if (p.gameObject.scene.name == "DontDestroyOnLoad")
                    carried = p;
                else if (p.gameObject.scene == loadedScene)
                    scenePlayer = p;
            }

            if (carried == null || scenePlayer == null) return;

            // Đồng bộ vị trí spawn, kích thước, mặt đất và giới hạn phòng của Map mới cho nhân vật mang từ Map cũ sang
            CharacterController cc = carried.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            carried.transform.position = scenePlayer.transform.position;
            carried.transform.rotation = scenePlayer.transform.rotation;
            carried.transform.localScale = scenePlayer.transform.localScale;
            carried.groundY = scenePlayer.groundY;
            carried.worldScaleMultiplier = scenePlayer.worldScaleMultiplier;
            carried.useCustomRoomBounds = scenePlayer.useCustomRoomBounds;
            carried.minX = scenePlayer.minX;
            carried.maxX = scenePlayer.maxX;
            carried.minZ = scenePlayer.minZ;
            carried.maxZ = scenePlayer.maxZ;
            if (scenePlayer.cameraTransform != null) carried.cameraTransform = scenePlayer.cameraTransform;
            if (cc != null) cc.enabled = true;

            // Gắn lại CameraFollow25D vào nhân vật chính
            CameraFollow25D camFollow = FindFirstObjectByType<CameraFollow25D>();
            if (camFollow != null)
            {
                camFollow.target = carried.transform;
            }

            // Hủy nhân vật đặt sẵn trùng lặp trong Scene để không bị 2 Túi Đồ / 2 Nhân Vật
            Destroy(scenePlayer.gameObject);
            PlayerController.SetActiveInstance(carried);

            // Chắc chắn mọi quái vật trong Scene mới bám đúng nhân vật chính (tránh trỏ vào nhân vật vừa bị hủy)
            EnemyAI[] allEnemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            for (int i = 0; i < allEnemies.Length; i++)
            {
                if (allEnemies[i] != null) allEnemies[i].targetPlayer = carried.transform;
            }

            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.RebindPlayerAndRefreshHands(carried);
            }
            Debug.Log($"🔧 [CAMPAIGN] Đã gộp nhân vật sang {loadedScene.name} (chống trùng 2 Túi Đồ & đồng bộ cầm vũ khí).");
        }

        private void RemoveAlreadyPickedItems(string sceneName)
        {
            if (pickedItemKeys.Count == 0) return;

            ItemPickup[] items = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
            int removed = 0;
            for (int i = 0; i < items.Length; i++)
            {
                ItemPickup item = items[i];
                if (item == null) continue;
                string key = BuildItemKey(sceneName, item);
                if (pickedItemKeys.Contains(key))
                {
                    Destroy(item.gameObject);
                    removed++;
                }
            }

            if (removed > 0)
            {
                Debug.Log($"🧹 [CAMPAIGN] Đã ẩn {removed} vật phẩm đã nhặt trước đó tại {sceneName} (không respawn lại).");
            }
        }

        private void RemoveAlreadyKilledEnemies(string sceneName)
        {
            if (killedEnemyKeys.Count == 0) return;

            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            int removed = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                EnemyAI e = enemies[i];
                if (e == null) continue;
                string key = BuildEnemyKey(sceneName, e);
                if (killedEnemyKeys.Contains(key))
                {
                    Destroy(e.gameObject);
                    removed++;
                }
            }

            if (removed > 0)
            {
                Debug.Log($"🧹 [CAMPAIGN] Đã ẩn {removed} quái vật đã bị tiêu diệt trước đó tại {sceneName} (không respawn lại).");
            }
        }

        private void HandleRoom4Completed()
        {
            currentMapReadyForNext = true;
            showMapVictoryModal = true;
            readyNextSceneName = "Map5";
            readyNextDisplayName = "Map 5: Phòng An Ninh & Bẫy Laser";
            ProjectShrink.Ending.RunHistoryManager.MarkMapCompleted(4);
            GameAudioManager.PlayMapVictory();
        }

        private static bool IsLoginOrAuthScene()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            return string.Equals(sceneName, "login", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sceneName, "Login", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTypingInUiInput()
        {
            if (EventSystem.current == null) return false;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return false;
            TMP_InputField tmpInput = selected.GetComponent<TMP_InputField>();
            if (tmpInput != null && tmpInput.isFocused) return true;
            InputField legacyInput = selected.GetComponent<InputField>();
            return legacyInput != null && legacyInput.isFocused;
        }

        private void Update()
        {
            if (IsLoginOrAuthScene() || PlayerHealth.IsPlayerDownOrGameOver)
            {
                showMapSelector = false;
                return;
            }

            if (IsTypingInUiInput()) return;

            // Kiểm tra hoàn thành Map 5 -> mở bảng tổng kết & lối sang Map 6
            if (!currentMapReadyForNext && Room5QuestManager.Instance != null && Room5QuestManager.Instance.mission4OverrideDone)
            {
                currentMapReadyForNext = true;
                showMapVictoryModal = true;
                readyNextSceneName = "Map6";
                readyNextDisplayName = "Map 6: Phòng Nghiên Cứu Huyết Thanh";
                ProjectShrink.Ending.RunHistoryManager.MarkMapCompleted(5);
                GameAudioManager.PlayMapVictory();
            }

            // Cổng quay về Map trước (Map 4 -> Map 3, Map 5 -> Map 4): chỉ chuyển khi bấm phím [G]
            if (hasReturnPortal && !isLoadingScene)
            {
                PlayerController pc = PlayerController.Instance;
                if (IsPlayerNearReturnPortal(pc) && InputCompat.GetKeyDown(KeyCode.G))
                {
                    DontDestroyOnLoad(pc.gameObject);
                    LoadMapBySceneName(returnPortalSceneName);
                    return;
                }
            }

            // Phím [M] bật/tắt Menu Chọn Map 1-7
            if (InputCompat.GetKeyDown(KeyCode.M))
            {
                showMapSelector = !showMapSelector;
                if (showMapSelector) GameAudioManager.PlayUiOpen();
                else GameAudioManager.PlayUiClose();
            }

            // Phím [N] đi sang Map tiếp theo ngay khi đã hoàn thành Map hiện tại
            if (currentMapReadyForNext && !string.IsNullOrEmpty(readyNextSceneName) && InputCompat.GetKeyDown(KeyCode.N))
            {
                LoadMapBySceneName(readyNextSceneName);
                return;
            }

            // Phím tắt nhanh F1 -> F7 để chuyển tức thì giữa 7 Map
            if (InputCompat.GetKeyDown(KeyCode.F1)) LoadMapIndex(0);
            else if (InputCompat.GetKeyDown(KeyCode.F2)) LoadMapIndex(1);
            else if (InputCompat.GetKeyDown(KeyCode.F3)) LoadMapIndex(2);
            else if (InputCompat.GetKeyDown(KeyCode.F4)) LoadMapIndex(3);
            else if (InputCompat.GetKeyDown(KeyCode.F5)) LoadMapIndex(4);
            else if (InputCompat.GetKeyDown(KeyCode.F6)) LoadMapIndex(5);
            else if (InputCompat.GetKeyDown(KeyCode.F7)) LoadMapIndex(6);
        }

        public static void LoadMapIndex(int zeroBasedIndex)
        {
            if (zeroBasedIndex < 0 || zeroBasedIndex >= AllMaps.Length) return;
            LoadMapBySceneName(AllMaps[zeroBasedIndex].sceneName);
        }

        public static void LoadNextMap()
        {
            string active = SceneManager.GetActiveScene().name;
            for (int i = 0; i < AllMaps.Length - 1; i++)
            {
                if (string.Equals(AllMaps[i].sceneName, active, StringComparison.OrdinalIgnoreCase))
                {
                    LoadMapBySceneName(AllMaps[i + 1].sceneName);
                    return;
                }
            }
        }

        public static void LoadMapBySceneName(string sceneName)
        {
            if (Instance != null && Instance.isLoadingScene) return;

            for (int i = 0; i < AllMaps.Length; i++)
            {
                if (string.Equals(AllMaps[i].sceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    if (ProjectShrink.Config.ServerSystemMonitor.IsMapLockedByAdmin(AllMaps[i].mapNumber))
                    {
                        GameAudioManager.PlayPuzzleError();
                        ItemPickup.ShowToast($"🔒 {AllMaps[i].displayName} đang được Admin tạm khóa để bảo trì!");
                        return;
                    }
                    break;
                }
            }

            if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                // Luôn giữ lại nhân vật chính (player_v2 + Máu + Thanh Độc + Tiền Tệ + Túi Đồ) khi chuyển qua bất kỳ Map 1-7 nào (kể cả khi bấm phím M hoặc F1..F7)
                if (!string.Equals(sceneName, "login", StringComparison.OrdinalIgnoreCase) && PlayerController.Instance != null)
                {
                    DontDestroyOnLoad(PlayerController.Instance.transform.root.gameObject);
                }

                GameAudioManager.PlayPortalTransition();
                if (Instance != null)
                {
                    Instance.StartCoroutine(Instance.LoadSceneSmoothAsync(sceneName));
                }
                else
                {
                    SceneManager.LoadScene(sceneName);
                }
            }
            else
            {
                Debug.LogWarning($"⚠️ [CAMPAIGN 7 MAPS] Scene '{sceneName}' chưa có trong Build Settings! Hãy chạy Tools > Project Shrink (Full 7 Maps) > 1. Dang Ky Du 7 Map vao Build Settings.");
            }
        }

        private IEnumerator LoadSceneSmoothAsync(string sceneName)
        {
            isLoadingScene = true;
            showMapSelector = false;
            loadingProgress = 0.25f;
            loadingDisplayTitle = GetDisplayNameForScene(sceneName);

            // Vẽ 2 khung hình màn hình Loading trước khi nạp Scene đồng bộ trên Main Thread
            // (Tránh hoàn toàn lỗi xung đột đa luồng ObjectDispatcher / GPU Resident Drawer của Unity 6 khi nạp 57 file .glb của Map 3)
            yield return null;
            loadingProgress = 0.75f;
            yield return null;

            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);

            // Đợi 2 frame để Scene mới và các GameObjects hoàn tất Awake / OnEnable / Start an toàn
            loadingProgress = 0.96f;
            yield return null;
            yield return null;

            loadingProgress = 1f;
            isLoadingScene = false;
            Debug.Log($"⚡ [CAMPAIGN 7 MAPS] Đã chuyển sang {loadingDisplayTitle} an toàn & thành công.");
        }

        private static string GetDisplayNameForScene(string sceneName)
        {
            for (int i = 0; i < AllMaps.Length; i++)
            {
                if (string.Equals(AllMaps[i].sceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                    return AllMaps[i].displayName;
            }
            return sceneName;
        }

        private int GetCurrentMapNumber()
        {
            string active = SceneManager.GetActiveScene().name;
            for (int i = 0; i < AllMaps.Length; i++)
            {
                if (string.Equals(AllMaps[i].sceneName, active, StringComparison.OrdinalIgnoreCase))
                    return AllMaps[i].mapNumber;
            }
            return 0;
        }

        private void EnsureStyles()
        {
            if (s_titleStyle != null) return;
            s_titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 13 };
            s_btnStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 10 };
            s_badgeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 10 };
        }

        private void OnGUI()
        {
            if (IsLoginOrAuthScene()
                || (PlayerHealth.IsPlayerDownOrGameOver && !isLoadingScene)
                || ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen
                || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive))
                return;
            if (isLoadingScene && Event.current.type != EventType.Repaint) return;
            EnsureStyles();

            Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // 0. Màn hình Loading mượt có thanh tiến trình khi đang tải Async sang Map khác
            if (isLoadingScene)
            {
                GUI.color = new Color(0.03f, 0.05f, 0.08f, 0.95f);
                GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
                GUI.color = Color.white;

                float lw = 340f;
                float lx = (vW - lw) * 0.5f;
                float ly = vH * 0.5f - 26f;

                s_titleStyle.normal.textColor = ProjectShrink.UI.GameHudTheme.AccentCyan;
                GUI.Label(new Rect(lx, ly, lw, 24f), $"ĐANG TẢI {loadingDisplayTitle.ToUpper()}...", s_titleStyle);

                ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(lx, ly + 30f, lw, 16f), loadingProgress, ProjectShrink.UI.GameHudTheme.AccentEmerald);

                s_badgeStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(lx, ly + 30f, lw, 16f), $"{Mathf.RoundToInt(loadingProgress * 100f)}%", s_badgeStyle);
                ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            // 1. Nút nhỏ gọn góc DƯỚI TRÁI (không đè lên bảng tương tác Cổng góc dưới phải)
            int curNum = GetCurrentMapNumber();
            string badgeText = curNum > 0 ? $"MAP {curNum}/7  •  [M] Chọn Map" : "[M] Chọn Map 1-7";
            Rect badgeRect = new Rect(12f, vH - 36f, 204f, 26f);
            ProjectShrink.UI.GameHudTheme.DrawCard(badgeRect, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.85f);
            GUI.color = new Color(1f, 1f, 1f, 0.95f);
            if (GUI.Button(badgeRect, badgeText, ProjectShrink.UI.GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                showMapSelector = !showMapSelector;
                if (showMapSelector) GameAudioManager.PlayUiOpen();
                else GameAudioManager.PlayUiClose();
            }
            GUI.color = Color.white;

            // 2. Bảng tổng kết & chuyển Map đồng bộ giao diện Map 2 / Map 3 khi hoàn thành Map 4 hoặc Map 5
            if (currentMapReadyForNext && !string.IsNullOrEmpty(readyNextSceneName))
            {
                if (showMapVictoryModal && !showMapSelector)
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.65f);
                    GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
                    GUI.color = Color.white;

                    float mw = 390f;
                    float mh = 152f;
                    float mx = (vW - mw) * 0.5f;
                    float my = (vH - mh) * 0.5f;

                    ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), ProjectShrink.UI.GameHudTheme.AccentEmerald, 0.96f);

                    string completedTitle = curNum > 0 ? $"🏆 HOÀN THÀNH NHIỆM VỤ MAP {curNum}" : "🏆 HOÀN THÀNH NHIỆM VỤ";
                    s_titleStyle.normal.textColor = ProjectShrink.UI.GameHudTheme.AccentEmerald;
                    GUI.Label(new Rect(mx + 12f, my + 12f, mw - 24f, 24f), completedTitle, s_titleStyle);

                    Rect infoRect = new Rect(mx + 18f, my + 46f, mw - 36f, 34f);
                    GUI.color = new Color(0.10f, 0.24f, 0.30f, 0.96f);
                    GUI.DrawTexture(infoRect, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    s_badgeStyle.normal.textColor = new Color(1f, 0.92f, 0.45f, 1f);
                    GUI.Label(infoRect, $"🚪 Đã mở khóa lối sang {readyNextDisplayName}", s_badgeStyle);

                    Color prevBg = GUI.backgroundColor;
                    float btnY = my + mh - 42f;
                    string nextBtnLabel = curNum == 4 ? "🚀 Tiếp Tục Sang Map 5" : "🚀 Tiếp Tục Sang Map 6";
                    string stayBtnLabel = curNum > 0 ? $"🔄 Ở Lại Map {curNum}" : "🔄 Ở Lại Map";

                    GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f, 1f);
                    if (GUI.Button(new Rect(mx + 22f, btnY, 185f, 28f), nextBtnLabel, s_btnStyle))
                    {
                        GUI.FocusControl(null);
                        showMapVictoryModal = false;
                        if (PlayerController.Instance != null) DontDestroyOnLoad(PlayerController.Instance.gameObject);
                        LoadMapBySceneName(readyNextSceneName);
                    }

                    GUI.backgroundColor = new Color(0.22f, 0.62f, 0.88f, 1f);
                    if (GUI.Button(new Rect(mx + 217f, btnY, 151f, 28f), stayBtnLabel, s_btnStyle))
                    {
                        GUI.FocusControl(null);
                        showMapVictoryModal = false;
                    }
                    GUI.backgroundColor = prevBg;
                }
                else if (!showMapSelector)
                {
                    // Thẻ gọn góc dưới phải giống các Map trước khi người chơi chọn Ở Lại Map
                    float cardW = 220f;
                    float cardH = 48f;
                    float cardX = vW - cardW - 12f;
                    float cardY = vH - cardH - 12f;
                    ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), ProjectShrink.UI.GameHudTheme.AccentEmerald, 0.92f);
                    string shortNext = curNum == 4 ? "🌀 CỬA SANG MAP 5" : "🌀 CỬA SANG MAP 6";
                    GUI.Label(new Rect(cardX + 10f, cardY + 4f, cardW - 16f, 18f), shortNext, ProjectShrink.UI.GameHudTheme.HeaderStyle);
                    if (GUI.Button(new Rect(cardX + 12f, cardY + 24f, cardW - 24f, 19f), "⚡ [Phím N] hoặc Click sang Map", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        GUI.FocusControl(null);
                        if (PlayerController.Instance != null) DontDestroyOnLoad(PlayerController.Instance.gameObject);
                        LoadMapBySceneName(readyNextSceneName);
                    }
                }
            }

            // 2b. Bảng tương tác Cổng quay về Map trước ở góc dưới phải (cho Map 4 -> Map 3, Map 5 -> Map 4)
            if (hasReturnPortal && !showMapSelector && !showMapVictoryModal && IsPlayerNearReturnPortal(PlayerController.Instance))
            {
                float cardW = 210f;
                float cardH = 48f;
                float cardX = vW - cardW - 12f;
                float cardY = vH - cardH - 12f;
                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.92f);
                GUI.Label(new Rect(cardX + 10f, cardY + 4f, cardW - 16f, 18f), $"🌀 {returnPortalLabel}", ProjectShrink.UI.GameHudTheme.HeaderStyle);
                if (GUI.Button(new Rect(cardX + 12f, cardY + 24f, cardW - 24f, 19f), "⚡ [Phím G] hoặc Click quay về", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                {
                    DontDestroyOnLoad(PlayerController.Instance.gameObject);
                    LoadMapBySceneName(returnPortalSceneName);
                }
            }

            // 3. Bảng Menu Chọn Nhanh 7 Map (khi nhấn M)
            if (!showMapSelector)
            {
                ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            float w = 310f;
            float h = 282f;
            float x = (vW - w) * 0.5f;
            float y = (vH - h) * 0.5f;

            GUI.color = new Color(0f, 0f, 0f, 0.65f);
            GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);

            ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, y, w, h), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.96f);

            s_titleStyle.normal.textColor = ProjectShrink.UI.GameHudTheme.AccentCyan;
            GUI.Label(new Rect(x, y + 8f, w, 24f), "PROJECT SHRINK — CHIẾN DỊCH 7 MAP", s_titleStyle);

            for (int i = 0; i < AllMaps.Length; i++)
            {
                float rowY = y + 38f + i * 29f;
                bool isCurrent = (AllMaps[i].mapNumber == curNum);
                GUI.backgroundColor = isCurrent ? new Color(0.20f, 0.78f, 0.45f, 1f) : new Color(0.18f, 0.34f, 0.52f, 1f);
                string label = isCurrent ? $"★ {AllMaps[i].displayName} (ĐANG CHƠI)" : $"[F{i + 1}] {AllMaps[i].displayName}";
                if (GUI.Button(new Rect(x + 16f, rowY, w - 32f, 24f), label, s_btnStyle))
                {
                    GUI.FocusControl(null);
                    showMapSelector = false;
                    LoadMapIndex(i);
                }
            }

            GUI.backgroundColor = new Color(0.45f, 0.48f, 0.52f, 1f);
            if (GUI.Button(new Rect(x + (w - 96f) * 0.5f, y + h - 30f, 96f, 22f), "ĐÓNG [M]", s_btnStyle))
            {
                GUI.FocusControl(null);
                showMapSelector = false;
                GameAudioManager.PlayUiClose();
            }
            GUI.backgroundColor = Color.white;
            ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
