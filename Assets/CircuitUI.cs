using UnityEngine;

/// <summary>
/// Hộp Điện Gắn Tường & Minigame Nối Mạch Điện (CircuitUI - PUZZLE_ROOM2_FAN_CIRCUIT) cho Map 2 (Bạn 3):
/// - Đặt Hộp Cầu Dao / Mạch Điện ở vách đường ống bên cạnh trước Quạt Thông Gió (Z = 2.22f).
/// - Khi người chơi lại gần bấm [Phím E] hoặc Click chuột -> Mở bảng Minigame CircuitUI.
/// - Người chơi nối đúng 4 cặp dây nguồn/cực cùng màu & ký hiệu (+24V, GND, FAN-PWM, CUTOFF-RELAY)
///   để gọi FanHazard.StopFan() và hoàn thành Mission 3 (MS_ROOM2_STOP_FAN).
/// </summary>
public class CircuitUI : MonoBehaviour
{
    public static CircuitUI Instance { get; private set; }

    [Header("Thông Số Hộp Điện & Minigame Circuit (Map 2)")]
    public string puzzleKey = "PUZZLE_ROOM2_FAN_CIRCUIT";
    public float interactRange = 0.34f;
    public bool isPuzzleOpen = false;
    public bool isSolved = false;

    private struct WireDef
    {
        public string code;
        public string leftTitle;
        public string rightTitle;
        public Color color;

        public WireDef(string c, string lt, string rt, Color col)
        {
            code = c;
            leftTitle = lt;
            rightTitle = rt;
            color = col;
        }
    }

    private static readonly WireDef[] Wires = new WireDef[]
    {
        new WireDef("RED_24V",     "1. CỰC NGUỒN +24V (ĐỎ)",       "CỰC TẢI +24V MOTOR (ĐỎ)",      new Color(0.96f, 0.24f, 0.20f, 1f)),
        new WireDef("BLUE_GND",    "2. CỰC MASS GND (XANH DƯƠNG)", "CỰC MASS COMMON GND (XANH)",   new Color(0.18f, 0.62f, 1.00f, 1f)),
        new WireDef("YELLOW_PWM",  "3. XUNG ĐIỀU TỐC PWM (VÀNG)",  "CỰC XUNG FAN-PWM (VÀNG)",      new Color(0.98f, 0.80f, 0.15f, 1f)),
        new WireDef("GREEN_RELAY", "4. RƠ-LE NGẮT KHẨN (XANH LÁ)", "CỰC CUTOFF RELAY (XANH LÁ)",   new Color(0.20f, 0.90f, 0.42f, 1f))
    };

    // Thứ tự hiển thị các cực bên phải (đã xáo trộn so với bên trái: 2, 0, 3, 1)
    private static readonly int[] RightOrder = new int[] { 2, 0, 3, 1 };

    // connectedRightWireIndex[leftWireIdx] = wireIdx đã nối ở bên phải (-1 nếu chưa nối)
    private readonly int[] connectedTargetForLeft = new int[] { -1, -1, -1, -1 };
    private int selectedLeftWire = -1;
    private string statusMessage = "Hãy chọn 1 đầu dây bên TRÁI, sau đó bấm vào đúng cực cùng màu/ký hiệu ở bên PHẢI.";
    private Color statusColor = new Color(0.85f, 0.94f, 1f, 1f);
    private float solvedCloseTimer = -1f;

    private Renderer boxLedRenderer;
    private Light boxPointLight;
    private Transform breakerLeverTransform;
    private Material ledRedMat;
    private Material ledGreenMat;
    private Camera cachedCam;

    private GUIStyle headerStyle;
    private GUIStyle subStyle;
    private GUIStyle nodeBtnStyle;
    private GUIStyle actionBtnStyle;
    private GUIStyle badgeStyle;

    void Awake()
    {
        Instance = this;
    }

