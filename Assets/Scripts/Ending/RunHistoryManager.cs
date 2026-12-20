using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using ProjectShrink.Campaign;
using ProjectShrink.Room5;
using ProjectShrink.UI;

namespace ProjectShrink.Ending
{
    /// <summary>
    /// Theo dõi & lưu trữ toàn bộ lịch sử lượt chơi (Run History) xuyên suốt 7 Map:
    /// - Thời gian hoàn thành từng Map (1 -> 7)
    /// - Danh sách vật phẩm đã sử dụng & số lần dùng
    /// - Số lần chết & mức độc tố cuối lượt
    /// - Ending đạt được (Ending 1..4 hoặc Game Over Độc 100%)
    /// Tự động khởi chạy (DontDestroyOnLoad) và lưu bền vững theo từng tài khoản vào PlayerPrefs.
    /// </summary>
    public class RunHistoryManager : MonoBehaviour
    {
        public static RunHistoryManager Instance { get; private set; }

        /// <summary>Cờ báo hiệu người chơi vừa quay về Menu chính sau khi hoàn thành (hoặc kết thúc) lượt chơi.</summary>
        public static bool JustFinishedGameForMainMenu { get; set; } = false;

        private const string HistoryPrefsPrefix = "PS_RUN_HISTORY_V1_";
        private const string CompletedOncePrefsPrefix = "PS_COMPLETED_ONCE_V1_";
        private const int MaxStoredRuns = 30;

        /// <summary>Tổng thời gian đếm ngược cho toàn chiến dịch 7 Map (mặc định 30 phút = 1800 giây).</summary>
        public const float DefaultCountdownSeconds = 1800f;

        [Header("Đồng Hồ Đếm Ngược Xuyên Suốt 7 Map")]
        public float countdownLimitSeconds = DefaultCountdownSeconds;
        public bool showCountdownHud = true;

        // Trạng thái đồng bộ Backend gần nhất
        public static string LastBackendSyncStatus { get; private set; } = "";
        public static bool LastBackendSyncSucceeded { get; private set; } = false;

        // Trạng thái lượt chơi hiện tại (Active Run)
        private bool hasActiveRun = false;
        private bool hasFinalizedCurrentRun = false;
        private bool timeoutTriggeredForCurrentRun = false;
        private string activeRunId = "";
        private string activeStartedAtIso = "";
        private float activeTotalSeconds = 0f;
        private float remainingCountdownSeconds = DefaultCountdownSeconds;
        private int activeDeaths = 0;
        private int currentMapNumber = 0;
        private int highestMapReached = 0;

        private GUIStyle hudTimerStyle;
        private GUIStyle hudSubStyle;

        public static float ActiveTotalSeconds => Instance != null ? Instance.activeTotalSeconds : 0f;
        public static float RemainingCountdownSeconds => Instance != null ? Instance.remainingCountdownSeconds : DefaultCountdownSeconds;
        public static float CountdownLimitSeconds => Instance != null ? Instance.countdownLimitSeconds : DefaultCountdownSeconds;
        public static bool IsCountdownActive => Instance != null && Instance.hasActiveRun && !Instance.hasFinalizedCurrentRun && Instance.currentMapNumber >= 1 && Instance.currentMapNumber <= 7;

