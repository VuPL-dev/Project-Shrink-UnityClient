using UnityEngine;

/// <summary>
/// Hệ thống Nhặt Vật Phẩm trên bản đồ (Hỗ trợ Ống Máu, Nguyên Liệu Chế Tạo, Lọ Hợp Chất, Lõi Kích Hoạt - 0 GC Allocation):
/// - Tự động nhận diện vật phẩm gần người chơi nhất khi lại gần.
/// - Hiển thị bảng tùy chọn trực quan [✔ NHẶT (Phím E)] hoặc [✖ BỎ QUA (Phím Q)] kèm Icon 2D sắc nét.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ItemPickup : MonoBehaviour
{
    public enum ItemType
    {
        Health,
        Ammo,
        Key,
        SpiderSilk,
        PoisonThorn,
        LongBone,
        SerumVial,
        CatalystCore
    }

    [Header("1. Loại Vật Phẩm & Chỉ Số")]
    public ItemType itemType = ItemType.Health;
    public string customItemId = "";
    public string customItemName = "";
    public string customCategory = "";
    public float healAmount = 30f;
    public int coinRewardAmount = 0;

    [Header("2. Tùy Chọn Tương Tác Nhặt Đồ")]
    public bool requireConfirmation = true;
    public float pickupRange = 0.28f;
    public float verticalPickupRange = 0.35f;

    [Header("3. Hiệu Ứng Trôi & Xoay (Floating / Bobbing)")]
    public bool enableFloating = true;
    public float floatAmplitude = 0.006f;
    public float floatSpeed = 3f;
    public float rotationSpeed = 75f;
    public bool preserveCustomScale = false;
    public Vector3 targetItemScale = new Vector3(0.035f, 0.035f, 0.035f);

    public static ItemPickup ActivePromptItem { get; private set; }
    public static Rect CurrentPromptRect { get; private set; }
    public static event System.Action<ItemPickup> OnItemPickedUp;
    public static System.Func<ItemPickup, bool> IsAlreadyPickedUpCheck;

    public Vector3 PersistencePosition => (basePosition != Vector3.zero || transform.position.y < -5000f) ? basePosition : transform.position;

    private static string lastPickupToastMessage = "";
    private static float lastPickupToastTime = -10f;
    private static int lastToastRenderedFrame = -1;

    private Vector3 basePosition;
    private bool isPickedUp = false;
    private bool declinedDuringCurrentApproach = false;
    private float declinedTimestamp = -10f;
    private Transform playerTransform;
    private Camera cachedMainCamera;

    private static GUIStyle s_titleStyle;
    private static GUIStyle s_subStyle;
    private static GUIStyle s_btnStyle;
    private static GUIStyle s_toastStyle;

    private static void EnsureStylesInitialized()
    {
        if (s_titleStyle != null) return;

        s_titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        s_titleStyle.normal.textColor = new Color(0.35f, 1f, 0.68f, 1f);

        s_subStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontStyle = FontStyle.Normal,
            fontSize = 12
        };
        s_subStyle.normal.textColor = new Color(0.88f, 0.92f, 0.96f, 1f);

        s_btnStyle = new GUIStyle(GUI.skin.button)
        {
            fontStyle = FontStyle.Bold,
            fontSize = 12,
            alignment = TextAnchor.MiddleCenter
        };
        s_btnStyle.normal.textColor = Color.white;
        s_btnStyle.hover.textColor = Color.yellow;

        s_toastStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        s_toastStyle.normal.textColor = new Color(0.42f, 1f, 0.68f, 1f);
    }

    void Start()
    {
        if (!preserveCustomScale && itemType == ItemType.Health)
        {
            transform.localScale = new Vector3(0.035f, 0.035f, 0.035f);
        }
        if (pickupRange < 0.18f)
        {
            pickupRange = 0.24f;
        }
        if (floatAmplitude <= 0f) floatAmplitude = 0.006f;
        basePosition = transform.position;
        if (IsAlreadyPickedUpCheck != null && IsAlreadyPickedUpCheck(this))
        {
            Destroy(gameObject);
            return;
        }
        cachedMainCamera = Camera.main;

        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }

        ProjectShrink.Rendering.AssetMaterialColorGuard.EnsureItemColored(this);
        FindPlayerTransform();
    }

    public void RefreshBasePosition(Vector3 newPos)
    {
        basePosition = newPos;
        transform.position = newPos;
        if (IsAlreadyPickedUpCheck != null && IsAlreadyPickedUpCheck(this))
        {
            Destroy(gameObject);
        }
    }

    void FindPlayerTransform()
    {
        if (PlayerController.Instance != null)
        {
            playerTransform = PlayerController.Instance.transform;
            return;
        }

        if (playerTransform != null) return;

        PlayerController pc = FindAnyObjectByType<PlayerController>();
        if (pc != null)
        {
            playerTransform = pc.transform;
            return;
        }

        PlayerHealth ph = FindAnyObjectByType<PlayerHealth>();
        if (ph != null)
        {
            playerTransform = ph.transform;
            return;
        }
    }

    void Update()
    {
        if (PlayerController.IsInputLockedByUI) return;

        if (isPickedUp || Map1QuestManager.ActiveTutorialStepLock >= 0)
        {
            if (ActivePromptItem == this)
            {
                ActivePromptItem = null;
            }
            return;
        }

        if (ActivePromptItem != null && (ActivePromptItem.isPickedUp || !ActivePromptItem.isActiveAndEnabled || !ActivePromptItem.gameObject.activeInHierarchy))
        {
            ActivePromptItem = null;
        }

        if (enableFloating)
        {
            transform.Rotate(0f, rotationSpeed * Time.deltaTime, 0f, Space.World);
            float newY = basePosition.y + Mathf.Sin(Time.time * floatSpeed) * floatAmplitude;
            transform.position = new Vector3(transform.position.x, newY, transform.position.z);
        }

        if (playerTransform == null)
        {
            FindPlayerTransform();
            if (playerTransform == null) return;
        }

        float dx = transform.position.x - playerTransform.position.x;
        float dz = transform.position.z - playerTransform.position.z;
        float dy = Mathf.Abs(transform.position.y - playerTransform.position.y);
        float horizontalDistSq = dx * dx + dz * dz;
        float rangeSq = pickupRange * pickupRange;

        if (declinedDuringCurrentApproach && (Time.time - declinedTimestamp > 2.5f || horizontalDistSq > rangeSq * 1.05f))
        {
            declinedDuringCurrentApproach = false;
        }

        if (horizontalDistSq <= rangeSq && (verticalPickupRange <= 0f || dy <= verticalPickupRange))
        {
            if (!requireConfirmation)
            {
                ConfirmPickup();
                return;
            }

            bool canTakePrompt = (ActivePromptItem == null || ActivePromptItem == this || ActivePromptItem.isPickedUp);
            if (!canTakePrompt && ActivePromptItem != null)
            {
                float otherDx = ActivePromptItem.transform.position.x - playerTransform.position.x;
                float otherDz = ActivePromptItem.transform.position.z - playerTransform.position.z;
                float otherDistSq = otherDx * otherDx + otherDz * otherDz;
                float otherRangeSq = ActivePromptItem.pickupRange * ActivePromptItem.pickupRange;
                if (otherDistSq > otherRangeSq || horizontalDistSq + 0.0002f < otherDistSq)
                {
                    canTakePrompt = true;
                }
            }

            if (canTakePrompt)
            {
                if (!declinedDuringCurrentApproach)
                {
                    ActivePromptItem = this;
                }

                if (InputCompat.GetKeyDown(KeyCode.E))
                {
                    declinedDuringCurrentApproach = false;
                    ConfirmPickup();
                }
                else if (!declinedDuringCurrentApproach && (InputCompat.GetKeyDown(KeyCode.Q) || InputCompat.GetKeyDown(KeyCode.N)))
                {
                    DeclinePickup();
                }
            }
        }
        else
        {
            declinedDuringCurrentApproach = false;
            if (ActivePromptItem == this)
            {
                ActivePromptItem = null;
            }
        }
    }

    public string GetItemId()
    {
        if (!string.IsNullOrEmpty(customItemId)) return customItemId;
        switch (itemType)
        {
            case ItemType.SpiderSilk: return "spider_silk";
            case ItemType.PoisonThorn: return "poison_thorn";
            case ItemType.LongBone: return "long_bone";
            case ItemType.SerumVial: return "serum_vial";
            case ItemType.CatalystCore: return "catalyst_core";
            default: return "health_syringe";
        }
    }

    public string GetDisplayTitle()
    {
        if (!string.IsNullOrEmpty(customItemName))
        {
            string catLabel = !string.IsNullOrEmpty(customCategory) ? customCategory : "Quest";
            return $"{customItemName.ToUpper()} ({catLabel})";
        }
        if (!string.IsNullOrEmpty(customItemId))
        {
            string n, d, t; float h;
            InventoryManager.GetItemDefinition(customItemId, out n, out d, out h, out t);
            return $"{n.ToUpper()} ({t})";
        }
        return GetDisplayTitleLegacy();
    }

    private string GetDisplayTitleLegacy()
    {
        switch (itemType)
        {
            case ItemType.SpiderSilk: return "MẠNG NHỆN (Nguyên Liệu Chế Tạo)";
            case ItemType.PoisonThorn: return "GAI ĐỘC (Nguyên Liệu Chế Tạo)";
            case ItemType.LongBone: return "XƯƠNG DÀI (Nguyên Liệu Chế Tạo)";
            case ItemType.SerumVial: return "LỌ HỢP CHẤT (Vật Phẩm Nhiệm Vụ)";
            case ItemType.CatalystCore: return "LÕI KÍCH HOẠT (Catalyst Core)";
            default: return "ỐNG TIÊM SINH LỰC (+30 HP)";
        }
    }

    public string GetItemShortName()
    {
        if (!string.IsNullOrEmpty(customItemName)) return customItemName;
        if (!string.IsNullOrEmpty(customItemId))
        {
            string n, d, t; float h;
            InventoryManager.GetItemDefinition(customItemId, out n, out d, out h, out t);
            return n;
        }
        return GetItemShortNameLegacy();
    }

    private string GetItemShortNameLegacy()
    {
        switch (itemType)
        {
            case ItemType.SpiderSilk: return "Mạng Nhện";
            case ItemType.PoisonThorn: return "Gai Độc";
            case ItemType.LongBone: return "Xương Dài";
            case ItemType.SerumVial: return "Lọ Hợp Chất";
            case ItemType.CatalystCore: return "Lõi Kích Hoạt";
            default: return "Ống Tiêm Sinh Lực";
        }
    }

    public string GetItemDescription()
    {
        if (!string.IsNullOrEmpty(customItemId))
        {
            string n, d, t; float h;
            InventoryManager.GetItemDefinition(customItemId, out n, out d, out h, out t);
            return d;
        }
        return GetItemDescriptionLegacy();
    }

    private string GetItemDescriptionLegacy()
    {
        switch (itemType)
        {
            case ItemType.SpiderSilk:
                return "Tơ nhện siêu bền kết tinh từ Bọ Cánh Cứng Độc. Dùng làm dây buộc đầu giáo trên bàn Chế Tạo (Phím C).";
            case ItemType.PoisonThorn:
                return "Chiếc gai nhọn chứa nọc độc thần kinh cực mạnh. Nguyên liệu làm mũi Giáo Gai Độc (Phím C).";
            case ItemType.LongBone:
                return "Khúc xương cứng cáp rơi ra từ Kiến Khổng Lồ. Dùng làm cán cầm chắc chắn cho Giáo Gai Độc (Phím C).";
            case ItemType.SerumVial:
                return "Lọ hợp chất huyết thanh cô đặc dùng cho Máy Ly Tâm Pha Chế.";
            case ItemType.CatalystCore:
                return "Lõi Kích Hoạt năng lượng dùng để khởi động Máy Phục Hồi Kích Thước tại Phòng Lõi Trung Tâm (Map 7).";
            default:
                return "Ống tiêm chứa dung dịch nano sinh học, hồi phục 30 HP tức thì cho cơ thể thu nhỏ.";
        }
    }

    public void ConfirmPickup()
    {
        if (isPickedUp) return;

        PlayerHealth playerHealth = playerTransform != null ? playerTransform.GetComponent<PlayerHealth>() : FindAnyObjectByType<PlayerHealth>();

        string id = GetItemId();
        if (id == "gold_coin" || coinRewardAmount > 0)
        {
            int baseReward = coinRewardAmount > 0 ? coinRewardAmount : 15;
            int reward = Mathf.Max(1, Mathf.RoundToInt(baseReward * ProjectShrink.Config.ServerSystemMonitor.CoinMultiplier));
            string activeMap = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            HideAndScheduleDestroy();
            PlayerHealth.AddCoins(reward, showToast: true, recordRewardHistory: true, rewardSource: $"Nhặt Đồng Xu trên bản đồ ({activeMap})", sourceCategory: "WORLD_PICKUP");
            return;
        }

        string itemName = GetItemShortName();
        string desc = GetItemDescription();
        string category = !string.IsNullOrEmpty(customCategory)
            ? customCategory
            : ((itemType == ItemType.Health) ? "Consumable" : "Material");
        float heal = (itemType == ItemType.Health) ? healAmount : 0f;

        if (!string.IsNullOrEmpty(customItemId))
        {
            string defName, defDesc, defType;
            float defHeal;
            InventoryManager.GetItemDefinition(customItemId, out defName, out defDesc, out defHeal, out defType);
            if (defHeal > 0f)
            {
                heal = defHeal;
                category = "Consumable";
            }
            else if (string.IsNullOrEmpty(customCategory) && !string.IsNullOrEmpty(defType))
            {
                category = defType;
            }
        }

        if (InventoryManager.Instance != null)
        {
            bool added = InventoryManager.Instance.AddItem(id, itemName, desc, 1, heal, category);
            if (added)
            {
                HideAndScheduleDestroy();
                if (itemType == ItemType.Health || heal > 0f)
                {
                    ShowToast("🎒 Đã nhặt [Ống Tiêm Sinh Lực] vào Túi đồ! (Bấm B để mở Túi, H để dùng nhanh)");
                }
                else
                {
                    ShowToast($"🎒 Đã nhặt [{itemName}] vào Túi đồ!");
                }
                return;
            }
            else if (itemType != ItemType.Health && heal <= 0f)
            {
                GameAudioManager.PlayPuzzleError();
                ShowToast("⚠️ Túi đồ đã đầy! Hãy bấm [Phím B] mở Túi hoặc [Phím C] Chế Tạo để dọn chỗ.");
                return;
            }
        }

        if ((itemType == ItemType.Health || heal > 0f) && playerHealth != null)
        {
            HideAndScheduleDestroy();
            playerHealth.Heal(heal > 0f ? heal : healAmount);
            ShowToast($"💊 Đã sử dụng ngay Ống Tiêm Sinh Lực! (+{Mathf.CeilToInt(heal > 0f ? heal : healAmount)} HP)");
        }
        else
        {
            HideAndScheduleDestroy();
            ShowToast($"🎒 Đã nhặt [{itemName}]!");
        }
    }

    private void HideAndScheduleDestroy()
    {
        if (!isPickedUp)
        {
            if (string.Equals(GetItemId(), ItemModelFactory.IdResearchUsb, System.StringComparison.OrdinalIgnoreCase))
                GameAudioManager.PlayResearchUsbPickup();
            else
                GameAudioManager.PlayItemPickup();
            OnItemPickedUp?.Invoke(this);
        }
        isPickedUp = true;
        enableFloating = false;
        if (ActivePromptItem == this)
        {
            ActivePromptItem = null;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].enabled = false;
            }
        }

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null)
            {
                child.gameObject.SetActive(false);
            }
        }

        Collider[] cols = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null)
            {
                cols[i].enabled = false;
            }
        }

        transform.localScale = Vector3.zero;
        transform.position = new Vector3(0f, -10000f, 0f);

        Destroy(gameObject, 2.8f);
    }

    public void DeclinePickup()
    {
        GameAudioManager.PlayUiClose();
        declinedDuringCurrentApproach = true;
        declinedTimestamp = Time.time;
        if (ActivePromptItem == this)
        {
            ActivePromptItem = null;
        }
        ShowToast($"Đã tạm ẩn gợi ý {GetItemShortName()}. (Bấm Phím E bất kỳ lúc nào để nhặt)");
    }

    public static void ShowToast(string msg)
    {
        lastPickupToastMessage = msg;
        lastPickupToastTime = Time.time;
    }

    public static void RenderGlobalToastIfNeeded()
    {
        if (Event.current == null || Event.current.type != EventType.Repaint) return;
        if (PlayerController.IsInputLockedByUI) return;
        bool showToast = (Time.time - lastPickupToastTime) < 3.0f && !string.IsNullOrEmpty(lastPickupToastMessage);
        if (!showToast || lastToastRenderedFrame == Time.frameCount) return;

        EnsureStylesInitialized();
        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float virtualW, out _);
        lastToastRenderedFrame = Time.frameCount;
        DrawPickupToastStatic(virtualW);
        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    void OnDisable()
    {
        if (ActivePromptItem == this)
        {
            ActivePromptItem = null;
        }
    }

    void OnDestroy()
    {
        if (ActivePromptItem == this)
        {
            ActivePromptItem = null;
        }
    }

    void OnGUI()
    {
        if (PlayerController.IsInputLockedByUI) return;

        bool showToast = (Time.time - lastPickupToastTime) < 3.0f && !string.IsNullOrEmpty(lastPickupToastMessage);
        bool showPrompt = (ActivePromptItem == this && !isPickedUp);

        if (!showToast && !showPrompt) return;

        EnsureStylesInitialized();

        float uiScale = ProjectShrink.UI.GameHudTheme.GetUiScale();
        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float virtualW, out float virtualH);

        bool inventoryWindowOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
        if (showToast && !inventoryWindowOpen && Event.current.type == EventType.Repaint && lastToastRenderedFrame != Time.frameCount)
        {
            lastToastRenderedFrame = Time.frameCount;
            DrawPickupToast(virtualW);
        }

        if (!showPrompt)
        {
            ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
            return;
        }

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        float boxW = 260f;
        float boxH = 84f;
        float boxX = (virtualW - boxW) * 0.5f;
        float boxY = virtualH * 0.56f;

        if (cachedMainCamera != null)
        {
            Vector3 screenPos = cachedMainCamera.WorldToScreenPoint(transform.position + Vector3.up * 0.06f);
            if (screenPos.z > 0f)
            {
                boxX = Mathf.Clamp((screenPos.x / uiScale) - boxW * 0.5f, 12f, virtualW - boxW - 12f);
                boxY = Mathf.Clamp(((Screen.height - screenPos.y) / uiScale) - boxH - 10f, 40f, virtualH - boxH - 16f);
            }
        }

        CurrentPromptRect = new Rect(boxX * uiScale, boxY * uiScale, boxW * uiScale, boxH * uiScale);
        Rect virtualPromptRect = new Rect(boxX, boxY, boxW, boxH);

        Color borderCol = itemType == ItemType.Health
            ? new Color(0.18f, 0.92f, 0.58f, 0.92f)
            : new Color(0.95f, 0.78f, 0.25f, 0.92f);

        GUI.color = borderCol;
        GUI.DrawTexture(new Rect(boxX - 1.5f, boxY - 1.5f, boxW + 3f, boxH + 3f), Texture2D.whiteTexture);

        GUI.color = new Color(0.06f, 0.09f, 0.13f, 0.94f);
        GUI.DrawTexture(virtualPromptRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        Texture2D iconTex = InventoryManager.GetItemIconTexture(GetItemId());
        if (iconTex != null)
        {
            GUI.DrawTexture(new Rect(boxX + 10f, boxY + 8f, 36f, 36f), iconTex, ScaleMode.ScaleToFit, true);
        }

        s_titleStyle.normal.textColor = itemType == ItemType.Health
            ? new Color(0.35f, 1f, 0.68f, 1f)
            : new Color(1f, 0.88f, 0.35f, 1f);

        GUI.Label(new Rect(boxX + 52f, boxY + 8f, boxW - 60f, 20f), GetDisplayTitle(), s_titleStyle);
        GUI.Label(new Rect(boxX + 52f, boxY + 26f, boxW - 60f, 18f), "Nhặt vào Túi Đồ?", s_subStyle);

        float btnW = 114f;
        float btnH = 26f;
        float btnY = boxY + 50f;
        Rect yesRect = new Rect(boxX + 10f, btnY, btnW, btnH);
        Rect noRect = new Rect(boxX + boxW - btnW - 10f, btnY, btnW, btnH);

        Color prevBg = GUI.backgroundColor;

        GUI.backgroundColor = new Color(0.14f, 0.82f, 0.40f, 1f);
        if (GUI.Button(yesRect, "✔ NHẶT [Phím E]", s_btnStyle))
        {
            ConfirmPickup();
        }

        GUI.backgroundColor = new Color(0.80f, 0.24f, 0.24f, 1f);
        if (GUI.Button(noRect, "✖ KHÔNG [Phím Q]", s_btnStyle))
        {
            DeclinePickup();
        }

        GUI.backgroundColor = prevBg;
        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    void DrawPickupToast(float virtualW)
    {
        DrawPickupToastStatic(virtualW);
    }

    private static void DrawPickupToastStatic(float virtualW)
    {
        // Giữ bảng thông báo nằm gọn trong khoảng trống an toàn giữa Thanh HP/Độc (trái) và Bảng Nhiệm Vụ (phải)
        float leftSafe = 314f;
        float rightSafe = virtualW - 348f;
        float availW = rightSafe - leftSafe;
        float w = Mathf.Clamp(availW - 8f, 200f, 310f);
        float h = 40f;
        float x = (availW >= 200f) ? (leftSafe + (availW - w) * 0.5f) : (virtualW - w) * 0.5f;
        float y = 10f;

        s_toastStyle.wordWrap = true;
        s_toastStyle.fontSize = 12;

        ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, y, w, h), ProjectShrink.UI.GameHudTheme.AccentEmerald, 0.92f);
        GUI.Label(new Rect(x + 8f, y + 1f, w - 16f, h - 2f), lastPickupToastMessage, s_toastStyle);
    }

    public static GameObject CreateWorldDropById(string itemId, Vector3 worldPos)
    {
        float wScale = PlayerController.Instance != null
            ? Mathf.Max(1f, PlayerController.Instance.worldScaleMultiplier * 0.8f)
            : 1f;

        GameObject root = new GameObject($"Dropped_{itemId}");
        root.transform.position = worldPos;
        root.transform.localScale = Vector3.one;

        GameObject visual = ItemModelFactory.Build(itemId);
        if (visual != null)
        {
            Vector3 restEuler;
            float worldSize;
            ItemModelFactory.GetWorldPose(itemId, out restEuler, out worldSize);
            worldSize *= wScale;

            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localRotation = Quaternion.Euler(restEuler);
            visual.transform.localScale = Vector3.one * worldSize;
            visual.transform.localPosition = new Vector3(0f, worldSize * 0.12f, 0f);
        }

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.08f * wScale;

        ItemPickup pickup = root.AddComponent<ItemPickup>();
        pickup.customItemId = itemId;
        pickup.preserveCustomScale = true;
        pickup.targetItemScale = Vector3.one;
        pickup.pickupRange = 0.28f * wScale;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.006f * wScale;
        pickup.rotationSpeed = 70f;
        pickup.requireConfirmation = true;
        if (Time.timeSinceLevelLoad > 0.5f) GameAudioManager.PlayLootDrop();
        return root;
    }

    public static GameObject CreateCoinDrop(int coinAmount, Vector3 worldPos)
    {
        float wScale = PlayerController.Instance != null
            ? Mathf.Max(1f, PlayerController.Instance.worldScaleMultiplier * 0.8f)
            : 1f;

        GameObject root = new GameObject($"Dropped_GoldCoin_{coinAmount}");
        root.transform.position = worldPos;
        root.transform.localScale = Vector3.one;

        GameObject visual = ItemModelFactory.Build(ItemModelFactory.IdGoldCoin);
        if (visual != null)
        {
            Vector3 restEuler;
            float worldSize;
            ItemModelFactory.GetWorldPose(ItemModelFactory.IdGoldCoin, out restEuler, out worldSize);
            worldSize *= wScale;

            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localRotation = Quaternion.Euler(restEuler);
            visual.transform.localScale = Vector3.one * worldSize;
            visual.transform.localPosition = new Vector3(0f, worldSize * 0.25f, 0f);
        }

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.09f * wScale;

        ItemPickup pickup = root.AddComponent<ItemPickup>();
        pickup.customItemId = ItemModelFactory.IdGoldCoin;
        pickup.customItemName = $"Đồng Xu Nano (+{Mathf.Max(1, coinAmount)} Xu)";
        pickup.customCategory = "Currency";
        pickup.coinRewardAmount = Mathf.Max(1, coinAmount);
        pickup.preserveCustomScale = true;
        pickup.targetItemScale = Vector3.one;
        pickup.pickupRange = 0.28f * wScale;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.008f * wScale;
        pickup.rotationSpeed = 135f;
        pickup.requireConfirmation = false; // Tự động hút/nhặt Xu khi đi ngang qua!
        return root;
    }

    public static GameObject CreateWorldDropItem(ItemType type, Vector3 worldPos)
    {
        float wScale = PlayerController.Instance != null
            ? Mathf.Max(1f, PlayerController.Instance.worldScaleMultiplier * 0.8f)
            : 1f;

        string modelId = ItemModelFactory.IdSpiderSilk;
        if (type == ItemType.PoisonThorn) modelId = ItemModelFactory.IdPoisonThorn;
        else if (type == ItemType.LongBone) modelId = ItemModelFactory.IdLongBone;

        GameObject root = new GameObject($"Dropped_{type}");
        root.transform.position = worldPos;
        root.transform.localScale = Vector3.one;

        GameObject visual = ItemModelFactory.Build(modelId);
        if (visual != null)
        {
            Vector3 restEuler;
            float worldSize;
            ItemModelFactory.GetWorldPose(modelId, out restEuler, out worldSize);
            worldSize *= wScale;

            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localRotation = Quaternion.Euler(restEuler);
            visual.transform.localScale = Vector3.one * worldSize;
            visual.transform.localPosition = new Vector3(0f, worldSize * 0.12f, 0f);
        }

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.08f * wScale;

        ItemPickup pickup = root.AddComponent<ItemPickup>();
        pickup.itemType = type;
        pickup.preserveCustomScale = true;
        pickup.targetItemScale = Vector3.one;
        pickup.pickupRange = 0.28f * wScale;
        pickup.enableFloating = true;
        pickup.floatAmplitude = 0.006f * wScale;
        pickup.rotationSpeed = 70f;
        pickup.requireConfirmation = true;
        if (Time.timeSinceLevelLoad > 0.5f) GameAudioManager.PlayLootDrop();

        return root;
    }
}
