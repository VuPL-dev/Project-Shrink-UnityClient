using UnityEngine;

/// <summary>
/// Mảnh Ghi Chú Mật Mã (NoteClueItem - keycard_clue x3) cho Map 3 (ROOM_03_STORAGE_LAB - Bạn 3):
/// - Đặt trên các tầng kệ lưu trữ, thùng hóa chất và bàn máy trong Phòng Kho Hóa Chất (rom3).
/// - Có icon giấy ghi chú phát sáng vàng kim nổi bật dễ nhìn từ xa.
/// - Khi người chơi lại gần bấm [Phím E] hoặc Click chuột:
///   + Mở Popup đọc nội dung Mảnh Ghi Chú và chữ số mật mã tìm được.
///   + Lưu mật mã vào Quest Log của Map3QuestManager (MS_ROOM3_FIND_CLUES: 0/3 -> 3/3).
/// </summary>
public class NoteClueItem : MonoBehaviour
{
    [Header("Thông Tin Mảnh Ghi Chú Mật Mã (Map 3)")]
    public int clueIndex = 1; // 1, 2, hoặc 3
    public string clueTitle = "MẢNH GHI CHÚ MẬT MÃ #1";
    public string locationName = "Kệ Thùng Hóa Chất";
    public string digitMask = "7 4 _ _";
    public string noteContent = "Nhật ký Trưởng Phòng Hóa Chất: Để đề phòng côn trùng đột biến tràn vào Khu Sinh Học (Map 4), tôi đã tách mã khóa 4 số thành 3 mảnh. Hai chữ số đầu tiên là: [ 7 ] [ 4 ].";
    public float interactRange = 0.20f;
    public bool isCollected = false;

    private static readonly System.Collections.Generic.List<NoteClueItem> s_allClues = new System.Collections.Generic.List<NoteClueItem>();
    private static NoteClueItem activeReadingClue = null;

    public static bool IsPopupOpen => activeReadingClue != null;

    public static bool IsPlayerNearAnyClue
    {
        get
        {
            if (PlayerController.Instance == null) return false;
            Vector3 p = PlayerController.Instance.transform.position;
            for (int i = 0; i < s_allClues.Count; i++)
            {
                NoteClueItem c = s_allClues[i];
                if (c == null || c.isCollected || !c.gameObject.activeInHierarchy) continue;
                if (c.IsPlayerWithinInteractRange(p)) return true;
            }
            return false;
        }
    }

    void OnEnable()
    {
        if (!s_allClues.Contains(this)) s_allClues.Add(this);
    }

    void OnDisable()
    {
        s_allClues.Remove(this);
    }

    public bool IsPlayerWithinInteractRange(Vector3 playerPos)
    {
        float dy = Mathf.Abs(playerPos.y - transform.position.y);
        if (dy > 0.085f) return false;
        float dx = playerPos.x - transform.position.x;
        float dz = playerPos.z - transform.position.z;
        return (dx * dx + dz * dz) <= interactRange * interactRange;
    }

    public static NoteClueItem CreateClueInWorld(
        int index,
        Vector3 pos,
        string title,
        string mask,
        string body,
        string location = "")
    {
        string loc = string.IsNullOrEmpty(location) ? $"Kệ #{index}" : location;
        return CreateInMap3(null, index, pos, title, loc, mask, body);
    }

    private Vector3 basePos;
    private Transform floatingVisual;
    private Transform beaconRing;
    private Camera cachedCam;

    private static GUIStyle s_tagStyle;
    private static GUIStyle s_modalTitleStyle;
    private static GUIStyle s_modalCodeStyle;
    private static GUIStyle s_modalBodyStyle;
    private static GUIStyle s_btnStyle;

