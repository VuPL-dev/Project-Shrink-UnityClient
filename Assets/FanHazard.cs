using UnityEngine;

/// <summary>
/// Chướng ngại vật Quạt Thông Gió Công Nghiệp Khổng Lồ (FanHazard) cho Map 2 (ROOM_02_VENTILATION - Bạn 3):
/// - Cánh quạt xoay liên tục chắn ngang đoạn cuối đường ống thông gió (Z = 2.72f).
/// - Khi chưa ngắt điện:
///   + Tạo vùng gió mạnh đẩy lùi người chơi (Z: 1.98f -> 2.62f) kèm hiệu ứng luồng gió bay ngược.
///   + Chặn cứng lối đi tại Z = 2.55f; nếu chạm vào cánh quạt đang quay sẽ bị đẩy bật ra và mất máu (12 HP).
/// - Khi giải xong Minigame CircuitUI: gọi StopFan() -> cánh quạt giảm tốc rồi dừng hẳn ở góc mở lối đi,
///   tắt gió đẩy lùi & sát thương, cho phép người chơi đi qua họng quạt sang Cửa Thoát Map 3 (MS_ROOM2_ESCAPE_VENT).
/// </summary>
public class FanHazard : MonoBehaviour
{
    public static FanHazard Instance { get; private set; }

    [Header("1. Trạng Thái Quạt Thông Gió")]
    public bool isRunning = true;
    public float maxSpinSpeed = 560f;
    public float currentSpinSpeed = 560f;
    public float fanPlaneZ = 2.72f;
    public float ductCenterX = 1.65f;
    public float ductFloorY = 0.0467f;
    public float ductHeight = 0.30f;

    [Header("2. Vùng Gió Đẩy Lùi & Sát Thương Cánh Quạt")]
    public float windZoneStartZ = 1.98f;
    public float bladeHazardZ = 2.54f;
    public float windPushSpeed = 0.25f;
    public float bladeContactDamage = 12f;
    public float damageCooldown = 0.95f;

    public bool IsStopped => !isRunning && currentSpinSpeed <= 5f;

    private Transform rotorHubTransform;
    private Transform windStreaksRoot;
    private Transform[] windStreakBars;
    private Renderer statusLampRenderer;
    private Light statusPointLight;
    private Material redStatusMat;
    private Material greenStatusMat;
    private float lastDamageTime = -10f;
    private float lastWarningToastTime = -10f;
    private Camera cachedCam;
    private GUIStyle labelStyle;

    void Awake()
    {
        Instance = this;
    }

    public static FanHazard CreateInMap2(Transform parent, float centerX, float floorY, float height, float zPos)
    {
        GameObject go = new GameObject("Map2_GiantVentFan_Hazard");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(centerX, floorY, zPos);

        FanHazard hazard = go.AddComponent<FanHazard>();
        hazard.ductCenterX = centerX;
        hazard.ductFloorY = floorY;
        hazard.ductHeight = height;
        hazard.fanPlaneZ = zPos;
        hazard.windZoneStartZ = zPos - 0.72f;
        hazard.bladeHazardZ = zPos - 0.16f;
        hazard.BuildFanVisuals();
        return hazard;
    }

    private static Material CreateLitMat(Color baseCol, float metallic, float smoothness, Color emission)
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

    private static GameObject MakePart(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        p.name = name;
        p.transform.SetParent(parent, false);
        p.transform.localPosition = localPos;
        p.transform.localRotation = Quaternion.Euler(localEuler);
        p.transform.localScale = localScale;

        Collider c = p.GetComponent<Collider>();
        if (c != null)
        {
            c.enabled = false;
            Destroy(c);
        }

        Renderer r = p.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return p;
    }

