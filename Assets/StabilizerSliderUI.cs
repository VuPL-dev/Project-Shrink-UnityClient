using System;
using UnityEngine;

/// <summary>
/// Giao diện Giải Đố Ổn Định Áp Suất Lõi Kích Hoạt (Map 6 - MS_ROOM6_STABILIZE_CORE):
/// - Thanh trượt áp suất (Slider) dao động liên tục qua lại trên thang đo.
/// - Người chơi bấm [Space] hoặc Click nút [KHÓA ÁP SUẤT] để căn kim trượt trúng VÙNG XANH 3 lần (3/3).
/// - Mỗi lần khóa thành công, tốc độ dao động tăng lên và vị trí vùng xanh thay đổi.
/// - Hoàn thành đủ 3/3 lần sẽ mở khóa và xuất Lõi Kích Hoạt (catalyst_core).
/// </summary>
public class StabilizerSliderUI : MonoBehaviour
{
    public static StabilizerSliderUI Instance { get; private set; }
    public static bool IsPuzzleOpen { get; private set; } = false;

    [Header("Thông Số Thanh Trượt Áp Suất")]
    public int targetSuccessHits = 3;
    public int currentSuccessHits = 0;

    private float sliderValue = 0.15f;
    private float sliderDirection = 1f;
    private float greenZoneMin = 0.38f;
    private float greenZoneMax = 0.62f;

    private float feedbackFreezeTimer = 0f;
    private float missCooldownTimer = 0f;
    private string statusMessage = "Căn kim áp suất vào VÙNG XANH LÁ rồi nhấn [SPACE]!";
    private Color statusColor = new Color(0.82f, 0.94f, 1f);
    private bool puzzleFinished = false;

    private Action<int> onStageSuccessCallback;
    private Action onPuzzleCompletedCallback;

