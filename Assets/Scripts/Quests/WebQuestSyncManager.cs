using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;
using ProjectShrink.Security;

namespace ProjectShrink.Quests
{
    /// <summary>
    /// Quản lý đồng bộ Nhiệm Vụ (Quest & Mission) thời gian thực từ Web Admin -> Unity Client:
    /// 1. Đồng bộ mọi thay đổi về số lượng quái cần diệt / vật phẩm cần thu thập (targetCount) & tiêu đề của 7 Map chính.
    /// 2. Tự động nhận & theo dõi các Nhiệm Vụ Mở Rộng (Side / Daily / Custom) do Admin tạo mới trên Web Portal,
    ///    cộng tiến độ diệt quái / nhặt / chế tạo và trao thưởng Xu + Vật phẩm khi hoàn thành.
    /// </summary>
    public class WebQuestSyncManager : MonoBehaviour
    {
        public static WebQuestSyncManager Instance { get; private set; }
        public static event Action OnQuestsSynced;

        [Serializable]
        public class WebMissionDto
        {
            public string id;
            public string missionKey;
            public string title;
            public string description;
            public string missionType;
            public string targetItemId;
            public int targetCount;
            public int orderIndex;
            public bool forceCompleted;
        }

        [Serializable]
        public class WebQuestRequirementsDto
        {
            public string targetType;
            public string itemId;
            public string enemyType;
            public int count;
            public int durationSeconds;
            public bool forceCompleted;
            public List<string> completedMissions;
        }

        [Serializable]
        public class WebQuestRewardItemDto
        {
            public string itemId;
            public int count;
        }

        [Serializable]
        public class WebQuestRewardsDto
        {
            public int exp;
            public int gold;
            public List<WebQuestRewardItemDto> items;
        }

        [Serializable]
        public class WebQuestDto
        {
            public string id;
            public string questKey;
            public string title;
            public string description;
            public string questType;
            public int minLevel;
            public bool isActive;
            public bool forceCompleted;
            public WebQuestRequirementsDto requirements;
            public WebQuestRewardsDto rewards;
            public List<WebMissionDto> missions;
        }

        [Serializable]
        private class WebQuestsEnvelope
        {
            public bool success;
            public string message;
            public List<WebQuestDto> data;
        }

        private class ActiveWebCustomQuest
        {
            public string questKey;
            public string title;
            public string description;
            public string questType;
            public string targetType; // KILL | GATHER | CRAFT
            public string targetId;
            public int targetCount;
            public int currentCount;
            public int rewardCoins;
            public List<WebQuestRewardItemDto> rewardItems;
            public bool isCompleted;
            public bool rewardGranted;
        }

        private static readonly Dictionary<string, WebMissionDto> s_missionOverrides =
            new Dictionary<string, WebMissionDto>(StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> s_forceCompletedQuests =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> s_forceCompletedMissions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<ActiveWebCustomQuest> customWebQuests = new List<ActiveWebCustomQuest>();
        private readonly HashSet<int> countedKillIds = new HashSet<int>();
        private bool showWebQuestBox = true;
        private float nextSyncTime = 0f;
        private bool isFetching = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            OnQuestsSynced = null;
            s_missionOverrides.Clear();
            s_forceCompletedQuests.Clear();
            s_forceCompletedMissions.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static WebQuestSyncManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;

            WebQuestSyncManager existing = FindAnyObjectByType<WebQuestSyncManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("WebQuestSyncManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<WebQuestSyncManager>();
            return Instance;
        }

        public static bool TryGetMissionOverride(string missionKey, out string title, out int targetCount)
        {
            title = null;
            targetCount = 0;
            if (string.IsNullOrWhiteSpace(missionKey)) return false;

            if (s_missionOverrides.TryGetValue(missionKey.Trim(), out WebMissionDto dto) && dto != null)
            {
                title = dto.title;
                targetCount = Mathf.Max(1, dto.targetCount);
                return true;
            }
            return false;
        }

        public static int GetOverrideTargetCount(string missionKey, int fallbackCount)
        {
            if (TryGetMissionOverride(missionKey, out _, out int count) && count > 0)
            {
                return count;
            }
            return fallbackCount;
        }

        public static bool IsQuestForceCompleted(string questKey)
        {
            return !string.IsNullOrWhiteSpace(questKey) && s_forceCompletedQuests.Contains(questKey.Trim());
        }

        public static bool IsMissionForceCompleted(string missionKey)
        {
            return !string.IsNullOrWhiteSpace(missionKey) && s_forceCompletedMissions.Contains(missionKey.Trim());
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            EnemyAI.OnEnemyKilled += HandleEnemyKilled;
            InventoryManager.OnItemAdded += HandleItemAdded;
            InventoryManager.OnItemCrafted += HandleItemCrafted;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            EnemyAI.OnEnemyKilled -= HandleEnemyKilled;
            InventoryManager.OnItemAdded -= HandleItemAdded;
            InventoryManager.OnItemCrafted -= HandleItemCrafted;
        }

        private void Start()
        {
            if (!IsLoginScene())
            {
                TriggerImmediateSync();
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsLoginScene())
            {
                nextSyncTime = 0f;
                TriggerImmediateSync();
            }
        }

        private void Update()
        {
            if (IsLoginScene()) return;

            // Đổi tài khoản đăng nhập -> tải lại nhiệm vụ ngay (nhiệm vụ riêng từng tài khoản)
            string currentUid = GetCurrentUserIdForQuests();
            if (currentUid != lastFetchedUserId && !isFetching)
            {
                lastFetchedUserId = currentUid;
                nextSyncTime = 0f;
            }

            if (customWebQuests.Count > 0 && InputCompat.GetKeyDown(KeyCode.P) && !PlayerController.IsInputLockedByUI)
            {
                showWebQuestBox = !showWebQuestBox;
            }

            if (!isFetching && Time.unscaledTime >= nextSyncTime)
            {
                nextSyncTime = Time.unscaledTime + 8.0f;
                StartCoroutine(FetchQuestsRoutine());
            }

            // Đồng bộ tiến độ cho nhiệm vụ GATHER dựa trên túi đồ hiện có
            UpdateGatherCustomQuestsFromInventory();
        }

        private string lastFetchedUserId = "";

        private static string GetCurrentUserIdForQuests()
        {
            if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentUser.id))
                return AuthManager.Instance.CurrentUser.id;
            return "";
        }

