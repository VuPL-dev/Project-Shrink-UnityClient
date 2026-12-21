using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using TMPro;

/// <summary>
/// Quản lý toàn diện Giao diện Đăng nhập, Đăng ký và Đăng nhập nhanh qua Gmail OTP.
/// Tích hợp tự động nâng cấp giao diện Dark-Glass Sci-Fi hiện đại cho Canvas scene login.unity
/// mà không làm mất bất kỳ tham chiếu Inspector nào.
/// </summary>
public class LoginUIController : MonoBehaviour
{
    [Header("=== 1. FORM ĐĂNG NHẬP THƯỜNG ===")]
    [SerializeField] private GameObject     panelLogin;
    [SerializeField] private TMP_InputField tmpLoginUsername;
    [SerializeField] private TMP_InputField tmpLoginPassword;
    [SerializeField] private Button         btnLogin;
    [SerializeField] private Button         btnSwitchToRegister;
    [SerializeField] private Button         btnSwitchToOtp;

    [Header("=== 2. FORM ĐĂNG KÝ TÀI KHOẢN ===")]
    [SerializeField] private GameObject     panelRegister;
    [SerializeField] private TMP_InputField tmpRegUsername;
    [SerializeField] private TMP_InputField tmpRegPassword;
    [SerializeField] private TMP_InputField tmpRegEmail;
    [SerializeField] private Button         btnSubmitRegister;
    [SerializeField] private Button         btnBackToLoginFromReg;

    [Header("=== 3. FORM GMAIL OTP ===")]
    [SerializeField] private GameObject     panelOtp;
    [SerializeField] private TMP_InputField tmpOtpEmail;
    [SerializeField] private TMP_InputField tmpOtpCode;
    [SerializeField] private Button         btnSendOtp;
    [SerializeField] private Button         btnVerifyOtp;
    [SerializeField] private Button         btnBackToLoginFromOtp;

    [Header("=== THÔNG BÁO VÀ CHUYỂN SCENE ===")]
    [SerializeField] private TMP_Text       tmpStatusMessage;
    [SerializeField] private GameObject     loadingIndicator;
    [SerializeField] private string         nextSceneName = "SampleScene";

    // Hỗ trợ dự phòng Legacy UI (nếu có dùng)
    [Header("=== DỰ PHÒNG LEGACY (Tùy chọn) ===")]
    [SerializeField] private InputField     legacyUsername;
    [SerializeField] private InputField     legacyPassword;
    [SerializeField] private Text           legacyStatusMessage;

    private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();
    private readonly List<Sprite> runtimeSprites = new List<Sprite>();
    private TMP_FontAsset runtimeUiFont;
    private Image statusBadgeBg;
    private Image glowAuraImage;
    private AsyncOperation preloadOperation;
    private bool isEnteringNextScene = false;

    // Các trường bổ sung tự động khởi tạo ở Runtime cho luồng Đăng ký OTP & Đặt lại mật khẩu chuẩn
    private TMP_InputField tmpRegOtpCode;
    private TMP_InputField tmpRegConfirmPassword;
    private Button btnRegSendOtp;
    private TMP_Text txtRegSendOtpLabel;
    private TMP_InputField tmpOtpNewPassword;
    private TMP_InputField tmpOtpConfirmPassword;
    private TMP_Text txtResetSendOtpLabel;
    private float regOtpCooldownEndTime = -10f;
    private float resetOtpCooldownEndTime = -10f;

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Application.backgroundLoadingPriority = ThreadPriority.Normal;

        EnsureRuntimeOtpAndConfirmFields();
        ApplySciFiVisualPolish();

        // Gán sự kiện Form Đăng nhập
        if (btnLogin != null) btnLogin.onClick.AddListener(OnLoginClicked);
        if (btnSwitchToRegister != null) btnSwitchToRegister.onClick.AddListener(() => SwitchPanel(panelRegister));
        if (btnSwitchToOtp != null) btnSwitchToOtp.onClick.AddListener(() => SwitchPanel(panelOtp));

        // Gán sự kiện Form Đăng ký (Email + OTP + Mật khẩu + Xác nhận mật khẩu)
        if (btnRegSendOtp != null) btnRegSendOtp.onClick.AddListener(OnSendRegisterOtpClicked);
        if (btnSubmitRegister != null) btnSubmitRegister.onClick.AddListener(OnRegisterClicked);
        if (btnBackToLoginFromReg != null) btnBackToLoginFromReg.onClick.AddListener(() => SwitchPanel(panelLogin));

        // Gán sự kiện Form Quên mật khẩu / Đặt lại mật khẩu qua Email OTP
        if (btnSendOtp != null) btnSendOtp.onClick.AddListener(OnSendOtpClicked);
        if (btnVerifyOtp != null) btnVerifyOtp.onClick.AddListener(OnVerifyOtpClicked);
        if (btnBackToLoginFromOtp != null) btnBackToLoginFromOtp.onClick.AddListener(() => SwitchPanel(panelLogin));