    public static NoteClueItem CreateInMap3(
        Transform parent,
        int index,
        Vector3 worldPos,
        string title,
        string location,
        string mask,
        string content)
    {
        GameObject go = new GameObject($"Map3_NoteClue_{index}");
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = worldPos;

        NoteClueItem item = go.AddComponent<NoteClueItem>();
        item.clueIndex = index;
        item.clueTitle = title;
        item.locationName = location;
        item.digitMask = mask;
        item.noteContent = content;
        item.basePos = worldPos;
        item.BuildClueVisuals();
        return item;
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

    public void BuildClueVisuals()
    {
        Material paperMat = CreateLitMat(new Color(1.0f, 0.96f, 0.82f), 0.1f, 0.6f, new Color(1.2f, 0.95f, 0.35f));
        Material borderMat = CreateLitMat(new Color(1.0f, 0.78f, 0.18f), 0.5f, 0.8f, new Color(2.4f, 1.65f, 0.25f));
        Material inkMat = CreateLitMat(new Color(0.15f, 0.85f, 1.0f), 0.2f, 0.8f, new Color(0.45f, 1.95f, 2.5f));

        // Vòng sáng định vị dưới sàn kệ
        GameObject ring = MakePart(PrimitiveType.Cylinder, "ClueBeaconRing", transform, new Vector3(0f, 0.004f, 0f), Vector3.zero, new Vector3(0.11f, 0.002f, 0.11f), borderMat);
        beaconRing = ring.transform;

        // Cụm tờ giấy ghi chú mật mã lơ lửng phát sáng
        GameObject floatRoot = new GameObject("FloatingNoteRoot");
        floatRoot.transform.SetParent(transform, false);
        floatRoot.transform.localPosition = new Vector3(0f, 0.048f, 0f);
        floatingVisual = floatRoot.transform;

        // Tấm thẻ / mảnh giấy ghi chú
        MakePart(PrimitiveType.Cube, "NoteSheet", floatingVisual, Vector3.zero, new Vector3(25f, 0f, 0f), new Vector3(0.068f, 0.082f, 0.006f), paperMat);
        MakePart(PrimitiveType.Cube, "NoteGoldFrame", floatingVisual, new Vector3(0f, 0f, 0.001f), new Vector3(25f, 0f, 0f), new Vector3(0.074f, 0.088f, 0.004f), borderMat);

        // Các vạch chữ phát sáng xanh cyan trên mặt giấy
        MakePart(PrimitiveType.Cube, "CodeLine_1", floatingVisual, new Vector3(0f, 0.016f, -0.004f), new Vector3(25f, 0f, 0f), new Vector3(0.048f, 0.008f, 0.003f), inkMat);
        MakePart(PrimitiveType.Cube, "CodeLine_2", floatingVisual, new Vector3(0f, 0.0f, -0.004f), new Vector3(25f, 0f, 0f), new Vector3(0.052f, 0.010f, 0.003f), borderMat);
        MakePart(PrimitiveType.Cube, "CodeLine_3", floatingVisual, new Vector3(0f, -0.016f, -0.004f), new Vector3(25f, 0f, 0f), new Vector3(0.042f, 0.008f, 0.003f), inkMat);

        // Ngọc kim cương phát sáng phía trên mảnh giấy để dễ nhìn từ xa
        MakePart(PrimitiveType.Cube, "NoteBeaconDiamond", floatingVisual, new Vector3(0f, 0.065f, 0f), new Vector3(45f, 45f, 0f), new Vector3(0.020f, 0.020f, 0.020f), borderMat);

        // Đèn chiếu sáng tại vị trí mảnh ghi chú
        GameObject lGo = new GameObject("CluePointLight");
        lGo.transform.SetParent(transform, false);
        lGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        Light pt = lGo.AddComponent<Light>();
        pt.type = LightType.Point;
        pt.color = new Color(1.0f, 0.85f, 0.30f);
        pt.intensity = 1.25f;
        pt.range = 0.65f;
        pt.shadows = LightShadows.None;
        pt.renderMode = LightRenderMode.ForceVertex;
    }

    void Update()
    {
        if (activeReadingClue == this)
        {
            if (InputCompat.GetKeyDown(KeyCode.Escape) || InputCompat.GetKeyDown(KeyCode.Space) || InputCompat.GetKeyDown(KeyCode.Return))
            {
                GameAudioManager.PlayUiClose();
                activeReadingClue = null;
            }
            return;
        }

        if (isCollected) return;

        if (floatingVisual != null)
        {
            floatingVisual.Rotate(0f, 75f * Time.deltaTime, 0f, Space.World);
            float dy = Mathf.Sin(Time.time * 3.2f + clueIndex) * 0.008f;
            floatingVisual.localPosition = new Vector3(0f, 0.048f + dy, 0f);
        }

        if (beaconRing != null)
        {
            float pulse = 0.105f + Mathf.Sin(Time.time * 4f) * 0.012f;
            beaconRing.localScale = new Vector3(pulse, 0.002f, pulse);
        }

        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) return;
        if (activeReadingClue != null) return;

        PlayerController pc = PlayerController.Instance;
        if (pc == null) return;

        if (IsPlayerWithinInteractRange(pc.transform.position) && InputCompat.GetKeyDown(KeyCode.E))
        {
            CollectAndOpenPopup();
        }
    }