    // Styles
    private GUIStyle titleStyle;
    private GUIStyle subStyle;
    private GUIStyle statusStyle;
    private GUIStyle lockBtnStyle;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            IsPuzzleOpen = false;
            PlayerController.IsInputLockedByUI = false;
        }
    }

    public void OpenPuzzle(int existingHits, Action<int> onStageHit, Action onCompleted)
    {
        currentSuccessHits = Mathf.Clamp(existingHits, 0, targetSuccessHits - 1);
        onStageSuccessCallback = onStageHit;
        onPuzzleCompletedCallback = onCompleted;
        puzzleFinished = false;
        feedbackFreezeTimer = 0f;
        missCooldownTimer = 0f;

        SetupZoneForCurrentStage();
        statusMessage = "Căn kim trắng trùng vào VÙNG MÀU XANH LÁ và nhấn [SPACE]!";
        statusColor = new Color(0.82f, 0.95f, 1f);

        IsPuzzleOpen = true;
        GameAudioManager.PlayUiOpen();
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ClosePuzzle()
    {
        if (IsPuzzleOpen && !puzzleFinished) GameAudioManager.PlayUiClose();
        IsPuzzleOpen = false;
        PlayerController.IsInputLockedByUI = false;
    }

    public void ResetPuzzle()
    {
        ClosePuzzle();
        currentSuccessHits = 0;
        puzzleFinished = false;
    }

    private void SetupZoneForCurrentStage()
    {
        // Độ rộng vùng xanh thu hẹp dần qua 3 giai đoạn áp suất
        float width = currentSuccessHits == 0 ? 0.24f : (currentSuccessHits == 1 ? 0.19f : 0.155f);
        float center;
        if (currentSuccessHits == 0)
            center = 0.50f;
        else if (currentSuccessHits == 1)
            center = UnityEngine.Random.Range(0.28f, 0.42f);
        else
            center = UnityEngine.Random.Range(0.58f, 0.74f);

        greenZoneMin = Mathf.Clamp(center - width * 0.5f, 0.10f, 0.85f);
        greenZoneMax = Mathf.Clamp(center + width * 0.5f, 0.15f, 0.90f);
    }

    private float GetCurrentSpeed()
    {
        if (currentSuccessHits == 0) return 0.92f;
        if (currentSuccessHits == 1) return 1.24f;
        return 1.56f;
    }

    void Update()
    {
        if (!IsPuzzleOpen) return;

        if (InputCompat.GetKeyDown(KeyCode.Escape) && !puzzleFinished)
        {
            ClosePuzzle();
            return;
        }

        if (missCooldownTimer > 0f)
            missCooldownTimer -= Time.deltaTime;

        if (feedbackFreezeTimer > 0f)
        {
            feedbackFreezeTimer -= Time.deltaTime;
            if (feedbackFreezeTimer <= 0f)
            {
                if (puzzleFinished)
                {
                    ClosePuzzle();
                    onPuzzleCompletedCallback?.Invoke();
                    return;
                }
                SetupZoneForCurrentStage();
            }
            return;
        }

        // Dao động kim áp suất qua lại [0..1]
        sliderValue += sliderDirection * GetCurrentSpeed() * Time.deltaTime;
        if (sliderValue >= 1f)
        {
            sliderValue = 1f;
            sliderDirection = -1f;
        }
        else if (sliderValue <= 0f)
        {
            sliderValue = 0f;
            sliderDirection = 1f;
        }

        if (InputCompat.GetKeyDown(KeyCode.Space) && missCooldownTimer <= 0f)
        {
            AttemptLockPressure();
        }
    }

    private void AttemptLockPressure()
    {
        if (feedbackFreezeTimer > 0f || puzzleFinished) return;

        bool isInsideGreen = sliderValue >= greenZoneMin && sliderValue <= greenZoneMax;
        if (isInsideGreen)
        {
            currentSuccessHits++;
            onStageSuccessCallback?.Invoke(currentSuccessHits);

            if (currentSuccessHits >= targetSuccessHits)
            {
                puzzleFinished = true;
                feedbackFreezeTimer = 0.65f;
                GameAudioManager.PlayPuzzleSuccess();
                statusMessage = "💎 ÁP SUẤT ĐÃ ỔN ĐỊNH 100% (3/3)! Đang xuất Lõi Kích Hoạt...";
                statusColor = new Color(0.35f, 1f, 0.62f);
            }
            else
            {
                feedbackFreezeTimer = 0.42f;
                GameAudioManager.PlayPuzzleStep(1.0f + currentSuccessHits * 0.08f);
                statusMessage = $"✔ Khóa van áp suất thành công ({currentSuccessHits}/{targetSuccessHits})! Chuẩn bị nấc tiếp theo...";
                statusColor = new Color(0.45f, 1f, 0.58f);
            }
        }
        else
        {
            missCooldownTimer = 0.30f;
            GameAudioManager.PlayPuzzleError();
            statusMessage = "⚠️ Lệch vùng áp suất! Hãy bấm đúng lúc kim đi vào VÙNG XANH LÁ!";
            statusColor = new Color(1f, 0.42f, 0.38f);
        }
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        titleStyle.normal.textColor = new Color(0.35f, 0.95f, 1f);

        subStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Normal,
            fontSize = 10,
            richText = true
        };
        subStyle.normal.textColor = new Color(0.82f, 0.88f, 0.94f);

        statusStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11
        };

        lockBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        lockBtnStyle.normal.textColor = new Color(1f, 0.96f, 0.45f);
    }

    void OnGUI()
    {
        if (!IsPuzzleOpen) return;

        EnsureStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        // Nền tối mờ toàn màn hình
        GUI.color = new Color(0f, 0f, 0f, 0.66f);
        GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);

        float winW = 440f;
        float winH = 240f;
        float wx = (vW - winW) * 0.5f;
        float wy = (vH - winH) * 0.5f;

        // Viền ngoài & Hộp giao diện Máy Ly Tâm
        GUI.color = puzzleFinished ? new Color(0.25f, 1f, 0.60f, 0.95f) : new Color(0.22f, 0.88f, 1f, 0.95f);
        GUI.DrawTexture(new Rect(wx - 2f, wy - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.09f, 0.14f, 0.97f);
        GUI.DrawTexture(new Rect(wx, wy, winW, winH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (!puzzleFinished && GUI.Button(new Rect(wx + winW - 34f, wy + 8f, 26f, 22f), "X"))
        {
            ClosePuzzle();
            GUI.matrix = prev;
            return;
        }

        GUI.Label(new Rect(wx + 16f, wy + 12f, winW - 32f, 22f), "🎛️ BẢNG ĐIỀU ÁP LÕI KÍCH HOẠT (CATALYST CORE)", titleStyle);
        GUI.Label(new Rect(wx + 16f, wy + 34f, winW - 32f, 18f),
            "Căn thanh trượt áp suất trúng <color=#55ff88><b>VÙNG XANH</b></color> đủ <b>3 lần</b> để tổng hợp Lõi Kích Hoạt", subStyle);

        // 3 Đèn LED trạng thái khóa van (1/3 - 2/3 - 3/3)
        float ledStartX = wx + (winW - (3 * 92f + 2 * 14f)) * 0.5f;
        float ledY = wy + 62f;
        for (int i = 0; i < targetSuccessHits; i++)
        {
            bool locked = i < currentSuccessHits;
            Rect lr = new Rect(ledStartX + i * 106f, ledY, 92f, 24f);
            GUI.color = locked ? new Color(0.18f, 0.82f, 0.42f, 0.95f) : new Color(0.14f, 0.18f, 0.24f, 0.95f);
            GUI.DrawTexture(lr, Texture2D.whiteTexture);
            GUI.color = locked ? new Color(0.45f, 1f, 0.65f, 1f) : new Color(0.35f, 0.42f, 0.50f, 0.8f);
            GUI.Box(lr, "");
            GUI.color = Color.white;

            GUIStyle ls = new GUIStyle(subStyle) { fontStyle = FontStyle.Bold };
            ls.normal.textColor = locked ? Color.white : new Color(0.65f, 0.72f, 0.80f);
            GUI.Label(lr, locked ? $"✔ VAN {i + 1}: ĐÃ KHÓA" : $"○ VAN {i + 1}: CHỜ", ls);
        }

        // Thanh Thang Đo Áp Suất (Slider Track)
        float trackX = wx + 28f;
        float trackY = wy + 106f;
        float trackW = winW - 56f;
        float trackH = 32f;

        // Nền vùng nguy hiểm đỏ sẫm
        GUI.color = new Color(0.28f, 0.10f, 0.12f, 0.95f);
        GUI.DrawTexture(new Rect(trackX, trackY, trackW, trackH), Texture2D.whiteTexture);

        // Vùng Xanh Lá An Toàn (Green Safe Zone)
        float gzX = trackX + greenZoneMin * trackW;
        float gzW = (greenZoneMax - greenZoneMin) * trackW;
        GUI.color = new Color(0.16f, 0.86f, 0.42f, 0.92f);
        GUI.DrawTexture(new Rect(gzX, trackY, gzW, trackH), Texture2D.whiteTexture);

        // Dải tâm chuẩn giữa vùng xanh
        float centerW = Mathf.Max(6f, gzW * 0.22f);
        GUI.color = new Color(0.65f, 1f, 0.80f, 0.95f);
        GUI.DrawTexture(new Rect(gzX + (gzW - centerW) * 0.5f, trackY, centerW, trackH), Texture2D.whiteTexture);

        // Viền khung thang đo
        GUI.color = new Color(0.75f, 0.88f, 0.98f, 0.9f);
        GUI.Box(new Rect(trackX - 1f, trackY - 1f, trackW + 2f, trackH + 2f), "");

        // Kim trượt áp suất (Cursor Needle)
        float needleX = trackX + sliderValue * trackW;
        bool inZoneNow = sliderValue >= greenZoneMin && sliderValue <= greenZoneMax;
        GUI.color = inZoneNow ? new Color(1f, 1f, 0.45f, 1f) : Color.white;
        GUI.DrawTexture(new Rect(needleX - 3.5f, trackY - 6f, 7f, trackH + 12f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // Dòng trạng thái phản hồi
        statusStyle.normal.textColor = statusColor;
        GUI.Label(new Rect(wx + 16f, wy + 150f, winW - 32f, 22f), statusMessage, statusStyle);

        // Nút bấm Khóa Áp Suất (hỗ trợ cả Click chuột lẫn phím Space)
        GUI.enabled = !puzzleFinished && feedbackFreezeTimer <= 0f && missCooldownTimer <= 0f;
        GUI.backgroundColor = inZoneNow ? new Color(0.22f, 0.90f, 0.48f) : new Color(0.20f, 0.55f, 0.85f);
        if (GUI.Button(new Rect(wx + 85f, wy + 182f, winW - 170f, 38f), "⚡ KHÓA ÁP SUẤT [PHÍM SPACE]", lockBtnStyle))
        {
            AttemptLockPressure();
        }
        GUI.backgroundColor = Color.white;
        GUI.enabled = true;

        GUI.matrix = prev;
    }
}
