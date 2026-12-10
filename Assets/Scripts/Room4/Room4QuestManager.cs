using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Quản lý chuỗi 4 nhiệm vụ cốt truyện Map 4 (QUEST_MAIN_MAP4 - ROOM_04_SPIDER_NEST):
    /// 1. MS_ROOM4_COLLECT_MATERIALS: Thu thập 2 poison_thorn, 2 spider_silk, 1 long_bone.
    /// 2. MS_ROOM4_CRAFT_SPEAR: Chế tạo Giáo Gai Độc (poison_thorn_spear).
    /// 3. MS_ROOM4_DEFEAT_SPIDER: Tiêu diệt Nhện Khổng Lồ (Mini-Boss Spider_Boss).
    /// 4. MS_ROOM4_BURN_WEBS: Giải Puzzle Slider đốt phá kén nhện mở cửa sang Map 5.
    /// </summary>
    public class Room4QuestManager : MonoBehaviour
    {
        public static Room4QuestManager Instance { get; private set; }

        [Header("Trạng Thái 4 Nhiệm Vụ (QUEST_MAIN_MAP4)")]
        public bool mission1MaterialsDone = false;
        private int webMaterialsTargetTotal = 5;
        private string webMaterialsTitle = "1. Nguyên liệu Giáo Gai Độc";
        private string webCraftTitle = "2. Chế tạo Giáo Gai Độc [C]";
        private string webSpiderTitle = "3. Hạ Nhện Khổng Lồ (Mini-Boss)";
        private string webBurnTitle = "4. Đốt phá Kén Nhện (Nút [F] Đuốc)";
        public bool mission2CraftSpearDone = false;
        public bool mission3DefeatSpiderDone = false;
        public bool mission4BurnWebsDone = false;
        private bool m1ForcedByWeb = false;
        private bool m2ForcedByWeb = false;
        private bool m3ForcedByWeb = false;
        private bool m4ForcedByWeb = false;

        private int thornCount = 0;
        private int silkCount = 0;
        private int boneCount = 0;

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
            SpiderBossAI.OnSpiderBossDefeated += HandleBossDefeated;
            WebBarrier.OnWebBarrierBurned += HandleWebBarrierBurned;
            ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
        }

        private void OnDisable()
        {
            SpiderBossAI.OnSpiderBossDefeated -= HandleBossDefeated;
            WebBarrier.OnWebBarrierBurned -= HandleWebBarrierBurned;
            ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
        }

        private void Start()
        {
            ApplyWebQuestOverrides();
            ReplaceRoom4PoisonThornModels();
            ShowToast("MAP 4: KHU NUÔI CẤY & TỔ NHỆN — Thu thập nguyên liệu chế tạo Giáo Gai Độc!");
        }

        public void ApplyWebQuestOverrides()
        {
            bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP4");
            bool canShowLiveToast = Time.timeSinceLevelLoad > 0.6f;

            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride("MS_ROOM4_COLLECT_MATERIALS", out string t1, out int c1))
            {
                if (c1 > 0) webMaterialsTargetTotal = Mathf.Clamp(c1, 1, 99);
                if (!string.IsNullOrEmpty(t1)) webMaterialsTitle = "1. " + t1;
            }
            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride("MS_ROOM4_CRAFT_SPEAR", out string t2, out _) && !string.IsNullOrEmpty(t2))
                webCraftTitle = "2. " + t2;
            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride("MS_ROOM4_DEFEAT_SPIDER", out string t3, out _) && !string.IsNullOrEmpty(t3))
                webSpiderTitle = "3. " + t3;
            if (ProjectShrink.Quests.WebQuestSyncManager.TryGetMissionOverride("MS_ROOM4_BURN_WEBS", out string t4, out _) && !string.IsNullOrEmpty(t4))
                webBurnTitle = "4. " + t4;

            bool f1 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM4_COLLECT_MATERIALS");
            if (f1)
            {
                bool newly = !mission1MaterialsDone;
                m1ForcedByWeb = true;
                mission1MaterialsDone = true;
                if (newly && canShowLiveToast) { GameAudioManager.PlayMissionComplete(); ShowToast("✅ Hoàn thành nhiệm vụ 1: Đã đủ nguyên liệu Giáo Gai Độc!"); }
            }
            else if (m1ForcedByWeb) { m1ForcedByWeb = false; mission1MaterialsDone = false; }

            bool f2 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM4_CRAFT_SPEAR");
            if (f2)
            {
                bool newly = !mission2CraftSpearDone;
                m2ForcedByWeb = true;
                mission1MaterialsDone = true;
                mission2CraftSpearDone = true;
                if (InventoryManager.Instance != null
                    && !InventoryManager.Instance.HasItem("poison_thorn_spear", 1)
                    && !InventoryManager.Instance.isSpearEquipped)
                {
                    InventoryManager.Instance.AddItemById("poison_thorn_spear", 1);
                }
                if (newly && canShowLiveToast) { GameAudioManager.PlayMissionComplete(); ShowToast("✅ Hoàn thành nhiệm vụ 2: Đã có Giáo Gai Độc! Hãy tiêu diệt Nhện Khổng Lồ!"); }
            }
            else if (m2ForcedByWeb) { m2ForcedByWeb = false; mission2CraftSpearDone = false; }

            bool f3 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM4_DEFEAT_SPIDER");
            if (f3)
            {
                bool newly = !mission3DefeatSpiderDone;
                m3ForcedByWeb = true;
                mission3DefeatSpiderDone = true;
                foreach (SpiderBossAI boss in FindObjectsByType<SpiderBossAI>(FindObjectsSortMode.None))
                {
                    if (boss != null) boss.gameObject.SetActive(false);
                }
                foreach (WebBarrier wb in FindObjectsByType<WebBarrier>(FindObjectsSortMode.None))
                {
                    if (wb != null) wb.ForceUnlockAfterBoss();
                }
                if (newly && canShowLiveToast) { GameAudioManager.PlayMissionComplete(); ShowToast("✅ Hoàn thành nhiệm vụ 3: Đã hạ Nhện Khổng Lồ! Kén nhện cuối phòng đã mở khóa!"); }
            }
            else if (m3ForcedByWeb)
            {
                m3ForcedByWeb = false;
                mission3DefeatSpiderDone = false;
                foreach (SpiderBossAI boss in FindObjectsByType<SpiderBossAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (boss != null && boss.gameObject.scene == gameObject.scene) boss.gameObject.SetActive(true);
                }
            }

            bool f4 = wholeMapForced || ProjectShrink.Quests.WebQuestSyncManager.IsMissionForceCompleted("MS_ROOM4_BURN_WEBS");
            if (f4)
            {
                bool newly = !mission4BurnWebsDone;
                m4ForcedByWeb = true;
                mission4BurnWebsDone = true;
                foreach (WebBarrier wb in FindObjectsByType<WebBarrier>(FindObjectsSortMode.None))
                {
                    if (wb != null) wb.ForceBurnImmediate();
                }
                if (newly && canShowLiveToast) { GameAudioManager.PlayMapVictory(); ShowToast("🏆 HOÀN THÀNH MAP 4! Kén nhện đã cháy rụi — Lối sang Map 5 đã mở!"); }
            }
            else if (m4ForcedByWeb) { m4ForcedByWeb = false; mission4BurnWebsDone = false; }
        }

        private void ReplaceRoom4PoisonThornModels()
        {
            ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                ItemPickup p = pickups[i];
                if (p == null || p.itemType != ItemPickup.ItemType.PoisonThorn) continue;

                MeshRenderer ownMr = p.GetComponent<MeshRenderer>();
                if (ownMr != null) ownMr.enabled = false;
                for (int c = p.transform.childCount - 1; c >= 0; c--)
                {
                    Destroy(p.transform.GetChild(c).gameObject);
                }

                GameObject visual = ItemModelFactory.Build("poison_thorn");
                if (visual != null)
                {
                    Vector3 restEuler;
                    float worldSize;
                    ItemModelFactory.GetWorldPose("poison_thorn", out restEuler, out worldSize);
                    p.transform.localScale = Vector3.one;
                    p.preserveCustomScale = true;

                    visual.name = "PoisonThorn_StandardModel";
                    visual.transform.SetParent(p.transform, false);
                    visual.transform.localPosition = new Vector3(0f, worldSize * 0.12f, 0f);
                    visual.transform.localRotation = Quaternion.Euler(restEuler);
                    visual.transform.localScale = Vector3.one * worldSize;
                }
            }
        }

        private void Update()
        {
            UpdateInventoryMissions();
        }

        private void UpdateInventoryMissions()
        {
            InventoryManager inv = InventoryManager.Instance;
            if (inv == null) return;

            int thorns = 0;
            int silks = 0;
            int bones = 0;
            bool hasSpear = inv.isSpearEquipped;

            if (inv.items != null)
            {
                for (int i = 0; i < inv.items.Count; i++)
                {
                    var slot = inv.items[i];
                    if (slot == null || string.IsNullOrEmpty(slot.itemId)) continue;
                    string id = slot.itemId.ToLowerInvariant();
                    if (id == "poison_thorn") thorns += slot.quantity;
                    else if (id == "spider_silk") silks += slot.quantity;
                    else if (id == "long_bone") bones += slot.quantity;
                    else if (id == "poison_thorn_spear" && slot.quantity > 0) hasSpear = true;
                }
            }

            thornCount = thorns;
            silkCount = silks;
            boneCount = bones;

            bool matsEnough = webMaterialsTargetTotal == 5
                ? (thorns >= 2 && silks >= 2 && bones >= 1)
                : ((thorns + silks + bones) >= webMaterialsTargetTotal);

            if (!mission1MaterialsDone && (hasSpear || matsEnough))
            {
                mission1MaterialsDone = true;
                Debug.Log("✅ [QUEST_MAIN_MAP4] Hoàn thành MS_ROOM4_COLLECT_MATERIALS!");
                ShowToast("✔ Đã đủ nguyên liệu! Nhấn [C] mở Bàn Chế Tạo để làm Giáo Gai Độc.");
            }

            if (!mission2CraftSpearDone && hasSpear)
            {
                mission1MaterialsDone = true;
                mission2CraftSpearDone = true;
                Debug.Log("✅ [QUEST_MAIN_MAP4] Hoàn thành MS_ROOM4_CRAFT_SPEAR!");
                ShowToast("✔ Đã chế tạo Giáo Gai Độc (+25 DMG)! Tiến vào giữa phòng tiêu diệt Nhện Khổng Lồ!");
            }
        }

        private void HandleBossDefeated(SpiderBossAI boss)
        {
            if (mission3DefeatSpiderDone) return;
            mission3DefeatSpiderDone = true;
            Debug.Log("✅ [QUEST_MAIN_MAP4] Hoàn thành MS_ROOM4_DEFEAT_SPIDER!");
            ShowToast("✔ Đã hạ Nhện Khổng Lồ! Tiến tới Kén Nhện cuối phòng nhấn [E] để đốt phá!");
        }

        private void HandleWebBarrierBurned()
        {
            if (mission4BurnWebsDone) return;
            mission4BurnWebsDone = true;
            Debug.Log("🏆 [QUEST_MAIN_MAP4] Hoàn thành MS_ROOM4_BURN_WEBS — Cửa sang Map 5 đã mở!");
            ShowToast("🏆 HOÀN THÀNH MAP 4! Kén nhện đã cháy rụi — Lối sang Map 5 đã mở!");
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
            s_headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft
            };
            s_itemStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            s_toastStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 16,
                alignment = TextAnchor.MiddleCenter
            };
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

            int doneCount = (mission1MaterialsDone ? 1 : 0) + (mission2CraftSpearDone ? 1 : 0)
                          + (mission3DefeatSpiderDone ? 1 : 0) + (mission4BurnWebsDone ? 1 : 0);
            int incompleteCount = 4 - doneCount;

            if (incompleteCount > 0)
            {
                if (showTracker)
                {
                    float contentH = (!mission1MaterialsDone ? 40f : 0f)
                                   + (!mission2CraftSpearDone ? 30f : 0f)
                                   + (!mission3DefeatSpiderDone ? 30f : 0f)
                                   + (!mission4BurnWebsDone ? 30f : 0f);
                    float boxW = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
                    float boxH = 38f + contentH + 26f;
                    float boxX = vW - boxW - 12f;
                    float boxY = 10f;

                    ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(boxX, boxY, boxW, boxH), ProjectShrink.UI.GameHudTheme.AccentEmerald, 0.88f);

                    GUI.Label(new Rect(boxX + 10f, boxY + 6f, boxW - 50f, 20f), $"NHIỆM VỤ MAP 4 ({doneCount}/4)", ProjectShrink.UI.GameHudTheme.HeaderStyle);
                    if (GUI.Button(new Rect(boxX + boxW - 34f, boxY + 6f, 28f, 18f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        showTracker = false;
                    }

                    ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(boxX + 10f, boxY + 29f, boxW - 18f, 5f), doneCount / 4f, ProjectShrink.UI.GameHudTheme.AccentEmerald);

                    float rowY = boxY + 38f;
                    if (!mission1MaterialsDone)
                    {
                        string matDetail = webMaterialsTargetTotal == 5
                            ? $"Gai ({Mathf.Min(thornCount, 2)}/2) • Tơ ({Mathf.Min(silkCount, 2)}/2) • Xương ({Mathf.Min(boneCount, 1)}/1)"
                            : $"Đã thu ({Mathf.Min(thornCount + silkCount + boneCount, webMaterialsTargetTotal)}/{webMaterialsTargetTotal}) • Gai {thornCount} • Tơ {silkCount} • Xương {boneCount}";
                        DrawMissionRow(
                            boxX, rowY, boxW, 38f,
                            false,
                            true,
                            $"{webMaterialsTitle}\n   {matDetail}"
                        );
                        rowY += 40f;
                    }

                    if (!mission2CraftSpearDone)
                    {
                        DrawMissionRow(
                            boxX, rowY, boxW, 28f,
                            false,
                            mission1MaterialsDone,
                            webCraftTitle
                        );
                        rowY += 30f;
                    }

                    if (!mission3DefeatSpiderDone)
                    {
                        DrawMissionRow(
                            boxX, rowY, boxW, 28f,
                            false,
                            mission1MaterialsDone && mission2CraftSpearDone,
                            webSpiderTitle
                        );
                        rowY += 30f;
                    }

                    if (!mission4BurnWebsDone)
                    {
                        DrawMissionRow(
                            boxX, rowY, boxW, 28f,
                            false,
                            mission1MaterialsDone && mission2CraftSpearDone && mission3DefeatSpiderDone,
                            webBurnTitle
                        );
                    }

                    GUI.Label(new Rect(boxX + 10f, boxY + boxH - 22f, boxW - 18f, 18f), "[O] Ẩn/Hiện nhiệm vụ", ProjectShrink.UI.GameHudTheme.FooterStyle);
                }
                else
                {
                    Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, 10f, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                    ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentEmerald, 0.86f);
                    if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 4 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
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
