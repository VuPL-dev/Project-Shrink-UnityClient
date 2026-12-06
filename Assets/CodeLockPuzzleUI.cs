using System;
using UnityEngine;

/// <summary>
/// Giao diện Khóa Số Khởi Động Máy Phục Hồi Kích Thước (Map 7 - MS_ROOM7_ACTIVATE_MACHINE: CodeLock):
/// - Cho phép nhập mã khởi động cuối cùng gồm 4 chữ số (mặc định: "0749" thu thập từ 3 Trạm Năng Lượng & Thủ Lĩnh Đột Biến).
/// - Hỗ trợ bấm chuột trên bàn phím số cảm ứng lẫn gõ trực tiếp phím số 0-9 / Backspace / Enter trên bàn phím.
/// - Khi nhập đúng mã sẽ kích hoạt Cutscene Ending & lưu hoàn thành game.
/// </summary>
public class CodeLockPuzzleUI : MonoBehaviour
{
    public static CodeLockPuzzleUI Instance { get; private set; }
    public static bool IsPuzzleOpen { get; private set; } = false;

    [Header("Mã Khởi Động Cuối Cùng (4 Số)")]
    public string requiredCode = "0749";

    private string enteredDigits = "";
    private bool codeAccepted = false;
    private float unlockDelayTimer = 0f;
    private string statusMessage = "Nhập Mã Khởi Động 4 số để kích hoạt Máy Phục Hồi Kích Thước!";
    private Color statusColor = new Color(0.78f, 0.94f, 1f);
    private Action onUnlockedCallback;