        public void TriggerImmediateSync()
        {
            if (!isFetching && gameObject.activeInHierarchy)
            {
                nextSyncTime = Time.unscaledTime + 8.0f;
                StartCoroutine(FetchQuestsRoutine());
            }
        }

        private static bool IsLoginScene()
        {
            return string.Equals(SceneManager.GetActiveScene().name, "login", StringComparison.OrdinalIgnoreCase);
        }

        private IEnumerator FetchQuestsRoutine()
        {
            isFetching = true;
            string uid = GetCurrentUserIdForQuests();
            lastFetchedUserId = uid;
            string url = ApiConfig.QUESTS;
            if (!string.IsNullOrEmpty(uid))
            {
                url += (url.Contains("?") ? "&" : "?") + "userId=" + UnityWebRequest.EscapeURL(uid);
            }
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 4;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        ApplyQuestsJson(req.downloadHandler.text);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[WebQuestSyncManager] Parse quests JSON warning: " + ex.Message);
                    }
                }
            }
            isFetching = false;
        }

        private void ApplyQuestsJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            WebQuestsEnvelope env = JsonUtility.FromJson<WebQuestsEnvelope>(json);
            if (env == null || env.data == null) return;

            s_missionOverrides.Clear();
            s_forceCompletedQuests.Clear();
            s_forceCompletedMissions.Clear();
            HashSet<string> activeCustomKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < env.data.Count; i++)
            {
                WebQuestDto q = env.data[i];
                if (q == null || !q.isActive || string.IsNullOrEmpty(q.questKey)) continue;

                bool questForced = q.forceCompleted || (q.requirements != null && q.requirements.forceCompleted);
                if (questForced)
                {
                    s_forceCompletedQuests.Add(q.questKey.Trim());
                }

                if (q.requirements != null && q.requirements.completedMissions != null)
                {
                    for (int cm = 0; cm < q.requirements.completedMissions.Count; cm++)
                    {
                        string mk = q.requirements.completedMissions[cm];
                        if (!string.IsNullOrWhiteSpace(mk))
                        {
                            s_forceCompletedMissions.Add(mk.Trim());
                        }
                    }
                }

                // 1. Lưu tất cả override Mission cho 7 Map chính
                if (q.missions != null)
                {
                    for (int m = 0; m < q.missions.Count; m++)
                    {
                        WebMissionDto md = q.missions[m];
                        if (md != null && !string.IsNullOrEmpty(md.missionKey))
                        {
                            string cleanMk = md.missionKey.Trim();
                            s_missionOverrides[cleanMk] = md;
                            if (md.forceCompleted || questForced)
                            {
                                s_forceCompletedMissions.Add(cleanMk);
                            }
                        }
                    }
                }

                // 2. Các Quest tạo mới trên Web (Side / Daily / Custom — không phải QUEST_MAIN_MAP1..7)
                if (!q.questKey.StartsWith("QUEST_MAIN_MAP", StringComparison.OrdinalIgnoreCase))
                {
                    activeCustomKeys.Add(q.questKey);
                    UpsertCustomWebQuest(q);
                }
            }

            customWebQuests.RemoveAll(c => !activeCustomKeys.Contains(c.questKey));
            OnQuestsSynced?.Invoke();
        }

        private void UpsertCustomWebQuest(WebQuestDto q)
        {
            string tType = "KILL";
            string tId = "Beetle";
            int tCount = 1;

            if (q.missions != null && q.missions.Count > 0)
            {
                WebMissionDto firstMs = q.missions[0];
                if (firstMs.missionType == "COLLECT_ITEM") tType = "GATHER";
                else if (firstMs.missionType == "KILL_ENEMY") tType = "KILL";
                tId = firstMs.targetItemId ?? "";
                tCount = Mathf.Max(1, firstMs.targetCount);
            }
            else if (q.requirements != null && !string.IsNullOrEmpty(q.requirements.targetType))
            {
                tType = q.requirements.targetType.ToUpperInvariant();
                tId = tType == "KILL" ? (q.requirements.enemyType ?? "") : (q.requirements.itemId ?? "");
                tCount = Mathf.Max(1, q.requirements.count);
            }

            if (tType != "KILL" && tType != "GATHER" && tType != "CRAFT")
            {
                tType = "KILL";
            }

            int coinsReward = q.rewards != null ? Mathf.Max(0, q.rewards.gold) : 0;
            List<WebQuestRewardItemDto> rewardItems = q.rewards != null ? q.rewards.items : null;

            string donePref = GetQuestDonePrefKey(q.questKey);
            bool alreadyDoneBefore = PlayerPrefs.GetInt(donePref, 0) == 1;

            ActiveWebCustomQuest existing = customWebQuests.Find(x => string.Equals(x.questKey, q.questKey, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                existing = new ActiveWebCustomQuest
                {
                    questKey = q.questKey,
                    title = string.IsNullOrEmpty(q.title) ? q.questKey : q.title,
                    description = q.description ?? "",
                    questType = string.IsNullOrEmpty(q.questType) ? "Side" : q.questType,
                    targetType = tType,
                    targetId = tId,
                    targetCount = tCount,
                    currentCount = alreadyDoneBefore ? tCount : 0,
                    rewardCoins = coinsReward,
                    rewardItems = rewardItems,
                    isCompleted = alreadyDoneBefore,
                    rewardGranted = alreadyDoneBefore,
                };
                customWebQuests.Add(existing);
            }
            else
            {
                existing.title = string.IsNullOrEmpty(q.title) ? q.questKey : q.title;
                existing.description = q.description ?? "";
                existing.targetType = tType;
                existing.targetId = tId;
                existing.targetCount = tCount;
                existing.rewardCoins = coinsReward;
                existing.rewardItems = rewardItems;
                if (existing.currentCount < existing.targetCount)
                {
                    existing.isCompleted = false;
                }
                else
                {
                    existing.currentCount = existing.targetCount;
                    existing.isCompleted = true;
                }
            }
        }

        private static string GetQuestDonePrefKey(string questKey)
        {
            string uid = (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentUser.id))
                ? AuthManager.Instance.CurrentUser.id
                : "local_guest";
            return $"PS_WEB_QUEST_DONE_{uid}_{questKey}";
        }

        private void HandleEnemyKilled(EnemyAI enemy)
        {
            if (enemy == null) return;
            int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(enemy);
            if (!countedKillIds.Add(id)) return;

            string speciesStr = enemy.species.ToString().ToLowerInvariant();
            string nameStr = (enemy.enemyName ?? "").ToLowerInvariant();
            bool isSpiderBoss = enemy is ProjectShrink.Room4.SpiderBossAI;

            for (int i = 0; i < customWebQuests.Count; i++)
            {
                var q = customWebQuests[i];
                if (q.isCompleted || q.targetType != "KILL") continue;

                string req = (q.targetId ?? "").Trim().ToLowerInvariant();
                bool match = string.IsNullOrEmpty(req)
                    || req == speciesStr
                    || nameStr.Contains(req)
                    || (isSpiderBoss && req.Contains("spider"))
                    || (req.Contains("boss_final") && speciesStr == "finalboss")
                    || (req == "beetle" && speciesStr == "beetle")
                    || (req == "ant" && speciesStr == "ant");

                if (match)
                {
                    q.currentCount = Mathf.Min(q.targetCount, q.currentCount + 1);
                    CheckCompleteCustomQuest(q);
                }
            }
        }

        private void HandleItemAdded(string itemId, int addedAmount)
        {
            if (string.IsNullOrEmpty(itemId) || addedAmount <= 0) return;
            UpdateGatherCustomQuestsFromInventory();
        }

        private void HandleItemCrafted(string itemId, int craftedAmount)
        {
            if (string.IsNullOrEmpty(itemId) || craftedAmount <= 0) return;
            for (int i = 0; i < customWebQuests.Count; i++)
            {
                var q = customWebQuests[i];
                if (q.isCompleted || q.targetType != "CRAFT") continue;
                if (string.IsNullOrEmpty(q.targetId) || string.Equals(q.targetId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    q.currentCount = Mathf.Min(q.targetCount, q.currentCount + craftedAmount);
                    CheckCompleteCustomQuestsSafe(q);
                }
            }
        }

        private void UpdateGatherCustomQuestsFromInventory()
        {
            InventoryManager inv = InventoryManager.Instance;
            if (inv == null || inv.items == null) return;

            for (int i = 0; i < customWebQuests.Count; i++)
            {
                var q = customWebQuests[i];
                if (q.isCompleted || q.targetType != "GATHER") continue;

                int totalInBag = 0;
                for (int s = 0; s < inv.items.Count; s++)
                {
                    var slot = inv.items[s];
                    if (slot != null && string.Equals(slot.itemId, q.targetId, StringComparison.OrdinalIgnoreCase))
                    {
                        totalInBag += slot.quantity;
                    }
                }
                if (totalInBag > q.currentCount)
                {
                    q.currentCount = Mathf.Min(q.targetCount, totalInBag);
                    CheckCompleteCustomQuest(q);
                }
            }
        }

        private void CheckCompleteCustomQuestsSafe(ActiveWebCustomQuest q) => CheckCompleteCustomQuest(q);

        private void CheckCompleteCustomQuest(ActiveWebCustomQuest q)
        {
            if (q == null || q.isCompleted) return;
            if (q.currentCount < q.targetCount) return;

            q.currentCount = q.targetCount;
            q.isCompleted = true;

            if (!q.rewardGranted)
            {
                q.rewardGranted = true;
                PlayerPrefs.SetInt(GetQuestDonePrefKey(q.questKey), 1);
                PlayerPrefs.Save();

                if (q.rewardCoins > 0)
                {
                    PlayerHealth.AddCoins(q.rewardCoins, showToast: false, recordRewardHistory: true, rewardSource: $"Hoàn thành NV Web: {q.title}", sourceCategory: "QUEST_REWARD");
                }

                if (q.rewardItems != null && InventoryManager.Instance != null)
                {
                    for (int r = 0; r < q.rewardItems.Count; r++)
                    {
                        var it = q.rewardItems[r];
                        if (it != null && !string.IsNullOrEmpty(it.itemId) && it.count > 0)
                        {
                            InventoryManager.Instance.AddItemById(it.itemId, it.count);
                        }
                    }
                }

                GameAudioManager.PlayMissionComplete();
                string rewardDesc = q.rewardCoins > 0 ? $" (+{q.rewardCoins} Xu)" : "";
                ItemPickup.ShowToast($"🏆 Hoàn thành Nhiệm vụ Web [{q.title}]{rewardDesc}!");
            }
        }

        private static string LocalizeQuestType(string questType)
        {
            if (string.IsNullOrWhiteSpace(questType)) return "Phụ";
            string qt = questType.Trim().ToLowerInvariant();
            if (qt == "main") return "Chính";
            if (qt == "side") return "Phụ";
            if (qt == "daily") return "Hằng ngày";
            if (qt == "custom") return "Mở rộng";
            return questType;
        }

        private static string LocalizeQuestTitle(string title, string questKey)
        {
            string raw = (title ?? "").Trim();
            if (string.Equals(raw, "Repair the Escape Pod", StringComparison.OrdinalIgnoreCase)
                || string.Equals(questKey, "QUEST_REPAIR_ESCAPE_POD", StringComparison.OrdinalIgnoreCase))
                return "Sửa Chữa Khoang Thoát Hiểm";
            if (string.Equals(raw, "Infiltrate Core Lab", StringComparison.OrdinalIgnoreCase))
                return "Thâm Nhập Phòng Lõi Trung Tâm";
            return string.IsNullOrEmpty(raw) ? questKey : raw;
        }

        private static string LocalizeTargetName(string targetId, string targetType)
        {
            string id = (targetId ?? "").Trim().ToLowerInvariant();
            switch (id)
            {
                case "beetle": return "Bọ Cánh Cứng";
                case "ant": return "Kiến Khổng Lồ";
                case "mutantblueant": return "Kiến Băng Đột Biến";
                case "rhinobeetle": return "Bọ Tê Giác Hắc Ám";
                case "blightdrone": return "Nhện Quỷ Ống Gió";
                case "spiderboss": return "Nhện Khổng Lồ";
                case "securitydrone": return "Drone An Ninh";
                case "boss_final": return "Thủ Lĩnh Đột Biến";
                case "health_syringe": return "Ống Tiêm Sinh Lực";
                case "antidote_serum": return "Huyết Thanh Giải Độc";
                case "poison_thorn": return "Gai Độc";
                case "spider_silk": return "Mạng Nhện";
                case "long_bone": return "Xương Dài";
                case "stone_hammer": return "Búa Đá";
                case "poison_thorn_spear": return "Giáo Gai Độc";
                case "torch": return "Đuốc Phát Sáng";
                case "ladder": return "Thang Leo";
                case "backpack": return "Balo 24 Ô";
                case "serum_vial": return "Lọ Hợp Chất";
                case "catalyst_core": return "Lõi Kích Hoạt";
                case "wood": return "Gỗ";
                case "stick": return "Cây Gậy";
                case "rope": return "Dây Thừng";
                case "cloth": return "Vải";
                case "stone": return "Đá";
                case "coal": return "Than Đen";
            }
            if (string.IsNullOrEmpty(id))
            {
                if (targetType == "KILL") return "Quái Vật";
                if (targetType == "GATHER") return "Vật Phẩm";
                if (targetType == "CRAFT") return "Chế Tạo";
            }
            return targetId;
        }

        private static string LocalizeActionVerb(string targetType)
        {
            if (targetType == "GATHER") return "Thu thập";
            if (targetType == "CRAFT") return "Chế tạo";
            return "Tiêu diệt";
        }

        private void OnGUI()
        {
            if (IsLoginScene()) return;
            if (customWebQuests.Count == 0) return;
            if (PlayerHealth.IsPoisonGameOver || InGameSettingsMenu.IsMenuOpen) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
            if (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen) return;
            if (ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen) return;
            if (ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // Đặt gọn bên trái ngay dưới bảng HP / Độc Tố / Tiền Tệ (cardX = 12, bottom = 102)
            float w = 304f;
            float x = 12f;
            float topY = 110f;

            if (showWebQuestBox)
            {
                int countToShow = Mathf.Min(3, customWebQuests.Count);
                float rowH = 38f;
                float h = 34f + countToShow * rowH + 8f;
                if (topY + h > vH - 46f) topY = Mathf.Max(108f, vH - h - 46f);

                GameHudTheme.DrawCard(new Rect(x, topY, w, h), GameHudTheme.AccentAmber, 0.90f);
                GUI.Label(new Rect(x + 10f, topY + 6f, w - 50f, 20f), $"🌐 NHIỆM VỤ ({customWebQuests.Count})", GameHudTheme.HeaderStyle);
                if (GUI.Button(new Rect(x + w - 34f, topY + 6f, 26f, 18f), "—", GameHudTheme.PillBtnStyle))
                {
                    showWebQuestBox = false;
                }

                float ry = topY + 30f;
                for (int i = 0; i < countToShow; i++)
                {
                    var q = customWebQuests[i];
                    string icon = q.isCompleted ? "✔" : "▶";
                    GUIStyle st = q.isCompleted ? GameHudTheme.TaskDoneStyle : GameHudTheme.TaskActiveStyle;
                    string typeVi = LocalizeQuestType(q.questType);
                    string titleVi = LocalizeQuestTitle(q.title, q.questKey);
                    string verbVi = LocalizeActionVerb(q.targetType);
                    string targetVi = LocalizeTargetName(q.targetId, q.targetType);
                    string line = $"{icon} [{typeVi}] {titleVi}\n    {verbVi}: {targetVi} ({q.currentCount}/{q.targetCount})";
                    GUI.Label(new Rect(x + 10f, ry, w - 18f, rowH - 2f), line, st);
                    ry += rowH;
                }
            }
            else
            {
                Rect pill = new Rect(x, topY, 184f, GameHudTheme.QuestPillHeight);
                GameHudTheme.DrawCard(pill, GameHudTheme.AccentAmber, 0.88f);
                if (GUI.Button(pill, $"🌐 Nhiệm Vụ ({customWebQuests.Count}) [P]", GameHudTheme.PillBtnStyle))
                {
                    showWebQuestBox = true;
                }
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