    public void BuildFanVisuals()
    {
        float halfH = ductHeight * 0.5f;
        float radius = Mathf.Min(0.165f, halfH - 0.01f);

        Material frameMat = CreateLitMat(new Color(0.22f, 0.25f, 0.29f), 0.90f, 0.60f, Color.black);
        Material hazardStripeMat = CreateLitMat(new Color(0.92f, 0.72f, 0.12f), 0.45f, 0.50f, new Color(0.25f, 0.18f, 0.02f));
        Material hubMat = CreateLitMat(new Color(0.16f, 0.18f, 0.22f), 0.92f, 0.68f, Color.black);
        Material bladeMat = CreateLitMat(new Color(0.62f, 0.67f, 0.72f), 0.88f, 0.72f, new Color(0.06f, 0.08f, 0.10f));
        Material windMat = CreateLitMat(new Color(0.65f, 0.92f, 1.0f), 0.1f, 0.8f, new Color(0.35f, 0.82f, 1.1f));
        redStatusMat = CreateLitMat(new Color(1f, 0.18f, 0.15f), 0.2f, 0.8f, new Color(2.8f, 0.25f, 0.20f));
        greenStatusMat = CreateLitMat(new Color(0.18f, 1f, 0.38f), 0.2f, 0.8f, new Color(0.25f, 2.6f, 0.65f));

        Transform root = transform;

        // 1. Khung vách đỡ quạt thông gió công nghiệp (Chừa họng tròn ở giữa)
        MakePart(PrimitiveType.Cube, "FanFrame_Top", root, new Vector3(0f, ductHeight - 0.018f, 0f), Vector3.zero, new Vector3(0.35f, 0.036f, 0.045f), frameMat);
        MakePart(PrimitiveType.Cube, "FanFrame_Bottom", root, new Vector3(0f, 0.012f, 0f), Vector3.zero, new Vector3(0.35f, 0.024f, 0.045f), hazardStripeMat);
        MakePart(PrimitiveType.Cube, "FanFrame_FarSide", root, new Vector3(-0.155f, halfH, 0f), Vector3.zero, new Vector3(0.042f, ductHeight, 0.045f), frameMat);
        MakePart(PrimitiveType.Cube, "FanFrame_NearSide", root, new Vector3(0.155f, halfH, 0f), Vector3.zero, new Vector3(0.042f, ductHeight, 0.025f), hazardStripeMat);

        // Vành tròn bảo vệ quanh cánh quạt (8 đoạn ghép thành vòng tròn)
        int ringSegments = 12;
        for (int i = 0; i < ringSegments; i++)
        {
            float ang = i * (360f / ringSegments);
            float rad = ang * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Cos(rad) * radius, halfH + Mathf.Sin(rad) * radius, 0f);
            Material segMat = (i % 2 == 0) ? frameMat : hazardStripeMat;
            MakePart(PrimitiveType.Cube, "FanShroudSeg_" + i, root, p, new Vector3(0f, 0f, ang + 90f), new Vector3(0.088f, 0.016f, 0.052f), segMat);
        }

        // Thanh giá đỡ trục Motor chữ thập mỏng phía sau quạt (không cản lối đi ở nửa dưới khi quạt dừng)
        MakePart(PrimitiveType.Cube, "MotorStrut_Upper", root, new Vector3(0f, halfH + radius * 0.5f, 0.022f), Vector3.zero, new Vector3(0.016f, radius, 0.012f), frameMat);
        MakePart(PrimitiveType.Cube, "MotorStrut_Far", root, new Vector3(-radius * 0.5f, halfH, 0.022f), Vector3.zero, new Vector3(radius, 0.016f, 0.012f), frameMat);

        // 2. Trục Motor Trung Tâm & 4 Cánh Quạt Khổng Lồ Xoay Liên Tục
        GameObject rotorGo = new GameObject("FanRotorHub");
        rotorGo.transform.SetParent(root, false);
        rotorGo.transform.localPosition = new Vector3(0f, halfH + 0.025f, 0f);
        rotorHubTransform = rotorGo.transform;

