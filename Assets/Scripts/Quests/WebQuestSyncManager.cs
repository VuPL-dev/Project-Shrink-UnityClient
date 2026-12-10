using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;
using ProjectShrink.Security;
using ProjectShrink.Enemies;

namespace ProjectShrink.Quests
{
    /// <summary>
    /// Quản lý đồng bộ Nhiệm Vụ (Quest & Mission Đa Bước) thời gian thực từ Web Admin -> Unity Client:
    /// 1. Đồng bộ mọi thay đổi về số lượng quái cần diệt / vật phẩm cần thu thập (targetCount), tiêu đề & tích hoàn thành của 7 Map chính.
    /// 2. Hỗ trợ đầy đủ Nhiệm Vụ Đa Bước (Multi-Step Quests) do Admin tạo mới trên Web Portal:
    ///    - Thực hiện tuần tự Bước 1 -> Bước 2 -> ... -> Trao thưởng Xu + Vật phẩm.
    ///    - Với các bước Đánh Quái (KILL) bật autoSpawn, tự động triệu hồi đúng số lượng & chủng loại quái 3D tại Điểm/Ổ Spawn cố định trên Map 1–7!
    ///    - Tự động hiện thông báo hoàn thành 3s rồi tự tắt, và tự động ẩn các bước/nhiệm vụ đã hoàn thành.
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
            public string stepType;
            public string targetItemId;
            public int targetCount;
            public int orderIndex;
            public int spawnMapIndex;
            public string spawnerId;
            public bool autoSpawn;
            public bool forceCompleted;
        }

        [Serializable]
        public class WebQuestStepDto
        {
            public string missionKey;
            public string title;
            public string description;
            public string stepType;
            public string missionType;
            public string targetId;
            public int targetCount;
            public int orderIndex;
            public int spawnMapIndex;
            public string spawnerId;
            public bool autoSpawn;
        }

        [Serializable]
        public class WebQuestRequirementsDto
        {
            public string targetType;
            public string itemId;
            public string enemyType;
            public int count;
            public int durationSeconds;
            public int spawnMapIndex;
            public string spawnerId;
            public bool autoSpawn;
            public long spawnRevision;
            public bool forceCompleted;
            public List<string> completedMissions;
            public List<WebQuestStepDto> steps;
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

        private class CustomQuestStep
        {
            public string stepKey;
            public string title;
            public string targetType; // KILL | GATHER | CRAFT
            public string targetId;
            public int targetCount;
            public int currentCount;
            public int orderIndex;
            public int spawnMapIndex;
            public string spawnerId;
            public bool autoSpawn;
            public bool isCompleted;
            public bool wasForcedByWeb;

            // Trạng thái tự động spawn quái cho bước này
            public int totalSpawnedSoFar;
            public string lastSpawnedSpecies = "";
            public int lastSpawnedMapIndex = -1;
        }

        private class ActiveWebCustomQuest
        {
            public string questKey;
            public string title;
            public string description;
            public string questType;
            public List<CustomQuestStep> steps = new List<CustomQuestStep>();
            public int rewardCoins;
            public List<WebQuestRewardItemDto> rewardItems;
            public bool isCompleted;
            public bool rewardGranted;
            public bool wasForcedByWeb;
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
        private float pendingSceneSpawnReadyTime = 0f;
        private bool hasPendingSceneSpawnCheck = false;
        private bool isFetching = false;
        private string lastFetchedUserId = "";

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
                pendingSceneSpawnReadyTime = Time.unscaledTime + 0.45f;
                hasPendingSceneSpawnCheck = true;
                TriggerImmediateSync();
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsLoginScene())
            {
                // Đợi 0.45s sau khi chuyển Map để PlayerController & giới hạn phòng khởi tạo xong rồi tự động spawn quái nhiệm vụ tại Ổ cố định
                pendingSceneSpawnReadyTime = Time.unscaledTime + 0.45f;
                hasPendingSceneSpawnCheck = true;
                nextSyncTime = 0f;
                TriggerImmediateSync();
            }
        }

        private void Update()
        {
            if (IsLoginScene()) return;

            string currentUid = GetCurrentUserIdForQuests();
            if (currentUid != lastFetchedUserId && !isFetching)
            {
                lastFetchedUserId = currentUid;
                nextSyncTime = 0f;
            }

            if (HasIncompleteCustomQuests() && InputCompat.GetKeyDown(KeyCode.P) && !PlayerController.IsInputLockedByUI)
            {
                showWebQuestBox = !showWebQuestBox;
            }

            if (InputCompat.GetKeyDown(KeyCode.F5))
            {
                TriggerImmediateSync();
            }

            if (!isFetching && Time.unscaledTime >= nextSyncTime)
            {
                nextSyncTime = Time.unscaledTime + 2.5f;
                StartCoroutine(FetchQuestsRoutine());
            }

            if (hasPendingSceneSpawnCheck && Time.unscaledTime >= pendingSceneSpawnReadyTime)
            {
                hasPendingSceneSpawnCheck = false;
                SyncAllActiveQuestSpawns();
            }

            UpdateGatherCustomQuestsFromInventory();
        }

        private bool HasIncompleteCustomQuests()
        {
            for (int i = 0; i < customWebQuests.Count; i++)
            {
                if (!customWebQuests[i].isCompleted) return true;
            }
            return false;
        }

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
                nextSyncTime = Time.unscaledTime + 2.5f;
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

                if (!q.questKey.StartsWith("QUEST_MAIN_MAP", StringComparison.OrdinalIgnoreCase))
                {
                    activeCustomKeys.Add(q.questKey);
                    UpsertCustomWebQuest(q, questForced);
                }
            }

            // Dọn quái nhiệm vụ của các Quest đã bị Admin tắt hoặc xóa khỏi Web
            for (int i = customWebQuests.Count - 1; i >= 0; i--)
            {
                if (!activeCustomKeys.Contains(customWebQuests[i].questKey))
                {
                    MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(customWebQuests[i].questKey);
                    customWebQuests.RemoveAt(i);
                }
            }

            OnQuestsSynced?.Invoke();

            if (!IsLoginScene() && Time.timeSinceLevelLoad >= 0.40f)
            {
                SyncAllActiveQuestSpawns();
            }
        }

        private static List<CustomQuestStep> BuildIncomingStepsFromDto(WebQuestDto q)
        {
            List<CustomQuestStep> result = new List<CustomQuestStep>();

            Dictionary<string, WebQuestStepDto> metaByKey = new Dictionary<string, WebQuestStepDto>(StringComparer.OrdinalIgnoreCase);
            if (q.requirements != null && q.requirements.steps != null)
            {
                for (int i = 0; i < q.requirements.steps.Count; i++)
                {
                    WebQuestStepDto s = q.requirements.steps[i];
                    if (s != null && !string.IsNullOrEmpty(s.missionKey))
                    {
                        metaByKey[s.missionKey.Trim()] = s;
                    }
                }
            }

            if (q.missions != null && q.missions.Count > 0)
            {
                List<WebMissionDto> sorted = new List<WebMissionDto>(q.missions);
                sorted.Sort((a, b) => (a != null ? a.orderIndex : 0).CompareTo(b != null ? b.orderIndex : 0));

                for (int i = 0; i < sorted.Count; i++)
                {
                    WebMissionDto m = sorted[i];
                    if (m == null) continue;
                    string key = string.IsNullOrEmpty(m.missionKey) ? $"{q.questKey}_STEP_{i + 1}" : m.missionKey.Trim();
                    metaByKey.TryGetValue(key, out WebQuestStepDto meta);

                    string st = !string.IsNullOrEmpty(m.stepType) ? m.stepType.ToUpperInvariant()
                        : (meta != null && !string.IsNullOrEmpty(meta.stepType) ? meta.stepType.ToUpperInvariant()
                        : (m.missionType == "KILL_ENEMY" ? "KILL" : "GATHER"));
                    if (st != "KILL" && st != "GATHER" && st != "CRAFT") st = "KILL";

                    string tid = !string.IsNullOrEmpty(m.targetItemId) ? m.targetItemId.Trim()
                        : (meta != null && !string.IsNullOrEmpty(meta.targetId) ? meta.targetId.Trim() : "Beetle");

                    int mapIdx = m.spawnMapIndex > 0 ? m.spawnMapIndex : (meta != null ? meta.spawnMapIndex : 0);
                    string spId = !string.IsNullOrEmpty(m.spawnerId) ? m.spawnerId : (meta != null && !string.IsNullOrEmpty(meta.spawnerId) ? meta.spawnerId : "AUTO");
                    bool autoSp = st == "KILL" && (m.autoSpawn || (meta != null ? meta.autoSpawn : true));

                    result.Add(new CustomQuestStep
                    {
                        stepKey = key,
                        title = string.IsNullOrEmpty(m.title) ? key : m.title,
                        targetType = st,
                        targetId = tid,
                        targetCount = Mathf.Max(1, m.targetCount),
                        orderIndex = m.orderIndex > 0 ? m.orderIndex : (i + 1),
                        spawnMapIndex = Mathf.Clamp(mapIdx, 0, 7),
                        spawnerId = string.IsNullOrEmpty(spId) ? "AUTO" : spId,
                        autoSpawn = autoSp,
                    });
                }
                return result;
            }

            if (q.requirements != null && q.requirements.steps != null && q.requirements.steps.Count > 0)
            {
                for (int i = 0; i < q.requirements.steps.Count; i++)
                {
                    WebQuestStepDto s = q.requirements.steps[i];
                    if (s == null) continue;
                    string st = string.IsNullOrEmpty(s.stepType) ? "KILL" : s.stepType.ToUpperInvariant();
                    if (st != "KILL" && st != "GATHER" && st != "CRAFT") st = "KILL";
                    string key = string.IsNullOrEmpty(s.missionKey) ? $"{q.questKey}_STEP_{i + 1}" : s.missionKey.Trim();
                    result.Add(new CustomQuestStep
                    {
                        stepKey = key,
                        title = string.IsNullOrEmpty(s.title) ? key : s.title,
                        targetType = st,
                        targetId = string.IsNullOrEmpty(s.targetId) ? "Beetle" : s.targetId.Trim(),
                        targetCount = Mathf.Max(1, s.targetCount),
                        orderIndex = s.orderIndex > 0 ? s.orderIndex : (i + 1),
                        spawnMapIndex = Mathf.Clamp(s.spawnMapIndex, 0, 7),
                        spawnerId = string.IsNullOrEmpty(s.spawnerId) ? "AUTO" : s.spawnerId,
                        autoSpawn = st == "KILL" ? s.autoSpawn : false,
                    });
                }
                return result;
            }

            // Fallback cho Quest đơn 1 bước kiểu cũ
            string fallbackType = (q.requirements != null && !string.IsNullOrEmpty(q.requirements.targetType))
                ? q.requirements.targetType.ToUpperInvariant()
                : "KILL";
            if (fallbackType != "KILL" && fallbackType != "GATHER" && fallbackType != "CRAFT") fallbackType = "KILL";
            string fallbackId = fallbackType == "KILL"
                ? (q.requirements != null && !string.IsNullOrEmpty(q.requirements.enemyType) ? q.requirements.enemyType : "Beetle")
                : (q.requirements != null && !string.IsNullOrEmpty(q.requirements.itemId) ? q.requirements.itemId : "health_syringe");
            int fallbackCount = q.requirements != null ? Mathf.Max(1, q.requirements.count) : 1;

            result.Add(new CustomQuestStep
            {
                stepKey = $"{q.questKey}_STEP_1",
                title = string.IsNullOrEmpty(q.title) ? q.questKey : q.title,
                targetType = fallbackType,
                targetId = fallbackId,
                targetCount = fallbackCount,
                orderIndex = 1,
                spawnMapIndex = q.requirements != null ? Mathf.Clamp(q.requirements.spawnMapIndex, 0, 7) : 0,
                spawnerId = q.requirements != null && !string.IsNullOrEmpty(q.requirements.spawnerId) ? q.requirements.spawnerId : "AUTO",
                autoSpawn = fallbackType == "KILL",
            });
            return result;
        }

        private void UpsertCustomWebQuest(WebQuestDto q, bool questForced)
        {
            int coinsReward = q.rewards != null ? Mathf.Max(0, q.rewards.gold) : 0;
            List<WebQuestRewardItemDto> rewardItems = q.rewards != null ? q.rewards.items : null;
            string donePref = GetQuestDonePrefKey(q.questKey);
            bool alreadyDoneBefore = PlayerPrefs.GetInt(donePref, 0) == 1;

            List<CustomQuestStep> incomingSteps = BuildIncomingStepsFromDto(q);

            ActiveWebCustomQuest existing = customWebQuests.Find(x => string.Equals(x.questKey, q.questKey, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                existing = new ActiveWebCustomQuest
                {
                    questKey = q.questKey,
                    title = string.IsNullOrEmpty(q.title) ? q.questKey : q.title,
                    description = q.description ?? "",
                    questType = string.IsNullOrEmpty(q.questType) ? "Side" : q.questType,
                    rewardCoins = coinsReward,
                    rewardItems = rewardItems,
                    isCompleted = alreadyDoneBefore,
                    rewardGranted = alreadyDoneBefore,
                    wasForcedByWeb = questForced && alreadyDoneBefore,
                };
                for (int i = 0; i < incomingSteps.Count; i++)
                {
                    CustomQuestStep st = incomingSteps[i];
                    if (alreadyDoneBefore)
                    {
                        st.currentCount = st.targetCount;
                        st.isCompleted = true;
                    }
                    existing.steps.Add(st);
                }
                customWebQuests.Add(existing);
            }
            else
            {
                existing.title = string.IsNullOrEmpty(q.title) ? q.questKey : q.title;
                existing.description = q.description ?? "";
                existing.rewardCoins = coinsReward;
                existing.rewardItems = rewardItems;

                if (!questForced && existing.wasForcedByWeb)
                {
                    existing.wasForcedByWeb = false;
                    existing.isCompleted = false;
                    existing.rewardGranted = false;
                    PlayerPrefs.DeleteKey(donePref);
                    PlayerPrefs.Save();
                    for (int s = 0; s < existing.steps.Count; s++)
                    {
                        existing.steps[s].isCompleted = false;
                        existing.steps[s].wasForcedByWeb = false;
                        existing.steps[s].currentCount = 0;
                        existing.steps[s].totalSpawnedSoFar = 0;
                    }
                }

                // Đồng bộ danh sách các bước (giữ nguyên tiến độ các bước đang làm dở)
                List<CustomQuestStep> mergedSteps = new List<CustomQuestStep>(incomingSteps.Count);
                for (int i = 0; i < incomingSteps.Count; i++)
                {
                    CustomQuestStep inc = incomingSteps[i];
                    CustomQuestStep old = existing.steps.Find(s => string.Equals(s.stepKey, inc.stepKey, StringComparison.OrdinalIgnoreCase));
                    if (old != null)
                    {
                        old.title = inc.title;
                        old.targetType = inc.targetType;
                        old.targetId = inc.targetId;
                        old.targetCount = inc.targetCount;
                        old.orderIndex = inc.orderIndex;
                        old.spawnMapIndex = inc.spawnMapIndex;
                        old.spawnerId = inc.spawnerId;
                        old.autoSpawn = inc.autoSpawn;
                        if (!old.wasForcedByWeb && !existing.isCompleted)
                        {
                            old.isCompleted = old.currentCount >= old.targetCount;
                        }
                        mergedSteps.Add(old);
                    }
                    else
                    {
                        if (existing.isCompleted && !questForced)
                        {
                            // Admin vừa thêm bước mới vào nhiệm vụ -> mở lại nhiệm vụ để làm bước mới
                            existing.isCompleted = false;
                        }
                        mergedSteps.Add(inc);
                    }
                }
                existing.steps = mergedSteps;
            }

            // Áp dụng tích hoàn thành từng bước (hoặc bỏ tích) từ Web Admin
            bool canShowLiveToast = Time.timeSinceLevelLoad > 0.65f;
            for (int i = 0; i < existing.steps.Count; i++)
            {
                CustomQuestStep st = existing.steps[i];
                bool stepForced = questForced || IsMissionForceCompleted(st.stepKey);
                if (stepForced && !st.isCompleted)
                {
                    st.wasForcedByWeb = true;
                    st.currentCount = st.targetCount;
                    st.isCompleted = true;
                    MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(existing.questKey, st.stepKey);
                    if (canShowLiveToast && !questForced)
                    {
                        GameAudioManager.PlayMissionComplete();
                        ItemPickup.ShowToast($"✅ Hoàn thành Bước {i + 1}/{existing.steps.Count}: {st.title}!");
                    }
                }
                else if (!stepForced && st.wasForcedByWeb)
                {
                    st.wasForcedByWeb = false;
                    st.isCompleted = false;
                    st.currentCount = 0;
                    st.totalSpawnedSoFar = 0;
                    existing.isCompleted = false;
                }
            }

            if (questForced && !existing.isCompleted)
            {
                existing.wasForcedByWeb = true;
                for (int i = 0; i < existing.steps.Count; i++)
                {
                    existing.steps[i].currentCount = existing.steps[i].targetCount;
                    existing.steps[i].isCompleted = true;
                }
                MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(existing.questKey);
                CheckCompleteCustomQuest(existing);
            }
            else
            {
                CheckCompleteCustomQuest(existing);
            }
        }

        private static CustomQuestStep GetCurrentActiveStep(ActiveWebCustomQuest q, out int stepIndex)
        {
            stepIndex = -1;
            if (q == null || q.isCompleted || q.steps == null) return null;
            for (int i = 0; i < q.steps.Count; i++)
            {
                if (!q.steps[i].isCompleted)
                {
                    stepIndex = i;
                    return q.steps[i];
                }
            }
            return null;
        }

        private void SyncAllActiveQuestSpawns()
        {
            if (IsLoginScene()) return;

            for (int i = 0; i < customWebQuests.Count; i++)
            {
                ActiveWebCustomQuest q = customWebQuests[i];
                if (q == null || q.isCompleted) continue;

                CustomQuestStep activeStep = GetCurrentActiveStep(q, out int activeStepIdx);

                // Đảm bảo TUYỆT ĐỐI chỉ bước đang hoạt động hiện tại mới có quái nhiệm vụ trên bản đồ:
                // Các bước phía sau (chưa tới lượt) giữ nguyên ở trạng thái chờ (totalSpawnedSoFar = 0), không bao giờ spawn trước!
                for (int s = 0; s < q.steps.Count; s++)
                {
                    if (s == activeStepIdx) continue;
                    CustomQuestStep other = q.steps[s];
                    if (other.totalSpawnedSoFar > 0)
                    {
                        MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(q.questKey, other.stepKey, onlyAlive: true);
                        if (s > activeStepIdx && !other.isCompleted)
                        {
                            other.totalSpawnedSoFar = 0;
                        }
                    }
                }

                if (activeStep == null) continue;

                if (activeStep.targetType == "KILL" && activeStep.autoSpawn)
                {
                    MapEnemySpawnDirector.SyncQuestStepMonsterSpawns(
                        q.questKey,
                        activeStep.stepKey,
                        activeStep.targetId,
                        activeStep.targetCount,
                        activeStep.currentCount,
                        activeStep.spawnMapIndex,
                        activeStep.spawnerId,
                        ref activeStep.totalSpawnedSoFar,
                        ref activeStep.lastSpawnedSpecies,
                        ref activeStep.lastSpawnedMapIndex,
                        showToast: true,
                        questTitle: LocalizeQuestTitle(q.title, q.questKey),
                        stepNumber: activeStepIdx + 1,
                        totalSteps: q.steps.Count
                    );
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
            QuestSpawnedEnemyTag spawnTag = enemy.GetComponent<QuestSpawnedEnemyTag>();
            int activeMap = MapEnemySpawnDirector.GetCurrentMapIndex();

            for (int i = 0; i < customWebQuests.Count; i++)
            {
                var q = customWebQuests[i];
                if (q.isCompleted) continue;

                CustomQuestStep step = GetCurrentActiveStep(q, out int stepIdx);
                if (step == null || step.targetType != "KILL") continue;

                // Nếu bước này yêu cầu đánh ở Map cụ thể thì chỉ tính khi đang ở đúng Map đó
                if (step.spawnMapIndex > 0 && step.spawnMapIndex != activeMap) continue;

                bool taggedForThisStep = spawnTag != null
                    && string.Equals(spawnTag.questKey, q.questKey, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(spawnTag.stepKey, step.stepKey, StringComparison.OrdinalIgnoreCase);

                string req = (step.targetId ?? "").Trim().ToLowerInvariant();
                bool match = taggedForThisStep
                    || string.IsNullOrEmpty(req)
                    || req == speciesStr
                    || nameStr.Contains(req)
                    || (isSpiderBoss && req.Contains("spider"))
                    || (req.Contains("boss_final") && speciesStr == "finalboss")
                    || (req == "securitydrone" && speciesStr == "blightdrone")
                    || (req == "beetle" && speciesStr == "beetle")
                    || (req == "ant" && speciesStr == "ant");

                if (match)
                {
                    step.currentCount = Mathf.Min(step.targetCount, step.currentCount + 1);
                    AdvanceOrCompleteStep(q, step, stepIdx);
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
                if (q.isCompleted) continue;

                CustomQuestStep step = GetCurrentActiveStep(q, out int stepIdx);
                if (step == null || step.targetType != "CRAFT") continue;

                if (string.IsNullOrEmpty(step.targetId) || string.Equals(step.targetId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    step.currentCount = Mathf.Min(step.targetCount, step.currentCount + craftedAmount);
                    AdvanceOrCompleteStep(q, step, stepIdx);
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
                if (q.isCompleted) continue;

                CustomQuestStep step = GetCurrentActiveStep(q, out int stepIdx);
                if (step == null || step.targetType != "GATHER") continue;

                int totalInBag = 0;
                for (int s = 0; s < inv.items.Count; s++)
                {
                    var slot = inv.items[s];
                    if (slot != null && string.Equals(slot.itemId, step.targetId, StringComparison.OrdinalIgnoreCase))
                    {
                        totalInBag += slot.quantity;
                    }
                }
                if (totalInBag > step.currentCount)
                {
                    step.currentCount = Mathf.Min(step.targetCount, totalInBag);
                    AdvanceOrCompleteStep(q, step, stepIdx);
                }
            }
        }

        private void AdvanceOrCompleteStep(ActiveWebCustomQuest q, CustomQuestStep step, int stepIdx)
        {
            if (q == null || step == null || step.isCompleted) return;
            if (step.currentCount < step.targetCount) return;

            step.currentCount = step.targetCount;
            step.isCompleted = true;
            // Dọn sạch quái thừa (nếu còn sống) của đợt bước vừa xong trước khi mở khóa đợt bước tiếp theo
            MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(q.questKey, step.stepKey, onlyAlive: true);

            CustomQuestStep nextStep = GetCurrentActiveStep(q, out int nextIdx);
            if (nextStep != null)
            {
                GameAudioManager.PlayMissionComplete();
                // Nếu bước kế tiếp là Đánh Quái có bật autoSpawn -> bây giờ mới tự động triệu hồi đợt quái của Bước tiếp theo!
                if (nextStep.targetType == "KILL" && nextStep.autoSpawn)
                {
                    nextStep.totalSpawnedSoFar = 0;
                    SyncAllActiveQuestSpawns();
                }
                else
                {
                    ItemPickup.ShowToast($"✅ Xong Bước {stepIdx + 1}/{q.steps.Count}: {step.title}! Tiếp theo: Bước {nextIdx + 1} — {nextStep.title}");
                }
            }
            else
            {
                CheckCompleteCustomQuest(q);
            }
        }

        private void CheckCompleteCustomQuest(ActiveWebCustomQuest q)
        {
            if (q == null || q.isCompleted) return;
            if (q.steps == null || q.steps.Count == 0) return;

            for (int i = 0; i < q.steps.Count; i++)
            {
                if (!q.steps[i].isCompleted && q.steps[i].currentCount < q.steps[i].targetCount)
                {
                    return;
                }
                q.steps[i].currentCount = q.steps[i].targetCount;
                q.steps[i].isCompleted = true;
            }

            q.isCompleted = true;
            MapEnemySpawnDirector.CleanupQuestSpawnedMonsters(q.questKey);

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
                ItemPickup.ShowToast($"🏆 Hoàn thành Nhiệm vụ [{LocalizeQuestTitle(q.title, q.questKey)}]{rewardDesc}!");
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
            if (PlayerHealth.IsPoisonGameOver || InGameSettingsMenu.IsMenuOpen) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
            if (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen) return;
            if (ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen) return;
            if (ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen) return;

            // Đảm bảo thông báo hoàn thành nhiệm vụ / nhặt vật phẩm luôn hiển thị 3s rồi tự biến mất
            ItemPickup.RenderGlobalToastIfNeeded();

            int incompleteCount = 0;
            for (int i = 0; i < customWebQuests.Count; i++)
            {
                if (!customWebQuests[i].isCompleted) incompleteCount++;
            }
            if (incompleteCount == 0) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            float w = 316f;
            float x = 12f;
            float topY = 110f;

            if (showWebQuestBox)
            {
                int questsToShow = Mathf.Min(3, incompleteCount);
                float totalContentH = 0f;
                int countedQ = 0;
                for (int i = 0; i < customWebQuests.Count && countedQ < questsToShow; i++)
                {
                    var q = customWebQuests[i];
                    if (q.isCompleted) continue;
                    countedQ++;
                    int remSteps = 0;
                    for (int s = 0; s < q.steps.Count; s++) if (!q.steps[s].isCompleted) remSteps++;
                    int stepRowsToDraw = Mathf.Clamp(remSteps, 1, 3);
                    totalContentH += 20f + stepRowsToDraw * 20f + 6f;
                }

                float h = 34f + totalContentH + 6f;
                if (topY + h > vH - 46f) topY = Mathf.Max(108f, vH - h - 46f);

                GameHudTheme.DrawCard(new Rect(x, topY, w, h), GameHudTheme.AccentAmber, 0.90f);
                GUI.Label(new Rect(x + 10f, topY + 6f, w - 50f, 20f), $"🌐 NHIỆM VỤ ({incompleteCount})", GameHudTheme.HeaderStyle);
                if (GUI.Button(new Rect(x + w - 34f, topY + 6f, 26f, 18f), "—", GameHudTheme.PillBtnStyle))
                {
                    showWebQuestBox = false;
                }

                float ry = topY + 30f;
                int shown = 0;
                for (int i = 0; i < customWebQuests.Count && shown < questsToShow; i++)
                {
                    var q = customWebQuests[i];
                    if (q.isCompleted) continue; // Nhiệm vụ đã hoàn thành tự động ẩn khỏi danh sách
                    shown++;

                    int doneSteps = 0;
                    for (int s = 0; s < q.steps.Count; s++) if (q.steps[s].isCompleted) doneSteps++;
                    GetCurrentActiveStep(q, out int activeStepIdx);

                    string typeVi = LocalizeQuestType(q.questType);
                    string titleVi = LocalizeQuestTitle(q.title, q.questKey);
                    string stepTag = q.steps.Count > 1 ? $" ({doneSteps}/{q.steps.Count} bước)" : "";
                    GUI.Label(new Rect(x + 10f, ry, w - 18f, 19f), $"📜 [{typeVi}] {titleVi}{stepTag}", GameHudTheme.TaskActiveStyle);
                    ry += 19f;

                    int drawnSteps = 0;
                    for (int s = 0; s < q.steps.Count && drawnSteps < 3; s++)
                    {
                        var st = q.steps[s];
                        if (st.isCompleted) continue; // Các bước đã xong tự động ẩn đi
                        drawnSteps++;

                        bool isCurrentStep = (s == activeStepIdx);
                        string prefix = isCurrentStep ? "   ▶ " : "   ⏳ ";
                        GUIStyle stStyle = isCurrentStep ? GameHudTheme.TaskActiveStyle : GameHudTheme.TaskLockedStyle;
                        string mapHint = (st.targetType == "KILL" && st.spawnMapIndex > 0) ? $" [Map {st.spawnMapIndex}]" : "";
                        string verbVi = LocalizeActionVerb(st.targetType);
                        string targetVi = LocalizeTargetName(st.targetId, st.targetType);
                        string stepLine = q.steps.Count > 1
                            ? (isCurrentStep
                                ? $"{prefix}B{s + 1} (Đang làm): {verbVi} {targetVi} ({st.currentCount}/{st.targetCount}){mapHint}"
                                : $"{prefix}B{s + 1} (Chờ xong B{s}): {verbVi} {targetVi} (0/{st.targetCount})")
                            : $"{prefix}{verbVi}: {targetVi} ({st.currentCount}/{st.targetCount}){mapHint}";

                        GUI.Label(new Rect(x + 10f, ry, w - 18f, 19f), stepLine, stStyle);
                        ry += 20f;
                    }
                    ry += 5f;
                }
            }
            else
            {
                Rect pill = new Rect(x, topY, 188f, GameHudTheme.QuestPillHeight);
                GameHudTheme.DrawCard(pill, GameHudTheme.AccentAmber, 0.88f);
                if (GUI.Button(pill, $"🌐 Nhiệm Vụ ({incompleteCount}) [P]", GameHudTheme.PillBtnStyle))
                {
                    showWebQuestBox = true;
                }
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