    public static CircuitUI CreateBreakerBoxInMap2(Transform parent, float farWallX, float floorY, float zPos)
    {
        GameObject go = new GameObject("Map2_CircuitBreakerBox");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(farWallX + 0.018f, floorY + 0.115f, zPos);

        CircuitUI ui = go.AddComponent<CircuitUI>();
        ui.BuildBreakerBoxVisuals();
        return ui;
    }

    private static Material MakeMat(Color baseCol, float metallic, float smoothness, Color emission)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = baseCol;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (emission.maxColorComponent > 0.001f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
        }
        return m;
    }

    private static GameObject BuildPart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        p.name = name;
        p.transform.SetParent(parent, false);
        p.transform.localPosition = localPos;
        p.transform.localRotation = Quaternion.Euler(localEuler);
        p.transform.localScale = localScale;
        Collider c = p.GetComponent<Collider>();
        if (c != null) { c.enabled = false; Destroy(c); }
        Renderer r = p.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return p;
    }

    public void BuildBreakerBoxVisuals()
    {
        Material bodyMat = MakeMat(new Color(0.24f, 0.28f, 0.33f), 0.85f, 0.55f, Color.black);
        Material doorMat = MakeMat(new Color(0.32f, 0.36f, 0.42f), 0.80f, 0.60f, Color.black);
        Material yellowTrimMat = MakeMat(new Color(0.95f, 0.75f, 0.15f), 0.35f, 0.55f, new Color(0.35f, 0.25f, 0.03f));
        Material conduitMat = MakeMat(new Color(0.18f, 0.20f, 0.24f), 0.90f, 0.65f, Color.black);
        ledRedMat = MakeMat(new Color(1f, 0.20f, 0.15f), 0.2f, 0.8f, new Color(2.8f, 0.25f, 0.18f));
        ledGreenMat = MakeMat(new Color(0.15f, 1f, 0.42f), 0.2f, 0.8f, new Color(0.22f, 2.7f, 0.65f));

        Transform t = transform;

        // 1. Thân hộp điện công nghiệp gắn tường
        BuildPart(PrimitiveType.Cube, "BoxCabinet", t, Vector3.zero, Vector3.zero, new Vector3(0.030f, 0.115f, 0.088f), bodyMat);
        BuildPart(PrimitiveType.Cube, "BoxFrontPanel", t, new Vector3(0.016f, 0f, 0f), Vector3.zero, new Vector3(0.005f, 0.102f, 0.076f), doorMat);
        BuildPart(PrimitiveType.Cube, "BoxHazardStripe", t, new Vector3(0.019f, -0.038f, 0f), Vector3.zero, new Vector3(0.003f, 0.014f, 0.070f), yellowTrimMat);

        // 2. Đường ống luồn dây điện nối từ hộp điện chạy dọc tường tới Quạt Thông Gió
        BuildPart(PrimitiveType.Cylinder, "PowerConduit_Vert", t, new Vector3(-0.006f, 0.075f, 0f), Vector3.zero, new Vector3(0.010f, 0.045f, 0.010f), conduitMat);
        BuildPart(PrimitiveType.Cube, "PowerConduit_ToFan", t, new Vector3(-0.006f, 0.115f, 0.24f), Vector3.zero, new Vector3(0.010f, 0.010f, 0.48f), conduitMat);

        // 3. Cần gạt cầu dao (Breaker Lever) và đèn LED báo hiệu
        GameObject leverPivot = new GameObject("BreakerLeverPivot");
        leverPivot.transform.SetParent(t, false);
        leverPivot.transform.localPosition = new Vector3(0.020f, 0.005f, -0.014f);
        leverPivot.transform.localRotation = Quaternion.Euler(0f, 0f, -28f);
        breakerLeverTransform = leverPivot.transform;
        BuildPart(PrimitiveType.Cube, "LeverArm", breakerLeverTransform, new Vector3(0.008f, 0f, 0f), Vector3.zero, new Vector3(0.020f, 0.006f, 0.012f), yellowTrimMat);

        GameObject ledGo = BuildPart(PrimitiveType.Sphere, "BreakerStatusLED", t, new Vector3(0.020f, 0.034f, 0.018f), Vector3.zero, new Vector3(0.014f, 0.014f, 0.014f), ledRedMat);
        boxLedRenderer = ledGo.GetComponent<Renderer>();

        GameObject lGo = new GameObject("BreakerBoxLight");
        lGo.transform.SetParent(t, false);
        lGo.transform.localPosition = new Vector3(0.045f, 0.02f, 0f);
        boxPointLight = lGo.AddComponent<Light>();
        boxPointLight.type = LightType.Point;
        boxPointLight.color = new Color(1f, 0.32f, 0.22f);
        boxPointLight.intensity = 1.15f;
        boxPointLight.range = 0.45f;
        boxPointLight.shadows = LightShadows.None;
    }

    void Update()
    {
        if (solvedCloseTimer > 0f)
        {
            solvedCloseTimer -= Time.deltaTime;
            if (solvedCloseTimer <= 0f)
            {
                isPuzzleOpen = false;
            }
        }

        if (isPuzzleOpen)
        {
            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                isPuzzleOpen = false;
            }
            return;
        }

        if (isSolved) return;
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;

        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        float dx = pc.transform.position.x - transform.position.x;
        float dz = pc.transform.position.z - transform.position.z;
        float dist = Mathf.Sqrt(dx * dx + dz * dz);

        if (dist <= interactRange && InputCompat.GetKeyDown(KeyCode.E))
        {
            OpenCircuitPuzzle();
        }
    }

    public void OpenCircuitPuzzle()
    {
        if (isSolved)
        {
            ItemPickup.ShowToast("✔ Hộp điện này đã được ngắt mạch thành công! Quạt thông gió đã dừng.");
            return;
        }

        isPuzzleOpen = true;
        selectedLeftWire = 0;
        GameAudioManager.PlayUiOpen();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        statusMessage = "Chọn 1 Cực Nguồn bên TRÁI, sau đó click vào đúng Cực Tải cùng màu ở bên PHẢI.";
        statusColor = new Color(0.75f, 0.95f, 1f, 1f);
    }

    public void ResetConnections()
    {
        for (int i = 0; i < connectedTargetForLeft.Length; i++)
        {
            connectedTargetForLeft[i] = -1;
        }
        selectedLeftWire = 0;
        statusMessage = "Đã tháo toàn bộ dây nối. Hãy nối lại 4 cặp dây đúng màu/ký hiệu.";
        statusColor = new Color(1f, 0.88f, 0.40f, 1f);
    }

    private void ConnectLeftToRight(int leftIdx, int rightWireIdx)
    {
        if (leftIdx < 0 || leftIdx >= Wires.Length) return;

        // Nếu cực bên phải này trước đó đang gắn với dây khác thì gỡ ra
        for (int i = 0; i < connectedTargetForLeft.Length; i++)
        {
            if (connectedTargetForLeft[i] == rightWireIdx)
            {
                connectedTargetForLeft[i] = -1;
            }
        }

        connectedTargetForLeft[leftIdx] = rightWireIdx;

        if (leftIdx == rightWireIdx)
        {
            GameAudioManager.PlayPuzzleStep(1.06f);
            statusMessage = $"✔ Đã nối chính xác kênh [{Wires[leftIdx].code}]!";
            statusColor = new Color(0.42f, 1f, 0.65f, 1f);

            // Tự động chọn dây tiếp theo chưa nối đúng
            int nextWire = -1;
            for (int i = 0; i < Wires.Length; i++)
            {
                if (connectedTargetForLeft[i] != i)
                {
                    nextWire = i;
                    break;
                }
            }
            selectedLeftWire = nextWire;
        }
        else
        {
            GameAudioManager.PlayPuzzleError();
            statusMessage = $"⚠️ Dây [{Wires[leftIdx].code}] đang nối lệch sang [{Wires[rightWireIdx].code}]! Hãy nối đúng cặp cùng màu.";
            statusColor = new Color(1f, 0.52f, 0.35f, 1f);
        }

        CheckIfAllWiresSolved();
    }

    private void CheckIfAllWiresSolved()
    {
        for (int i = 0; i < Wires.Length; i++)
        {
            if (connectedTargetForLeft[i] != i) return;
        }

        // Đã nối đúng toàn bộ 4 dây!
        CompleteCircuitPuzzle();
    }

    public void CompleteCircuitPuzzle()
    {
        if (isSolved) return;
        isSolved = true;
        selectedLeftWire = -1;
        GameAudioManager.PlayPuzzleSuccess();
        statusMessage = "⚡ ĐÃ KÍCH HOẠT MẠCH NGẮT KHẨN CẤP! QUẠT THÔNG GIÓ ĐÃ DỪNG HOẠT ĐỘNG!";
        statusColor = new Color(0.35f, 1f, 0.60f, 1f);
        solvedCloseTimer = 2.2f;

        if (boxLedRenderer != null && ledGreenMat != null)
        {
            boxLedRenderer.sharedMaterial = ledGreenMat;
        }
        if (boxPointLight != null)
        {
            boxPointLight.color = new Color(0.20f, 1f, 0.48f);
        }
        if (breakerLeverTransform != null)
        {
            breakerLeverTransform.localRotation = Quaternion.Euler(0f, 0f, 28f);
        }

        if (FanHazard.Instance != null)
        {
            FanHazard.Instance.StopFan();
        }

        if (Map2QuestManager.Instance != null)
        {
            Map2QuestManager.Instance.NotifyFanStopped();
        }
    }

    private void EnsureStyles()
    {
        if (headerStyle != null) return;

        headerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 17
        };
        headerStyle.normal.textColor = new Color(1f, 0.88f, 0.32f, 1f);

        subStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13,
            wordWrap = true
        };
        subStyle.normal.textColor = Color.white;

        nodeBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13
        };
        nodeBtnStyle.normal.textColor = Color.white;

        actionBtnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 13
        };
        actionBtnStyle.normal.textColor = Color.white;

        badgeStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        badgeStyle.normal.textColor = new Color(0.38f, 0.96f, 1f, 1f);
    }

    private static void DrawHorizontalSegment(float x1, float x2, float y, float thickness, Color col)
    {
        float minX = Mathf.Min(x1, x2);
        float maxX = Mathf.Max(x1, x2);
        GUI.color = col;
        GUI.DrawTexture(new Rect(minX - thickness * 0.5f, y - thickness * 0.5f, (maxX - minX) + thickness, thickness), Texture2D.whiteTexture);
    }

    private static void DrawVerticalSegment(float x, float y1, float y2, float thickness, Color col)
    {
        float minY = Mathf.Min(y1, y2);
        float maxY = Mathf.Max(y1, y2);
        GUI.color = col;
        GUI.DrawTexture(new Rect(x - thickness * 0.5f, minY - thickness * 0.5f, thickness, (maxY - minY) + thickness), Texture2D.whiteTexture);
    }

    private static void DrawPinSocket(Vector2 center, Color wireColor, bool isConnected, bool isSelected)
    {
        // Đế kim loại ngoài
        float outer = isSelected ? 20f : 16f;
        GUI.color = isSelected ? Color.white : new Color(0.32f, 0.38f, 0.46f, 1f);
        GUI.DrawTexture(new Rect(center.x - outer * 0.5f, center.y - outer * 0.5f, outer, outer), Texture2D.whiteTexture);

        // Vành cách điện tối
        GUI.color = new Color(0.06f, 0.08f, 0.12f, 1f);
        GUI.DrawTexture(new Rect(center.x - 6f, center.y - 6f, 12f, 12f), Texture2D.whiteTexture);

        // Lõi đèn cực điện
        GUI.color = isConnected ? Color.Lerp(wireColor, Color.white, 0.25f) : wireColor * 0.85f;
        GUI.DrawTexture(new Rect(center.x - 4f, center.y - 4f, 8f, 8f), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    /// <summary>
    /// Vẽ đường dây mạch điện công nghiệp 3 đoạn vuông góc chuẩn xác 100% tới từng pixel
    /// (Không dùng RotateAroundPivot nên không bao giờ bị lệch góc hay lệch tâm ở mọi độ phân giải 1080p/2K/4K).
    /// </summary>
    private static void DrawPrecisionCircuitWire(Vector2 leftPin, Vector2 rightPin, float laneX, Color wireCol, bool isCorrectMatch, int wireIndex)
    {
        Color saved = GUI.color;

        // 1. Lớp vỏ bọc cáp tối (Outer Jacket - 10px) tạo độ nổi 3D rõ nét
        Color jacketCol = new Color(0.03f, 0.05f, 0.08f, 0.96f);
        DrawHorizontalSegment(leftPin.x, laneX, leftPin.y, 10f, jacketCol);
        DrawVerticalSegment(laneX, leftPin.y, rightPin.y, 10f, jacketCol);
        DrawHorizontalSegment(laneX, rightPin.x, rightPin.y, 10f, jacketCol);

        // 2. Lớp lõi dây dẫn màu sắc rực rỡ (Core Wire - 6px)
        Color coreCol = isCorrectMatch ? wireCol : Color.Lerp(wireCol, new Color(1f, 0.3f, 0.2f), 0.35f);
        DrawHorizontalSegment(leftPin.x, laneX, leftPin.y, 6f, coreCol);
        DrawVerticalSegment(laneX, leftPin.y, rightPin.y, 6f, coreCol);
        DrawHorizontalSegment(laneX, rightPin.x, rightPin.y, 6f, coreCol);

        // 3. Đường sáng tâm dây (Center Highlight - 2px)
        Color hiCol = Color.Lerp(coreCol, Color.white, 0.55f);
        DrawHorizontalSegment(leftPin.x, laneX, leftPin.y, 2f, hiCol);
        DrawVerticalSegment(laneX, leftPin.y, rightPin.y, 2f, hiCol);
        DrawHorizontalSegment(laneX, rightPin.x, rightPin.y, 2f, hiCol);

        // 4. Khớp nối góc vuông (Corner Nodes) tại 2 điểm rẽ
        GUI.color = Color.Lerp(coreCol, Color.white, 0.35f);
        GUI.DrawTexture(new Rect(laneX - 5f, leftPin.y - 5f, 10f, 10f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(laneX - 5f, rightPin.y - 5f, 10f, 10f), Texture2D.whiteTexture);

        // 5. Hiệu ứng hạt xung điện (Energy Pulse) chạy dọc theo dây từ Trái sang Phải
        float seg1 = Mathf.Abs(laneX - leftPin.x);
        float seg2 = Mathf.Abs(rightPin.y - leftPin.y);
        float seg3 = Mathf.Abs(rightPin.x - laneX);
        float totalLen = seg1 + seg2 + seg3;

        if (totalLen > 1f)
        {
            float pulseDist = Mathf.Repeat(Time.time * 220f + wireIndex * 45f, totalLen);
            Vector2 pulsePos;
            if (pulseDist <= seg1)
            {
                float t = seg1 > 0.01f ? (pulseDist / seg1) : 0f;
                pulsePos = new Vector2(Mathf.Lerp(leftPin.x, laneX, t), leftPin.y);
            }
            else if (pulseDist <= seg1 + seg2)
            {
                float t = seg2 > 0.01f ? ((pulseDist - seg1) / seg2) : 0f;
                pulsePos = new Vector2(laneX, Mathf.Lerp(leftPin.y, rightPin.y, t));
            }
            else
            {
                float t = seg3 > 0.01f ? ((pulseDist - seg1 - seg2) / seg3) : 0f;
                pulsePos = new Vector2(Mathf.Lerp(laneX, rightPin.x, t), rightPin.y);
            }

            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(pulsePos.x - 4f, pulsePos.y - 4f, 8f, 8f), Texture2D.whiteTexture);
        }

        GUI.color = saved;
    }

    void OnGUI()
    {
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;

        EnsureStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        Matrix4x4 prevMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        if (isPuzzleOpen)
        {
            DrawCircuitPuzzleWindow(vW, vH);
            GUI.matrix = prevMatrix;
            return;
        }

        // Hiển thị nhãn 3D & nút tương tác khi người chơi đứng gần Hộp Điện
        PlayerController pc = PlayerController.Instance;
        if (pc != null)
        {
            float dx = pc.transform.position.x - transform.position.x;
            float dz = pc.transform.position.z - transform.position.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);

            if (cachedCam == null) cachedCam = Camera.main;
            if (cachedCam != null && dist <= 0.48f)
            {
                Vector3 sp = cachedCam.WorldToScreenPoint(transform.position + Vector3.up * 0.085f);
                if (sp.z > 0f)
                {
                    float tagW = 205f;
                    float tagH = 24f;
                    float tx = (sp.x / uiScale) - tagW * 0.5f;
                    float ty = ((Screen.height - sp.y) / uiScale) - tagH - 6f;

                    GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.90f);
                    GUI.DrawTexture(new Rect(tx, ty, tagW, tagH), Texture2D.whiteTexture);
                    GUI.color = Color.white;

                    badgeStyle.normal.textColor = isSolved
                        ? new Color(0.38f, 1f, 0.62f, 1f)
                        : new Color(1f, 0.86f, 0.32f, 1f);

                    string tagText = isSolved
                        ? "✔ ĐÃ NGẮT ĐIỆN"
                        : "⚡ HỘP ĐIỆN [Phím E]";
                    GUI.Label(new Rect(tx, ty, tagW, tagH), tagText, badgeStyle);
                }
            }

            if (!isSolved && dist <= interactRange)
            {
                float boxW = 360f;
                float boxH = 64f;
                float boxX = (vW - boxW) * 0.5f;
                float boxY = vH - 148f;

                GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.95f);
                GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.80f, 0.22f, 0.95f);
                GUI.Box(new Rect(boxX, boxY, boxW, boxH), "");
                GUI.color = Color.white;

                GUI.Label(new Rect(boxX, boxY + 5f, boxW, 20f), "⚡ HỘP ĐIỆN QUẠT THÔNG GIÓ", badgeStyle);

                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.18f, 0.72f, 0.95f, 1f);
                if (GUI.Button(new Rect(boxX + 32f, boxY + 28f, boxW - 64f, 28f), "🔌 Bấm [Phím E] Mở Bảng Mạch", actionBtnStyle))
                {
                    OpenCircuitPuzzle();
                }
                GUI.backgroundColor = prevBg;
            }
        }

        GUI.matrix = prevMatrix;
    }

    private void DrawCircuitPuzzleWindow(float vW, float vH)
    {
        // Lớp phủ mờ toàn màn hình
        GUI.color = new Color(0f, 0f, 0f, 0.76f);
        GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);

        float winW = 760f;
        float winH = 456f;
        float winX = (vW - winW) * 0.5f;
        float winY = (vH - winH) * 0.5f;

        // Khung viền & nền bảng mạch chính
        Color frameBorderCol = isSolved
            ? new Color(0.25f, 0.96f, 0.55f, 0.98f)
            : new Color(0.22f, 0.78f, 0.96f, 0.96f);
        GUI.color = frameBorderCol;
        GUI.DrawTexture(new Rect(winX - 2f, winY - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);

        GUI.color = new Color(0.06f, 0.09f, 0.14f, 0.98f);
        GUI.DrawTexture(new Rect(winX, winY, winW, winH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // Tiêu đề gọn gàng, rõ ràng
        GUI.Label(new Rect(winX + 16f, winY + 10f, winW - 32f, 26f), "⚡ HỘP ĐIỆN ĐIỀU KHIỂN QUẠT THÔNG GIÓ — MAP 2", headerStyle);
        subStyle.normal.textColor = new Color(0.78f, 0.90f, 0.98f, 1f);
        GUI.Label(new Rect(winX + 20f, winY + 36f, winW - 40f, 20f), "Nối 4 Cực Nguồn (Bên Trái) sang đúng 4 Cực Tải cùng màu (Bên Phải) để ngắt nguồn quạt", subStyle);

        // Kích thước 2 cột cực điện và khoang bảng mạch PCB ở giữa
        float leftColX = winX + 24f;
        float nodeW = 216f;
        float nodeH = 46f;
        float rightColX = winX + winW - 24f - nodeW;
        float startY = winY + 78f;
        float rowGap = 64f;

        // Khoang mạch PCB ở giữa 2 cột
        float bayX = leftColX + nodeW + 6f;
        float bayW = rightColX - bayX - 6f;
        float bayY = startY - 12f;
        float bayH = 3f * rowGap + nodeH + 24f;

        GUI.color = new Color(0.03f, 0.06f, 0.10f, 0.96f);
        GUI.DrawTexture(new Rect(bayX, bayY, bayW, bayH), Texture2D.whiteTexture);
        GUI.color = new Color(0.14f, 0.26f, 0.36f, 0.7f);
        GUI.Box(new Rect(bayX, bayY, bayW, bayH), "");

        // Vẽ 4 đường rãnh mạch dọc mờ (PCB Bus Lanes) để dây đi theo làn chuẩn xác, không rối
        float[] laneX = new float[4];
        float laneStart = bayX + 48f;
        float laneSpacing = (bayW - 96f) / 3f;
        for (int i = 0; i < 4; i++)
        {
            laneX[i] = laneStart + i * laneSpacing;
            GUI.color = new Color(0.12f, 0.20f, 0.28f, 0.55f);
            GUI.DrawTexture(new Rect(laneX[i] - 1f, bayY + 8f, 2f, bayH - 16f), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        // Tọa độ chính xác tâm các chốt cắm (Pin Sockets) Trái & Phải
        Vector2[] leftPins = new Vector2[4];
        Vector2[] rightPinsBySlot = new Vector2[4];

        for (int i = 0; i < 4; i++)
        {
            float cy = startY + i * rowGap + nodeH * 0.5f;
            leftPins[i] = new Vector2(bayX + 14f, cy);
            rightPinsBySlot[i] = new Vector2(bayX + bayW - 14f, cy);

            // Thanh đồng ngắn nối từ nút bấm ra chốt cắm
            DrawHorizontalSegment(leftColX + nodeW, leftPins[i].x, cy, 4f, Wires[i].color * 0.85f);
            int rightWireIdx = RightOrder[i];
            DrawHorizontalSegment(rightPinsBySlot[i].x, rightColX, cy, 4f, Wires[rightWireIdx].color * 0.85f);
        }

        // 1. Vẽ toàn bộ các đường dây điện đã nối với độ chính xác tuyệt đối tới từng chốt cắm
        for (int l = 0; l < 4; l++)
        {
            int targetWire = connectedTargetForLeft[l];
            if (targetWire < 0) continue;

            int rightSlot = 0;
            for (int s = 0; s < 4; s++)
            {
                if (RightOrder[s] == targetWire)
                {
                    rightSlot = s;
                    break;
                }
            }

            bool isMatch = (targetWire == l);
            DrawPrecisionCircuitWire(leftPins[l], rightPinsBySlot[rightSlot], laneX[l], Wires[l].color, isMatch, l);
        }

        // 2. Vẽ các chốt cắm tròn (Terminal Pin Sockets) đè lên đầu mút dây để khớp khít 100%
        for (int i = 0; i < 4; i++)
        {
            bool leftConnected = connectedTargetForLeft[i] >= 0;
            DrawPinSocket(leftPins[i], Wires[i].color, leftConnected, selectedLeftWire == i);

            int rightWireIdx = RightOrder[i];
            bool rightConnected = false;
            for (int l = 0; l < 4; l++)
            {
                if (connectedTargetForLeft[l] == rightWireIdx)
                {
                    rightConnected = true;
                    break;
                }
            }
            DrawPinSocket(rightPinsBySlot[i], Wires[rightWireIdx].color, rightConnected, false);
        }

        Color prevBg = GUI.backgroundColor;

        // 3. Vẽ 4 nút Cực Nguồn bên TRÁI
        for (int l = 0; l < 4; l++)
        {
            Rect r = new Rect(leftColX, startY + l * rowGap, nodeW, nodeH);
            bool isSel = (selectedLeftWire == l);
            bool isCorrect = (connectedTargetForLeft[l] == l);

            GUI.color = isSel ? Color.white : Wires[l].color;
            GUI.DrawTexture(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.backgroundColor = isSel
                ? Color.Lerp(Wires[l].color, Color.white, 0.35f)
                : Color.Lerp(Wires[l].color, new Color(0.08f, 0.10f, 0.14f), 0.42f);

            string prefix = isCorrect ? "✔ " : (isSel ? "▶ " : "");
            if (GUI.Button(r, prefix + Wires[l].leftTitle, nodeBtnStyle))
            {
                selectedLeftWire = l;
                statusMessage = $"Đang chọn [{Wires[l].leftTitle}] -> Hãy bấm vào cực cùng màu ở cột bên PHẢI.";
                statusColor = Wires[l].color;
            }
        }

        // 4. Vẽ 4 nút Cực Tải bên PHẢI
        for (int s = 0; s < 4; s++)
        {
            int wireIdx = RightOrder[s];
            Rect r = new Rect(rightColX, startY + s * rowGap, nodeW, nodeH);
            bool isMatched = (connectedTargetForLeft[wireIdx] == wireIdx);

            GUI.color = Wires[wireIdx].color;
            GUI.DrawTexture(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.backgroundColor = isMatched
                ? Color.Lerp(Wires[wireIdx].color, Color.white, 0.25f)
                : Color.Lerp(Wires[wireIdx].color, new Color(0.08f, 0.10f, 0.14f), 0.42f);

            string prefix = isMatched ? "✔ " : "🔌 ";
            if (GUI.Button(r, prefix + Wires[wireIdx].rightTitle, nodeBtnStyle))
            {
                if (selectedLeftWire >= 0)
                {
                    ConnectLeftToRight(selectedLeftWire, wireIdx);
                }
                else
                {
                    ConnectLeftToRight(wireIdx, wireIdx);
                }
            }
        }

        // Thanh trạng thái
        Rect statusRect = new Rect(winX + 24f, winY + winH - 92f, winW - 48f, 34f);
        GUI.color = new Color(0.04f, 0.06f, 0.10f, 0.96f);
        GUI.DrawTexture(statusRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        subStyle.normal.textColor = statusColor;
        GUI.Label(statusRect, statusMessage, subStyle);

        // Hàng nút chức năng dưới cùng
        float btnY = winY + winH - 48f;
        GUI.backgroundColor = new Color(0.75f, 0.45f, 0.16f, 1f);
        if (GUI.Button(new Rect(winX + 24f, btnY, 200f, 36f), "🔄 Đặt Lại Dây Nối", actionBtnStyle))
        {
            ResetConnections();
        }

        GUI.backgroundColor = new Color(0.18f, 0.78f, 0.42f, 1f);
        if (GUI.Button(new Rect(winX + 250f, btnY, 260f, 36f), "⚡ Tự Động Nối Nhanh (Auto-Wire)", actionBtnStyle))
        {
            for (int i = 0; i < 4; i++) connectedTargetForLeft[i] = i;
            CheckIfAllWiresSolved();
        }

        GUI.backgroundColor = isSolved ? new Color(0.18f, 0.82f, 0.45f, 1f) : new Color(0.78f, 0.22f, 0.22f, 1f);
        string closeLabel = isSolved ? "✔ Hoàn Tất [ESC]" : "✖ Đóng Bảng Mạch [ESC]";
        if (GUI.Button(new Rect(winX + winW - 224f, btnY, 200f, 36f), closeLabel, actionBtnStyle))
        {
            isPuzzleOpen = false;
        }

        GUI.backgroundColor = prevBg;
    }
}
