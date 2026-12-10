using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Bộ điều khiển giao diện UGUI Canvas cho Cửa Hàng (Mua Hàng / Bán Đồ / Nạp Xu + Popup Thanh Toán QR).
    /// - Đồng bộ sự kiện Mở / Đóng / Mua / Bán / Thay đổi Xu với ShopManager & PlayerHealth.
    /// - Hỗ trợ hiệu ứng mượt mà (ShopUiMotion), đổi màu theo danh mục, Toast phản hồi và Override Font 1 chạm.
    /// </summary>
    public class ShopCanvasUI : MonoBehaviour
    {
        public static ShopCanvasUI Instance { get; private set; }
        public static bool HasActiveCanvasUI => Instance != null && Instance.isActiveAndEnabled;

        private enum TabMode { Buy, Sell, TopUp }

        [Header("1. Khung Chính & Nút Mở Nhanh")]
        public GameObject shopPanelRoot;
        public Button backdropCloseButton;
        public GameObject cornerOpenButtonRoot;
        public Button cornerOpenButton;
        public Text cornerOpenButtonText;
        public ShopUiMotion uiMotion;

        [Header("2. Thanh Tiêu Đề")]
        public Text shopTitleText;
        public Text greetingText;
        public RectTransform coinBadgeRect;
        public Text coinsBalanceText;
        public Button quickTopUpButton;
        public Button closeButton;

        [Header("3. Tab Mua / Bán / Nạp Xu & Lọc Danh Mục")]
        public Button buyTabButton;
        public Image buyTabBg;
        public Text buyTabText;
        public Button sellTabButton;
        public Image sellTabBg;
        public Text sellTabText;
        public Button topUpTabButton;
        public Image topUpTabBg;
        public Text topUpTabText;
        public GameObject categoryBarRoot;
        public Button[] categoryButtons;
        public Image[] categoryButtonBgs;
        public Text[] categoryButtonTexts;

        [Header("4. Danh Sách Vật Phẩm / Gói Nạp (ScrollView)")]
        public Transform slotsContainer;
        public ShopItemSlotUI itemSlotPrefab;
        public GameObject emptyListNotice;
        public Text emptyListText;

        [Header("5. Panel Chi Tiết Bên Phải")]
        public GameObject detailContentRoot;
        public RectTransform detailIconBoxRect;
        public Image detailIconBoxBorder;
        public Image detailIconGlow;
        public Image detailIconImage;
        public Text detailNameText;
        public Text detailMetaText;
        public Text detailCategoryTagText;
        public Text detailOwnedTagText;
        public Text detailStockTagText;
        public Text detailDescText;
        public Button detailActionButton;
        public Image detailActionBg;
        public Image detailActionCoinIcon;
        public Image detailActionLockIcon;
        public Text detailActionText;

        [Header("6. Hệ Thống Nạp Xu (CasID / payOS VietQR + Demo)")]
        public bool enableTopUp = true;
        public ShopPayOsClient payOsClient;
        public Sprite topUpCoinSprite;
        public Sprite defaultQrSprite;
        public List<TopUpPackage> topUpPackages = new List<TopUpPackage>();
        public GameObject topUpModalRoot;
        public Button topUpModalBackdropButton;
        public Button topUpModalCancelButton;
        public Button topUpOpenCheckoutUrlButton;
        public Button topUpModalConfirmButton;
        public Image topUpModalConfirmBg;
        public Text topUpModalConfirmText;
        public Text topUpModalPackageText;
        public Text topUpModalAmountText;
        public Text topUpModalTxCodeText;
        public Text topUpModalHintText;
        public Image topUpQrImage;
        public Button[] topUpMethodButtons;
        public Image[] topUpMethodBgs;
        public Text[] topUpMethodTexts;

        [Header("7. Bảng Màu Trạng Thái (Chuẩn 60-30-10 Nano-Lab)")]
        public Color activeBuyTabColor = new Color(0.10f, 0.72f, 0.48f, 1f);
        public Color activeSellTabColor = new Color(0.10f, 0.66f, 0.84f, 1f);
        public Color activeTopUpTabColor = new Color(0.92f, 0.68f, 0.14f, 1f);
        public Color inactiveTabColor = new Color(0.11f, 0.16f, 0.24f, 1f);
        public Color activeTabTextColor = Color.white;
        public Color inactiveTabTextColor = new Color(0.64f, 0.74f, 0.86f, 1f);

        public Color activeFilterColor = new Color(0.16f, 0.82f, 0.94f, 1f);
        public Color inactiveFilterColor = new Color(0.10f, 0.15f, 0.22f, 1f);
        public Color activeFilterTextColor = new Color(0.03f, 0.08f, 0.13f, 1f);
        public Color inactiveFilterTextColor = new Color(0.72f, 0.80f, 0.90f, 1f);

        public Color buyActionEnabledColor = new Color(0.11f, 0.76f, 0.48f, 1f);
        public Color sellActionEnabledColor = new Color(0.92f, 0.66f, 0.16f, 1f);
        public Color topUpActionEnabledColor = new Color(0.95f, 0.72f, 0.16f, 1f);
        public Color actionDisabledColor = new Color(0.22f, 0.27f, 0.34f, 1f);

        [Header("8. Màu Nhấn Danh Mục (Panel Chi Tiết)")]
        public Color consumableGlowColor = new Color(0.18f, 0.88f, 0.56f, 1f);
        public Color weaponToolGlowColor = new Color(0.18f, 0.86f, 0.98f, 1f);
        public Color materialGlowColor = new Color(0.98f, 0.76f, 0.24f, 1f);

        [Header("9. Tùy Chọn Đổi Font Toàn Bộ Shop (Kéo .ttf Vào Đây)")]
        [Tooltip("Kéo bất kỳ file font tiếng Việt (.ttf như Be Vietnam Pro, Chakra Petch...) vào đây để tự động đổi cho toàn bộ chữ trong Shop!")]
        public Font overrideFont;

        private TabMode currentTab = TabMode.Buy;
        private int selectedCategoryFilter = -1;
        private int selectedBuyIndex = 0;
        private int selectedSellIndex = 0;
        private int selectedTopUpIndex = 2; // Mặc định chọn Gói Chiến Binh (Phổ biến)

        private int selectedPaymentMethod = 0; // Chỉ sử dụng cổng thanh toán payOS (VietQR)
        private TopUpPackage pendingTopUpPackage;
        private PayOsOrderInfo activePayOsOrder;
        private string pendingTxCode;
        private string orderCreateError;
        private bool isCreatingOrder;
        private bool isProcessingPayment;
        private Coroutine paymentRoutine;
        private Coroutine pollStatusRoutine;
        private Texture2D runtimeQrTexture;

        private readonly List<ShopItemData> filteredBuyItems = new List<ShopItemData>();
        private readonly List<ShopItemSlotUI> spawnedSlots = new List<ShopItemSlotUI>();

        private static readonly string[] PaymentMethodNames = { "payOS (VietQR)" };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (gameObject.scene.name != "DontDestroyOnLoad" && Instance.gameObject.scene.name == "DontDestroyOnLoad")
                {
                    Destroy(Instance.gameObject);
                    Instance = this;
                }
                else
                {
                    Destroy(gameObject);
                    return;
                }
            }
            else
            {
                Instance = this;
            }

            if (uiMotion == null) uiMotion = GetComponent<ShopUiMotion>();
            if (payOsClient == null) payOsClient = GetComponent<ShopPayOsClient>();
            ConfigureReadableShopScale();
            EnsureDefaultTopUpPackages();
            BindStaticButtonListeners();
            ApplyOverrideFontToAllTexts();
            if (topUpModalRoot != null) topUpModalRoot.SetActive(false);
            if (shopPanelRoot != null) shopPanelRoot.SetActive(false);
            if (cornerOpenButtonRoot != null) cornerOpenButtonRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void OnEnable()
        {
            ShopManager.OnShopOpened += HandleShopOpened;
            ShopManager.OnShopClosed += HandleShopClosed;
            ShopManager.OnShopUpdated += RefreshAll;
            ShopManager.OnItemPurchased += HandleItemPurchased;
            ShopManager.OnItemSold += HandleItemSold;
            PlayerHealth.OnCoinsChanged += HandleCoinsChanged;
            PlayerHealth.OnGoldChanged += HandleGoldChanged;
            SceneManager.sceneLoaded += HandleSceneLoaded;

            RefreshCornerButtonVisibility();
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen)
            {
                HandleShopOpened();
            }
        }

        private void OnDisable()
        {
            ShopManager.OnShopOpened -= HandleShopOpened;
            ShopManager.OnShopClosed -= HandleShopClosed;
            ShopManager.OnShopUpdated -= RefreshAll;
            ShopManager.OnItemPurchased -= HandleItemPurchased;
            ShopManager.OnItemSold -= HandleItemSold;
            PlayerHealth.OnCoinsChanged -= HandleCoinsChanged;
            PlayerHealth.OnGoldChanged -= HandleGoldChanged;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void Update()
        {
            RefreshCornerButtonVisibility();
        }

        private void EnsureDefaultTopUpPackages()
        {
            if (topUpPackages == null || topUpPackages.Count == 0)
            {
                topUpPackages = TopUpPackage.CreateDefaultPackages();
            }
        }

        [ContextMenu("Áp Dụng Override Font Cho Toàn Bộ Shop")]
        public void ApplyOverrideFontToAllTexts()
        {
            if (overrideFont == null) return;
            Text[] texts = GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null) texts[i].font = overrideFont;
            }
        }

        [ContextMenu("Reset Thưởng Nạp Đầu (X2) Cho Tất Cả Gói")]
        public void ResetAllFirstTimeTopUpBonuses()
        {
            EnsureDefaultTopUpPackages();
            for (int i = 0; i < topUpPackages.Count; i++)
            {
                topUpPackages[i]?.ResetFirstTimeFlag();
            }
            PlayerPrefs.Save();
            RefreshAll();
            Debug.Log("[ShopCanvasUI] Đã đặt lại trạng thái X2 Nạp Đầu cho tất cả các gói Nạp Xu.");
        }

        private void BindStaticButtonListeners()
        {
            if (closeButton != null)
            {
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(() => ShopManager.Instance?.CloseShop());
            }

            if (backdropCloseButton != null)
            {
                backdropCloseButton.onClick.RemoveAllListeners();
                backdropCloseButton.onClick.AddListener(() =>
                {
                    if (topUpModalRoot != null && topUpModalRoot.activeSelf)
                    {
                        CloseTopUpModal();
                        return;
                    }
                    ShopManager.Instance?.CloseShop();
                });
            }

            if (cornerOpenButton != null)
            {
                cornerOpenButton.onClick.RemoveAllListeners();
                cornerOpenButton.onClick.AddListener(() => ShopManager.Instance?.OpenShop());
            }

            if (quickTopUpButton != null)
            {
                quickTopUpButton.onClick.RemoveAllListeners();
                quickTopUpButton.onClick.AddListener(() =>
                {
                    if (!enableTopUp) return;
                    SwitchTab(TabMode.TopUp);
                });
            }

            if (buyTabButton != null)
            {
                buyTabButton.onClick.RemoveAllListeners();
                buyTabButton.onClick.AddListener(() => SwitchTab(TabMode.Buy));
            }

            if (sellTabButton != null)
            {
                sellTabButton.onClick.RemoveAllListeners();
                sellTabButton.onClick.AddListener(() => SwitchTab(TabMode.Sell));
            }

            if (topUpTabButton != null)
            {
                topUpTabButton.onClick.RemoveAllListeners();
                topUpTabButton.onClick.AddListener(() => SwitchTab(TabMode.TopUp));
            }

            if (categoryButtons != null)
            {
                for (int i = 0; i < categoryButtons.Length; i++)
                {
                    Button btn = categoryButtons[i];
                    if (btn == null) continue;
                    int filterValue = i - 1;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() =>
                    {
                        selectedCategoryFilter = filterValue;
                        selectedBuyIndex = 0;
                        GameAudioManager.PlayClick();
                        RefreshAll();
                    });
                }
            }

            if (detailActionButton != null)
            {
                detailActionButton.onClick.RemoveAllListeners();
                detailActionButton.onClick.AddListener(HandlePrimaryActionClicked);
            }

            if (topUpModalBackdropButton != null)
            {
                topUpModalBackdropButton.onClick.RemoveAllListeners();
                topUpModalBackdropButton.onClick.AddListener(() => CloseTopUpModal());
            }

            if (topUpModalCancelButton != null)
            {
                topUpModalCancelButton.onClick.RemoveAllListeners();
                topUpModalCancelButton.onClick.AddListener(() => CloseTopUpModal());
            }

            if (topUpModalConfirmButton != null)
            {
                topUpModalConfirmButton.onClick.RemoveAllListeners();
                topUpModalConfirmButton.onClick.AddListener(HandleConfirmTopUpPayment);
            }

            if (topUpOpenCheckoutUrlButton != null)
            {
                topUpOpenCheckoutUrlButton.onClick.RemoveAllListeners();
                topUpOpenCheckoutUrlButton.onClick.AddListener(() =>
                {
                    if (activePayOsOrder != null && !string.IsNullOrWhiteSpace(activePayOsOrder.checkoutUrl))
                    {
                        GameAudioManager.PlayClick();
                        Application.OpenURL(activePayOsOrder.checkoutUrl);
                    }
                });
            }

            if (topUpMethodButtons != null)
            {
                for (int i = 0; i < topUpMethodButtons.Length; i++)
                {
                    Button btn = topUpMethodButtons[i];
                    if (btn == null) continue;

                    // Chỉ giữ duy nhất phương thức payOS (index 0), ẩn hoàn toàn MoMo và ATM
                    if (i > 0)
                    {
                        btn.gameObject.SetActive(false);
                        continue;
                    }

                    btn.gameObject.SetActive(true);
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() =>
                    {
                        selectedPaymentMethod = 0;
                        RefreshTopUpModalContent();
                    });
                }
            }

            if (topUpMethodTexts != null && topUpMethodTexts.Length > 0 && topUpMethodTexts[0] != null)
            {
                topUpMethodTexts[0].text = "Thanh toán VietQR • payOS";
            }
        }

        private void SwitchTab(TabMode nextTab)
        {
            if (currentTab == nextTab) return;
            CloseTopUpModal();
            currentTab = nextTab;
            GameAudioManager.PlayClick();
            RefreshAll();
            uiMotion?.PunchDetailIcon(detailIconBoxRect);
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshCornerButtonVisibility();
        }

        private void HandleCoinsChanged(int newCoins)
        {
            UpdateBalanceBadgeText();
            uiMotion?.PunchCoinBadge(coinBadgeRect);

            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen)
            {
                RefreshAll();
            }
        }

        private void HandleGoldChanged(int newGold)
        {
            UpdateBalanceBadgeText();
            uiMotion?.PunchCoinBadge(coinBadgeRect);

            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen)
            {
                RefreshAll();
            }
        }

        private Image balanceCoinIcon;

        private void UpdateBalanceBadgeText()
        {
            if (coinsBalanceText == null) return;
            bool showGold = currentTab == TabMode.TopUp || (ShopManager.Instance != null && ShopManager.Instance.IsActiveShopGold);
            coinsBalanceText.text = showGold
                ? $"{PlayerHealth.Gold:N0} VÀNG"
                : $"{PlayerHealth.Coins:N0} XU";
            coinsBalanceText.color = showGold
                ? ShopItemSlotUI.GoldCoinTextColor
                : ShopItemSlotUI.SilverCoinTextColor;

            if (balanceCoinIcon == null && coinBadgeRect != null)
            {
                Transform iconTf = coinBadgeRect.Find("CoinInner/CoinIcon");
                if (iconTf == null)
                {
                    Image[] imgs = coinBadgeRect.GetComponentsInChildren<Image>(true);
                    for (int i = 0; i < imgs.Length; i++)
                    {
                        if (imgs[i] != null && imgs[i].name.IndexOf("CoinIcon", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            balanceCoinIcon = imgs[i];
                            break;
                        }
                    }
                }
                else
                {
                    balanceCoinIcon = iconTf.GetComponent<Image>();
                }
            }
            ShopItemSlotUI.ApplyCurrencyCoinVisual(balanceCoinIcon, showGold, topUpCoinSprite);
        }

        private void HandleItemPurchased(ShopItemData item)
        {
            if (item == null) return;
            string qtyStr = item.bundleQuantity > 1 ? $" x{item.bundleQuantity}" : "";
            string unit = (ShopManager.Instance != null && ShopManager.Instance.IsActiveShopGold) ? "ĐỒNG VÀNG" : "XU";
            uiMotion?.ShowToast($"ĐÃ MUA: {item.GetResolvedName()}{qtyStr} (-{item.buyPrice:N0} {unit})", new Color(0.08f, 0.56f, 0.36f, 0.96f));
            uiMotion?.PunchDetailIcon(detailIconBoxRect);
        }

        private void HandleItemSold(string itemId, int price)
        {
            InventoryManager.GetItemDefinition(itemId, out string defName, out _, out _, out _);
            string label = string.IsNullOrWhiteSpace(defName) ? itemId : defName;
            uiMotion?.ShowToast($"ĐÃ BÁN 1 {label} (+{price} XU)", new Color(0.76f, 0.52f, 0.12f, 0.96f));
        }

        private void ConfigureReadableShopScale()
        {
            CanvasScaler scaler = GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1600f, 900f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }

            if (shopPanelRoot != null)
            {
                Transform winTr = shopPanelRoot.transform.Find("ShopWindow");
                if (winTr is RectTransform winRt)
                {
                    if (winRt.sizeDelta.x < 1420f || winRt.sizeDelta.y < 820f)
                    {
                        winRt.sizeDelta = new Vector2(1420f, 820f);
                    }
                }
            }
        }

        private void HandleShopOpened()
        {
            ConfigureReadableShopScale();
            ShopManager.EnsureInputSystemEventSystem();

            Canvas rootCanvas = GetComponent<Canvas>();
            if (rootCanvas != null && !rootCanvas.enabled) rootCanvas.enabled = true;
            GraphicRaycaster raycaster = GetComponent<GraphicRaycaster>();
            if (raycaster == null) raycaster = gameObject.AddComponent<GraphicRaycaster>();
            raycaster.enabled = true;

            if (uiMotion != null && uiMotion.rootCanvasGroup != null)
            {
                uiMotion.rootCanvasGroup.interactable = true;
                uiMotion.rootCanvasGroup.blocksRaycasts = true;
            }

            currentTab = TabMode.Buy;
            selectedCategoryFilter = -1;
            selectedBuyIndex = 0;
            selectedSellIndex = 0;
            CloseTopUpModal(immediate: true);

            if (uiMotion != null) uiMotion.PlayOpen(shopPanelRoot);
            else if (shopPanelRoot != null) shopPanelRoot.SetActive(true);

            RefreshCornerButtonVisibility();
            RefreshAll();
            StartCoroutine(SyncTopUpPackagesFromServerRoutine());
        }

        [Serializable]
        private class TopUpPackageListResponse
        {
            public bool success;
            public List<TopUpPackage> data;
        }

        private IEnumerator SyncTopUpPackagesFromServerRoutine()
        {
            string url = ApiConfig.BASE_URL + "/api/payment/packages";
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success || req.downloadHandler == null) yield break;

                try
                {
                    TopUpPackageListResponse resp = JsonUtility.FromJson<TopUpPackageListResponse>(req.downloadHandler.text);
                    if (resp != null && resp.success && resp.data != null && resp.data.Count > 0)
                    {
                        topUpPackages = resp.data;
                        if (selectedTopUpIndex >= topUpPackages.Count) selectedTopUpIndex = 0;
                        RefreshAll();
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ShopCanvasUI] Không đồng bộ được gói nạp từ Server: {ex.Message}");
                }
            }
        }

        private void HandleShopClosed()
        {
            CloseTopUpModal(immediate: true);
            if (uiMotion != null) uiMotion.PlayClose(shopPanelRoot);
            else if (shopPanelRoot != null) shopPanelRoot.SetActive(false);

            RefreshCornerButtonVisibility();
        }

        private void RefreshCornerButtonVisibility()
        {
            if (cornerOpenButtonRoot == null) return;

            ShopManager mgr = ShopManager.Instance;
            bool isLogin = string.Equals(SceneManager.GetActiveScene().name, "login", StringComparison.OrdinalIgnoreCase);
            bool endingActive = EndingManager.Instance != null && EndingManager.Instance.IsEndingActive;
            bool shouldShow = mgr != null
                && !isLogin
                && !PlayerHealth.IsPoisonGameOver
                && !endingActive
                && !mgr.IsShopOpen
                && !mgr.requireNpcToOpen
                && mgr.enableQuickHotkey
                && !PlayerController.IsInputLockedByUI;

            if (cornerOpenButtonRoot.activeSelf != shouldShow)
            {
                cornerOpenButtonRoot.SetActive(shouldShow);
            }

            if (shouldShow && cornerOpenButtonText != null && mgr != null)
            {
                string expected = $"[{mgr.toggleShopKey}] CỬA HÀNG";
                if (cornerOpenButtonText.text != expected) cornerOpenButtonText.text = expected;
            }
        }

        public void RefreshAll()
        {
            ShopManager mgr = ShopManager.Instance;
            if (mgr == null || !mgr.IsShopOpen) return;

            ShopCatalog catalog = mgr.ActiveCatalog != null ? mgr.ActiveCatalog : mgr.ResolveDefaultCatalog();
            bool allowSelling = catalog == null || catalog.allowSelling;
            if (!allowSelling && currentTab == TabMode.Sell) currentTab = TabMode.Buy;
            if (!enableTopUp && currentTab == TabMode.TopUp) currentTab = TabMode.Buy;

            if (shopTitleText != null)
            {
                string title = currentTab == TabMode.TopUp
                    ? "NẠP ĐỒNG VÀNG VIP"
                    : ((catalog != null && !string.IsNullOrWhiteSpace(catalog.shopTitle)) ? catalog.shopTitle : "CỬA HÀNG NANO");
                shopTitleText.text = title.ToUpper();
            }

            if (greetingText != null)
            {
                greetingText.text = currentTab == TabMode.TopUp
                    ? "Nạp tiền nhận Đồng Vàng — dùng mua trang bị cao cấp tại Shop VIP (NPC Nam). Hỗ trợ VietQR payOS!"
                    : (catalog != null ? catalog.greetingMessage : "");
            }

            UpdateBalanceBadgeText();

            if (topUpTabText != null)
            {
                topUpTabText.text = "NẠP VÀNG";
            }

            if (sellTabButton != null) sellTabButton.gameObject.SetActive(allowSelling);
            if (topUpTabButton != null) topUpTabButton.gameObject.SetActive(enableTopUp);
            if (quickTopUpButton != null) quickTopUpButton.gameObject.SetActive(enableTopUp);

            bool isBuy = currentTab == TabMode.Buy;
            bool isSell = currentTab == TabMode.Sell;
            bool isTopUp = currentTab == TabMode.TopUp;

            if (buyTabBg != null) buyTabBg.color = isBuy ? activeBuyTabColor : inactiveTabColor;
            if (sellTabBg != null) sellTabBg.color = isSell ? activeSellTabColor : inactiveTabColor;
            if (topUpTabBg != null) topUpTabBg.color = isTopUp ? activeTopUpTabColor : inactiveTabColor;

            if (buyTabText != null) buyTabText.color = isBuy ? activeTabTextColor : inactiveTabTextColor;
            if (sellTabText != null) sellTabText.color = isSell ? activeTabTextColor : inactiveTabTextColor;
            if (topUpTabText != null) topUpTabText.color = isTopUp ? new Color(0.05f, 0.08f, 0.12f, 1f) : inactiveTabTextColor;

            if (categoryBarRoot != null) categoryBarRoot.SetActive(isBuy);

            if (categoryButtonBgs != null)
            {
                for (int i = 0; i < categoryButtonBgs.Length; i++)
                {
                    bool active = selectedCategoryFilter == i - 1;
                    if (categoryButtonBgs[i] != null)
                    {
                        categoryButtonBgs[i].color = active ? activeFilterColor : inactiveFilterColor;
                    }
                    if (categoryButtonTexts != null && i < categoryButtonTexts.Length && categoryButtonTexts[i] != null)
                    {
                        categoryButtonTexts[i].color = active ? activeFilterTextColor : inactiveFilterTextColor;
                    }
                }
            }

            if (isBuy)
            {
                RebuildBuyList(mgr, catalog);
            }
            else if (isSell)
            {
                RebuildSellList(mgr);
            }
            else
            {
                RebuildTopUpList();
            }
        }

        private void ClearSpawnedSlots()
        {
            for (int i = 0; i < spawnedSlots.Count; i++)
            {
                if (spawnedSlots[i] != null) Destroy(spawnedSlots[i].gameObject);
            }
            spawnedSlots.Clear();
        }

        private void RebuildBuyList(ShopManager mgr, ShopCatalog catalog)
        {
            ClearSpawnedSlots();
            filteredBuyItems.Clear();

            if (catalog != null && catalog.items != null)
            {
                for (int i = 0; i < catalog.items.Count; i++)
                {
                    ShopItemData item = catalog.items[i];
                    if (item == null) continue;
                    if (selectedCategoryFilter >= 0 && (int)item.category != selectedCategoryFilter) continue;
                    filteredBuyItems.Add(item);
                }
            }

            if (filteredBuyItems.Count == 0)
            {
                SetEmptyState(true, "Chưa có vật phẩm nào trong danh mục này.");
                SetDetailEmpty();
                return;
            }

            SetEmptyState(false, "");
            if (selectedBuyIndex < 0 || selectedBuyIndex >= filteredBuyItems.Count) selectedBuyIndex = 0;

            bool useGold = catalog != null && catalog.IsGoldShop;
            if (slotsContainer != null && itemSlotPrefab != null)
            {
                for (int i = 0; i < filteredBuyItems.Count; i++)
                {
                    int idx = i;
                    ShopItemData item = filteredBuyItems[i];
                    ShopItemSlotUI slotUi = Instantiate(itemSlotPrefab, slotsContainer);
                    slotUi.gameObject.SetActive(true);
                    if (overrideFont != null) slotUi.ApplyFont(overrideFont);
                    slotUi.BindBuyItem(item, mgr.GetRemainingStock(item), i == selectedBuyIndex, () =>
                    {
                        if (selectedBuyIndex == idx) return;
                        selectedBuyIndex = idx;
                        GameAudioManager.PlayClick();
                        RefreshAll();
                        uiMotion?.PunchDetailIcon(detailIconBoxRect);
                    }, useGold);
                    spawnedSlots.Add(slotUi);
                }
            }

            RefreshBuyDetail(mgr, filteredBuyItems[selectedBuyIndex]);
        }

        private void RebuildSellList(ShopManager mgr)
        {
            ClearSpawnedSlots();

            InventoryManager inv = InventoryManager.Instance;
            if (inv == null || inv.items == null || inv.items.Count == 0)
            {
                SetEmptyState(true, "Túi đồ đang trống.\nĐánh quái hoặc nhặt vật phẩm để bán lấy Xu!");
                SetDetailEmpty();
                return;
            }

            SetEmptyState(false, "");
            if (selectedSellIndex < 0 || selectedSellIndex >= inv.items.Count) selectedSellIndex = 0;

            if (slotsContainer != null && itemSlotPrefab != null)
            {
                for (int i = 0; i < inv.items.Count; i++)
                {
                    int idx = i;
                    InventoryManager.SlotItem slot = inv.items[i];
                    if (slot == null) continue;

                    bool sellable = mgr.CanSellItem(slot);
                    int price = mgr.GetSellPriceForItem(slot.itemId, slot.type);

                    ShopItemSlotUI slotUi = Instantiate(itemSlotPrefab, slotsContainer);
                    slotUi.gameObject.SetActive(true);
                    if (overrideFont != null) slotUi.ApplyFont(overrideFont);
                    slotUi.BindSellItem(slot, price, sellable, i == selectedSellIndex, () =>
                    {
                        if (selectedSellIndex == idx) return;
                        selectedSellIndex = idx;
                        GameAudioManager.PlayClick();
                        RefreshAll();
                        uiMotion?.PunchDetailIcon(detailIconBoxRect);
                    });
                    spawnedSlots.Add(slotUi);
                }
            }

            RefreshSellDetail(mgr, inv.items[selectedSellIndex]);
        }

        private void RebuildTopUpList()
        {
            ClearSpawnedSlots();
            EnsureDefaultTopUpPackages();

            if (topUpPackages.Count == 0)
            {
                SetEmptyState(true, "Chưa cấu hình gói Nạp Xu nào.");
                SetDetailEmpty();
                return;
            }

            SetEmptyState(false, "");
            if (selectedTopUpIndex < 0 || selectedTopUpIndex >= topUpPackages.Count) selectedTopUpIndex = 0;

            if (slotsContainer != null && itemSlotPrefab != null)
            {
                for (int i = 0; i < topUpPackages.Count; i++)
                {
                    int idx = i;
                    TopUpPackage pkg = topUpPackages[i];
                    if (pkg == null) continue;

                    ShopItemSlotUI slotUi = Instantiate(itemSlotPrefab, slotsContainer);
                    slotUi.gameObject.SetActive(true);
                    if (overrideFont != null) slotUi.ApplyFont(overrideFont);
                    slotUi.BindTopUpPackage(pkg, topUpCoinSprite, i == selectedTopUpIndex, () =>
                    {
                        if (selectedTopUpIndex == idx) return;
                        selectedTopUpIndex = idx;
                        GameAudioManager.PlayClick();
                        RefreshAll();
                        uiMotion?.PunchDetailIcon(detailIconBoxRect);
                    });
                    spawnedSlots.Add(slotUi);
                }
            }

            RefreshTopUpDetail(topUpPackages[selectedTopUpIndex]);
        }

        private void RefreshBuyDetail(ShopManager mgr, ShopItemData item)
        {
            if (detailContentRoot != null) detailContentRoot.SetActive(true);
            if (item == null) { SetDetailEmpty(); return; }

            ApplyDetailAccent(GetCategoryAccent(item.category));

            if (detailIconImage != null)
            {
                Sprite sp = item.icon != null ? item.icon : ShopItemSlotUI.GetOrCreateSprite(item.GetResolvedIconTexture());
                detailIconImage.sprite = sp;
                detailIconImage.preserveAspect = true;
                detailIconImage.enabled = sp != null;
            }

            if (detailNameText != null)
            {
                string qtySuffix = item.bundleQuantity > 1 ? $" (x{item.bundleQuantity})" : "";
                detailNameText.text = item.GetResolvedName() + qtySuffix;
            }

            int owned = InventoryManager.Instance != null ? InventoryManager.Instance.GetItemCount(item.itemId) : 0;
            int remaining = mgr.GetRemainingStock(item);
            string stockStr = remaining < 0 ? "Kho: Vô hạn" : (remaining == 0 ? "Hết hàng" : $"Kho còn: {remaining}");

            if (detailCategoryTagText != null) detailCategoryTagText.text = item.GetCategoryLabel();
            if (detailOwnedTagText != null) detailOwnedTagText.text = $"Đang có: {owned}";
            if (detailStockTagText != null) detailStockTagText.text = stockStr;
            if (detailMetaText != null) detailMetaText.text = $"{item.GetCategoryLabel()}  •  Đang có: {owned}  •  {stockStr}";
            if (detailDescText != null) detailDescText.text = item.GetResolvedDescription();

            bool outOfStock = remaining == 0;
            bool useGold = mgr.IsActiveShopGold;
            int balance = mgr.GetActiveCurrencyBalance();
            string unit = mgr.GetActiveCurrencyUnit();
            bool canAfford = balance >= item.buyPrice && !outOfStock;

            if (detailActionBg != null) detailActionBg.color = canAfford ? (useGold ? topUpActionEnabledColor : buyActionEnabledColor) : actionDisabledColor;
            if (detailActionCoinIcon != null)
            {
                detailActionCoinIcon.gameObject.SetActive(!outOfStock);
                ShopItemSlotUI.ApplyCurrencyCoinVisual(detailActionCoinIcon, useGold, topUpCoinSprite);
            }
            if (detailActionLockIcon != null) detailActionLockIcon.gameObject.SetActive(false);

            if (detailActionText != null)
            {
                if (outOfStock) detailActionText.text = "ĐÃ HẾT HÀNG";
                else if (!canAfford) detailActionText.text = $"THIẾU {unit} ({item.buyPrice:N0} {unit})";
                else detailActionText.text = useGold
                    ? $"MUA VIP  •  {item.buyPrice:N0} VÀNG"
                    : $"MUA NGAY  •  {item.buyPrice:N0} XU";
            }
        }

        private void RefreshSellDetail(ShopManager mgr, InventoryManager.SlotItem slot)
        {
            if (detailContentRoot != null) detailContentRoot.SetActive(true);
            if (slot == null) { SetDetailEmpty(); return; }

            bool sellable = mgr.CanSellItem(slot);
            int price = mgr.GetSellPriceForItem(slot.itemId, slot.type);
            ApplyDetailAccent(sellable ? materialGlowColor : new Color(0.50f, 0.56f, 0.65f, 1f));

            if (detailIconImage != null)
            {
                Sprite sp = ShopItemSlotUI.GetOrCreateSprite(InventoryManager.GetItemIconTexture(slot.itemId));
                detailIconImage.sprite = sp;
                detailIconImage.preserveAspect = true;
                detailIconImage.enabled = sp != null;
            }

            if (detailNameText != null) detailNameText.text = $"{slot.itemName} (x{slot.quantity})";
            if (detailCategoryTagText != null) detailCategoryTagText.text = slot.type;
            if (detailOwnedTagText != null) detailOwnedTagText.text = $"Đang giữ: {slot.quantity}";
            if (detailStockTagText != null) detailStockTagText.text = sellable ? $"Giá bán: +{price}" : "Vật phẩm khóa";
            if (detailMetaText != null) detailMetaText.text = $"Loại: {slot.type}  •  Đang giữ: {slot.quantity}";
            if (detailDescText != null) detailDescText.text = slot.description;

            if (detailActionBg != null) detailActionBg.color = sellable ? sellActionEnabledColor : actionDisabledColor;
            if (detailActionCoinIcon != null)
            {
                detailActionCoinIcon.gameObject.SetActive(sellable);
                ShopItemSlotUI.ApplyCurrencyCoinVisual(detailActionCoinIcon, false, topUpCoinSprite);
            }
            if (detailActionLockIcon != null) detailActionLockIcon.gameObject.SetActive(!sellable);

            if (detailActionText != null)
            {
                detailActionText.text = sellable ? $"BÁN 1 CÁI  •  +{price} XU" : "KHÔNG THỂ BÁN";
            }
        }

        private void RefreshTopUpDetail(TopUpPackage pkg)
        {
            if (detailContentRoot != null) detailContentRoot.SetActive(true);
            if (pkg == null) { SetDetailEmpty(); return; }

            ApplyDetailAccent(materialGlowColor);

            if (detailIconImage != null)
            {
                Sprite sp = pkg.customIcon != null ? pkg.customIcon : topUpCoinSprite;
                detailIconImage.sprite = sp;
                detailIconImage.preserveAspect = true;
                detailIconImage.enabled = sp != null;
            }

            int bonus = pkg.GetResolvedBonus();
            int total = pkg.GetTotalCoins();

            if (detailNameText != null) detailNameText.text = $"{pkg.packageName} (+{total:N0} VÀNG)";
            if (detailCategoryTagText != null) detailCategoryTagText.text = pkg.GetDisplayTag();
            if (detailOwnedTagText != null) detailOwnedTagText.text = $"Gốc: {pkg.baseCoins:N0} Vàng";
            if (detailStockTagText != null) detailStockTagText.text = bonus > 0 ? $"Thưởng: +{bonus:N0} Vàng" : "Nhận ngay";
            if (detailMetaText != null) detailMetaText.text = $"{pkg.GetDisplayTag()}  •  Tổng nhận: {total:N0} ĐỒNG VÀNG";

            if (detailDescText != null)
            {
                string bonusLine = pkg.IsFirstTimeAvailable()
                    ? $"\n\n• Ưu đãi NẠP ĐẦU X2: Nhận thêm +{bonus:N0} Đồng Vàng miễn phí!"
                    : (bonus > 0 ? $"\n\n• Tặng kèm +{bonus:N0} Đồng Vàng khuyến mãi cho gói này." : "");
                detailDescText.text = pkg.description + bonusLine + "\n• Dùng mua đồ cao cấp tại Shop VIP (NPC Nam).\n• Thanh toán quét VietQR qua payOS.";
            }

            if (detailActionBg != null) detailActionBg.color = topUpActionEnabledColor;
            if (detailActionCoinIcon != null)
            {
                detailActionCoinIcon.gameObject.SetActive(true);
                ShopItemSlotUI.ApplyCurrencyCoinVisual(detailActionCoinIcon, true, topUpCoinSprite);
            }
            if (detailActionLockIcon != null) detailActionLockIcon.gameObject.SetActive(false);
            if (detailActionText != null) detailActionText.text = $"NẠP NGAY  •  {pkg.GetFormattedVnd()}";
        }

        private void ApplyDetailAccent(Color accent)
        {
            if (detailIconBoxBorder != null)
            {
                Color c = accent;
                c.a = 0.85f;
                detailIconBoxBorder.color = c;
            }
            if (detailIconGlow != null)
            {
                Color g = accent;
                g.a = detailIconGlow.color.a > 0.01f ? detailIconGlow.color.a : 0.25f;
                detailIconGlow.color = g;
            }
        }

        private Color GetCategoryAccent(ShopItemCategory cat)
        {
            switch (cat)
            {
                case ShopItemCategory.Consumable: return consumableGlowColor;
                case ShopItemCategory.WeaponTool: return weaponToolGlowColor;
                case ShopItemCategory.Material: return materialGlowColor;
                default: return weaponToolGlowColor;
            }
        }

        private void HandlePrimaryActionClicked()
        {
            ShopManager mgr = ShopManager.Instance;
            if (mgr == null) return;

            if (currentTab == TabMode.TopUp)
            {
                if (selectedTopUpIndex >= 0 && selectedTopUpIndex < topUpPackages.Count)
                {
                    OpenTopUpModal(topUpPackages[selectedTopUpIndex]);
                }
                return;
            }

            bool success = false;
            if (currentTab == TabMode.Buy)
            {
                if (selectedBuyIndex >= 0 && selectedBuyIndex < filteredBuyItems.Count)
                {
                    ShopItemData item = filteredBuyItems[selectedBuyIndex];
                    success = mgr.TryBuyItem(item);
                    if (!success)
                    {
                        int remaining = mgr.GetRemainingStock(item);
                        bool useGold = mgr.IsActiveShopGold;
                        int balance = mgr.GetActiveCurrencyBalance();
                        string unitFull = mgr.GetActiveCurrencyFullName();
                        string reason = remaining == 0
                            ? "Vật phẩm này đã hết hàng!"
                            : (balance < item.buyPrice
                                ? (useGold
                                    ? $"Không đủ Đồng Vàng! Cần {item.buyPrice:N0} Đồng Vàng (Bấm + để Nạp Vàng)."
                                    : $"Không đủ {unitFull}! Cần {item.buyPrice:N0} {unitFull} (Đánh quái hoặc bán đồ để kiếm Xu).")
                                : "Túi đồ đã đầy!");
                        uiMotion?.ShowToast(reason, new Color(0.76f, 0.18f, 0.24f, 0.96f));
                    }
                }
            }
            else if (currentTab == TabMode.Sell)
            {
                success = mgr.TrySellInventorySlot(selectedSellIndex);
                if (!success)
                {
                    uiMotion?.ShowToast("Không thể bán vật phẩm nhiệm vụ này!", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                }
            }

            if (!success && detailActionButton != null)
            {
                uiMotion?.ShakeButton(detailActionButton.GetComponent<RectTransform>());
            }
        }

        // =====================================================================
        // POPUP XÁC NHẬN THANH TOÁN NẠP ĐỒNG VÀNG (CasID / payOS VietQR)
        // =====================================================================
        private void OpenTopUpModal(TopUpPackage pkg)
        {
            if (pkg == null) return;
            StopTopUpCoroutines();
            pendingTopUpPackage = pkg;
            activePayOsOrder = null;
            orderCreateError = null;
            pendingTxCode = $"VIP-{UnityEngine.Random.Range(100000, 999999)}";
            isCreatingOrder = false;
            isProcessingPayment = false;
            GameAudioManager.PlayClick();

            if (topUpQrImage != null)
            {
                // Không dùng ảnh QR mẫu giả — chỉ hiển thị ảnh QR thật lấy từ payOS sau khi tạo đơn
                topUpQrImage.sprite = null;
                topUpQrImage.enabled = false;
            }

            if (topUpModalRoot == null)
            {
                uiMotion?.ShowToast("Thiếu giao diện Popup Thanh Toán QR trên ShopCanvas!", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                return;
            }

            topUpModalRoot.SetActive(true);

            if (payOsClient != null)
            {
                isCreatingOrder = true;
                RefreshTopUpModalContent();
                payOsClient.CreatePaymentOrder(
                    pkg,
                    onCreated: (order) =>
                    {
                        isCreatingOrder = false;
                        orderCreateError = null;
                        activePayOsOrder = order;
                        pendingTxCode = order.isDemoOrder ? $"GAME-DEMO-{order.orderCode}" : $"GAME-PAYOS-{order.orderCode}";
                        RefreshTopUpModalContent();

                        if (!order.isDemoOrder && topUpModalRoot != null && topUpModalRoot.activeInHierarchy)
                        {
                            pollStatusRoutine = StartCoroutine(PollPayOsStatusRoutine(order.orderCode));
                        }
                    },
                    onQrTextureLoaded: (tex) =>
                    {
                        if (tex == null || topUpQrImage == null) return;
                        if (runtimeQrTexture != null) Destroy(runtimeQrTexture);
                        runtimeQrTexture = tex;
                        topUpQrImage.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        topUpQrImage.preserveAspect = true;
                        topUpQrImage.enabled = true;
                    },
                    onError: (err) =>
                    {
                        isCreatingOrder = false;
                        activePayOsOrder = null;
                        orderCreateError = err;
                        Debug.LogWarning("[ShopPayOsClient] " + err);
                        RefreshTopUpModalContent();
                        uiMotion?.ShowToast("Chưa thể tạo đơn payOS — kiểm tra Key!", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                    }
                );
            }
            else
            {
                orderCreateError = "Thiếu component ShopPayOsClient trên ShopCanvas!";
                RefreshTopUpModalContent();
            }
        }

        private void StopTopUpCoroutines()
        {
            if (paymentRoutine != null) { StopCoroutine(paymentRoutine); paymentRoutine = null; }
            if (pollStatusRoutine != null) { StopCoroutine(pollStatusRoutine); pollStatusRoutine = null; }
        }

        private void CloseTopUpModal(bool immediate = false)
        {
            if (isProcessingPayment && !immediate) return;
            StopTopUpCoroutines();
            isCreatingOrder = false;
            isProcessingPayment = false;
            pendingTopUpPackage = null;
            activePayOsOrder = null;
            orderCreateError = null;
            if (topUpModalRoot != null) topUpModalRoot.SetActive(false);
        }

        private void RefreshTopUpModalContent()
        {
            if (pendingTopUpPackage == null) return;

            int totalGold = pendingTopUpPackage.GetTotalCoins();
            if (topUpModalPackageText != null)
            {
                topUpModalPackageText.text = $"{pendingTopUpPackage.packageName}  (+{totalGold:N0} ĐỒNG VÀNG)";
            }
            if (topUpModalAmountText != null)
            {
                topUpModalAmountText.text = $"Số tiền: {pendingTopUpPackage.GetFormattedVnd()}";
            }
            if (topUpModalTxCodeText != null)
            {
                if (isCreatingOrder) topUpModalTxCodeText.text = "Mã GD: Đang khởi tạo...";
                else if (!string.IsNullOrEmpty(orderCreateError)) topUpModalTxCodeText.text = "Mã GD: Chưa tạo được đơn";
                else topUpModalTxCodeText.text = $"Mã GD: {pendingTxCode}";
            }

            bool isLiveOrder = activePayOsOrder != null && !activePayOsOrder.isDemoOrder;
            bool isDemoOrder = activePayOsOrder != null && activePayOsOrder.isDemoOrder;
            if (topUpOpenCheckoutUrlButton != null)
            {
                topUpOpenCheckoutUrlButton.gameObject.SetActive(isLiveOrder && !string.IsNullOrWhiteSpace(activePayOsOrder.checkoutUrl));
            }

            if (topUpModalHintText != null)
            {
                if (isCreatingOrder)
                {
                    topUpModalHintText.text = "Đang kết nối cổng thanh toán CasID / payOS để tạo mã VietQR...";
                }
                else if (!string.IsNullOrEmpty(orderCreateError))
                {
                    topUpModalHintText.text = $"⚠️ {orderCreateError}\nVào Inspector của ShopCanvas → ShopPayOsClient để điền 3 khóa từ my.payos.vn.";
                }
                else if (isLiveOrder)
                {
                    string bankLine = !string.IsNullOrWhiteSpace(activePayOsOrder.accountNumber)
                        ? $"STK: {activePayOsOrder.accountNumber}  •  ND: {activePayOsOrder.description}"
                        : $"Nội dung CK: {activePayOsOrder.description}";
                    topUpModalHintText.text = $"Quét mã QR payOS bằng app Ngân Hàng để thanh toán.\n{bankLine}\n(Hệ thống payOS tự động cộng Đồng Vàng ngay khi nhận chuyển khoản)";
                }
                else if (isDemoOrder)
                {
                    topUpModalHintText.text = "[Chế độ Demo Offline] Cổng thanh toán: payOS (VietQR)\nĐổi Connection Mode sang DirectCasIdPayOs để quét mã QR thật từ payOS!";
                }
            }

            if (topUpMethodButtons != null)
            {
                for (int i = 0; i < topUpMethodButtons.Length; i++)
                {
                    if (topUpMethodButtons[i] != null)
                    {
                        topUpMethodButtons[i].gameObject.SetActive(i == 0);
                    }
                }
            }

            if (topUpMethodBgs != null && topUpMethodBgs.Length > 0 && topUpMethodBgs[0] != null)
            {
                topUpMethodBgs[0].color = activeFilterColor;
            }
            if (topUpMethodTexts != null && topUpMethodTexts.Length > 0 && topUpMethodTexts[0] != null)
            {
                topUpMethodTexts[0].text = "Thanh toán VietQR • payOS";
                topUpMethodTexts[0].color = activeFilterTextColor;
            }

            bool hasValidOrder = activePayOsOrder != null;
            bool busy = isCreatingOrder || isProcessingPayment || !hasValidOrder;
            if (topUpModalConfirmButton != null) topUpModalConfirmButton.interactable = !busy;
            if (topUpModalConfirmBg != null) topUpModalConfirmBg.color = busy ? actionDisabledColor : buyActionEnabledColor;
            if (topUpModalConfirmText != null)
            {
                if (isCreatingOrder) topUpModalConfirmText.text = "ĐANG TẠO MÃ QR...";
                else if (!hasValidOrder) topUpModalConfirmText.text = (payOsClient != null && payOsClient.IsUsingLiveGateway) ? "LỖI TẠO ĐƠN PAYOS" : "CHƯA CẤU HÌNH PAYOS";
                else if (isProcessingPayment) topUpModalConfirmText.text = "ĐANG KIỂM TRA...";
                else if (isLiveOrder) topUpModalConfirmText.text = "KIỂM TRA THANH TOÁN";
                else topUpModalConfirmText.text = "XÁC NHẬN THANH TOÁN (DEMO)";
            }
        }

        private void HandleConfirmTopUpPayment()
        {
            if (isCreatingOrder || isProcessingPayment || pendingTopUpPackage == null || activePayOsOrder == null) return;
            GameAudioManager.PlayClick();

            // Nếu là đơn thật qua CasID / payOS -> gọi kiểm tra trạng thái PAID ngay lập tức
            if (!activePayOsOrder.isDemoOrder && payOsClient != null)
            {
                isProcessingPayment = true;
                RefreshTopUpModalContent();
                payOsClient.CheckOrderStatus(
                    activePayOsOrder.orderCode,
                    onStatus: (status) =>
                    {
                        isProcessingPayment = false;
                        if (status == "PAID")
                        {
                            CompleteTopUpTransaction(pendingTopUpPackage, pendingTxCode);
                        }
                        else if (status == "CANCELLED" || status == "EXPIRED")
                        {
                            uiMotion?.ShowToast("Đơn thanh toán đã bị hủy hoặc hết hạn!", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                            CloseTopUpModal(immediate: true);
                        }
                        else
                        {
                            RefreshTopUpModalContent();
                            uiMotion?.ShowToast("Chưa nhận được chuyển khoản — hãy quét mã VietQR!", new Color(0.84f, 0.56f, 0.12f, 0.96f));
                        }
                    },
                    onError: (err) =>
                    {
                        isProcessingPayment = false;
                        RefreshTopUpModalContent();
                        uiMotion?.ShowToast("Lỗi kiểm tra trạng thái payOS!", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                    }
                );
                return;
            }

            // Chỉ chạy Demo khi đơn thực sự được tạo ở chế độ DemoOffline
            if (activePayOsOrder.isDemoOrder)
            {
                paymentRoutine = StartCoroutine(ProcessDemoTopUpRoutine(pendingTopUpPackage, pendingTxCode));
            }
        }

        private IEnumerator PollPayOsStatusRoutine(long orderCode)
        {
            float interval = payOsClient != null ? Mathf.Max(1.5f, payOsClient.pollIntervalSeconds) : 3f;
            while (topUpModalRoot != null && topUpModalRoot.activeInHierarchy && activePayOsOrder != null && !activePayOsOrder.isDemoOrder)
            {
                float wait = 0f;
                while (wait < interval)
                {
                    wait += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    yield return null;
                }

                if (payOsClient == null || pendingTopUpPackage == null) yield break;

                bool finishedCheck = false;
                string latestStatus = "PENDING";
                payOsClient.CheckOrderStatus(
                    orderCode,
                    onStatus: (st) => { latestStatus = st; finishedCheck = true; },
                    onError: (_) => { finishedCheck = true; }
                );

                while (!finishedCheck) yield return null;

                if (latestStatus == "PAID" && pendingTopUpPackage != null)
                {
                    CompleteTopUpTransaction(pendingTopUpPackage, pendingTxCode);
                    yield break;
                }
                if (latestStatus == "CANCELLED" || latestStatus == "EXPIRED")
                {
                    uiMotion?.ShowToast("Đơn thanh toán payOS đã hủy/hết hạn.", new Color(0.76f, 0.18f, 0.24f, 0.96f));
                    CloseTopUpModal(immediate: true);
                    yield break;
                }
            }
        }

        private IEnumerator ProcessDemoTopUpRoutine(TopUpPackage pkg, string txCode)
        {
            isProcessingPayment = true;
            RefreshTopUpModalContent();

            float elapsed = 0f;
            while (elapsed < 0.65f)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                yield return null;
            }

            isProcessingPayment = false;
            paymentRoutine = null;
            CompleteTopUpTransaction(pkg, txCode);
        }

        private void CompleteTopUpTransaction(TopUpPackage pkg, string txCode)
        {
            if (pkg == null) return;
            StopTopUpCoroutines();
            int totalGold = pkg.GetTotalCoins();

            bool recorded = WalletManager.EnsureInstance().RecordTopUpGold(
                totalGold,
                txCode,
                pkg.packageName,
                pkg.priceVnd,
                out string errMsg,
                source: WalletTxSources.Game
            );

            if (!recorded)
            {
                uiMotion?.ShowToast($"⚠ {errMsg}", new Color(0.84f, 0.44f, 0.12f, 0.96f));
                CloseTopUpModal(immediate: true);
                return;
            }

            pkg.MarkPurchased();
            GameAudioManager.PlayItemPickup();

            if (topUpModalRoot != null) topUpModalRoot.SetActive(false);
            pendingTopUpPackage = null;
            activePayOsOrder = null;
            orderCreateError = null;

            uiMotion?.PunchCoinBadge(coinBadgeRect);
            uiMotion?.PunchDetailIcon(detailIconBoxRect);
            uiMotion?.ShowToast($"NẠP THÀNH CÔNG +{totalGold:N0} ĐỒNG VÀNG! ({txCode})", new Color(0.08f, 0.58f, 0.36f, 0.98f));
            RefreshAll();
        }

        private void SetEmptyState(bool showEmpty, string message)
        {
            if (emptyListNotice != null) emptyListNotice.SetActive(showEmpty);
            if (emptyListText != null) emptyListText.text = message;
        }

        private void SetDetailEmpty()
        {
            if (detailContentRoot != null) detailContentRoot.SetActive(false);
        }
    }
}
