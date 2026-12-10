using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// Quản lý Cutscene Kết Thúc Game, Phóng Đại Nhân Vật, Màn Hình Thống Kê Victory & Đồng Bộ API Save (Map 7 - ROOM_07_REACTOR_CORE):
/// - Khóa toàn bộ điều khiển nhân vật & vô hiệu hóa bẫy laser / quái vật trong phòng.
/// - Đưa nhân vật lên bệ Máy Phục Hồi Kích Thước, chạy cột sáng phóng đại lượng tử, phóng to cơ thể nhân vật trở lại bình thường
///   đồng thời điều khiển Camera Zoom Out toàn cảnh Phòng Lõi Trung Tâm.
/// - Gọi REST API POST /api/v1/game/save (ApiConfig.GAME_SAVE) đánh dấu hoàn thành toàn bộ trò chơi.
/// - Hiển thị Bảng Thống Kê Chiến Thắng (Victory UI) kèm nút [Back to Menu] và [Chơi lại Map 7].
/// </summary>
public class EndingManager : MonoBehaviour
{
    public static EndingManager Instance { get; private set; }

    [Serializable]
    public class GameCompletionSaveRequest
    {
        public string questKey = "QUEST_MAIN_MAP7";
        public string roomId = "ROOM_07_REACTOR_CORE";
        public string currentRoom = "ROOM_07_REACTOR_CORE";
        public int currentMap = 7;
        public bool isCompleted = true;
        public bool gameCompleted = true;
        public bool bossDefeated = true;
        public string status = "COMPLETED";
        public float playTimeSeconds;
        public int enemiesDefeated;
        public float remainingHp;
        public string[] completedMissions;
        public string completedAtIso;
    }

    public bool IsEndingActive { get; private set; } = false;
    public bool IsVictoryScreenVisible { get; private set; } = false;

    private Transform machineTransform;
    private GameObject magnificationVfxRoot;
    private Transform surgeRingTransform;
    private AudioSource musicSource;
    private Action onReplayRequested;

    // Trạng thái gốc để khôi phục nếu người chơi bấm Chơi lại [F9] hoặc Về Menu
    private Vector3 savedPlayerScale = new Vector3(0.038f, 0.038f, 0.038f);
    private Vector3 savedCamPos;
    private Quaternion savedCamRot;
    private float savedCamFov = 60f;
    private bool wasFollowEnabled = false;
    private bool hasSavedCamState = false;

    // Dữ liệu thống kê Victory
    private float statElapsedSeconds = 0f;
    private int statTotalEnemiesDefeated = 1;
    private float statRemainingHp = 100f;
    private float statMaxHp = 100f;
    private float statDamageTaken = 0f;

    // Hiệu ứng màn hình Cutscene
    private float screenFlashAlpha = 0f;
    private string cutsceneCaption = "";
    private string cloudSaveStatus = "⏳ Đang gửi dữ liệu hoàn thành tới /api/v1/game/save...";
    private Color cloudSaveColor = new Color(0.75f, 0.92f, 1f);

