using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectShrink.Shop
{
    public enum WalletCurrencyType
    {
        Gold = 0,  // Đồng Vàng VIP (Nạp tiền / Shop VIP / Quy đổi sang Xu)
        Coins = 1  // Xu Nano (Nhặt/quái / Shop Thường / Bán đồ / Nhận từ quy đổi Vàng)
    }

    public static class WalletTxTypes
    {
        public const string TopUp = "TOPUP";               // Nạp tiền -> +Vàng
        public const string ExchangeOut = "EXCHANGE_OUT";  // Quy đổi Vàng -> Xu (-Vàng)
        public const string ExchangeIn = "EXCHANGE_IN";    // Quy đổi Vàng -> Xu (+Xu)
        public const string ShopBuy = "SHOP_BUY";          // Mua vật phẩm (-Vàng hoặc -Xu)
        public const string ShopSell = "SHOP_SELL";        // Bán vật phẩm (+Xu)
        public const string Reward = "REWARD";             // Nhặt xu / Diệt quái / Thưởng (+Xu)
        public const string Refund = "REFUND";             // Hoàn tiền khi giao dịch lỗi
    }

    [Serializable]
    public class WalletTransactionRecord
    {
        public string txId;
        public string timestampUtc;
        public string displayTime;
        public string userId;
        public string username;
        public string currency;      // "GOLD" | "COINS"
        public string type;          // WalletTxTypes.*
        public int delta;            // + tăng / - giảm
        public int balanceBefore;
        public int balanceAfter;
        public string description;
        public bool syncedToServer;
    }

    [Serializable]
    internal class WalletLedgerStorage
    {
        public int savedGold;
        public int savedCoins;
        public List<string> processedTxIds = new List<string>();
        public List<WalletTransactionRecord> transactions = new List<WalletTransactionRecord>();
    }

    [Serializable]
    internal class WalletExchangeBackendPayload
    {
        public string txId;
        public int goldAmount;
        public int exchangeRate;
        public int coinsReceived;
    }

    [Serializable]
    internal class WalletBalanceSyncDto
    {
        public int gold;
        public int coins;
    }

    /// <summary>
    /// Quản lý tập trung Hệ thống Tiền tệ, Ví (Wallet), Quy đổi Vàng -> Xu & Lịch sử giao dịch phân tách:
    /// - Chống âm tiền, chống tràn số, chống trùng lặp giao dịch (Idempotency Key theo txId / orderCode).
    /// - Quy đổi nguyên tử Vàng -> Xu (lỗi tự rollback, ghi đủ 2 bút toán riêng biệt cho tab Vàng và tab Xu).
    /// - Lưu lịch sử bền vững theo tài khoản (JSON) và hỗ trợ đồng bộ lên Backend cho trang Admin.
    /// </summary>
    public class WalletManager : MonoBehaviour
    {
        public static WalletManager Instance { get; private set; }
        public static event Action OnLedgerChanged;

        [Header("1. Quy Đổi Vàng -> Xu")]
        [Min(1)]
        [Tooltip("Tỷ giá quy đổi: 1 Đồng Vàng đổi được bao nhiêu Xu")]
        public int goldToCoinsRate = 10;

        [Header("2. Đồng Bộ Backend (Cho Web & Admin)")]
        [Tooltip("Tự động gửi lịch sử giao dịch lên Backend Server nếu người chơi đã đăng nhập")]
        public bool enableBackendSync = true;

        private const int MaxStoredTransactions = 500;
        private const int MaxStoredIdempotencyKeys = 1000;

        private readonly List<WalletTransactionRecord> transactions = new List<WalletTransactionRecord>();
        private readonly HashSet<string> processedTxIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> processedTxIdOrder = new List<string>();

        private string loadedAccountKey = "";
        private bool isMutating;
        private static int s_txSequence = 0;

        public IReadOnlyList<WalletTransactionRecord> AllTransactions => transactions;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
            s_txSequence = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static WalletManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            WalletManager existing = FindAnyObjectByType<WalletManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("WalletManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<WalletManager>();
            if (go.GetComponent<WalletHistoryAndExchangeUI>() == null)
            {
                go.AddComponent<WalletHistoryAndExchangeUI>();
            }
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (GetComponent<WalletHistoryAndExchangeUI>() == null)
            {
                gameObject.AddComponent<WalletHistoryAndExchangeUI>();
            }

            EnsureLedgerLoadedForCurrentAccount();
        }

        private void OnEnable()
        {
            EnsureLedgerLoadedForCurrentAccount();
        }

        private string GetCurrentAccountKey()
        {
            if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.CurrentUser.id))
            {
                return SanitizeFilePart(AuthManager.Instance.CurrentUser.id);
            }
            return "local_guest";
        }

        private string GetCurrentUserId()
        {
            if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.CurrentUser.id))
            {
                return AuthManager.Instance.CurrentUser.id;
            }
            return "guest";
        }

        private string GetCurrentUsername()
        {
            if (AuthManager.Instance != null && AuthManager.Instance.CurrentUser != null && !string.IsNullOrWhiteSpace(AuthManager.Instance.CurrentUser.username))
            {
                return AuthManager.Instance.CurrentUser.username;
            }
            return "Người Chơi";
        }

        private string GetLedgerFilePath(string accountKey)
        {
            return Path.Combine(Application.persistentDataPath, $"wallet_ledger_{accountKey}.json");
        }

        public void EnsureLedgerLoadedForCurrentAccount()
        {
            string key = GetCurrentAccountKey();
            if (string.Equals(loadedAccountKey, key, StringComparison.Ordinal)) return;

            loadedAccountKey = key;
            transactions.Clear();
            processedTxIdSet.Clear();
            processedTxIdOrder.Clear();

            string path = GetLedgerFilePath(key);
            if (!File.Exists(path)) return;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                WalletLedgerStorage data = JsonUtility.FromJson<WalletLedgerStorage>(json);
                if (data == null) return;

                if (data.processedTxIds != null)
                {
                    for (int i = 0; i < data.processedTxIds.Count; i++)
                    {
                        string id = data.processedTxIds[i];
                        if (!string.IsNullOrWhiteSpace(id) && processedTxIdSet.Add(id))
                        {
                            processedTxIdOrder.Add(id);
                        }
                    }
                }

                if (data.transactions != null)
                {
                    for (int i = 0; i < data.transactions.Count; i++)
                    {
                        if (data.transactions[i] != null)
                        {
                            transactions.Add(data.transactions[i]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WalletManager] Không thể đọc sổ ví tại {path}: {ex.Message}");
            }
        }

        private void SaveLedgerToDisk()
        {
            EnsureLedgerLoadedForCurrentAccount();
            try
            {
                WalletLedgerStorage data = new WalletLedgerStorage
                {
                    savedGold = PlayerHealth.Gold,
                    savedCoins = PlayerHealth.Coins,
                    processedTxIds = new List<string>(processedTxIdOrder),
                    transactions = new List<WalletTransactionRecord>(transactions)
                };

                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(GetLedgerFilePath(loadedAccountKey), json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WalletManager] Không thể lưu sổ ví: {ex.Message}");
            }
        }

        public bool IsTransactionAlreadyProcessed(string txId)
        {
            EnsureLedgerLoadedForCurrentAccount();
            if (string.IsNullOrWhiteSpace(txId)) return false;
            return processedTxIdSet.Contains(txId.Trim());
        }

        private bool TryRegisterIdempotencyKey(string txId)
        {
            EnsureLedgerLoadedForCurrentAccount();
            if (string.IsNullOrWhiteSpace(txId)) return false;
            string clean = txId.Trim();
            if (!processedTxIdSet.Add(clean)) return false;

            processedTxIdOrder.Add(clean);
            while (processedTxIdOrder.Count > MaxStoredIdempotencyKeys)
            {
                string oldest = processedTxIdOrder[0];
                processedTxIdOrder.RemoveAt(0);
                processedTxIdSet.Remove(oldest);
            }
            return true;
        }

        private void UnregisterIdempotencyKey(string txId)
        {
            if (string.IsNullOrWhiteSpace(txId)) return;
            string clean = txId.Trim();
            if (processedTxIdSet.Remove(clean))
            {
                processedTxIdOrder.RemoveAll(x => string.Equals(x, clean, StringComparison.OrdinalIgnoreCase));
            }
        }

        public static string GenerateTxId(string prefix)
        {
            s_txSequence = (s_txSequence + 1) % 10000;
            return $"{prefix}-{DateTime.Now:yyyyMMddHHmmss}-{s_txSequence:D4}";
        }

        // =====================================================================
        // 1. NẠP TIỀN -> CỘNG VÀNG (CHỐNG TRÙNG LẶP ĐƠN HÀNG PAYOS)
        // =====================================================================
        public bool RecordTopUpGold(int goldAmount, string orderTxId, string packageName, int priceVnd, out string errorMsg)
        {
            errorMsg = null;
            EnsureLedgerLoadedForCurrentAccount();

            if (isMutating)
            {
                errorMsg = "Đang xử lý giao dịch khác, vui lòng thử lại sau giây lát.";
                return false;
            }
            if (goldAmount <= 0)
            {
                errorMsg = "Số Đồng Vàng nạp không hợp lệ.";
                return false;
            }

            string cleanTxId = string.IsNullOrWhiteSpace(orderTxId) ? GenerateTxId("TOPUP") : orderTxId.Trim();
            if (IsTransactionAlreadyProcessed(cleanTxId))
            {
                errorMsg = $"Giao dịch {cleanTxId} đã được cộng trước đó (chống trùng lặp).";
                Debug.LogWarning($"[WalletManager] {errorMsg}");
                return false;
            }

            isMutating = true;
            try
            {
                int before = PlayerHealth.Gold;
                long nextLong = (long)before + goldAmount;
                if (nextLong > int.MaxValue)
                {
                    errorMsg = "Số dư Đồng Vàng vượt giới hạn cho phép.";
                    return false;
                }

                if (!TryRegisterIdempotencyKey(cleanTxId))
                {
                    errorMsg = $"Giao dịch {cleanTxId} bị trùng lặp.";
                    return false;
                }

                PlayerHealth.AddGold(goldAmount, showToast: false);
                int after = PlayerHealth.Gold;

                string vndStr = priceVnd > 0 ? $" ({priceVnd:N0}đ)" : "";
                WalletTransactionRecord rec = AppendRecord(
                    txId: cleanTxId,
                    currency: WalletCurrencyType.Gold,
                    txType: WalletTxTypes.TopUp,
                    delta: +goldAmount,
                    before: before,
                    after: after,
                    description: $"Nạp {packageName}{vndStr}"
                );

                SaveLedgerToDisk();
                OnLedgerChanged?.Invoke();
                TrySyncRecordToBackend(rec);
                return true;
            }
            finally
            {
                isMutating = false;
            }
        }

        // =====================================================================
        // 2. QUY ĐỔI VÀNG -> XU (NGUYÊN TỬ, CHỐNG ÂM TIỀN & TRÙNG LẶP)
        // =====================================================================
        public bool TryExchangeGoldToCoins(int goldAmount, out int coinsReceived, out string errorMsg, string customTxId = null)
        {
            coinsReceived = 0;
            errorMsg = null;
            EnsureLedgerLoadedForCurrentAccount();

            if (isMutating)
            {
                errorMsg = "Hệ thống ví đang xử lý giao dịch khác, vui lòng đợi!";
                return false;
            }

            if (goldAmount <= 0)
            {
                errorMsg = "Số Đồng Vàng quy đổi phải lớn hơn 0!";
                return false;
            }

            int rate = Mathf.Max(1, goldToCoinsRate);
            int goldBefore = PlayerHealth.Gold;
            if (goldBefore < goldAmount)
            {
                errorMsg = $"Không đủ Đồng Vàng! Cần {goldAmount:N0} Vàng (hiện có {goldBefore:N0} Vàng).";
                return false;
            }

            long coinsToReceiveLong = (long)goldAmount * rate;
            int coinsBefore = PlayerHealth.Coins;
            if (coinsToReceiveLong <= 0 || coinsToReceiveLong > int.MaxValue || (long)coinsBefore + coinsToReceiveLong > int.MaxValue)
            {
                errorMsg = "Số Xu quy đổi vượt quá giới hạn an toàn!";
                return false;
            }

            string baseTxId = string.IsNullOrWhiteSpace(customTxId) ? GenerateTxId("EX") : customTxId.Trim();
            if (IsTransactionAlreadyProcessed(baseTxId))
            {
                errorMsg = "Giao dịch quy đổi này đã được xử lý trước đó!";
                return false;
            }

            isMutating = true;
            try
            {
                if (!TryRegisterIdempotencyKey(baseTxId))
                {
                    errorMsg = "Phát hiện trùng lặp mã giao dịch quy đổi!";
                    return false;
                }

                // Bước 1: Trừ Đồng Vàng chặt chẽ
                if (!PlayerHealth.TrySpendGold(goldAmount))
                {
                    UnregisterIdempotencyKey(baseTxId);
                    errorMsg = "Không thể trừ Đồng Vàng (số dư không đủ)!";
                    return false;
                }

                // Bước 2: Cộng Xu (tự rollback nếu phát sinh lỗi ngoài ý muốn)
                coinsReceived = (int)coinsToReceiveLong;
                try
                {
                    PlayerHealth.AddCoins(coinsReceived, showToast: false, recordRewardHistory: false);
                }
                catch (Exception ex)
                {
                    PlayerHealth.AddGold(goldAmount, showToast: false);
                    UnregisterIdempotencyKey(baseTxId);
                    errorMsg = $"Lỗi cộng Xu, đã hoàn lại {goldAmount:N0} Vàng: {ex.Message}";
                    return false;
                }

                int goldAfter = PlayerHealth.Gold;
                int coinsAfter = PlayerHealth.Coins;

                // Ghi tách biệt vào CẢ 2 sổ (Tab Vàng và Tab Xu)
                WalletTransactionRecord goldRec = AppendRecord(
                    txId: baseTxId + "-G",
                    currency: WalletCurrencyType.Gold,
                    txType: WalletTxTypes.ExchangeOut,
                    delta: -goldAmount,
                    before: goldBefore,
                    after: goldAfter,
                    description: $"Quy đổi {goldAmount:N0} Vàng → +{coinsReceived:N0} Xu (tỷ giá 1:{rate})"
                );

                WalletTransactionRecord coinRec = AppendRecord(
                    txId: baseTxId + "-C",
                    currency: WalletCurrencyType.Coins,
                    txType: WalletTxTypes.ExchangeIn,
                    delta: +coinsReceived,
                    before: coinsBefore,
                    after: coinsAfter,
                    description: $"Nhận từ quy đổi {goldAmount:N0} Đồng Vàng (tỷ giá 1:{rate})"
                );

                SaveLedgerToDisk();
                OnLedgerChanged?.Invoke();

                TrySyncExchangeToBackend(baseTxId, goldAmount, rate, coinsReceived);
                TrySyncRecordToBackend(goldRec);
                TrySyncRecordToBackend(coinRec);

                GameAudioManager.PlayItemPickup();
                ItemPickup.ShowToast($"💱 Đã đổi {goldAmount:N0} Đồng Vàng → +{coinsReceived:N0} Xu!");
                return true;
            }
            finally
            {
                isMutating = false;
            }
        }

        // =====================================================================
        // 3. MUA / BÁN SHOP & THƯỞNG XU (GHI SỔ PHÂN TÁCH VÀNG / XU)
        // =====================================================================
        public bool TrySpendForShop(bool isGold, int price, string itemName, out string txId, out string errorMsg)
        {
            txId = null;
            errorMsg = null;
            EnsureLedgerLoadedForCurrentAccount();

            if (isMutating)
            {
                errorMsg = "Đang xử lý giao dịch khác!";
                return false;
            }
            if (price <= 0)
            {
                errorMsg = "Giá vật phẩm không hợp lệ!";
                return false;
            }

            int before = isGold ? PlayerHealth.Gold : PlayerHealth.Coins;
            string unitFull = isGold ? "Đồng Vàng" : "Xu";
            if (before < price)
            {
                errorMsg = $"Không đủ {unitFull}! Cần {price:N0} {unitFull} (Đang có {before:N0} {unitFull}).";
                return false;
            }

            txId = GenerateTxId(isGold ? "VIPBUY" : "BUY");
            if (!TryRegisterIdempotencyKey(txId))
            {
                errorMsg = "Giao dịch mua bị trùng lặp!";
                return false;
            }

            isMutating = true;
            try
            {
                bool spent = isGold ? PlayerHealth.TrySpendGold(price) : PlayerHealth.TrySpendCoins(price);
                if (!spent)
                {
                    UnregisterIdempotencyKey(txId);
                    errorMsg = $"Không đủ {unitFull}!";
                    return false;
                }

                int after = isGold ? PlayerHealth.Gold : PlayerHealth.Coins;
                string prefix = isGold ? "Mua Shop VIP" : "Mua Shop Thường";
                WalletTransactionRecord rec = AppendRecord(
                    txId: txId,
                    currency: isGold ? WalletCurrencyType.Gold : WalletCurrencyType.Coins,
                    txType: WalletTxTypes.ShopBuy,
                    delta: -price,
                    before: before,
                    after: after,
                    description: $"{prefix}: {itemName}"
                );

                SaveLedgerToDisk();
                OnLedgerChanged?.Invoke();
                TrySyncRecordToBackend(rec);
                return true;
            }
            finally
            {
                isMutating = false;
            }
        }

        public void RollbackShopSpend(bool isGold, int price, string itemName, string originalTxId)
        {
            if (price <= 0) return;
            EnsureLedgerLoadedForCurrentAccount();

            int before = isGold ? PlayerHealth.Gold : PlayerHealth.Coins;
            if (isGold) PlayerHealth.AddGold(price, showToast: false);
            else PlayerHealth.AddCoins(price, showToast: false, recordRewardHistory: false);
            int after = isGold ? PlayerHealth.Gold : PlayerHealth.Coins;

            string refundId = string.IsNullOrWhiteSpace(originalTxId) ? GenerateTxId("REFUND") : (originalTxId + "-REFUND");
            TryRegisterIdempotencyKey(refundId);

            WalletTransactionRecord rec = AppendRecord(
                txId: refundId,
                currency: isGold ? WalletCurrencyType.Gold : WalletCurrencyType.Coins,
                txType: WalletTxTypes.Refund,
                delta: +price,
                before: before,
                after: after,
                description: $"Hoàn tiền mua thất bại: {itemName}"
            );

            SaveLedgerToDisk();
            OnLedgerChanged?.Invoke();
            TrySyncRecordToBackend(rec);
        }

        public void RecordShopSellCoins(int coinsAmount, string itemName)
        {
            if (coinsAmount <= 0) return;
            EnsureLedgerLoadedForCurrentAccount();

            int before = PlayerHealth.Coins;
            PlayerHealth.AddCoins(coinsAmount, showToast: false, recordRewardHistory: false);
            int after = PlayerHealth.Coins;

            string txId = GenerateTxId("SELL");
            TryRegisterIdempotencyKey(txId);

            WalletTransactionRecord rec = AppendRecord(
                txId: txId,
                currency: WalletCurrencyType.Coins,
                txType: WalletTxTypes.ShopSell,
                delta: +coinsAmount,
                before: before,
                after: after,
                description: $"Bán vật phẩm: {itemName}"
            );

            SaveLedgerToDisk();
            OnLedgerChanged?.Invoke();
            TrySyncRecordToBackend(rec);
        }

        public void RecordExternalCoinReward(int coinsAmount, int balanceBefore, int balanceAfter, string sourceDesc)
        {
            if (coinsAmount <= 0) return;
            EnsureLedgerLoadedForCurrentAccount();

            string txId = GenerateTxId("RWD");
            TryRegisterIdempotencyKey(txId);

            WalletTransactionRecord rec = AppendRecord(
                txId: txId,
                currency: WalletCurrencyType.Coins,
                txType: WalletTxTypes.Reward,
                delta: +coinsAmount,
                before: balanceBefore,
                after: balanceAfter,
                description: string.IsNullOrWhiteSpace(sourceDesc) ? "Nhận Xu từ chiến đấu / nhặt vật phẩm" : sourceDesc
            );

            SaveLedgerToDisk();
            OnLedgerChanged?.Invoke();
            TrySyncRecordToBackend(rec);
        }

        // =====================================================================
        // 4. TRUY VẤN LỊCH SỬ GIAO DỊCH PHÂN TÁCH (VÀNG / XU)
        // =====================================================================
        public List<WalletTransactionRecord> GetTransactionsByCurrency(WalletCurrencyType currency, string txTypeFilter = null)
        {
            EnsureLedgerLoadedForCurrentAccount();
            string expectedCurrency = currency == WalletCurrencyType.Gold ? "GOLD" : "COINS";
            List<WalletTransactionRecord> result = new List<WalletTransactionRecord>();

            for (int i = 0; i < transactions.Count; i++)
            {
                WalletTransactionRecord rec = transactions[i];
                if (rec == null) continue;
                if (!string.Equals(rec.currency, expectedCurrency, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(txTypeFilter) && !string.Equals(rec.type, txTypeFilter, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(rec);
            }

            return result;
        }

        public void GetCurrencyTotals(WalletCurrencyType currency, out int totalIn, out int totalOut, out int count)
        {
            totalIn = 0;
            totalOut = 0;
            count = 0;
            string expectedCurrency = currency == WalletCurrencyType.Gold ? "GOLD" : "COINS";

            for (int i = 0; i < transactions.Count; i++)
            {
                WalletTransactionRecord rec = transactions[i];
                if (rec == null || !string.Equals(rec.currency, expectedCurrency, StringComparison.OrdinalIgnoreCase)) continue;
                count++;
                if (rec.delta > 0) totalIn += rec.delta;
                else if (rec.delta < 0) totalOut += -rec.delta;
            }
        }

        public string ExportLedgerFilePath()
        {
            EnsureLedgerLoadedForCurrentAccount();
            SaveLedgerToDisk();
            return GetLedgerFilePath(loadedAccountKey);
        }

        // =====================================================================
        // 5. ĐỒNG BỘ BACKEND (CHO WEB & ADMIN)
        // =====================================================================
        public void SyncPendingTransactionsAndPullBalance(Action<string> onDone = null)
        {
            if (!enableBackendSync || AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                onDone?.Invoke("Chưa đăng nhập tài khoản Server — dữ liệu đang lưu an toàn cục bộ (JSON).");
                return;
            }

            StartCoroutine(SyncAllRoutine(onDone));
        }

        private IEnumerator SyncAllRoutine(Action<string> onDone)
        {
            int pushed = 0;
            for (int i = transactions.Count - 1; i >= 0; i--)
            {
                WalletTransactionRecord rec = transactions[i];
                if (rec == null || rec.syncedToServer) continue;
                yield return StartCoroutine(PostTransactionRoutine(rec, ok => { if (ok) pushed++; }));
            }

            bool pulledBalance = false;
            using (UnityWebRequest req = UnityWebRequest.Get(ApiConfig.WALLET_GET))
            {
                req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                req.timeout = 8;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    ApiResponse<WalletBalanceSyncDto> resp = JsonUtility.FromJson<ApiResponse<WalletBalanceSyncDto>>(req.downloadHandler.text);
                    if (resp != null && resp.success && resp.data != null)
                    {
                        if (resp.data.gold > PlayerHealth.Gold)
                        {
                            int diff = resp.data.gold - PlayerHealth.Gold;
                            RecordTopUpGold(diff, GenerateTxId("WEB-SYNC"), "Đồng bộ Vàng nạp từ Web", 0, out _);
                        }
                        pulledBalance = true;
                    }
                }
            }

            SaveLedgerToDisk();
            OnLedgerChanged?.Invoke();
            onDone?.Invoke(pulledBalance
                ? $"Đã đồng bộ Ví & gửi {pushed} giao dịch lên Server!"
                : $"Server chưa mở API ví (đã lưu {transactions.Count} giao dịch an toàn tại máy).");
        }

        private void TrySyncRecordToBackend(WalletTransactionRecord rec)
        {
            if (!enableBackendSync || rec == null) return;
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn) return;
            StartCoroutine(PostTransactionRoutine(rec, null));
        }

        private void TrySyncExchangeToBackend(string txId, int goldAmount, int rate, int coinsReceived)
        {
            if (!enableBackendSync) return;
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn) return;
            StartCoroutine(PostExchangeRoutine(txId, goldAmount, rate, coinsReceived));
        }

        private IEnumerator PostTransactionRoutine(WalletTransactionRecord rec, Action<bool> onComplete)
        {
            string json = JsonUtility.ToJson(rec);
            using (UnityWebRequest req = new UnityWebRequest(ApiConfig.WALLET_TRANSACTIONS, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                req.timeout = 8;

                yield return req.SendWebRequest();
                bool ok = req.result == UnityWebRequest.Result.Success;
                if (ok)
                {
                    rec.syncedToServer = true;
                    SaveLedgerToDisk();
                }
                onComplete?.Invoke(ok);
            }
        }

        private IEnumerator PostExchangeRoutine(string txId, int goldAmount, int rate, int coinsReceived)
        {
            WalletExchangeBackendPayload payload = new WalletExchangeBackendPayload
            {
                txId = txId,
                goldAmount = goldAmount,
                exchangeRate = rate,
                coinsReceived = coinsReceived
            };
            string json = JsonUtility.ToJson(payload);
            using (UnityWebRequest req = new UnityWebRequest(ApiConfig.WALLET_EXCHANGE, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                req.timeout = 8;
                yield return req.SendWebRequest();
            }
        }

        private WalletTransactionRecord AppendRecord(
            string txId, WalletCurrencyType currency, string txType,
            int delta, int before, int after, string description)
        {
            DateTime now = DateTime.Now;
            WalletTransactionRecord rec = new WalletTransactionRecord
            {
                txId = txId,
                timestampUtc = DateTime.UtcNow.ToString("o"),
                displayTime = now.ToString("dd/MM HH:mm:ss"),
                userId = GetCurrentUserId(),
                username = GetCurrentUsername(),
                currency = currency == WalletCurrencyType.Gold ? "GOLD" : "COINS",
                type = txType,
                delta = delta,
                balanceBefore = before,
                balanceAfter = after,
                description = description,
                syncedToServer = false
            };

            transactions.Insert(0, rec);
            while (transactions.Count > MaxStoredTransactions)
            {
                transactions.RemoveAt(transactions.Count - 1);
            }
            return rec;
        }

        private static string SanitizeFilePart(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "local_guest";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return sb.ToString();
        }
    }
}
