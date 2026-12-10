using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Quản lý chuỗi nhiệm vụ cốt truyện Map 3: ROOM_03_STORAGE_LAB (Bạn 3)
/// Quest chính: QUEST_MAIN_MAP3 — "Giải Mã Kho Lưu Trữ Hóa Chất"
/// Gồm 4 Mission theo đúng Bảng Kế Hoạch Nhiệm Vụ 7 Map:
/// 1. MS_ROOM3_SURVIVE_AMBUSH (KILL_ENEMY)   : Sống sót qua đợt phục kích (Ant x2 + Beetle x2)
/// 2. MS_ROOM3_CRAFT_GEAR     (COLLECT_ITEM) : Chuẩn bị trang bị leo kệ (backpack x1 hoặc ladder x2)
/// 3. MS_ROOM3_FIND_CLUES     (COLLECT_ITEM) : Tìm 3 Mảnh Ghi Chú Mật Mã (keycard_clue x3)
/// 4. MS_ROOM3_UNLOCK_DOOR    (PUZZLE)       : Giải khóa cửa khu Sinh Học (CodeLock: nhập mã 7492 mở cửa sang Map 4)
/// </summary>
public class Map3QuestManager : MonoBehaviour
{
    public static Map3QuestManager Instance { get; private set; }

    [Serializable]
    public class MissionProgress
    {
        public string missionKey;
        public string title;
        public string missionType;
        public string targetGoal;
        public int currentCount;
        public int targetCount;
        public bool isCompleted;
        public bool forcedByWeb;
    }

    [Header("Thông Tin Map 3 & Quest Chính")]
    public string sceneKey = "ROOM_03_STORAGE_LAB";
    public string questKey = "QUEST_MAIN_MAP3";
    public string questTitle = "MAP 3: PHÒNG KHO HÓA CHẤT & KỆ LƯU TRỮ";
    public string questSubtitle = "Chống trả bầy côn trùng phục kích, leo kệ tìm 3 mảnh mật mã và mở cửa Khu Sinh Học";

    [Header("Danh Sách 4 Nhiệm Vụ Map 3")]
    public List<MissionProgress> missions = new List<MissionProgress>();

    [Header("Trạng Thái Tiến Độ")]
    public bool isQuestCompleted = false;
    public bool showQuestTracker = true;
    public bool showVictoryBanner = false;
    public bool hasCraftedLadderInMap3 = false;
    public int erectedLadderCount = 0;

    private readonly HashSet<int> countedDeadEnemies = new HashSet<int>();
    private readonly List<EnemyAI> trackedAmbushEnemies = new List<EnemyAI>();
    private readonly HashSet<int> collectedClueIndices = new HashSet<int>();

    private string notificationBannerText = "";
    private float notificationBannerTimer = 0f;
    private float pollTimer = 0f;

    private GUIStyle trackerBoxStyle;
    private GUIStyle headerStyle;
    private GUIStyle missionNormalStyle;
    private GUIStyle missionDoneStyle;
    private GUIStyle missionActiveStyle;
    private GUIStyle bannerStyle;
    private GUIStyle hintToggleStyle;
    private GUIStyle openBtnStyle;
    private GUIStyle codeBarStyle;
    private GUIStyle vHeaderStyle;
    private GUIStyle vLeftRowStyle;
    private GUIStyle vRightRowStyle;
    private GUIStyle vRewardStyle;
    private GUIStyle vBtnStyle;
    private Texture2D trackerBgTex;
    private Texture2D bannerBgTex;

