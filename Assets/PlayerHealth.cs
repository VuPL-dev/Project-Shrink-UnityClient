using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Hệ thống Máu, Thanh Độc (0% -> 100%, khởi đầu 10%, đầy 100% thua ngay) & Tiền Tệ (Xu) cho Nhân Vật:
/// - Tối ưu hóa 0 GC Allocation mỗi khung hình (chỉ cập nhật chuỗi khi giá trị thay đổi).
/// - Thanh Độc bắt đầu ở mức 10% khi vào game, giữ xuyên suốt qua các Map, nếu chạm 100% sẽ khóa điều khiển và hiện màn hình Thua Cuộc ngay lập tức.
/// - Tiền tệ (Xu) lưu xuyên suốt hành trình 7 Map, nhận được khi tiêu diệt quái vật, nhặt Đồng Xu Vàng và dùng để mua Ống Máu / Thuốc Giải Độc trong Túi Đồ [B].
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    public static PlayerHealth Instance { get; private set; }
    public static bool IsPoisonGameOver { get; private set; } = false;
    public static bool IsWaitingForRespawn { get; private set; } = false;
    public static bool IsPlayerDownOrGameOver => IsWaitingForRespawn || IsPoisonGameOver;
    public static bool usedAntidote { get; private set; } = false;
    public static bool UsedAntidote => usedAntidote;
    public static event Action<int> OnCoinsChanged;
    public static event Action<int> OnGoldChanged;

    [Header("1. Chỉ Số Máu")]
    public float maxHealth = 100f;
    public float currentHealth = 100f;

    public const float MinPoisonFloor = 25f;
    public const float DefaultPoisonPerRespawn = 25f;

    [Header("2. Thanh Độc Tố (Khởi đầu 25% — Tối đa 3 Mạng: +25% mỗi lần chết — Đầy 100% Thua Ngay)")]
    public float maxPoison = 100f;
    public float startingPoison = 25f;
    public float currentPoison = 25f;
    [Tooltip("Lượng độc cộng dồn mỗi lần chết & hồi sinh tại Checkpoint (25% -> 50% -> 75% -> 100% = Game Over)")]
    public float poisonPerRespawn = 25f;
    public int respawnCount = 0;
    [Tooltip("Tốc độ tăng độc tự động mỗi giây (mặc định 0 — quái không gây thêm độc, chỉ cộng +25% khi chết)")]
    public float passivePoisonPerSecond = 0f;

    [Header("3. Tiền Tệ (Xu Nano & Đồng Vàng VIP)")]
    public int startingCoins = 0;
    public int currentCoins = 0;
    public int startingGold = 0;
    public int currentGold = 0;

    [Header("4. Giao Diện")]
    public bool showHealthUI = true;
    public Image healthFillBar;
    public TextMeshProUGUI healthText;

    [Header("5. Hiệu Ứng Bị Đánh & Hồi Sinh")]
    public Animator animator;
    public float invulnerableDuration = 0.5f;
    [Tooltip("Thời gian bất tử ngắn ngay sau khi bấm [R] hồi sinh để tránh mất mạng liên tiếp bởi cùng bẫy/quái")]
    public float respawnInvulnerableDuration = 1.5f;

    [Header("6. Phím Test Nhanh")]
    [Tooltip("[U]: -15% Độc | [L]: +50 Xu")]
    public bool enableTestKeys = true;

    public float TotalDamageTaken { get; private set; } = 0f;

    // Lưu trạng thái Thanh Độc & Tiền Tệ bền vững theo tài khoản xuyên suốt 7 Map & các phiên chơi
    private const string GoldPrefKeyPrefix = "PLAYER_VIP_GOLD_BALANCE_";
    private const string CoinsPrefKeyPrefix = "PLAYER_NANO_COINS_BALANCE_";
    private const string PaidCoinsPrefKeyPrefix = "PLAYER_PAID_COINS_BALANCE_";
    private const string UsedAntidotePrefKeyPrefix = "PLAYER_USED_GIANT_ANTIDOTE_";
    private static bool s_sessionInitialized = false;
    private static float s_savedPoison = MinPoisonFloor;
    private static int s_savedRespawnCount = 0;
    private static int s_savedCoins = 0;
    private static int s_savedPaidCoins = 0;
    private static int s_savedGold = 0;
    private static string s_loadedWalletAccount = "";
    private static bool s_deathPenaltyAppliedForCurrentGameOver = false;
    private static int s_lastDeathLostFreeCoins = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSessionState()
    {
        s_sessionInitialized = false;
        s_savedPoison = MinPoisonFloor;
        s_savedRespawnCount = 0;
        s_savedCoins = 0;
        s_savedPaidCoins = 0;
        s_savedGold = 0;
        s_loadedWalletAccount = "";
        s_deathPenaltyAppliedForCurrentGameOver = false;
        s_lastDeathLostFreeCoins = 0;
        IsPoisonGameOver = false;
        IsTimeoutGameOver = false;
        IsWaitingForRespawn = false;
        usedAntidote = false;
    }

    public static void SetUsedAntidote(bool value)
    {
        usedAntidote = value;
        string key = UsedAntidotePrefKeyPrefix + GetWalletAccountSuffix();
        PlayerPrefs.SetInt(key, value ? 1 : 0);
        PlayerPrefs.SetInt("PS_USED_ANTIDOTE_GIANT", value ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void LoadUsedAntidoteState()
    {
        string key = UsedAntidotePrefKeyPrefix + GetWalletAccountSuffix();
        if (PlayerPrefs.HasKey(key))
            usedAntidote = PlayerPrefs.GetInt(key, 0) == 1;
        else
            usedAntidote = PlayerPrefs.GetInt("PS_USED_ANTIDOTE_GIANT", 0) == 1;
    }

    public static void ResetRunPoisonState()
    {
        IsPoisonGameOver = false;
        IsTimeoutGameOver = false;
        IsWaitingForRespawn = false;
        SetUsedAntidote(false);
        s_deathPenaltyAppliedForCurrentGameOver = false;
        s_lastDeathLostFreeCoins = 0;
        s_sessionInitialized = true;
        s_savedPoison = MinPoisonFloor;
        s_savedRespawnCount = 0;

        if (Instance != null)
        {
            if (Instance.maxHealth <= 0f) Instance.maxHealth = 100f;
            if (Instance.maxPoison <= 0f) Instance.maxPoison = 100f;
            Instance.startingPoison = MinPoisonFloor;
            Instance.poisonPerRespawn = DefaultPoisonPerRespawn;
            Instance.currentPoison = MinPoisonFloor;
            Instance.respawnCount = 0;
            Instance.currentHealth = Instance.maxHealth;
            Instance.displayedFill = 1f;
            Instance.displayedPoisonFill = Mathf.Clamp01(Instance.currentPoison / Instance.maxPoison);
            Instance.isInvulnerable = false;
        }
    }

    private static string GetWalletAccountSuffix()
    {
        if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.CurrentUser.id))
        {
            return AuthManager.Instance.CurrentUser.id;
        }
        return "local_guest";
    }

    public static int Coins
    {
        get
        {
            EnsureWalletLoaded(0, 0);
            return Instance != null ? Instance.currentCoins : s_savedCoins;
        }
    }

    public static int Gold
    {
        get
        {
            EnsureWalletLoaded(0, 0);
            return Instance != null ? Instance.currentGold : s_savedGold;
        }
    }

    /// <summary>Số Xu có nguồn gốc từ nạp / quy đổi Vàng (được bảo toàn khi chết vì Độc 100%).</summary>
    public static int PaidCoins
    {
        get
        {
            EnsureWalletLoaded(0, 0);
            int cur = Instance != null ? Instance.currentCoins : s_savedCoins;
            return Mathf.Clamp(s_savedPaidCoins, 0, Mathf.Max(0, cur));
        }
    }

    public static void EnsureWalletLoaded(int defaultStartingCoins, int defaultStartingGold)
    {
        string account = GetWalletAccountSuffix();
        if (string.Equals(s_loadedWalletAccount, account, StringComparison.Ordinal)) return;

        s_loadedWalletAccount = account;
        string goldKey = GoldPrefKeyPrefix + account;
        string coinsKey = CoinsPrefKeyPrefix + account;
        string paidCoinsKey = PaidCoinsPrefKeyPrefix + account;

        // Di chuyển nhẹ nếu người chơi cũ từng lưu ở key cũ không có suffix
        if (!PlayerPrefs.HasKey(goldKey) && PlayerPrefs.HasKey("PLAYER_VIP_GOLD_BALANCE"))
        {
            s_savedGold = Mathf.Max(0, PlayerPrefs.GetInt("PLAYER_VIP_GOLD_BALANCE", Mathf.Max(0, defaultStartingGold)));
            PlayerPrefs.SetInt(goldKey, s_savedGold);
        }
        else
        {
            s_savedGold = Mathf.Max(0, PlayerPrefs.GetInt(goldKey, Mathf.Max(0, defaultStartingGold)));
        }

        s_savedCoins = Mathf.Max(0, PlayerPrefs.GetInt(coinsKey, Mathf.Max(0, defaultStartingCoins)));
        s_savedPaidCoins = Mathf.Clamp(PlayerPrefs.GetInt(paidCoinsKey, 0), 0, s_savedCoins);

        if (Instance != null)
        {
            Instance.currentGold = s_savedGold;
            Instance.currentCoins = s_savedCoins;
        }
    }

    private static void SaveCoinsPref()
    {
        PlayerPrefs.SetInt(CoinsPrefKeyPrefix + GetWalletAccountSuffix(), s_savedCoins);
        PlayerPrefs.Save();
    }

    private static void SavePaidCoinsPref()
    {
        s_savedPaidCoins = Mathf.Clamp(s_savedPaidCoins, 0, Mathf.Max(0, s_savedCoins));
        PlayerPrefs.SetInt(PaidCoinsPrefKeyPrefix + GetWalletAccountSuffix(), s_savedPaidCoins);
        PlayerPrefs.Save();
    }

    private static void SaveGoldPref()
    {
        PlayerPrefs.SetInt(GoldPrefKeyPrefix + GetWalletAccountSuffix(), s_savedGold);
        PlayerPrefs.Save();
    }

    /// <summary>Ghi nhận Xu nạp / quy đổi từ Đồng Vàng để bảo toàn khi chết vì Độc 100%.</summary>
    public static void AddPaidCoins(int amount)
    {
        if (amount <= 0) return;
        EnsureWalletLoaded(0, 0);
        long next = (long)s_savedPaidCoins + amount;
        int curMax = Instance != null ? Instance.currentCoins : s_savedCoins;
        s_savedPaidCoins = (int)Math.Min(Math.Max(0, curMax), Math.Min(int.MaxValue, next));
        SavePaidCoinsPref();
    }

    private bool isInvulnerable = false;
    private float displayedFill = 1f;
    private float displayedPoisonFill = 0.25f;

    // Cache GUIStyle và chuỗi chữ để tối ưu 0% rác bộ nhớ (Zero GC Allocation) mỗi khung hình
    private static GUIStyle cachedHpTextStyle;
    private static GUIStyle cachedHpShadowStyle;
    private static GUIStyle cachedSubHintStyle;
    private static GUIStyle cachedCoinStyle;
    private static GUIStyle cachedCoinHintStyle;
    private static GUIStyle cachedGoTitleStyle;
    private static GUIStyle cachedGoSubStyle;
    private static GUIStyle cachedGoBtnStyle;

    private int lastCachedCurHp = -1;
    private int lastCachedMaxHp = -1;
    private string cachedHpString = "HP  100 / 100";

    private int lastCachedPoisonPct = -1;
    private int lastCachedRemainingLives = -1;
    private bool lastCachedAntidoteState = false;
    private string cachedPoisonString = "☠ ĐỘC TỐ  25% / 100%  (3 MẠNG)";

    private int lastCachedCoins = -1;
    private int lastCachedGold = -1;
    private string cachedCoinString = "🪙 0 XU  •  👑 0 VÀNG";

    public bool IsDead => currentHealth <= 0f || IsWaitingForRespawn || IsPoisonGameOver;

    public int GetRemainingLives()
    {
        if (IsPoisonGameOver || currentPoison >= maxPoison - 0.001f) return 0;
        if (usedAntidote) return 3;
        float step = poisonPerRespawn > 0.01f ? poisonPerRespawn : DefaultPoisonPerRespawn;
        return Mathf.Clamp(Mathf.CeilToInt((maxPoison - currentPoison - 0.001f) / step), 1, 3);
    }

    void Awake()
    {
        if (!enabled) return;

        bool existingIsCarried = (Instance != null && Instance != this && Instance.gameObject.scene.name == "DontDestroyOnLoad");
        if (!existingIsCarried)
        {
            Instance = this;
        }

        if (maxHealth <= 0f) maxHealth = 100f;
        if (maxPoison <= 0f) maxPoison = 100f;
        startingPoison = MinPoisonFloor;
        poisonPerRespawn = DefaultPoisonPerRespawn;

        currentHealth = maxHealth;
        displayedFill = 1f;
        isInvulnerable = false;

        if (!s_sessionInitialized)
        {
            s_sessionInitialized = true;
            s_savedPoison = Mathf.Clamp(startingPoison, MinPoisonFloor, maxPoison);
            s_savedRespawnCount = 0;
        }

        EnsureWalletLoaded(startingCoins, startingGold);
        LoadUsedAntidoteState();
        if (usedAntidote)
        {
            s_savedPoison = 0f;
            currentPoison = 0f;
        }
        else
        {
            currentPoison = Mathf.Clamp(s_savedPoison, MinPoisonFloor, maxPoison);
        }
        respawnCount = Mathf.Max(0, s_savedRespawnCount);
        currentCoins = Mathf.Max(0, s_savedCoins);
        currentGold = Mathf.Max(0, s_savedGold);
        displayedPoisonFill = Mathf.Clamp01(currentPoison / maxPoison);
    }

    void OnEnable()
    {
        bool existingIsCarried = (Instance != null && Instance != this && Instance.gameObject.scene.name == "DontDestroyOnLoad");
        if (!existingIsCarried)
        {
            Instance = this;
        }

        if (maxHealth <= 0f) maxHealth = 100f;
        if (maxPoison <= 0f) maxPoison = 100f;
        startingPoison = MinPoisonFloor;
        poisonPerRespawn = DefaultPoisonPerRespawn;
        if (currentHealth <= 0f && !IsPoisonGameOver && !IsWaitingForRespawn) currentHealth = maxHealth;

        if (!s_sessionInitialized)
        {
            s_sessionInitialized = true;
            s_savedPoison = Mathf.Clamp(startingPoison, MinPoisonFloor, maxPoison);
            s_savedRespawnCount = 0;
        }

        EnsureWalletLoaded(startingCoins, startingGold);
        LoadUsedAntidoteState();
        if (usedAntidote)
        {
            s_savedPoison = 0f;
            currentPoison = 0f;
        }
        else
        {
            currentPoison = Mathf.Clamp(s_savedPoison, MinPoisonFloor, maxPoison);
        }
        respawnCount = Mathf.Max(0, s_savedRespawnCount);
        currentCoins = Mathf.Max(0, s_savedCoins);
        currentGold = Mathf.Max(0, s_savedGold);

        displayedFill = Mathf.Clamp01(currentHealth / maxHealth);
        displayedPoisonFill = Mathf.Clamp01(currentPoison / maxPoison);
        isInvulnerable = false;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            PlayerHealth other = FindAnyObjectByType<PlayerHealth>();
            Instance = (other != null && other != this && other.enabled) ? other : null;
        }
    }

    void Start()
    {
        if (maxHealth <= 0f) maxHealth = 100f;
        if (maxPoison <= 0f) maxPoison = 100f;
        startingPoison = MinPoisonFloor;
        poisonPerRespawn = DefaultPoisonPerRespawn;
        if (!IsPoisonGameOver && !IsWaitingForRespawn)
        {
            currentHealth = maxHealth;
            displayedFill = 1f;
        }
        EnsureWalletLoaded(startingCoins, startingGold);
        LoadUsedAntidoteState();
        if (usedAntidote)
        {
            s_savedPoison = 0f;
            currentPoison = 0f;
        }
        else
        {
            currentPoison = Mathf.Clamp(s_savedPoison, MinPoisonFloor, maxPoison);
        }
        respawnCount = Mathf.Max(0, s_savedRespawnCount);
        currentCoins = Mathf.Max(0, s_savedCoins);
        currentGold = Mathf.Max(0, s_savedGold);
        displayedPoisonFill = Mathf.Clamp01(currentPoison / maxPoison);
        showHealthUI = true;

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        UpdateHealthUI(true);
    }

    void Update()
    {
        if (maxHealth <= 0f) maxHealth = 100f;
        if (maxPoison <= 0f) maxPoison = 100f;

        // Nếu độc đạt 100% (kể cả khi chỉnh trực tiếp trong Inspector để test) -> Hiện màn hình Thua ngay lập tức
        if (!IsPoisonGameOver && currentPoison >= maxPoison - 0.001f && !(EndingManager.Instance != null && EndingManager.Instance.IsEndingActive))
        {
            currentPoison = maxPoison;
            s_savedPoison = maxPoison;
            displayedPoisonFill = 1f;
            TriggerPoisonGameOver();
            return;
        }

        // Xử lý phím tắt [R] khi đã Thua Cuộc (hết mạng, Độc 100%) -> Chơi lại từ đầu (Map 1)
        if (IsPoisonGameOver)
        {
            if (InputCompat.GetKeyDown(KeyCode.R) && !ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen)
            {
                RestartFromMap1AfterGameOver();
            }
            return;
        }

        // Xử lý phím tắt [R] khi nhân vật đang gục chết chờ Hồi Sinh (vẫn còn mạng, Độc < 100%)
        if (IsWaitingForRespawn)
        {
            float pendingTargetPoison = Mathf.Clamp01(currentPoison / maxPoison);
            if (Mathf.Abs(displayedPoisonFill - pendingTargetPoison) > 0.0005f)
                displayedPoisonFill = Mathf.Lerp(displayedPoisonFill, pendingTargetPoison, 10f * Time.deltaTime);
            else
                displayedPoisonFill = pendingTargetPoison;

            if (InputCompat.GetKeyDown(KeyCode.R))
            {
                PerformManualRespawn();
            }
            return;
        }

        // Tăng độc tự động theo thời gian (nếu bật passivePoisonPerSecond > 0)
        if (passivePoisonPerSecond > 0f && !PlayerController.IsInputLockedByUI && Map1QuestManager.ActiveTutorialStepLock < 0)
        {
            AddPoison(passivePoisonPerSecond * Time.deltaTime);
            if (IsPoisonGameOver) return;
        }

        // Phím Test nhanh trong lúc chơi (Bỏ phím P để tránh trùng với nút bật/tắt Nhiệm Vụ Web [P])
        if (enableTestKeys && !PlayerController.IsInputLockedByUI && Map1QuestManager.ActiveTutorialStepLock < 0)
        {
            if (InputCompat.GetKeyDown(KeyCode.U))
            {
                if (usedAntidote)
                {
                    ItemPickup.ShowToast("✨ Bạn đã uống Thuốc Giải Độc Hóa Lớn (0% Độc tố)!");
                }
                else if (currentPoison <= MinPoisonFloor + 0.001f)
                {
                    ItemPickup.ShowToast($"🧪 Độc tố đang ở mức nền tối thiểu {Mathf.RoundToInt(MinPoisonFloor)}%, không thể giảm thêm!");
                }
                else
                {
                    ReducePoison(25f);
                    ItemPickup.ShowToast($"🧪 Đã giảm Độc tố (Còn: {Mathf.RoundToInt(currentPoison)}% / 100% • {GetRemainingLives()} mạng)");
                }
            }
            else if (InputCompat.GetKeyDown(KeyCode.L))
            {
                AddCoins(50, showToast: true, recordRewardHistory: true, rewardSource: "Nhận Xu phím test nhanh [L]", sourceCategory: "ADMIN_ADJUST");
            }
        }

        float targetHp = Mathf.Clamp01(currentHealth / maxHealth);
        if (Mathf.Abs(displayedFill - targetHp) > 0.0005f)
            displayedFill = Mathf.Lerp(displayedFill, targetHp, 12f * Time.deltaTime);
        else
            displayedFill = targetHp;

        float targetPoison = Mathf.Clamp01(currentPoison / maxPoison);
        if (Mathf.Abs(displayedPoisonFill - targetPoison) > 0.0005f)
            displayedPoisonFill = Mathf.Lerp(displayedPoisonFill, targetPoison, 10f * Time.deltaTime);
        else
            displayedPoisonFill = targetPoison;
    }

    // =========================================================================
    // API TIỀN TỆ (XU)
    // =========================================================================
    public static void AddCoins(int amount, bool showToast = false, bool recordRewardHistory = true, string rewardSource = null, string sourceCategory = null)
    {
        if (amount <= 0) return;

        EnsureWalletLoaded(0, 0);
        int before = Instance != null ? Instance.currentCoins : s_savedCoins;
        long nextLong = (long)before + amount;
        s_savedCoins = nextLong > int.MaxValue ? int.MaxValue : Mathf.Max(0, (int)nextLong);
        SaveCoinsPref();
        if (Instance != null)
        {
            Instance.currentCoins = s_savedCoins;
        }

        OnCoinsChanged?.Invoke(s_savedCoins);

        if (recordRewardHistory && Application.isPlaying)
        {
            ProjectShrink.Shop.WalletManager.EnsureInstance().RecordExternalCoinReward(amount, before, s_savedCoins, rewardSource, sourceCategory);
        }

        if (showToast)
        {
            ItemPickup.ShowToast($"🪙 +{amount} Xu! (Tổng tiền: {s_savedCoins} Xu)");
        }
    }

    public static bool TrySpendCoins(int cost)
    {
        if (cost <= 0) return true;
        EnsureWalletLoaded(0, 0);
        int available = Instance != null ? Instance.currentCoins : s_savedCoins;
        if (available < cost) return false;

        s_savedCoins = available - cost;
        // Ưu tiên tiêu Xu thường (đánh quái/nhặt) trước; chỉ trừ Xu nạp nếu tổng Xu còn lại nhỏ hơn Xu nạp
        if (s_savedPaidCoins > s_savedCoins)
        {
            s_savedPaidCoins = s_savedCoins;
            SavePaidCoinsPref();
        }
        SaveCoinsPref();
        if (Instance != null)
        {
            Instance.currentCoins = s_savedCoins;
        }

        OnCoinsChanged?.Invoke(s_savedCoins);
        return true;
    }

    public static void SetCoinsFromServer(int amount, bool showToast = false, string customToast = null)
    {
        EnsureWalletLoaded(0, 0);
        int clamped = Mathf.Max(0, amount);
        if (s_savedCoins == clamped && (Instance == null || Instance.currentCoins == clamped)) return;

        s_savedCoins = clamped;
        if (s_savedPaidCoins > s_savedCoins)
        {
            s_savedPaidCoins = s_savedCoins;
            SavePaidCoinsPref();
        }
        SaveCoinsPref();
        if (Instance != null)
        {
            Instance.currentCoins = clamped;
        }

        OnCoinsChanged?.Invoke(s_savedCoins);
        if (showToast)
        {
            ItemPickup.ShowToast(!string.IsNullOrEmpty(customToast)
                ? customToast
                : $"🪙 Số Xu hiện tại: {s_savedCoins} Xu");
        }
    }

    // =========================================================================
    // API TIỀN TỆ VIP (ĐỒNG VÀNG — DÙNG CHO SHOP VIP NPC NAM & NẠP TIỀN)
    // =========================================================================
    public static void AddGold(int amount, bool showToast = false)
    {
        if (amount <= 0) return;

        EnsureWalletLoaded(0, 0);
        long nextLong = (long)s_savedGold + amount;
        s_savedGold = nextLong > int.MaxValue ? int.MaxValue : Mathf.Max(0, (int)nextLong);
        SaveGoldPref();

        if (Instance != null)
        {
            Instance.currentGold = s_savedGold;
        }

        OnGoldChanged?.Invoke(s_savedGold);
        if (showToast)
        {
            ItemPickup.ShowToast($"👑 +{amount:N0} Đồng Vàng! (Tổng: {s_savedGold:N0} Đồng Vàng)");
        }
    }

    public static bool TrySpendGold(int cost)
    {
        if (cost <= 0) return true;
        EnsureWalletLoaded(0, 0);
        int available = Instance != null ? Instance.currentGold : s_savedGold;
        if (available < cost) return false;

        s_savedGold = available - cost;
        SaveGoldPref();

        if (Instance != null)
        {
            Instance.currentGold = s_savedGold;
        }

        OnGoldChanged?.Invoke(s_savedGold);
        return true;
    }

    public static void SetGoldFromServer(int amount, bool showToast = false, string customToast = null)
    {
        EnsureWalletLoaded(0, 0);
        int clamped = Mathf.Max(0, amount);
        if (s_savedGold == clamped && (Instance == null || Instance.currentGold == clamped)) return;

        s_savedGold = clamped;
        SaveGoldPref();
        if (Instance != null)
        {
            Instance.currentGold = clamped;
        }

        OnGoldChanged?.Invoke(s_savedGold);
        if (showToast)
        {
            ItemPickup.ShowToast(!string.IsNullOrEmpty(customToast)
                ? customToast
                : $"👑 Số Đồng Vàng hiện tại: {s_savedGold:N0} Vàng");
        }
    }

    // =========================================================================
    // API THANH ĐỘC TỐ (0% -> 100%, ĐẦY 100% THUA LUÔN)
    // =========================================================================
    public void AddPoison(float amount)
    {
        if (amount <= 0f || IsPoisonGameOver || usedAntidote) return;
        if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;

        currentPoison = Mathf.Clamp(currentPoison + amount, 0f, maxPoison);
        s_savedPoison = currentPoison;

        if (currentPoison >= maxPoison - 0.001f)
        {
            currentPoison = maxPoison;
            s_savedPoison = maxPoison;
            displayedPoisonFill = 1f;
            TriggerPoisonGameOver();
        }
        else if (amount >= 1f && Application.isPlaying)
        {
            GameAudioManager.PlayPoisonWarningAlert(currentPoison);
        }
    }

    public void ReducePoison(float amount, bool playAudio = true)
    {
        if (amount <= 0f || IsPoisonGameOver) return;
        if (usedAntidote)
        {
            currentPoison = 0f;
            s_savedPoison = 0f;
            return;
        }

        // Độc tố không thể giảm thấp hơn mức nền tối thiểu 25%
        if (currentPoison <= MinPoisonFloor + 0.001f)
        {
            currentPoison = MinPoisonFloor;
            s_savedPoison = MinPoisonFloor;
            return;
        }

        if (playAudio) GameAudioManager.PlayHeal();
        currentPoison = Mathf.Clamp(currentPoison - amount, MinPoisonFloor, maxPoison);
        s_savedPoison = currentPoison;
    }

    /// <summary>
    /// Giải sạch 100% độc tố (đưa thanh Độc về 0%, ngắt hoàn toàn trạng thái nhiễm độc).
    /// Dùng khi uống bình Thuốc Giải Độc Hóa Lớn.
    /// </summary>
    public void CureAllPoison(bool playAudio = true)
    {
        IsPoisonGameOver = false;
        passivePoisonPerSecond = 0f;
        currentPoison = 0f;
        s_savedPoison = 0f;
        displayedPoisonFill = 0f;
        lastCachedPoisonPct = -1;
        if (playAudio) GameAudioManager.PlayHeal();
    }

    /// <summary>
    /// Áp dụng hình phạt khi chết vì Độc chạm ngưỡng 100%:
    /// - Giữ nguyên Đồng Vàng (Gold) và số Xu nạp / quy đổi từ Vàng (PaidCoins).
    /// - Xóa sạch Xu thường (đánh quái/nhặt) và toàn bộ vật phẩm/trang bị trong Túi Đồ.
    /// </summary>
    private void ApplyPoisonDeathPenaltyIfNeeded()
    {
        if (s_deathPenaltyAppliedForCurrentGameOver) return;
        s_deathPenaltyAppliedForCurrentGameOver = true;

        EnsureWalletLoaded(startingCoins, startingGold);
        int totalBefore = Instance != null ? Instance.currentCoins : s_savedCoins;
        int keptPaidCoins = Mathf.Clamp(s_savedPaidCoins, 0, Mathf.Max(0, totalBefore));
        s_lastDeathLostFreeCoins = Mathf.Max(0, totalBefore - keptPaidCoins);

        if (s_savedCoins != keptPaidCoins)
        {
            s_savedCoins = keptPaidCoins;
            s_savedPaidCoins = keptPaidCoins;
            SaveCoinsPref();
            SavePaidCoinsPref();
            currentCoins = s_savedCoins;
            OnCoinsChanged?.Invoke(s_savedCoins);
        }

        // Xóa sạch toàn bộ vật phẩm & trang bị đang cầm trên tay / Balo
        InventoryManager.ClearForFullRestart();

        Debug.Log($"☠ [POISON PENALTY] Đã xóa Túi Đồ/Trang Bị & {s_lastDeathLostFreeCoins} Xu thường. Giữ nguyên {keptPaidCoins} Xu nạp & {s_savedGold} Đồng Vàng.");
    }

    public static bool IsTimeoutGameOver { get; private set; } = false;

    public void TriggerTimeoutGameOver()
    {
        if (IsPoisonGameOver) return;

        IsWaitingForRespawn = false;
        IsPoisonGameOver = true;
        IsTimeoutGameOver = true;
        isInvulnerable = false;
        showHealthUI = true;
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.isInventoryOpen = false;
            InventoryManager.Instance.isCraftingOpen = false;
        }

        if (PlayerController.Instance != null)
        {
            PlayerController.Instance.ForceIdleState();
        }

        ApplyPoisonDeathPenaltyIfNeeded();
        ProjectShrink.Ending.RunHistoryManager.FinalizeGameOverRun(currentPoison, currentHealth, maxHealth, isTimeout: true);

        GameAudioManager.PlayGameOverLoseSequence(isTimeout: true);
        Debug.Log("⌛ [GAME OVER] Đồng hồ đếm ngược 7 Map đã chạm 00:00! Hết thời gian giải cứu.");
    }

    public void TriggerPoisonGameOver()
    {
        if (IsPoisonGameOver) return;

        IsWaitingForRespawn = false;
        IsPoisonGameOver = true;
        IsTimeoutGameOver = false;
        isInvulnerable = false;
        showHealthUI = true;
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.isInventoryOpen = false;
            InventoryManager.Instance.isCraftingOpen = false;
        }

        if (PlayerController.Instance != null)
        {
            PlayerController.Instance.ForceIdleState();
        }

        ApplyPoisonDeathPenaltyIfNeeded();
        ProjectShrink.Ending.RunHistoryManager.FinalizeGameOverRun(currentPoison, currentHealth, maxHealth);

        GameAudioManager.PlayGameOverLoseSequence(isTimeout: false);
        Debug.Log("☠ [GAME OVER] Thanh Độc đã đầy 100%! Người chơi đã hết 3 mạng và thua cuộc.");
    }

    public void PerformManualRespawn()
    {
        if (!IsWaitingForRespawn || IsPoisonGameOver) return;

        IsWaitingForRespawn = false;
        PlayerController.IsInputLockedByUI = false;

        respawnCount++;
        s_savedRespawnCount = respawnCount;
        currentHealth = maxHealth;
        displayedFill = 1f;
        UpdateHealthUI(true);

        // Hồi sinh tại tọa độ Checkpoint gần nhất (tiến độ nhiệm vụ, Túi đồ & Xu/Vàng giữ nguyên trạng thái thực tế)
        string cpLabel;
        ProjectShrink.Gameplay.CheckpointManager.TeleportPlayerToCheckpoint(out cpLabel);

        GameAudioManager.PlayPlayerEmergencyRevive();
        StartCoroutine(InvulnerabilityRoutine(Mathf.Max(invulnerableDuration, respawnInvulnerableDuration)));

        int livesLeft = GetRemainingLives();
        ItemPickup.ShowToast($"📍 Đã hồi sinh tại [{cpLabel}]! Độc: {Mathf.RoundToInt(currentPoison)}%/100% • Còn {livesLeft} mạng");
    }

    public void RetryCurrentMapAfterGameOver()
    {
        RestartFromMap1AfterGameOver();
    }

    public void RestartFromMap1AfterGameOver()
    {
        ApplyPoisonDeathPenaltyIfNeeded();

        IsPoisonGameOver = false;
        IsTimeoutGameOver = false;
        IsWaitingForRespawn = false;
        s_deathPenaltyAppliedForCurrentGameOver = false;
        PlayerController.IsInputLockedByUI = false;

        startingPoison = MinPoisonFloor;
        poisonPerRespawn = DefaultPoisonPerRespawn;
        s_savedPoison = MinPoisonFloor;
        s_savedRespawnCount = 0;
        currentPoison = MinPoisonFloor;
        respawnCount = 0;
        SetUsedAntidote(false);

        // Xóa Checkpoint cũ & reset tiến độ chiến dịch về Map 1
        ProjectShrink.Ending.RunHistoryUI.CloseHistory();
        ProjectShrink.Ending.RunHistoryManager.ResetActiveRun();
        ProjectShrink.Gameplay.CheckpointManager.ClearAllCheckpoints();
        ProjectShrink.Campaign.Campaign7MapManager.ResetCampaignProgressForNewRun();

        // Xóa tiến độ hoàn thành cục bộ của lượt chơi cũ để chơi lại từ đầu (Map 1) sạch 100%
        string[] questPrefsToReset =
        {
            "PS_MAP1_QUEST_COMPLETED",
            "QUEST_MAP2_MS_ROOM2_CRAFT_TORCH",
            "QUEST_MAP2_MS_ROOM2_CLEAR_BEETLES",
            "QUEST_MAP2_MS_ROOM2_STOP_FAN",
            "QUEST_MAP2_MS_ROOM2_ENTER_MAP3",
            "QUEST_MAIN_MAP3_COMPLETED",
            "PS_MAP6_QUEST_COMPLETED",
            "PS_MAP7_QUEST_COMPLETED",
            "PS_GAME_COMPLETED",
            "PS_USB_COLLECTED",
            "PS_USED_ANTIDOTE_GIANT"
        };
        for (int i = 0; i < questPrefsToReset.Length; i++)
        {
            if (PlayerPrefs.HasKey(questPrefsToReset[i]))
                PlayerPrefs.DeleteKey(questPrefsToReset[i]);
        }
        PlayerPrefs.Save();

        // Giữ nguyên số dư Ví (Xu & Đồng Vàng) nhất quán với sổ giao dịch khi chơi lại từ Map 1
        EnsureWalletLoaded(startingCoins, startingGold);
        currentCoins = s_savedCoins;
        currentGold = s_savedGold;
        currentHealth = maxHealth;
        displayedFill = 1f;
        displayedPoisonFill = Mathf.Clamp01(currentPoison / maxPoison);
        isInvulnerable = false;

        GameAudioManager.StopResultBgm(0.15f);
        GameAudioManager.PlayClick();

        InventoryManager.ClearForFullRestart();

        PlayerController pc = PlayerController.Instance;
        if (pc != null)
        {
            GameObject rootGo = pc.transform.root != null ? pc.transform.root.gameObject : pc.gameObject;
            PlayerController.SetActiveInstance(null);
            if (Instance == this) Instance = null;
            if (rootGo.scene.name == "DontDestroyOnLoad")
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    SceneManager.MoveGameObjectToScene(rootGo, activeScene);
                }
            }
            rootGo.SetActive(false);
            Destroy(rootGo);
        }

        if (Application.CanStreamedLevelBeLoaded("SampleScene"))
        {
            SceneManager.LoadScene("SampleScene");
        }
        else if (SceneManager.sceneCountInBuildSettings > 0)
        {
            SceneManager.LoadScene(0);
        }
        else
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }

    // =========================================================================
    // GIAO DIỆN HUD & MÀN HÌNH THUA CUỘC (ZERO GC ALLOCATION)
    // =========================================================================
    private static void EnsureStylesInitialized()
    {
        if (cachedHpTextStyle == null)
        {
            cachedHpTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            cachedHpTextStyle.normal.textColor = Color.white;
        }

        if (cachedHpShadowStyle == null)
        {
            cachedHpShadowStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 13
            };
            cachedHpShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.92f);
        }

        if (cachedSubHintStyle == null)
        {
            cachedSubHintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Normal,
                fontSize = 10
            };
            cachedSubHintStyle.normal.textColor = new Color(0.76f, 0.86f, 0.94f, 0.92f);
        }

        if (cachedCoinStyle == null)
        {
            cachedCoinStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                richText = true
            };
            cachedCoinStyle.normal.textColor = new Color(0.88f, 0.92f, 0.98f, 1f);
        }

        if (cachedCoinHintStyle == null)
        {
            cachedCoinHintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Normal,
                fontSize = 9
            };
            cachedCoinHintStyle.normal.textColor = new Color(0.82f, 0.72f, 0.98f, 0.90f);
        }

        if (cachedGoTitleStyle == null)
        {
            cachedGoTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 17
            };
            cachedGoTitleStyle.normal.textColor = new Color(1f, 0.28f, 0.42f, 1f);
        }

        if (cachedGoSubStyle == null)
        {
            cachedGoSubStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true
            };
            cachedGoSubStyle.normal.textColor = new Color(0.92f, 0.88f, 0.98f, 1f);
        }

        if (cachedGoBtnStyle == null)
        {
            cachedGoBtnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 12
            };
            cachedGoBtnStyle.normal.textColor = Color.white;
        }
    }

    void OnGUI()
    {
        if (!gameObject.activeInHierarchy) return;

        bool hideHudForModal =
            (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen)
            || (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen;

        // Khi đang chờ bấm [R] Hồi Sinh hoặc Thua Cuộc do Độc 100%, luôn vẽ nổi trên cùng và nhận Click
        if (IsPoisonGameOver || IsWaitingForRespawn)
        {
            GUI.depth = -200;
        }
        else
        {
            if (!showHealthUI) return;
            if (Event.current.type != EventType.Repaint) return;
            if (hideHudForModal) return;
        }

        EnsureStylesInitialized();

        Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

        if (showHealthUI && !hideHudForModal)
        {
            DrawTopLeftStatusCard();
        }

        if (IsPoisonGameOver && !ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen)
        {
            DrawPoisonGameOverModal(vW, vH);
        }
        else if (IsWaitingForRespawn)
        {
            DrawRespawnPromptModal(vW, vH);
        }

        ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
    }

    private void DrawTopLeftStatusCard()
    {
        float cardX = 12f;
        float cardY = 10f;
        float cardW = 304f;
        float cardH = 92f;

        float actualHpFill = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
        float actualPoisonFill = maxPoison > 0f ? Mathf.Clamp01(currentPoison / maxPoison) : 0f;

        Color hpColor;
        if (actualHpFill > 0.60f)
            hpColor = new Color(0.18f, 0.82f, 0.48f, 1f);
        else if (actualHpFill > 0.30f)
            hpColor = new Color(0.95f, 0.68f, 0.16f, 1f);
        else
        {
            float pulse = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 8f);
            hpColor = new Color(0.94f * pulse, 0.18f, 0.22f, 1f);
        }

        Color poisonColor;
        if (actualPoisonFill >= 0.75f)
        {
            float pPulse = 0.80f + 0.20f * Mathf.Sin(Time.unscaledTime * 9f);
            poisonColor = new Color(0.96f * pPulse, 0.14f, 0.42f, 1f);
        }
        else if (actualPoisonFill >= 0.45f)
        {
            poisonColor = new Color(0.84f, 0.20f, 0.82f, 1f);
        }
        else
        {
            poisonColor = new Color(0.62f, 0.26f, 0.95f, 1f);
        }

        Color cardAccent = actualPoisonFill >= 0.75f ? poisonColor : hpColor;
        ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), cardAccent, 0.90f);

        float barX = cardX + 10f;
        float barW = cardW - 18f;
        float barH = 22f;

        // --- 1. THANH MÁU (HP) ---
        float hpBarY = cardY + 8f;
        GUI.color = new Color(0.12f, 0.16f, 0.22f, 0.96f);
        GUI.DrawTexture(new Rect(barX, hpBarY, barW, barH), Texture2D.whiteTexture);

        float delayedWidth = Mathf.Clamp01(displayedFill) * barW;
        if (delayedWidth > 0.5f)
        {
            GUI.color = new Color(0.98f, 0.62f, 0.18f, 0.85f);
            GUI.DrawTexture(new Rect(barX, hpBarY, delayedWidth, barH), Texture2D.whiteTexture);
        }

        float fillW = actualHpFill * barW;
        if (fillW > 0.5f)
        {
            GUI.color = hpColor;
            GUI.DrawTexture(new Rect(barX, hpBarY, fillW, barH), Texture2D.whiteTexture);

            GUI.color = new Color(1f, 1f, 1f, 0.22f);
            GUI.DrawTexture(new Rect(barX, hpBarY, fillW, barH * 0.38f), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        int curHpInt = Mathf.CeilToInt(currentHealth);
        int maxHpInt = Mathf.CeilToInt(maxHealth);
        if (curHpInt != lastCachedCurHp || maxHpInt != lastCachedMaxHp)
        {
            lastCachedCurHp = curHpInt;
            lastCachedMaxHp = maxHpInt;
            cachedHpString = $"HP  {curHpInt} / {maxHpInt}";
        }
        GUI.Label(new Rect(barX + 1f, hpBarY + 1f, barW, barH), cachedHpString, cachedHpShadowStyle);
        GUI.Label(new Rect(barX, hpBarY, barW, barH), cachedHpString, cachedHpTextStyle);

        // --- 2. THANH ĐỘC TỐ (0% -> 100%, VÀO GAME CÓ SẴN 10%) ---
        float poisonBarY = hpBarY + barH + 5f;
        GUI.color = new Color(0.13f, 0.08f, 0.20f, 0.96f);
        GUI.DrawTexture(new Rect(barX, poisonBarY, barW, barH), Texture2D.whiteTexture);

        float poisonAnimW = Mathf.Clamp01(displayedPoisonFill) * barW;
        if (poisonAnimW > 0.5f)
        {
            GUI.color = poisonColor;
            GUI.DrawTexture(new Rect(barX, poisonBarY, poisonAnimW, barH), Texture2D.whiteTexture);

            GUI.color = new Color(1f, 0.78f, 1f, 0.22f);
            GUI.DrawTexture(new Rect(barX, poisonBarY, poisonAnimW, barH * 0.38f), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        int poisonPctInt = Mathf.Clamp(Mathf.RoundToInt((currentPoison / Mathf.Max(1f, maxPoison)) * 100f), 0, 100);
        int livesLeftInt = GetRemainingLives();
        if (poisonPctInt != lastCachedPoisonPct || livesLeftInt != lastCachedRemainingLives || usedAntidote != lastCachedAntidoteState)
        {
            lastCachedPoisonPct = poisonPctInt;
            lastCachedRemainingLives = livesLeftInt;
            lastCachedAntidoteState = usedAntidote;
            cachedPoisonString = usedAntidote
                ? $"✨ MIỄN ĐỘC  {poisonPctInt}% / 100%  (HÓA LỚN)"
                : $"☠ ĐỘC TỐ  {poisonPctInt}% / 100%  ({livesLeftInt} MẠNG)";
        }
        GUI.Label(new Rect(barX + 1f, poisonBarY + 1f, barW, barH), cachedPoisonString, cachedHpShadowStyle);
        GUI.Label(new Rect(barX, poisonBarY, barW, barH), cachedPoisonString, cachedHpTextStyle);

        // --- 3. DÒNG TIỀN TỆ (XU BẠC & ĐỒNG VÀNG VIP — ĐỒNG BỘ ICON VỚI SHOP) ---
        float coinRowY = poisonBarY + barH + 5f;
        float coinRowH = 22f;
        GUI.color = new Color(0.11f, 0.14f, 0.20f, 0.84f);
        GUI.DrawTexture(new Rect(barX, coinRowY, barW, coinRowH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        int liveCoins = currentCoins;
        int liveGold = currentGold;
        Texture silverTex = ProjectShrink.Shop.ShopItemSlotUI.GetSilverCoinTexture();
        Texture goldTex = ProjectShrink.Shop.ShopItemSlotUI.GetGoldCoinTexture();

        if (silverTex != null && goldTex != null)
        {
            float iconSize = 15f;
            float iconY = coinRowY + (coinRowH - iconSize) * 0.5f;
            float curX = barX + 7f;

            GUI.DrawTexture(new Rect(curX, iconY, iconSize, iconSize), silverTex, ScaleMode.ScaleToFit, true);
            curX += iconSize + 5f;

            string xuLabel = $"<color=#DCE6F5>{liveCoins:N0} XU</color>";
            float xuW = cachedCoinStyle.CalcSize(new GUIContent($"{liveCoins:N0} XU")).x + 4f;
            GUI.Label(new Rect(curX, coinRowY, xuW, coinRowH), xuLabel, cachedCoinStyle);
            curX += xuW + 4f;

            GUI.Label(new Rect(curX, coinRowY, 12f, coinRowH), "<color=#64748B>•</color>", cachedCoinStyle);
            curX += 14f;

            GUI.DrawTexture(new Rect(curX, iconY, iconSize, iconSize), goldTex, ScaleMode.ScaleToFit, true);
            curX += iconSize + 5f;

            string goldLabel = $"<color=#FFD84D>{liveGold:N0} VÀNG</color>";
            float remW = Mathf.Max(40f, (barX + barW - 6f) - curX);
            GUI.Label(new Rect(curX, coinRowY, remW, coinRowH), goldLabel, cachedCoinStyle);
        }
        else
        {
            if (liveCoins != lastCachedCoins || liveGold != lastCachedGold)
            {
                lastCachedCoins = liveCoins;
                lastCachedGold = liveGold;
                cachedCoinString = $"<color=#DCE6F5>⚪ {liveCoins:N0} XU</color>  <color=#64748B>•</color>  <color=#FFD84D>👑 {liveGold:N0} VÀNG</color>";
            }
            GUI.Label(new Rect(barX + 6f, coinRowY, barW - 12f, coinRowH), cachedCoinString, cachedCoinStyle);
        }
    }

    private void DrawRespawnPromptModal(float vW, float vH)
    {
        GUI.color = new Color(0.04f, 0.02f, 0.08f, 0.78f);
        GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float mw = 436f;
        float mh = 224f;
        float mx = (vW - mw) * 0.5f;
        float my = (vH - mh) * 0.5f;

        ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), new Color(1f, 0.58f, 0.18f, 1f), 0.97f);

        GUI.Label(new Rect(mx + 14f, my + 14f, mw - 28f, 28f), "💀 BẠN ĐÃ GỤC NGÃ!", cachedGoTitleStyle);

        int poisonPctInt = Mathf.Clamp(Mathf.RoundToInt((currentPoison / Mathf.Max(1f, maxPoison)) * 100f), 0, 100);
        int livesLeft = GetRemainingLives();
        float pFill = Mathf.Clamp01(currentPoison / Mathf.Max(1f, maxPoison));

        Rect barBg = new Rect(mx + 34f, my + 50f, mw - 68f, 20f);
        GUI.color = new Color(0.15f, 0.08f, 0.20f, 0.98f);
        GUI.DrawTexture(barBg, Texture2D.whiteTexture);
        if (pFill > 0.005f)
        {
            GUI.color = pFill >= 0.80f ? new Color(0.95f, 0.20f, 0.42f, 1f) : new Color(0.76f, 0.24f, 0.92f, 1f);
            GUI.DrawTexture(new Rect(barBg.x, barBg.y, barBg.width * pFill, barBg.height), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
        GUI.Label(
            barBg,
            usedAntidote ? $"✨ ĐÃ GIẢI ĐỘC HOÀN TOÀN:  {poisonPctInt}% / 100%" : $"☠ ĐỘC TỐ ĐÃ TĂNG +25%:  {poisonPctInt}% / 100%",
            cachedHpTextStyle);

        string respawnPlace = ProjectShrink.Gameplay.CheckpointManager.GetCurrentRespawnLabel();
        GUI.Label(
            new Rect(mx + 22f, my + 76f, mw - 44f, 48f),
            $"📍 Hồi sinh tại: {respawnPlace}\nNhiệm vụ, Túi đồ & Xu/Vàng được giữ nguyên. Nếu Độc chạm 100% sẽ thua cuộc!",
            cachedGoSubStyle
        );

        Rect statBox = new Rect(mx + 34f, my + 128f, mw - 68f, 28f);
        GUI.color = new Color(0.12f, 0.10f, 0.18f, 0.95f);
        GUI.DrawTexture(statBox, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(statBox, $"❤️ Số mạng còn lại: {livesLeft} mạng   •   Độc hiện tại: {poisonPctInt}% / 100%", cachedGoSubStyle);

        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.18f, 0.82f, 0.46f, 1f);
        if (GUI.Button(new Rect(mx + 74f, my + mh - 50f, mw - 148f, 36f), "⚡ Bấm [R] Hồi Sinh Tại Checkpoint", cachedGoBtnStyle))
        {
            PerformManualRespawn();
        }
        GUI.backgroundColor = prevBg;
    }

    private void DrawPoisonGameOverModal(float vW, float vH)
    {
        GUI.color = new Color(0.06f, 0.01f, 0.09f, 0.88f);
        GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float mw = 468f;
        float mh = 248f;
        float mx = (vW - mw) * 0.5f;
        float my = (vH - mh) * 0.5f;

        ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), new Color(0.95f, 0.18f, 0.42f, 1f), 0.97f);

        string goTitle = IsTimeoutGameOver
            ? "⌛ HẾT THỜI GIAN (00:00) — THUA CUỘC!"
            : "☠ NHIỄM ĐỘC 100% — THUA CUỘC!";
        GUI.Label(new Rect(mx + 14f, my + 14f, mw - 28f, 28f), goTitle, cachedGoTitleStyle);

        // Thanh Độc 100% / Hết giờ minh họa trực quan trên bảng Game Over
        Rect fullBar = new Rect(mx + 34f, my + 50f, mw - 68f, 20f);
        GUI.color = new Color(0.15f, 0.06f, 0.18f, 0.98f);
        GUI.DrawTexture(fullBar, Texture2D.whiteTexture);
        GUI.color = IsTimeoutGameOver ? new Color(0.95f, 0.45f, 0.14f, 1f) : new Color(0.92f, 0.16f, 0.44f, 1f);
        GUI.DrawTexture(fullBar, Texture2D.whiteTexture);
        GUI.color = Color.white;
        string barText = IsTimeoutGameOver
            ? $"⌛ HẾT GIỜ ĐẾM NGƯỢC (00:00)  •  TỔNG THỜI GIAN: {ProjectShrink.Ending.RunHistoryManager.FormatDuration(ProjectShrink.Ending.RunHistoryManager.ActiveTotalSeconds)}"
            : "☠ HẾT SẠCH 3 MẠNG — ĐỘC TỐ: 100% / 100%";
        GUI.Label(fullBar, barText, cachedHpTextStyle);

        string goDesc = IsTimeoutGameOver
            ? "Đồng hồ đếm ngược 7 Map đã chạm 00:00 trước khi bạn kích hoạt Máy Phục Hồi!\nSố Đồng Vàng & Xu nạp được bảo toàn — bấm [R] để bắt đầu lượt chơi mới từ Map 1."
            : "Thanh độc đã chạm ngưỡng 100%! Toàn bộ vật phẩm/trang bị trong Túi Đồ và Xu thường đã bị xóa.\nSố Đồng Vàng & Xu nạp của bạn được bảo toàn nguyên vẹn — bấm [R] để chơi lại từ Map 1.";
        GUI.Label(
            new Rect(mx + 22f, my + 78f, mw - 44f, 52f),
            goDesc,
            cachedGoSubStyle
        );

        Rect statBox = new Rect(mx + 28f, my + 138f, mw - 56f, 34f);
        GUI.color = new Color(0.12f, 0.10f, 0.18f, 0.95f);
        GUI.DrawTexture(statBox, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(statBox, $"💎 Giữ nguyên: {PaidCoins:N0} Xu nạp  •  {currentGold:N0} Vàng   |   Chơi lại Map 1 (25% Độc • 3 mạng)", cachedGoSubStyle);

        Color prevBg = GUI.backgroundColor;
        float btnY = my + mh - 52f;

        GUI.backgroundColor = new Color(0.20f, 0.68f, 0.92f, 1f);
        if (GUI.Button(new Rect(mx + 26f, btnY, 212f, 36f), "🔄 Chơi Lại Từ Đầu [R]", cachedGoBtnStyle))
        {
            RestartFromMap1AfterGameOver();
        }

        GUI.backgroundColor = new Color(0.56f, 0.36f, 0.84f, 1f);
        if (GUI.Button(new Rect(mx + 248f, btnY, 194f, 36f), "📜 Lịch Sử Lượt Chơi", cachedGoBtnStyle))
        {
            GameAudioManager.PlayUiOpen();
            ProjectShrink.Ending.RunHistoryUI.OpenHistory();
        }

        GUI.backgroundColor = prevBg;
    }

    // =========================================================================
    // API SÁT THƯƠNG, CHỜ BẤM [R] HỒI SINH TẠI CHECKPOINT (+25% ĐỘC / MẠNG) & HỒI MÁU
    // =========================================================================
    public void TakeDamage(float damage)
    {
        if (isInvulnerable || IsWaitingForRespawn || IsPoisonGameOver || PlayerController.IsInputLockedByUI) return;
        if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;

        TotalDamageTaken += Mathf.Max(0f, damage);
        currentHealth = Mathf.Clamp(currentHealth - damage, 0f, maxHealth);
        UpdateHealthUI(false);

        if (currentHealth <= 0f)
        {
            Die();
        }
        else
        {
            bool criticalLow = maxHealth > 0f && (currentHealth / maxHealth) <= 0.30f;
            if (damage > 0f) GameAudioManager.PlayPlayerHurt(criticalLow);
            StartCoroutine(InvulnerabilityRoutine(invulnerableDuration));
        }
    }

    public void Heal(float amount)
    {
        if (IsPoisonGameOver || IsWaitingForRespawn) return;
        if (amount > 0f && currentHealth < maxHealth)
        {
            GameAudioManager.PlayHeal();
        }
        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
        UpdateHealthUI(false);
    }

    public void ResetDamageStats()
    {
        TotalDamageTaken = 0f;
    }

    void Die()
    {
        if (IsPoisonGameOver || IsWaitingForRespawn) return;

        currentHealth = 0f;
        displayedFill = 0f;
        UpdateHealthUI(true);
        ProjectShrink.Ending.RunHistoryManager.NotifyPlayerDeath();

        float step = poisonPerRespawn > 0.01f ? poisonPerRespawn : DefaultPoisonPerRespawn;
        AddPoison(step);

        // Nếu sau lần chết này Độc đạt 100% (hết sạch 3 mạng) -> Hiện màn hình Thua ngay lập tức và áp dụng phạt!
        if (IsPoisonGameOver || currentPoison >= maxPoison - 0.001f)
        {
            IsWaitingForRespawn = false;
            TriggerPoisonGameOver();
            return;
        }

        // Vẫn còn mạng (< 100% Độc) -> KHÔNG tự hồi máu, khóa điều khiển và hiện bảng chờ bấm phím [R] để Hồi Sinh
        IsWaitingForRespawn = true;
        isInvulnerable = false;
        showHealthUI = true;
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.isInventoryOpen = false;
            InventoryManager.Instance.isCraftingOpen = false;
        }

        if (PlayerController.Instance != null)
        {
            PlayerController.Instance.ForceIdleState();
        }

        GameAudioManager.PlayLifeLostAlarm(GetRemainingLives());
    }

    void UpdateHealthUI(bool instant)
    {
        if (instant && maxHealth > 0f)
        {
            displayedFill = currentHealth / maxHealth;
        }

        if (healthFillBar != null && healthFillBar.gameObject.activeInHierarchy)
        {
            healthFillBar.fillAmount = displayedFill;
        }

        if (healthText != null)
        {
            healthText.text = $"{Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maxHealth)}";
        }
    }

    IEnumerator InvulnerabilityRoutine(float duration)
    {
        isInvulnerable = true;
        yield return new WaitForSeconds(Mathf.Max(0.05f, duration));
        isInvulnerable = false;
    }
}
