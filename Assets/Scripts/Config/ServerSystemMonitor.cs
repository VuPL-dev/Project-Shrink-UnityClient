using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace ProjectShrink.Config
{
    /// <summary>
    /// Hệ thống Giám sát Server, Đo Ping/DB, Báo cáo Room đang mở (Map 1-7),
    /// Nhận Thông báo Toàn Server (Global Broadcast) & Đếm Ngược Bảo Trì 10s đồng bộ với Web Admin:
    /// - Tự động chạy xuyên suốt mọi Scene (DontDestroyOnLoad).
    /// - Mỗi 1.5s (hoặc 1.0s khi đang đếm ngược bảo trì) gửi Heartbeat về /api/v1/system/heartbeat.
    /// </summary>
    public class ServerSystemMonitor : MonoBehaviour
    {
        public static ServerSystemMonitor Instance { get; private set; }

        public static bool IsServerOnline { get; private set; } = false;
        public static int PingMs { get; private set; } = -1;
        public static bool DbConnected { get; private set; } = false;
        public static int DbLatencyMs { get; private set; } = -1;
        public static string ServerStatus { get; private set; } = "CHECKING"; // ONLINE | MAINTENANCE_COUNTDOWN | MAINTENANCE | OFFLINE
        public static int OpenRoomsCount { get; private set; } = 0;
        public static int TotalDefinedRooms { get; private set; } = 7;
        public static float CoinMultiplier { get; private set; } = 1.0f;
        public static string Motd { get; private set; } = "";
        public static string MaintenanceReason { get; private set; } = "Hệ thống đang tạm dừng để bảo trì định kỳ.";
        public static bool IsMaintenanceActive => ServerStatus == "MAINTENANCE";
        public static bool IsMaintenanceCountdown => ServerStatus == "MAINTENANCE_COUNTDOWN";

        private static readonly HashSet<int> s_lockedMaps = new HashSet<int>();
        private static string s_sessionId;

        [Serializable]
        private class HeartbeatRequestDto
        {
            public string sessionId;
            public string userId;
            public string username;
            public string sceneName;
            public int mapNumber;
            public int hp;
            public int maxHp;
            public int poisonPct;
            public int remainingLives;
            public int coins;
            public int gold;
            public int clientPingMs;
        }

        [Serializable]
        private class DatabaseStatusDto
        {
            public string type;
            public string status;
            public int latencyMs;
        }

        [Serializable]
        private class RoomsSummaryDto
        {
            public int openRoomsCount;
            public int totalDefinedRooms;
            public int totalOnlineClients;
            public int[] lockedMaps;
        }

        [Serializable]
        private class MaintenanceDto
        {
            public bool isMaintenance;
            public string status;
            public string reason;
            public int countdownDurationSec;
            public long remainingMs;
            public int remainingSeconds;
        }

        [Serializable]
        private class BroadcastDto
        {
            public string id;
            public string message;
            public string type;
            public int durationSec;
            public long remainingMs;
        }

        [Serializable]
        private class ExtraGameConfigDto
        {
            public float coinMultiplier = 1f;
            public string motd;
            public int[] lockedMaps;
        }

        [Serializable]
        private class SystemStatusDataDto
        {
            public string serverStatus;
            public bool isMaintenance;
            public int uptimeSeconds;
            public DatabaseStatusDto database;
            public RoomsSummaryDto roomsSummary;
            public MaintenanceDto maintenance;
            public BroadcastDto broadcast;
            public ExtraGameConfigDto gameConfig;
        }

        [Serializable]
        private class SystemStatusEnvelope
        {
            public bool success;
            public string message;
            public SystemStatusDataDto data;
        }

        // Trạng thái Thông báo toàn Server
        private string activeBroadcastId = "";
        private string dismissedBroadcastId = "";
        private string activeBroadcastMsg = "";
        private string activeBroadcastType = "INFO";
        private float broadcastRemainingSec = 0f;

        // Trạng thái Đếm ngược Bảo trì 10s & Khóa Bảo trì
        private float maintenanceRemainingSec = 0f;
        private int maintenanceTotalSec = 10;
        private string maintenanceReason = "Hệ thống đang tạm dừng để bảo trì định kỳ.";
        private int lastTickedSecond = -1;
        private bool autoSavedBeforeMaintenance = false;
        private bool wasLockedByMaintenance = false;

        // GUI Styles
        private static GUIStyle s_pillStyle;
        private static GUIStyle s_bannerTitleStyle;
        private static GUIStyle s_bannerBodyStyle;
        private static GUIStyle s_modalTitleStyle;
        private static GUIStyle s_modalBodyStyle;
        private static GUIStyle s_btnStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            IsServerOnline = false;
            PingMs = -1;
            DbConnected = false;
            DbLatencyMs = -1;
            ServerStatus = "CHECKING";
            OpenRoomsCount = 0;
            CoinMultiplier = 1.0f;
            Motd = "";
            s_lockedMaps.Clear();
            s_sessionId = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static ServerSystemMonitor EnsureInstance()
        {
            if (Instance != null) return Instance;
            ServerSystemMonitor existing = FindAnyObjectByType<ServerSystemMonitor>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("ServerSystemMonitor");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ServerSystemMonitor>();
            return Instance;
        }

        public static bool IsMapLockedByAdmin(int mapNumber)
        {
            return s_lockedMaps.Contains(mapNumber);
        }

        public static string GetCompactHealthSummary()
        {
            if (!IsServerOnline)
            {
                return "🔴 Server: OFFLINE  |  Ping: -- ms  |  PostgreSQL: Offline";
            }

            string st = ServerStatus == "MAINTENANCE"
                ? "🟠 ĐANG BẢO TRÌ"
                : (ServerStatus == "MAINTENANCE_COUNTDOWN" ? "⏳ SẮP BẢO TRÌ" : "🟢 ONLINE");
            string db = DbConnected
                ? $"Connected ({Mathf.Max(1, DbLatencyMs)}ms)"
                : "Disconnected";
            return $"{st}  |  ⚡ Ping: {Mathf.Max(1, PingMs)}ms  |  🗄️ DB: {db}  |  🚪 Room mở: {OpenRoomsCount}/{TotalDefinedRooms}";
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

            if (string.IsNullOrEmpty(s_sessionId))
            {
                s_sessionId = "unity_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            }
        }

        private void Start()
        {
            StartCoroutine(HeartbeatLoopRoutine());
        }

        private void Update()
        {
            // Giảm mượt thời gian hiển thị Thông báo toàn Server
            if (broadcastRemainingSec > 0f)
            {
                broadcastRemainingSec -= Time.unscaledDeltaTime;
                if (broadcastRemainingSec <= 0f)
                {
                    broadcastRemainingSec = 0f;
                    activeBroadcastId = "";
                }
            }

            // Giảm mượt bộ đếm ngược Bảo trì 10s khớp với Server
            if (ServerStatus == "MAINTENANCE_COUNTDOWN" && maintenanceRemainingSec > 0f)
            {
                maintenanceRemainingSec = Mathf.Max(0f, maintenanceRemainingSec - Time.unscaledDeltaTime);
                int secCeil = Mathf.CeilToInt(maintenanceRemainingSec);

                if (secCeil > 0 && secCeil != lastTickedSecond)
                {
                    lastTickedSecond = secCeil;
                    GameAudioManager.PlayClick();
                }

                // Ở giây thứ 3: tự động đẩy toàn bộ giao dịch Ví chưa sync lên Server trước khi khóa bảo trì
                if (!autoSavedBeforeMaintenance && maintenanceRemainingSec <= 3.2f)
                {
                    autoSavedBeforeMaintenance = true;
                    if (ProjectShrink.Shop.WalletManager.Instance != null)
                    {
                        ProjectShrink.Shop.WalletManager.Instance.SyncPendingTransactionsAndPullBalance();
                    }
                }
            }

            // Khóa/Mở điều khiển nhân vật & đóng băng quái vật (Time.timeScale = 0) khi Server vào hoặc thoát chế độ Bảo Trì
            bool inGameplayScene = !IsLoginScene();
            if (ServerStatus == "MAINTENANCE" && inGameplayScene)
            {
                if (!wasLockedByMaintenance)
                {
                    wasLockedByMaintenance = true;
                    PlayerController.IsInputLockedByUI = true;
                    Time.timeScale = 0f;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    if (PlayerController.Instance != null)
                    {
                        PlayerController.Instance.ForceIdleState();
                    }
                }
                else if (Time.timeScale != 0f)
                {
                    Time.timeScale = 0f;
                }
            }
            else if (wasLockedByMaintenance && (ServerStatus == "ONLINE" || !inGameplayScene))
            {
                wasLockedByMaintenance = false;
                Time.timeScale = 1f;
                if (!PlayerHealth.IsPlayerDownOrGameOver)
                {
                    PlayerController.IsInputLockedByUI = false;
                }
                if (inGameplayScene)
                {
                    ItemPickup.ShowToast("🟢 Server đã hoàn tất bảo trì và hoạt động trở lại!");
                }
            }
        }

        private static bool IsLoginScene()
        {
            string s = SceneManager.GetActiveScene().name;
            return string.Equals(s, "login", StringComparison.OrdinalIgnoreCase);
        }

        private static int ResolveCurrentMapNumber(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return 0;
            for (int i = 0; i < ProjectShrink.Campaign.Campaign7MapManager.AllMaps.Length; i++)
            {
                if (string.Equals(ProjectShrink.Campaign.Campaign7MapManager.AllMaps[i].sceneName, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    return ProjectShrink.Campaign.Campaign7MapManager.AllMaps[i].mapNumber;
                }
            }
            if (string.Equals(sceneName, "rom3", StringComparison.OrdinalIgnoreCase)) return 3;
            return 0;
        }

        private IEnumerator HeartbeatLoopRoutine()
        {
            while (true)
            {
                yield return StartCoroutine(SendSingleHeartbeatRoutine());
                float delay = (ServerStatus == "MAINTENANCE_COUNTDOWN") ? 0.9f : 1.5f;
                yield return new WaitForSecondsRealtime(delay);
            }
        }

        private IEnumerator SendSingleHeartbeatRoutine()
        {
            string sceneName = SceneManager.GetActiveScene().name;
            int mapNum = ResolveCurrentMapNumber(sceneName);

            PlayerHealth ph = PlayerHealth.Instance;
            int curHp = ph != null ? Mathf.CeilToInt(ph.currentHealth) : 100;
            int maxHp = ph != null ? Mathf.CeilToInt(ph.maxHealth) : 100;
            int poisonPct = ph != null ? Mathf.Clamp(Mathf.RoundToInt((ph.currentPoison / Mathf.Max(1f, ph.maxPoison)) * 100f), 0, 100) : 10;
            int lives = ph != null ? ph.GetRemainingLives() : 9;

            string uid = (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null)
                ? AuthManager.Instance.CurrentUser.id
                : "";
            string uname = (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentUser.username))
                ? AuthManager.Instance.CurrentUser.username
                : "Player (Unity)";

            HeartbeatRequestDto reqPayload = new HeartbeatRequestDto
            {
                sessionId = s_sessionId,
                userId = uid,
                username = uname,
                sceneName = sceneName,
                mapNumber = mapNum,
                hp = curHp,
                maxHp = maxHp,
                poisonPct = poisonPct,
                remainingLives = lives,
                coins = PlayerHealth.Coins,
                gold = PlayerHealth.Gold,
                clientPingMs = PingMs >= 0 ? PingMs : 0
            };

            string json = JsonUtility.ToJson(reqPayload);
            Stopwatch sw = Stopwatch.StartNew();

            using (UnityWebRequest req = new UnityWebRequest(ApiConfig.SYSTEM_HEARTBEAT, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");

                string token = (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
                    ? AuthManager.Instance.CurrentToken
                    : PlayerPrefs.GetString("USER_JWT_TOKEN", "");
                if (!string.IsNullOrEmpty(token))
                {
                    req.SetRequestHeader("Authorization", "Bearer " + token);
                }

                req.timeout = 3;
                yield return req.SendWebRequest();
                sw.Stop();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    IsServerOnline = true;
                    PingMs = Mathf.Max(1, (int)sw.ElapsedMilliseconds);
                    ApplyStatusResponse(req.downloadHandler.text);
                }
                else
                {
                    IsServerOnline = false;
                    PingMs = -1;
                    DbConnected = false;
                    DbLatencyMs = -1;
                    ServerStatus = "OFFLINE";
                }
            }
        }

        private void ApplyStatusResponse(string rawJson)
        {
            if (string.IsNullOrEmpty(rawJson)) return;
            try
            {
                SystemStatusEnvelope env = JsonUtility.FromJson<SystemStatusEnvelope>(rawJson);
                if (env == null || env.data == null) return;
                SystemStatusDataDto d = env.data;

                string prevStatus = ServerStatus;
                ServerStatus = !string.IsNullOrEmpty(d.serverStatus) ? d.serverStatus : (d.isMaintenance ? "MAINTENANCE" : "ONLINE");

                if (d.database != null)
                {
                    DbConnected = string.Equals(d.database.status, "CONNECTED", StringComparison.OrdinalIgnoreCase);
                    DbLatencyMs = d.database.latencyMs;
                }

                if (d.roomsSummary != null)
                {
                    OpenRoomsCount = d.roomsSummary.openRoomsCount;
                    TotalDefinedRooms = d.roomsSummary.totalDefinedRooms > 0 ? d.roomsSummary.totalDefinedRooms : 7;
                    UpdateLockedMaps(d.roomsSummary.lockedMaps);
                }

                if (d.gameConfig != null)
                {
                    CoinMultiplier = d.gameConfig.coinMultiplier > 0.1f ? d.gameConfig.coinMultiplier : 1.0f;
                    Motd = d.gameConfig.motd ?? "";
                    if (d.gameConfig.lockedMaps != null)
                    {
                        UpdateLockedMaps(d.gameConfig.lockedMaps);
                    }
                }

                // Đồng bộ đếm ngược bảo trì 10s
                if (d.maintenance != null)
                {
                    if (!string.IsNullOrEmpty(d.maintenance.reason))
                    {
                        maintenanceReason = d.maintenance.reason;
                        MaintenanceReason = maintenanceReason;
                    }
                    if (d.maintenance.countdownDurationSec > 0)
                        maintenanceTotalSec = d.maintenance.countdownDurationSec;

                    if (ServerStatus == "MAINTENANCE_COUNTDOWN")
                    {
                        float serverRemSec = d.maintenance.remainingMs / 1000f;
                        if (prevStatus != "MAINTENANCE_COUNTDOWN" || Mathf.Abs(maintenanceRemainingSec - serverRemSec) > 0.65f)
                        {
                            maintenanceRemainingSec = serverRemSec;
                        }
                        if (prevStatus != "MAINTENANCE_COUNTDOWN")
                        {
                            autoSavedBeforeMaintenance = false;
                            lastTickedSecond = -1;
                            GameAudioManager.PlayUiOpen();
                        }
                    }
                    else
                    {
                        maintenanceRemainingSec = 0f;
                        autoSavedBeforeMaintenance = false;
                        lastTickedSecond = -1;
                    }
                }

                // Đồng bộ Thông báo toàn Server (Global Broadcast)
                if (d.broadcast != null && !string.IsNullOrEmpty(d.broadcast.id) && d.broadcast.remainingMs > 0)
                {
                    if (d.broadcast.id != dismissedBroadcastId && d.broadcast.id != activeBroadcastId)
                    {
                        activeBroadcastId = d.broadcast.id;
                        activeBroadcastMsg = d.broadcast.message ?? "";
                        activeBroadcastType = string.IsNullOrEmpty(d.broadcast.type) ? "INFO" : d.broadcast.type;
                        broadcastRemainingSec = Mathf.Max(1f, d.broadcast.remainingMs / 1000f);
                        GameAudioManager.PlayUiOpen();
                    }
                    else if (d.broadcast.id == activeBroadcastId)
                    {
                        activeBroadcastMsg = d.broadcast.message ?? activeBroadcastMsg;
                    }
                }
                else
                {
                    activeBroadcastId = "";
                    broadcastRemainingSec = 0f;
                }
            }
            catch (Exception)
            {
                // Bỏ qua lỗi parse nếu response không đúng định dạng
            }
        }

        private static void UpdateLockedMaps(int[] arr)
        {
            s_lockedMaps.Clear();
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] >= 1 && arr[i] <= 7) s_lockedMaps.Add(arr[i]);
            }
        }

        private static void EnsureStyles()
        {
            if (s_pillStyle != null) return;
            s_pillStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 10
            };
            s_pillStyle.normal.textColor = new Color(0.88f, 0.96f, 1f, 0.96f);

            s_bannerTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            s_bannerTitleStyle.normal.textColor = Color.white;

            s_bannerBodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true
            };
            s_bannerBodyStyle.normal.textColor = new Color(0.95f, 0.96f, 1f, 0.96f);

            s_modalTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 17
            };
            s_modalTitleStyle.normal.textColor = new Color(1f, 0.78f, 0.28f, 1f);

            s_modalBodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true
            };
            s_modalBodyStyle.normal.textColor = new Color(0.92f, 0.94f, 0.98f, 1f);

            s_btnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 12
            };
            s_btnStyle.normal.textColor = Color.white;
        }

        private void OnGUI()
        {
            bool isLogin = IsLoginScene();
            bool hasBroadcast = !string.IsNullOrEmpty(activeBroadcastId) && broadcastRemainingSec > 0f;
            bool hasCountdown = ServerStatus == "MAINTENANCE_COUNTDOWN" && maintenanceRemainingSec > 0f;
            bool hasMaintLock = ServerStatus == "MAINTENANCE";

            if (!isLogin && !hasBroadcast && !hasCountdown && !hasMaintLock)
            {
                return;
            }

            GUI.depth = -250;
            EnsureStyles();
            Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // 1. Trên màn hình Login: hiển thị thanh trạng thái Server Health, Ping & PostgreSQL góc dưới trái
            if (isLogin)
            {
                Rect pillRect = new Rect(14f, vH - 36f, 490f, 26f);
                Color accent = !IsServerOnline
                    ? new Color(0.92f, 0.24f, 0.30f, 1f)
                    : (ServerStatus == "MAINTENANCE" ? new Color(0.96f, 0.62f, 0.16f, 1f) : ProjectShrink.UI.GameHudTheme.AccentEmerald);
                ProjectShrink.UI.GameHudTheme.DrawCard(pillRect, accent, 0.90f);
                GUI.Label(new Rect(pillRect.x + 12f, pillRect.y, pillRect.width - 20f, pillRect.height), GetCompactHealthSummary(), s_pillStyle);

                if (hasMaintLock)
                {
                    float bw = 540f;
                    float bh = 56f;
                    Rect mBanner = new Rect((vW - bw) * 0.5f, 14f, bw, bh);
                    ProjectShrink.UI.GameHudTheme.DrawCard(mBanner, new Color(0.96f, 0.28f, 0.32f, 1f), 0.96f);
                    GUI.Label(new Rect(mBanner.x + 12f, mBanner.y + 6f, bw - 24f, 22f), "🛠️ SERVER ĐANG TẠM DỪNG BẢO TRÌ", s_bannerTitleStyle);
                    GUI.Label(new Rect(mBanner.x + 12f, mBanner.y + 28f, bw - 24f, 22f), maintenanceReason, s_bannerBodyStyle);
                }
            }

            float topBannerY = 12f;

            // 2. Banner Đếm Ngược Bảo Trì 10s (chạy ngược 10s -> 1s đồng bộ với nút trên Web Admin!)
            if (hasCountdown)
            {
                int secLeft = Mathf.Max(1, Mathf.CeilToInt(maintenanceRemainingSec));
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 10f);
                float bw = 540f;
                float bh = 74f;
                float bx = (vW - bw) * 0.5f;

                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(bx, topBannerY, bw, bh), new Color(1f * pulse, 0.24f, 0.28f, 1f), 0.97f);
                GUI.Label(
                    new Rect(bx + 12f, topBannerY + 6f, bw - 24f, 24f),
                    $"⚠️ THÔNG BÁO BẢO TRÌ SERVER — TẠM DỪNG SAU {secLeft} GIÂY!",
                    s_bannerTitleStyle
                );
                GUI.Label(
                    new Rect(bx + 16f, topBannerY + 29f, bw - 32f, 20f),
                    maintenanceReason,
                    s_bannerBodyStyle
                );

                float ratio = Mathf.Clamp01(maintenanceRemainingSec / Mathf.Max(1f, maintenanceTotalSec));
                ProjectShrink.UI.GameHudTheme.DrawProgressBar(
                    new Rect(bx + 24f, topBannerY + 53f, bw - 48f, 10f),
                    ratio,
                    new Color(1f, 0.72f, 0.18f, 1f)
                );

                topBannerY += bh + 8f;
            }

            // 3. Banner Thông Báo Toàn Server (Global Broadcast từ Admin)
            if (hasBroadcast)
            {
                float bw = 510f;
                float bh = 58f;
                float bx = (vW - bw) * 0.5f;

                Color bcAccent = activeBroadcastType == "WARNING"
                    ? new Color(0.95f, 0.26f, 0.34f, 1f)
                    : (activeBroadcastType == "EVENT"
                        ? new Color(1f, 0.78f, 0.22f, 1f)
                        : ProjectShrink.UI.GameHudTheme.AccentCyan);

                string header = activeBroadcastType == "WARNING"
                    ? "⚠️ CẢNH BÁO TOÀN SERVER"
                    : (activeBroadcastType == "EVENT" ? "🎉 SỰ KIỆN TOÀN SERVER" : "📢 THÔNG BÁO TOÀN SERVER");

                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(bx, topBannerY, bw, bh), bcAccent, 0.95f);
                GUI.Label(new Rect(bx + 16f, topBannerY + 5f, bw - 54f, 20f), header, s_bannerTitleStyle);
                GUI.Label(new Rect(bx + 16f, topBannerY + 26f, bw - 32f, 26f), activeBroadcastMsg, s_bannerBodyStyle);

                if (GUI.Button(new Rect(bx + bw - 30f, topBannerY + 6f, 22f, 20f), "×", ProjectShrink.UI.GameHudTheme.PillBtnStyle))
                {
                    dismissedBroadcastId = activeBroadcastId;
                    activeBroadcastId = "";
                    broadcastRemainingSec = 0f;
                }
            }

            // 4. Bảng Khóa Bảo Trì Toàn Màn Hình khi hết 10s đếm ngược (nếu người chơi đang ở trong Map 1-7)
            if (hasMaintLock && !isLogin)
            {
                GUI.color = new Color(0.03f, 0.04f, 0.08f, 0.88f);
                GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
                GUI.color = Color.white;

                float mw = 450f;
                float mh = 216f;
                float mx = (vW - mw) * 0.5f;
                float my = (vH - mh) * 0.5f;

                ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), new Color(1f, 0.65f, 0.18f, 1f), 0.98f);
                GUI.Label(new Rect(mx + 16f, my + 16f, mw - 32f, 28f), "🛠️ SERVER ĐANG TẠM DỪNG BẢO TRÌ", s_modalTitleStyle);
                GUI.Label(new Rect(mx + 24f, my + 54f, mw - 48f, 48f), maintenanceReason, s_modalBodyStyle);

                Rect infoBox = new Rect(mx + 30f, my + 108f, mw - 60f, 34f);
                GUI.color = new Color(0.10f, 0.14f, 0.22f, 0.95f);
                GUI.DrawTexture(infoBox, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(infoBox, "💾 Tiến trình & Ví của bạn đã được lưu an toàn.\nGame sẽ tự mở khóa ngay khi Admin bật lại Server!", s_modalBodyStyle);

                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.22f, 0.60f, 0.90f, 1f);
                if (GUI.Button(new Rect(mx + 105f, my + mh - 50f, mw - 210f, 34f), "🏠 Quay Về Màn Hình Đăng Nhập", s_btnStyle))
                {
                    wasLockedByMaintenance = false;
                    Time.timeScale = 1f;
                    PlayerController.IsInputLockedByUI = false;
                    SceneManager.LoadScene("login");
                }
                GUI.backgroundColor = prevBg;
            }

            ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
