using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Minigame Puzzle Map 3: PUZZLE_ROOM3_DOOR_CODELOCK (Bạn 3)
/// Bảng khóa số điện tử 4 chữ số gắn cạnh Cửa An Ninh Khu Sinh Học (sang Map 4).
/// Người chơi ghép 3 mảnh ghi chú mật mã (keycard_clue x3: #1 "74__", #2 "__9_", #3 "___2")
/// để tìm ra mật mã "7492" và nhập vào bàn phím số.
/// </summary>
public class CodeLockUI : MonoBehaviour
{
    public static CodeLockUI ActiveKeypad;
    public static CodeLockUI Instance => ActiveKeypad;

    [Header("1. Cấu Hình Khóa Số (PUZZLE_ROOM3_DOOR_CODELOCK)")]
    public string puzzleKey = "PUZZLE_ROOM3_DOOR_CODELOCK";
    public string targetPasscode = "7492";
    public float interactDistance = 0.26f;
    public bool isUnlocked = false;
    public bool isOpen = false;
    public bool isKeypadOpen => isOpen;

    [Header("2. Tham Chiếu 3D Cửa & Đèn")]
    public Transform doorTransform;
    public Light statusPointLight;
    public Renderer statusLedRenderer;
    public Renderer screenLedRenderer;

    private string currentInput = "";
    private string statusMessage = "NHẬP MẬT MÃ 4 SỐ ĐỂ MỞ KHÓA CỬA SINH HỌC";
    private Color statusColor = new Color(0.4f, 0.9f, 1f);
    private float wrongFlashTimer = 0f;
    private Vector3 doorClosedPos;
    private bool doorClosedRecorded = false;

    private GUIStyle windowStyle;
    private GUIStyle titleStyle;
    private GUIStyle screenStyle;
    private GUIStyle keyBtnStyle;
    private GUIStyle actionBtnStyle;
    private GUIStyle clueBoxStyle;
    private GUIStyle promptStyle;
    private Texture2D darkBgTex;
    private Texture2D panelBgTex;
    private Texture2D screenBgTex;
    private Texture2D keyBtnTex;
    private Texture2D keyBtnHoverTex;
    private Texture2D greenBtnTex;
    private Texture2D redBtnTex;

