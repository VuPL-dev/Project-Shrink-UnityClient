using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using ProjectShrink.Ending;

public enum GameEndingType
{
    Ending1_TrueEnding = 1,
    Ending2_AntidoteSurvival = 2,
    Ending3_DataSacrifice = 3,
    Ending4_IncompleteEscape = 4
}

[Serializable]
public struct EndingEvaluationResult
{
    public GameEndingType endingType;
    public int endingNumber;
    public string endingId;
    public string title;
    public string subtitle;
    public string summary;
    public bool hasAllUsbs;
    public bool usedAntidote;
    public float poisonPercent;
    public int remainingLives;
    public float elapsedSeconds;
}

/// <summary>
/// Quản lý Cutscene Kết Thúc Game, Phóng Đại Nhân Vật, Bộ xét duyệt 4 nhánh Ending, Màn Hình Thống Kê Victory & Đồng Bộ API Save (Map 7 - ROOM_07_REACTOR_CORE):
/// - Khóa toàn bộ điều khiển nhân vật & vô hiệu hóa bẫy laser / quái vật trong phòng.
/// - Đối chiếu tổ hợp điều kiện (USB cốt lõi, Thuốc giải độc hóa lớn, % Độc / Số mạng còn lại, Thời gian hoàn thành) để phân luồng vào 1 trong 4 Ending.
/// - Đưa nhân vật lên bệ Máy Phục Hồi Kích Thước, chạy cột sáng phóng đại lượng tử, phóng to cơ thể nhân vật trở lại bình thường
///   đồng thời điều khiển Camera Zoom Out toàn cảnh Phòng Lõi Trung Tâm.
/// - Gọi REST API POST /api/v1/game/save (ApiConfig.GAME_SAVE) đánh dấu hoàn thành toàn bộ trò chơi.
/// - Hiển thị Bảng Thống Kê Chiến Thắng (Victory UI) kèm nút [Back to Menu] và [Chơi lại Map 7].
/// </summary>
public class EndingManager : MonoBehaviour
{
    public static EndingManager Instance { get; private set; }
    public static event Action<EndingEvaluationResult> OnEndingEvaluated;
    public static EndingEvaluationResult LastEvaluation { get; private set; }

    public const float TRUE_ENDING_MAX_TIME_SEC = 600f;
    public const float TRUE_ENDING_MAX_POISON = 50f;
    public const int TRUE_ENDING_MIN_LIVES = 2;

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
        public float totalCampaignSeconds;
        public float countdownLimitSeconds;
        public float remainingCountdownSeconds;
        public MapRunStat[] mapTimes;
        public int enemiesDefeated;
        public float remainingHp;
        public string endingId;
        public string endingTitle;
        public bool hasAllUsbs;
        public bool usedAntidote;
        public float poisonPercent;
        public int remainingLives;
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

    // Dữ liệu thống kê Victory & Kết quả xét duyệt 4 Ending
    private float statElapsedSeconds = 0f;
    private int statTotalEnemiesDefeated = 1;
    private float statRemainingHp = 100f;
    private float statMaxHp = 100f;
    private float statDamageTaken = 0f;
    private EndingEvaluationResult currentEvaluation;
    private RunRecord currentRunRecord;
    private readonly EndingPresentationSession presentationSession = new EndingPresentationSession();

    // Hiệu ứng màn hình Cutscene
    private float screenFlashAlpha = 0f;
    private string cutsceneCaption = "";
    private string cloudSaveStatus = "⏳ Đang gửi dữ liệu hoàn thành tới /api/v1/game/save...";
    private Color cloudSaveColor = new Color(0.75f, 0.92f, 1f);

    // GUIStyle cho phụ đề cutscene
    private GUIStyle captionStyle;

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

        // 1. Dừng sạch nhạc nền & SFX gameplay cũ để tránh chồng âm, sau đó khóa điều khiển nhân vật
        GameAudioManager.StopAllGameplayAudioForResult();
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

        // Đánh giá & phân luồng vào 1 trong 4 nhánh Ending (Mục 3)
        currentEvaluation = EvaluateEnding(statElapsedSeconds);
        LastEvaluation = currentEvaluation;
        OnEndingEvaluated?.Invoke(currentEvaluation);

        // Ghi nhận dữ liệu đầy đủ lượt chơi vào Run History & chuẩn bị màn trình chiếu 4 Ending riêng biệt
        currentRunRecord = RunHistoryManager.FinalizeVictoryRun(
            currentEvaluation,
            statElapsedSeconds,
            statTotalEnemiesDefeated,
            statRemainingHp,
            statMaxHp,
            CalculateRankGrade()
        );
        presentationSession.Setup(currentRunRecord, startAtSlideshow: true, isLiveMap7: true);