    public void CollectAndOpenPopup()
    {
        if (isCollected) return;
        isCollected = true;
        activeReadingClue = this;
        GameAudioManager.PlayCluePickup();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Ẩn mô hình 3D sau khi nhặt
        if (floatingVisual != null) floatingVisual.gameObject.SetActive(false);
        if (beaconRing != null) beaconRing.gameObject.SetActive(false);
        Light l = GetComponentInChildren<Light>();
        if (l != null) l.enabled = false;

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.AddItem(
                "keycard_clue",
                $"Mảnh Mật Mã #{clueIndex} ({digitMask})",
                noteContent,
                1,
                0f,
                "KeyItem"
            );
        }

        if (Map3QuestManager.Instance != null)
        {
            Map3QuestManager.Instance.NotifyClueCollected(clueIndex, digitMask);
        }
    }

    private static void EnsureStyles()
    {
        if (s_tagStyle != null) return;

        s_tagStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        s_tagStyle.normal.textColor = new Color(1f, 0.90f, 0.35f, 1f);

        s_modalTitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 15,
            wordWrap = true
        };
        s_modalTitleStyle.normal.textColor = new Color(1f, 0.88f, 0.32f, 1f);

        s_modalCodeStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 24
        };
        s_modalCodeStyle.normal.textColor = new Color(0.35f, 1f, 0.68f, 1f);

        s_modalBodyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperLeft,
            fontStyle = FontStyle.Bold,
            fontSize = 14,
            wordWrap = true,
            richText = true
        };
        s_modalBodyStyle.normal.textColor = new Color(0.92f, 0.96f, 1f, 1f);

        s_btnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        s_btnStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return;
        if (CodeLockUI.Instance != null && CodeLockUI.Instance.isKeypadOpen) return;

        EnsureStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        // 1. Nếu đang mở Popup đọc mảnh ghi chú này
        if (activeReadingClue == this)
        {
            DrawCluePopupWindow(vW, vH);
            GUI.matrix = prev;
            return;
        }

        if (isCollected)
        {
            GUI.matrix = prev;
            return;
        }

        // 2. Nhãn 3D & nút tương tác chỉ hiện khi nhân vật đã leo lên kệ và lại thật gần mảnh ghi chú
        PlayerController pc = PlayerController.Instance;
        if (pc != null)
        {
            Vector3 pPos = pc.transform.position;
            float dy = Mathf.Abs(pPos.y - transform.position.y);
            float dx = pPos.x - transform.position.x;
            float dz = pPos.z - transform.position.z;
            float horizDist = Mathf.Sqrt(dx * dx + dz * dz);
            if (cachedCam == null) cachedCam = Camera.main;

            if (cachedCam != null && dy <= 0.10f && horizDist <= 0.36f)
            {
                Vector3 sp = cachedCam.WorldToScreenPoint(transform.position + Vector3.up * 0.12f);
                if (sp.z > 0f)
                {
                    float tw = 200f;
                    float th = 22f;
                    float tx = Mathf.Clamp((sp.x / uiScale) - tw * 0.5f, 8f, vW - tw - 8f);
                    float ty = Mathf.Clamp(((Screen.height - sp.y) / uiScale) - th, 32f, vH - 90f);

                    GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.94f);
                    GUI.DrawTexture(new Rect(tx, ty, tw, th), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(tx, ty, tw, th), $"📄 MẢNH MẬT MÃ #{clueIndex} [Phím E]", s_tagStyle);
                }
            }

            if (IsPlayerWithinInteractRange(pPos) && activeReadingClue == null)
            {
                float boxW = 410f;
                float boxH = 66f;
                float boxX = (vW - boxW) * 0.5f;
                float boxY = vH - 125f;

                GUI.color = new Color(0.05f, 0.10f, 0.16f, 0.96f);
                GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.84f, 0.25f, 0.98f);
                GUI.Box(new Rect(boxX, boxY, boxW, boxH), "");
                GUI.color = Color.white;

                GUI.Label(new Rect(boxX + 10f, boxY + 6f, boxW - 20f, 22f), $"📄 {clueTitle} — {locationName}", s_tagStyle);

                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.90f, 0.65f, 0.12f, 1f);
                if (GUI.Button(new Rect(boxX + 45f, boxY + 31f, boxW - 90f, 28f), "🔍 Bấm [Phím E] hoặc Click Để Đọc Mật Mã", s_btnStyle))
                {
                    CollectAndOpenPopup();
                }
                GUI.backgroundColor = prevBg;
            }
        }

        GUI.matrix = prev;
    }

    private void DrawCluePopupWindow(float vW, float vH)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.76f);
        GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);

        float winW = 540f;
        float winH = 292f;
        float winX = (vW - winW) * 0.5f;
        float winY = (vH - winH) * 0.5f;

        GUI.color = new Color(1f, 0.84f, 0.26f, 0.98f);
        GUI.DrawTexture(new Rect(winX - 2f, winY - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);

        GUI.color = new Color(0.06f, 0.10f, 0.15f, 0.98f);
        GUI.DrawTexture(new Rect(winX, winY, winW, winH), Texture2D.whiteTexture);

        // Thanh Header trên cùng
        GUI.color = new Color(0.10f, 0.18f, 0.26f, 0.98f);
        GUI.DrawTexture(new Rect(winX, winY, winW, 42f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(winX + 18f, winY + 8f, winW - 36f, 26f), $"📄 {clueTitle} ({locationName})", s_modalTitleStyle);

        // Khung hiển thị chữ số mật mã cực to rõ
        Rect codeBox = new Rect(winX + 36f, winY + 54f, winW - 72f, 52f);
        GUI.color = new Color(0.08f, 0.22f, 0.17f, 0.98f);
        GUI.DrawTexture(codeBox, Texture2D.whiteTexture);
        GUI.color = new Color(0.28f, 0.95f, 0.58f, 0.96f);
        GUI.Box(codeBox, "");
        GUI.color = Color.white;
        GUI.Label(codeBox, $"🔑 MẢNH MÃ SỐ TÌM ĐƯỢC:   {digitMask}", s_modalCodeStyle);

        // Khung nền nội dung ghi chú dễ đọc
        Rect bodyBg = new Rect(winX + 24f, winY + 116f, winW - 48f, 114f);
        GUI.color = new Color(0.04f, 0.07f, 0.11f, 0.92f);
        GUI.DrawTexture(bodyBg, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(winX + 34f, winY + 124f, winW - 68f, 98f), noteContent, s_modalBodyStyle);

        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f, 1f);
        float btnW = 320f;
        if (GUI.Button(new Rect(winX + (winW - btnW) * 0.5f, winY + winH - 48f, btnW, 36f), "✔ Lưu Vào Nhật Ký & Đóng [Phím E / Space]", s_btnStyle))
        {
            GameAudioManager.PlayUiClose();
            activeReadingClue = null;
        }
        GUI.backgroundColor = prevBg;
    }
}
