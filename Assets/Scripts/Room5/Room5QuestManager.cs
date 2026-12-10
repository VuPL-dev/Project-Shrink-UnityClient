using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Quản lý chuỗi 4 nhiệm vụ TUẦN TỰ chặt chẽ của Map 5 (QUEST_MAIN_MAP5 - ROOM_05_SECURITY_HALL):
    /// 1. MS_ROOM5_DISABLE_LASER_1: Vượt hành lang laser tầng 1 (chỉnh 3 kênh tần số tắt Laser tầng 1).
    ///    -> Xong NV1 mới cho Ống Tiêm của NV2 xuất hiện NGẪU NHIÊN trên bản đồ (tránh vật cản).
    /// 2. MS_ROOM5_CRAFT_HEAL: Nhặt Ống Tiêm Hồi Máu vừa xuất hiện ngẫu nhiên.
    ///    -> Xong NV2 mới cho 5 con quái (3 Ant + 2 Beetle) của NV3 xuất hiện!
    /// 3. MS_ROOM5_CLEAR_GUARDS: Hạ sạch 3 Ant + 2 Beetle.
    ///    -> Giết xong toàn bộ quái mới mở khóa bàn điều khiển NV4!
    /// 4. MS_ROOM5_OVERRIDE_SECURITY: Hack trạm an ninh trung tâm (Ma trận 3x3) tắt sạch Laser & mở cửa Map 6.
    /// </summary>
    public class Room5QuestManager : MonoBehaviour
    {
        public static Room5QuestManager Instance { get; private set; }

        [Header("Trạng Thái 4 Nhiệm Vụ (QUEST_MAIN_MAP5)")]
        public bool mission1Laser1Done = false;
        public bool mission2HealReadyDone = false;
        public bool mission3GuardsDone = false;
        public bool mission4OverrideDone = false;

        [Header("Tham Chiếu Đối Tượng Map 5")]
        public List<Room5LaserBeam> group1Lasers = new List<Room5LaserBeam>();
        public List<Room5LaserBeam> group2ExitLasers = new List<Room5LaserBeam>();
        public List<Room5LightScanner> lightScanners = new List<Room5LightScanner>();
        public List<EnemyAI> antGuards = new List<EnemyAI>();
        public List<EnemyAI> beetleGuards = new List<EnemyAI>();
        public GameObject exitDoorPortalIndicator;

        private readonly List<GameObject> mission2Syringes = new List<GameObject>();
        private Room5ObstacleBlocker obstacleBlocker;
        private bool mission2Spawned = false;
        private bool mission3GuardsSpawned = false;
        private int syringeBaselineCount = 0;

        private int antsKilled = 0;
        private int beetlesKilled = 0;
        private int pickedSyringesInM2 = 0;

        private string toastMessage = "";
        private float toastEndTime = -10f;

        private static GUIStyle s_headerStyle;
        private static GUIStyle s_itemStyle;
        private static GUIStyle s_toastStyle;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
        }

        private void OnDisable()
        {
            ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
        }

        private int guardsTargetOverride = -1;
        private bool m1ForcedByWeb = false;
        private bool m2ForcedByWeb = false;
        private bool m3ForcedByWeb = false;
        private bool m4ForcedByWeb = false;

        private void ApplyWebQuestOverrides()
        {
            bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP5");
            bool canShowLiveToast = Time.timeSinceLevelLoad > 0.6f;

            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride("MS_ROOM5_CLEAR_GUARDS", out _, out int count) && count > 0)
            {
                guardsTargetOverride = count;
            }

            bool f1 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM5_DISABLE_LASER_1");
            if (f1)
            {
                m1ForcedByWeb = true;
                if (!mission1Laser1Done) NotifyLaser1Disabled();
            }
            else if (m1ForcedByWeb)
            {
                m1ForcedByWeb = false;
                mission1Laser1Done = false;
            }

            bool f2 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM5_CRAFT_HEAL");
            if (f2)
            {
                bool newly = !mission2HealReadyDone;
                m2ForcedByWeb = true;
                mission2HealReadyDone = true;
                pickedSyringesInM2 = 1;
                for (int i = 0; i < mission2Syringes.Count; i++)
                {
                    if (mission2Syringes[i] != null) mission2Syringes[i].SetActive(false);
                }
                SpawnMission3Guards();
                if (newly && canShowLiveToast)
                {
                    GameAudioManager.PlayMissionComplete();
                    ShowToast("✅ Hoàn thành nhiệm vụ 2: Đã thu thập Ống Tiêm!");
                }
            }
            else if (m2ForcedByWeb)
            {
                m2ForcedByWeb = false;
                mission2HealReadyDone = false;
                pickedSyringesInM2 = 0;
            }

            bool f3 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM5_CLEAR_GUARDS");
            if (f3)
            {
                bool newly = !mission3GuardsDone;
                m3ForcedByWeb = true;
                mission3GuardsDone = true;
                SetGuardsActive(false);
                if (newly && canShowLiveToast)
                {
                    GameAudioManager.PlayMissionComplete();
                    ShowToast("✅ Hoàn thành nhiệm vụ 3: Đã hạ sạch quái bảo vệ! Trạm trung tâm đã mở khóa!");
                }
            }
            else if (m3ForcedByWeb)
            {
                m3ForcedByWeb = false;
                mission3GuardsDone = false;
                SetGuardsActive(true);
            }

            bool f4 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM5_OVERRIDE_SECURITY");
            if (f4)
            {
                m4ForcedByWeb = true;
                if (!mission4OverrideDone) NotifyMainSecurityOverridden();
            }
            else if (m4ForcedByWeb)
            {
                m4ForcedByWeb = false;
                mission4OverrideDone = false;
            }
        }

        private void Start()
        {
            obstacleBlocker = GetComponent<Room5ObstacleBlocker>();
            if (obstacleBlocker == null)
            {
                obstacleBlocker = gameObject.AddComponent<Room5ObstacleBlocker>();
            }

            if (exitDoorPortalIndicator != null) exitDoorPortalIndicator.SetActive(false);

            // 1. Tìm & ẨN toàn bộ Ống Tiêm của Nhiệm vụ 2 (chỉ xuất hiện sau khi xong Nhiệm vụ 1)
            CacheAndHideMission2Syringes();

            // 2. Spawn sẵn quái bảo vệ theo cấu hình Web để người chơi nhìn thấy quái ngay khi vào Map 5 (A3)
            SetGuardsActive(true);
            mission3GuardsSpawned = true;

            ApplyWebQuestOverrides();

            if (!mission4OverrideDone)
            {
                ShowToast("MAP 5: PHÒNG AN NINH — Hãy hoàn thành Nhiệm vụ 1: Chỉnh 3 tần số tắt Laser tầng 1!");
            }
        }

        private void CacheAndHideMission2Syringes()
        {
            mission2Syringes.Clear();
            GameObject m2Root = GameObject.Find("Mission2_MedicalSupplies");
            if (m2Root != null)
            {
                foreach (Transform child in m2Root.transform)
                {
                    if (child != null)
                    {
                        mission2Syringes.Add(child.gameObject);
                        child.gameObject.SetActive(false);
                    }
                }
            }
            else
            {
                foreach (ItemPickup ip in FindObjectsByType<ItemPickup>(FindObjectsSortMode.None))
                {
                    if (ip != null && ip.itemType == ItemPickup.ItemType.Health)
                    {
                        mission2Syringes.Add(ip.gameObject);
                        ip.gameObject.SetActive(false);
                    }
                }
            }
        }

        private void SetGuardsActive(bool active)
        {
            for (int i = 0; i < antGuards.Count; i++)
            {
                if (antGuards[i] != null) antGuards[i].gameObject.SetActive(active);
            }
            for (int i = 0; i < beetleGuards.Count; i++)
            {
                if (beetleGuards[i] != null) beetleGuards[i].gameObject.SetActive(active);
            }
        }

        private void SpawnMission2SyringesRandomly()
        {
            if (mission2Spawned) return;
            mission2Spawned = true;
            syringeBaselineCount = GetCurrentInventoryHealCount();

            // Lấy vùng sàn đi được thực tế từ PlayerController (thu vào trong tường 0.28m để không bao giờ rớt ra rìa/ngoài map)
            float minX = -0.55f, maxX = 0.55f, minZ = -0.30f, maxZ = 0.30f, floorY = 0.14f;
            PlayerController pc = PlayerController.Instance ?? FindFirstObjectByType<PlayerController>();
            Vector3 playerPos = pc != null ? pc.transform.position : Vector3.zero;
            if (pc != null)
            {
                floorY = pc.groundY;
                float margin = 0.28f;
                if (pc.maxX > pc.minX + margin * 2f)
                {
                    minX = pc.minX + margin;
                    maxX = pc.maxX - margin;
                }
                if (pc.maxZ > pc.minZ + margin * 2f)
                {
                    minZ = pc.minZ + margin;
                    maxZ = pc.maxZ - margin;
                }
            }

            for (int i = 0; i < mission2Syringes.Count; i++)
            {
                GameObject syr = mission2Syringes[i];
                if (syr == null) continue;

                Vector3 randPos = FindSafeRandomFloorPoint(minX, maxX, minZ, maxZ, floorY + 0.025f, playerPos);
                syr.transform.position = randPos;
                syr.SetActive(true);
                ItemPickup pickup = syr.GetComponent<ItemPickup>();
                if (pickup != null)
                {
                    pickup.RefreshBasePosition(randPos);
                }
                Debug.Log($"💉 [MAP 5 - NV2] Ống tiêm #{i + 1} xuất hiện ngẫu nhiên trong sàn tại {randPos}");
            }
        }

        private Vector3 FindSafeRandomFloorPoint(float minX, float maxX, float minZ, float maxZ, float y, Vector3 avoidPos)
        {
            Vector3 best = new Vector3((minX + maxX) * 0.5f, y, (minZ + maxZ) * 0.5f);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float rx = Random.Range(minX, maxX);
                float rz = Random.Range(minZ, maxZ);
                Vector3 candidate = new Vector3(rx, y, rz);

                // Không đặt quá sát ngay dưới chân nhân vật
                float dx = rx - avoidPos.x;
                float dz = rz - avoidPos.z;
                if (dx * dx + dz * dz < 0.20f * 0.20f) continue;

                // Kiểm tra phải có mặt sàn thật bên dưới (tránh rơi ra ngoài map)
                if (!Physics.Raycast(new Vector3(rx, y + 0.25f, rz), Vector3.down, 0.55f)) continue;

                if (obstacleBlocker == null || obstacleBlocker.IsPositionClear(candidate, 0.10f))
                {
                    return candidate;
                }
            }
            return best;
        }

        private int GetCurrentInventoryHealCount()
        {
            InventoryManager inv = InventoryManager.Instance;
            if (inv == null || inv.items == null) return 0;

            int total = 0;
            for (int i = 0; i < inv.items.Count; i++)
            {
                var slot = inv.items[i];
                if (slot == null || string.IsNullOrEmpty(slot.itemId)) continue;
                string id = slot.itemId.ToLowerInvariant();
                if (id.Contains("syringe") || id == "health_syringe" || id.Contains("bandage"))
                    total += slot.quantity;
            }
            return total;
        }

        private void Update()
        {
            if (mission1Laser1Done && mission2Spawned && !mission2HealReadyDone)
            {
                UpdateHealMission();
            }

            if (mission2HealReadyDone && mission3GuardsSpawned && !mission3GuardsDone)
            {
                UpdateGuardsMission();
            }
        }

        private void UpdateHealMission()
        {
            // Đếm số ống tiêm vừa spawn ở NV2 đã được người chơi nhặt (bị Destroy hoặc SetActive(false))
            int picked = 0;
            for (int i = 0; i < mission2Syringes.Count; i++)
            {
                if (mission2Syringes[i] == null || !mission2Syringes[i].activeInHierarchy)
                    picked++;
            }

            int invGain = Mathf.Max(0, GetCurrentInventoryHealCount() - syringeBaselineCount);
            pickedSyringesInM2 = Mathf.Max(picked, invGain);

            if (pickedSyringesInM2 >= 1)
            {
                mission2HealReadyDone = true;
                GameAudioManager.PlayMissionComplete();
                SpawnMission3Guards();
                Debug.Log("✅ [QUEST_MAIN_MAP5] Hoàn thành MS_ROOM5_CRAFT_HEAL! Đang triệu hồi 3 Ant + 2 Beetle...");
                ShowToast("✔ Đã nhặt Ống Tiêm! CẢNH BÁO: 3 Kiến Ant & 2 Bọ Beetle đã xuất hiện — hãy tiêu diệt hết!");
            }
        }

        private void SpawnMission3Guards()
        {
            if (mission3GuardsSpawned) return;
            mission3GuardsSpawned = true;
            SetGuardsActive(true);
            SnapGuardsOntoFloor();
        }

        private void SnapGuardsOntoFloor()
        {
            PlayerController pc = PlayerController.Instance ?? FindFirstObjectByType<PlayerController>();
            float floorY = pc != null ? pc.groundY : 0.14f;

            SnapEnemyListOntoFloor(antGuards, floorY);
            SnapEnemyListOntoFloor(beetleGuards, floorY);
        }

        private void SnapEnemyListOntoFloor(List<EnemyAI> list, float floorY)
        {
            for (int i = 0; i < list.Count; i++)
            {
                EnemyAI e = list[i];
                if (e == null) continue;

                // Đảm bảo giữ đúng kích cỡ và đặt chân quái nằm sát trên mặt sàn (không bị chìm nửa thân xuống sàn)
                Renderer[] rs = e.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    for (int r = 1; r < rs.Length; r++)
                    {
                        if (rs[r] != null) b.Encapsulate(rs[r].bounds);
                    }
                    float lift = (floorY - b.min.y) + 0.004f;
                    if (Mathf.Abs(lift) > 0.001f)
                    {
                        Vector3 pos = e.transform.position;
                        pos.y += lift;
                        e.transform.position = pos;
                    }
                }
                else
                {
                    Vector3 pos = e.transform.position;
                    pos.y = floorY + 0.005f;
                    e.transform.position = pos;
                }

                e.territoryCenter = e.transform.position;
                e.RebuildWaypoints();
            }
        }

        private void UpdateGuardsMission()
        {
            int deadAnts = 0;
            for (int i = 0; i < antGuards.Count; i++)
            {
                EnemyAI e = antGuards[i];
                if (e == null || e.currentHealth <= 0f || e.CurrentState == EnemyAI.EnemyState.Dead)
                    deadAnts++;
            }

            int deadBeetles = 0;
            for (int i = 0; i < beetleGuards.Count; i++)
            {
                EnemyAI e = beetleGuards[i];
                if (e == null || e.currentHealth <= 0f || e.CurrentState == EnemyAI.EnemyState.Dead)
                    deadBeetles++;
            }

            antsKilled = deadAnts;
            beetlesKilled = deadBeetles;

            int totalAvailableGuards = antGuards.Count + beetleGuards.Count;
            int requiredGuards = guardsTargetOverride > 0
                ? Mathf.Clamp(guardsTargetOverride, 1, Mathf.Max(1, totalAvailableGuards))
                : totalAvailableGuards;

            if (totalAvailableGuards > 0 && (deadAnts + deadBeetles) >= requiredGuards)
            {
                mission3GuardsDone = true;
                GameAudioManager.PlayMissionComplete();
                Debug.Log("✅ [QUEST_MAIN_MAP5] Hoàn thành MS_ROOM5_CLEAR_GUARDS!");
                ShowToast("✔ Đã hoàn thành nhiệm vụ diệt quái bảo vệ! Tới trước Bàn Điều Khiển Trung Tâm nhấn [E] để Hack!");
            }
        }

        public void NotifyLaser1Disabled()
        {
            if (mission1Laser1Done) return;
            mission1Laser1Done = true;

            for (int i = 0; i < group1Lasers.Count; i++)
            {
                if (group1Lasers[i] != null) group1Lasers[i].DisableLaser();
            }

            foreach (Room5LaserBeam beam in FindObjectsByType<Room5LaserBeam>(FindObjectsSortMode.None))
            {
                if (beam != null && beam.laserGroupId == 1) beam.DisableLaser();
            }

            // Chỉ sau khi xong NV1 mới cho Ống Tiêm NV2 xuất hiện ngẫu nhiên trên bản đồ!
            SpawnMission2SyringesRandomly();
            GameAudioManager.PlayMissionComplete();

            Debug.Log("✅ [QUEST_MAIN_MAP5] Hoàn thành MS_ROOM5_DISABLE_LASER_1!");
            ShowToast("✔ Đã tắt Laser Tầng 1! Ống Tiêm Hồi Máu đã xuất hiện ngẫu nhiên trên bản đồ — hãy đi tìm nhặt!");
        }

        public void NotifyMainSecurityOverridden()
        {
            if (mission4OverrideDone) return;
            mission4OverrideDone = true;

            for (int i = 0; i < group1Lasers.Count; i++)
                if (group1Lasers[i] != null) group1Lasers[i].DisableLaser();

            for (int i = 0; i < group2ExitLasers.Count; i++)
                if (group2ExitLasers[i] != null) group2ExitLasers[i].DisableLaser();

            foreach (Room5LaserBeam beam in FindObjectsByType<Room5LaserBeam>(FindObjectsSortMode.None))
            {
                if (beam != null) beam.DisableLaser();
            }

            foreach (Room5LightScanner scanner in FindObjectsByType<Room5LightScanner>(FindObjectsSortMode.None))
            {
                if (scanner != null) scanner.DisableScanner();
            }

            if (exitDoorPortalIndicator != null) exitDoorPortalIndicator.SetActive(true);

            Debug.Log("🏆 [QUEST_MAIN_MAP5] Hoàn thành MS_ROOM5_OVERRIDE_SECURITY — Toàn bộ Laser đỏ đã biến mất & Cửa sang Map 6 đã mở!");
            ShowToast("🏆 HOÀN THÀNH MAP 5! Toàn bộ Laser & Báo động đã tắt — Cửa sang Map 6 đã mở!");
        }

        private void ShowToast(string msg)
        {
            toastMessage = msg;
            toastEndTime = -10f;
            ItemPickup.ShowToast(msg);
        }

        private void EnsureStyles()
        {
            if (s_headerStyle != null) return;
            s_headerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 15, alignment = TextAnchor.MiddleLeft };
            s_itemStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13, wordWrap = true, alignment = TextAnchor.UpperLeft };
            s_toastStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 15, alignment = TextAnchor.MiddleCenter };
        }

        private bool showTracker = true;

        private void OnGUI()
        {
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
            if ((ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
                || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
                || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
                || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen) return;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.O)
            {
                showTracker = !showTracker;
            }

            Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

            int doneCount = (mission1Laser1Done ? 1 : 0) + (mission2HealReadyDone ? 1 : 0)
                          + (mission3GuardsDone ? 1 : 0) + (mission4OverrideDone ? 1 : 0);
            int incompleteCount = 4 - doneCount;

            if (incompleteCount > 0)
            {
                if (showTracker)
                {
                    float contentH = (!mission1Laser1Done ? 32f : 0f)
                                   + (!mission2HealReadyDone ? 32f : 0f)
                                   + (!mission3GuardsDone ? 40f : 0f)
                                   + (!mission4OverrideDone ? 32f : 0f);
                    float boxW = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
                    float boxH = 38f + contentH + 24f;
                    float boxX = vW - boxW - 12f;
                    float boxY = 10f;

                    ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(boxX, boxY, boxW, boxH), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.88f);

                    GUI.Label(new Rect(boxX + 10f, boxY + 6f, boxW - 50f, 20f), $"NHIỆM VỤ MAP 5 ({doneCount}/4)", ProjectShrink.UI.GameHudTheme.HeaderStyle);
                    if (GUI.Button(new Rect(boxX + boxW - 34f, boxY + 6f, 28f, 18f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        showTracker = false;
                    }

                    ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(boxX + 10f, boxY + 29f, boxW - 18f, 5f), doneCount / 4f, ProjectShrink.UI.GameHudTheme.AccentEmerald);

                    float rowY = boxY + 38f;
                    if (!mission1Laser1Done)
                    {
                        DrawMissionRow(boxX, rowY, boxW, 30f, false, true,
                            "1. Tắt Laser tầng 1 (Chỉnh 3 tần số [E])");
                        rowY += 32f;
                    }

                    if (!mission2HealReadyDone)
                    {
                        string m2Text = mission1Laser1Done
                            ? $"2. Tìm & nhặt Ống Tiêm ngẫu nhiên ({Mathf.Min(pickedSyringesInM2, 1)}/1)"
                            : "2. [Chờ xong NV 1] Tìm vật tư y tế";
                        DrawMissionRow(boxX, rowY, boxW, 30f, false, mission1Laser1Done, m2Text);
                        rowY += 32f;
                    }

                    if (!mission3GuardsDone)
                    {
                        int antTotal = Mathf.Max(3, antGuards.Count);
                        int beetleTotal = Mathf.Max(2, beetleGuards.Count);
                        string m3Text = (mission1Laser1Done && mission2HealReadyDone)
                            ? $"3. Hạ côn trùng tuần tra trạm chính\n   Ant ({antsKilled}/{antTotal}) • Beetle ({beetlesKilled}/{beetleTotal})"
                            : "3. [Chờ xong NV 2] Hạ 3 Ant + 2 Beetle";
                        DrawMissionRow(boxX, rowY, boxW, 38f, false, mission1Laser1Done && mission2HealReadyDone, m3Text);
                        rowY += 40f;
                    }

                    if (!mission4OverrideDone)
                    {
                        string m4Text = (mission1Laser1Done && mission2HealReadyDone && mission3GuardsDone)
                            ? "4. Hack trạm trung tâm (Ma trận 3x3 [E])"
                            : "4. [Chờ giết hết quái] Hack trạm chính";
                        DrawMissionRow(boxX, rowY, boxW, 30f, false, mission1Laser1Done && mission2HealReadyDone && mission3GuardsDone, m4Text);
                    }

                    GUI.Label(new Rect(boxX + 10f, boxY + boxH - 22f, boxW - 18f, 18f), "[O] Ẩn/Hiện nhiệm vụ", ProjectShrink.UI.GameHudTheme.FooterStyle);
                }
                else
                {
                    Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, 10f, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                    ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
                    if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 5 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        showTracker = true;
                    }
                }
            }

            ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawMissionRow(float boxX, float y, float boxW, float h, bool isDone, bool isActive, string text)
        {
            if (isActive)
            {
                ProjectShrink.UI.GameHudTheme.DrawActiveRowHighlight(new Rect(boxX + 6f, y, boxW - 12f, h));
            }
            string prefix = isDone ? "✔ " : (isActive ? "▶ " : "• ");
            GUIStyle style = isDone
                ? ProjectShrink.UI.GameHudTheme.TaskDoneStyle
                : (isActive ? ProjectShrink.UI.GameHudTheme.TaskActiveStyle : ProjectShrink.UI.GameHudTheme.TaskLockedStyle);

            GUI.Label(new Rect(boxX + 10f, y, boxW - 16f, h), prefix + text, style);
        }
    }
}