    private string BackendBaseUrl => "http://localhost:3000";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        InitializeMissions();
    }

    private void OnEnable()
    {
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced += ApplyWebQuestOverrides;
    }

    private void OnDisable()
    {
        ProjectShrink.Quests.WebQuestSyncManager.OnQuestsSynced -= ApplyWebQuestOverrides;
    }

    private void Start()
    {
        ShowBanner("🎯 BẮT ĐẦU MAP 3: Sống sót qua đợt phục kích & tìm 3 mảnh mật mã (7492)!", 3.0f);
        ApplyWebQuestOverrides();
        StartCoroutine(FetchQuestConfigFromBackend());
    }

    private void ApplyWebQuestOverrides()
    {
        bool wholeMapForced = ProjectShrink.Quests.WebQuestSyncManager.IsQuestForceCompleted("QUEST_MAIN_MAP3");
        bool canShowLiveToast = Time.timeSinceLevelLoad > 0.6f;

        for (int i = 0; i < missions.Count; i++)
        {
            MissionProgress m = missions[i];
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

                if (m.missionKey == "MS_ROOM3_SURVIVE_AMBUSH")
                {
                    for (int e = 0; e < trackedAmbushEnemies.Count; e++)
                    {
                        if (trackedAmbushEnemies[e] != null) trackedAmbushEnemies[e].gameObject.SetActive(false);
                    }
                }
                else if (m.missionKey == "MS_ROOM3_CRAFT_GEAR")
                {
                    hasCraftedLadderInMap3 = true;
                    erectedLadderCount = Mathf.Max(1, erectedLadderCount);
                    if (InventoryManager.Instance != null && !InventoryManager.Instance.HasItem("ladder", 1))
                    {
                        InventoryManager.Instance.AddItemById("ladder", 1);
                    }
                }
                else if (m.missionKey == "MS_ROOM3_FIND_CLUES")
                {
                    collectedClueIndices.Add(1);
                    collectedClueIndices.Add(2);
                    collectedClueIndices.Add(3);
                }
                else if (m.missionKey == "MS_ROOM3_UNLOCK_DOOR")
                {
                    if (CodeLockUI.ActiveKeypad != null && !CodeLockUI.ActiveKeypad.isUnlocked)
                    {
                        CodeLockUI.ActiveKeypad.UnlockSuccess();
                    }
                }

                if (newlyCompleted && canShowLiveToast)
                {
                    GameAudioManager.PlayMissionComplete();
                    ItemPickup.ShowToast($"✅ Hoàn thành nhiệm vụ: {m.title}!");
                    ShowBanner($"✅ Hoàn thành nhiệm vụ: {m.title}!", 3.0f);
                }
            }
            else if (m.forcedByWeb)
            {
                m.forcedByWeb = false;
                m.isCompleted = false;
                m.currentCount = 0;
                isQuestCompleted = false;
                showVictoryBanner = false;
            }

            if (m.currentCount >= m.targetCount) m.isCompleted = true;
        }

        bool allDone = missions.Count > 0;
        for (int i = 0; i < missions.Count; i++)
        {
            if (!missions[i].isCompleted) { allDone = false; break; }
        }

        if ((wholeMapForced || allDone) && !isQuestCompleted)
        {
            isQuestCompleted = true;
            if (CodeLockUI.ActiveKeypad != null && !CodeLockUI.ActiveKeypad.isUnlocked)
            {
                CodeLockUI.ActiveKeypad.UnlockSuccess();
            }
            if (canShowLiveToast)
            {
                showVictoryBanner = true;
            }
        }
    }

    private void InitializeMissions()
    {
        missions.Clear();

        missions.Add(new MissionProgress
        {
            missionKey = "MS_ROOM3_SURVIVE_AMBUSH",
            title = "1. Diệt 2 Kiến & 2 Bọ phục kích",
            missionType = "KILL_ENEMY",
            targetGoal = "Hạ 2 Kiến Đột Biến + 2 Bọ Cánh Cứng dưới sàn kho",
            currentCount = 0,
            targetCount = 4,
            isCompleted = false
        });

        missions.Add(new MissionProgress
        {
            missionKey = "MS_ROOM3_CRAFT_GEAR",
            title = "2. Chế tạo Thang ([C]) & Đặt tại kệ",
            missionType = "COLLECT_ITEM",
            targetGoal = "Bấm [Phím C] chế tạo Thang Leo rồi đem đặt tại Vị Trí Chỉ Định [Phím E]",
            currentCount = 0,
            targetCount = 1,
            isCompleted = false
        });

        missions.Add(new MissionProgress
        {
            missionKey = "MS_ROOM3_FIND_CLUES",
            title = "3. Tìm 3 Mảnh Ghi Chú Mật Mã trên kệ",
            missionType = "COLLECT_ITEM",
            targetGoal = "Leo lên các tầng kệ sắt & bàn máy thu thập 3 Mảnh Ghi Chú",
            currentCount = 0,
            targetCount = 3,
            isCompleted = false
        });

        missions.Add(new MissionProgress
        {
            missionKey = "MS_ROOM3_UNLOCK_DOOR",
            title = "4. Nhập mật mã (7492) mở cửa sang Map 4",
            missionType = "PUZZLE",
            targetGoal = "Mở bảng Keypad cạnh cổng an ninh và nhập mã 7492",
            currentCount = 0,
            targetCount = 1,
            isCompleted = false
        });
    }

    public void RegisterAmbushEnemy(EnemyAI enemy)
    {
        if (enemy != null && !trackedAmbushEnemies.Contains(enemy))
        {
            trackedAmbushEnemies.Add(enemy);
        }
    }

    private void Update()
    {
        if (notificationBannerTimer > 0f)
        {
            notificationBannerTimer -= Time.deltaTime;
        }

        if (InputCompat.GetKeyDown(KeyCode.O))
        {
            showQuestTracker = !showQuestTracker;
            if (showQuestTracker) GameAudioManager.PlayUiOpen();
            else GameAudioManager.PlayUiClose();
        }

        pollTimer += Time.deltaTime;
        if (pollTimer >= 0.35f)
        {
            pollTimer = 0f;
            CheckRealtimeMissionConditions();
        }
    }

    private void CheckRealtimeMissionConditions()
    {
        // 1. Kiểm tra MS_ROOM3_SURVIVE_AMBUSH: Đếm số côn trùng phục kích đã tiêu diệt
        if (missions.Count > 0 && !missions[0].isCompleted)
        {
            for (int i = 0; i < trackedAmbushEnemies.Count; i++)
            {
                EnemyAI e = trackedAmbushEnemies[i];
                if (e == null || e.currentHealth <= 0f)
                {
                    countedDeadEnemies.Add(i);
                }
            }

            int deadCount = countedDeadEnemies.Count;
            if (deadCount > missions[0].currentCount)
            {
                missions[0].currentCount = Mathf.Min(deadCount, missions[0].targetCount);
                if (missions[0].currentCount >= missions[0].targetCount)
                {
                    CompleteMission(0, "⚔️ Đã tiêu diệt toàn bộ 4 côn trùng phục kích (2 Kiến + 2 Bọ)!");
                }
                else
                {
                    ShowBanner($"⚔️ Đã hạ côn trùng phục kích ({missions[0].currentCount}/{missions[0].targetCount})!", 2.5f);
                }
            }
        }

        // 2. Kiểm tra MS_ROOM3_CRAFT_GEAR: Hoàn thành khi người chơi đã tự chế tạo Thang Leo và dựng thang tại Vị Trí Chỉ Định (hoặc đã leo lên kệ cao)
        if (missions.Count > 1 && !missions[1].isCompleted)
        {
            if (erectedLadderCount > 0 || (PlayerController.Instance != null && PlayerController.Instance.transform.position.y > 0.14f))
            {
                CompleteMission(1, "🪜 Đã dựng Thang Leo tại Vị Trí Chỉ Định! Hãy lại gần thang và bấm [Phím Q] để leo lên kệ tìm 3 Mảnh Ghi Chú.");
            }
        }

        // 3. Kiểm tra MS_ROOM3_FIND_CLUES từ Inventory nếu chưa đủ
        if (missions.Count > 2 && !missions[2].isCompleted)
        {
            int count = collectedClueIndices.Count;
            if (count > missions[2].currentCount)
            {
                missions[2].currentCount = Mathf.Min(count, 3);
                if (missions[2].currentCount >= 3)
                {
                    CompleteMission(2, "🗒️ Đã tìm đủ 3 Mảnh Ghi Chú! Mật mã hoàn chỉnh là: 7492!");
                }
            }
        }
    }

    public void NotifyGearCrafted(string itemId)
    {
        if (itemId == "ladder")
        {
            NotifyLadderCrafted();
            return;
        }

        if (missions.Count > 1 && !missions[1].isCompleted)
        {
            ShowBanner("🎒 Đã chế tạo Balo 24 Ô! Hãy tiếp tục chế tạo [Thang Leo] trong [Phím C] để đặt lên các kệ cao!", 4.5f);
        }
    }

    public void NotifyLadderCrafted()
    {
        hasCraftedLadderInMap3 = true;
        ShowBanner("🪜 ĐÃ CHẾ TẠO THANG LEO! Hãy đi tới [📍 VỊ TRÍ ĐẶT THANG] đang phát sáng cạnh Kệ / Bàn Máy và bấm [Phím E] để dựng thang!", 6.5f);
    }

    public void NotifyLadderPlacedAtSpot(string spotTitle)
    {
        hasCraftedLadderInMap3 = true;
        erectedLadderCount++;
        if (missions.Count > 1 && !missions[1].isCompleted)
        {
            CompleteMission(1, $"✅ Đã dựng Thang Leo tại [{spotTitle}]! Lại gần thang và bấm [Phím Q] để leo lên kệ!");
        }
        else
        {
            ShowBanner($"✅ Đã dựng Thang Leo tại [{spotTitle}]! Lại gần thang và bấm [Phím Q] để leo lên kệ!", 4.5f);
        }
    }

    public void NotifyClueCollected(int clueIndex, string digitMask)
    {
        collectedClueIndices.Add(clueIndex);

        if (missions.Count > 2 && !missions[2].isCompleted)
        {
            missions[2].currentCount = Mathf.Min(collectedClueIndices.Count, missions[2].targetCount);
            if (missions[2].currentCount >= missions[2].targetCount)
            {
                CompleteMission(2, "🗒️ Đã ghép đủ 3 Mảnh Ghi Chú! Mật mã mở cửa Khu Sinh Học là: 7492!");
            }
            else
            {
                ShowBanner($"🗒️ Đã thu thập Mảnh Ghi Chú #{clueIndex} ({digitMask}) — Tiến độ: {missions[2].currentCount}/3", 4.0f);
            }
        }
    }

    public bool HasClue(int clueIndex)
    {
        return collectedClueIndices.Contains(clueIndex);
    }

    public string GetAssembledCodeDisplay()
    {
        bool c1 = collectedClueIndices.Contains(1);
        bool c2 = collectedClueIndices.Contains(2);
        bool c3 = collectedClueIndices.Contains(3);

        string d12 = c1 ? "7 4" : "_ _";
        string d3 = c2 ? "9" : "_";
        string d4 = c3 ? "2" : "_";
        return $"{d12} {d3} {d4}";
    }

    public void NotifyDoorUnlocked()
    {
        // Đảm bảo nếu người chơi giải khóa cửa thành công thì hoàn thành nhiệm vụ #4
        if (missions.Count > 3 && !missions[3].isCompleted)
        {
            CompleteMission(3, "🔓 Đã giải mã Keypad (7492) & Mở Cửa An Ninh Khu Sinh Học (Map 4)!");
        }
    }

    private void CompleteMission(int index, string bannerMsg)
    {
        if (index < 0 || index >= missions.Count) return;
        MissionProgress m = missions[index];
        if (m.isCompleted) return;

        m.currentCount = m.targetCount;
        m.isCompleted = true;
        GameAudioManager.PlayMissionComplete();
        ItemPickup.ShowToast(bannerMsg);
        ShowBanner(bannerMsg, 3.0f);

        Debug.Log($"[Map3QuestManager] Hoàn thành Mission #{index + 1}: {m.missionKey} - {m.title}");

        // Kiểm tra hoàn thành toàn bộ Map 3
        bool allDone = true;
        for (int i = 0; i < missions.Count; i++)
        {
            if (!missions[i].isCompleted)
            {
                allDone = false;
                break;
            }
        }

        // Nếu Mission 4 (Mở khóa cửa) đã xong, cho phép hoàn thành Quest Map 3
        if (allDone || index == 3)
        {
            for (int i = 0; i < missions.Count; i++)
            {
                missions[i].currentCount = missions[i].targetCount;
                missions[i].isCompleted = true;
            }

            if (!isQuestCompleted)
            {
                isQuestCompleted = true;
                showVictoryBanner = true;
                GameAudioManager.PlayMapVictory();
                ShowBanner("🏆 HOÀN THÀNH NHIỆM VỤ MAP 3! CỬA SANG MAP 4 (KHU SINH HỌC) ĐÃ MỞ!", 3.0f);
                StartCoroutine(SyncQuestCompletionToBackend());
            }
        }
    }

    public void ShowBanner(string text, float duration = 3.0f)
    {
        notificationBannerText = text;
        notificationBannerTimer = Mathf.Min(duration, 3.0f);
    }

    private IEnumerator FetchQuestConfigFromBackend()
    {
        string url = $"{BackendBaseUrl}/api/v1/game/quests?sceneKey={sceneKey}";
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            string token = PlayerPrefs.GetString("jwt_token", "");
            if (!string.IsNullOrEmpty(token))
            {
                req.SetRequestHeader("Authorization", "Bearer " + token);
            }
            req.timeout = 5;
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("[Map3QuestManager] Đồng bộ dữ liệu nhiệm vụ Map 3 từ Backend thành công.");
            }
        }
    }

    private IEnumerator SyncQuestCompletionToBackend()
    {
        string token = PlayerPrefs.GetString("jwt_token", "");
        if (string.IsNullOrEmpty(token))
        {
            Debug.Log("[Map3QuestManager] Chế độ Offline: Đã lưu trạng thái hoàn thành QUEST_MAIN_MAP3 cục bộ.");
            PlayerPrefs.SetInt("QUEST_MAIN_MAP3_COMPLETED", 1);
            PlayerPrefs.Save();
            yield break;
        }

        string url = $"{BackendBaseUrl}/api/v1/game/save";
        Vector3 pos = PlayerController.Instance != null ? PlayerController.Instance.transform.position : Vector3.zero;
        string jsonBody = $"{{\"currentScene\":\"{sceneKey}\",\"completedQuestKey\":\"{questKey}\",\"posX\":{pos.x:F2},\"posY\":{pos.y:F2},\"posZ\":{pos.z:F2}}}";

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonBody);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);
            req.timeout = 6;

            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                Debug.Log("[Map3QuestManager] Đã lưu tiến độ hoàn thành QUEST_MAIN_MAP3 lên Server!");
            }
        }
    }

    private void InitStyles()
    {
        if (trackerBoxStyle != null) return;

        trackerBgTex = MakeTex(2, 2, new Color(0.04f, 0.07f, 0.12f, 0.90f));
        bannerBgTex = MakeTex(2, 2, new Color(0.06f, 0.20f, 0.32f, 0.96f));

        trackerBoxStyle = new GUIStyle(GUI.skin.box)
        {
            normal = { background = trackerBgTex },
            padding = new RectOffset(14, 14, 10, 10)
        };

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = new Color(0.38f, 0.95f, 1f) }
        };

        missionNormalStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            wordWrap = false,
            normal = { textColor = new Color(0.76f, 0.83f, 0.91f) }
        };

        missionActiveStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            wordWrap = false,
            normal = { textColor = new Color(1f, 0.92f, 0.35f) }
        };

        missionDoneStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            wordWrap = false,
            normal = { textColor = new Color(0.35f, 0.98f, 0.55f) }
        };

        bannerStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            padding = new RectOffset(10, 10, 6, 6),
            normal = { background = bannerBgTex, textColor = new Color(1f, 0.95f, 0.45f) }
        };

        hintToggleStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.85f, 0.94f, 1f) }
        };

        openBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = Color.white }
        };

        codeBarStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.42f, 0.98f, 1f) }
        };

        vHeaderStyle = new GUIStyle(headerStyle)
        {
            fontSize = 17,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.38f, 1f, 0.65f) }
        };

        vLeftRowStyle = new GUIStyle(missionDoneStyle)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = Color.white }
        };

        vRightRowStyle = new GUIStyle(missionDoneStyle)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleRight,
            normal = { textColor = new Color(0.32f, 1f, 0.55f) }
        };

        vRewardStyle = new GUIStyle(missionActiveStyle)
        {
            fontSize = 13,
            alignment = TextAnchor.MiddleCenter
        };

        vBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
    }

    private void OnGUI()
    {
        bool modalOpen =
            (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) ||
            (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) ||
            NoteClueItem.IsPopupOpen ||
            (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen) ||
            ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen ||
            ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen ||
            ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen;

        if (modalOpen && !showVictoryBanner) return;

        InitStyles();

        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

        if (!modalOpen)
        {
            int doneCount = 0;
            for (int i = 0; i < missions.Count; i++)
            {
                if (missions[i].isCompleted) doneCount++;
            }
            int incompleteCount = missions.Count - doneCount;

            // 1. Bảng theo dõi nhiệm vụ thống nhất góc phải trên: tự ẩn từng nhiệm vụ đã hoàn thành và tự ẩn toàn bộ khi xong hết
            float trackerY = 10f;
            if (incompleteCount > 0 && !isQuestCompleted)
            {
                if (showQuestTracker)
                {
                    float boxW = ProjectShrink.UI.GameHudTheme.QuestPanelWidth;
                    float boxH = 38f + incompleteCount * 26f + 34f;
                    float boxX = vW - boxW - 12f;

                    ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(boxX, trackerY, boxW, boxH), ProjectShrink.UI.GameHudTheme.AccentCyan, 0.88f);

                    GUI.Label(new Rect(boxX + 10f, trackerY + 5f, boxW - 50f, 18f),
                        $"NHIỆM VỤ MAP 3 ({doneCount}/{missions.Count})", ProjectShrink.UI.GameHudTheme.HeaderStyle);

                    if (GUI.Button(new Rect(boxX + boxW - 34f, trackerY + 5f, 28f, 16f), "—", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        showQuestTracker = false;
                    }

                    ProjectShrink.UI.GameHudTheme.DrawProgressBar(
                        new Rect(boxX + 10f, trackerY + 25f, boxW - 18f, 4f),
                        missions.Count > 0 ? (float)doneCount / missions.Count : 0f,
                        ProjectShrink.UI.GameHudTheme.AccentEmerald);

                    int firstIncomplete = -1;
                    for (int i = 0; i < missions.Count; i++)
                    {
                        if (!missions[i].isCompleted)
                        {
                            firstIncomplete = i;
                            break;
                        }
                    }

                    float curY = trackerY + 34f;
                    for (int i = 0; i < missions.Count; i++)
                    {
                        MissionProgress m = missions[i];
                        if (m.isCompleted) continue; // Tự động ẩn nhiệm vụ đã hoàn thành

                        bool isCurrent = (i == firstIncomplete);
                        if (isCurrent)
                        {
                            ProjectShrink.UI.GameHudTheme.DrawActiveRowHighlight(new Rect(boxX + 6f, curY, boxW - 12f, 24f));
                        }

                        string icon = isCurrent ? "▶" : "•";
                        GUIStyle st = isCurrent
                            ? ProjectShrink.UI.GameHudTheme.TaskActiveStyle
                            : ProjectShrink.UI.GameHudTheme.TaskLockedStyle;

                        string line = $"{icon} {m.title} ({m.currentCount}/{m.targetCount})";
                        GUI.Label(new Rect(boxX + 10f, curY, boxW - 16f, 24f), line, st);
                        curY += 26f;
                    }

                    Rect codeBarRect = new Rect(boxX + 10f, trackerY + boxH - 28f, boxW - 18f, 21f);
                    GUI.color = new Color(0.08f, 0.18f, 0.28f, 0.95f);
                    GUI.DrawTexture(codeBarRect, Texture2D.whiteTexture);
                    GUI.color = Color.white;

                    GUI.Label(codeBarRect,
                        $"🔑 Mã: [ {GetAssembledCodeDisplay()} ]  •  [Q] Leo thang", codeBarStyle);
                }
                else
                {
                    Rect pill = new Rect(vW - ProjectShrink.UI.GameHudTheme.QuestPillWidth - 12f, trackerY, ProjectShrink.UI.GameHudTheme.QuestPillWidth, ProjectShrink.UI.GameHudTheme.QuestPillHeight);
                    ProjectShrink.UI.GameHudTheme.DrawCard(pill, ProjectShrink.UI.GameHudTheme.AccentCyan, 0.86f);
                    if (GUI.Button(pill, $"📋 Nhiệm Vụ Map 3 ({incompleteCount}) [O]", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                    {
                        showQuestTracker = true;
                    }
                }
            }

            // 2. Ô Thông báo sự kiện đặt gọn ngay dưới Thanh Máu & Thanh Độc bên trái (không che tâm màn hình hay bảng nhiệm vụ)
            if (notificationBannerTimer > 0f && !string.IsNullOrEmpty(notificationBannerText))
            {
                float bw = Mathf.Min(350f, vW - 44f);
                float bh = 44f;
                float bx = 12f;
                float by = 118f;
                Rect br = new Rect(bx, by, bw, bh);

                GUI.color = new Color(1f, 0.88f, 0.30f, 0.92f);
                GUI.DrawTexture(new Rect(br.x - 1.5f, br.y - 1.5f, br.width + 3f, br.height + 3f), Texture2D.whiteTexture);
                GUI.color = Color.white;

                GUI.Box(br, notificationBannerText, bannerStyle);
            }
        }

        // 3. Bảng tổng kết hoàn thành Map 3 (To rõ, nổi bật giữa màn hình)
        if (showVictoryBanner)
        {
            DrawVictoryModal(vW, vH);
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    private void DrawVictoryModal(float vW, float vH)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.74f);
        GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float mw = Mathf.Min(530f, vW - 24f);
        float mh = Mathf.Min(330f, vH - 24f);
        float mx = (vW - mw) * 0.5f;
        float my = (vH - mh) * 0.5f;

        // Viền xanh ngọc phát sáng
        GUI.color = new Color(0.24f, 0.95f, 0.58f, 0.98f);
        GUI.DrawTexture(new Rect(mx - 2f, my - 2f, mw + 4f, mh + 4f), Texture2D.whiteTexture);

        GUI.color = new Color(0.05f, 0.09f, 0.14f, 0.98f);
        GUI.DrawTexture(new Rect(mx, my, mw, mh), Texture2D.whiteTexture);

        // Dải Header trên cùng
        GUI.color = new Color(0.08f, 0.24f, 0.18f, 0.96f);
        GUI.DrawTexture(new Rect(mx, my, mw, 46f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(mx + 16f, my + 10f, mw - 32f, 26f),
            "🏆 HOÀN THÀNH NHIỆM VỤ MAP 3: KHO HÓA CHẤT", vHeaderStyle);

        string[] rowTitles = new string[]
        {
            "1. Sống sót qua đợt phục kích (2 Kiến + 2 Bọ)",
            "2. Chuẩn bị trang bị leo kệ cao (Thang Leo / Balo)",
            "3. Thu thập đủ 3 Mảnh Ghi Chú Mật Mã trên kệ",
            "4. Giải khóa Keypad Điện Tử (7492) mở cửa Map 4"
        };
        string[] rowCounts = new string[]
        {
            "✔ XONG (4/4)",
            "✔ XONG (1/1)",
            "✔ XONG (3/3)",
            "✔ XONG (1/1)"
        };

        float rowX = mx + 20f;
        float rowW = mw - 40f;
        float rowH = 34f;
        float rowY = my + 56f;

        for (int i = 0; i < 4; i++)
        {
            GUI.color = new Color(0.09f, 0.15f, 0.21f, 0.96f);
            GUI.DrawTexture(new Rect(rowX, rowY, rowW, rowH), Texture2D.whiteTexture);

            GUI.color = new Color(0.28f, 0.95f, 0.56f, 1f);
            GUI.DrawTexture(new Rect(rowX, rowY, 4f, rowH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(rowX + 12f, rowY, rowW - 130f, rowH), rowTitles[i], vLeftRowStyle);
            GUI.Label(new Rect(rowX + rowW - 125f, rowY, 115f, rowH), rowCounts[i], vRightRowStyle);

            rowY += 40f;
        }

        Rect nextMapRect = new Rect(rowX, my + mh - 94f, rowW, 30f);
        GUI.color = new Color(0.10f, 0.24f, 0.30f, 0.96f);
        GUI.DrawTexture(nextMapRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(nextMapRect, "🚪 Đã mở khóa Cửa An Ninh sang Map 4: Khu Sinh Học (7492)!", vRewardStyle);

        Color prevBg = GUI.backgroundColor;
        float btnY = my + mh - 50f;
        GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f, 1f);
        if (GUI.Button(new Rect(mx + 34f, btnY, 225f, 36f), "🚀 Sang Map 4 (Tổ Nhện)", vBtnStyle))
        {
            showVictoryBanner = false;
            if (PlayerController.Instance != null)
            {
                DontDestroyOnLoad(PlayerController.Instance.gameObject);
            }
            ProjectShrink.Campaign.Campaign7MapManager.LoadMapBySceneName("Room4_Security");
        }

        GUI.backgroundColor = new Color(0.22f, 0.62f, 0.88f, 1f);
        if (GUI.Button(new Rect(mx + 274f, btnY, 188f, 36f), "🔄 Ở Lại Map 3", vBtnStyle))
        {
            showVictoryBanner = false;
        }
        GUI.backgroundColor = prevBg;
    }

    private static Texture2D MakeTex(int width, int height, Color col)
    {
        Color[] pix = new Color[width * height];
        for (int i = 0; i < pix.Length; i++) pix[i] = col;
        Texture2D result = new Texture2D(width, height);
        result.SetPixels(pix);
        result.Apply();
        return result;
    }
}