        private readonly MapRunStat[] activeMapStats = new MapRunStat[7];
        private readonly Dictionary<string, UsedItemStat> activeUsedItems = new Dictionary<string, UsedItemStat>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] DefaultMapNames =
        {
            "Map 1: Phòng Mổ Phẫu Thuật",
            "Map 2: Hệ Thống Ống Thông Gió",
            "Map 3: Phòng Kho Hóa Chất",
            "Map 4: Khu Nuôi Cấy & Tổ Nhện",
            "Map 5: Phòng An Ninh & Bẫy Laser",
            "Map 6: Phòng Nghiên Cứu Huyết Thanh",
            "Map 7: Phòng Lõi Trung Tâm & Boss"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            JustFinishedGameForMainMenu = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static RunHistoryManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;

            RunHistoryManager existing = FindAnyObjectByType<RunHistoryManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("RunHistoryManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<RunHistoryManager>();
            return Instance;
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
            InitializeMapStatTemplates();
            HandleSceneEntered(SceneManager.GetActiveScene().name);
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void InitializeMapStatTemplates()
        {
            for (int i = 0; i < 7; i++)
            {
                string scene = i < Campaign7MapManager.AllMaps.Length ? Campaign7MapManager.AllMaps[i].sceneName : $"Map{i + 1}";
                string title = i < Campaign7MapManager.AllMaps.Length ? Campaign7MapManager.AllMaps[i].displayName : DefaultMapNames[i];
                activeMapStats[i] = new MapRunStat
                {
                    mapNumber = i + 1,
                    sceneName = scene,
                    mapDisplayName = title,
                    timeSpentSeconds = 0f,
                    visited = false,
                    completed = false,
                    deathsInMap = 0
                };
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            HandleSceneEntered(scene.name);
        }

        private void HandleSceneEntered(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return;

            if (string.Equals(sceneName, "login", StringComparison.OrdinalIgnoreCase))
            {
                currentMapNumber = 0;
                return;
            }

            int nextMapNum = ResolveMapNumber(sceneName);
            if (!hasActiveRun || hasFinalizedCurrentRun)
            {
                BeginNewActiveRun(nextMapNum);
            }
            else if (nextMapNum > 0)
            {
                // Nếu người chơi tiến sang Map cao hơn, đánh dấu Map trước đó đã hoàn thành nếu có quest done
                if (nextMapNum > highestMapReached && highestMapReached >= 1 && highestMapReached <= 7)
                {
                    activeMapStats[highestMapReached - 1].completed = true;
                }
                currentMapNumber = nextMapNum;
                if (nextMapNum > highestMapReached) highestMapReached = nextMapNum;
                activeMapStats[nextMapNum - 1].visited = true;
            }
        }

        private void BeginNewActiveRun(int initialMapNum)
        {
            InitializeMapStatTemplates();
            activeUsedItems.Clear();
            activeRunId = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            activeStartedAtIso = DateTime.Now.ToString("o");
            activeTotalSeconds = 0f;
            countdownLimitSeconds = Mathf.Max(60f, countdownLimitSeconds);
            remainingCountdownSeconds = countdownLimitSeconds;
            timeoutTriggeredForCurrentRun = false;
            activeDeaths = 0;
            hasActiveRun = true;
            hasFinalizedCurrentRun = false;
            LastBackendSyncStatus = "";
            LastBackendSyncSucceeded = false;

            currentMapNumber = initialMapNum;
            highestMapReached = Mathf.Max(0, initialMapNum);
            if (initialMapNum >= 1 && initialMapNum <= 7)
            {
                activeMapStats[initialMapNum - 1].visited = true;
            }
        }

        public static void ResetActiveRun()
        {
            if (Instance != null)
            {
                Instance.hasActiveRun = false;
                Instance.hasFinalizedCurrentRun = false;
                Instance.timeoutTriggeredForCurrentRun = false;
                Instance.InitializeMapStatTemplates();
                Instance.activeUsedItems.Clear();
                Instance.activeTotalSeconds = 0f;
                Instance.remainingCountdownSeconds = Mathf.Max(60f, Instance.countdownLimitSeconds);
                Instance.activeDeaths = 0;
                Instance.currentMapNumber = 0;
                Instance.highestMapReached = 0;
            }
        }

        private void Update()
        {
            if (!hasActiveRun || hasFinalizedCurrentRun) return;
            if (currentMapNumber < 1 || currentMapNumber > 7) return;
            if (Time.timeScale <= 0.01f) return;
            if (PlayerHealth.IsPlayerDownOrGameOver) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.5f) dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (activeMapStats[currentMapNumber - 1] == null)
            {
                InitializeMapStatTemplates();
            }

            activeTotalSeconds += dt;
            activeMapStats[currentMapNumber - 1].timeSpentSeconds += dt;
            activeMapStats[currentMapNumber - 1].visited = true;

            // Đếm ngược xuyên suốt 7 Map
            remainingCountdownSeconds = Mathf.Max(0f, countdownLimitSeconds - activeTotalSeconds);
            if (remainingCountdownSeconds <= 0f && !timeoutTriggeredForCurrentRun)
            {
                timeoutTriggeredForCurrentRun = true;
                PlayerHealth ph = PlayerHealth.Instance != null ? PlayerHealth.Instance : FindAnyObjectByType<PlayerHealth>();
                if (ph != null)
                {
                    ph.TriggerTimeoutGameOver();
                }
                else
                {
                    FinalizeGameOverRun(25f, 0f, 100f, isTimeout: true);
                }
                return;
            }

            SyncCompletedStateForCurrentMap();
        }

        private void SyncCompletedStateForCurrentMap()
        {
            if (currentMapNumber < 1 || currentMapNumber > 7) return;
            if (activeMapStats[currentMapNumber - 1] == null) InitializeMapStatTemplates();

            if (currentMapNumber == 1 && PlayerPrefs.GetInt("PS_MAP1_QUEST_COMPLETED", 0) == 1)
                activeMapStats[0].completed = true;
            else if (currentMapNumber == 2 && PlayerPrefs.GetInt("QUEST_MAP2_MS_ROOM2_ENTER_MAP3", 0) == 1)
                activeMapStats[1].completed = true;
            else if (currentMapNumber == 3 && PlayerPrefs.GetInt("QUEST_MAIN_MAP3_COMPLETED", 0) == 1)
                activeMapStats[2].completed = true;
            else if (currentMapNumber == 5 && Room5QuestManager.Instance != null && Room5QuestManager.Instance.mission4OverrideDone)
                activeMapStats[4].completed = true;
            else if (currentMapNumber == 6 && PlayerPrefs.GetInt("PS_MAP6_QUEST_COMPLETED", 0) == 1)
                activeMapStats[5].completed = true;
            else if (currentMapNumber == 7 && PlayerPrefs.GetInt("PS_MAP7_QUEST_COMPLETED", 0) == 1)
                activeMapStats[6].completed = true;
        }

        public static void MarkMapCompleted(int mapNumber)
        {
            RunHistoryManager mgr = EnsureInstance();
            if (mgr == null || !mgr.hasActiveRun) return;
            if (mapNumber >= 1 && mapNumber <= 7)
            {
                if (mgr.activeMapStats[mapNumber - 1] == null) mgr.InitializeMapStatTemplates();
                mgr.activeMapStats[mapNumber - 1].visited = true;
                mgr.activeMapStats[mapNumber - 1].completed = true;
            }
        }

        public static void NotifyItemUsed(string itemId, string itemName = null)
        {
            RunHistoryManager mgr = EnsureInstance();
            if (mgr == null) return;
            if (!mgr.hasActiveRun || mgr.hasFinalizedCurrentRun)
            {
                int mapNum = ResolveMapNumber(SceneManager.GetActiveScene().name);
                if (mapNum > 0) mgr.BeginNewActiveRun(mapNum);
            }
            if (!mgr.hasActiveRun) return;
            if (string.IsNullOrEmpty(itemId)) return;

            string displayName = itemName;
            if (string.IsNullOrEmpty(displayName))
            {
                InventoryManager.GetItemDefinition(itemId, out displayName, out _, out _, out _);
            }
            if (string.IsNullOrEmpty(displayName)) displayName = itemId;

            if (!mgr.activeUsedItems.TryGetValue(itemId, out UsedItemStat stat))
            {
                stat = new UsedItemStat
                {
                    itemId = itemId,
                    itemName = displayName,
                    useCount = 0
                };
                mgr.activeUsedItems[itemId] = stat;
            }
            stat.itemName = displayName;
            stat.useCount++;
        }

        public static void NotifyPlayerDeath()
        {
            RunHistoryManager mgr = EnsureInstance();
            if (mgr == null || !mgr.hasActiveRun || mgr.hasFinalizedCurrentRun) return;

            mgr.activeDeaths++;
            if (mgr.currentMapNumber >= 1 && mgr.currentMapNumber <= 7)
            {
                mgr.activeMapStats[mgr.currentMapNumber - 1].deathsInMap++;
            }
        }

        public static RunRecord FinalizeVictoryRun(
            EndingEvaluationResult eval,
            float map7ElapsedSeconds,
            int enemiesDefeated,
            float remainingHp,
            float maxHp,
            string rankGrade)
        {
            RunHistoryManager mgr = EnsureInstance();
            if (mgr == null) return null;
            if (!mgr.hasActiveRun) mgr.BeginNewActiveRun(7);
            if (mgr.hasFinalizedCurrentRun)
            {
                var existingRuns = GetAllRuns();
                return existingRuns.Count > 0 ? existingRuns[0] : null;
            }

            mgr.activeMapStats[6].visited = true;
            mgr.activeMapStats[6].completed = true;
            if (mgr.activeMapStats[6].timeSpentSeconds < 0.5f && map7ElapsedSeconds > 0f)
            {
                mgr.activeMapStats[6].timeSpentSeconds = map7ElapsedSeconds;
            }
            mgr.activeTotalSeconds = Mathf.Max(mgr.activeTotalSeconds, map7ElapsedSeconds);

            RunRecord record = mgr.BuildRunRecord(
                isVictory: true,
                endingNumber: Mathf.Clamp(eval.endingNumber, 1, 4),
                endingId: eval.endingId,
                endingTitle: eval.title,
                endingSubtitle: eval.subtitle,
                endingSummary: eval.summary,
                map7ElapsedSeconds: map7ElapsedSeconds,
                poisonPercent: eval.poisonPercent,
                remainingLives: eval.remainingLives,
                enemiesDefeated: enemiesDefeated,
                remainingHp: remainingHp,
                maxHp: maxHp,
                hasUsb: eval.hasAllUsbs,
                usedAntidote: eval.usedAntidote,
                rankGrade: rankGrade
            );

            mgr.hasFinalizedCurrentRun = true;
            SaveRecordToPrefs(record);
            MarkCompletedGameOnce();
            mgr.StartCoroutine(mgr.SyncRunRecordToBackendRoutine(record));
            return record;
        }

        public static RunRecord FinalizeGameOverRun(float poisonPercent, float remainingHp, float maxHp, bool isTimeout = false)
        {
            RunHistoryManager mgr = EnsureInstance();
            if (mgr == null) return null;
            if (!mgr.hasActiveRun)
            {
                int mapNum = ResolveMapNumber(SceneManager.GetActiveScene().name);
                if (mapNum <= 0) mapNum = 1;
                mgr.BeginNewActiveRun(mapNum);
            }
            if (mgr.hasFinalizedCurrentRun)
            {
                var existingRuns = GetAllRuns();
                return existingRuns.Count > 0 ? existingRuns[0] : null;
            }

            EndingPresentationData failData = EndingCatalog.GetPresentationData(0);
            bool hasUsb = (InventoryManager.Instance != null && InventoryManager.Instance.HasItem(ItemModelFactory.IdResearchUsb, 1))
                          || PlayerPrefs.GetInt("PS_USB_COLLECTED", 0) >= 1;
            bool usedAntidote = PlayerHealth.UsedAntidote || PlayerPrefs.GetInt("PS_USED_ANTIDOTE_GIANT", 0) == 1;

            RunRecord record = mgr.BuildRunRecord(
                isVictory: false,
                endingNumber: 0,
                endingId: isTimeout ? "GAMEOVER_TIMEOUT" : failData.endingId,
                endingTitle: isTimeout ? "THUA CUỘC: HẾT THỜI GIAN (00:00)" : failData.title,
                endingSubtitle: isTimeout ? "Đồng hồ đếm ngược 7 Map đã chạm 00:00 trước khi thoát khỏi Black Core" : failData.subtitle,
                endingSummary: isTimeout ? "Thời gian giải cứu đã cạn kiệt trước khi kích hoạt Máy Phục Hồi Kích Thước." : failData.epilogueQuote,
                map7ElapsedSeconds: mgr.activeMapStats[6].timeSpentSeconds,
                poisonPercent: poisonPercent,
                remainingLives: isTimeout ? (PlayerHealth.Instance != null ? PlayerHealth.Instance.GetRemainingLives() : 0) : 0,
                enemiesDefeated: 0,
                remainingHp: remainingHp,
                maxHp: maxHp,
                hasUsb: hasUsb,
                usedAntidote: usedAntidote,
                rankGrade: isTimeout ? "F (Hết Giờ)" : "F (Hết 3 Mạng)",
                isTimeout: isTimeout
            );

            mgr.hasFinalizedCurrentRun = true;
            SaveRecordToPrefs(record);
            mgr.StartCoroutine(mgr.SyncRunRecordToBackendRoutine(record));
            return record;
        }

        private RunRecord BuildRunRecord(
            bool isVictory,
            int endingNumber,
            string endingId,
            string endingTitle,
            string endingSubtitle,
            string endingSummary,
            float map7ElapsedSeconds,
            float poisonPercent,
            int remainingLives,
            int enemiesDefeated,
            float remainingHp,
            float maxHp,
            bool hasUsb,
            bool usedAntidote,
            string rankGrade,
            bool isTimeout = false)
        {
            float sumMapTimes = 0f;
            List<MapRunStat> copiedMaps = new List<MapRunStat>(7);
            for (int i = 0; i < 7; i++)
            {
                MapRunStat src = activeMapStats[i];
                sumMapTimes += src.timeSpentSeconds;
                copiedMaps.Add(new MapRunStat
                {
                    mapNumber = src.mapNumber,
                    sceneName = src.sceneName,
                    mapDisplayName = src.mapDisplayName,
                    timeSpentSeconds = src.timeSpentSeconds,
                    visited = src.visited,
                    completed = src.completed,
                    deathsInMap = src.deathsInMap
                });
            }

            List<UsedItemStat> copiedItems = new List<UsedItemStat>();
            foreach (var kv in activeUsedItems)
            {
                copiedItems.Add(new UsedItemStat
                {
                    itemId = kv.Value.itemId,
                    itemName = kv.Value.itemName,
                    useCount = kv.Value.useCount
                });
            }
            copiedItems.Sort((a, b) => b.useCount.CompareTo(a.useCount));

            string accId = GetCurrentAccountSuffix();
            string accName = (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentUser.username))
                ? AuthManager.Instance.CurrentUser.username
                : "Khách (Offline)";

            DateTime now = DateTime.Now;
            return new RunRecord
            {
                runId = activeRunId,
                accountId = accId,
                accountName = accName,
                startedAtIso = activeStartedAtIso,
                endedAtIso = now.ToString("o"),
                endedAtDisplay = now.ToString("dd/MM/yyyy HH:mm"),
                isVictory = isVictory,
                isTimeout = isTimeout,
                endingNumber = endingNumber,
                endingId = endingId,
                endingTitle = endingTitle,
                endingSubtitle = endingSubtitle,
                endingSummary = endingSummary,
                totalDurationSeconds = Mathf.Max(activeTotalSeconds, sumMapTimes),
                countdownLimitSeconds = countdownLimitSeconds,
                remainingCountdownSeconds = Mathf.Max(0f, remainingCountdownSeconds),
                map7DurationSeconds = map7ElapsedSeconds,
                finalPoisonPercent = poisonPercent,
                remainingLives = remainingLives,
                deathCount = activeDeaths,
                enemiesDefeated = enemiesDefeated,
                remainingHp = remainingHp,
                maxHp = maxHp,
                hasResearchUsb = hasUsb,
                usedGiantAntidote = usedAntidote,
                rankGrade = rankGrade,
                mapStats = copiedMaps,
                usedItems = copiedItems
            };
        }

        private static string GetCurrentAccountSuffix()
        {
            if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.CurrentUser.id))
            {
                return AuthManager.Instance.CurrentUser.id;
            }
            return "local_guest";
        }

        private static void SaveRecordToPrefs(RunRecord record)
        {
            if (record == null) return;
            string key = HistoryPrefsPrefix + GetCurrentAccountSuffix();
            RunHistoryCollection col = LoadCollectionByKey(key);
            col.runs.Insert(0, record);
            if (col.runs.Count > MaxStoredRuns)
            {
                col.runs.RemoveRange(MaxStoredRuns, col.runs.Count - MaxStoredRuns);
            }
            PlayerPrefs.SetString(key, JsonUtility.ToJson(col));
            PlayerPrefs.SetString("PS_LAST_HISTORY_ACCOUNT_SUFFIX", GetCurrentAccountSuffix());
            PlayerPrefs.Save();
        }

        private static RunHistoryCollection LoadCollectionByKey(string key)
        {
            string raw = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(raw)) return new RunHistoryCollection();
            try
            {
                RunHistoryCollection col = JsonUtility.FromJson<RunHistoryCollection>(raw);
                if (col == null || col.runs == null) return new RunHistoryCollection();
                return col;
            }
            catch
            {
                return new RunHistoryCollection();
            }
        }

        public static List<RunRecord> GetAllRuns()
        {
            string suffix = GetCurrentAccountSuffix();
            string key = HistoryPrefsPrefix + suffix;
            RunHistoryCollection col = LoadCollectionByKey(key);

            // Nếu đang ở màn hình Login chưa đăng nhập, hiển thị lịch sử của tài khoản vừa chơi xong gần nhất (nếu có)
            if (col.runs.Count == 0 && string.Equals(suffix, "local_guest", StringComparison.Ordinal))
            {
                string lastSuffix = PlayerPrefs.GetString("PS_LAST_HISTORY_ACCOUNT_SUFFIX", "");
                if (!string.IsNullOrEmpty(lastSuffix) && !string.Equals(lastSuffix, "local_guest", StringComparison.Ordinal))
                {
                    col = LoadCollectionByKey(HistoryPrefsPrefix + lastSuffix);
                }
            }
            return col.runs;
        }

        public static RunRecord GetLatestVictoryRun()
        {
            List<RunRecord> runs = GetAllRuns();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i] != null && runs[i].isVictory) return runs[i];
            }
            return null;
        }

        public static bool HasAnyHistory()
        {
            return GetAllRuns().Count > 0;
        }

        public static bool HasCompletedGame()
        {
            if (PlayerPrefs.GetInt("PS_GAME_COMPLETED", 0) == 1) return true;
            if (PlayerPrefs.GetInt(CompletedOncePrefsPrefix + GetCurrentAccountSuffix(), 0) == 1) return true;
            return GetLatestVictoryRun() != null;
        }

        public static void MarkCompletedGameOnce()
        {
            PlayerPrefs.SetInt(CompletedOncePrefsPrefix + GetCurrentAccountSuffix(), 1);
            PlayerPrefs.Save();
        }

        public static HashSet<int> GetUnlockedEndingNumbers()
        {
            HashSet<int> set = new HashSet<int>();
            List<RunRecord> runs = GetAllRuns();
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i] != null && runs[i].isVictory && runs[i].endingNumber >= 1 && runs[i].endingNumber <= 4)
                {
                    set.Add(runs[i].endingNumber);
                }
            }
            return set;
        }

        public static void ClearHistory()
        {
            string suffix = GetCurrentAccountSuffix();
            PlayerPrefs.DeleteKey(HistoryPrefsPrefix + suffix);
            if (string.Equals(suffix, "local_guest", StringComparison.Ordinal))
            {
                string lastSuffix = PlayerPrefs.GetString("PS_LAST_HISTORY_ACCOUNT_SUFFIX", "");
                if (!string.IsNullOrEmpty(lastSuffix))
                {
                    PlayerPrefs.DeleteKey(HistoryPrefsPrefix + lastSuffix);
                }
            }
            PlayerPrefs.Save();
        }

        public static int ResolveMapNumber(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return 0;
            for (int i = 0; i < Campaign7MapManager.AllMaps.Length; i++)
            {
                if (string.Equals(Campaign7MapManager.AllMaps[i].sceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    return Campaign7MapManager.AllMaps[i].mapNumber;
                }
            }
            if (sceneName.IndexOf("map1", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 0;
        }

        public static string FormatDuration(float seconds)
        {
            int total = Mathf.Max(0, Mathf.RoundToInt(seconds));
            int hours = total / 3600;
            int mins = (total % 3600) / 60;
            int secs = total % 60;
            if (hours > 0) return $"{hours:00}:{mins:00}:{secs:00}";
            return $"{mins:00}:{secs:00}";
        }

        // =========================================================================
        // ĐỒNG BỘ THỜI GIAN TỪNG MÀN (MAP 1 → MAP 7) & TỔNG THỜI GIAN LÊN BACKEND
        // =========================================================================
        private IEnumerator SyncRunRecordToBackendRoutine(RunRecord record)
        {
            if (record == null) yield break;

            string jwtToken = null;
            if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
                jwtToken = AuthManager.Instance.CurrentToken;
            else if (PlayerPrefs.HasKey("USER_JWT_TOKEN"))
                jwtToken = PlayerPrefs.GetString("USER_JWT_TOKEN");

            if (string.IsNullOrEmpty(jwtToken))
            {
                LastBackendSyncSucceeded = false;
                LastBackendSyncStatus = "💾 Đã lưu cục bộ (chưa đăng nhập tài khoản Server).";
                yield break;
            }

            string jsonBody = JsonUtility.ToJson(record);
            string url = ApiConfig.GAME_RUNS;

            using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
            {
                byte[] raw = Encoding.UTF8.GetBytes(jsonBody);
                req.uploadHandler = new UploadHandlerRaw(raw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + jwtToken);
                req.timeout = 8;

                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    LastBackendSyncSucceeded = true;
                    LastBackendSyncStatus = "☁️ Đã gửi thời gian 7 Map & kết quả lượt chơi lên Server!";
                    Debug.Log($"✅ [RunHistoryManager] Synced run '{record.runId}' (Total={FormatDuration(record.totalDurationSeconds)}) to {url}");
                }
                else
                {
                    LastBackendSyncSucceeded = false;
                    LastBackendSyncStatus = $"⚠️ Lưu cục bộ (Backend chưa phản hồi: {req.responseCode})";
                    Debug.LogWarning($"⚠️ [RunHistoryManager] Failed to sync run to {url}: {req.error} ({req.downloadHandler?.text})");
                }
            }
        }

        // =========================================================================
        // HUD ĐỒNG HỒ ĐẾM NGƯỢC XUYÊN SUỐT 7 MAP (GÓC DƯỚI TRÁI — NGAY TRÊN NÚT CHỌN MAP)
        // =========================================================================
        private void OnGUI()
        {
            if (!showCountdownHud || !hasActiveRun || hasFinalizedCurrentRun) return;
            if (currentMapNumber < 1 || currentMapNumber > 7) return;
            if (PlayerHealth.IsPlayerDownOrGameOver) return;
            if (PlayerController.IsInputLockedByUI) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;
            if (InGameSettingsMenu.IsMenuOpen || RunHistoryUI.IsHistoryOpen) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float _, out float vH);

            if (hudTimerStyle == null)
            {
                hudTimerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }
            if (hudSubStyle == null)
            {
                hudSubStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            // Canh thẳng mép trái/phải đúng bằng nút [MAP X/7 • [M] Chọn Map] (x=12, w=204, y=vH-36) và nằm ngay phía trên 6px
            float boxW = 204f;
            float boxH = 32f;
            float bx = 12f;
            float by = vH - 74f;

            bool isCritical = remainingCountdownSeconds <= 60f;
            bool isWarning = !isCritical && remainingCountdownSeconds <= 300f;
            float pulse = isCritical ? (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8f)) : 1f;

            Color accent = isCritical
                ? new Color(1.0f, 0.22f, 0.28f, pulse)
                : (isWarning ? new Color(1.0f, 0.72f, 0.20f, 1f) : GameHudTheme.AccentCyan);

            GameHudTheme.DrawCard(new Rect(bx, by, boxW, boxH), accent, 0.88f);

            float currentMapSec = (activeMapStats[currentMapNumber - 1] != null)
                ? activeMapStats[currentMapNumber - 1].timeSpentSeconds
                : 0f;

            hudTimerStyle.normal.textColor = accent;
            hudSubStyle.normal.textColor = GameHudTheme.TextMuted;

            GUI.Label(new Rect(bx + 6f, by + 2f, boxW - 12f, 16f),
                $"⏱ CÒN LẠI: {FormatDuration(remainingCountdownSeconds)}", hudTimerStyle);
            GUI.Label(new Rect(bx + 6f, by + 16f, boxW - 12f, 14f),
                $"Map {currentMapNumber}: {FormatDuration(currentMapSec)}  •  Tổng: {FormatDuration(activeTotalSeconds)}", hudSubStyle);

            GUI.matrix = prevMatrix;
        }
    }
}