        MakePart(PrimitiveType.Cylinder, "RotorCore", rotorHubTransform, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.052f, 0.026f, 0.052f), hubMat);

        // Đèn LED trạng thái ngay tâm trục quạt (Đỏ = Đang quay nguy hiểm, Xanh Lá = Đã ngắt điện)
        GameObject lampGo = MakePart(PrimitiveType.Sphere, "FanStatusLamp", rotorHubTransform, new Vector3(0f, 0f, -0.028f), Vector3.zero, new Vector3(0.026f, 0.026f, 0.016f), redStatusMat);
        statusLampRenderer = lampGo.GetComponent<Renderer>();

        GameObject lGo = new GameObject("FanHazardLight");
        lGo.transform.SetParent(root, false);
        lGo.transform.localPosition = new Vector3(0f, halfH, -0.06f);
        statusPointLight = lGo.AddComponent<Light>();
        statusPointLight.type = LightType.Point;
        statusPointLight.color = new Color(1f, 0.22f, 0.18f);
        statusPointLight.intensity = 1.45f;
        statusPointLight.range = 0.75f;
        statusPointLight.shadows = LightShadows.None;

        // 4 Cánh quạt kim loại bản rộng
        float bladeLen = radius * 0.88f;
        for (int b = 0; b < 4; b++)
        {
            float angle = b * 90f;
            GameObject bladePivot = new GameObject("BladePivot_" + b);
            bladePivot.transform.SetParent(rotorHubTransform, false);
            bladePivot.transform.localRotation = Quaternion.Euler(0f, 0f, angle);

            MakePart(
                PrimitiveType.Cube,
                "FanBlade_" + b,
                bladePivot.transform,
                new Vector3(0f, bladeLen * 0.56f, 0f),
                new Vector3(0f, 24f, 0f),
                new Vector3(0.044f, bladeLen, 0.007f),
                bladeMat
            );

            // Viền vàng cảnh báo ở đầu mút mỗi cánh quạt
            MakePart(
                PrimitiveType.Cube,
                "FanBladeTip_" + b,
                bladePivot.transform,
                new Vector3(0f, bladeLen * 0.98f, 0f),
                new Vector3(0f, 24f, 0f),
                new Vector3(0.046f, 0.016f, 0.009f),
                hazardStripeMat
            );
        }

        // 3. Hiệu ứng luồng gió thổi ngược (Wind Streaks) trong vùng gió trước quạt
        GameObject streaksGo = new GameObject("WindStreaksRoot");
        streaksGo.transform.SetParent(root, false);
        streaksGo.transform.localPosition = Vector3.zero;
        windStreaksRoot = streaksGo.transform;

        windStreakBars = new Transform[6];
        for (int w = 0; w < windStreakBars.Length; w++)
        {
            float ox = (w % 3 - 1) * 0.085f;
            float oy = 0.06f + (w / 3) * 0.11f;
            float oz = -0.12f - w * 0.10f;
            GameObject bar = MakePart(PrimitiveType.Cube, "WindStreak_" + w, windStreaksRoot, new Vector3(ox, oy, oz), Vector3.zero, new Vector3(0.004f, 0.004f, 0.14f), windMat);
            windStreakBars[w] = bar.transform;
        }
    }

    public void StopFan()
    {
        if (!isRunning) return;
        isRunning = false;
        GameAudioManager.PlayFanStop();

        if (statusLampRenderer != null && greenStatusMat != null)
        {
            statusLampRenderer.sharedMaterial = greenStatusMat;
        }
        if (statusPointLight != null)
        {
            statusPointLight.color = new Color(0.20f, 1.0f, 0.45f);
            statusPointLight.intensity = 1.15f;
        }
        if (windStreaksRoot != null)
        {
            windStreaksRoot.gameObject.SetActive(false);
        }

        ItemPickup.ShowToast("✅ Quạt Thông Gió Khổng Lồ đã ngắt nguồn và dừng quay! Lối đi sang Cửa Thoát Map 3 đã mở!");

        if (Map2QuestManager.Instance != null)
        {
            Map2QuestManager.Instance.NotifyFanStopped();
        }
    }

    void Update()
    {
        // 1. Cập nhật chuyển động xoay cánh quạt
        if (isRunning)
        {
            currentSpinSpeed = maxSpinSpeed;
            if (rotorHubTransform != null)
            {
                rotorHubTransform.Rotate(0f, 0f, currentSpinSpeed * Time.deltaTime, Space.Self);
            }

            // Chuyển động các vệt gió thổi ngược về phía -Z
            if (windStreakBars != null)
            {
                for (int i = 0; i < windStreakBars.Length; i++)
                {
                    Transform bar = windStreakBars[i];
                    if (bar == null) continue;
                    Vector3 lp = bar.localPosition;
                    lp.z -= 1.35f * Time.deltaTime;
                    if (lp.z < -0.72f) lp.z = -0.08f;
                    bar.localPosition = lp;
                }
            }
        }
        else
        {
            if (currentSpinSpeed > 0.1f)
            {
                currentSpinSpeed = Mathf.MoveTowards(currentSpinSpeed, 0f, 280f * Time.deltaTime);
                if (rotorHubTransform != null)
                {
                    rotorHubTransform.Rotate(0f, 0f, currentSpinSpeed * Time.deltaTime, Space.Self);
                }
            }
            else if (rotorHubTransform != null)
            {
                // Dừng cánh quạt ở góc chữ X (45 độ) để khoảng trống phía dưới hoàn toàn thông thoáng cho nhân vật đi qua
                Quaternion targetRot = Quaternion.Euler(0f, 0f, 45f);
                rotorHubTransform.localRotation = Quaternion.RotateTowards(rotorHubTransform.localRotation, targetRot, 180f * Time.deltaTime);
            }
        }

        // 2. Xử lý Vùng Gió Đẩy Lùi & Sát Thương Cánh Quạt khi quạt chưa tắt
        if (!IsStopped && !PlayerHealth.IsPlayerDownOrGameOver)
        {
            PlayerController pc = PlayerController.Instance;
            if (pc != null)
            {
                Vector3 pos = pc.transform.position;

                // Nếu người chơi bước vào vùng gió trước quạt (Z từ windZoneStartZ đến fanPlaneZ + 0.08f)
                if (pos.z >= windZoneStartZ && pos.z <= fanPlaneZ + 0.15f)
                {
                    // Lực gió đẩy lùi người chơi về phía -Z (càng gần quạt gió càng mạnh)
                    float t = Mathf.InverseLerp(windZoneStartZ, bladeHazardZ, pos.z);
                    float push = Mathf.Lerp(windPushSpeed * 0.45f, windPushSpeed * 1.15f, t);
                    pos.z -= push * Time.deltaTime;

                    if (Time.time - lastWarningToastTime > 3.8f)
                    {
                        lastWarningToastTime = Time.time;
                        ItemPickup.ShowToast("💨 Gió từ Quạt Thông Gió quá mạnh! Hãy tìm [Hộp Điện] gắn tường bên cạnh (Phím E) để ngắt nguồn quạt!");
                    }

                    // Nếu chạm sát vào mặt phẳng cánh quạt đang quay -> Gây sát thương & đẩy bật lùi ra
                    if (pos.z >= bladeHazardZ)
                    {
                        pos.z = bladeHazardZ - 0.14f;
                        if (Time.time - lastDamageTime >= damageCooldown)
                        {
                            lastDamageTime = Time.time;
                            GameAudioManager.PlayLaserZap();
                            PlayerHealth ph = pc.GetComponent<PlayerHealth>();
                            if (ph != null)
                            {
                                ph.TakeDamage(bladeContactDamage);
                            }
                            ItemPickup.ShowToast($"⚠️ Bị cánh quạt thông gió chém trúng (-{Mathf.CeilToInt(bladeContactDamage)} HP)! Hãy ngắt nguồn ở Hộp Điện trước!");
                        }
                    }

                    pc.transform.position = pos;
                }
            }
        }
    }

    void OnGUI()
    {
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CircuitUI.Instance != null && CircuitUI.Instance.isPuzzleOpen) return;
        if (Event.current.type != EventType.Repaint) return;

        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        float dist = Mathf.Abs(pc.transform.position.z - fanPlaneZ);
        if (dist > 0.45f) return;

        if (cachedCam == null) cachedCam = Camera.main;
        if (cachedCam == null) return;

        Vector3 sp = cachedCam.WorldToScreenPoint(transform.position + new Vector3(0f, ductHeight * 0.82f, 0f));
        if (sp.z <= 0f) return;

        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
        }

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float w = 220f;
        float h = 24f;
        float x = (sp.x / uiScale) - w * 0.5f;
        float y = ((Screen.height - sp.y) / uiScale) - h * 0.5f;

        GUI.color = IsStopped
            ? new Color(0.05f, 0.20f, 0.10f, 0.90f)
            : new Color(0.24f, 0.06f, 0.06f, 0.92f);
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        GUI.color = Color.white;

        labelStyle.normal.textColor = IsStopped
            ? new Color(0.40f, 1.0f, 0.62f, 1f)
            : new Color(1.0f, 0.48f, 0.36f, 1f);

        string txt = IsStopped
            ? "✔ QUẠT ĐÃ DỪNG"
            : "⚠️ QUẠT ĐANG QUAY";
        GUI.Label(new Rect(x, y, w, h), txt, labelStyle);

        GUI.matrix = prev;
    }
}