    public static CodeLockUI CreateKeypadAndExitDoor(Vector3 keypadPos, Transform existingDoorTransform = null)
    {
        GameObject root = new GameObject("Map3_CodeLock_Keypad");
        root.transform.position = keypadPos;
        // Xoay mặt bảng khóa hướng thẳng ra hành lang phía Bắc (+Z) về phía người chơi & camera
        root.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

        Material bodyMat = CreateLitMaterial(new Color(0.16f, 0.19f, 0.24f), 0f, 0f);
        Material frameMat = CreateLitMaterial(new Color(0.28f, 0.33f, 0.40f), 0f, 0f);
        Material screenMat = CreateEmissiveMaterial(new Color(0.05f, 0.25f, 0.35f), new Color(0.1f, 0.65f, 0.9f) * 1.4f);
        Material redLedMat = CreateEmissiveMaterial(new Color(1f, 0.15f, 0.15f), new Color(1f, 0.1f, 0.1f) * 2.2f);
        Material btnMat = CreateEmissiveMaterial(new Color(0.2f, 0.8f, 1f), new Color(0.15f, 0.6f, 0.9f) * 1.1f);

        // Trụ đỡ bảng khóa số
        GameObject stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stand.name = "KeypadStand";
        stand.transform.SetParent(root.transform, false);
        stand.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        stand.transform.localScale = new Vector3(0.035f, 0.16f, 0.035f);
        stand.GetComponent<Renderer>().sharedMaterial = bodyMat;

        // Hộp bảng điều khiển Keypad
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "KeypadHousing";
        box.transform.SetParent(root.transform, false);
        box.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        box.transform.localScale = new Vector3(0.045f, 0.095f, 0.075f);
        box.GetComponent<Renderer>().sharedMaterial = frameMat;

        // Màn hình LED nhỏ trên hộp
        GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
        screen.name = "KeypadScreen";
        screen.transform.SetParent(box.transform, false);
        screen.transform.localPosition = new Vector3(-0.52f, 0.24f, 0f);
        screen.transform.localScale = new Vector3(0.08f, 0.24f, 0.76f);
        Destroy(screen.GetComponent<Collider>());
        Renderer scrRend = screen.GetComponent<Renderer>();
        scrRend.sharedMaterial = screenMat;

        // Đèn LED báo khóa / mở
        GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        led.name = "StatusLED";
        led.transform.SetParent(box.transform, false);
        led.transform.localPosition = new Vector3(-0.54f, 0.42f, 0.28f);
        led.transform.localScale = new Vector3(0.16f, 0.12f, 0.16f);
        Destroy(led.GetComponent<Collider>());
        Renderer ledRend = led.GetComponent<Renderer>();
        ledRend.sharedMaterial = redLedMat;

        // Các nút bấm nhỏ minh họa 3x3
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                GameObject key = GameObject.CreatePrimitive(PrimitiveType.Cube);
                key.name = "KeyBtn_" + (r * 3 + c + 1);
                key.transform.SetParent(box.transform, false);
                float yOff = -0.02f - r * 0.16f;
                float zOff = -0.22f + c * 0.22f;
                key.transform.localPosition = new Vector3(-0.53f, yOff, zOff);
                key.transform.localScale = new Vector3(0.08f, 0.10f, 0.14f);
                Destroy(key.GetComponent<Collider>());
                key.GetComponent<Renderer>().sharedMaterial = btnMat;
            }
        }

        // Đèn chiếu sáng tại bảng khóa để dễ nhận diện
        GameObject lightObj = new GameObject("KeypadStatusLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(-0.08f, 0.20f, 0f);
        Light ptLight = lightObj.AddComponent<Light>();
        ptLight.type = LightType.Point;
        ptLight.color = new Color(1f, 0.25f, 0.2f);
        ptLight.intensity = 1.6f;
        ptLight.range = 1.4f;
        ptLight.shadows = LightShadows.None;
        ptLight.renderMode = LightRenderMode.ForceVertex;

        CodeLockUI keypad = root.AddComponent<CodeLockUI>();
        keypad.statusPointLight = ptLight;
        keypad.statusLedRenderer = ledRend;
        keypad.screenLedRenderer = scrRend;
        keypad.doorTransform = existingDoorTransform;

        return keypad;
    }

    private void Awake()
    {
        ActiveKeypad = this;
    }

    private void Start()
    {
        if (doorTransform != null && !doorClosedRecorded)
        {
            doorClosedPos = doorTransform.position;
            doorClosedRecorded = true;
        }
    }

    private void Update()
    {
        if (wrongFlashTimer > 0f)
        {
            wrongFlashTimer -= Time.unscaledDeltaTime;
            if (wrongFlashTimer <= 0f && !isUnlocked)
            {
                statusMessage = "NHẬP MẬT MÃ 4 SỐ ĐỂ MỞ KHÓA CỬA SINH HỌC";
                statusColor = new Color(0.4f, 0.9f, 1f);
            }
        }

        // Hiệu ứng mở cửa trượt lên khi đã mở khóa
        if (isUnlocked && doorTransform != null)
        {
            if (!doorClosedRecorded)
            {
                doorClosedPos = doorTransform.position;
                doorClosedRecorded = true;
            }
            Vector3 openTarget = doorClosedPos + new Vector3(0f, 0.42f, 0f);
            doorTransform.position = Vector3.Lerp(doorTransform.position, openTarget, Time.deltaTime * 2.8f);
        }

        if (PlayerController.Instance == null) return;

        float dist = Vector3.Distance(PlayerController.Instance.transform.position, transform.position);

        if (isOpen)
        {
            HandleKeyboardInput();
            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                CloseKeypad();
            }
            return;
        }

        if (dist <= interactDistance)
        {
            if (InputCompat.GetKeyDown(KeyCode.E))
            {
                if (!isUnlocked)
                {
                    OpenKeypad();
                }
            }
        }
    }

    private void HandleKeyboardInput()
    {
        if (isUnlocked) return;

        for (int d = 0; d <= 9; d++)
        {
            KeyCode alphaKey = (KeyCode)((int)KeyCode.Alpha0 + d);
            KeyCode keypadKey = (KeyCode)((int)KeyCode.Keypad0 + d);
            if (InputCompat.GetKeyDown(alphaKey) || InputCompat.GetKeyDown(keypadKey))
            {
                PressDigit(d.ToString());
                return;
            }
        }

        if (InputCompat.GetKeyDown(KeyCode.Backspace))
        {
            PressBackspace();
        }
        else if (InputCompat.GetKeyDown(KeyCode.Return) || InputCompat.GetKeyDown(KeyCode.KeypadEnter))
        {
            SubmitCode();
        }
    }

    public void OpenKeypad()
    {
        isOpen = true;
        currentInput = "";
        statusMessage = "NHẬP MẬT MÃ 4 SỐ TỪ 3 MẢNH GHI CHÚ";
        statusColor = new Color(0.4f, 0.9f, 1f);
        GameAudioManager.PlayUiOpen();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void CloseKeypad()
    {
        if (isOpen && !isUnlocked) GameAudioManager.PlayUiClose();
        isOpen = false;
    }

    private void PressDigit(string digit)
    {
        if (isUnlocked) return;
        if (currentInput.Length < 4)
        {
            currentInput += digit;
            GameAudioManager.PlayPuzzleStep(1.0f + currentInput.Length * 0.05f);
            if (currentInput.Length == 4)
            {
                SubmitCode();
            }
        }
    }

    private void PressBackspace()
    {
        if (isUnlocked) return;
        if (currentInput.Length > 0)
        {
            GameAudioManager.PlayClick(0.86f);
            currentInput = currentInput.Substring(0, currentInput.Length - 1);
        }
    }

    private void ClearCode()
    {
        if (isUnlocked) return;
        GameAudioManager.PlayClick(0.84f);
        currentInput = "";
        statusMessage = "ĐÃ XÓA. HÃY NHẬP LẠI 4 CHỮ SỐ";
        statusColor = new Color(0.8f, 0.85f, 0.9f);
    }

    private void SubmitCode()
    {
        if (isUnlocked) return;

        if (currentInput == targetPasscode)
        {
            UnlockSuccess();
        }
        else
        {
            GameAudioManager.PlayPuzzleError();
            statusMessage = "❌ MÃ '" + currentInput + "' KHÔNG ĐÚNG! HÃY KIỂM TRA 3 MẢNH GHI CHÚ";
            statusColor = new Color(1f, 0.35f, 0.35f);
            wrongFlashTimer = 2.2f;
            currentInput = "";
        }
    }

    public void UnlockSuccess()
    {
        if (isUnlocked) return;
        isUnlocked = true;
        currentInput = targetPasscode;
        GameAudioManager.PlayPuzzleSuccess();
        statusMessage = "✅ MẬT MÃ CHÍNH XÁC (7492)! ĐÃ MỞ KHÓA CỬA KHU SINH HỌC!";
        statusColor = new Color(0.25f, 1f, 0.45f);

        if (statusPointLight != null)
        {
            statusPointLight.color = new Color(0.2f, 1f, 0.4f);
            statusPointLight.intensity = 2.4f;
        }
        if (statusLedRenderer != null)
        {
            statusLedRenderer.sharedMaterial = CreateEmissiveMaterial(new Color(0.2f, 1f, 0.4f), new Color(0.15f, 1f, 0.35f) * 2.5f);
        }

        if (Map3QuestManager.Instance != null)
        {
            Map3QuestManager.Instance.NotifyDoorUnlocked();
        }

        // Tự động đóng bảng keypad sau 1.2 giây để hiển thị bảng Victory Map 3
        Invoke(nameof(CloseKeypad), 1.1f);
    }

    private void InitStyles()
    {
        if (windowStyle != null) return;

        darkBgTex = MakeTex(2, 2, new Color(0.05f, 0.08f, 0.13f, 0.97f));
        panelBgTex = MakeTex(2, 2, new Color(0.09f, 0.14f, 0.22f, 0.95f));
        screenBgTex = MakeTex(2, 2, new Color(0.03f, 0.16f, 0.18f, 0.98f));
        keyBtnTex = MakeTex(2, 2, new Color(0.14f, 0.22f, 0.32f, 0.96f));
        keyBtnHoverTex = MakeTex(2, 2, new Color(0.22f, 0.36f, 0.52f, 0.98f));
        greenBtnTex = MakeTex(2, 2, new Color(0.12f, 0.55f, 0.30f, 0.96f));
        redBtnTex = MakeTex(2, 2, new Color(0.58f, 0.16f, 0.18f, 0.96f));

        windowStyle = new GUIStyle(GUI.skin.box)
        {
            normal = { background = darkBgTex }
        };

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 18,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.35f, 0.92f, 1f) }
        };

        screenStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 28,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = screenBgTex, textColor = new Color(0.3f, 1f, 0.75f) }
        };

        keyBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 20,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = keyBtnTex, textColor = Color.white },
            hover = { background = keyBtnHoverTex, textColor = new Color(0.5f, 0.95f, 1f) },
            active = { background = greenBtnTex, textColor = Color.white }
        };

        actionBtnStyle = new GUIStyle(GUI.skin.button)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = greenBtnTex, textColor = Color.white },
            hover = { background = keyBtnHoverTex, textColor = Color.yellow }
        };

        clueBoxStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(12, 12, 8, 8),
            normal = { background = panelBgTex, textColor = new Color(0.92f, 0.95f, 1f) }
        };

        promptStyle = new GUIStyle(GUI.skin.box)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = darkBgTex, textColor = new Color(0.35f, 0.95f, 1f) }
        };
    }

    private void OnGUI()
    {
        if (PlayerController.Instance == null) return;
        InitStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prevMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        // Nếu đang mở giao diện Keypad
        if (isOpen)
        {
            DrawKeypadModal(vW, vH);
            GUI.matrix = prevMatrix;
            return;
        }

        // Nhãn 3D nổi trên đầu Ổ Khóa chỉ hiện khi nhân vật tiến lại gần (dist <= 0.48m)
        float dist = Vector3.Distance(PlayerController.Instance.transform.position, transform.position);
        Camera cam = Camera.main;
        if (cam != null && dist <= 0.48f)
        {
            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 0.22f);
            if (sp.z > 0f)
            {
                float tagW = 240f;
                float tagH = 24f;
                float tx = Mathf.Clamp((sp.x / uiScale) - tagW * 0.5f, 8f, vW - tagW - 8f);
                float ty = Mathf.Clamp(((Screen.height - sp.y) / uiScale) - tagH, 32f, vH - 90f);
                string tagText = isUnlocked ? "🔓 CỬA MAP 4 ĐÃ MỞ (7492)" : "🔐 Ổ KHÓA CỬA MAP 4 [Phím E]";
                GUI.Box(new Rect(tx, ty, tagW, tagH), tagText, promptStyle);
            }
        }

        // Gợi ý tương tác (hỗ trợ cả bấm phím E lẫn Click chuột) khi đứng gần bảng khóa
        if (dist <= interactDistance)
        {
            float w = Mathf.Min(490f, vW - 24f);
            float h = 44f;
            Rect r = new Rect((vW - w) * 0.5f, vH - 135f, w, h);

            if (!isUnlocked)
            {
                if (GUI.Button(r, "🔢 [Nhấn Phím E hoặc Click] Mở Ổ Khóa Số Cửa Khu Sinh Học (Map 4)", promptStyle))
                {
                    OpenKeypad();
                }
            }
            else
            {
                GUI.Box(r, "✅ Cửa Khu Sinh Học Đã Mở Khóa (Mật mã: 7492)", promptStyle);
            }
        }

        GUI.matrix = prevMatrix;
    }

    private void DrawKeypadModal(float vW, float vH)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float winW = 540f;
        float winH = 445f;
        float winX = (vW - winW) * 0.5f;
        float winY = (vH - winH) * 0.5f;

        GUI.color = new Color(0.25f, 0.85f, 1.0f, 0.95f);
        GUI.DrawTexture(new Rect(winX - 2f, winY - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Box(new Rect(winX, winY, winW, winH), "", windowStyle);

        // Header
        GUI.Label(new Rect(winX + 16f, winY + 10f, winW - 60f, 26f), "🔐 KHÓA SỐ ĐIỆN TỬ — CỬA KHU SINH HỌC (MAP 4)", titleStyle);

        if (GUI.Button(new Rect(winX + winW - 40f, winY + 10f, 28f, 28f), "✕"))
        {
            CloseKeypad();
            return;
        }

        // Màn hình hiển thị 4 chữ số
        string d1 = currentInput.Length > 0 ? currentInput[0].ToString() : "_";
        string d2 = currentInput.Length > 1 ? currentInput[1].ToString() : "_";
        string d3 = currentInput.Length > 2 ? currentInput[2].ToString() : "_";
        string d4 = currentInput.Length > 3 ? currentInput[3].ToString() : "_";
        string displayCode = $"[ {d1} ]   [ {d2} ]   [ {d3} ]   [ {d4} ]";

        GUI.Box(new Rect(winX + 26f, winY + 42f, winW - 52f, 48f), displayCode, screenStyle);

        // Dòng trạng thái
        GUIStyle stStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = statusColor }
        };
        GUI.Label(new Rect(winX + 20f, winY + 94f, winW - 40f, 22f), statusMessage, stStyle);

        // Cột trái: Bàn phím số 3x4
        float padX = winX + 30f;
        float padY = winY + 122f;
        float btnW = 72f;
        float btnH = 48f;
        float gap = 8f;

        string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "OK" };
        for (int i = 0; i < keys.Length; i++)
        {
            int row = i / 3;
            int col = i % 3;
            Rect kr = new Rect(padX + col * (btnW + gap), padY + row * (btnH + gap), btnW, btnH);

            string k = keys[i];
            GUIStyle styleToUse = keyBtnStyle;
            if (k == "CLR")
            {
                styleToUse = new GUIStyle(keyBtnStyle) { fontSize = 15, normal = { background = redBtnTex, textColor = Color.white } };
            }
            else if (k == "OK")
            {
                styleToUse = new GUIStyle(keyBtnStyle) { fontSize = 16, normal = { background = greenBtnTex, textColor = Color.white } };
            }

            if (GUI.Button(kr, k, styleToUse))
            {
                if (k == "CLR") ClearCode();
                else if (k == "OK") SubmitCode();
                else PressDigit(k);
            }
        }

        // Cột phải: Nhật ký 3 Mảnh Ghi Chú Mật Mã đã thu thập
        float infoX = winX + 284f;
        float infoY = winY + 122f;
        float infoW = winW - 308f;

        bool c1 = Map3QuestManager.Instance != null && Map3QuestManager.Instance.HasClue(1);
        bool c2 = Map3QuestManager.Instance != null && Map3QuestManager.Instance.HasClue(2);
        bool c3 = Map3QuestManager.Instance != null && Map3QuestManager.Instance.HasClue(3);
        int clueCount = (c1 ? 1 : 0) + (c2 ? 1 : 0) + (c3 ? 1 : 0);

        string assembled =
            (c1 ? "7  4" : "?  ?") + "  " +
            (c2 ? "9" : "?") + "  " +
            (c3 ? "2" : "?");

        string clueLog =
            $"🗒️ MẢNH GHI CHÚ ({clueCount}/3):\n\n" +
            (c1 ? "✅ Mảnh #1:  [ 7 ] [ 4 ] [ _ ] [ _ ]\n" : "🔒 Mảnh #1:  Chưa tìm thấy (Kệ trái)\n") +
            (c2 ? "✅ Mảnh #2:  [ _ ] [ _ ] [ 9 ] [ _ ]\n" : "🔒 Mảnh #2:  Chưa tìm thấy (Bàn giữa)\n") +
            (c3 ? "✅ Mảnh #3:  [ _ ] [ _ ] [ _ ] [ 2 ]\n\n" : "🔒 Mảnh #3:  Chưa tìm thấy (Kệ đông)\n\n") +
            $"🔑 MÃ GHÉP ĐƯỢC:\n     [  {assembled}  ]";

        GUI.Box(new Rect(infoX, infoY, infoW, 168f), clueLog, clueBoxStyle);

        // Nút tiện ích điền nhanh mật mã khi đã tìm thấy mảnh giấy hoặc test nhanh
        string autoBtnText = (clueCount >= 3)
            ? "⚡ Nhập Nhanh Mã Đã Ghép (7492)"
            : "⚡ Điền Nhanh & Mở Khóa (7492)";

        if (GUI.Button(new Rect(infoX, infoY + 178f, infoW, 46f), autoBtnText, actionBtnStyle))
        {
            currentInput = targetPasscode;
            SubmitCode();
        }

        // Chân trang hướng dẫn
        GUIStyle footerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.78f, 0.86f, 0.96f) }
        };
        GUI.Label(new Rect(winX + 16f, winY + winH - 30f, winW - 32f, 22f),
            "💡 Bấm chuột lên phím số hoặc gõ phím [0-9], [Enter] trên bàn phím, [ESC] để đóng.",
            footerStyle);
    }

    private static Material CreateLitMaterial(Color baseColor, float metallic, float smoothness)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material mat = new Material(sh);
        mat.color = baseColor;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        return mat;
    }

    private static Material CreateEmissiveMaterial(Color baseColor, Color emissionColor)
    {
        Material mat = CreateLitMaterial(baseColor, 0f, 0f);
        mat.EnableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emissionColor);
        return mat;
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