    private GUIStyle titleStyle;
    private GUIStyle subStyle;
    private GUIStyle digitBoxStyle;
    private GUIStyle keyBtnStyle;
    private GUIStyle statusStyle;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            if (IsPuzzleOpen)
            {
                IsPuzzleOpen = false;
                PlayerController.IsInputLockedByUI = false;
            }
        }
    }

    public void OpenCodeLock(string targetCode, Action onUnlocked)
    {
        if (!string.IsNullOrEmpty(targetCode))
            requiredCode = targetCode;

        onUnlockedCallback = onUnlocked;
        enteredDigits = "";
        codeAccepted = false;
        unlockDelayTimer = 0f;
        statusMessage = "Nhập mã 4 số (Gợi ý từ 3 Trạm & Lõi Thủ Lĩnh) rồi bấm [OK / ENTER]!";
        statusColor = new Color(0.78f, 0.94f, 1f);

        IsPuzzleOpen = true;
        GameAudioManager.PlayUiOpen();
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CloseCodeLock()
    {
        if (IsPuzzleOpen && !codeAccepted) GameAudioManager.PlayUiClose();
        IsPuzzleOpen = false;
        PlayerController.IsInputLockedByUI = false;
    }

    private void AppendDigit(char c)
    {
        if (codeAccepted) return;
        if (enteredDigits.Length >= 4) return;
        enteredDigits += c;
        GameAudioManager.PlayPuzzleStep(1.0f + enteredDigits.Length * 0.05f);
        if (enteredDigits.Length == 4)
        {
            VerifyEnteredCode();
        }
    }

    private void ClearDigits()
    {
        if (codeAccepted) return;
        GameAudioManager.PlayClick(0.84f);
        enteredDigits = "";
        statusMessage = "Đã xóa ô nhập. Hãy nhập lại Mã Khởi Động 4 số!";
        statusColor = new Color(0.82f, 0.92f, 1f);
    }

    private void VerifyEnteredCode()
    {
        if (codeAccepted) return;
        if (enteredDigits == requiredCode)
        {
            codeAccepted = true;
            unlockDelayTimer = 0.85f;
            GameAudioManager.PlayPuzzleSuccess();
            statusMessage = "✔ MÃ KHỞI ĐỘNG CHÍNH XÁC! Đang kích hoạt Tia Phóng Đại Lượng Tử...";
            statusColor = new Color(0.32f, 1f, 0.65f);
        }
        else
        {
            enteredDigits = "";
            GameAudioManager.PlayPuzzleError();
            statusMessage = $"❌ Sai mã khởi động! Hãy kiểm tra lại mã số ({requiredCode}) từ 3 Trạm & Lõi Boss!";
            statusColor = new Color(1f, 0.40f, 0.36f);
        }
    }

    void Update()
    {
        if (!IsPuzzleOpen) return;

        if (InputCompat.GetKeyDown(KeyCode.Escape) && !codeAccepted)
        {
            CloseCodeLock();
            return;
        }

        if (codeAccepted)
        {
            unlockDelayTimer -= Time.deltaTime;
            if (unlockDelayTimer <= 0f)
            {
                Action cb = onUnlockedCallback;
                CloseCodeLock();
                cb?.Invoke();
            }
            return;
        }

        for (int d = 0; d <= 9; d++)
        {
            if (InputCompat.GetKeyDown(KeyCode.Alpha0 + d))
            {
                AppendDigit((char)('0' + d));
                return;
            }
        }

        if (InputCompat.GetKeyDown(KeyCode.Backspace))
        {
            if (enteredDigits.Length > 0)
                enteredDigits = enteredDigits.Substring(0, enteredDigits.Length - 1);
        }
        else if (InputCompat.GetKeyDown(KeyCode.Return) || InputCompat.GetKeyDown(KeyCode.KeypadEnter))
        {
            VerifyEnteredCode();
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
        titleStyle.normal.textColor = new Color(0.38f, 0.96f, 1f);

        subStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Normal,
            fontSize = 10,
            richText = true
        };
        subStyle.normal.textColor = new Color(0.84f, 0.92f, 0.98f);

        digitBoxStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 20
        };
        digitBoxStyle.normal.textColor = new Color(0.40f, 1f, 0.72f);

        keyBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        keyBtnStyle.normal.textColor = Color.white;

        statusStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11,
            wordWrap = true
        };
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

        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);

        float winW = 360f;
        float winH = 340f;
        float wx = (vW - winW) * 0.5f;
        float wy = (vH - winH) * 0.5f;

        GUI.color = codeAccepted ? new Color(0.28f, 1f, 0.65f, 0.96f) : new Color(0.25f, 0.88f, 1f, 0.96f);
        GUI.DrawTexture(new Rect(wx - 2f, wy - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.09f, 0.14f, 0.98f);
        GUI.DrawTexture(new Rect(wx, wy, winW, winH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (!codeAccepted && GUI.Button(new Rect(wx + winW - 32f, wy + 8f, 24f, 22f), "X"))
        {
            CloseCodeLock();
            GUI.matrix = prev;
            return;
        }

        GUI.Label(new Rect(wx + 12f, wy + 10f, winW - 24f, 22f), "🔐 CODELOCK — MÁY PHỤC HỒI KÍCH THƯỚC", titleStyle);
        GUI.Label(new Rect(wx + 12f, wy + 32f, winW - 24f, 18f),
            $"📡 Dữ liệu mã thu được: <color=#55ffaa><b>Trạm α [{requiredCode[0]}] · Trạm β [{requiredCode[1]}] · Trạm γ [{requiredCode[2]}] · Boss [{requiredCode[3]}]</b></color>",
            subStyle);

        // 4 Ô LED hiển thị số đang nhập
        float slotW = 54f;
        float slotH = 44f;
        float sxStart = wx + (winW - (slotW * 4f + 30f)) * 0.5f;
        float sy = wy + 58f;

        for (int i = 0; i < 4; i++)
        {
            Rect sr = new Rect(sxStart + i * (slotW + 10f), sy, slotW, slotH);
            GUI.color = new Color(0.08f, 0.16f, 0.22f, 0.98f);
            GUI.DrawTexture(sr, Texture2D.whiteTexture);
            GUI.color = i < enteredDigits.Length ? new Color(0.35f, 1f, 0.68f, 0.95f) : new Color(0.35f, 0.52f, 0.68f, 0.8f);
            GUI.Box(sr, "");
            GUI.color = Color.white;

            string ch = i < enteredDigits.Length ? enteredDigits[i].ToString() : "_";
            GUI.Label(sr, ch, digitBoxStyle);
        }

        // Bàn phím số 3x4
        string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "OK" };
        float kw = 76f;
        float kh = 38f;
        float kxStart = wx + (winW - (kw * 3f + 20f)) * 0.5f;
        float kyStart = wy + 114f;

        for (int i = 0; i < 12; i++)
        {
            int r = i / 3;
            int c = i % 3;
            Rect kr = new Rect(kxStart + c * (kw + 10f), kyStart + r * (kh + 8f), kw, kh);
            string k = keys[i];

            if (k == "CLR")
                GUI.backgroundColor = new Color(0.75f, 0.28f, 0.28f);
            else if (k == "OK")
                GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f);
            else
                GUI.backgroundColor = new Color(0.18f, 0.34f, 0.52f);

            if (!codeAccepted && GUI.Button(kr, k, keyBtnStyle))
            {
                if (k == "CLR") ClearDigits();
                else if (k == "OK") VerifyEnteredCode();
                else AppendDigit(k[0]);
            }
        }
        GUI.backgroundColor = Color.white;

        statusStyle.normal.textColor = statusColor;
        GUI.Label(new Rect(wx + 14f, wy + winH - 42f, winW - 28f, 34f), statusMessage, statusStyle);

        GUI.matrix = prev;
    }
}