        // Lưu hoàn thành cục bộ ngay lập tức & gửi đồng bộ lên Backend API /api/v1/game/save
        PlayerPrefs.SetInt("PS_MAP7_QUEST_COMPLETED", 1);
        PlayerPrefs.SetInt("PS_GAME_COMPLETED", 1);
        PlayerPrefs.SetInt("PS_LAST_ENDING_NUMBER", currentEvaluation.endingNumber);
        PlayerPrefs.SetString("PS_LAST_ENDING_ID", currentEvaluation.endingId);
        PlayerPrefs.SetString("PS_LAST_ENDING_TITLE", currentEvaluation.title);
        PlayerPrefs.Save();

        StartCoroutine(SendGameSaveApiRoutine());
        StartCoroutine(PlayEndingCutsceneRoutine());
    }

    public static void MarkAntidoteUsed(bool used = true)
    {
        PlayerPrefs.SetInt("PS_USED_ANTIDOTE_GIANT", used ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void SetPoisonAndLives(float poisonPercent, int remainingLives)
    {
        PlayerPrefs.SetFloat("PS_POISON_PERCENT", Mathf.Clamp(poisonPercent, 0f, 100f));
        PlayerPrefs.SetInt("PS_REMAINING_LIVES", Mathf.Clamp(remainingLives, 0, 3));
        PlayerPrefs.Save();
    }

    public EndingEvaluationResult EvaluateEnding(float elapsedSec)
    {
        bool hasUsb = (InventoryManager.Instance != null &&
                       InventoryManager.Instance.HasItem(ItemModelFactory.IdResearchUsb, 1)) ||
                      PlayerPrefs.GetInt("PS_USB_COLLECTED", 0) >= 1;

        bool usedAntidote = PlayerHealth.UsedAntidote ||
                            PlayerPrefs.GetInt("PS_USED_ANTIDOTE_GIANT", 0) == 1;

        float poison = PlayerHealth.Instance != null
            ? PlayerHealth.Instance.currentPoison
            : PlayerPrefs.GetFloat("PS_POISON_PERCENT", 25f);

        int lives = PlayerHealth.Instance != null
            ? PlayerHealth.Instance.GetRemainingLives()
            : PlayerPrefs.GetInt("PS_REMAINING_LIVES", 3);

        GameEndingType type;
        string id;
        string title;
        string subtitle;
        string summary;

        if (hasUsb && usedAntidote && poison <= TRUE_ENDING_MAX_POISON && lives >= TRUE_ENDING_MIN_LIVES && elapsedSec <= TRUE_ENDING_MAX_TIME_SEC)
        {
            type = GameEndingType.Ending1_TrueEnding;
            id = "ENDING_1_TRUE";
            title = "ENDING 1: KẾT CỤC HOÀN HẢO (TRUE ENDING)";
            subtitle = "Giải mã toàn bộ Dự Án Thu Nhỏ & Phục hồi cơ thể hoàn mỹ";
            summary = "Bạn thu thập đủ USB tối mật, uống Thuốc Giải Độc Hóa Lớn và thoát khỏi Phòng Lõi kịp thời với lượng độc tối thiểu.";
        }
        else if (usedAntidote)
        {
            type = GameEndingType.Ending2_AntidoteSurvival;
            id = "ENDING_2_ANTIDOTE_SURVIVAL";
            title = "ENDING 2: SỐNG SÓT TRỞ VỀ (ANTIDOTE SURVIVAL)";
            subtitle = "Cơ thể đã hóa lớn an toàn nhưng vẫn còn ẩn số chưa giải mã";
            summary = hasUsb
                ? "Bạn đã uống Thuốc Giải Độc và giữ được USB, nhưng mức độc/thời gian vượt ngưỡng tối ưu."
                : "Bạn đã uống Thuốc Giải Độc để phục hồi kích thước bình thường, nhưng đã bỏ lỡ USB dữ liệu nghiên cứu.";
        }
        else if (hasUsb)
        {
            type = GameEndingType.Ending3_DataSacrifice;
            id = "ENDING_3_DATA_SACRIFICE";
            title = "ENDING 3: HY SINH VÌ DỮ LIỆU (DATA SACRIFICE)";
            subtitle = "Mang được bí mật ra ánh sáng nhưng cơ thể chưa giải trừ độc tố";
            summary = "Bạn thu thập đủ USB Dữ Liệu Nghiên Cứu, nhưng chưa sử dụng Thuốc Giải Độc Hóa Lớn nên di chứng thu nhỏ vẫn còn.";
        }
        else
        {
            type = GameEndingType.Ending4_IncompleteEscape;
            id = "ENDING_4_INCOMPLETE_ESCAPE";
            title = "ENDING 4: THOÁT THÂN VỘI VÃ (INCOMPLETE ESCAPE)";
            subtitle = "Thoát khỏi Phòng Lõi nhưng thiếu cả dữ liệu lẫn thuốc giải độc";
            summary = "Bạn đã kích hoạt được Máy Trung Tâm để trốn thoát, nhưng không có USB dữ liệu và cũng chưa dùng Thuốc Giải Độc Hóa Lớn.";
        }

        return new EndingEvaluationResult
        {
            endingType = type,
            endingNumber = (int)type,
            endingId = id,
            title = title,
            subtitle = subtitle,
            summary = summary,
            hasAllUsbs = hasUsb,
            usedAntidote = usedAntidote,
            poisonPercent = poison,
            remainingLives = lives,
            elapsedSeconds = elapsedSec,
        };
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
        GameAudioManager.PlayCustomSfxClip(Map7AudioHelper.GetMagnifyBeamSfx(), 0.78f);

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

        // Ngắt nhạc cutscene (nếu có) và kích hoạt SFX + Nhạc nền Chiến Thắng riêng theo từng Ending (1–4)
        if (musicSource != null && musicSource.isPlaying)
        {
            musicSource.Stop();
        }
        GameAudioManager.PlayEndingWinSequence(currentEvaluation.endingNumber);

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
            totalCampaignSeconds = currentRunRecord != null ? Mathf.Round(currentRunRecord.totalDurationSeconds * 10f) / 10f : Mathf.Round(statElapsedSeconds * 10f) / 10f,
            countdownLimitSeconds = currentRunRecord != null ? currentRunRecord.countdownLimitSeconds : RunHistoryManager.CountdownLimitSeconds,
            remainingCountdownSeconds = currentRunRecord != null ? Mathf.Round(currentRunRecord.remainingCountdownSeconds * 10f) / 10f : Mathf.Round(RunHistoryManager.RemainingCountdownSeconds * 10f) / 10f,
            mapTimes = (currentRunRecord != null && currentRunRecord.mapStats != null) ? currentRunRecord.mapStats.ToArray() : new MapRunStat[0],
            enemiesDefeated = statTotalEnemiesDefeated,
            remainingHp = Mathf.Ceil(statRemainingHp),
            endingId = currentEvaluation.endingId,
            endingTitle = currentEvaluation.title,
            hasAllUsbs = currentEvaluation.hasAllUsbs,
            usedAntidote = currentEvaluation.usedAntidote,
            poisonPercent = currentEvaluation.poisonPercent,
            remainingLives = currentEvaluation.remainingLives,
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
        GameAudioManager.StopResultBgm(0.25f);
        RunHistoryUI.CloseHistory();
        RunHistoryManager.JustFinishedGameForMainMenu = true;
        RestorePlayerAndCameraBeforeExit(destroyPersistentPlayer: true);

        string[] candidateMenuScenes = { "MainMenu", "Menu", "login", "Login", "LoginScene", "StartScene", "Map1", "SampleScene" };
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
        GameAudioManager.StopResultBgm(0.20f);
        RunHistoryUI.CloseHistory();
        RunHistoryManager.ResetActiveRun();
        RestorePlayerAndCameraBeforeExit(destroyPersistentPlayer: false);
        onReplayRequested?.Invoke();
    }

    public void ResetEndingState()
    {
        GameAudioManager.StopResultBgm(0.15f);
        RunHistoryUI.CloseHistory();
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
        if (captionStyle != null) return;

        captionStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            wordWrap = true
        };
        captionStyle.normal.textColor = new Color(0.55f, 0.98f, 1f);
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

        // MÀN HÌNH TRÌNH CHIẾU 4 ENDING RIÊNG BIỆT & TỔNG KẾT LƯỢT CHƠI
        if (IsVictoryScreenVisible && !RunHistoryUI.IsHistoryOpen)
        {
            presentationSession.Draw(
                vW,
                vH,
                cloudSaveStatus,
                cloudSaveColor,
                onOpenHistory: () => RunHistoryUI.OpenHistory(),
                onReturnMenuOrClose: ReturnToMainMenu,
                onReplayMap7: ReplayMap7
            );
        }

        GUI.matrix = prev;
    }

    private string CalculateRankGrade()
    {
        if (statDamageTaken <= 35f && statElapsedSeconds <= 180f) return "S+ (Huyền Thoại Phòng Lõi)";
        if (statDamageTaken <= 80f) return "S (Xuất Sắc)";
        return "A (Hoàn Thành Nhiệm Vụ)";
    }
}
