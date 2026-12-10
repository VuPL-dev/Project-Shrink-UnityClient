using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Shop
{
    public enum WalletUiTab
    {
        Exchange = 0,     // Quy đổi Vàng -> Xu
        GoldHistory = 1,  // Lịch sử giao dịch bằng Vàng
        CoinHistory = 2   // Lịch sử giao dịch bằng Xu
    }

    /// <summary>
    /// Giao diện Ví (Wallet):
    /// - Tab 1: Quy đổi Đồng Vàng -> Xu (kiểm soát số dư, xem trước trước/sau, chống âm & trùng lặp).
    /// - Tab 2: Lịch sử giao dịch bằng VÀNG (Nạp tiền, Mua Shop VIP, Quy đổi sang Xu).
    /// - Tab 3: Lịch sử giao dịch bằng XU (Nhận từ quy đổi Vàng, Nhặt/Quái, Mua Shop Thường, Bán đồ).
    /// Mở nhanh bằng phím [K], từ hộp thoại NPC hoặc từ nút trong Túi Đồ [B].
    /// </summary>
    public class WalletHistoryAndExchangeUI : MonoBehaviour
    {
        public static WalletHistoryAndExchangeUI Instance { get; private set; }
        public static bool IsWalletOpen => Instance != null && Instance.isOpen;

        [Header("Phím Tắt Mở Ví & Lịch Sử")]
        public KeyCode toggleWalletKey = KeyCode.K;

        private bool isOpen;
        private WalletUiTab activeTab = WalletUiTab.Exchange;
        private int exchangeGoldAmount = 10;
        private string exchangeInputText = "10";
        private string goldTypeFilter = "";
        private string goldSourceFilter = "";
        private string coinTypeFilter = "";
        private string statusBannerText = "";
        private Color statusBannerColor = Color.white;
        private float lastActionTime = -10f;
        private Vector2 historyScrollPos = Vector2.zero;

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_subStyle;
        private static GUIStyle s_bigValStyle;
        private static GUIStyle s_tabBtnStyle;
        private static GUIStyle s_actionBtnStyle;
        private static GUIStyle s_cellLeftStyle;
        private static GUIStyle s_cellCenterStyle;
        private static GUIStyle s_cellRightStyle;
        private static GUIStyle s_colHeaderStyle;
        private static GUIStyle s_inputStyle;
        private static GUIStyle s_centerMutedStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (isOpen) CloseWallet(playSound: false);
        }

        private void Update()
        {
            if (IsLoginScene()) return;
            if (PlayerHealth.IsPoisonGameOver || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive))
            {
                if (isOpen) CloseWallet(playSound: false);
                return;
            }

            if (isOpen && InputCompat.GetKeyDown(KeyCode.Escape))
            {
                CloseWallet(playSound: true);
                return;
            }

            if (Map1QuestManager.ActiveTutorialStepLock < 0 && InputCompat.GetKeyDown(toggleWalletKey))
            {
                if (isOpen)
                {
                    if (GUIUtility.keyboardControl == 0)
                    {
                        CloseWallet(playSound: true);
                    }
                }
                else if (CanOpenFromHotkey())
                {
                    OpenWallet(WalletUiTab.Exchange);
                }
            }
        }

        private static bool IsLoginScene()
        {
            return string.Equals(SceneManager.GetActiveScene().name, "login", StringComparison.OrdinalIgnoreCase);
        }

        private bool CanOpenFromHotkey()
        {
            if (PlayerHealth.IsPoisonGameOver) return false;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return false;
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen) return false;
            if (ShopNpcInteractable.IsAnyDialogueOpen) return false;
            if (PlayerController.IsInputLockedByUI) return false;
            return true;
        }

        public static void OpenWallet(WalletUiTab startTab = WalletUiTab.Exchange)
        {
            WalletManager.EnsureInstance();
            if (Instance == null) return;
            Instance.OpenInternal(startTab);
        }

        public static void CloseWalletStatic(bool playSound = true)
        {
            if (Instance != null) Instance.CloseWallet(playSound);
        }

        private void OpenInternal(WalletUiTab startTab)
        {
            if (IsLoginScene()) return;
            if (PlayerHealth.IsPoisonGameOver) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;

            if (ShopNpcInteractable.ActiveDialogueNpc != null)
            {
                ShopNpcInteractable.ActiveDialogueNpc.CloseDialogue(playSound: false, unlockInput: false);
            }
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen)
            {
                ShopManager.Instance.CloseShop(playSound: false);
            }
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen)
            {
                InventoryManager.Instance.CloseAllWindows();
            }

            WalletManager.EnsureInstance().EnsureLedgerLoadedForCurrentAccount();

            isOpen = true;
            activeTab = startTab;
            historyScrollPos = Vector2.zero;
            statusBannerText = "";

            int defaultAmt = PlayerHealth.Gold >= 10 ? 10 : Mathf.Max(1, PlayerHealth.Gold);
            SetExchangeAmount(defaultAmt);

            PlayerController.IsInputLockedByUI = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameAudioManager.PlayUiOpen();
        }

        public void CloseWallet(bool playSound = true)
        {
            if (!isOpen) return;
            isOpen = false;

            bool endingActive = EndingManager.Instance != null && EndingManager.Instance.IsEndingActive;
            bool shopOpen = ShopManager.Instance != null && ShopManager.Instance.IsShopOpen;
            bool invOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
            if (!endingActive && !PlayerHealth.IsPoisonGameOver && !shopOpen && !invOpen && !ShopNpcInteractable.IsAnyDialogueOpen)
            {
                PlayerController.IsInputLockedByUI = false;
            }

            if (playSound) GameAudioManager.PlayUiClose();
        }

        private void SetExchangeAmount(int value)
        {
            exchangeGoldAmount = Mathf.Max(0, value);
            exchangeInputText = exchangeGoldAmount.ToString();
        }

        private static void EnsureStyles()
        {
            if (s_titleStyle != null) return;

            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_titleStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_subStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            s_subStyle.normal.textColor = GameHudTheme.TextMuted;

            s_bigValStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_bigValStyle.normal.textColor = Color.white;

            s_tabBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_tabBtnStyle.normal.textColor = Color.white;

            s_actionBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_actionBtnStyle.normal.textColor = Color.white;

            s_colHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_colHeaderStyle.normal.textColor = GameHudTheme.AccentCyan;

            s_cellLeftStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
            s_cellLeftStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_cellCenterStyle = new GUIStyle(s_cellLeftStyle)
            {
                alignment = TextAnchor.MiddleCenter
            };

            s_cellRightStyle = new GUIStyle(s_cellLeftStyle)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };

            s_inputStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            s_centerMutedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                wordWrap = true,
                alignment = TextAnchor.MiddleCenter
            };
            s_centerMutedStyle.normal.textColor = GameHudTheme.TextMuted;
        }

        private void OnGUI()
        {
            if (!isOpen) return;
            if (IsLoginScene() || PlayerHealth.IsPoisonGameOver) return;

            EnsureStyles();
            WalletManager mgr = WalletManager.EnsureInstance();

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // Nền mờ
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float winW = Mathf.Min(680f, vW - 32f);
            float winH = Mathf.Min(438f, vH - 32f);
            float winX = (vW - winW) * 0.5f;
            float winY = (vH - winH) * 0.5f;

            GameHudTheme.DrawCard(new Rect(winX, winY, winW, winH), GameHudTheme.AccentAmber, 0.97f);

            // Header
            GUI.Label(new Rect(winX + 16f, winY + 10f, winW - 310f, 20f), "💼 VÍ NANO — QUY ĐỔI & LỊCH SỬ GIAO DỊCH", s_titleStyle);
            GUI.Label(new Rect(winX + 16f, winY + 29f, winW - 310f, 16f),
                $"Tài khoản: {(AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null ? AuthManager.Instance.CurrentUser.username : "Khách (Local)")}  •  👑 {PlayerHealth.Gold:N0} Vàng  •  🪙 {PlayerHealth.Coins:N0} Xu",
                s_subStyle);

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.86f, 0.58f, 0.10f, 1f);
            if (GUI.Button(new Rect(winX + winW - 282f, winY + 12f, 92f, 24f), "🌐 Nạp Web", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                GameAudioManager.PlayClick();
                mgr.OpenWebTopUpPage();
                statusBannerText = "🌐 Đã mở Trang Nạp Web! Thanh toán xong quay lại game (hoặc bấm Đồng bộ Ví) để nhận Vàng.";
                statusBannerColor = GameHudTheme.AccentAmber;
            }

            GUI.backgroundColor = new Color(0.14f, 0.44f, 0.64f, 1f);
            if (GUI.Button(new Rect(winX + winW - 184f, winY + 12f, 104f, 24f), "🔄 Đồng bộ Ví", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                GameAudioManager.PlayClick();
                statusBannerText = "Đang đồng bộ Ví & lịch sử giao dịch với Server...";
                statusBannerColor = GameHudTheme.AccentCyan;
                mgr.SyncPendingTransactionsAndPullBalance(msg =>
                {
                    statusBannerText = msg;
                    statusBannerColor = GameHudTheme.AccentEmerald;
                });
            }

            GUI.backgroundColor = GameHudTheme.AccentCrimson;
            if (GUI.Button(new Rect(winX + winW - 74f, winY + 12f, 62f, 24f), "✕ Đóng", s_tabBtnStyle))
            {
                GUI.FocusControl(null);
                CloseWallet(playSound: true);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }
            GUI.backgroundColor = prevBg;

            // Thanh 3 Tab tách biệt
            float tabY = winY + 52f;
            float tabGap = 8f;
            float tabW = (winW - 32f - tabGap * 2f) / 3f;

            DrawTabButton(new Rect(winX + 16f, tabY, tabW, 26f), "💱 QUY ĐỔI VÀNG → XU", WalletUiTab.Exchange, GameHudTheme.AccentEmerald);
            DrawTabButton(new Rect(winX + 16f + (tabW + tabGap), tabY, tabW, 26f), "👑 LỊCH SỬ VÀNG", WalletUiTab.GoldHistory, GameHudTheme.AccentAmber);
            DrawTabButton(new Rect(winX + 16f + (tabW + tabGap) * 2f, tabY, tabW, 26f), "🪙 LỊCH SỬ XU", WalletUiTab.CoinHistory, GameHudTheme.AccentCyan);

            float contentY = tabY + 34f;
            float contentH = winH - (contentY - winY) - 14f;

            if (activeTab == WalletUiTab.Exchange)
            {
                DrawExchangeTab(mgr, winX + 16f, contentY, winW - 32f, contentH);
            }
            else if (activeTab == WalletUiTab.GoldHistory)
            {
                DrawHistoryTab(mgr, WalletCurrencyType.Gold, winX + 16f, contentY, winW - 32f, contentH);
            }
            else
            {
                DrawHistoryTab(mgr, WalletCurrencyType.Coins, winX + 16f, contentY, winW - 32f, contentH);
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawTabButton(Rect rect, string label, WalletUiTab tab, Color activeColor)
        {
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = activeTab == tab ? activeColor : new Color(0.18f, 0.23f, 0.30f, 1f);
            if (GUI.Button(rect, label, s_tabBtnStyle))
            {
                GUI.FocusControl(null);
                if (activeTab != tab)
                {
                    activeTab = tab;
                    historyScrollPos = Vector2.zero;
                    GameAudioManager.PlayClick();
                }
            }
            GUI.backgroundColor = prev;
        }

        // =====================================================================
        // TAB 1: QUY ĐỔI VÀNG -> XU
        // =====================================================================
        private void DrawExchangeTab(WalletManager mgr, float x, float y, float w, float h)
        {
            int rate = Mathf.Max(1, mgr.goldToCoinsRate);
            int curGold = PlayerHealth.Gold;
            int curCoins = PlayerHealth.Coins;

            // 2 thẻ số dư hiện tại
            float cardW = (w - 12f) * 0.5f;
            float cardH = 62f;

            GameHudTheme.DrawCard(new Rect(x, y, cardW, cardH), GameHudTheme.AccentAmber, 0.90f);
            GUI.Label(new Rect(x + 12f, y + 6f, cardW - 24f, 16f), "👑 SỐ DƯ ĐỒNG VÀNG (VIP / NẠP TIỀN)", s_subStyle);
            s_bigValStyle.normal.textColor = GameHudTheme.AccentAmber;
            GUI.Label(new Rect(x + 12f, y + 24f, cardW - 24f, 28f), $"{curGold:N0} ĐỒNG VÀNG", s_bigValStyle);

            float rightCardX = x + cardW + 12f;
            GameHudTheme.DrawCard(new Rect(rightCardX, y, cardW, cardH), GameHudTheme.AccentCyan, 0.90f);
            GUI.Label(new Rect(rightCardX + 12f, y + 6f, cardW - 24f, 16f), "🪙 SỐ DƯ XU NANO (SHOP THƯỜNG)", s_subStyle);
            s_bigValStyle.normal.textColor = GameHudTheme.AccentCyan;
            GUI.Label(new Rect(rightCardX + 12f, y + 24f, cardW - 24f, 28f), $"{curCoins:N0} XU", s_bigValStyle);

            // Khung quy đổi chính
            float panelY = y + cardH + 12f;
            float panelH = h - cardH - 12f;
            GameHudTheme.DrawCard(new Rect(x, panelY, w, panelH), GameHudTheme.AccentEmerald, 0.86f);

            GUI.Label(new Rect(x + 14f, panelY + 10f, w - 28f, 20f),
                $"💱 QUY ĐỔI ĐỒNG VÀNG → XU   (Tỷ giá cố định: 1 Đồng Vàng = {rate:N0} Xu)", s_titleStyle);

            // Các mốc chọn nhanh
            float presetY = panelY + 38f;
            int[] presets = { 10, 25, 50, 100 };
            float presetGap = 8f;
            float presetW = (w - 28f - presetGap * 4f) / 5f;
            Color prevBg = GUI.backgroundColor;

            for (int i = 0; i < presets.Length; i++)
            {
                int amt = presets[i];
                GUI.backgroundColor = exchangeGoldAmount == amt ? GameHudTheme.AccentAmber : new Color(0.18f, 0.24f, 0.32f, 1f);
                if (GUI.Button(new Rect(x + 14f + i * (presetW + presetGap), presetY, presetW, 28f),
                    $"{amt} Vàng\n→ {amt * rate:N0} Xu", GameHudTheme.PillBtnStyle))
                {
                    GUI.FocusControl(null);
                    SetExchangeAmount(amt);
                    GameAudioManager.PlayClick();
                }
            }

            GUI.backgroundColor = new Color(0.24f, 0.32f, 0.42f, 1f);
            if (GUI.Button(new Rect(x + 14f + 4f * (presetW + presetGap), presetY, presetW, 28f), "Tất cả\nVàng", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                SetExchangeAmount(Mathf.Max(0, curGold));
                GameAudioManager.PlayClick();
            }
            GUI.backgroundColor = prevBg;

            // Bộ nhập số lượng tùy chỉnh
            float inputY = presetY + 38f;
            GUI.Label(new Rect(x + 14f, inputY + 4f, 145f, 22f), "Số Đồng Vàng muốn đổi:", s_cellLeftStyle);

            float ctrlX = x + 164f;
            if (GUI.Button(new Rect(ctrlX, inputY, 38f, 28f), "-10", s_tabBtnStyle)) { GUI.FocusControl(null); SetExchangeAmount(exchangeGoldAmount - 10); }
            if (GUI.Button(new Rect(ctrlX + 42f, inputY, 32f, 28f), "-1", s_tabBtnStyle)) { GUI.FocusControl(null); SetExchangeAmount(exchangeGoldAmount - 1); }

            string edited = GUI.TextField(new Rect(ctrlX + 78f, inputY, 92f, 28f), exchangeInputText, 7, s_inputStyle);
            if (edited != exchangeInputText)
            {
                System.Text.StringBuilder digits = new System.Text.StringBuilder(edited.Length);
                for (int c = 0; c < edited.Length; c++)
                {
                    if (char.IsDigit(edited[c])) digits.Append(edited[c]);
                }
                string cleanDigits = digits.ToString();
                exchangeInputText = cleanDigits;
                if (int.TryParse(cleanDigits, out int parsed)) exchangeGoldAmount = Mathf.Max(0, parsed);
                else exchangeGoldAmount = 0;
            }

            if (GUI.Button(new Rect(ctrlX + 174f, inputY, 32f, 28f), "+1", s_tabBtnStyle)) { GUI.FocusControl(null); SetExchangeAmount(exchangeGoldAmount + 1); }
            if (GUI.Button(new Rect(ctrlX + 210f, inputY, 38f, 28f), "+10", s_tabBtnStyle)) { GUI.FocusControl(null); SetExchangeAmount(exchangeGoldAmount + 10); }

            // Khung xem trước biến động ví
            long previewCoinsLong = (long)exchangeGoldAmount * rate;
            bool canExchange = exchangeGoldAmount > 0 && exchangeGoldAmount <= curGold && previewCoinsLong > 0 && (long)curCoins + previewCoinsLong <= int.MaxValue;

            float previewY = inputY + 38f;
            GameHudTheme.DrawCard(new Rect(x + 14f, previewY, w - 28f, 54f), new Color(0.24f, 0.86f, 0.98f, 0.7f), 0.70f);
            GUI.Label(new Rect(x + 24f, previewY + 6f, w - 48f, 18f),
                $"👑 Vàng sau quy đổi:  {curGold:N0}  →  {Mathf.Max(0, curGold - exchangeGoldAmount):N0} Vàng   (-{exchangeGoldAmount:N0} Vàng)",
                s_cellLeftStyle);
            GUI.Label(new Rect(x + 24f, previewY + 28f, w - 48f, 18f),
                $"🪙 Xu sau quy đổi:    {curCoins:N0}  →  {(curCoins + previewCoinsLong):N0} Xu   (+{previewCoinsLong:N0} Xu)",
                s_cellLeftStyle);

            // Nút xác nhận quy đổi
            float btnY = previewY + 66f;
            GUI.backgroundColor = canExchange ? GameHudTheme.AccentEmerald : new Color(0.28f, 0.32f, 0.38f, 1f);
            string btnLabel = curGold <= 0
                ? "CHƯA CÓ ĐỒNG VÀNG — HÃY NẠP TẠI SHOP VIP (NPC NAM)"
                : (exchangeGoldAmount <= 0
                    ? "NHẬP SỐ ĐỒNG VÀNG > 0 ĐỂ QUY ĐỔI"
                    : (exchangeGoldAmount > curGold
                        ? $"KHÔNG ĐỦ ĐỒNG VÀNG (CẦN {exchangeGoldAmount:N0}, CÓ {curGold:N0})"
                        : $"⚡ XÁC NHẬN ĐỔI {exchangeGoldAmount:N0} VÀNG → +{previewCoinsLong:N0} XU"));

            if (GUI.Button(new Rect(x + 14f, btnY, w - 28f, 34f), btnLabel, s_actionBtnStyle))
            {
                GUI.FocusControl(null);
                if (Time.unscaledTime - lastActionTime < 0.35f) return;
                lastActionTime = Time.unscaledTime;

                if (mgr.TryExchangeGoldToCoins(exchangeGoldAmount, out int received, out string err))
                {
                    statusBannerText = $"✔ Quy đổi thành công! -{exchangeGoldAmount:N0} Đồng Vàng → +{received:N0} Xu (đã ghi vào 2 sổ lịch sử).";
                    statusBannerColor = GameHudTheme.AccentEmerald;
                }
                else
                {
                    GameAudioManager.PlayPuzzleError();
                    statusBannerText = $"⚠ {err}";
                    statusBannerColor = GameHudTheme.AccentCrimson;
                }
            }
            GUI.backgroundColor = prevBg;

            // Dòng thông báo trạng thái
            if (!string.IsNullOrEmpty(statusBannerText))
            {
                Color prevCol = GUI.contentColor;
                GUI.contentColor = statusBannerColor;
                GUI.Label(new Rect(x + 14f, btnY + 40f, w - 28f, 22f), statusBannerText, s_cellLeftStyle);
                GUI.contentColor = prevCol;
            }
            else
            {
                GUI.Label(new Rect(x + 14f, btnY + 40f, w - 28f, 22f),
                    "🛡 Ví được bảo vệ chống âm tiền & chống trùng lặp mã giao dịch (Idempotency). Mọi biến động đều ghi lịch sử.",
                    s_subStyle);
            }
        }

        // =====================================================================
        // TAB 2 & 3: LỊCH SỬ GIAO DỊCH PHÂN TÁCH (VÀNG / XU)
        // =====================================================================
        private void DrawHistoryTab(WalletManager mgr, WalletCurrencyType currency, float x, float y, float w, float h)
        {
            bool isGold = currency == WalletCurrencyType.Gold;
            string unit = isGold ? "VÀNG" : "XU";
            Color accent = isGold ? GameHudTheme.AccentAmber : GameHudTheme.AccentCyan;

            // Bộ lọc con trong từng tab
            string[] filterLabels = isGold
                ? new[] { "Tất Cả", "Nạp Tiền", "Mua Shop VIP", "Đổi Sang Xu" }
                : new[] { "Tất Cả", "Đổi Từ Vàng", "Nhặt / Quái", "Mua Shop", "Bán Đồ" };
            string[] filterValues = isGold
                ? new[] { "", WalletTxTypes.TopUp, WalletTxTypes.ShopBuy, WalletTxTypes.ExchangeOut }
                : new[] { "", WalletTxTypes.ExchangeIn, WalletTxTypes.Reward, WalletTxTypes.ShopBuy, WalletTxTypes.ShopSell };

            string currentFilter = isGold ? goldTypeFilter : coinTypeFilter;
            float fGap = 6f;
            float fW = (w - fGap * (filterLabels.Length - 1)) / filterLabels.Length;
            Color prevBg = GUI.backgroundColor;

            for (int i = 0; i < filterLabels.Length; i++)
            {
                bool selected = string.Equals(currentFilter, filterValues[i], StringComparison.OrdinalIgnoreCase);
                GUI.backgroundColor = selected ? accent : new Color(0.18f, 0.23f, 0.30f, 1f);
                if (GUI.Button(new Rect(x + i * (fW + fGap), y, fW, 22f), filterLabels[i], GameHudTheme.PillBtnStyle))
                {
                    GUI.FocusControl(null);
                    if (isGold) goldTypeFilter = filterValues[i];
                    else coinTypeFilter = filterValues[i];
                    historyScrollPos = Vector2.zero;
                    GameAudioManager.PlayClick();
                }
            }
            GUI.backgroundColor = prevBg;

            // Thanh lọc nguồn (chỉ cho Tab Vàng: phân biệt rõ 🌐 Nạp Web vs 🎮 Nạp Game)
            float cursorY = y + 26f;
            if (isGold)
            {
                string[] srcLabels = { "Mọi Kênh", "🌐 Nạp trên WEB", "🎮 Nạp trong GAME" };
                string[] srcValues = { "", WalletTxSources.Web, WalletTxSources.Game };
                float sGap = 6f;
                float sW = (w - sGap * (srcLabels.Length - 1)) / srcLabels.Length;

                for (int i = 0; i < srcLabels.Length; i++)
                {
                    bool selected = string.Equals(goldSourceFilter, srcValues[i], StringComparison.OrdinalIgnoreCase);
                    Color activeCol = srcValues[i] == WalletTxSources.Web
                        ? GameHudTheme.AccentCyan
                        : (srcValues[i] == WalletTxSources.Game ? GameHudTheme.AccentAmber : GameHudTheme.AccentEmerald);
                    GUI.backgroundColor = selected ? activeCol : new Color(0.15f, 0.20f, 0.27f, 1f);
                    if (GUI.Button(new Rect(x + i * (sW + sGap), cursorY, sW, 20f), srcLabels[i], GameHudTheme.PillBtnStyle))
                    {
                        GUI.FocusControl(null);
                        goldSourceFilter = srcValues[i];
                        historyScrollPos = Vector2.zero;
                        GameAudioManager.PlayClick();
                    }
                }
                GUI.backgroundColor = prevBg;
                cursorY += 25f;
            }

            // Thanh tổng kết số liệu
            mgr.GetCurrencyTotals(currency, out int totalIn, out int totalOut, out int totalCount);
            float sumY = cursorY + 2f;
            GameHudTheme.DrawCard(new Rect(x, sumY, w, 24f), accent, 0.78f);
            GUI.Label(new Rect(x + 10f, sumY + 3f, w - 20f, 18f),
                $"📊 Tổng cộng ({(isGold ? "VÀNG" : "XU")}):   Tổng vào: +{totalIn:N0} {unit}   •   Tổng chi: -{totalOut:N0} {unit}   •   Số giao dịch: {totalCount}",
                s_cellLeftStyle);

            // Bảng lịch sử
            float tableY = sumY + 28f;
            float tableH = h - (tableY - y);
            GameHudTheme.DrawCard(new Rect(x, tableY, w, tableH), new Color(0.28f, 0.36f, 0.46f, 0.85f), 0.76f);

            // Header cột (có cột KÊNH 🌐 WEB / 🎮 GAME)
            float colTimeW = 82f;
            float colSrcW = 68f;
            float colIdW = 104f;
            float colDeltaW = 78f;
            float colBalW = 72f;
            float colDescW = w - colTimeW - colSrcW - colIdW - colDeltaW - colBalW - 28f;

            GUI.color = new Color(0.08f, 0.13f, 0.20f, 0.96f);
            GUI.DrawTexture(new Rect(x + 2f, tableY + 2f, w - 4f, 22f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float cx = x + 8f;
            GUI.Label(new Rect(cx, tableY + 3f, colTimeW, 20f), "THỜI GIAN", s_colHeaderStyle); cx += colTimeW;
            GUI.Label(new Rect(cx, tableY + 3f, colSrcW, 20f), "KÊNH", s_colHeaderStyle); cx += colSrcW;
            GUI.Label(new Rect(cx, tableY + 3f, colIdW, 20f), "MÃ GD", s_colHeaderStyle); cx += colIdW;
            GUI.Label(new Rect(cx, tableY + 3f, colDescW, 20f), "NỘI DUNG GIAO DỊCH", s_colHeaderStyle); cx += colDescW;
            GUI.Label(new Rect(cx, tableY + 3f, colDeltaW, 20f), "BIẾN ĐỘNG", s_colHeaderStyle); cx += colDeltaW;
            GUI.Label(new Rect(cx, tableY + 3f, colBalW, 20f), "SỐ DƯ SAU", s_colHeaderStyle);

            List<WalletTransactionRecord> list = mgr.GetTransactionsByCurrency(currency, currentFilter, isGold ? goldSourceFilter : null);
            float bodyY = tableY + 26f;
            float bodyH = tableH - 30f;

            if (list.Count == 0)
            {
                string emptyHint = isGold
                    ? "Chưa có giao dịch Đồng Vàng nào.\nHãy nạp tiền tại Shop VIP (NPC Nam), bấm [🌐 Nạp Web] hoặc quy đổi Vàng → Xu."
                    : "Chưa có giao dịch Xu nào.\nHãy diệt quái, quy đổi Vàng → Xu hoặc mua bán tại Shop Thường (NPC Nữ).";
                GUI.Label(new Rect(x + 16f, bodyY + 20f, w - 32f, bodyH - 40f), emptyHint, s_centerMutedStyle);
                return;
            }

            float rowH = 26f;
            float viewH = Mathf.Max(bodyH, list.Count * (rowH + 2f) + 4f);
            historyScrollPos = GUI.BeginScrollView(
                new Rect(x + 4f, bodyY, w - 8f, bodyH),
                historyScrollPos,
                new Rect(0f, 0f, w - 26f, viewH)
            );

            for (int i = 0; i < list.Count; i++)
            {
                WalletTransactionRecord rec = list[i];
                Rect r = new Rect(2f, 2f + i * (rowH + 2f), w - 30f, rowH);

                GUI.color = (i % 2 == 0) ? new Color(0.11f, 0.16f, 0.22f, 0.88f) : new Color(0.08f, 0.12f, 0.18f, 0.88f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;

                float rx = r.x + 4f;
                GUI.Label(new Rect(rx, r.y + 3f, colTimeW - 4f, 20f), rec.displayTime, s_cellLeftStyle); rx += colTimeW;

                string normSrc = WalletTxSources.Normalize(rec.source, rec.txId, rec.description);
                bool isWebSrc = normSrc == WalletTxSources.Web;
                s_cellCenterStyle.normal.textColor = isWebSrc ? GameHudTheme.AccentCyan : GameHudTheme.AccentAmber;
                GUI.Label(new Rect(rx, r.y + 3f, colSrcW - 4f, 20f), isWebSrc ? "🌐 WEB" : "🎮 GAME", s_cellCenterStyle); rx += colSrcW;

                GUI.Label(new Rect(rx, r.y + 3f, colIdW - 4f, 20f), rec.txId, s_cellLeftStyle); rx += colIdW;
                GUI.Label(new Rect(rx, r.y + 3f, colDescW - 4f, 20f), rec.description, s_cellLeftStyle); rx += colDescW;

                s_cellRightStyle.normal.textColor = rec.delta >= 0 ? GameHudTheme.AccentEmerald : GameHudTheme.AccentCrimson;
                string deltaText = rec.delta >= 0 ? $"+{rec.delta:N0} {unit}" : $"{rec.delta:N0} {unit}";
                GUI.Label(new Rect(rx, r.y + 3f, colDeltaW - 6f, 20f), deltaText, s_cellRightStyle); rx += colDeltaW;

                s_cellRightStyle.normal.textColor = accent;
                GUI.Label(new Rect(rx, r.y + 3f, colBalW - 6f, 20f), $"{rec.balanceAfter:N0}", s_cellRightStyle);
            }

            GUI.EndScrollView();
        }
    }
}