    // GUIStyles
    private GUIStyle captionStyle;
    private GUIStyle vicTitleStyle;
    private GUIStyle vicSubStyle;
    private GUIStyle statLabelStyle;
    private GUIStyle statValueStyle;
    private GUIStyle saveStatusStyle;
    private GUIStyle menuBtnStyle;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            if (IsEndingActive)
            {
                PlayerController.IsInputLockedByUI = false;
            }
        }
    }

    public void BindReferences(Transform restorerMachine, AudioSource sharedMusicSource, Action replayCallback)
    {
        machineTransform = restorerMachine;
        musicSource = sharedMusicSource;
        onReplayRequested = replayCallback;

        if (machineTransform != null)
        {
            Transform vfx = machineTransform.Find("MagnificationVFX");
            if (vfx != null)
            {
                magnificationVfxRoot = vfx.gameObject;
                surgeRingTransform = vfx.Find("SurgeWaveRing");
            }
        }
    }

    /// <summary>
    /// Kích hoạt chuỗi sự kiện Ending: Khóa điều khiển -> Cutscene Ánh sáng Phóng Đại & Camera Zoom Out -> Lưu API -> Hiện Victory UI.
    /// </summary>
    public void StartEndingSequence(float elapsedSec, int enemiesKilledCount)
    {
        if (IsEndingActive) return;

        IsEndingActive = true;
        IsVictoryScreenVisible = false;
        statElapsedSeconds = Mathf.Max(1f, elapsedSec);
        statTotalEnemiesDefeated = Mathf.Max(1, enemiesKilledCount);

        // 1. Khóa điều khiển nhân vật & hiện con trỏ chuột
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.isInventoryOpen = false;
            InventoryManager.Instance.isCraftingOpen = false;
        }

        // Tắt bẫy Laser trong phòng để không gây sát thương khi chạy Cutscene
        LaserTrapRoom[] traps = FindObjectsByType<LaserTrapRoom>(FindObjectsSortMode.None);
        for (int i = 0; i < traps.Length; i++)
        {
            if (traps[i] != null) traps[i].enabled = false;
        }

        PlayerHealth ph = PlayerController.Instance != null
            ? PlayerController.Instance.GetComponent<PlayerHealth>()
            : FindAnyObjectByType<PlayerHealth>();

        if (ph != null)
        {
            statRemainingHp = ph.currentHealth;
            statMaxHp = ph.maxHealth;
            statDamageTaken = ph.TotalDamageTaken;
            ph.showHealthUI = false;
        }

        // Lưu hoàn thành cục bộ ngay lập tức & gửi đồng bộ lên Backend API /api/v1/game/save
        PlayerPrefs.SetInt("PS_MAP7_QUEST_COMPLETED", 1);
        PlayerPrefs.SetInt("PS_GAME_COMPLETED", 1);
        PlayerPrefs.Save();

        StartCoroutine(SendGameSaveApiRoutine());
        StartCoroutine(PlayEndingCutsceneRoutine());
    }

    private IEnumerator PlayEndingCutsceneRoutine()
    {
        PlayerController pc = PlayerController.Instance != null
            ? PlayerController.Instance
            : FindAnyObjectByType<PlayerController>();

        Camera cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        CameraFollow25D follow = cam != null ? cam.GetComponent<CameraFollow25D>() : null;

        if (pc != null)
        {
            savedPlayerScale = pc.transform.localScale;
            pc.checkCollisions = false;
            pc.ForceIdleState();
        }

        if (cam != null)
        {
            savedCamPos = cam.transform.position;
            savedCamRot = cam.transform.rotation;
            savedCamFov = cam.fieldOfView;
            wasFollowEnabled = follow != null && follow.enabled;
            hasSavedCamState = true;
            if (follow != null) follow.enabled = false;
        }

        // Tọa độ tâm đĩa Phóng Đại của Máy Phục Hồi Kích Thước
        Vector3 padWorldPos = machineTransform != null
            ? machineTransform.position + new Vector3(0f, 0.145f * machineTransform.localScale.y, 0f)
            : (pc != null ? pc.transform.position : new Vector3(3.92f, 0.08f, 1.18f));

        if (machineTransform != null)
        {
            Transform padTr = machineTransform.Find("RestorationPad");
            if (padTr != null)
                padWorldPos = machineTransform.position + Vector3.up * (0.19f * machineTransform.localScale.y);
        }

        // --- PHA 1 (1.1s): Đưa nhân vật bước vào tâm Buồng Phóng Đại (Camera giữ góc cố định trượt theo) ---
        cutsceneCaption = "⚡ Máy Phục Hồi Kích Thước đã mở khóa! Đang hội tụ năng lượng từ 3 Trạm Phụ...";
        Vector3 playerStartPos = pc != null ? pc.transform.position : padWorldPos;
        Vector3 camOffsetFromPlayer = (cam != null && pc != null)
            ? (cam.transform.position - pc.transform.position)
            : new Vector3(0f, 0.30f, -0.63f);
        Vector3 camPhase1EndPos = padWorldPos + camOffsetFromPlayer;
        float t = 0f;
        while (t < 1.0f)
        {
            t += Time.deltaTime / 1.05f;
            float s = Mathf.SmoothStep(0f, 1f, t);
            if (pc != null)
            {
                pc.transform.position = Vector3.Lerp(playerStartPos, padWorldPos, s);
                pc.transform.rotation = Quaternion.Slerp(pc.transform.rotation, Quaternion.Euler(0f, 180f, 0f), s);
            }
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(savedCamPos, camPhase1EndPos, s);
                cam.transform.rotation = savedCamRot;
            }
            yield return null;
        }

        // Bật Cột Sáng Phóng Đại VFX & Âm thanh Tia Lượng Tử
        if (magnificationVfxRoot != null)
            magnificationVfxRoot.SetActive(true);

        if (musicSource != null && musicSource.isPlaying)
        {
            musicSource.Stop();
        }

        // --- PHA 2 (3.2s): Hiệu ứng Ánh Sáng Phóng Đại cơ thể & Camera Zoom Out lùi xa theo đúng góc nhìn cố định ---
        cutsceneCaption = "✨ TIA PHÓNG ĐẠI LƯỢNG TỬ KÍCH HOẠT — Cơ thể đang khôi phục kích thước bình thường!";

        Vector3 startScale = savedPlayerScale;
        Vector3 restoredHumanScale = savedPlayerScale * 3.1f; // Phóng đại từ kích thước thu nhỏ lên kích thước người thật lấp đầy buồng máy!

        Vector3 camZoomOutEndPos = padWorldPos + new Vector3(0f, 0.56f, -1.65f);
        float startFov = savedCamFov;
        float endFov = Mathf.Min(66f, savedCamFov + 4f);

        float dur = 3.2f;
        float elapsed = 0f;
        while (elapsed < dur)
        {
            elapsed += Time.deltaTime;
            float p = Mathf.Clamp01(elapsed / dur);
            float smooth = Mathf.SmoothStep(0f, 1f, p);

            // Phóng to nhân vật kèm nhịp xung năng lượng
            if (pc != null)
            {
                float pulse = 1f + Mathf.Sin(elapsed * 18f) * 0.035f * (1f - p);
                pc.transform.localScale = Vector3.Lerp(startScale, restoredHumanScale, smooth) * pulse;
                pc.transform.position = padWorldPos;
                pc.transform.rotation = Quaternion.Euler(0f, 180f + Mathf.Sin(elapsed * 3f) * 8f, 0f);
            }

            // Quay & nâng vòng sóng năng lượng trong cột sáng
            if (surgeRingTransform != null)
            {
                float ringY = Mathf.Repeat(elapsed * 0.85f, 1.0f);
                surgeRingTransform.localPosition = new Vector3(0f, ringY, 0f);
                float rs = 0.85f + ringY * 0.55f;
                surgeRingTransform.localScale = new Vector3(rs, 1f, rs);
            }

            if (machineTransform != null)
            {
                Transform outerG = machineTransform.Find("OuterQuantumRing");
                Transform innerG = machineTransform.Find("InnerQuantumRing");
                if (outerG != null) outerG.Rotate(0f, 420f * Time.deltaTime, 180f * Time.deltaTime, Space.Self);
                if (innerG != null) innerG.Rotate(260f * Time.deltaTime, -520f * Time.deltaTime, 0f, Space.Self);
            }

            // Lùi Camera Zoom Out mượt mà trên đúng góc nhìn cố định (không xoay lắc camera)
            if (cam != null)
            {
                cam.transform.position = Vector3.Lerp(camPhase1EndPos, camZoomOutEndPos, smooth);
                cam.transform.rotation = savedCamRot;
                cam.fieldOfView = Mathf.Lerp(startFov, endFov, smooth);
            }

            // Chớp sáng dịu vừa phải khi đạt 100% kích thước bình thường (p ~ 0.82 -> 1.0)
            if (p > 0.72f)
            {
                screenFlashAlpha = Mathf.Sin(((p - 0.72f) / 0.28f) * Mathf.PI) * 0.45f;
            }

            yield return null;
        }

        screenFlashAlpha = 0f;
        cutsceneCaption = "";

        // Đã bỏ âm thanh Win theo yêu cầu — chỉ dừng nhạc (nếu có) và hiện bảng Victory
        if (musicSource != null && musicSource.isPlaying)
        {
            musicSource.Stop();
        }

        yield return new WaitForSeconds(0.35f);
        IsVictoryScreenVisible = true;
    }

    // =========================================================================
    // GỌI API POST /api/v1/game/save ĐÁNH DẤU HOÀN THÀNH GAME
    // =========================================================================
    private IEnumerator SendGameSaveApiRoutine()
    {
        GameCompletionSaveRequest payload = new GameCompletionSaveRequest
        {
            questKey = "QUEST_MAIN_MAP7",
            roomId = "ROOM_07_REACTOR_CORE",
            currentRoom = "ROOM_07_REACTOR_CORE",
            currentMap = 7,
            isCompleted = true,
            gameCompleted = true,
            bossDefeated = true,
            status = "COMPLETED",
            playTimeSeconds = Mathf.Round(statElapsedSeconds * 10f) / 10f,
            enemiesDefeated = statTotalEnemiesDefeated,
            remainingHp = Mathf.Ceil(statRemainingHp),
            completedMissions = new string[]
            {
                "MS_ROOM7_INSERT_CORE",
                "MS_ROOM7_POWER_NODES",
                "MS_ROOM7_FINAL_BOSS",
                "MS_ROOM7_ACTIVATE_MACHINE"
            },
            completedAtIso = DateTime.UtcNow.ToString("o")
        };

        string jsonBody = JsonUtility.ToJson(payload);
        string url = ApiConfig.GAME_SAVE; // http://localhost:3000/api/v1/game/save

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            byte[] raw = Encoding.UTF8.GetBytes(jsonBody);
            req.uploadHandler = new UploadHandlerRaw(raw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");

            string jwtToken = null;
            if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
                jwtToken = AuthManager.Instance.CurrentToken;
            else if (PlayerPrefs.HasKey("USER_JWT_TOKEN"))
                jwtToken = PlayerPrefs.GetString("USER_JWT_TOKEN");

            if (!string.IsNullOrEmpty(jwtToken))
            {
                req.SetRequestHeader("Authorization", "Bearer " + jwtToken);
            }

            req.timeout = 6;
            yield return req.SendWebRequest();

            if (req.result == UnityWebRequest.Result.Success)
            {
                cloudSaveStatus = "☁️ Đã lưu hoàn thành Game lên Server (POST /api/v1/game/save — Thành công!)";
                cloudSaveColor = new Color(0.38f, 1f, 0.68f);
                Debug.Log($"✅ [EndingManager] Đã lưu hoàn thành game qua {url}: {req.downloadHandler.text}");
            }
            else
            {
                cloudSaveStatus = "💾 Đã lưu hoàn thành Game cục bộ (Server /api/v1/game/save đang Offline)";
                cloudSaveColor = new Color(1f, 0.86f, 0.38f);
                Debug.Log($"ℹ️ [EndingManager] Đã gọi {url} (Offline fallback PlayerPrefs): {req.error}");
            }
        }
    }

    public void ReturnToMainMenu()
    {
        RestorePlayerAndCameraBeforeExit(destroyPersistentPlayer: true);

        string[] candidateMenuScenes = { "MainMenu", "Menu", "Login", "LoginScene", "StartScene", "Map1", "SampleScene" };
        for (int i = 0; i < candidateMenuScenes.Length; i++)
        {
            if (Application.CanStreamedLevelBeLoaded(candidateMenuScenes[i]))
            {
                SceneManager.LoadScene(candidateMenuScenes[i]);
                return;
            }
        }

        // Nếu chỉ mở riêng room7 trong Editor chưa có Menu Scene, khởi động lại màn đầu của BuildSettings hoặc nạp lại Scene
        if (SceneManager.sceneCountInBuildSettings > 0)
        {
            SceneManager.LoadScene(0);
        }
        else
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }

    public void ReplayMap7()
    {
        RestorePlayerAndCameraBeforeExit(destroyPersistentPlayer: false);
        onReplayRequested?.Invoke();
    }

    public void ResetEndingState()
    {
        StopAllCoroutines();
        RestorePlayerAndCameraBeforeExit(destroyPersistentPlayer: false);
    }

    private void RestorePlayerAndCameraBeforeExit(bool destroyPersistentPlayer)
    {
        IsEndingActive = false;
        IsVictoryScreenVisible = false;
        screenFlashAlpha = 0f;
        cutsceneCaption = "";
        PlayerController.IsInputLockedByUI = false;

        if (magnificationVfxRoot != null)
            magnificationVfxRoot.SetActive(false);

        PlayerController pc = PlayerController.Instance != null
            ? PlayerController.Instance
            : FindAnyObjectByType<PlayerController>();

        if (pc != null)
        {
            pc.checkCollisions = true;
            if (destroyPersistentPlayer)
                pc.ApplyWorldScale(1.0f);
            else
                pc.transform.localScale = savedPlayerScale;

            PlayerHealth ph = pc.GetComponent<PlayerHealth>();
            if (ph != null) ph.showHealthUI = true;

            if (destroyPersistentPlayer && pc.gameObject.scene.name == "DontDestroyOnLoad")
            {
                Destroy(pc.gameObject);
            }
        }

        Camera cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        if (cam != null && hasSavedCamState)
        {
            cam.transform.position = savedCamPos;
            cam.transform.rotation = savedCamRot;
            cam.fieldOfView = savedCamFov;
            CameraFollow25D follow = cam.GetComponent<CameraFollow25D>();
            if (follow != null) follow.enabled = wasFollowEnabled;
        }

        LaserTrapRoom[] traps = FindObjectsByType<LaserTrapRoom>(FindObjectsSortMode.None);
        for (int i = 0; i < traps.Length; i++)
        {
            if (traps[i] != null) traps[i].enabled = true;
        }
    }

    // =========================================================================
    // MÀN HÌNH VICTORY UI & PHỤ ĐỀ CUTSCENE
    // =========================================================================
    private void EnsureStyles()
    {
        if (vicTitleStyle != null) return;

        captionStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            wordWrap = true
        };
        captionStyle.normal.textColor = new Color(0.55f, 0.98f, 1f);

        vicTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 17
        };
        vicTitleStyle.normal.textColor = new Color(1f, 0.90f, 0.35f);

        vicSubStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        vicSubStyle.normal.textColor = new Color(0.45f, 0.96f, 0.85f);

        statLabelStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        statLabelStyle.normal.textColor = new Color(0.84f, 0.90f, 0.96f);

        statValueStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleRight,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };
        statValueStyle.normal.textColor = new Color(0.45f, 1f, 0.72f);

        saveStatusStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Italic,
            fontSize = 10
        };

        menuBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13
        };
        menuBtnStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!IsEndingActive) return;
        EnsureStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        // Lớp chớp sáng trắng-lam khi cơ thể phóng đại đạt 100%
        if (screenFlashAlpha > 0.005f)
        {
            GUI.color = new Color(0.75f, 0.98f, 1f, screenFlashAlpha);
            GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // Dải phụ đề điện ảnh dưới đáy màn hình trong lúc chạy Cutscene
        if (!IsVictoryScreenVisible && !string.IsNullOrEmpty(cutsceneCaption))
        {
            float cw = 560f;
            float ch = 38f;
            float cx = (vW - cw) * 0.5f;
            float cy = vH - 64f;
            GUI.color = new Color(0.03f, 0.07f, 0.12f, 0.88f);
            GUI.DrawTexture(new Rect(cx, cy, cw, ch), Texture2D.whiteTexture);
            GUI.color = new Color(0.32f, 0.95f, 1f, 0.85f);
            GUI.Box(new Rect(cx, cy, cw, ch), "");
            GUI.color = Color.white;
            GUI.Label(new Rect(cx + 12f, cy, cw - 24f, ch), cutsceneCaption, captionStyle);
        }

        // MÀN HÌNH THỐNG KÊ CHIẾN THẮNG (VICTORY UI)
        if (IsVictoryScreenVisible)
        {
            GUI.color = new Color(0.01f, 0.03f, 0.07f, 0.78f);
            GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);

            float cardW = 470f;
            float cardH = 336f;
            float cx = (vW - cardW) * 0.5f;
            float cy = (vH - cardH) * 0.5f;

            // Viền hào quang vàng kim - ngọc bích
            GUI.color = new Color(1f, 0.86f, 0.32f, 0.96f);
            GUI.DrawTexture(new Rect(cx - 2.5f, cy - 2.5f, cardW + 5f, cardH + 5f), Texture2D.whiteTexture);
            GUI.color = new Color(0.04f, 0.09f, 0.15f, 0.98f);
            GUI.DrawTexture(new Rect(cx, cy, cardW, cardH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(cx + 14f, cy + 14f, cardW - 28f, 26f),
                "🏆 VICTORY — ĐÃ TRỞ LẠI KÍCH THƯỚC BÌNH THƯỜNG!", vicTitleStyle);
            GUI.Label(new Rect(cx + 14f, cy + 40f, cardW - 28f, 20f),
                "HOÀN THÀNH CHƯƠNG CUỐI: PHÒNG LÕI TRUNG TÂM (ROOM_07_REACTOR_CORE)", vicSubStyle);

            // Khung bảng thống kê chi tiết
            Rect tableRect = new Rect(cx + 24f, cy + 68f, cardW - 48f, 168f);
            GUI.color = new Color(0.07f, 0.13f, 0.20f, 0.95f);
            GUI.DrawTexture(tableRect, Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.72f, 0.88f, 0.7f);
            GUI.Box(tableRect, "");
            GUI.color = Color.white;

            int mins = Mathf.FloorToInt(statElapsedSeconds / 60f);
            int secs = Mathf.FloorToInt(statElapsedSeconds % 60f);
            string timeFormatted = $"{mins:00}:{secs:00}";

            float rowY = tableRect.y + 10f;
            float rowStep = 26f;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "📋 Chuỗi nhiệm vụ chính:", "QUEST_MAIN_MAP7 (4/4 Hoàn tất)"); rowY += rowStep;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "⏱️ Thời gian vượt Phòng Lõi:", timeFormatted); rowY += rowStep;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "⚔️ Thủ Lĩnh & Quái đã hạ:", $"{statTotalEnemiesDefeated} mục tiêu (Boss_Final x1)"); rowY += rowStep;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "❤️ Lượng máu còn lại:", $"{Mathf.CeilToInt(statRemainingHp)} / {Mathf.CeilToInt(statMaxHp)} HP (Chịu {Mathf.CeilToInt(statDamageTaken)} DMG)"); rowY += rowStep;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "🔬 Trạng thái cơ thể:", "Đã khôi phục 100% kích thước gốc!"); rowY += rowStep;
            DrawStatRow(tableRect.x + 14f, rowY, tableRect.width - 28f, "🏅 Xếp hạng chiến dịch:", CalculateRankGrade());

            // Trạng thái đồng bộ API /api/v1/game/save
            saveStatusStyle.normal.textColor = cloudSaveColor;
            GUI.Label(new Rect(cx + 16f, cy + 244f, cardW - 32f, 20f), cloudSaveStatus, saveStatusStyle);

            // Hai nút điều hướng: Back to Menu & Chơi lại
            float btnY = cy + cardH - 56f;
            GUI.backgroundColor = new Color(0.16f, 0.82f, 0.48f);
            if (GUI.Button(new Rect(cx + 28f, btnY, 236f, 38f), "🏠 BACK TO MENU (VỀ MENU)", menuBtnStyle))
            {
                ReturnToMainMenu();
            }

            GUI.backgroundColor = new Color(0.22f, 0.56f, 0.88f);
            if (GUI.Button(new Rect(cx + 278f, btnY, 164f, 38f), "🔄 Chơi lại Map 7", menuBtnStyle))
            {
                ReplayMap7();
            }
            GUI.backgroundColor = Color.white;
        }

        GUI.matrix = prev;
    }

    private void DrawStatRow(float x, float y, float w, string label, string val)
    {
        GUI.Label(new Rect(x, y, w * 0.54f, 22f), label, statLabelStyle);
        GUI.Label(new Rect(x + w * 0.46f, y, w * 0.54f, 22f), val, statValueStyle);
    }

    private string CalculateRankGrade()
    {
        if (statDamageTaken <= 35f && statElapsedSeconds <= 180f) return "S+ (Huyền Thoại Phòng Lõi)";
        if (statDamageTaken <= 80f) return "S (Xuất Sắc)";
        return "A (Hoàn Thành Nhiệm Vụ)";
    }
}