        // Mặc định hiện Form Đăng nhập (trừ khi vừa quay về Menu chính sau khi xong game)
        if (ProjectShrink.Ending.RunHistoryUI.IsPostGameMainMenuActive)
        {
            SwitchPanel(null, keepStatus: true);
            SetStatus("Hoàn thành chiến dịch! Chọn Chơi Mới hoặc xem Lịch Sử Lượt Chơi.", StatusTone.Success);
        }
        else
        {
            SwitchPanel(panelLogin);
            SetStatus("Sẵn sàng kết nối máy chủ Project Shrink.", StatusTone.Neutral);
        }
        ShowLoading(false);
        EnsureLoginEventSystem();
    }

    private static TMP_InputField CloneInputField(TMP_InputField source, Transform parent, string newName)
    {
        if (source == null || parent == null) return null;
        Transform existing = parent.Find(newName);
        if (existing != null && existing.GetComponent<TMP_InputField>() != null)
            return existing.GetComponent<TMP_InputField>();

        GameObject go = Instantiate(source.gameObject, parent);
        go.name = newName;
        TMP_InputField cloned = go.GetComponent<TMP_InputField>();
        if (cloned != null)
        {
            cloned.onValueChanged.RemoveAllListeners();
            cloned.onEndEdit.RemoveAllListeners();
            cloned.onSubmit.RemoveAllListeners();
            cloned.text = "";
        }
        return cloned;
    }

    private static Button CloneButton(Button source, Transform parent, string newName)
    {
        if (source == null || parent == null) return null;
        Transform existing = parent.Find(newName);
        if (existing != null && existing.GetComponent<Button>() != null)
        {
            Button eb = existing.GetComponent<Button>();
            eb.onClick.RemoveAllListeners();
            return eb;
        }

        GameObject go = Instantiate(source.gameObject, parent);
        go.name = newName;
        Button cloned = go.GetComponent<Button>();
        if (cloned != null)
        {
            cloned.onClick.RemoveAllListeners();
        }
        return cloned;
    }

    private void EnsureRuntimeOtpAndConfirmFields()
    {
        if (panelRegister != null)
        {
            TMP_InputField regTemplate = tmpRegPassword ?? tmpRegEmail ?? tmpRegUsername;
            Button regBtnTemplate = btnBackToLoginFromReg ?? btnSubmitRegister;
            tmpRegOtpCode = CloneInputField(regTemplate, panelRegister.transform, "Input_RegOtpCode");
            tmpRegConfirmPassword = CloneInputField(regTemplate, panelRegister.transform, "Input_RegConfirmPassword");
            btnRegSendOtp = CloneButton(regBtnTemplate, panelRegister.transform, "Btn_RegSendOtp");
        }

        if (panelOtp != null)
        {
            TMP_InputField otpTemplate = tmpOtpCode ?? tmpOtpEmail ?? tmpLoginPassword;
            tmpOtpNewPassword = CloneInputField(otpTemplate, panelOtp.transform, "Input_OtpNewPassword");
            tmpOtpConfirmPassword = CloneInputField(otpTemplate, panelOtp.transform, "Input_OtpConfirmPassword");
        }
    }

    private static void EnsureLoginEventSystem()
    {
        if (EventSystem.current != null) return;
        EventSystem es = FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject esGo = new GameObject("EventSystem");
            es = esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
        }
        else if (!es.gameObject.activeInHierarchy)
        {
            es.gameObject.SetActive(true);
        }
    }

    private void Update()
    {
        if (glowAuraImage != null)
        {
            float pulse = 0.24f + 0.08f * Mathf.Sin(Time.unscaledTime * 1.8f);
            Color c = glowAuraImage.color;
            c.a = pulse;
            glowAuraImage.color = c;
        }

        UpdateOtpButtonsCooldownUi();

        bool overlayBlocking = ProjectShrink.Ending.RunHistoryUI.IsPostGameMainMenuActive
                               || ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen;
        if (overlayBlocking)
        {
            if (panelLogin != null && panelLogin.activeSelf) panelLogin.SetActive(false);
            if (panelRegister != null && panelRegister.activeSelf) panelRegister.SetActive(false);
            if (panelOtp != null && panelOtp.activeSelf) panelOtp.SetActive(false);
            return;
        }

        if ((panelLogin == null || !panelLogin.activeSelf)
            && (panelRegister == null || !panelRegister.activeSelf)
            && (panelOtp == null || !panelOtp.activeSelf))
        {
            SwitchPanel(panelLogin, keepStatus: true);
        }

        if (InputCompat.GetKeyDown(KeyCode.Return) || InputCompat.GetKeyDown(KeyCode.KeypadEnter))
        {
            if (panelLogin != null && panelLogin.activeInHierarchy) OnLoginClicked();
            else if (panelRegister != null && panelRegister.activeInHierarchy) OnRegisterClicked();
            else if (panelOtp != null && panelOtp.activeInHierarchy) OnVerifyOtpClicked();
        }
        else if (InputCompat.GetKeyDown(KeyCode.Tab))
        {
            FocusNextField();
        }
    }

    private void UpdateOtpButtonsCooldownUi()
    {
        if (btnRegSendOtp != null && txtRegSendOtpLabel != null)
        {
            float rem = regOtpCooldownEndTime - Time.unscaledTime;
            if (rem > 0f)
            {
                txtRegSendOtpLabel.text = $"Gửi lại ({Mathf.CeilToInt(rem)}s)";
                if (btnRegSendOtp.interactable) btnRegSendOtp.interactable = false;
            }
            else if (txtRegSendOtpLabel.text.StartsWith("Gửi lại"))
            {
                txtRegSendOtpLabel.text = "Gửi mã OTP";
                btnRegSendOtp.interactable = true;
            }
        }

        if (btnSendOtp != null && txtResetSendOtpLabel != null)
        {
            float rem = resetOtpCooldownEndTime - Time.unscaledTime;
            if (rem > 0f)
            {
                txtResetSendOtpLabel.text = $"Gửi lại ({Mathf.CeilToInt(rem)}s)";
                if (btnSendOtp.interactable) btnSendOtp.interactable = false;
            }
            else if (txtResetSendOtpLabel.text.StartsWith("Gửi lại"))
            {
                txtResetSendOtpLabel.text = "Gửi mã OTP";
                btnSendOtp.interactable = true;
            }
        }
    }

    private void OnDestroy()
    {
        for (int i = 0; i < runtimeSprites.Count; i++)
        {
            if (runtimeSprites[i] != null) Destroy(runtimeSprites[i]);
        }
        for (int i = 0; i < runtimeTextures.Count; i++)
        {
            if (runtimeTextures[i] != null) Destroy(runtimeTextures[i]);
        }
        if (runtimeUiFont != null) Destroy(runtimeUiFont);
        Application.backgroundLoadingPriority = ThreadPriority.Normal;
    }

    private void FocusNextField()
    {
        Selectable[] order = null;
        if (panelLogin != null && panelLogin.activeInHierarchy)
            order = new Selectable[] { tmpLoginUsername, tmpLoginPassword, btnLogin };
        else if (panelRegister != null && panelRegister.activeInHierarchy)
            order = new Selectable[] { tmpRegUsername, tmpRegEmail, btnRegSendOtp, tmpRegOtpCode, tmpRegPassword, tmpRegConfirmPassword, btnSubmitRegister };
        else if (panelOtp != null && panelOtp.activeInHierarchy)
            order = new Selectable[] { tmpOtpEmail, btnSendOtp, tmpOtpCode, tmpOtpNewPassword, tmpOtpConfirmPassword, btnVerifyOtp };

        if (order == null || EventSystem.current == null) return;
        GameObject current = EventSystem.current.currentSelectedGameObject;
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] != null && order[i].gameObject == current)
            {
                for (int step = 1; step <= order.Length; step++)
                {
                    var next = order[(i + step) % order.Length];
                    if (next != null && next.IsInteractable())
                    {
                        next.Select();
                        return;
                    }
                }
            }
        }
        if (order[0] != null) order[0].Select();
    }

    // -------------------------------------------------------------
    // NÂNG CẤP GIAO DIỆN ĐĂNG NHẬP DARK-GLASS SCI-FI
    // -------------------------------------------------------------
    private void ApplySciFiVisualPolish()
    {
        Canvas canvas = GetComponentInParent<Canvas>() ?? FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        runtimeUiFont = CreateDynamicVietnameseFont();

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        Sprite cardSprite = CreateGlassPanelSprite(
            128, 128, 18,
            new Color(0.045f, 0.075f, 0.130f, 0.88f),
            new Color(0.24f, 0.88f, 1.00f, 0.82f),
            borderThickness: 2,
            topHighlight: true
        );
        Sprite inputSprite = CreateGlassPanelSprite(
            128, 128, 14,
            new Color(0.065f, 0.105f, 0.175f, 0.94f),
            new Color(0.32f, 0.64f, 0.88f, 0.72f),
            borderThickness: 2,
            topHighlight: false
        );
        Sprite primaryBtnSprite = CreateGradientButtonSprite(
            128, 128, 14,
            new Color(0.06f, 0.76f, 0.58f, 1f),
            new Color(0.04f, 0.54f, 0.76f, 1f),
            new Color(0.55f, 1.00f, 0.90f, 0.90f)
        );
        Sprite secondaryBtnSprite = CreateGlassPanelSprite(
            128, 128, 14,
            new Color(0.09f, 0.14f, 0.23f, 0.92f),
            new Color(0.34f, 0.72f, 0.96f, 0.62f),
            borderThickness: 1,
            topHighlight: false
        );
        Sprite statusPillSprite = CreateGlassPanelSprite(
            128, 128, 14,
            new Color(0.045f, 0.075f, 0.125f, 0.88f),
            new Color(0.28f, 0.72f, 0.94f, 0.56f),
            borderThickness: 2,
            topHighlight: false
        );

        // 1. Giữ nguyên ảnh Background gốc của scene login.unity nếu có, phủ nhẹ lớp scrim tối dịu để chữ & card nổi bật
        Transform bgTr = canvas.transform.Find("Background");
        Image bgImg = bgTr != null ? bgTr.GetComponent<Image>() : null;
        if (bgImg == null)
        {
            GameObject bgGo = new GameObject("SciFi_Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvas.transform, false);
            bgGo.transform.SetAsFirstSibling();
            bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = CreateSciFiBackgroundSprite();
            bgImg.type = Image.Type.Simple;
        }
        RectTransform bgRt = bgImg.rectTransform;
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        if (bgImg.sprite == null)
        {
            bgImg.sprite = CreateSciFiBackgroundSprite();
            bgImg.type = Image.Type.Simple;
        }
        bgImg.color = Color.white;
        bgImg.preserveAspect = false;
        bgImg.raycastTarget = false;

        // Phủ lớp vignette tối dịu lên trên nền gốc (vẫn nhìn rõ hình nền cũ, vừa làm nổi bật Card & chữ)
        if (canvas.transform.Find("SciFi_BgVignette") == null)
        {
            GameObject vigGo = new GameObject("SciFi_BgVignette", typeof(RectTransform), typeof(Image));
            vigGo.transform.SetParent(canvas.transform, false);
            vigGo.transform.SetSiblingIndex(bgImg.transform.GetSiblingIndex() + 1);
            RectTransform vigRt = vigGo.GetComponent<RectTransform>();
            vigRt.anchorMin = Vector2.zero;
            vigRt.anchorMax = Vector2.one;
            vigRt.offsetMin = Vector2.zero;
            vigRt.offsetMax = Vector2.zero;
            Image vigImg = vigGo.GetComponent<Image>();
            vigImg.sprite = CreateVignetteOverlaySprite();
            vigImg.color = Color.white;
            vigImg.raycastTarget = false;
        }

        // Quầng sáng trung tâm sau card
        if (canvas.transform.Find("SciFi_CenterAura") == null)
        {
            GameObject auraGo = new GameObject("SciFi_CenterAura", typeof(RectTransform), typeof(Image));
            auraGo.transform.SetParent(canvas.transform, false);
            auraGo.transform.SetSiblingIndex(bgImg.transform.GetSiblingIndex() + 2);
            RectTransform auraRt = auraGo.GetComponent<RectTransform>();
            auraRt.anchorMin = new Vector2(0.5f, 0.5f);
            auraRt.anchorMax = new Vector2(0.5f, 0.5f);
            auraRt.anchoredPosition = new Vector2(0f, -24f);
            auraRt.sizeDelta = new Vector2(820f, 680f);
            glowAuraImage = auraGo.GetComponent<Image>();
            glowAuraImage.sprite = CreateRadialGlowSprite(256, new Color(0.10f, 0.78f, 0.95f, 0.24f));
            glowAuraImage.raycastTarget = false;
        }

        Sprite bannerCardSprite = CreateGlassPanelSprite(
            128, 128, 18,
            new Color(0.035f, 0.060f, 0.108f, 0.96f),
            new Color(0.24f, 0.88f, 1.00f, 0.78f),
            borderThickness: 2,
            topHighlight: true
        );

        // 2. Banner Tiêu Đề Game ở phía trên Card (kèm khung kính tối che chữ nền gốc bên dưới)
        CreateTopBrandingBanner(canvas.transform, bannerCardSprite);

        // 3. Tinh chỉnh 3 Card Panel (Login / Register Email+OTP / Quên mật khẩu OTP) kích thước thoáng, chữ to rõ
        StyleCardPanel(panelLogin, cardSprite, "ĐĂNG NHẬP HỆ THỐNG", "Đăng nhập bằng Tên đăng nhập hoặc Email", 580f, 500f);
        StyleCardPanel(panelRegister, cardSprite, "ĐĂNG KÝ TÀI KHOẢN", "Xác thực Email bằng mã OTP & thiết lập mật khẩu", 580f, 616f);
        StyleCardPanel(panelOtp, cardSprite, "QUÊN MẬT KHẨU (OTP)", "Nhận mã OTP qua Email để đặt lại mật khẩu mới", 580f, 584f);

        // Sắp xếp lại các Input + Button gọn gàng bên trong từng Card
        LayoutLoginPanel(inputSprite, primaryBtnSprite, secondaryBtnSprite);
        LayoutRegisterPanel(inputSprite, primaryBtnSprite, secondaryBtnSprite);
        LayoutOtpPanel(inputSprite, primaryBtnSprite, secondaryBtnSprite);

        // 4. Hộp Trạng Thái & Loading ngay dưới Card
        StyleStatusBanner(canvas.transform, statusPillSprite);
    }

    private void CreateTopBrandingBanner(Transform canvasTransform, Sprite bannerCardSprite)
    {
        if (canvasTransform.Find("SciFi_HeaderBanner") != null) return;

        GameObject banner = new GameObject("SciFi_HeaderBanner", typeof(RectTransform), typeof(Image));
        banner.transform.SetParent(canvasTransform, false);
        RectTransform rt = banner.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 382f);
        rt.sizeDelta = new Vector2(860f, 144f);

        Image bannerImg = banner.GetComponent<Image>();
        bannerImg.sprite = bannerCardSprite;
        bannerImg.type = Image.Type.Sliced;
        bannerImg.color = Color.white;
        bannerImg.raycastTarget = false;

        // Nhãn hệ thống nhỏ phía trên
        GameObject tagGo = new GameObject("TagLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        tagGo.transform.SetParent(banner.transform, false);
        RectTransform tagRt = tagGo.GetComponent<RectTransform>();
        tagRt.anchorMin = new Vector2(0.5f, 1f);
        tagRt.anchorMax = new Vector2(0.5f, 1f);
        tagRt.anchoredPosition = new Vector2(0f, -22f);
        tagRt.sizeDelta = new Vector2(760f, 28f);
        TextMeshProUGUI tagTmp = tagGo.GetComponent<TextMeshProUGUI>();
        if (runtimeUiFont != null) tagTmp.font = runtimeUiFont;
        tagTmp.text = "● BLACK CORE BIO-LAB  •  CỔNG TRUY CẬP BẢO MẬT";
        tagTmp.fontSize = 18f;
        tagTmp.fontStyle = FontStyles.Bold;
        tagTmp.alignment = TextAlignmentOptions.Center;
        tagTmp.color = new Color(0.36f, 0.96f, 0.84f, 1f);
        tagTmp.raycastTarget = false;

        // Tiêu đề chính PROJECT SHRINK
        GameObject titleGo = new GameObject("TitleLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleGo.transform.SetParent(banner.transform, false);
        RectTransform titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0.5f, 0.5f);
        titleRt.anchorMax = new Vector2(0.5f, 0.5f);
        titleRt.anchoredPosition = new Vector2(0f, 0f);
        titleRt.sizeDelta = new Vector2(820f, 66f);
        TextMeshProUGUI titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
        if (runtimeUiFont != null) titleTmp.font = runtimeUiFont;
        titleTmp.text = "PROJECT SHRINK";
        titleTmp.fontSize = 58f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.characterSpacing = 6f;
        titleTmp.alignment = TextAlignmentOptions.Center;
        titleTmp.color = new Color(0.97f, 0.99f, 1f, 1f);
        titleTmp.raycastTarget = false;

        // Phụ đề
        GameObject subGo = new GameObject("SubLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        subGo.transform.SetParent(banner.transform, false);
        RectTransform subRt = subGo.GetComponent<RectTransform>();
        subRt.anchorMin = new Vector2(0.5f, 0f);
        subRt.anchorMax = new Vector2(0.5f, 0f);
        subRt.anchoredPosition = new Vector2(0f, 20f);
        subRt.sizeDelta = new Vector2(820f, 30f);
        TextMeshProUGUI subTmp = subGo.GetComponent<TextMeshProUGUI>();
        if (runtimeUiFont != null) subTmp.font = runtimeUiFont;
        subTmp.text = "ESCAPE FROM BLACK CORE — ĐĂNG NHẬP ĐỂ BẮT ĐẦU HÀNH TRÌNH 7 MAP";
        subTmp.fontSize = 18f;
        subTmp.fontStyle = FontStyles.UpperCase | FontStyles.Bold;
        subTmp.characterSpacing = 2f;
        subTmp.alignment = TextAlignmentOptions.Center;
        subTmp.color = new Color(0.62f, 0.88f, 1f, 0.96f);
        subTmp.raycastTarget = false;
    }

    private void StyleCardPanel(GameObject panel, Sprite cardSprite, string heading, string subtitle, float width, float height)
    {
        if (panel == null) return;

        RectTransform rt = panel.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, -24f);
            rt.sizeDelta = new Vector2(width, height);
        }

        Image img = panel.GetComponent<Image>();
        if (img == null) img = panel.AddComponent<Image>();
        img.sprite = cardSprite;
        img.type = Image.Type.Sliced;
        img.color = Color.white;

        if (panel.transform.Find("CardHeading") == null)
        {
            GameObject hGo = new GameObject("CardHeading", typeof(RectTransform), typeof(TextMeshProUGUI));
            hGo.transform.SetParent(panel.transform, false);
            RectTransform hRt = hGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.5f, 1f);
            hRt.anchorMax = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -40f);
            hRt.sizeDelta = new Vector2(width - 60f, 40f);
            TextMeshProUGUI hTmp = hGo.GetComponent<TextMeshProUGUI>();
            if (runtimeUiFont != null) hTmp.font = runtimeUiFont;
            hTmp.text = heading;
            hTmp.fontSize = 29f;
            hTmp.fontStyle = FontStyles.Bold;
            hTmp.alignment = TextAlignmentOptions.Center;
            hTmp.color = new Color(0.96f, 0.99f, 1f, 1f);
            hTmp.raycastTarget = false;

            GameObject sGo = new GameObject("CardSubHeading", typeof(RectTransform), typeof(TextMeshProUGUI));
            sGo.transform.SetParent(panel.transform, false);
            RectTransform sRt = sGo.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.5f, 1f);
            sRt.anchorMax = new Vector2(0.5f, 1f);
            sRt.anchoredPosition = new Vector2(0f, -74f);
            sRt.sizeDelta = new Vector2(width - 60f, 26f);
            TextMeshProUGUI sTmp = sGo.GetComponent<TextMeshProUGUI>();
            if (runtimeUiFont != null) sTmp.font = runtimeUiFont;
            sTmp.text = subtitle;
            sTmp.fontSize = 18f;
            sTmp.alignment = TextAlignmentOptions.Center;
            sTmp.color = new Color(0.68f, 0.84f, 0.96f, 0.96f);
            sTmp.raycastTarget = false;
        }
    }

    private void LayoutLoginPanel(Sprite inputSprite, Sprite primaryBtnSprite, Sprite secondaryBtnSprite)
    {
        if (panelLogin == null) return;
        StyleInputField(tmpLoginUsername, inputSprite, "Tên đăng nhập hoặc Email...", new Vector2(0f, 92f), 484f, 56f, false);
        StyleInputField(tmpLoginPassword, inputSprite, "Mật khẩu...", new Vector2(0f, 16f), 484f, 56f, true);
        StyleButton(btnLogin, primaryBtnSprite, "ĐĂNG NHẬP VÀO GAME", new Vector2(0f, -68f), 484f, 58f, true);
        StyleButton(btnSwitchToRegister, secondaryBtnSprite, "Đăng ký tài khoản mới", new Vector2(-125f, -150f), 234f, 48f, false);
        StyleButton(btnSwitchToOtp, secondaryBtnSprite, "Quên mật khẩu (OTP)", new Vector2(125f, -150f), 234f, 48f, false);
    }

    private void LayoutRegisterPanel(Sprite inputSprite, Sprite primaryBtnSprite, Sprite secondaryBtnSprite)
    {
        if (panelRegister == null) return;
        StyleInputField(tmpRegUsername, inputSprite, "Tên đăng nhập mới (tối thiểu 3 ký tự)...", new Vector2(0f, 174f), 484f, 50f, false);
        StyleInputField(tmpRegEmail, inputSprite, "Email nhận mã OTP...", new Vector2(-74f, 112f), 336f, 50f, false);
        StyleButton(btnRegSendOtp, secondaryBtnSprite, "Gửi mã OTP", new Vector2(173f, 112f), 138f, 50f, false);
        if (btnRegSendOtp != null) txtRegSendOtpLabel = btnRegSendOtp.GetComponentInChildren<TMP_Text>(true);

        StyleInputField(tmpRegOtpCode, inputSprite, "Nhập mã OTP 6 chữ số từ Email...", new Vector2(0f, 50f), 484f, 50f, false);
        StyleInputField(tmpRegPassword, inputSprite, "Mật khẩu (tối thiểu 6 ký tự)...", new Vector2(0f, -12f), 484f, 50f, true);
        StyleInputField(tmpRegConfirmPassword, inputSprite, "Xác nhận lại mật khẩu...", new Vector2(0f, -74f), 484f, 50f, true);

        StyleButton(btnSubmitRegister, primaryBtnSprite, "XÁC NHẬN OTP & ĐĂNG KÝ", new Vector2(0f, -148f), 484f, 54f, true);
        StyleButton(btnBackToLoginFromReg, secondaryBtnSprite, "← Quay lại Đăng nhập", new Vector2(0f, -216f), 484f, 46f, false);
    }

    private void LayoutOtpPanel(Sprite inputSprite, Sprite primaryBtnSprite, Sprite secondaryBtnSprite)
    {
        if (panelOtp == null) return;
        StyleInputField(tmpOtpEmail, inputSprite, "Email tài khoản đã đăng ký...", new Vector2(-74f, 146f), 336f, 50f, false);
        StyleButton(btnSendOtp, secondaryBtnSprite, "Gửi mã OTP", new Vector2(173f, 146f), 138f, 50f, false);
        if (btnSendOtp != null) txtResetSendOtpLabel = btnSendOtp.GetComponentInChildren<TMP_Text>(true);

        StyleInputField(tmpOtpCode, inputSprite, "Nhập mã OTP 6 chữ số...", new Vector2(0f, 82f), 484f, 50f, false);
        StyleInputField(tmpOtpNewPassword, inputSprite, "Mật khẩu mới (tối thiểu 6 ký tự)...", new Vector2(0f, 18f), 484f, 50f, true);
        StyleInputField(tmpOtpConfirmPassword, inputSprite, "Xác nhận lại mật khẩu mới...", new Vector2(0f, -46f), 484f, 50f, true);

        StyleButton(btnVerifyOtp, primaryBtnSprite, "ĐẶT LẠI MẬT KHẨU", new Vector2(0f, -124f), 484f, 54f, true);
        StyleButton(btnBackToLoginFromOtp, secondaryBtnSprite, "← Quay lại Đăng nhập", new Vector2(0f, -194f), 484f, 46f, false);
    }

    private void StyleInputField(TMP_InputField field, Sprite sprite, string placeholderText, Vector2 anchoredPos, float width, float height, bool isPassword)
    {
        if (field == null) return;

        RectTransform rt = field.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, height);
        }

        Image bg = field.GetComponent<Image>();
        if (bg != null)
        {
            bg.sprite = sprite;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
        }

        field.contentType = isPassword ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        field.ForceLabelUpdate();

        ColorBlock cb = field.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(0.88f, 0.96f, 1f, 1f);
        cb.selectedColor = new Color(0.80f, 0.96f, 1f, 1f);
        field.colors = cb;

        if (field.textComponent != null)
        {
            if (runtimeUiFont != null) field.textComponent.font = runtimeUiFont;
            field.textComponent.color = new Color(0.97f, 0.99f, 1f, 1f);
            field.textComponent.fontSize = 21f;
            field.textComponent.fontStyle = FontStyles.Bold;
            field.textComponent.margin = new Vector4(16f, 0f, 16f, 0f);
        }

        if (field.placeholder is TMP_Text ph)
        {
            if (runtimeUiFont != null) ph.font = runtimeUiFont;
            ph.text = placeholderText;
            ph.color = new Color(0.64f, 0.78f, 0.92f, 0.84f);
            ph.fontSize = 19f;
            ph.fontStyle = FontStyles.Normal;
            ph.margin = new Vector4(16f, 0f, 16f, 0f);
        }
    }

    private void StyleButton(Button btn, Sprite sprite, string labelText, Vector2 anchoredPos, float width, float height, bool isPrimary)
    {
        if (btn == null) return;

        RectTransform rt = btn.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(width, height);
        }

        Image img = btn.GetComponent<Image>();
        if (img != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }

        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = isPrimary ? new Color(1.08f, 1.08f, 1.08f, 1f) : new Color(0.86f, 0.95f, 1f, 1f);
        cb.pressedColor = new Color(0.76f, 0.86f, 0.92f, 1f);
        cb.disabledColor = new Color(0.45f, 0.48f, 0.52f, 0.7f);
        btn.colors = cb;

        TMP_Text tmpLabel = btn.GetComponentInChildren<TMP_Text>(true);
        if (tmpLabel != null)
        {
            if (runtimeUiFont != null) tmpLabel.font = runtimeUiFont;
            tmpLabel.text = labelText;
            tmpLabel.fontSize = isPrimary ? 21f : 17.5f;
            tmpLabel.fontStyle = FontStyles.Bold;
            tmpLabel.color = isPrimary ? Color.white : new Color(0.86f, 0.95f, 1f, 1f);
            tmpLabel.alignment = TextAlignmentOptions.Center;
        }
    }

    private void StyleStatusBanner(Transform canvasTransform, Sprite pillSprite)
    {
        if (tmpStatusMessage == null) return;

        if (canvasTransform.Find("SciFi_StatusPill") == null)
        {
            GameObject pill = new GameObject("SciFi_StatusPill", typeof(RectTransform), typeof(Image));
            pill.transform.SetParent(canvasTransform, false);
            RectTransform pillRt = pill.GetComponent<RectTransform>();
            pillRt.anchorMin = new Vector2(0.5f, 0.5f);
            pillRt.anchorMax = new Vector2(0.5f, 0.5f);
            pillRt.anchoredPosition = new Vector2(0f, -372f);
            pillRt.sizeDelta = new Vector2(720f, 54f);
            statusBadgeBg = pill.GetComponent<Image>();
            statusBadgeBg.sprite = pillSprite;
            statusBadgeBg.type = Image.Type.Sliced;
            statusBadgeBg.raycastTarget = false;

            tmpStatusMessage.transform.SetParent(pill.transform, false);
            RectTransform msgRt = tmpStatusMessage.rectTransform;
            msgRt.localScale = Vector3.one;
            msgRt.anchorMin = Vector2.zero;
            msgRt.anchorMax = Vector2.one;
            msgRt.offsetMin = new Vector2(18f, 4f);
            msgRt.offsetMax = new Vector2(-18f, -4f);
            if (runtimeUiFont != null) tmpStatusMessage.font = runtimeUiFont;
            tmpStatusMessage.alignment = TextAlignmentOptions.Center;
            tmpStatusMessage.fontSize = 18.5f;
            tmpStatusMessage.fontStyle = FontStyles.Bold;
            tmpStatusMessage.textWrappingMode = TextWrappingModes.Normal;
            tmpStatusMessage.raycastTarget = false;
        }
    }

    private static TMP_FontAsset CreateDynamicVietnameseFont()
    {
        try
        {
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset("Segoe UI", "Semibold", 90);
            if (fontAsset == null)
            {
                Font osFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Tahoma" }, 90);
                if (osFont == null) return null;
                fontAsset = TMP_FontAsset.CreateFontAsset(osFont, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
            }
            if (fontAsset != null && fontAsset.material != null)
            {
                fontAsset.material.SetFloat(ShaderUtilities.ID_FaceDilate, 0.05f);
            }
            return fontAsset;
        }
        catch
        {
            return null;
        }
    }

    private Sprite CreateVignetteOverlaySprite()
    {
        int w = 256, h = 144;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[w * h];

        Vector2 center = new Vector2(w * 0.5f, h * 0.5f);
        float maxDist = Mathf.Sqrt(center.x * center.x + center.y * center.y);

        for (int y = 0; y < h; y++)
        {
            int rowOffset = y * w;
            for (int x = 0; x < w; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                float alpha = Mathf.Lerp(0.22f, 0.58f, d * d);
                Color col = new Color(0.02f, 0.04f, 0.08f, alpha);
                if (x % 24 == 0 || y % 24 == 0)
                {
                    col = Color.Lerp(col, new Color(0.18f, 0.72f, 0.92f, 0.14f), 0.18f);
                }
                pixels[rowOffset + x] = col;
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        runtimeTextures.Add(tex);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        runtimeSprites.Add(sp);
        return sp;
    }

    // =========================================================================
    // TẠO PROCEDURAL TEXTURE / SPRITE KHÔNG PHỤ THUỘC ASSET NGOÀI
    // =========================================================================
    private Sprite CreateSciFiBackgroundSprite()
    {
        int w = 512, h = 288;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[w * h];

        Vector2 center = new Vector2(w * 0.5f, h * 0.52f);
        float maxDist = Mathf.Sqrt(center.x * center.x + center.y * center.y);

        Color deep = new Color(0.025f, 0.040f, 0.075f, 1f);
        Color core = new Color(0.065f, 0.165f, 0.245f, 1f);
        Color gridCol = new Color(0.16f, 0.68f, 0.88f, 0.10f);

        for (int y = 0; y < h; y++)
        {
            int rowOffset = y * w;
            for (int x = 0; x < w; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                float t = Mathf.Clamp01(1f - d * 1.15f);
                Color col = Color.Lerp(deep, core, t * t);

                if (x % 32 == 0 || y % 32 == 0)
                {
                    col = Color.Lerp(col, gridCol, gridCol.a * (0.4f + 0.6f * t));
                }
                pixels[rowOffset + x] = col;
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        runtimeTextures.Add(tex);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        runtimeSprites.Add(sp);
        return sp;
    }

    private Sprite CreateRadialGlowSprite(int size, Color peakColor)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[size * size];
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            int rowOffset = y * size;
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Clamp01(Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half);
                float a = Mathf.Pow(1f - d, 2.2f) * peakColor.a;
                pixels[rowOffset + x] = new Color(peakColor.r, peakColor.g, peakColor.b, a);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        runtimeTextures.Add(tex);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        runtimeSprites.Add(sp);
        return sp;
    }

    private Sprite CreateGlassPanelSprite(int w, int h, int radius, Color fillColor, Color borderColor, int borderThickness, bool topHighlight)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[w * h];
        Color32 clear32 = new Color32(0, 0, 0, 0);

        for (int y = 0; y < h; y++)
        {
            int rowOffset = y * w;
            for (int x = 0; x < w; x++)
            {
                float distEdge = DistanceToRoundedRectEdge(x, y, w, h, radius);
                if (distEdge > 0.5f)
                {
                    pixels[rowOffset + x] = clear32;
                }
                else if (distEdge > -borderThickness)
                {
                    float edgeAlpha = Mathf.Clamp01(0.5f - distEdge);
                    Color b = borderColor;
                    b.a *= edgeAlpha;
                    pixels[rowOffset + x] = b;
                }
                else
                {
                    Color c = fillColor;
                    if (topHighlight && y >= h - 4 && y <= h - 2)
                    {
                        c = Color.Lerp(c, new Color(0.55f, 0.96f, 1f, 0.45f), 0.45f);
                    }
                    pixels[rowOffset + x] = c;
                }
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        runtimeTextures.Add(tex);
        Vector4 border = new Vector4(radius + 2, radius + 2, radius + 2, radius + 2);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        runtimeSprites.Add(sp);
        return sp;
    }

    private Sprite CreateGradientButtonSprite(int w, int h, int radius, Color topLeft, Color bottomRight, Color borderColor)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] pixels = new Color32[w * h];
        Color32 clear32 = new Color32(0, 0, 0, 0);
        Color32 border32 = borderColor;

        for (int y = 0; y < h; y++)
        {
            int rowOffset = y * w;
            for (int x = 0; x < w; x++)
            {
                float distEdge = DistanceToRoundedRectEdge(x, y, w, h, radius);
                if (distEdge > 0.5f)
                {
                    pixels[rowOffset + x] = clear32;
                }
                else if (distEdge > -1.8f)
                {
                    pixels[rowOffset + x] = border32;
                }
                else
                {
                    float mix = (x / (float)w) * 0.65f + (1f - y / (float)h) * 0.35f;
                    Color c = Color.Lerp(topLeft, bottomRight, mix);
                    if (y > h * 0.58f) c = Color.Lerp(c, Color.white, 0.08f);
                    pixels[rowOffset + x] = c;
                }
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        runtimeTextures.Add(tex);
        Vector4 border = new Vector4(radius + 2, radius + 2, radius + 2, radius + 2);
        Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        runtimeSprites.Add(sp);
        return sp;
    }

    private static float DistanceToRoundedRectEdge(int x, int y, int w, int h, int r)
    {
        float cx = w * 0.5f;
        float cy = h * 0.5f;
        float bx = cx - r;
        float by = cy - r;
        float px = Mathf.Abs(x - cx) - bx;
        float py = Mathf.Abs(y - cy) - by;
        float qx = Mathf.Max(px, 0f);
        float qy = Mathf.Max(py, 0f);
        return Mathf.Sqrt(qx * qx + qy * qy) + Mathf.Min(Mathf.Max(px, py), 0f) - r;
    }

    // -------------------------------------------------------------
    // 1. XỬ LÝ ĐĂNG NHẬP THƯỜNG (Username + Password)
    // -------------------------------------------------------------
    private void OnLoginClicked()
    {
        if (ProjectShrink.Config.ServerSystemMonitor.IsMaintenanceActive)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus($"🛠️ Server đang tạm dừng bảo trì: {ProjectShrink.Config.ServerSystemMonitor.MaintenanceReason}", StatusTone.Error);
            return;
        }

        string username = GetText(tmpLoginUsername, legacyUsername).Trim();
        string password = GetText(tmpLoginPassword, legacyPassword);

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng nhập đầy đủ Username và Password!", StatusTone.Error);
            return;
        }

        ShowLoading(true);
        SetStatus("Đang xác thực đăng nhập...", StatusTone.Info);

        AuthManager.Instance.Login(username, password,
            onSuccess: (res) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayMissionComplete();
                SetStatus($"Xin chào {res.user.username}! Đang vào game...", StatusTone.Success);
                BeginFastSceneTransition();
            },
            onError: (err) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayPuzzleError();
                SetStatus($"Lỗi: {err}", StatusTone.Error);
            }
        );
    }

    // -------------------------------------------------------------
    // 2. XỬ LÝ GỬI OTP & ĐĂNG KÝ TÀI KHOẢN (Username + Email + OTP + Password + ConfirmPassword)
    // -------------------------------------------------------------
    private void OnSendRegisterOtpClicked()
    {
        if (ProjectShrink.Config.ServerSystemMonitor.IsMaintenanceActive)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus($"🛠️ Server đang tạm dừng bảo trì: {ProjectShrink.Config.ServerSystemMonitor.MaintenanceReason}", StatusTone.Error);
            return;
        }

        string username = tmpRegUsername != null ? tmpRegUsername.text.Trim() : "";
        string email = tmpRegEmail != null ? tmpRegEmail.text.Trim() : "";

        if (string.IsNullOrEmpty(email) || !email.Contains("@"))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng nhập địa chỉ Email hợp lệ để nhận mã OTP!", StatusTone.Error);
            return;
        }

        ShowLoading(true);
        SetStatus("Đang kiểm tra tài khoản & gửi mã OTP về Email...", StatusTone.Info);

        AuthManager.Instance.SendOtp(email, "register", username,
            onSuccess: (res) =>
            {
                ShowLoading(false);
                regOtpCooldownEndTime = Time.unscaledTime + 30f;
                GameAudioManager.PlayMissionComplete();
                if (res.devMode && !string.IsNullOrEmpty(res.otpDev))
                {
                    SetStatus($"[Local Dev] Chưa cấu hình SMTP — Mã OTP xác thực: {res.otpDev}", StatusTone.Success);
                    if (tmpRegOtpCode != null) tmpRegOtpCode.text = res.otpDev;
                }
                else
                {
                    SetStatus($"Đã gửi mã OTP 6 số tới {email}! Vui lòng kiểm tra hộp thư.", StatusTone.Success);
                }
            },
            onError: (err) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayPuzzleError();
                SetStatus(err, StatusTone.Error);
            }
        );
    }

    private void OnRegisterClicked()
    {
        string username        = tmpRegUsername != null ? tmpRegUsername.text.Trim() : "";
        string email           = tmpRegEmail != null ? tmpRegEmail.text.Trim() : "";
        string otp             = tmpRegOtpCode != null ? tmpRegOtpCode.text.Trim() : "";
        string password        = tmpRegPassword != null ? tmpRegPassword.text : "";
        string confirmPassword = tmpRegConfirmPassword != null ? tmpRegConfirmPassword.text : "";

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(confirmPassword))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng nhập đầy đủ Tên đăng nhập, Email, Mật khẩu và Xác nhận mật khẩu!", StatusTone.Error);
            return;
        }
        if (username.Length < 3)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Tên đăng nhập phải có ít nhất 3 ký tự!", StatusTone.Error);
            return;
        }
        if (string.IsNullOrEmpty(otp))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng bấm [Gửi mã OTP] và nhập mã OTP 6 số từ Email!", StatusTone.Error);
            return;
        }
        if (password.Length < 6)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Mật khẩu phải có ít nhất 6 ký tự!", StatusTone.Error);
            return;
        }
        if (password != confirmPassword)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Mật khẩu và Xác nhận mật khẩu không khớp!", StatusTone.Error);
            return;
        }

        ShowLoading(true);
        SetStatus("Đang xác thực OTP và tạo tài khoản...", StatusTone.Info);

        AuthManager.Instance.Register(username, email, otp, password, confirmPassword,
            onSuccess: (res) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayMissionComplete();

                // Xóa thông tin nhạy cảm trên form đăng ký và chuyển về màn Đăng nhập đúng chuẩn
                if (tmpRegOtpCode != null) tmpRegOtpCode.text = "";
                if (tmpRegPassword != null) tmpRegPassword.text = "";
                if (tmpRegConfirmPassword != null) tmpRegConfirmPassword.text = "";
                if (tmpLoginUsername != null) tmpLoginUsername.text = username;
                if (tmpLoginPassword != null) tmpLoginPassword.text = "";

                SwitchPanel(panelLogin, keepStatus: true);
                SetStatus("Đăng ký thành công! Vui lòng nhập mật khẩu để đăng nhập.", StatusTone.Success);
            },
            onError: (err) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayPuzzleError();
                SetStatus($"Đăng ký thất bại: {err}", StatusTone.Error);
            }
        );
    }

    // -------------------------------------------------------------
    // 3. XỬ LÝ QUÊN MẬT KHẨU / ĐẶT LẠI MẬT KHẨU QUA EMAIL OTP (KHÔNG ĐĂNG NHẬP KHÔNG MẬT KHẨU)
    // -------------------------------------------------------------
    private void OnSendOtpClicked()
    {
        if (ProjectShrink.Config.ServerSystemMonitor.IsMaintenanceActive)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus($"🛠️ Server đang tạm dừng bảo trì: {ProjectShrink.Config.ServerSystemMonitor.MaintenanceReason}", StatusTone.Error);
            return;
        }

        string email = tmpOtpEmail != null ? tmpOtpEmail.text.Trim() : "";
        if (string.IsNullOrEmpty(email) || !email.Contains("@"))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng nhập Email tài khoản đã đăng ký để nhận mã OTP!", StatusTone.Error);
            return;
        }

        ShowLoading(true);
        SetStatus("Đang gửi mã OTP khôi phục mật khẩu...", StatusTone.Info);

        AuthManager.Instance.SendOtp(email, "reset", "",
            onSuccess: (res) =>
            {
                ShowLoading(false);
                resetOtpCooldownEndTime = Time.unscaledTime + 30f;
                GameAudioManager.PlayMissionComplete();
                if (res.devMode && !string.IsNullOrEmpty(res.otpDev))
                {
                    SetStatus($"[Local Dev] Chưa cấu hình SMTP — Mã OTP khôi phục: {res.otpDev}", StatusTone.Success);
                    if (tmpOtpCode != null) tmpOtpCode.text = res.otpDev;
                }
                else
                {
                    SetStatus("Đã gửi mã OTP! Vui lòng kiểm tra hộp thư Email của bạn.", StatusTone.Success);
                }
            },
            onError: (err) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayPuzzleError();
                SetStatus($"Lỗi gửi OTP: {err}", StatusTone.Error);
            }
        );
    }

    private void OnVerifyOtpClicked()
    {
        if (ProjectShrink.Config.ServerSystemMonitor.IsMaintenanceActive)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus($"🛠️ Server đang tạm dừng bảo trì: {ProjectShrink.Config.ServerSystemMonitor.MaintenanceReason}", StatusTone.Error);
            return;
        }

        string email           = tmpOtpEmail != null ? tmpOtpEmail.text.Trim() : "";
        string otp             = tmpOtpCode != null ? tmpOtpCode.text.Trim() : "";
        string newPassword     = tmpOtpNewPassword != null ? tmpOtpNewPassword.text : "";
        string confirmPassword = tmpOtpConfirmPassword != null ? tmpOtpConfirmPassword.text : "";

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(otp) || string.IsNullOrEmpty(newPassword) || string.IsNullOrEmpty(confirmPassword))
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Vui lòng nhập đầy đủ Email, Mã OTP, Mật khẩu mới và Xác nhận mật khẩu!", StatusTone.Error);
            return;
        }
        if (newPassword.Length < 6)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Mật khẩu mới phải có ít nhất 6 ký tự!", StatusTone.Error);
            return;
        }
        if (newPassword != confirmPassword)
        {
            GameAudioManager.PlayPuzzleError();
            SetStatus("Mật khẩu mới và Xác nhận mật khẩu không khớp!", StatusTone.Error);
            return;
        }

        ShowLoading(true);
        SetStatus("Đang xác nhận mã OTP & cập nhật mật khẩu...", StatusTone.Info);

        AuthManager.Instance.ResetPasswordWithOtp(email, otp, newPassword, confirmPassword,
            onSuccess: (res) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayMissionComplete();

                if (tmpOtpCode != null) tmpOtpCode.text = "";
                if (tmpOtpNewPassword != null) tmpOtpNewPassword.text = "";
                if (tmpOtpConfirmPassword != null) tmpOtpConfirmPassword.text = "";
                if (tmpLoginUsername != null)
                {
                    tmpLoginUsername.text = (res.user != null && !string.IsNullOrEmpty(res.user.username)) ? res.user.username : email;
                }
                if (tmpLoginPassword != null) tmpLoginPassword.text = "";

                SwitchPanel(panelLogin, keepStatus: true);
                SetStatus("Đặt lại mật khẩu thành công! Vui lòng đăng nhập bằng mật khẩu mới.", StatusTone.Success);
            },
            onError: (err) =>
            {
                ShowLoading(false);
                GameAudioManager.PlayPuzzleError();
                SetStatus($"Lỗi OTP: {err}", StatusTone.Error);
            }
        );
    }

    // -------------------------------------------------------------
    // CÁC HÀM TIỆN ÍCH GIAO DIỆN
    // -------------------------------------------------------------
    private enum StatusTone { Neutral, Info, Success, Error }

    private void SwitchPanel(GameObject targetPanel, bool keepStatus = false)
    {
        if (panelLogin != null) panelLogin.SetActive(panelLogin == targetPanel);
        if (panelRegister != null) panelRegister.SetActive(panelRegister == targetPanel);
        if (panelOtp != null) panelOtp.SetActive(panelOtp == targetPanel);
        if (!keepStatus) SetStatus("", StatusTone.Neutral);
    }

    private string GetText(TMP_InputField tmp, InputField legacy)
    {
        if (tmp != null) return tmp.text;
        if (legacy != null) return legacy.text;
        return "";
    }

    private void SetStatus(string msg, StatusTone tone = StatusTone.Neutral)
    {
        if (tmpStatusMessage != null)
        {
            tmpStatusMessage.text = msg;
            tmpStatusMessage.color = tone switch
            {
                StatusTone.Success => new Color(0.35f, 0.95f, 0.65f, 1f),
                StatusTone.Error   => new Color(1.00f, 0.42f, 0.45f, 1f),
                StatusTone.Info    => new Color(1.00f, 0.85f, 0.35f, 1f),
                _                  => new Color(0.75f, 0.88f, 0.96f, 1f),
            };
        }
        else if (legacyStatusMessage != null)
        {
            legacyStatusMessage.text = msg;
        }
        else
        {
            Debug.Log($"[Status] {msg}");
        }
    }

    private void ShowLoading(bool isLoading)
    {
        if (loadingIndicator != null) loadingIndicator.SetActive(isLoading);
        if (btnLogin != null) btnLogin.interactable = !isLoading;
        if (btnSubmitRegister != null) btnSubmitRegister.interactable = !isLoading;
        if (btnRegSendOtp != null) btnRegSendOtp.interactable = !isLoading && (Time.unscaledTime >= regOtpCooldownEndTime);
        if (btnSendOtp != null) btnSendOtp.interactable = !isLoading && (Time.unscaledTime >= resetOtpCooldownEndTime);
        if (btnVerifyOtp != null) btnVerifyOtp.interactable = !isLoading;
    }

    public void StartCampaignFromMainMenu()
    {
        SwitchPanel(null, keepStatus: true);
        BeginFastSceneTransition();
    }

    public void ShowLoginFormFromMainMenu()
    {
        SwitchPanel(panelLogin);
        SetStatus("Sẵn sàng kết nối máy chủ Project Shrink.", StatusTone.Neutral);
    }

    private void BeginFastSceneTransition()
    {
        if (isEnteringNextScene) return;
        isEnteringNextScene = true;
        StartCoroutine(EnterNextSceneRoutine());
    }

    private IEnumerator EnterNextSceneRoutine()
    {
        if (string.IsNullOrEmpty(nextSceneName)) yield break;

        Application.backgroundLoadingPriority = ThreadPriority.High;

        if (preloadOperation == null)
        {
            preloadOperation = SceneManager.LoadSceneAsync(nextSceneName, LoadSceneMode.Single);
            if (preloadOperation != null)
            {
                preloadOperation.allowSceneActivation = false;
            }
        }

        if (preloadOperation == null)
        {
            SceneManager.LoadScene(nextSceneName);
            yield break;
        }

        yield return new WaitForSecondsRealtime(0.08f);

        while (preloadOperation.progress < 0.89f)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt((preloadOperation.progress / 0.9f) * 100f), 10, 99);
            SetStatus($"Đang nạp màn chơi... {pct}%", StatusTone.Info);
            yield return null;
        }

        SetStatus("Đang kích hoạt phòng thí nghiệm...", StatusTone.Success);
        preloadOperation.allowSceneActivation = true;

        while (!preloadOperation.isDone)
        {
            yield return null;
        }

        Application.backgroundLoadingPriority = ThreadPriority.Normal;
    }
}
