using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Quản lý toàn bộ hệ thống Cửa Hàng (Mua / Bán / Tồn Kho / Khóa Input) xuyên suốt 7 Map.
    /// - Tự động khởi chạy qua RuntimeInitializeOnLoadMethod (DontDestroyOnLoad).
    /// - Tự nạp ShopCatalog tại Resources/Shop/DefaultShopCatalog nếu bạn đã tạo bằng Editor Tool;
    ///   nếu chưa tạo, tự dùng danh sách mặc định để test ngay được bằng phím [Y].
    /// - Hỗ trợ mở trực tiếp bằng phím [Y] hoặc mở qua NPC bán hàng (ShopNpcInteractable).
    /// </summary>
    public class ShopManager : MonoBehaviour
    {
        public static ShopManager Instance { get; private set; }

        public static event Action OnShopOpened;
        public static event Action OnShopClosed;
        public static event Action OnShopUpdated;
        public static event Action<ShopItemData> OnItemPurchased;
        public static event Action<string, int> OnItemSold;

        [Header("1. Danh Mục Mặc Định")]
        [Tooltip("Catalog Shop Bình Thường dùng Xu (tự tìm Resources/Shop/DefaultShopCatalog nếu để trống)")]
        public ShopCatalog defaultCatalog;

        [Tooltip("Catalog Shop VIP dùng Đồng Vàng (tự tìm Resources/Shop/VipShopCatalog nếu để trống)")]
        public ShopCatalog defaultVipCatalog;

        [Header("2. Quy Tắc Mở Cửa Hàng")]
        [Tooltip("Bắt buộc phải đứng gần NPC bán hàng mới có thể mở Cửa Hàng")]
        public bool requireNpcToOpen = true;

        [Tooltip("Cho phép bấm phím tắt để mở Shop ở mọi nơi (chỉ có tác dụng khi tắt requireNpcToOpen)")]
        public bool enableQuickHotkey = false;
        public KeyCode toggleShopKey = KeyCode.Y;

        public bool IsShopOpen { get; private set; }
        public ShopCatalog ActiveCatalog { get; private set; }
        public ShopNpcInteractable ActiveNpc { get; private set; }
        public bool IsActiveShopGold => ActiveCatalog != null && ActiveCatalog.IsGoldShop;

        public int GetActiveCurrencyBalance() => IsActiveShopGold ? PlayerHealth.Gold : PlayerHealth.Coins;
        public string GetActiveCurrencyUnit() => IsActiveShopGold ? "VÀNG" : "XU";
        public string GetActiveCurrencyFullName() => IsActiveShopGold ? "Đồng Vàng" : "Xu";

        // Lưu số lượng đã mua trong phiên chơi cho các món có giới hạn tồn kho (maxStock > 0)
        private static readonly Dictionary<string, int> s_purchasedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private ShopCatalog runtimeFallbackCatalog;
        private ShopCatalog runtimeFallbackVipCatalog;
        private ShopCatalog runtimeNormalCatalogCopy;
        private ShopCatalog runtimeVipCatalogCopy;

        public class ServerShopProductPatch
        {
            public string itemId;
            public string itemName;
            public string description;
            public int price;
            public int stockCount = -1;
            public float hpRestore;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_purchasedCounts.Clear();
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            ShopManager existing = FindFirstObjectByType<ShopManager>();
            if (existing != null)
            {
                Instance = existing;
                return;
            }

            GameObject go = new GameObject("ShopManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ShopManager>();
            go.AddComponent<ShopUI>();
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

            if (GetComponent<ShopUI>() == null)
            {
                gameObject.AddComponent<ShopUI>();
            }

            ResolveDefaultCatalog();
            if (!IsLoginScene())
            {
                EnsureShopCanvasAndEventSystem();
            }
        }

        private void EnsureShopCanvasAndEventSystem()
        {
            if (ShopCanvasUI.Instance == null && FindFirstObjectByType<ShopCanvasUI>() == null)
            {
                GameObject canvasPrefab = Resources.Load<GameObject>("Shop/ShopCanvas");
                if (canvasPrefab != null)
                {
                    GameObject canvasGo = Instantiate(canvasPrefab);
                    canvasGo.name = "ShopCanvas";
                    DontDestroyOnLoad(canvasGo);
                }
            }

            if (ShopCanvasUI.Instance != null || FindFirstObjectByType<ShopCanvasUI>() != null)
            {
                EnsureInputSystemEventSystem();
            }
        }

        public static void EnsureInputSystemEventSystem()
        {
            EventSystem es = FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
                esGo.AddComponent<InputSystemUIInputModule>();
#else
                esGo.AddComponent<StandaloneInputModule>();
#endif
                return;
            }

            if (!es.gameObject.activeSelf) es.gameObject.SetActive(true);
            if (!es.enabled) es.enabled = true;

#if ENABLE_INPUT_SYSTEM
            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null) Destroy(legacy);
            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
#else
            StandaloneInputModule mod = es.GetComponent<StandaloneInputModule>();
            if (mod == null)
            {
                mod = es.gameObject.AddComponent<StandaloneInputModule>();
            }
            if (!mod.enabled) mod.enabled = true;
#endif
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsShopOpen)
            {
                CloseShop(playSound: false);
            }
            if (!IsLoginScene())
            {
                EnsureShopCanvasAndEventSystem();
            }
        }

        private void Update()
        {
            if (IsLoginScene()) return;
            if (PlayerHealth.IsPoisonGameOver || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive))
            {
                if (IsShopOpen) CloseShop(playSound: false);
                return;
            }

            if (IsShopOpen && requireNpcToOpen)
            {
                if (ActiveNpc == null || !ActiveNpc.isActiveAndEnabled || !ActiveNpc.IsPlayerWithinDistance(0.35f))
                {
                    CloseShop();
                    return;
                }
            }

            if (IsShopOpen && InputCompat.GetKeyDown(KeyCode.Escape))
            {
                CloseShop();
                return;
            }

            if (!requireNpcToOpen && enableQuickHotkey && Map1QuestManager.ActiveTutorialStepLock < 0 && InputCompat.GetKeyDown(toggleShopKey))
            {
                if (IsShopOpen) CloseShop();
                else OpenShop(null, null);
            }
        }

        private static bool IsLoginScene()
        {
            string name = SceneManager.GetActiveScene().name;
            return string.Equals(name, "login", StringComparison.OrdinalIgnoreCase);
        }

        public ShopCatalog ResolveDefaultCatalog()
        {
            if (runtimeNormalCatalogCopy != null) return runtimeNormalCatalogCopy;

            if (defaultCatalog != null && defaultCatalog.items != null && defaultCatalog.items.Count > 0)
            {
                runtimeNormalCatalogCopy = CloneRuntimeCatalog(defaultCatalog);
                return runtimeNormalCatalogCopy;
            }

            ShopCatalog resCatalog = Resources.Load<ShopCatalog>("Shop/DefaultShopCatalog");
            if (resCatalog != null && resCatalog.items != null && resCatalog.items.Count > 0)
            {
                defaultCatalog = resCatalog;
                runtimeNormalCatalogCopy = CloneRuntimeCatalog(resCatalog);
                return runtimeNormalCatalogCopy;
            }

            if (runtimeFallbackCatalog == null)
            {
                runtimeFallbackCatalog = CreateRuntimeFallbackCatalog();
            }

            return runtimeFallbackCatalog;
        }

        public ShopCatalog ResolveDefaultVipCatalog()
        {
            if (runtimeVipCatalogCopy != null) return runtimeVipCatalogCopy;

            if (defaultVipCatalog != null && defaultVipCatalog.items != null && defaultVipCatalog.items.Count > 0)
            {
                runtimeVipCatalogCopy = CloneRuntimeCatalog(defaultVipCatalog);
                return runtimeVipCatalogCopy;
            }

            ShopCatalog resCatalog = Resources.Load<ShopCatalog>("Shop/VipShopCatalog");
            if (resCatalog != null && resCatalog.items != null && resCatalog.items.Count > 0)
            {
                defaultVipCatalog = resCatalog;
                runtimeVipCatalogCopy = CloneRuntimeCatalog(resCatalog);
                return runtimeVipCatalogCopy;
            }

            if (runtimeFallbackVipCatalog == null)
            {
                runtimeFallbackVipCatalog = CreateRuntimeFallbackVipCatalog();
            }

            return runtimeFallbackVipCatalog;
        }

        private static ShopCatalog CloneRuntimeCatalog(ShopCatalog src)
        {
            if (src == null) return null;
            ShopCatalog copy = Instantiate(src);
            copy.name = src.name + "_Runtime";
            copy.items = new List<ShopItemData>();
            if (src.items != null)
            {
                for (int i = 0; i < src.items.Count; i++)
                {
                    if (src.items[i] == null) continue;
                    ShopItemData itemCopy = Instantiate(src.items[i]);
                    itemCopy.name = src.items[i].name + "_Runtime";
                    copy.items.Add(itemCopy);
                }
            }
            return copy;
        }

        public void ApplyServerShopMeta(bool isVipShop, string shopName, string greeting)
        {
            ShopCatalog targetCat = isVipShop ? ResolveDefaultVipCatalog() : ResolveDefaultCatalog();
            if (targetCat == null) return;
            bool changed = false;
            if (!string.IsNullOrWhiteSpace(shopName) && targetCat.shopTitle != shopName.Trim().ToUpperInvariant())
            {
                targetCat.shopTitle = shopName.Trim().ToUpperInvariant();
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(greeting) && targetCat.greetingMessage != greeting.Trim())
            {
                targetCat.greetingMessage = greeting.Trim();
                changed = true;
            }
            if (changed && IsShopOpen) OnShopUpdated?.Invoke();
        }

        public void ApplyServerShopProducts(bool isVipShop, IList<ServerShopProductPatch> products)
        {
            if (products == null) return;
            ShopCatalog targetCat = isVipShop ? ResolveDefaultVipCatalog() : ResolveDefaultCatalog();
            if (targetCat == null) return;
            if (targetCat.items == null) targetCat.items = new List<ShopItemData>();

            HashSet<string> serverIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < products.Count; i++)
            {
                if (products[i] != null && !string.IsNullOrWhiteSpace(products[i].itemId))
                {
                    serverIds.Add(products[i].itemId.Trim());
                }
            }

            // Đồng bộ xóa các mặt hàng đã bị Admin gỡ khỏi danh mục trên Web Portal
            if (serverIds.Count > 0)
            {
                targetCat.items.RemoveAll(it => it == null || string.IsNullOrWhiteSpace(it.itemId) || !serverIds.Contains(it.itemId.Trim()));
            }

            for (int i = 0; i < products.Count; i++)
            {
                ServerShopProductPatch sp = products[i];
                if (sp == null || string.IsNullOrWhiteSpace(sp.itemId)) continue;

                ShopItemData existing = null;
                for (int j = 0; j < targetCat.items.Count; j++)
                {
                    if (targetCat.items[j] != null && string.Equals(targetCat.items[j].itemId, sp.itemId, StringComparison.OrdinalIgnoreCase))
                    {
                        existing = targetCat.items[j];
                        break;
                    }
                }

                if (existing != null)
                {
                    existing.buyPrice = Mathf.Max(1, sp.price);
                    existing.maxStock = sp.stockCount;
                    if (!string.IsNullOrEmpty(sp.itemName)) existing.displayName = sp.itemName;
                    if (!string.IsNullOrEmpty(sp.description)) existing.description = sp.description;
                    if (sp.hpRestore > 0f) existing.healAmount = sp.hpRestore;
                }
                else
                {
                    ShopItemCategory cat = (sp.itemId == "health_syringe" || sp.itemId == "antidote_serum")
                        ? ShopItemCategory.Consumable
                        : ((sp.itemId == "wood" || sp.itemId == "stick" || sp.itemId == "coal" || sp.itemId == "spider_silk" || sp.itemId == "poison_thorn" || sp.itemId == "long_bone")
                            ? ShopItemCategory.Material
                            : ShopItemCategory.WeaponTool);
                    string invType = cat == ShopItemCategory.Consumable ? "Consumable"
                        : (cat == ShopItemCategory.Material ? "Material"
                        : (sp.itemId == "poison_thorn_spear" || sp.itemId == "stone_hammer" ? "Weapon" : "Tool"));

                    targetCat.items.Add(MakeRuntimeItem(
                        sp.itemId,
                        !string.IsNullOrEmpty(sp.itemName) ? sp.itemName : sp.itemId,
                        sp.description ?? "",
                        cat,
                        Mathf.Max(1, sp.price),
                        Mathf.Max(0, sp.price / 2),
                        1,
                        sp.stockCount,
                        sp.hpRestore,
                        invType
                    ));
                }
            }

            if (IsShopOpen)
            {
                OnShopUpdated?.Invoke();
            }
        }

        public void OpenShop(ShopCatalog customCatalog = null, ShopNpcInteractable sourceNpc = null)
        {
            if (IsLoginScene()) return;
            if (PlayerHealth.IsPoisonGameOver) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;
            if (Map1QuestManager.ActiveTutorialStepLock >= 0)
            {
                ItemPickup.ShowToast("⏳ Hãy hoàn thành hướng dẫn cơ bản trước khi mở Cửa Hàng!");
                return;
            }

            bool transitioningFromNpcDialogue = sourceNpc != null && ShopNpcInteractable.ActiveDialogueNpc == sourceNpc;
            if (PlayerController.IsInputLockedByUI && !IsShopOpen && !transitioningFromNpcDialogue) return;

            if (requireNpcToOpen)
            {
                if (sourceNpc == null || !sourceNpc.isActiveAndEnabled || !sourceNpc.IsPlayerWithinDistance(0f))
                {
                    ItemPickup.ShowToast("⚠️ Hãy đến gần NPC Thương Nhân để mở Cửa Hàng!");
                    return;
                }
            }

            if (transitioningFromNpcDialogue)
            {
                sourceNpc.CloseDialogue(playSound: false, unlockInput: false);
            }

            // Đóng Túi Đồ / Chế Tạo nếu đang mở để tránh chồng cửa sổ
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen)
            {
                InventoryManager.Instance.CloseAllWindows();
            }

            // LUÔN dùng bản Catalog runtime (đã được ghi đè giá/vật phẩm từ Web Admin) cho 2 NPC Nam/Nữ,
            // thay vì ScriptableObject gốc gán trong Inspector (bản gốc không bao giờ nhận cập nhật từ Web).
            bool useVipDefault = sourceNpc != null && sourceNpc.isVipMerchant;
            bool customIsBuiltIn = customCatalog == null || customCatalog == defaultCatalog || customCatalog == defaultVipCatalog
                || (customCatalog.name != null && (customCatalog.name.IndexOf("DefaultShopCatalog", StringComparison.OrdinalIgnoreCase) >= 0
                    || customCatalog.name.IndexOf("VipShopCatalog", StringComparison.OrdinalIgnoreCase) >= 0));
            if (sourceNpc != null || customIsBuiltIn)
            {
                ActiveCatalog = useVipDefault ? ResolveDefaultVipCatalog() : ResolveDefaultCatalog();
            }
            else
            {
                ActiveCatalog = (customCatalog.items != null && customCatalog.items.Count > 0)
                    ? customCatalog
                    : (useVipDefault ? ResolveDefaultVipCatalog() : ResolveDefaultCatalog());
            }

            // Kéo dữ liệu mới nhất từ Web Admin ngay khi mở Shop (đề phòng vừa sửa giá 1 giây trước)
            if (InventoryManager.Instance != null) InventoryManager.Instance.TriggerImmediateShopSync();
            ActiveNpc = sourceNpc;
            IsShopOpen = true;

            PlayerController.IsInputLockedByUI = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (ActiveNpc != null)
            {
                ActiveNpc.SetTalking(true);
                ActiveNpc.PlayTalkAnimation();
            }

            GameAudioManager.PlayUiOpen();
            OnShopOpened?.Invoke();
            OnShopUpdated?.Invoke();
        }

        public void CloseShop(bool playSound = true)
        {
            if (!IsShopOpen) return;

            ShopNpcInteractable previousNpc = ActiveNpc;
            IsShopOpen = false;
            ActiveNpc = null;

            if (previousNpc != null && !previousNpc.IsDialogueOpen)
            {
                previousNpc.SetTalking(false);
            }

            bool endingActive = EndingManager.Instance != null && EndingManager.Instance.IsEndingActive;
            bool inventoryStillOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
            if (!inventoryStillOpen && !endingActive && !PlayerHealth.IsPoisonGameOver)
            {
                PlayerController.IsInputLockedByUI = false;
            }

            if (playSound)
            {
                GameAudioManager.PlayUiClose();
            }

            OnShopClosed?.Invoke();
        }

        public void ToggleShop()
        {
            if (IsShopOpen) CloseShop();
            else OpenShop();
        }

        public int GetRemainingStock(ShopItemData item)
        {
            if (item == null) return 0;
            if (item.maxStock < 0) return -1; // Không giới hạn

            string key = GetStockKey(item);
            s_purchasedCounts.TryGetValue(key, out int bought);
            return Mathf.Max(0, item.maxStock - bought);
        }

        public bool CanFitInInventory(string itemId, int quantity)
        {
            InventoryManager inv = InventoryManager.Instance;
            if (inv == null) return false;

            int remaining = Mathf.Max(1, quantity);
            for (int i = 0; i < inv.items.Count; i++)
            {
                InventoryManager.SlotItem slot = inv.items[i];
                if (slot != null && slot.itemId == itemId && slot.quantity < slot.maxStack)
                {
                    remaining -= (slot.maxStack - slot.quantity);
                    if (remaining <= 0) return true;
                }
            }

            return inv.items.Count < inv.totalSlots;
        }

        public bool TryBuyItem(ShopItemData item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.itemId)) return false;

            InventoryManager inv = InventoryManager.Instance;
            if (inv == null)
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("⚠️ Không tìm thấy Túi Đồ của nhân vật!");
                return false;
            }

            int remainingStock = GetRemainingStock(item);
            if (remainingStock == 0)
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast($"⚠️ [{item.GetResolvedName()}] đã hết hàng trong phiên này!");
                return false;
            }

            int price = Mathf.Max(1, item.buyPrice);
            bool useGold = IsActiveShopGold;
            int balance = useGold ? PlayerHealth.Gold : PlayerHealth.Coins;
            string unitFull = useGold ? "Đồng Vàng" : "Xu";

            if (balance < price)
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast($"⚠️ Không đủ {unitFull}! Cần {price:N0} {unitFull} (Đang có {balance:N0} {unitFull}).");
                return false;
            }

            int qty = Mathf.Max(1, item.bundleQuantity);
            if (!CanFitInInventory(item.itemId, qty))
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("⚠️ Túi đồ đã đầy! Hãy dùng hoặc bán bớt đồ trước khi mua.");
                return false;
            }

            string qtyText = qty > 1 ? $" x{qty}" : "";
            string resolvedName = item.GetResolvedName();
            string itemLabel = $"{resolvedName}{qtyText}";
            string targetShopId = useGold ? "vip_shop" : "nano_shop";
            if (!WalletManager.EnsureInstance().TrySpendForShop(useGold, price, resolvedName, out string spendTxId, out string spendErr, item.itemId, qty, targetShopId))
            {
                GameAudioManager.PlayPuzzleError();
                if (!string.IsNullOrEmpty(spendErr)) ItemPickup.ShowToast($"⚠️ {spendErr}");
                return false;
            }

            bool added = AddShopItemToInventory(inv, item, qty);
            if (!added)
            {
                // Hoàn tiền an toàn kèm ghi sổ hoàn tiền nếu không thêm được vào túi
                WalletManager.EnsureInstance().RollbackShopSpend(useGold, price, itemLabel, spendTxId);
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("⚠️ Không thể thêm vật phẩm vào túi đồ!");
                return false;
            }

            if (item.maxStock >= 0)
            {
                string key = GetStockKey(item);
                s_purchasedCounts.TryGetValue(key, out int bought);
                s_purchasedCounts[key] = bought + 1;
            }

            if (ActiveNpc != null)
            {
                ActiveNpc.PlayThankAnimation();
            }

            GameAudioManager.PlayItemPickup();
            string prefix = useGold ? "👑 Đã mua VIP" : "🛒 Đã mua";
            ItemPickup.ShowToast($"{prefix} [{itemLabel}] (-{price:N0} {unitFull})");

            SyncShopPurchaseToBackend(targetShopId, item.itemId, qty, spendTxId);

            OnItemPurchased?.Invoke(item);
            OnShopUpdated?.Invoke();
            return true;
        }

        private void SyncShopPurchaseToBackend(string npcId, string itemId, int quantity, string spendTxId)
        {
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn || string.IsNullOrEmpty(AuthManager.Instance.CurrentToken)) return;
            StartCoroutine(PostShopPurchaseCoroutine(npcId, itemId, quantity, spendTxId, AuthManager.Instance.CurrentToken));
        }

        private System.Collections.IEnumerator PostShopPurchaseCoroutine(string npcId, string itemId, int quantity, string spendTxId, string token)
        {
            string baseUrl = ApiConfig.BASE_URL.TrimEnd('/');
            if (baseUrl.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = baseUrl.Substring(0, baseUrl.Length - "/api/v1".Length);
            }
            string url = $"{baseUrl}/api/shops/buy";
            string activeMap = SceneManager.GetActiveScene().name;
            string txField = !string.IsNullOrEmpty(spendTxId) ? $",\"txId\":\"{spendTxId}\"" : "";
            string json = $"{{\"npcId\":\"{npcId}\",\"itemId\":\"{itemId}\",\"quantity\":{Mathf.Max(1, quantity)},\"mapName\":\"{activeMap}\",\"allowLocalWallet\":true{txField}}}";
            byte[] body = System.Text.Encoding.UTF8.GetBytes(json);

            using (UnityEngine.Networking.UnityWebRequest req = new UnityEngine.Networking.UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(body);
                req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", $"Bearer {token}");
                req.timeout = 4;
                yield return req.SendWebRequest();
                if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success && InventoryManager.Instance != null)
                {
                    InventoryManager.Instance.TriggerImmediateShopSync();
                }
            }
        }

        private bool AddShopItemToInventory(InventoryManager inv, ShopItemData item, int qty)
        {
            // Kiểm tra xem itemId đã có trong từ điển chuẩn của InventoryManager chưa
            if (IsKnownCoreItemId(item.itemId))
            {
                return inv.AddItemById(item.itemId, qty);
            }

            // Vật phẩm tùy chỉnh mới do bạn tự thêm trong ShopItemData
            string type = string.IsNullOrWhiteSpace(item.inventoryItemType) ? "Consumable" : item.inventoryItemType;
            return inv.AddItem(
                item.itemId,
                item.GetResolvedName(),
                item.GetResolvedDescription(),
                qty,
                item.healAmount,
                type
            );
        }

        public bool CanSellItem(InventoryManager.SlotItem slot)
        {
            if (slot == null || slot.quantity <= 0) return false;
            if (string.Equals(slot.type, "Quest", StringComparison.OrdinalIgnoreCase)) return false;
            if (slot.itemId == "serum_vial" || slot.itemId == "catalyst_core" || slot.itemId == "gold_coin") return false;
            return GetSellPriceForItem(slot.itemId, slot.type) > 0;
        }

        public int GetSellPriceForItem(string itemId, string itemType = "")
        {
            if (string.IsNullOrWhiteSpace(itemId)) return 0;
            if (string.Equals(itemType, "Quest", StringComparison.OrdinalIgnoreCase)) return 0;
            if (itemId == "serum_vial" || itemId == "catalyst_core" || itemId == "gold_coin") return 0;

            ShopCatalog cat = ActiveCatalog != null ? ActiveCatalog : ResolveDefaultCatalog();
            if (cat != null && cat.items != null)
            {
                for (int i = 0; i < cat.items.Count; i++)
                {
                    ShopItemData entry = cat.items[i];
                    if (entry != null && string.Equals(entry.itemId, itemId, StringComparison.OrdinalIgnoreCase))
                    {
                        return Mathf.Max(0, entry.sellPrice);
                    }
                }
            }

            // Giá bán mặc định cho các vật phẩm nhặt được trong game
            switch (itemId)
            {
                case "poison_thorn_spear": return 45;
                case "stone_hammer": return 35;
                case "backpack": return 40;
                case "torch": return 15;
                case "ladder": return 12;
                case "antidote_serum": return 15;
                case "health_syringe": return 10;
                case "poison_thorn":
                case "long_bone":
                case "spider_silk": return 8;
                default: return 5;
            }
        }

        public bool TrySellInventorySlot(int slotIndex)
        {
            InventoryManager inv = InventoryManager.Instance;
            if (inv == null || slotIndex < 0 || slotIndex >= inv.items.Count) return false;

            InventoryManager.SlotItem slot = inv.items[slotIndex];
            if (!CanSellItem(slot))
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("⚠️ Không thể bán vật phẩm nhiệm vụ hoặc vật phẩm này!");
                return false;
            }

            int sellPrice = GetSellPriceForItem(slot.itemId, slot.type);
            string soldName = slot.itemName;
            string soldId = slot.itemId;

            // Nếu đang trang bị và chỉ còn đúng 1 cái thì tự tháo trang bị trước khi bán
            if (slot.quantity <= 1)
            {
                if (soldId == "poison_thorn_spear" && inv.isSpearEquipped) inv.EquipSpear(false);
                if (soldId == "stone_hammer" && inv.isHammerEquipped) inv.EquipHammer(false);
                if (soldId == "torch" && inv.isTorchEquipped) inv.EquipTorch(false);
                if (soldId == "backpack" && inv.isBackpackEquipped) inv.EquipBackpack(false);
            }

            if (!inv.RemoveItem(soldId, 1))
            {
                GameAudioManager.PlayPuzzleError();
                return false;
            }

            WalletManager.EnsureInstance().RecordShopSellCoins(sellPrice, soldName);
            if (ActiveNpc != null)
            {
                ActiveNpc.PlayThankAnimation();
            }

            GameAudioManager.PlayClick(1.15f);
            ItemPickup.ShowToast($"💰 Đã bán 1 [{soldName}] (+{sellPrice} Xu)");

            OnItemSold?.Invoke(soldId, sellPrice);
            OnShopUpdated?.Invoke();
            return true;
        }

        private string GetStockKey(ShopItemData item)
        {
            string catName = ActiveCatalog != null ? ActiveCatalog.shopTitle : "DEFAULT";
            return $"{catName}::{item.itemId}";
        }

        private static bool IsKnownCoreItemId(string id)
        {
            switch (id)
            {
                case "health_syringe":
                case "antidote_serum":
                case "spider_silk":
                case "poison_thorn":
                case "long_bone":
                case "poison_thorn_spear":
                case "wood":
                case "stick":
                case "rope":
                case "cloth":
                case "stone":
                case "coal":
                case "torch":
                case "ladder":
                case "backpack":
                case "stone_hammer":
                case "serum_vial":
                case "catalyst_core":
                    return true;
                default:
                    return false;
            }
        }

        private static ShopCatalog CreateRuntimeFallbackCatalog()
        {
            ShopCatalog cat = ScriptableObject.CreateInstance<ShopCatalog>();
            cat.name = "RuntimeFallbackShopCatalog";
            cat.shopTitle = "CỬA HÀNG NANO";
            cat.greetingMessage = "Chào người sống sót! Chọn trang bị, thuốc hồi phục hoặc nguyên liệu chế tạo.";
            cat.allowSelling = true;
            cat.items = new List<ShopItemData>
            {
                MakeRuntimeItem("health_syringe", "Ống Tiêm Sinh Lực", "Hồi ngay +30 HP cho nhân vật (Phím nhanh: H).", ShopItemCategory.Consumable, 25, 10, 1, -1, 30f, "Consumable"),
                MakeRuntimeItem("antidote_serum", "Huyết Thanh Giải Độc", "Giảm ngay 25% Thanh Độc Tố (Phím nhanh: V).", ShopItemCategory.Consumable, 35, 15, 1, -1, 0f, "Consumable"),
                MakeRuntimeItem("torch", "Đuốc Phát Sáng", "Soi sáng đường hầm tối và đốt mạng nhện chắn lối.", ShopItemCategory.WeaponTool, 40, 15, 1, 3, 0f, "Tool"),
                MakeRuntimeItem("ladder", "Thang Leo", "Đặt xuống đất và leo lên vị trí cao trong phòng.", ShopItemCategory.WeaponTool, 35, 12, 1, 5, 0f, "Tool"),
                MakeRuntimeItem("backpack", "Balo 24 Ô", "Trang bị để nâng sức chứa Túi Đồ từ 12 ô lên 24 ô.", ShopItemCategory.WeaponTool, 90, 40, 1, 1, 0f, "Tool"),
                MakeRuntimeItem("stone_hammer", "Búa Đá Chiến", "Vũ khí cận chiến uy lực (+18 Sát thương mỗi đòn).", ShopItemCategory.WeaponTool, 85, 35, 1, 1, 0f, "Weapon"),
                MakeRuntimeItem("poison_thorn_spear", "Giáo Gai Độc", "Vũ khí tầm xa sắc bén (+25 Sát thương & mở rộng tầm đánh).", ShopItemCategory.WeaponTool, 120, 45, 1, 1, 0f, "Weapon"),
                MakeRuntimeItem("wood", "Gói Khúc Gỗ (x3)", "3 Khúc Gỗ dùng để chế tạo Balo và dụng cụ.", ShopItemCategory.Material, 18, 5, 3, -1, 0f, "Material"),
                MakeRuntimeItem("stick", "Gói Cây Gậy (x3)", "3 Cây Gậy dùng chế tạo Đuốc, Thang Leo, Búa Đá.", ShopItemCategory.Material, 15, 5, 3, -1, 0f, "Material"),
                MakeRuntimeItem("coal", "Gói Than Đen (x2)", "2 Than Đen dùng chế tạo Đuốc Phát Sáng.", ShopItemCategory.Material, 16, 5, 2, -1, 0f, "Material")
            };
            return cat;
        }

        private static ShopCatalog CreateRuntimeFallbackVipCatalog()
        {
            ShopCatalog cat = ScriptableObject.CreateInstance<ShopCatalog>();
            cat.name = "RuntimeFallbackVipShopCatalog";
            cat.shopTitle = "CỬA HÀNG VIP HOÀNG KIM";
            cat.greetingMessage = "Chào khách VIP! Sử dụng Đồng Vàng (từ Nạp Tiền) để sở hữu gói trang bị cao cấp.";
            cat.currencyType = ShopCurrencyType.Gold;
            cat.allowSelling = false;
            cat.items = new List<ShopItemData>
            {
                MakeRuntimeItem("health_syringe", "Gói VIP Ống Tiêm Sinh Lực", "Nhận ngay 5 Ống Tiêm Sinh Lực (+30 HP mỗi ống, Phím H) cho các trận đấu Boss.", ShopItemCategory.Consumable, 30, 0, 5, -1, 30f, "Consumable"),
                MakeRuntimeItem("antidote_serum", "Gói VIP Huyết Thanh Giải Độc", "Nhận ngay 5 Huyết Thanh Giải Độc (-25% Độc mỗi ống, Phím V) vượt mọi bẫy độc.", ShopItemCategory.Consumable, 40, 0, 5, -1, 0f, "Consumable"),
                MakeRuntimeItem("poison_thorn_spear", "Giáo Gai Độc (VIP)", "Vũ khí tối thượng +25 Sát thương & tầm đánh siêu xa — mở khóa ngay bằng Đồng Vàng.", ShopItemCategory.WeaponTool, 80, 0, 1, 1, 0f, "Weapon"),
                MakeRuntimeItem("stone_hammer", "Búa Đá Chiến (VIP)", "Vũ khí cận chiến uy lực (+18 Sát thương mỗi đòn) — trang bị ngay không cần chế tạo.", ShopItemCategory.WeaponTool, 55, 0, 1, 1, 0f, "Weapon"),
                MakeRuntimeItem("backpack", "Balo 24 Ô (VIP)", "Nâng cấp ngay sức chứa Túi Đồ từ 12 ô lên 24 ô cho hành trình 7 Map.", ShopItemCategory.WeaponTool, 60, 0, 1, 1, 0f, "Tool"),
                MakeRuntimeItem("torch", "Bộ Đuốc VIP", "Nhận ngay 3 Đuốc Phát Sáng để soi đường hầm tối và đốt mạng nhện Phòng 4.", ShopItemCategory.WeaponTool, 35, 0, 3, 5, 0f, "Tool"),
                MakeRuntimeItem("ladder", "Bộ Thang Leo VIP", "Nhận ngay 3 Thang Leo để dễ dàng vượt chướng ngại và leo lên tầng cao.", ShopItemCategory.WeaponTool, 30, 0, 3, 5, 0f, "Tool")
            };
            return cat;
        }

        private static ShopItemData MakeRuntimeItem(
            string id, string name, string desc, ShopItemCategory category,
            int buyPrice, int sellPrice, int bundleQty, int maxStock, float heal, string invType)
        {
            ShopItemData data = ScriptableObject.CreateInstance<ShopItemData>();
            data.name = "Runtime_" + id;
            data.itemId = id;
            data.displayName = name;
            data.description = desc;
            data.category = category;
            data.buyPrice = buyPrice;
            data.sellPrice = sellPrice;
            data.bundleQuantity = bundleQty;
            data.maxStock = maxStock;
            data.healAmount = heal;
            data.inventoryItemType = invType;
            return data;
        }
    }
}
