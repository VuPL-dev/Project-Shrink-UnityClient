using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Hệ thống Quản Lý Túi Đồ & Bàn Chế Tạo kiểu Minecraft (Inventory & Crafting System):
/// - Phím B / Tab: Bật / Tắt Túi Đồ.
/// - Phím C: Bật / Tắt Bàn Chế Tạo (Lưới 3x3).
/// - Góc bên phải: SÁCH CÔNG THỨC (Minecraft Recipe Book) hiển thị mẫu 3x3 và nút [⚡ Xếp Tự Động].
/// - 5 Công thức chế tạo:
///   1. Giáo Gai Độc: Gai Độc + Mạng Nhện + Xương Dài (+25 DMG, tầm đánh xa).
///   2. Đuốc Phát Sáng: Than + Cây Gậy (Phát sáng ấm áp quanh người chơi).
///   3. Thang Leo: 3 Cây Gậy / Dây Thừng (Đặt xuống đất, lại gần bấm W / Space leo lên cao).
///   4. Balo 24 Ô: Dây Thừng + Vải + Gỗ (Tăng sức chứa túi đồ từ 12 ô lên 24 ô).
///   5. Búa Đá Chiến: Đá + Dây Thừng + Cây Gậy (+18 DMG).
/// - Cung cấp sẵn nguyên liệu chế tạo ở đầu game để test thuận tiện.
/// </summary>
public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }
    public static event Action<string, int> OnItemAdded;
    public static event Action<string, int> OnItemCrafted;

    [System.Serializable]
    public class SlotItem
    {
        public string itemId;
        public string itemName;
        public string description;
        public int quantity;
        public int maxStack = 64;
        public float healAmount = 30f;
        public string type = "Consumable"; // "Consumable", "Material", "Weapon", "Tool"

        public SlotItem(string id, string name, string desc, int qty, float heal = 30f, string itemType = "Consumable")
        {
            itemId = id;
            itemName = name;
            description = desc;
            quantity = qty;
            healAmount = heal;
            type = itemType;
        }
    }

    public class RecipeDefinition
    {
        public string recipeId;
        public string resultId;
        public int resultQuantity;
        public string recipeName;
        public string statsDesc;
        public string shortDesc;
        public string[] pattern; // 9 phần tử đại diện cho 3x3
        public Dictionary<string, int> requiredItems;

        public RecipeDefinition(string resId, int resQty, string name, string stats, string desc, string[] pat, Dictionary<string, int> req, string recId = "")
        {
            recipeId = string.IsNullOrEmpty(recId) ? ("RECIPE_" + resId.ToUpperInvariant()) : recId;
            resultId = resId;
            resultQuantity = resQty;
            recipeName = name;
            statsDesc = stats;
            shortDesc = desc;
            pattern = pat;
            requiredItems = req;
        }
    }

    public struct CraftResult
    {
        public string itemId;
        public int quantity;
    }

    [Header("1. Phím Bật / Tắt Túi Đồ & Chế Tạo")]
    public KeyCode toggleKey = KeyCode.B;
    public KeyCode altToggleKey = KeyCode.Tab;
    public KeyCode craftingKey = KeyCode.C;
    public bool isInventoryOpen = false;
    public bool isCraftingOpen = false;

    [Header("2. Cấu Trúc Túi Đồ")]
    public int totalSlots = 12; // Mặc định 12 ô, khi trang bị Balo tăng lên 24 ô
    public List<SlotItem> items = new List<SlotItem>();
    public int selectedSlotIndex = -1;

    [Header("3. Trạng Thái Trang Bị")]
    public bool isSpearEquipped = false;
    public float spearBonusDamage = 25f;
    [Range(0.25f, 2.5f)]
    public float spearSizeMultiplier = 1.0f;
    [Header("Tinh Chỉnh Gắn Tay Giáo Gai Độc")]
    public Vector3 spearForwardOffset = new Vector3(0.0002f, -0.0005f, 0.0008f);
    public Vector3 spearRotation = new Vector3(65f, 0f, 0f);

    public bool isHammerEquipped = false;
    public float hammerBonusDamage = 18f;
    public Vector3 hammerLocalPosition = new Vector3(-0.002f, 0.035f, 0.005f);
    public Vector3 hammerLocalRotation = new Vector3(15f, 0f, -10f);

    public bool isTorchEquipped = false;
    public Vector3 torchLocalPosition = new Vector3(0.002f, 0.035f, 0.005f);
    public Vector3 torchLocalRotation = new Vector3(15f, 0f, 10f);

    public bool isBackpackEquipped = false;
    [Range(0.25f, 2.5f)]
    public float backpackSizeMultiplier = 1.0f;
    public Vector3 backpackLocalPosition = new Vector3(0f, 0.02f, -0.15f);
    public Vector3 backpackLocalRotation = new Vector3(0f, 180f, 0f);

    [Header("4. Cấu Hình Backend API")]
    public string apiBaseUrl = "http://localhost:3000";
    public bool syncWithDatabase = true;
    public bool giveStarterTestItems = false;

    private PlayerHealth playerHealth;
    private PlayerController playerController;

    private GameObject equippedSpearObject;
    private GameObject equippedHammerObject;
    private GameObject equippedTorchObject;
    private GameObject equippedBackpackObject;
    private Light torchLight;

    private Transform cachedRightHandBone;
    private Transform cachedRightHandPalmBone;
    private Transform cachedLeftHandBone;
    private Transform cachedLeftHandPalmBone;
    private Transform cachedSpineBone;
    private Transform lastSearchedBoneRoot;
    private Transform cachedSpearModelTransform;
    private Transform cachedBackpackModelTransform;
    private bool backendReachable = false;
    private string lastSyncedSignature = "";

    // Lưới chế tạo 3x3 (index = hàng * 3 + cột). Rỗng = ô trống.
    private readonly string[] craftGrid = new string[9];
    private readonly Rect[] craftCellRects = new Rect[9];
    private Rect craftOutRect;
    private Vector2 inventoryScrollPos = Vector2.zero;
    private Vector2 recipeScrollPos = Vector2.zero;
    private Vector2 shopScrollPos = Vector2.zero;

    [System.Serializable]
    public class NanoShopProductEntry
    {
        public string itemId;
        public string itemName;
        public string description;
        public int price;
        public int stockCount = -1;
        public string currencyType = "Gold";
    }

    private static readonly List<NanoShopProductEntry> s_nanoShopProducts = new List<NanoShopProductEntry>
    {
        new NanoShopProductEntry { itemId = "health_syringe", itemName = "Ống Máu", description = "Ống Tiêm Sinh Lực (+30 HP)", price = 25, stockCount = -1 },
        new NanoShopProductEntry { itemId = "antidote_serum", itemName = "Giải Độc", description = "Huyết Thanh Giải Độc (-25% Độc)", price = 35, stockCount = -1 },
    };
    private static bool s_economyInitialized = false;
    private static int s_lastAppliedCoinsRevision = -1;
    private static int s_lastAppliedGoldRevision = -1;
    private static int s_lastServerUserCoins = -1;
    private static int s_lastServerUserGold = -1;
    private static bool s_suppressNextCoinSync = false;
    private static bool s_suppressNextGoldSync = false;
    private static bool s_welcomeToastShown = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNanoShopStaticState()
    {
        s_economyInitialized = false;
        s_lastAppliedCoinsRevision = -1;
        s_lastAppliedGoldRevision = -1;
        s_lastServerUserCoins = -1;
        s_lastServerUserGold = -1;
        s_suppressNextCoinSync = false;
        s_suppressNextGoldSync = false;
        s_welcomeToastShown = false;
        s_nanoShopProducts.Clear();
        s_nanoShopProducts.Add(new NanoShopProductEntry { itemId = "health_syringe", itemName = "Ống Máu", description = "Ống Tiêm Sinh Lực (+30 HP)", price = 25, stockCount = -1 });
        s_nanoShopProducts.Add(new NanoShopProductEntry { itemId = "antidote_serum", itemName = "Giải Độc", description = "Huyết Thanh Giải Độc (-25% Độc)", price = 35, stockCount = -1 });
    }

    // Trạng thái kéo thả
    private string dragItemId = null;
    private int dragFromInv = -1;
    private int dragFromCell = -1;

    private static Texture2D cachedSyringeIcon;

    // Danh sách 5 Công Thức Chế Tạo
    public static readonly List<RecipeDefinition> AllRecipes = new List<RecipeDefinition>
    {
        // 1. Giáo Gai Độc
        new RecipeDefinition(
            "poison_thorn_spear", 1, "Giáo Gai Độc", "+25 Sát Thương, Tăng Tầm Đánh",
            "Cán Xương Dài buộc Mạng Nhện và mũi Gai Độc cực bén.",
            new string[] {
                null, "poison_thorn", null,
                null, "spider_silk", null,
                null, "long_bone", null
            },
            new Dictionary<string, int> { { "poison_thorn", 1 }, { "spider_silk", 1 }, { "long_bone", 1 } }
        ),

        // 2. Đuốc Phát Sáng
        new RecipeDefinition(
            "torch", 4, "Đuốc Phát Sáng", "Chiếu Sáng Ấm Áp Quanh Người",
            "Than Đen kết hợp Cây Gậy tạo thành đuốc soi sáng.",
            new string[] {
                null, "coal", null,
                null, "stick", null,
                null, null, null
            },
            new Dictionary<string, int> { { "coal", 1 }, { "stick", 1 } }
        ),

        // 3. Thang Leo
        new RecipeDefinition(
            "ladder", 2, "Thang Leo", "Đặt Xuống Đất, Leo Lên Cao",
            "Gậy và Dây Thừng bện thành thang leo lên các kệ, đồ vật cao.",
            new string[] {
                null, "stick", null,
                null, "rope", null,
                null, "stick", null
            },
            new Dictionary<string, int> { { "stick", 2 }, { "rope", 1 } }
        ),

        // 4. Balo 24 Ô
        new RecipeDefinition(
            "backpack", 1, "Balo 24 Ô", "Mở Rộng Túi Đồ Từ 12 Lên 24 Ô",
            "Dây Thừng thắt các tấm Vải bền tạo thành Balo phiêu lưu.",
            new string[] {
                null, "rope", null,
                "cloth", "wood", "cloth",
                "cloth", "cloth", "cloth"
            },
            new Dictionary<string, int> { { "rope", 1 }, { "wood", 1 }, { "cloth", 5 } }
        ),

        // 5. Búa Đá Chiến
        new RecipeDefinition(
            "stone_hammer", 1, "Búa Đá Chiến", "+18 Sát Thương Đập Mạnh",
            "Khối Đá mài sắc buộc chặt vào Cây Gậy bằng Dây Thừng.",
            new string[] {
                null, "stone", null,
                null, "rope", null,
                null, "stick", null
            },
            new Dictionary<string, int> { { "stone", 1 }, { "rope", 1 }, { "stick", 1 } }
        ),

        // 6. Công Thức Nhỏ 1/2: Tinh Chất Kháng Độc
        new RecipeDefinition(
            "antidote_essence", 1, "Tinh Chất Kháng Độc", "Nguyên Liệu 1/2 • Thuốc Hóa Lớn",
            "Lọc độc tố từ 2 Gai Độc qua Than Đen và Vải để chiết xuất Tinh Chất Kháng Độc tinh khiết.",
            new string[] {
                null, "poison_thorn", null,
                "cloth", "coal", "poison_thorn",
                null, null, null
            },
            new Dictionary<string, int> { { "poison_thorn", 2 }, { "coal", 1 }, { "cloth", 1 } },
            "RECIPE_ANTIDOTE_ESSENCE"
        ),

        // 7. Công Thức Nhỏ 2/2: Dung Dịch Phóng Đại Nano
        new RecipeDefinition(
            "growth_catalyst", 1, "Dung Dịch Phóng Đại Nano", "Nguyên Liệu 2/2 • Thuốc Hóa Lớn",
            "Tổng hợp Ống Tiêm Sinh Lực, Mạng Nhện và Xương Dài tạo chất xúc tác phục hồi kích thước.",
            new string[] {
                null, "health_syringe", null,
                "spider_silk", "long_bone", null,
                null, null, null
            },
            new Dictionary<string, int> { { "health_syringe", 1 }, { "spider_silk", 1 }, { "long_bone", 1 } },
            "RECIPE_GROWTH_CATALYST"
        ),

        // 8. Công Thức Lớn: Thuốc Giải Độc Hóa Lớn
        new RecipeDefinition(
            "giant_antidote_elixir", 1, "Thuốc Giải Độc Hóa Lớn", "Giải 100% Độc • Hóa Lớn • Good Ending",
            "Ghép 2 công thức nhỏ (Tinh Chất Kháng Độc + Dung Dịch Phóng Đại Nano) với Huyết Thanh Giải Độc. Xóa sạch 100% độc và hóa lớn trở về kích thước ban đầu!",
            new string[] {
                null, "antidote_essence", null,
                "antidote_serum", "growth_catalyst", null,
                null, null, null
            },
            new Dictionary<string, int> { { "antidote_essence", 1 }, { "growth_catalyst", 1 }, { "antidote_serum", 1 } },
            "RECIPE_GIANT_ANTIDOTE_ELIXIR"
        )
    };

    // Cache toàn bộ GUIStyle để chống tạo rác bộ nhớ (Zero GC Allocation)
    private static GUIStyle s_titleStyle;
    private static GUIStyle s_tabBtnStyle;
    private static GUIStyle s_closeBtnStyle;
    private static GUIStyle s_slotItemStyle;
    private static GUIStyle s_slotQtyStyle;
    private static GUIStyle s_selTitleStyle;
    private static GUIStyle s_statStyle;
    private static GUIStyle s_descStyle;
    private static GUIStyle s_actionBtnStyle;
    private static GUIStyle s_hintStyle;
    private static GUIStyle s_hudQtyStyle;
    private static GUIStyle s_hudNameStyle;
    private static GUIStyle s_hudKeyStyle;
    private static GUIStyle s_craftHeaderStyle;
    private static GUIStyle s_craftStatusStyle;
    private static GUIStyle s_recipeCardStyle;
    private static GUIStyle s_recipeBtnStyle;

    private static void EnsureGuiStylesInitialized()
    {
        if (s_titleStyle != null) return;

        s_titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, fontSize = 20 };
        s_titleStyle.normal.textColor = new Color(1f, 0.88f, 0.32f);

        s_tabBtnStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 14, alignment = TextAnchor.MiddleCenter };
        s_tabBtnStyle.normal.textColor = Color.white;

        s_closeBtnStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 18 };

        s_slotItemStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontSize = 11, fontStyle = FontStyle.Bold };
        s_slotItemStyle.normal.textColor = new Color(0.50f, 1f, 0.72f);

        s_slotQtyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontSize = 13, fontStyle = FontStyle.Bold };
        s_slotQtyStyle.normal.textColor = Color.yellow;

        s_selTitleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontStyle = FontStyle.Bold, fontSize = 17, wordWrap = true };
        s_selTitleStyle.normal.textColor = new Color(0.38f, 1f, 0.72f);

        s_statStyle = new GUIStyle(GUI.skin.label) { richText = true, fontStyle = FontStyle.Bold, fontSize = 14 };
        s_statStyle.normal.textColor = Color.white;

        s_descStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 13, fontStyle = FontStyle.Normal };
        s_descStyle.normal.textColor = new Color(0.92f, 0.95f, 0.98f);

        s_actionBtnStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 14, alignment = TextAnchor.MiddleCenter };
        s_actionBtnStyle.normal.textColor = Color.white;

        s_hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontStyle = FontStyle.Bold, fontSize = 14 };
        s_hintStyle.normal.textColor = new Color(0.82f, 0.88f, 0.94f);

        s_hudQtyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold, fontSize = 15 };
        s_hudQtyStyle.normal.textColor = Color.yellow;

        s_hudNameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 14 };
        s_hudNameStyle.normal.textColor = new Color(0.38f, 1f, 0.68f);

        s_hudKeyStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 12 };
        s_hudKeyStyle.normal.textColor = new Color(0.92f, 0.95f, 0.98f);

        s_craftHeaderStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 16 };
        s_craftHeaderStyle.normal.textColor = new Color(1f, 0.90f, 0.38f);

        s_craftStatusStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 12, wordWrap = true, richText = true };
        s_craftStatusStyle.normal.textColor = new Color(0.80f, 0.92f, 0.85f);

        s_recipeCardStyle = new GUIStyle(GUI.skin.box);
        s_recipeBtnStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = 12, alignment = TextAnchor.MiddleCenter };
    }

    public class ServerItemInfo
    {
        public string itemId;
        public string name;
        public string description;
        public string type;
        public float heal;
        public float damage;
    }

    public class ServerEnemyInfo
    {
        public string enemyId;
        public float hp;
        public float damage;
        public float speed;
        public float attackRange;
        public float detectionRange;
        public string dropItemId;
        public float dropRate;
    }

    public static readonly Dictionary<string, ServerItemInfo> ServerItemCache = new Dictionary<string, ServerItemInfo>();
    public static readonly Dictionary<string, ServerEnemyInfo> ServerEnemyCache = new Dictionary<string, ServerEnemyInfo>();

    // =========================================================================
    // ĐỊNH NGHĨA VẬT PHẨM & ICON
    // =========================================================================
    public static void GetItemDefinition(string id, out string name, out string desc, out float heal, out string type)
    {
        heal = 0f;
        if (!string.IsNullOrEmpty(id) && ServerItemCache.TryGetValue(id, out var sItem))
        {
            name = sItem.name;
            desc = sItem.description;
            heal = sItem.heal;
            type = sItem.type;
            return;
        }
        switch (id)
        {
            case "spider_silk":
                name = "Mạng Nhện"; type = "Material";
                desc = "Tơ nhện siêu bền kết tinh từ Bọ Cánh Cứng Độc. Nguyên liệu làm Giáo Gai Độc trên Bàn Chế Tạo (Phím C).";
                break;
            case "poison_thorn":
                name = "Gai Độc"; type = "Material";
                desc = "Chiếc gai nhọn chứa nọc độc cực mạnh. Dùng làm mũi Giáo Gai Độc (Phím C).";
                break;
            case "long_bone":
                name = "Xương Dài"; type = "Material";
                desc = "Khúc xương cứng cáp rơi ra từ Kiến Khổng Lồ. Dùng làm cán Giáo Gai Độc (Phím C).";
                break;
            case "poison_thorn_spear":
                name = "Giáo Gai Độc"; type = "Weapon";
                desc = "Vũ khí chế tạo từ Xương Dài, Mạng Nhện và Gai Độc. Tăng +25 Sát Thương mỗi đòn và mở rộng tầm đánh!";
                break;
            case "wood":
                name = "Khúc Gỗ"; type = "Material";
                desc = "Khúc gỗ tự nhiên chắc chắn. Dùng để chế tạo Balo 24 Ô và các công cụ khác.";
                break;
            case "stick":
                name = "Cây Gậy"; type = "Material";
                desc = "Cành cây thon dài dẻo dai. Dùng để chế tạo Đuốc, Thang Leo, Búa Đá.";
                break;
            case "rope":
                name = "Dây Thừng"; type = "Material";
                desc = "Bó dây thừng bện xoắn bền bỉ. Dùng để buộc Thang Leo, Balo 24 Ô, Búa Đá.";
                break;
            case "cloth":
                name = "Cuộn Vải"; type = "Material";
                desc = "Súc vải lanh mềm nhẹ nhưng bền dai. Nguyên liệu chính may Balo 24 Ô.";
                break;
            case "stone":
                name = "Khối Đá"; type = "Material";
                desc = "Khối đá mài góc cạnh cứng rắn. Nguyên liệu chế tạo Búa Đá Chiến (+18 DMG).";
                break;
            case "coal":
                name = "Than Đen"; type = "Material";
                desc = "Mẩu than cháy âm ỉ tỏa nhiệt. Dùng với Cây Gậy để chế tạo Đuốc Phát Sáng.";
                break;
            case "torch":
                name = "Đuốc Phát Sáng"; type = "Tool";
                desc = "Đuốc cầm tay tỏa ánh sáng ấm áp, xua tan bóng tối quanh nhân vật khi khám phá phòng.";
                break;
            case "ladder":
                name = "Thang Leo"; type = "Tool";
                desc = "Thang gỗ chắc chắn. Bấm Sử Dụng để đặt xuống đất, tiến lại gần bấm W / Space để leo lên cao!";
                break;
            case "backpack":
                name = "Balo 24 Ô"; type = "Tool";
                desc = "Balo da thám hiểm tiện lợi. Khi trang bị sẽ tăng dung lượng Túi Đồ từ 12 ô lên 24 ô!";
                break;
            case "stone_hammer":
                name = "Búa Đá Chiến"; type = "Weapon";
                desc = "Búa đá nặng gắn chặt vào cán gỗ. Tăng +18 Sát Thương mỗi đòn đánh uy lực!";
                break;
            case "serum_vial":
                name = "Lọ Hợp Chất"; type = "Quest";
                desc = "Lọ hợp chất huyết thanh phát sáng dùng để pha chế Lõi Kích Hoạt trong Máy Ly Tâm.";
                break;
            case "catalyst_core":
                name = "Lõi Kích Hoạt (Catalyst Core)"; type = "Quest";
                desc = "Lõi năng lượng huyết thanh ổn định áp suất. Dùng để mở cổng và lắp vào bệ Máy Phục Hồi Kích Thước (Map 7).";
                break;
            case "antidote_serum":
                name = "Huyết Thanh Giải Độc"; type = "Consumable"; heal = 0f;
                desc = "Dung dịch trung hòa độc tố sinh học nano. Giảm ngay 25% Thanh Độc Tố cho người chơi (Phím tắt nhanh: [2] hoặc [V]).";
                break;
            case "antidote_essence":
                name = "Tinh Chất Kháng Độc"; type = "Material"; heal = 0f;
                desc = "Chiết xuất kháng độc tinh khiết lọc từ Gai Độc, Than Đen và Vải. Thành phần 1/2 để chế tạo [Thuốc Giải Độc Hóa Lớn].";
                break;
            case "growth_catalyst":
                name = "Dung Dịch Phóng Đại Nano"; type = "Material"; heal = 0f;
                desc = "Chất xúc tác sinh học kích thích tế bào phục hồi kích thước ban đầu. Thành phần 2/2 để chế tạo [Thuốc Giải Độc Hóa Lớn].";
                break;
            case "giant_antidote_elixir":
                name = "Thuốc Giải Độc Hóa Lớn"; type = "Consumable"; heal = 0f;
                desc = "Công thức lớn giải sạch 100% Độc Tố và hóa lớn cơ thể trở về kích thước ban đầu. Điều kiện bắt buộc mở Good Ending Map 7 (Phím tắt: [3]).";
                break;
            case "gold_coin":
                name = "Đồng Xu Nano"; type = "Currency"; heal = 0f;
                desc = "Tiền tệ trong game. Dùng để mua Ống Tiêm Hồi Máu hoặc Huyết Thanh Giải Độc ngay trong Túi Đồ [B].";
                break;
            case "research_usb":
                name = "USB Dữ Liệu Nghiên Cứu"; type = "Quest"; heal = 0f;
                desc = "Ổ USB chứa toàn bộ dữ liệu thí nghiệm tối mật của Dự Án Thu Nhỏ. Cần thu thập để mở khóa kết cục hoàn chỉnh.";
                break;
            default:
                name = "Ống Tiêm Sinh Lực"; type = "Consumable"; heal = 30f;
                desc = "Ống tiêm chứa dung dịch nano sinh học, hồi phục 30 HP tức thì cho cơ thể thu nhỏ.";
                break;
        }
    }

    private static readonly Dictionary<string, Texture2D> s_loadedIcons = new Dictionary<string, Texture2D>();

    public static Texture2D GetItemIconTexture(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return GetSyringeIconTexture();

        if (s_loadedIcons.TryGetValue(itemId, out var cachedTex) && cachedTex != null)
            return cachedTex;

        Texture2D resTex = Resources.Load<Texture2D>("ItemIcons/" + itemId);
        if (resTex != null)
        {
            s_loadedIcons[itemId] = resTex;
            return resTex;
        }

        if (itemId == "health_syringe") return GetSyringeIconTexture();
        if (itemId == "bandage" || itemId.Contains("bandage") || itemId.Contains("gac")) return GetBandageIconTexture();
        if (itemId == "antidote_essence") return GetProceduralFlaskIcon("antidote_essence", new Color(0.13f, 0.83f, 0.65f), new Color(0.20f, 0.92f, 0.72f));
        if (itemId == "growth_catalyst") return GetProceduralFlaskIcon("growth_catalyst", new Color(0.96f, 0.62f, 0.08f), new Color(1.00f, 0.82f, 0.25f));
        if (itemId == "giant_antidote_elixir") return GetProceduralFlaskIcon("giant_antidote_elixir", new Color(0.08f, 0.75f, 1.00f), new Color(0.98f, 0.84f, 0.16f));
        Texture2D baked = ItemModelFactory.GetIcon(itemId);
        if (baked != null) return baked;
        return ItemModelFactory.GetFallbackIcon(itemId);
    }

    private static Texture2D GetProceduralFlaskIcon(string key, Color liquidColor, Color glowColor)
    {
        if (s_loadedIcons.TryGetValue(key, out var cached) && cached != null)
            return cached;

        int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float cx = size * 0.5f;
        float bodyCy = size * 0.42f;
        float bodyR = size * 0.28f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color col = new Color(0.05f, 0.09f, 0.14f, 0.94f);
                float dx = x - cx;
                float dy = y - bodyCy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                // Subtle outer aura
                if (dist < bodyR + 18f)
                {
                    float aura = 1f - Mathf.Clamp01((dist - bodyR) / 18f);
                    col = Color.Lerp(col, glowColor, aura * 0.24f);
                }

                // Cork stopper (top)
                if (Mathf.Abs(dx) <= 10f && y >= 98 && y <= 112)
                {
                    col = new Color(0.76f, 0.56f, 0.36f, 1f);
                }
                // Flask neck
                else if (Mathf.Abs(dx) <= 13f && y >= 76 && y < 100)
                {
                    bool edge = Mathf.Abs(dx) >= 10f;
                    col = edge ? new Color(0.85f, 0.96f, 1f, 0.95f) : new Color(0.75f, 0.92f, 1f, 0.32f);
                }
                // Flask round body
                if (dist <= bodyR)
                {
                    if (dist >= bodyR - 3.5f)
                    {
                        col = new Color(0.86f, 0.97f, 1f, 0.98f);
                    }
                    else if (y <= bodyCy + 10f)
                    {
                        float grad = Mathf.Clamp01((y - (bodyCy - bodyR)) / (bodyR + 10f));
                        col = Color.Lerp(liquidColor * 0.72f, liquidColor, grad);
                        col.a = 0.96f;
                    }
                    else
                    {
                        col = Color.Lerp(col, new Color(0.80f, 0.95f, 1f, 1f), 0.22f);
                    }

                    // Specular highlight
                    float hlDist = Mathf.Sqrt((dx + 12f) * (dx + 12f) + (dy - 8f) * (dy - 8f));
                    if (hlDist < 7f)
                    {
                        col = Color.Lerp(col, Color.white, (1f - hlDist / 7f) * 0.75f);
                    }
                }

                // Crisp border
                if (x < 3 || x >= size - 3 || y < 3 || y >= size - 3)
                {
                    col = Color.Lerp(glowColor, Color.white, 0.2f);
                    col.a = 0.9f;
                }

                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply(false, true);
        s_loadedIcons[key] = tex;
        return tex;
    }

    private static Texture2D cachedBandageIcon;

    public static Texture2D GetBandageIconTexture()
    {
        if (cachedBandageIcon != null) return cachedBandageIcon;

        int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float cx = size * 0.5f;
        float cy = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color col = new Color(0f, 0f, 0f, 0f);
                float dx = x - cx;
                float dy = y - cy;
                float distCenter = Mathf.Sqrt(dx * dx + dy * dy);

                if (distCenter < 58f)
                {
                    float glow = Mathf.Clamp01(1f - (distCenter / 58f));
                    col = new Color(0.15f, 0.55f, 0.45f, glow * 0.45f);
                }

                float absX = Mathf.Abs(dx);
                float absY = Mathf.Abs(dy);

                if (absX <= 38f && absY <= 26f)
                {
                    float weave = Mathf.Sin(x * 0.8f) * Mathf.Cos(y * 0.8f) * 0.06f;
                    float shade = 0.92f - (absX / 42f) * 0.15f - (absY / 30f) * 0.12f + weave;
                    col = new Color(shade, shade * 0.98f, shade * 0.94f, 1f);

                    if (absX >= 36f || absY >= 24f)
                        col = new Color(0.78f, 0.76f, 0.72f, 1f);

                    if (Mathf.Abs(dx - 12f) <= 1.2f || Mathf.Abs(dx + 12f) <= 1.2f)
                        col = new Color(0.82f, 0.80f, 0.76f, 1f);

                    bool inCrossV = Mathf.Abs(dx) <= 5.5f && Mathf.Abs(dy) <= 16f;
                    bool inCrossH = Mathf.Abs(dx) <= 16f && Mathf.Abs(dy) <= 5.5f;
                    if (inCrossV || inCrossH)
                        col = new Color(0.95f, 0.18f, 0.22f, 1f);
                }

                tex.SetPixel(x, y, col);
            }
        }

        tex.Apply();
        cachedBandageIcon = tex;
        return cachedBandageIcon;
    }

    public static Texture2D GetSyringeIconTexture()
    {
        if (cachedSyringeIcon != null) return cachedSyringeIcon;

        int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float cx = size * 0.5f;
        float cy = size * 0.5f;
        float cos45 = 0.70710678f;
        float sin45 = 0.70710678f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color col = new Color(0f, 0f, 0f, 0f);
                float dx = x - cx;
                float dy = y - cy;
                float distCenter = Mathf.Sqrt(dx * dx + dy * dy);

                if (distCenter < 56f)
                {
                    float glow = Mathf.Clamp01(1f - (distCenter / 56f));
                    col = new Color(0.06f, 0.25f, 0.18f, glow * 0.55f);
                }

                float u = dx * cos45 + dy * sin45;
                float v = -dx * sin45 + dy * cos45;
                float absV = Mathf.Abs(v);

                if (u >= 26f && u <= 50f)
                {
                    float halfWidth = Mathf.Lerp(1.6f, 0.4f, (u - 26f) / 24f);
                    if (absV <= halfWidth) col = new Color(0.85f, 0.95f, 1f, 1f);
                }
                if (u >= 19f && u < 26f && absV <= 4.8f) col = new Color(0.65f, 0.75f, 0.82f, 1f);
                if (u >= -20f && u < 19f && absV <= 13f)
                {
                    col = new Color(0.15f, 0.28f, 0.32f, 0.92f);
                    if (u >= -13f && u <= 18f && absV <= 10.2f)
                    {
                        float shade = 0.85f + 0.15f * Mathf.Cos((v / 10.2f) * 1.5f);
                        col = new Color(0.12f * shade, 0.95f * shade, 0.45f * shade, 1f);
                        if (v >= -6.5f && v <= -3.2f) col = Color.Lerp(col, new Color(0.75f, 1f, 0.85f, 1f), 0.65f);
                    }
                    if (u >= -17.5f && u < -13f && absV <= 10.5f) col = new Color(0.22f, 0.26f, 0.30f, 1f);
                    if (absV >= 10.5f) col = new Color(0.82f, 0.95f, 1f, 0.95f);
                }
                if (u >= -23.5f && u < -20f && absV <= 19f) col = new Color(0.72f, 0.80f, 0.86f, 1f);
                if (u >= -39f && u < -23.5f && absV <= 3.6f) col = new Color(0.62f, 0.70f, 0.78f, 1f);
                if (u >= -44f && u < -39f && absV <= 11.5f) col = new Color(0.20f, 0.88f, 0.48f, 1f);

                float mx = x - 27f;
                float my = y - 101f;
                if ((Mathf.Abs(mx) <= 3.2f && Mathf.Abs(my) <= 9.5f) || (Mathf.Abs(mx) <= 9.5f && Mathf.Abs(my) <= 3.2f))
                    col = new Color(0.25f, 1f, 0.55f, 1f);

                tex.SetPixel(x, y, col);
            }
        }

        tex.Apply();
        cachedSyringeIcon = tex;
        return cachedSyringeIcon;
    }

    // =========================================================================
    // VÒNG ĐỜI
    // =========================================================================
    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        isInventoryOpen = false;
        isCraftingOpen = false;
        selectedSlotIndex = -1;
        totalSlots = isBackpackEquipped ? 24 : 12;
        items.Clear();
        for (int i = 0; i < craftGrid.Length; i++) craftGrid[i] = null;
        ClearDrag();
    }

    void OnEnable()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        PlayerHealth.OnCoinsChanged -= HandleCoinsChangedForSync;
        if (equippedSpearObject != null) Destroy(equippedSpearObject);
        if (equippedHammerObject != null) Destroy(equippedHammerObject);
        if (equippedTorchObject != null) Destroy(equippedTorchObject);
        if (equippedBackpackObject != null) Destroy(equippedBackpackObject);
        if (Instance == this) Instance = null;
    }

    public static void ClearForFullRestart()
    {
        if (Instance == null) return;
        Instance.isInventoryOpen = false;
        Instance.isCraftingOpen = false;
        Instance.isSpearEquipped = false;
        Instance.isHammerEquipped = false;
        Instance.isTorchEquipped = false;
        Instance.isBackpackEquipped = false;
        Instance.items.Clear();
        if (Instance.equippedSpearObject != null) Destroy(Instance.equippedSpearObject);
        if (Instance.equippedHammerObject != null) Destroy(Instance.equippedHammerObject);
        if (Instance.equippedTorchObject != null) Destroy(Instance.equippedTorchObject);
        if (Instance.equippedBackpackObject != null) Destroy(Instance.equippedBackpackObject);
        Instance = null;
    }

    void Start()
    {
        playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInParent<PlayerHealth>() ?? FindAnyObjectByType<PlayerHealth>();
        playerController = GetComponent<PlayerController>() ?? GetComponentInParent<PlayerController>() ?? PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();

        // Nướng dần Icon 2D ở nền để tránh khựng frame đầu khi chuyển từ Login vào Map 1
        StartCoroutine(ItemModelFactory.BakeAllIconsCoroutine(3));

        // Chỉ cấp phát vật liệu test đầu game nếu bật giveStarterTestItems
        if (giveStarterTestItems)
        {
            GiveStarterMaterialsForTesting();
        }

        PlayerHealth.OnCoinsChanged -= HandleCoinsChangedForSync;
        PlayerHealth.OnCoinsChanged += HandleCoinsChangedForSync;

        // Tải dữ liệu game từ server (items, recipes, chỉ số nhân vật/quái, shop & xu)
        // Không làm ảnh hưởng gameplay nếu server offline - dùng hard-code fallback
        if (syncWithDatabase)
        {
            StartCoroutine(LoadGameDataFromServer(false));
            StartCoroutine(LiveSyncWithBackendRoutine());
        }
    }

    private void HandleCoinsChangedForSync(int newCoins)
    {
        if (s_suppressNextCoinSync || !syncWithDatabase) return;
        string token = GetActiveAuthToken();
        if (!string.IsNullOrEmpty(token) && gameObject.activeInHierarchy)
        {
            StartCoroutine(SyncPlayerCoinsToBackendRoutine(newCoins, token));
        }
    }

    private static string GetActiveAuthToken()
    {
        if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.CurrentToken))
            return AuthManager.Instance.CurrentToken;
        string t = PlayerPrefs.GetString("USER_JWT_TOKEN", "");
        if (!string.IsNullOrEmpty(t)) return t;
        return PlayerPrefs.GetString("auth_token", "");
    }

    private float lastImmediateShopSyncTime = -10f;

    /// <summary>Kéo ngay dữ liệu Shop/Admin mới nhất (tối đa 1 lần / 2 giây) — gọi khi mở Shop.</summary>
    public void TriggerImmediateShopSync()
    {
        if (!syncWithDatabase || !isActiveAndEnabled) return;
        if (Time.unscaledTime - lastImmediateShopSyncTime < 2f) return;
        lastImmediateShopSyncTime = Time.unscaledTime;
        StartCoroutine(LoadGameDataFromServer(true));
    }

    IEnumerator LiveSyncWithBackendRoutine()
    {
        var waitFast = new WaitForSecondsRealtime(5.0f);
        var waitOffline = new WaitForSecondsRealtime(10.0f);
        while (true)
        {
            yield return backendReachable ? waitFast : waitOffline;
            // Luôn thử lại kể cả khi lần đầu Backend chưa chạy -> không bao giờ ngừng đồng bộ vĩnh viễn
            if (syncWithDatabase)
            {
                yield return StartCoroutine(LoadGameDataFromServer(true));
            }
        }
    }

    /// <summary>
    /// Cung cấp vật liệu để chế tạo ở đầu game phục vụ test theo đúng yêu cầu người dùng
    /// </summary>
    public void GiveStarterMaterialsForTesting()
    {
        AddItemById("wood", 10);
        AddItemById("stick", 12);
        AddItemById("coal", 8);
        AddItemById("rope", 8);
        AddItemById("cloth", 8);
        AddItemById("stone", 8);
        AddItemById("spider_silk", 6);
        AddItemById("poison_thorn", 6);
        AddItemById("long_bone", 6);
        AddItemById("health_syringe", 4);
    }

    void Update()
    {
        if (PlayerHealth.IsPlayerDownOrGameOver
            || (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen)
        {
            return;
        }

        int tutLock = Map1QuestManager.ActiveTutorialStepLock;

        // Nhấn B, Tab để Bật / Tắt Túi Đồ
        if ((tutLock < 0 || tutLock == 6) && (InputCompat.GetKeyDown(toggleKey) || InputCompat.GetKeyDown(altToggleKey)))
        {
            if (isInventoryOpen && !isCraftingOpen) CloseAllWindows();
            else OpenInventoryTab();
        }

        // Nhấn C để Bật / Tắt Bàn Chế Tạo
        if ((tutLock < 0 || tutLock == 7) && InputCompat.GetKeyDown(craftingKey))
        {
            if (isInventoryOpen && isCraftingOpen) CloseAllWindows();
            else OpenCraftingTab();
        }

        // Thanh sử dụng nhanh 3 ô: Phím [1] Ống Tiêm, [2] Giải Độc Thường, [3] Thuốc Giải Độc Hóa Lớn
        if (tutLock < 0 && !isInventoryOpen && !PlayerHealth.IsPlayerDownOrGameOver
            && (EndingManager.Instance == null || !EndingManager.Instance.IsEndingActive))
        {
            if (InputCompat.GetKeyDown(KeyCode.Alpha1)) UseQuickSlot(0);
            else if (InputCompat.GetKeyDown(KeyCode.Alpha2)) UseQuickSlot(1);
            else if (InputCompat.GetKeyDown(KeyCode.Alpha3)) UseQuickSlot(2);
        }

        // Phím H: Sử dụng nhanh Ống Tiêm
        if (tutLock < 0 && !isInventoryOpen && items.Count > 0 && InputCompat.GetKeyDown(KeyCode.H))
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == "health_syringe")
                {
                    UseItemAt(i);
                    break;
                }
            }
        }

        // Phím V: Sử dụng nhanh Huyết Thanh Giải Độc (-25% Độc)
        if (tutLock < 0 && !isInventoryOpen && items.Count > 0 && InputCompat.GetKeyDown(KeyCode.V))
        {
            bool foundAntidote = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == "antidote_serum")
                {
                    foundAntidote = true;
                    UseItemAt(i);
                    break;
                }
            }
            if (!foundAntidote)
            {
                bool requireNpc = ProjectShrink.Shop.ShopManager.Instance == null || ProjectShrink.Shop.ShopManager.Instance.requireNpcToOpen;
                string hint = requireNpc
                    ? "🧪 Chưa có [Huyết Thanh Giải Độc]! Hãy đến gặp NPC Thương Nhân để mua bằng Xu (35 Xu)."
                    : "🧪 Chưa có [Huyết Thanh Giải Độc]! Mở Túi Đồ [B] để mua bằng Xu (35 Xu).";
                ItemPickup.ShowToast(hint);
            }
        }

        if (tutLock < 0 && isInventoryOpen && InputCompat.GetKeyDown(KeyCode.Escape))
        {
            CloseAllWindows();
        }

        // Phím F5: Đồng bộ tức thì dữ liệu từ Admin Web & Backend Server
        if (tutLock < 0 && InputCompat.GetKeyDown(KeyCode.F5))
        {
            StartCoroutine(LoadGameDataFromServer(false, true));
        }
    }

    public void EnsureBonesCached()
    {
        if (playerController == null)
            playerController = GetComponent<PlayerController>() ?? GetComponentInParent<PlayerController>() ?? PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();
        if (playerController == null) return;

        Transform searchRoot = playerController.transform.root != null ? playerController.transform.root : playerController.transform;
        if (lastSearchedBoneRoot == searchRoot && (cachedRightHandBone != null || cachedLeftHandBone != null || cachedSpineBone != null))
            return;
        if (lastSearchedBoneRoot == searchRoot)
            return;
        lastSearchedBoneRoot = searchRoot;

        Animator anim = playerController.GetComponentInChildren<Animator>();
        if (anim == null) anim = playerController.GetComponent<Animator>();
        if (anim == null && PlayerController.Instance != null) anim = PlayerController.Instance.GetComponentInChildren<Animator>();

        if (anim != null && anim.isHuman)
        {
            if (cachedRightHandBone == null) cachedRightHandBone = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (cachedRightHandPalmBone == null)
            {
                cachedRightHandPalmBone = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                if (cachedRightHandPalmBone == null) cachedRightHandPalmBone = anim.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            }
            if (cachedLeftHandBone == null) cachedLeftHandBone = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            if (cachedLeftHandPalmBone == null)
            {
                cachedLeftHandPalmBone = anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                if (cachedLeftHandPalmBone == null) cachedLeftHandPalmBone = anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            }
            if (cachedSpineBone == null)
            {
                cachedSpineBone = anim.GetBoneTransform(HumanBodyBones.Chest);
                if (cachedSpineBone == null) cachedSpineBone = anim.GetBoneTransform(HumanBodyBones.Spine);
            }
        }

        Transform[] allBones = searchRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allBones.Length; i++)
        {
            string n = allBones[i].name.ToLowerInvariant();
            if (cachedRightHandBone == null && (n.EndsWith("righthand") || n.Contains("wrist_r") || n.Contains("wrist.r") || n.Contains("hand_r") || n.Contains("r_hand")))
            {
                cachedRightHandBone = allBones[i];
            }
            if (cachedRightHandPalmBone == null && (n.Contains("righthandmiddle1") || n.Contains("righthandindex1") || n.Contains("f_middle.01.r")))
            {
                cachedRightHandPalmBone = allBones[i];
            }
            if (cachedLeftHandBone == null && (n.EndsWith("lefthand") || n.Contains("wrist_l") || n.Contains("wrist.l") || n.Contains("hand_l") || n.Contains("l_hand")))
            {
                cachedLeftHandBone = allBones[i];
            }
            if (cachedLeftHandPalmBone == null && (n.Contains("lefthandmiddle1") || n.Contains("lefthandindex1") || n.Contains("f_middle.01.l")))
            {
                cachedLeftHandPalmBone = allBones[i];
            }
            if (cachedSpineBone == null && (n.Contains("chest") || n.Contains("spine2") || n.Contains("spine1") || n.Contains("spine")))
            {
                cachedSpineBone = allBones[i];
            }
        }
    }

    void LateUpdate()
    {
        if (!isSpearEquipped && !isHammerEquipped && !isTorchEquipped && !isBackpackEquipped) return;

        if (playerController == null)
            playerController = GetComponent<PlayerController>() ?? GetComponentInParent<PlayerController>() ?? PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();
        if (playerController == null) return;

        EnsureBonesCached();

        float playerScaleRatio = Mathf.Max(0.5f, playerController.transform.localScale.y / 0.037831157f);

        // 1. Cập nhật Giáo Gai Độc nằm sát trong lòng bàn tay phải (chuẩn giống Map 1 trên mọi Map)
        if (isSpearEquipped && equippedSpearObject != null && equippedSpearObject.activeSelf)
        {
            Transform anchor = cachedRightHandBone != null ? cachedRightHandBone : playerController.transform;
            Vector3 palmPos = (cachedRightHandBone != null && cachedRightHandPalmBone != null)
                ? Vector3.Lerp(cachedRightHandBone.position, cachedRightHandPalmBone.position, 0.65f)
                : anchor.position;

            Vector3 handOffset = (playerController.transform.forward * spearForwardOffset.z
                               + playerController.transform.right * spearForwardOffset.x
                               + Vector3.up * spearForwardOffset.y) * playerScaleRatio;
            equippedSpearObject.transform.position = palmPos + handOffset;
            equippedSpearObject.transform.rotation = playerController.transform.rotation * Quaternion.Euler(spearRotation);
            equippedSpearObject.transform.localScale = Vector3.one * playerScaleRatio;

            if (cachedSpearModelTransform != null)
            {
                cachedSpearModelTransform.localScale = new Vector3(0.042f, 0.056f, 0.042f) * spearSizeMultiplier;
            }
        }

        // 2. Cập nhật Búa Đá trên lòng bàn tay phải (chuẩn giống Map 1 trên mọi Map)
        if (isHammerEquipped && equippedHammerObject != null && equippedHammerObject.activeSelf)
        {
            Transform anchor = cachedRightHandBone != null ? cachedRightHandBone : playerController.transform;
            Vector3 palmPos = (cachedRightHandBone != null && cachedRightHandPalmBone != null)
                ? Vector3.Lerp(cachedRightHandBone.position, cachedRightHandPalmBone.position, 0.65f)
                : anchor.position;
            equippedHammerObject.transform.position = palmPos + playerController.transform.forward * (0.001f * playerScaleRatio);
            equippedHammerObject.transform.rotation = playerController.transform.rotation * Quaternion.Euler(60f, 0f, 0f);
            equippedHammerObject.transform.localScale = Vector3.one * playerScaleRatio;
        }

        // 3. Cập nhật Đuốc Phát Sáng trên lòng bàn tay trái
        if (isTorchEquipped && equippedTorchObject != null && equippedTorchObject.activeSelf)
        {
            Transform anchor = cachedLeftHandBone != null ? cachedLeftHandBone : playerController.transform;
            Vector3 palmPos = (cachedLeftHandBone != null && cachedLeftHandPalmBone != null)
                ? Vector3.Lerp(cachedLeftHandBone.position, cachedLeftHandPalmBone.position, 0.65f)
                : anchor.position;
            equippedTorchObject.transform.position = palmPos + (playerController.transform.forward * 0.001f + Vector3.up * 0.002f) * playerScaleRatio;
            equippedTorchObject.transform.rotation = playerController.transform.rotation * Quaternion.Euler(20f, 0f, 0f);
            equippedTorchObject.transform.localScale = Vector3.one * playerScaleRatio;
            if (torchLight != null)
            {
                torchLight.intensity = 2.0f + Mathf.Sin(Time.time * 14f) * 0.18f;
            }
        }

        // 4. Cập nhật Balo trên lưng nhân vật (Spine)
        if (isBackpackEquipped && equippedBackpackObject != null && equippedBackpackObject.activeSelf)
        {
            Transform anchor = cachedSpineBone != null ? cachedSpineBone : playerController.transform;
            equippedBackpackObject.transform.position = anchor.position + (-playerController.transform.forward * 0.0042f + Vector3.up * 0.0012f) * playerScaleRatio;
            equippedBackpackObject.transform.rotation = playerController.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
            equippedBackpackObject.transform.localScale = Vector3.one * playerScaleRatio;

            if (cachedBackpackModelTransform != null)
            {
                cachedBackpackModelTransform.localScale = Vector3.one * (0.020f * backpackSizeMultiplier);
            }
        }
    }

    public void OpenInventoryTab()
    {
        if (isCraftingOpen) ReturnAllCraftingItems();
        ClearDrag();
        isInventoryOpen = true;
        isCraftingOpen = false;
        GameAudioManager.PlayUiOpen();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (selectedSlotIndex < 0 && items.Count > 0) selectedSlotIndex = 0;
    }

    public void OpenCraftingTab()
    {
        ClearDrag();
        isInventoryOpen = true;
        isCraftingOpen = true;
        GameAudioManager.PlayUiOpen();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ToggleInventory()
    {
        if (isInventoryOpen) CloseAllWindows();
        else OpenInventoryTab();
    }

    public void CloseInventory()
    {
        CloseAllWindows();
    }

    public void CloseAllWindows()
    {
        bool wasOpen = isInventoryOpen || isCraftingOpen;
        ReturnAllCraftingItems();
        ClearDrag();
        isInventoryOpen = false;
        isCraftingOpen = false;
        selectedSlotIndex = -1;
        if (wasOpen) GameAudioManager.PlayUiClose();
    }

    private void ClearDrag()
    {
        dragItemId = null;
        dragFromInv = -1;
        dragFromCell = -1;
    }

    // =========================================================================
    // TÚI ĐỒ (METHODS)
    // =========================================================================
    public int GetItemCount(string itemId)
    {
        int total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].itemId == itemId) total += items[i].quantity;
        }
        return total;
    }

    public bool HasItem(string itemId, int minQty = 1)
    {
        return GetItemCount(itemId) >= minQty;
    }

    public bool RemoveItem(string itemId, int amount = 1)
    {
        return ConsumeItem(itemId, amount);
    }

    public bool ConsumeItem(string itemId, int amount = 1)
    {
        if (GetItemCount(itemId) < amount) return false;

        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].itemId != itemId) continue;

            int take = Mathf.Min(items[i].quantity, amount);
            items[i].quantity -= take;
            amount -= take;
            OnInventoryChanged(itemId, take, false);

            if (items[i].quantity <= 0) items.RemoveAt(i);
            if (amount <= 0) break;
        }

        if (selectedSlotIndex >= items.Count) selectedSlotIndex = items.Count - 1;
        return true;
    }

    private string recentPickupItemId = "";
    private string recentPickupItemName = "";
    private int recentPickupQty = 0;
    private float itemHudShowUntilTime = -10f;
    private const float ItemHudDisplayDuration = 2.8f;

    private void NotifyRecentItemHudPopup(string id, string name, int addedQty)
    {
        if (string.IsNullOrEmpty(id) || addedQty <= 0) return;
        if (Time.timeSinceLevelLoad <= 0.65f) return;

        recentPickupItemId = id;
        recentPickupItemName = string.IsNullOrEmpty(name) ? id : name;
        recentPickupQty = addedQty;
        itemHudShowUntilTime = Time.unscaledTime + ItemHudDisplayDuration;
    }

    public bool AddItem(string id, string name, string desc, int quantity, float heal = 30f, string itemType = "Consumable")
    {
        int totalAdded = 0;
        foreach (var item in items)
        {
            if (item.itemId == id && item.quantity < item.maxStack)
            {
                int space = item.maxStack - item.quantity;
                int toAdd = Mathf.Min(space, quantity);
                item.quantity += toAdd;
                quantity -= toAdd;
                totalAdded += toAdd;

                if (quantity <= 0)
                {
                    if (selectedSlotIndex < 0) selectedSlotIndex = 0;
                    NotifyRecentItemHudPopup(id, name, totalAdded);
                    OnInventoryChanged(id, toAdd, true);
                    OnItemAdded?.Invoke(id, totalAdded);
                    return true;
                }
            }
        }

        if (items.Count < totalSlots && quantity > 0)
        {
            items.Add(new SlotItem(id, name, desc, quantity, heal, itemType));
            totalAdded += quantity;
            if (selectedSlotIndex < 0) selectedSlotIndex = 0;
            NotifyRecentItemHudPopup(id, name, totalAdded);
            OnInventoryChanged(id, quantity, true);
            OnItemAdded?.Invoke(id, totalAdded);
            return true;
        }

        if (totalAdded > 0)
        {
            if (selectedSlotIndex < 0) selectedSlotIndex = 0;
            NotifyRecentItemHudPopup(id, name, totalAdded);
            OnItemAdded?.Invoke(id, totalAdded);
            return true;
        }

        return false;
    }

    public bool AddItemById(string id, int quantity)
    {
        string name, desc, type;
        float heal;
        GetItemDefinition(id, out name, out desc, out heal, out type);
        return AddItem(id, name, desc, quantity, heal, type);
    }

    public void UseItemAt(int index)
    {
        if (index < 0 || index >= items.Count) return;

        SlotItem item = items[index];

        if (item.itemId == "poison_thorn_spear")
        {
            EquipSpear(!isSpearEquipped);
            if (isSpearEquipped) ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            GameAudioManager.PlayEquip(false, isSpearEquipped);
            ItemPickup.ShowToast(isSpearEquipped
                ? "⚔️ Đã trang bị [Giáo Gai Độc] lên tay! (+25 Sát thương & Tăng tầm đánh)"
                : "🛡️ Đã cất [Giáo Gai Độc] vào Túi Đồ.");
            return;
        }

        if (item.itemId == "stone_hammer")
        {
            EquipHammer(!isHammerEquipped);
            if (isHammerEquipped) ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            GameAudioManager.PlayEquip(false, isHammerEquipped);
            ItemPickup.ShowToast(isHammerEquipped
                ? "🔨 Đã trang bị [Búa Đá Chiến] lên tay! (+18 Sát thương)"
                : "🛡️ Đã cất [Búa Đá Chiến] vào Túi Đồ.");
            return;
        }

        if (item.itemId == "torch")
        {
            EquipTorch(!isTorchEquipped);
            if (isTorchEquipped) ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            GameAudioManager.PlayEquip(true, isTorchEquipped);
            ItemPickup.ShowToast(isTorchEquipped
                ? "🏮 Đã cầm [Đuốc Phát Sáng]! Ánh lửa xua tan bóng tối quanh nhân vật."
                : "🏮 Đã tắt đuốc phát sáng.");
            return;
        }

        if (item.itemId == "backpack")
        {
            EquipBackpack(!isBackpackEquipped);
            if (isBackpackEquipped) ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            GameAudioManager.PlayEquip(false, isBackpackEquipped);
            ItemPickup.ShowToast(isBackpackEquipped
                ? "🎒 Đã trang bị [Balo 24 Ô]! Dung lượng túi đồ đã tăng lên 24 Ô!"
                : "🎒 Đã tháo Balo. Túi đồ trở về 12 Ô.");
            return;
        }

        if (item.itemId == "ladder")
        {
            PlaceLadderInFrontOfPlayer();
            ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            GameAudioManager.PlayPlaceLadder();
            item.quantity--;
            OnInventoryChanged(item.itemId, 1, false);
            if (item.quantity <= 0)
            {
                items.RemoveAt(index);
                selectedSlotIndex = -1;
            }
            return;
        }

        if (item.type == "Material")
        {
            string matId = item.itemId;
            OpenCraftingTab();
            if (TryAutoPlace(matId))
            {
                GameAudioManager.PlayCraftSlotPlace();
                ItemPickup.ShowToast($"Đã đặt 1 [{item.itemName}] vào Bàn Chế Tạo!");
            }
            return;
        }

        if (item.itemId == "giant_antidote_elixir")
        {
            if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (playerController == null) playerController = PlayerController.Instance != null ? PlayerController.Instance : FindAnyObjectByType<PlayerController>();

            if (PlayerHealth.usedAntidote && (playerHealth == null || playerHealth.currentPoison <= 0.1f))
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("✨ Bạn đã uống [Thuốc Giải Độc Hóa Lớn] và đạt trạng thái Hóa Lớn (0% Độc) rồi!");
                return;
            }

            if (playerHealth != null)
            {
                playerHealth.CureAllPoison(playAudio: false);
            }
            PlayerHealth.SetUsedAntidote(true);

            if (playerController != null)
            {
                playerController.TransformToOriginalSize(true);
            }

            GameAudioManager.PlayDrinkGiantAntidoteAndGrow();
            item.quantity--;
            ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
            OnInventoryChanged(item.itemId, 1, false);
            ItemPickup.ShowToast("✨🧪 ĐÃ UỐNG [THUỐC GIẢI ĐỘC HÓA LỚN]! Sạch 100% Độc • Cơ thể Hóa Lớn • Đã mở điều kiện Good Ending Map 7!");

            if (item.quantity <= 0)
            {
                items.RemoveAt(index);
                selectedSlotIndex = -1;
            }
            return;
        }

        if (item.itemId == "antidote_serum")
        {
            if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (playerHealth != null)
            {
                if (PlayerHealth.usedAntidote && playerHealth.currentPoison <= 0.1f)
                {
                    GameAudioManager.PlayPuzzleError();
                    ItemPickup.ShowToast("✨ Bạn đã uống [Thuốc Giải Độc Hóa Lớn] và sạch 100% Độc rồi!");
                    return;
                }

                if (playerHealth.currentPoison <= PlayerHealth.MinPoisonFloor + 0.1f)
                {
                    GameAudioManager.PlayPuzzleError();
                    ItemPickup.ShowToast($"🧪 Độc tố đang ở mức nền tối thiểu {Mathf.RoundToInt(PlayerHealth.MinPoisonFloor)}%, không thể giảm thêm!");
                    return;
                }

                playerHealth.ReducePoison(25f, playAudio: false);
                GameAudioManager.PlayDrinkAntidote(isGiantAntidote: false);
                item.quantity--;
                ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
                OnInventoryChanged(item.itemId, 1, false);
                ItemPickup.ShowToast($"🧪 Đã dùng [Huyết Thanh Giải Độc]! Độc còn {Mathf.RoundToInt(playerHealth.currentPoison)}% ({playerHealth.GetRemainingLives()} mạng)");

                if (item.quantity <= 0)
                {
                    items.RemoveAt(index);
                    selectedSlotIndex = -1;
                }
            }
            return;
        }

        if (item.type == "Consumable" || item.itemId == "health_syringe")
        {
            if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (playerHealth != null)
            {
                if (playerHealth.currentHealth >= playerHealth.maxHealth)
                {
                    GameAudioManager.PlayPuzzleError();
                    ItemPickup.ShowToast("Lượng máu của bạn đã đầy (100 HP), chưa cần hồi phục!");
                    return;
                }

                playerHealth.Heal(item.healAmount);
                item.quantity--;
                ProjectShrink.Ending.RunHistoryManager.NotifyItemUsed(item.itemId, item.itemName);
                OnInventoryChanged(item.itemId, 1, false);

                if (item.quantity <= 0)
                {
                    items.RemoveAt(index);
                    selectedSlotIndex = -1;
                }
            }
        }
    }

    public void DropItemAt(int index)
    {
        if (index < 0 || index >= items.Count) return;
        SlotItem item = items[index];
        if (item.itemId == "poison_thorn_spear" && isSpearEquipped) EquipSpear(false);
        if (item.itemId == "stone_hammer" && isHammerEquipped) EquipHammer(false);
        if (item.itemId == "torch" && isTorchEquipped) EquipTorch(false);
        if (item.itemId == "backpack" && isBackpackEquipped) EquipBackpack(false);

        items.RemoveAt(index);
        selectedSlotIndex = -1;
        GameAudioManager.PlayItemDiscard();
    }

    void OnInventoryChanged(string itemId, int qty, bool isAdd)
    {
        if (syncWithDatabase)
        {
            StartCoroutine(SyncItemWithDbRoutine(itemId, qty, isAdd));
        }
    }

    // =========================================================================
    // BÀN CHẾ TẠO (CÔNG THỨC & AUTO-FILL NHƯ MINECRAFT)
    // =========================================================================
    public CraftResult EvaluateCraftRecipe()
    {
        int count = 0;
        for (int i = 0; i < craftGrid.Length; i++)
        {
            if (!string.IsNullOrEmpty(craftGrid[i])) count++;
        }
        if (count == 0) return default;

        // 1. Ưu tiên khớp công thức động từ Backend / Admin Web (AllRecipes) trước tiên!
        Dictionary<string, int> gridCounts = new Dictionary<string, int>();
        for (int i = 0; i < craftGrid.Length; i++)
        {
            string gid = craftGrid[i];
            if (string.IsNullOrEmpty(gid)) continue;
            if (!gridCounts.ContainsKey(gid)) gridCounts[gid] = 0;
            gridCounts[gid]++;
        }

        for (int r = 0; r < AllRecipes.Count; r++)
        {
            RecipeDefinition rec = AllRecipes[r];
            if (rec == null || rec.requiredItems == null || rec.requiredItems.Count == 0) continue;
            if (rec.requiredItems.Count != gridCounts.Count) continue;

            bool match = true;
            foreach (var kv in rec.requiredItems)
            {
                if (!gridCounts.TryGetValue(kv.Key, out int placed) || placed != kv.Value)
                {
                    match = false;
                    break;
                }
            }
            if (match)
            {
                return new CraftResult { itemId = rec.resultId, quantity = Mathf.Max(1, rec.resultQuantity) };
            }
        }

        // 2. Fallback mẫu xếp hình truyền thống (khi chơi Offline)
        if (count == 3)
        {
            for (int c = 0; c < 3; c++)
            {
                if (craftGrid[c] == "poison_thorn" && craftGrid[3 + c] == "spider_silk" && craftGrid[6 + c] == "long_bone")
                    return new CraftResult { itemId = "poison_thorn_spear", quantity = 1 };
                if (craftGrid[c] == "stone" && craftGrid[3 + c] == "rope" && craftGrid[6 + c] == "stick")
                    return new CraftResult { itemId = "stone_hammer", quantity = 1 };
                if (craftGrid[c] == "stick" && (craftGrid[3 + c] == "rope" || craftGrid[3 + c] == "stick") && craftGrid[6 + c] == "stick")
                    return new CraftResult { itemId = "ladder", quantity = 2 };
            }
        }

        if (count == 2)
        {
            for (int c = 0; c < 3; c++)
            {
                if (craftGrid[c] == "coal" && craftGrid[3 + c] == "stick")
                    return new CraftResult { itemId = "torch", quantity = 4 };
                if (craftGrid[3 + c] == "coal" && craftGrid[6 + c] == "stick")
                    return new CraftResult { itemId = "torch", quantity = 4 };
            }
        }

        if (count == 7)
        {
            bool isH = craftGrid[0] == "stick" && craftGrid[3] == "stick" && craftGrid[6] == "stick" &&
                       craftGrid[2] == "stick" && craftGrid[5] == "stick" && craftGrid[8] == "stick" &&
                       (craftGrid[4] == "stick" || craftGrid[4] == "rope") &&
                       string.IsNullOrEmpty(craftGrid[1]) && string.IsNullOrEmpty(craftGrid[7]);
            if (isH) return new CraftResult { itemId = "ladder", quantity = 4 };
        }

        if (count >= 5 && count <= 9)
        {
            bool hasRopeTop = craftGrid[0] == "rope" || craftGrid[1] == "rope" || craftGrid[2] == "rope";
            bool hasClothMid = (craftGrid[3] == "cloth" || craftGrid[5] == "cloth");
            bool hasClothBottom = (craftGrid[6] == "cloth" || craftGrid[7] == "cloth" || craftGrid[8] == "cloth");
            if (hasRopeTop && hasClothMid && hasClothBottom)
            {
                return new CraftResult { itemId = "backpack", quantity = 1 };
            }
        }

        return default;
    }

    /// <summary>
    /// Tự động xếp nguyên liệu vào lưới 3x3 khi người chơi bấm vào công thức trong Sách Công Thức (kiểu Minecraft)
    /// </summary>
    public bool AutoFillRecipe(RecipeDefinition recipe)
    {
        // 1. Kiểm tra nguyên liệu trong Túi Đồ
        foreach (var kvp in recipe.requiredItems)
        {
            int current = GetItemCount(kvp.Key);
            if (current < kvp.Value)
            {
                string rName, rDesc, rType; float rH;
                GetItemDefinition(kvp.Key, out rName, out rDesc, out rH, out rType);
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast($"⚠️ Thiếu nguyên liệu: Cần x{kvp.Value} {rName}!");
                return false;
            }
        }

        // 2. Trả toàn bộ vật phẩm đang nằm trên bàn chế tạo về lại túi đồ
        ReturnAllCraftingItems();

        // 3. Rút nguyên liệu từ túi đồ và đặt chuẩn xác vào lưới 3x3
        for (int i = 0; i < 9; i++)
        {
            string reqId = recipe.pattern[i];
            if (!string.IsNullOrEmpty(reqId))
            {
                if (ConsumeItem(reqId, 1))
                {
                    craftGrid[i] = reqId;
                }
            }
        }

        GameAudioManager.PlayCraftSlotPlace();
        ItemPickup.ShowToast($"⚡ Đã tự động xếp công thức [{recipe.recipeName}]!");
        return true;
    }

    public bool TryAutoPlace(string itemId)
    {
        int targetCell = -1;
        if (itemId == "poison_thorn") targetCell = 1;
        else if (itemId == "spider_silk") targetCell = 4;
        else if (itemId == "long_bone") targetCell = 7;
        else if (itemId == "coal") targetCell = 1;
        else if (itemId == "stick") targetCell = 4;
        else if (itemId == "stone") targetCell = 1;
        else if (itemId == "rope") targetCell = 4;
        else if (itemId == "cloth") targetCell = 7;

        if (targetCell >= 0 && string.IsNullOrEmpty(craftGrid[targetCell]))
        {
            if (ConsumeItem(itemId, 1))
            {
                craftGrid[targetCell] = itemId;
                return true;
            }
        }

        for (int i = 0; i < craftGrid.Length; i++)
        {
            if (string.IsNullOrEmpty(craftGrid[i]))
            {
                if (ConsumeItem(itemId, 1))
                {
                    craftGrid[i] = itemId;
                    return true;
                }
                return false;
            }
        }
        return false;
    }

    private void ReturnCellToInventory(int cell)
    {
        if (cell < 0 || cell >= craftGrid.Length) return;
        string id = craftGrid[cell];
        if (string.IsNullOrEmpty(id)) return;
        craftGrid[cell] = null;
        AddItemById(id, 1);
    }

    public void ReturnAllCraftingItems()
    {
        for (int i = 0; i < craftGrid.Length; i++) ReturnCellToInventory(i);
    }

    public void CraftResultItem()
    {
        CraftResult res = EvaluateCraftRecipe();
        if (string.IsNullOrEmpty(res.itemId)) return;

        if (!AddItemById(res.itemId, res.quantity))
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast("⚠️ Túi đồ đã đầy, không thể nhận vật phẩm chế tạo!");
            return;
        }

        GameAudioManager.PlayCraftSuccess();
        for (int i = 0; i < craftGrid.Length; i++) craftGrid[i] = null;
        OnItemCrafted?.Invoke(res.itemId, res.quantity);

        string rn, rd, rt; float rh;
        GetItemDefinition(res.itemId, out rn, out rd, out rh, out rt);

        if (res.itemId == "poison_thorn_spear")
        {
            EquipSpear(true);
            ItemPickup.ShowToast($"⚔️ CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}]! Đã trang bị lên tay (+25 DMG)!");
        }
        else if (res.itemId == "stone_hammer")
        {
            EquipHammer(true);
            ItemPickup.ShowToast($"🔨 CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}]! Đã trang bị lên tay (+18 DMG)!");
        }
        else if (res.itemId == "backpack")
        {
            EquipBackpack(true);
            ItemPickup.ShowToast($"🎒 CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}]! Dung lượng túi đồ đã tăng lên 24 Ô!");
        }
        else if (res.itemId == "torch")
        {
            ItemPickup.ShowToast($"🏮 CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}] (x{res.quantity})! Có thể trang bị để soi sáng.");
        }
        else if (res.itemId == "ladder")
        {
            ItemPickup.ShowToast($"🪜 CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}] (x{res.quantity})! Đặt xuống đất và bấm [W] để leo lên cao!");
        }
        else
        {
            ItemPickup.ShowToast($"✨ CHẾ TẠO THÀNH CÔNG [{rn.ToUpper()}] (x{res.quantity})!");
        }
    }

    private void HandleCraftDrop(Vector2 mp)
    {
        string id = dragItemId;
        int fromCell = dragFromCell;
        ClearDrag();
        if (string.IsNullOrEmpty(id)) return;

        int target = -1;
        for (int c = 0; c < craftCellRects.Length; c++)
        {
            if (craftCellRects[c].Contains(mp))
            {
                target = c;
                break;
            }
        }

        if (fromCell >= 0)
        {
            if (target >= 0 && target != fromCell)
            {
                string other = craftGrid[target];
                craftGrid[target] = id;
                craftGrid[fromCell] = string.IsNullOrEmpty(other) ? null : other;
                GameAudioManager.PlayCraftSlotPlace();
            }
            else
            {
                ReturnCellToInventory(fromCell);
                GameAudioManager.PlayCraftSlotPlace();
            }
        }
        else if (target >= 0)
        {
            if (string.IsNullOrEmpty(craftGrid[target]))
            {
                if (ConsumeItem(id, 1))
                {
                    craftGrid[target] = id;
                    GameAudioManager.PlayCraftSlotPlace();
                }
            }
            else
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("Ô chế tạo này đã có vật phẩm! Bấm vào ô để lấy ra.");
            }
        }
    }

    // =========================================================================
    // TRANG BỊ CÁC VẬT PHẨM (MÔ HÌNH 3D)
    // =========================================================================
    public void EquipSpear(bool equip)
    {
        isSpearEquipped = equip;
        if (equip && isHammerEquipped) EquipHammer(false);

        if (!equip)
        {
            if (equippedSpearObject != null) equippedSpearObject.SetActive(false);
            return;
        }

        if (equippedSpearObject != null)
        {
            equippedSpearObject.SetActive(true);
            return;
        }

        EnsureBonesCached();
        equippedSpearObject = new GameObject("Equipped_PoisonThornSpear");
        DontDestroyOnLoad(equippedSpearObject);
        GameObject model = ItemModelFactory.BuildSpear();
        model.name = "SpearModel";
        model.transform.SetParent(equippedSpearObject.transform, false);
        cachedSpearModelTransform = model.transform;

        // Kích thước giáo thu nhỏ chuẩn tỷ lệ với nhân vật tí hon (cao ~6.8cm)
        float spearBaseScale = 0.042f;
        float spearLengthScale = 0.056f;
        model.transform.localScale = new Vector3(spearBaseScale, spearLengthScale, spearBaseScale) * spearSizeMultiplier;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
    }

    public void EquipHammer(bool equip)
    {
        isHammerEquipped = equip;
        if (equip && isSpearEquipped) EquipSpear(false);

        if (!equip)
        {
            if (equippedHammerObject != null) equippedHammerObject.SetActive(false);
            return;
        }

        if (equippedHammerObject != null)
        {
            equippedHammerObject.SetActive(true);
            return;
        }

        EnsureBonesCached();
        equippedHammerObject = new GameObject("Equipped_StoneHammer");
        DontDestroyOnLoad(equippedHammerObject);
        GameObject model = ItemModelFactory.BuildStoneHammer();
        model.name = "HammerModel";
        model.transform.SetParent(equippedHammerObject.transform, false);
        model.transform.localScale = Vector3.one * 0.034f;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
    }

    public void RebindPlayerAndRefreshHands(PlayerController pc)
    {
        if (pc != null) playerController = pc;
        lastSearchedBoneRoot = null;
        cachedRightHandBone = null;
        cachedRightHandPalmBone = null;
        cachedLeftHandBone = null;
        cachedLeftHandPalmBone = null;
        cachedSpineBone = null;
        EnsureBonesCached();
    }

    public void EquipTorch(bool equip)
    {
        isTorchEquipped = equip;
        if (!equip)
        {
            if (torchLight != null) torchLight.enabled = false;
            if (equippedTorchObject != null)
            {
                Light[] lights = equippedTorchObject.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null) lights[i].enabled = false;
                }
                equippedTorchObject.SetActive(false);
            }
            // Tắt/xóa triệt để đèn PlayerTorchAuraLight gắn trên thân nhân vật
            Transform pRoot = playerController != null ? playerController.transform : (PlayerController.Instance != null ? PlayerController.Instance.transform : null);
            if (pRoot != null)
            {
                Light[] pLights = pRoot.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < pLights.Length; i++)
                {
                    if (pLights[i] != null && (pLights[i].name.Contains("Torch") || pLights[i].name.Contains("Aura")))
                    {
                        pLights[i].enabled = false;
                        Destroy(pLights[i].gameObject);
                    }
                }
            }
            return;
        }

        if (equippedTorchObject != null)
        {
            equippedTorchObject.SetActive(true);
            if (torchLight != null) torchLight.enabled = true;
            return;
        }

        EnsureBonesCached();
        equippedTorchObject = new GameObject("Equipped_Torch");
        DontDestroyOnLoad(equippedTorchObject);
        GameObject model = ItemModelFactory.BuildTorch();
        model.name = "TorchModel";
        model.transform.SetParent(equippedTorchObject.transform, false);
        model.transform.localScale = Vector3.one * 0.032f;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        GameObject lightGo = new GameObject("TorchPointLight");
        lightGo.transform.SetParent(equippedTorchObject.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.025f, 0f);
        torchLight = lightGo.AddComponent<Light>();
        torchLight.type = LightType.Point;
        torchLight.color = new Color(1f, 0.72f, 0.35f);
        torchLight.range = 1.6f;
        torchLight.intensity = 2.0f;
        torchLight.shadows = LightShadows.None;
    }

    public void EquipBackpack(bool equip)
    {
        isBackpackEquipped = equip;
        totalSlots = equip ? 24 : 12;

        if (!equip)
        {
            if (equippedBackpackObject != null) equippedBackpackObject.SetActive(false);
            return;
        }

        if (equippedBackpackObject != null)
        {
            equippedBackpackObject.SetActive(true);
            return;
        }

        EnsureBonesCached();
        equippedBackpackObject = new GameObject("Equipped_Backpack");
        DontDestroyOnLoad(equippedBackpackObject);
        GameObject model = ItemModelFactory.BuildBackpack();
        model.name = "BackpackModel";
        model.transform.SetParent(equippedBackpackObject.transform, false);
        cachedBackpackModelTransform = model.transform;
        model.transform.localScale = Vector3.one * (0.020f * backpackSizeMultiplier);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
    }

    public void PlaceLadderInFrontOfPlayer()
    {
        if (playerController == null) playerController = FindAnyObjectByType<PlayerController>();
        Vector3 spawnPos = transform.position + transform.forward * 0.18f;
        spawnPos.y = playerController != null ? playerController.groundY : 0.08f;

        GameObject ladderGo = new GameObject("Placed_Ladder");
        ladderGo.transform.position = spawnPos;
        ladderGo.transform.rotation = Quaternion.LookRotation(transform.forward);

        GameObject model = ItemModelFactory.BuildLadder();
        model.name = "LadderModel";
        model.transform.SetParent(ladderGo.transform, false);
        model.transform.localScale = Vector3.one * 0.38f;
        model.transform.localPosition = new Vector3(0f, 0.38f * 0.45f, 0f);

        LadderClimbable climbable = ladderGo.AddComponent<LadderClimbable>();
        climbable.ladderHeight = 0.38f;
        climbable.climbRadius = 0.16f;
        climbable.bottomY = spawnPos.y;
        climbable.topY = spawnPos.y + 0.38f;

        BoxCollider col = ladderGo.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(0.20f, 0.40f, 0.20f);
        col.center = new Vector3(0f, 0.20f, 0f);

        ItemPickup.ShowToast("🪜 ĐÃ ĐẶT THANG LEO! Lại gần thang bấm [W / Phím Lên] để leo lên cao!");
    }

    // =========================================================================
    // GIAO DIỆN
    // =========================================================================
    void OnGUI()
    {
        bool hideHudForModal =
            (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen
            || PlayerHealth.IsPlayerDownOrGameOver
            || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive);

        if (!isInventoryOpen && hideHudForModal) return;

        bool showPickupPopup = !isInventoryOpen && Time.unscaledTime < itemHudShowUntilTime && !string.IsNullOrEmpty(recentPickupItemId);
        bool showQuickHotbar = !isInventoryOpen && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.ToLowerInvariant() != "login";

        if (!isInventoryOpen)
        {
            ItemPickup.RenderGlobalToastIfNeeded();
            if (!showPickupPopup && !showQuickHotbar) return;
        }

        EnsureGuiStylesInitialized();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        float virtualW = Screen.width / uiScale;
        float virtualH = Screen.height / uiScale;

        Matrix4x4 prevMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        if (!isInventoryOpen)
        {
            if (showPickupPopup && Event.current.type == EventType.Repaint)
                DrawOwnedItemHudSlot(virtualH);
            if (showQuickHotbar)
                DrawQuickUseHotbar3Slots(virtualW, virtualH);
            GUI.matrix = prevMatrix;
            return;
        }

        float winWidth = 950f;
        float winHeight = 512f;
        float winX = (virtualW - winWidth) * 0.5f;
        float winY = (virtualH - winHeight) * 0.5f;

        GUI.color = new Color(0f, 0f, 0f, 0.74f);
        GUI.DrawTexture(new Rect(0, 0, virtualW, virtualH), Texture2D.whiteTexture);

        GUI.color = new Color(0.08f, 0.11f, 0.15f, 0.98f);
        GUI.DrawTexture(new Rect(winX, winY, winWidth, winHeight), Texture2D.whiteTexture);

        GUI.color = new Color(0.95f, 0.76f, 0.25f, 0.98f);
        GUI.Box(new Rect(winX - 3, winY - 3, winWidth + 6, winHeight + 6), "");
        GUI.color = Color.white;

        Color prevBg = GUI.backgroundColor;

        GUI.backgroundColor = !isCraftingOpen ? new Color(0.16f, 0.78f, 0.46f, 1f) : new Color(0.22f, 0.27f, 0.35f, 1f);
        if (GUI.Button(new Rect(winX + 24f, winY + 12f, 260f, 38f), "🎒 TÚI ĐỒ NHÂN VẬT (Phím B)", s_tabBtnStyle))
        {
            OpenInventoryTab();
        }

        GUI.backgroundColor = isCraftingOpen ? new Color(0.92f, 0.65f, 0.14f, 1f) : new Color(0.22f, 0.27f, 0.35f, 1f);
        if (GUI.Button(new Rect(winX + 296f, winY + 12f, 320f, 38f), "🔨 BÀN CHẾ TẠO 3x3 (Phím C)", s_tabBtnStyle))
        {
            OpenCraftingTab();
        }

        // Huy hiệu Tiền Tệ (Xu) nổi bật ngay trên thanh tiêu đề cửa sổ Túi Đồ / Chế Tạo
        Rect coinHeaderRect = new Rect(winX + 628f, winY + 12f, 256f, 38f);
        GUI.color = new Color(0.18f, 0.14f, 0.05f, 0.96f);
        GUI.DrawTexture(coinHeaderRect, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.84f, 0.24f, 0.92f);
        GUI.Box(coinHeaderRect, "");
        GUI.color = Color.white;
        GUI.Label(coinHeaderRect, $"🪙 TIỀN TỆ: {PlayerHealth.Coins} XU", s_craftHeaderStyle);

        GUI.backgroundColor = new Color(0.85f, 0.22f, 0.22f, 1f);
        if (GUI.Button(new Rect(winX + winWidth - 54f, winY + 12f, 42f, 38f), "✖", s_closeBtnStyle))
        {
            CloseAllWindows();
        }
        GUI.backgroundColor = prevBg;

        if (!isInventoryOpen)
        {
            GUI.matrix = prevMatrix;
            return;
        }

        if (!isCraftingOpen)
        {
            DrawInventoryTabContent(winX, winY, winWidth);
        }
        else
        {
            DrawCraftingTabContent(winX, winY, winWidth, uiScale);
        }

        GUI.matrix = prevMatrix;
    }

    private static void DrawSlotBox(Rect r, bool highlight)
    {
        GUI.color = highlight ? new Color(0.20f, 0.42f, 0.36f, 0.98f) : new Color(0.09f, 0.10f, 0.13f, 0.98f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);

        GUI.color = new Color(0.03f, 0.03f, 0.04f, 1f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, 2f, r.height), Texture2D.whiteTexture);

        GUI.color = highlight ? new Color(0.45f, 1f, 0.78f, 1f) : new Color(0.38f, 0.42f, 0.50f, 1f);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 2f, r.width, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.xMax - 2f, r.y, 2f, r.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void DrawInventoryTabContent(float winX, float winY, float winWidth)
    {
        if (selectedSlotIndex < 0 && items.Count > 0) selectedSlotIndex = 0;
        if (selectedSlotIndex >= items.Count) selectedSlotIndex = items.Count - 1;

        float gridStartX = winX + 24f;
        float gridStartY = winY + 62f;
        float slotSize = totalSlots > 12 ? 82f : 98f;
        float slotGap = 8f;
        int cols = totalSlots > 12 ? 6 : 4;

        for (int i = 0; i < totalSlots; i++)
        {
            int r = i / cols;
            int c = i % cols;
            float slotX = gridStartX + c * (slotSize + slotGap);
            float slotY = gridStartY + r * (slotSize + slotGap);
            Rect slotRect = new Rect(slotX, slotY, slotSize, slotSize);

            DrawSlotBox(slotRect, selectedSlotIndex == i);

            if (i < items.Count)
            {
                SlotItem item = items[i];
                Texture2D icon = GetItemIconTexture(item.itemId);
                if (icon != null)
                {
                    float iconSize = slotSize * 0.70f;
                    GUI.DrawTexture(new Rect(slotX + (slotSize - iconSize) * 0.5f, slotY + 4f, iconSize, iconSize), icon, ScaleMode.ScaleToFit, true);
                }

                GUI.Label(new Rect(slotX + 2f, slotY + slotSize - 22f, slotSize - 4f, 20f), item.itemName, s_slotItemStyle);
                GUI.Label(new Rect(slotX + slotSize - 40f, slotY + 2f, 38f, 20f), $"x{item.quantity}", s_slotQtyStyle);
            }

            if (GUI.Button(slotRect, "", GUIStyle.none))
            {
                GameAudioManager.PlayClick();
                selectedSlotIndex = (i < items.Count) ? i : -1;
            }
        }

        float detailX = winX + winWidth - 365f;
        float detailY = winY + 62f;
        float detailW = 345f;
        float detailH = 430f;

        GUI.color = new Color(0.13f, 0.16f, 0.21f, 0.98f);
        GUI.DrawTexture(new Rect(detailX, detailY, detailW, detailH), Texture2D.whiteTexture);
        GUI.color = new Color(0.32f, 0.55f, 0.50f, 0.9f);
        GUI.Box(new Rect(detailX, detailY, detailW, detailH), "");
        GUI.color = Color.white;

        if (selectedSlotIndex >= 0 && selectedSlotIndex < items.Count)
        {
            SlotItem sel = items[selectedSlotIndex];
            Texture2D selIcon = GetItemIconTexture(sel.itemId);

            Rect previewBox = new Rect(detailX + 14f, detailY + 14f, 86f, 86f);
            DrawSlotBox(previewBox, true);
            if (selIcon != null)
            {
                GUI.DrawTexture(new Rect(previewBox.x + 4f, previewBox.y + 4f, 78f, 78f), selIcon, ScaleMode.ScaleToFit, true);
            }

            GUI.Label(new Rect(detailX + 110f, detailY + 14f, detailW - 120f, 40f), sel.itemName, s_selTitleStyle);
            GUI.Label(new Rect(detailX + 110f, detailY + 54f, detailW - 120f, 22f), $"Số lượng: <color=#ffdd44>x{sel.quantity}</color>", s_statStyle);

            string effectLine = sel.itemId == "giant_antidote_elixir"
                ? "Tác dụng: <color=#55ffff>Giải 100% Độc • Hóa Lớn • Mở Good Ending</color>"
                : (sel.itemId == "antidote_serum"
                    ? "Tác dụng: <color=#d884ff>-25% Thanh Độc Tố</color>"
                    : (sel.type == "Weapon"
                        ? (sel.itemId == "poison_thorn_spear" ? "Sát thương: <color=#55ff88>+25 DMG & Tầm đánh xa</color>" : "Sát thương: <color=#55ff88>+18 DMG</color>")
                        : (sel.type == "Tool"
                            ? "<color=#55ddff>Công cụ tiện ích</color>"
                            : (sel.type == "Material" ? "Loại: <color=#ffcc44>Nguyên liệu Chế Tạo</color>" : $"Hồi phục: <color=#55ff88>+{sel.healAmount} HP</color>"))));
            GUI.Label(new Rect(detailX + 110f, detailY + 76f, detailW - 120f, 22f), effectLine, s_statStyle);
            GUI.Label(new Rect(detailX + 14f, detailY + 106f, detailW - 28f, 120f), sel.description, s_descStyle);

            Color prevB = GUI.backgroundColor;
            string actionLabel = "SỬ DỤNG";
            if (sel.itemId == "poison_thorn_spear") actionLabel = isSpearEquipped ? "🛡️ CẤT GIÁO GAI ĐỘC" : "⚔️ TRANG BỊ GIÁO (+25 DMG)";
            else if (sel.itemId == "stone_hammer") actionLabel = isHammerEquipped ? "🛡️ CẤT BÚA ĐÁ" : "🔨 TRANG BỊ BÚA (+18 DMG)";
            else if (sel.itemId == "torch") actionLabel = isTorchEquipped ? "🏮 TẮT ĐUỐC PHÁT SÁNG" : "🏮 CẦM ĐUỐC PHÁT SÁNG";
            else if (sel.itemId == "backpack") actionLabel = isBackpackEquipped ? "🎒 THÁO BALO (VỀ 12 Ô)" : "🎒 TRANG BỊ BALO (24 Ô)";
            else if (sel.itemId == "ladder") actionLabel = "🪜 ĐẶT THANG LEO XUỐNG ĐẤT";
            else if (sel.itemId == "giant_antidote_elixir") actionLabel = "✨ UỐNG THUỐC GIẢI ĐỘC HÓA LỚN";
            else if (sel.itemId == "antidote_serum") actionLabel = "🧪 DÙNG GIẢI ĐỘC (-25% ĐỘC)";
            else if (sel.type == "Material") actionLabel = "🔨 ĐƯA VÀO BÀN CHẾ TẠO";
            else if (sel.type == "Consumable") actionLabel = "💊 SỬ DỤNG (+30 HP)";

            GUI.backgroundColor = new Color(0.16f, 0.82f, 0.38f);
            bool useClicked = GUI.Button(new Rect(detailX + 14f, detailY + 234f, detailW - 28f, 42f), actionLabel, s_actionBtnStyle);
            GUI.backgroundColor = new Color(0.84f, 0.25f, 0.25f);
            bool dropClicked = GUI.Button(new Rect(detailX + 14f, detailY + 284f, detailW - 28f, 38f), "🗑️ VỨT BỎ VẬT PHẨM", s_actionBtnStyle);
            GUI.backgroundColor = prevB;

            if (useClicked) UseItemAt(selectedSlotIndex);
            else if (dropClicked) DropItemAt(selectedSlotIndex);
        }
        else
        {
            string emptyMsg = items.Count == 0
                ? "Túi đồ hiện đang trống.\n\nHãy lại gần vật phẩm bấm [Phím E] để nhặt hoặc đến gặp NPC Thương Nhân để mua đồ hỗ trợ!"
                : "Bấm chọn 1 ô đồ bên trái để xem chi tiết, trang bị hoặc sử dụng.";
            GUI.Label(new Rect(detailX + 18f, detailY + 90f, detailW - 36f, 140f), emptyMsg, s_hintStyle);
        }

        // Khung Tiền Tệ & Lối Tắt Ví / NPC (tách riêng 2 thẻ Xu / Vàng, mô tả thoáng dễ đọc)
        Rect shopBox = new Rect(detailX + 10f, detailY + 312f, detailW - 20f, 114f);
        GUI.color = new Color(0.07f, 0.10f, 0.15f, 0.98f);
        GUI.DrawTexture(shopBox, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.82f, 0.24f, 0.72f);
        GUI.Box(shopBox, "");
        GUI.color = Color.white;

        bool requireNpcForShop = ProjectShrink.Shop.ShopManager.Instance == null || ProjectShrink.Shop.ShopManager.Instance.requireNpcToOpen;
        if (requireNpcForShop)
        {
            float halfW = (shopBox.width - 24f) * 0.5f;
            Rect coinPill = new Rect(shopBox.x + 8f, shopBox.y + 8f, halfW, 24f);
            Rect goldPill = new Rect(shopBox.x + 16f + halfW, shopBox.y + 8f, halfW, 24f);

            GUI.color = new Color(0.14f, 0.18f, 0.24f, 0.95f);
            GUI.DrawTexture(coinPill, Texture2D.whiteTexture);
            GUI.color = new Color(0.22f, 0.16f, 0.04f, 0.95f);
            GUI.DrawTexture(goldPill, Texture2D.whiteTexture);
            GUI.color = Color.white;

            Color prevHeaderColor = s_craftHeaderStyle.normal.textColor;
            s_craftHeaderStyle.normal.textColor = new Color(0.88f, 0.92f, 0.98f, 1f);
            GUI.Label(coinPill, $"⚪ {PlayerHealth.Coins:N0} XU", s_craftHeaderStyle);
            s_craftHeaderStyle.normal.textColor = new Color(1f, 0.85f, 0.25f, 1f);
            GUI.Label(goldPill, $"👑 {PlayerHealth.Gold:N0} VÀNG", s_craftHeaderStyle);
            s_craftHeaderStyle.normal.textColor = prevHeaderColor;

            GUIStyle softHint = new GUIStyle(s_hudKeyStyle)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                fontSize = 11,
                fontStyle = FontStyle.Normal
            };
            softHint.normal.textColor = new Color(0.76f, 0.84f, 0.92f);
            GUI.Label(new Rect(shopBox.x + 10f, shopBox.y + 38f, shopBox.width - 20f, 32f), "Lại gần NPC Nữ (Xu) hoặc NPC Nam (VIP) bấm [E] để mở Shop.", softHint);

            Color prevWalletBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.84f, 0.62f, 0.14f, 1f);
            if (GUI.Button(new Rect(shopBox.x + 8f, shopBox.y + 76f, shopBox.width - 16f, 30f), "💼 Đổi Vàng → Xu & Lịch Sử Giao Dịch [K]", s_recipeBtnStyle))
            {
                GUI.FocusControl(null);
                ProjectShrink.Shop.WalletHistoryAndExchangeUI.OpenWallet(ProjectShrink.Shop.WalletUiTab.Exchange);
            }
            GUI.backgroundColor = prevWalletBg;
        }
        else
        {
            GUI.Label(new Rect(shopBox.x + 8f, shopBox.y + 6f, shopBox.width - 16f, 22f), $"🛒 CỬA HÀNG NANO (Đang có: {PlayerHealth.Coins} Xu)", s_craftHeaderStyle);

            Color prevShopBg = GUI.backgroundColor;
            int shopCount = s_nanoShopProducts.Count;
            float btnY = shopBox.y + 30f;
            float viewH = shopBox.height - 34f;

            if (shopCount == 0)
            {
                GUI.Label(new Rect(shopBox.x + 8f, btnY, shopBox.width - 16f, viewH), "Cửa hàng tạm thời chưa có mặt hàng nào.", s_hintStyle);
            }
            else
            {
                const int shopCols = 2;
                int shopRows = Mathf.CeilToInt(shopCount / (float)shopCols);
                float rowHeight = 50f;
                float contentW = shopRows > 1 ? shopBox.width - 20f : shopBox.width - 8f;
                float btnW = (contentW - 16f) * 0.5f;

                shopScrollPos = GUI.BeginScrollView(
                    new Rect(shopBox.x + 4f, btnY, shopBox.width - 8f, viewH),
                    shopScrollPos,
                    new Rect(0f, 0f, contentW, Mathf.Max(viewH, shopRows * rowHeight))
                );

                for (int pIdx = 0; pIdx < shopCount; pIdx++)
                {
                    var prod = s_nanoShopProducts[pIdx];
                    int shopRow = pIdx / shopCols;
                    int shopCol = pIdx % shopCols;
                    float bx = 4f + shopCol * (btnW + 8f);
                    float by = shopRow * rowHeight;

                    bool outOfStock = (prod.stockCount == 0);
                    bool canAfford = !outOfStock && PlayerHealth.Coins >= prod.price;

                    GUI.backgroundColor = outOfStock
                        ? new Color(0.28f, 0.22f, 0.24f, 1f)
                        : (canAfford
                            ? (prod.itemId == "antidote_serum" ? new Color(0.62f, 0.28f, 0.90f, 1f) : new Color(0.16f, 0.76f, 0.44f, 1f))
                            : new Color(0.32f, 0.35f, 0.40f, 1f));

                    string iconPrefix = GetShopIconPrefix(prod.itemId);
                    string shortTitle = string.IsNullOrEmpty(prod.itemName) ? prod.itemId : prod.itemName;
                    if (shortTitle.Length > 14) shortTitle = shortTitle.Substring(0, 13) + "…";
                    string priceLine = outOfStock ? "HẾT HÀNG" : (prod.stockCount > 0 ? $"{prod.price} Xu (còn {prod.stockCount})" : $"{prod.price} Xu");

                    if (GUI.Button(new Rect(bx, by, btnW, 46f), $"{iconPrefix} {shortTitle}\n({priceLine})", s_recipeBtnStyle))
                    {
                        if (outOfStock)
                        {
                            GameAudioManager.PlayPuzzleError();
                            ItemPickup.ShowToast($"⚠️ [{prod.itemName}] đã hết hàng trong Cửa Hàng Nano!");
                        }
                        else
                        {
                            BuyShopItem(prod.itemId, prod.price, !string.IsNullOrEmpty(prod.itemName) ? prod.itemName : prod.itemId, prod);
                        }
                    }
                }

                GUI.EndScrollView();
            }
            GUI.backgroundColor = prevShopBg;
        }
    }

    private static string GetShopIconPrefix(string itemId)
    {
        if (itemId == "health_syringe") return "💊";
        if (itemId == "antidote_serum") return "🧪";
        if (itemId == "bandage") return "🩹";
        if (itemId == "torch") return "🏮";
        if (itemId == "poison_thorn_spear") return "⚔️";
        if (itemId == "stone_hammer") return "🔨";
        if (itemId == "research_usb") return "💾";
        return "🛍️";
    }

    private void BuyShopItem(string itemId, int costCoins, string displayLabel, NanoShopProductEntry prodEntry = null)
    {
        if (ProjectShrink.Shop.ShopManager.Instance == null || ProjectShrink.Shop.ShopManager.Instance.requireNpcToOpen)
        {
            ItemPickup.ShowToast("⚠️ Hãy đến gặp NPC Thương Nhân để mua vật phẩm!");
            return;
        }

        if (PlayerHealth.Coins < costCoins)
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast($"⚠️ Không đủ tiền! Cần {costCoins} Xu (Đang có {PlayerHealth.Coins} Xu). Hãy diệt quái để kiếm thêm Xu!");
            return;
        }

        // Kiểm tra còn chỗ trống trong túi đồ hoặc cộng dồn được không
        bool canStack = false;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].itemId == itemId && items[i].quantity < items[i].maxStack)
            {
                canStack = true;
                break;
            }
        }
        if (!canStack && items.Count >= totalSlots)
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast("⚠️ Túi đồ đã đầy! Hãy dọn bớt ô trống trước khi mua.");
            return;
        }

        if (ProjectShrink.Shop.WalletManager.EnsureInstance().TrySpendForShop(false, costCoins, displayLabel, out string spendTxId, out string spendErr, itemId, 1, "nano_shop"))
        {
            if (prodEntry != null && prodEntry.stockCount > 0)
            {
                prodEntry.stockCount = Mathf.Max(0, prodEntry.stockCount - 1);
            }

            AddItemById(itemId, 1);
            GameAudioManager.PlayItemPickup();
            ItemPickup.ShowToast($"🛒 Đã mua [{displayLabel}] với giá {costCoins} Xu!");

            string token = GetActiveAuthToken();
            if (syncWithDatabase && !string.IsNullOrEmpty(token))
            {
                StartCoroutine(SendShopPurchaseToBackendRoutine(itemId, 1, token, spendTxId));
            }
        }
        else if (!string.IsNullOrEmpty(spendErr))
        {
            GameAudioManager.PlayPuzzleError();
            ItemPickup.ShowToast($"⚠️ {spendErr}");
        }
    }

    IEnumerator SendShopPurchaseToBackendRoutine(string itemId, int quantity, string token, string spendTxId = null)
    {
        string url = $"{apiBaseUrl}/api/shops/buy";
        string activeMap = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        string txField = !string.IsNullOrEmpty(spendTxId) ? $",\"txId\":\"{spendTxId}\"" : "";
        string json = $"{{\"npcId\":\"nano_shop\",\"itemId\":\"{itemId}\",\"quantity\":{quantity},\"mapName\":\"{activeMap}\",\"allowLocalWallet\":true{txField}}}";
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", $"Bearer {token}");
            req.timeout = 4;
            yield return req.SendWebRequest();
        }
    }

    IEnumerator SyncPlayerCoinsToBackendRoutine(int coins, string token)
    {
        s_lastServerUserCoins = coins;
        string url = $"{apiBaseUrl}/api/v1/game/coins/sync";
        string json = $"{{\"coins\":{coins}}}";
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", $"Bearer {token}");
            req.timeout = 4;
            yield return req.SendWebRequest();
        }
    }

    // =========================================================================
    // GIAO DIỆN BÀN CHẾ TẠO & SÁCH CÔNG THỨC KIỂU MINECRAFT
    // =========================================================================
    private void DrawCraftingTabContent(float winX, float winY, float winWidth, float uiScale)
    {
        Event e = Event.current;
        Vector2 mp = new Vector2(InputCompat.MousePosition.x, Screen.height - InputCompat.MousePosition.y) / uiScale;
        bool leftDown = e.type == EventType.MouseDown && e.button == 0;
        bool rightDown = e.type == EventType.MouseDown && e.button == 1;
        bool leftUp = e.type == EventType.MouseUp && e.button == 0;

        if (e.type == EventType.Repaint && dragItemId != null && !InputCompat.GetMouseButton(0))
        {
            ClearDrag();
        }

        CraftResult craftResult = EvaluateCraftRecipe();

        // -------------------------------------------------------------
        // 1. PANEL TRÁI: TÚI ĐỒ NHÂN VẬT (Kéo thả hoặc Chuột phải đặt nhanh)
        // -------------------------------------------------------------
        float leftX = winX + 16f;
        float leftY = winY + 62f;
        float leftW = 295f;
        float leftH = 432f;
        Rect leftRect = new Rect(leftX, leftY, leftW, leftH);

        GUI.color = new Color(0.12f, 0.15f, 0.20f, 0.98f);
        GUI.DrawTexture(leftRect, Texture2D.whiteTexture);
        GUI.color = new Color(0.45f, 0.58f, 0.68f, 0.9f);
        GUI.Box(leftRect, "");
        GUI.color = Color.white;

        GUI.Label(new Rect(leftX + 8f, leftY + 6f, leftW - 16f, 22f), "TÚI ĐỒ NHÂN VẬT", s_craftHeaderStyle);
        GUI.Label(new Rect(leftX + 8f, leftY + 28f, leftW - 16f, 18f), "Chuột trái: Kéo thả  |  Chuột phải: Đặt nhanh", s_craftStatusStyle);

        float slotS = 58f;
        float gap = 6f;
        float gridX = leftX + 10f;
        float gridY = leftY + 50f;
        int pressedInv = -1;
        int rightPressedInv = -1;
        SlotItem hoveredItem = null;

        for (int i = 0; i < totalSlots; i++)
        {
            int r = i / 4;
            int c = i % 4;
            Rect rect = new Rect(gridX + c * (slotS + gap), gridY + r * (slotS + gap), slotS, slotS);
            DrawSlotBox(rect, false);

            if (i < items.Count)
            {
                SlotItem it = items[i];
                bool beingDragged = dragFromInv == i && dragItemId != null;
                GUI.color = beingDragged ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
                Texture2D icon = GetItemIconTexture(it.itemId);
                if (icon != null)
                {
                    GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 4f, slotS - 8f, slotS - 8f), icon, ScaleMode.ScaleToFit, true);
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(rect.x, rect.yMax - 18f, rect.width - 4f, 16f), $"{it.quantity}", s_slotQtyStyle);

                if (rect.Contains(mp))
                {
                    hoveredItem = it;
                    if (leftDown) pressedInv = i;
                    if (rightDown) rightPressedInv = i;
                }
            }
        }

        // Nút dọn / lấy lại toàn bộ đồ trên bàn chế tạo về túi
        Color prevB = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.75f, 0.40f, 0.20f);
        if (GUI.Button(new Rect(leftX + 10f, leftY + leftH - 42f, leftW - 20f, 32f), "🗑️ LẤY LẠI TẤT CẢ TỪ BÀN CHẾ TẠO", s_recipeBtnStyle))
        {
            GameAudioManager.PlayClick();
            ReturnAllCraftingItems();
        }
        GUI.backgroundColor = prevB;

        // -------------------------------------------------------------
        // 2. PANEL GIỮA: BÀN CHẾ TẠO 3x3 (Lưới kéo thả + Ô Kết Quả)
        // -------------------------------------------------------------
        float midX = winX + 322f;
        float midY = winY + 62f;
        float midW = 285f;
        float midH = 432f;
        Rect midRect = new Rect(midX, midY, midW, midH);

        GUI.color = new Color(0.11f, 0.14f, 0.19f, 0.98f);
        GUI.DrawTexture(midRect, Texture2D.whiteTexture);
        GUI.color = new Color(0.95f, 0.76f, 0.25f, 0.92f);
        GUI.Box(midRect, "");
        GUI.color = Color.white;

        GUI.Label(new Rect(midX + 8f, midY + 6f, midW - 16f, 24f), "BÀN CHẾ TẠO 3x3", s_craftHeaderStyle);

        float cell = 64f;
        float cgap = 6f;
        float cgX = midX + (midW - (3f * cell + 2f * cgap)) * 0.5f;
        float cgY = midY + 36f;
        int pressedCell = -1;

        for (int idx = 0; idx < 9; idx++)
        {
            int r = idx / 3;
            int c = idx % 3;
            Rect rect = new Rect(cgX + c * (cell + cgap), cgY + r * (cell + cgap), cell, cell);
            craftCellRects[idx] = rect;

            bool hoverTarget = dragItemId != null && rect.Contains(mp);
            DrawSlotBox(rect, hoverTarget);

            string cid = craftGrid[idx];
            if (!string.IsNullOrEmpty(cid))
            {
                bool beingDragged = dragFromCell == idx && dragItemId != null;
                GUI.color = beingDragged ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
                Texture2D icon = GetItemIconTexture(cid);
                if (icon != null)
                {
                    GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 4f, cell - 8f, cell - 8f), icon, ScaleMode.ScaleToFit, true);
                }
                GUI.color = Color.white;

                if (leftDown && rect.Contains(mp)) pressedCell = idx;
            }
        }

        // Mũi tên chỉ hướng xuống ô kết quả
        float arrowY = cgY + 3f * cell + 2f * cgap + 8f;
        float arrowW = 34f;
        float arrowH = 18f;
        float arrowX = midX + (midW - arrowW) * 0.5f;
        GUI.color = !string.IsNullOrEmpty(craftResult.itemId) ? new Color(1f, 0.85f, 0.3f, 1f) : new Color(0.50f, 0.55f, 0.60f, 0.8f);
        GUI.Label(new Rect(arrowX, arrowY, arrowW, arrowH), "▼", s_craftHeaderStyle);
        GUI.color = Color.white;

        // Ô Kết Quả
        float outS = 78f;
        craftOutRect = new Rect(midX + (midW - outS) * 0.5f, arrowY + 22f, outS, outS);
        DrawSlotBox(craftOutRect, !string.IsNullOrEmpty(craftResult.itemId));

        if (!string.IsNullOrEmpty(craftResult.itemId))
        {
            Texture2D resIcon = GetItemIconTexture(craftResult.itemId);
            if (resIcon != null)
            {
                GUI.DrawTexture(new Rect(craftOutRect.x + 5f, craftOutRect.y + 5f, outS - 10f, outS - 10f), resIcon, ScaleMode.ScaleToFit, true);
            }

            if (craftResult.quantity > 1)
            {
                GUI.Label(new Rect(craftOutRect.xMax - 36f, craftOutRect.yMax - 22f, 32f, 20f), $"x{craftResult.quantity}", s_slotQtyStyle);
            }

            string rn, rd, rt; float rh;
            GetItemDefinition(craftResult.itemId, out rn, out rd, out rh, out rt);
            GUI.Label(new Rect(midX + 8f, craftOutRect.yMax + 4f, midW - 16f, 38f), $"<color=#ffe066>{rn}</color>\n<color=#8aff9c>Bấm vào ô để chế tạo!</color>", s_craftStatusStyle);
        }
        else
        {
            GUI.Label(new Rect(midX + 8f, craftOutRect.yMax + 4f, midW - 16f, 38f), "<color=#99a8b5>Xếp nguyên liệu hoặc chọn\nSách Công Thức bên phải</color>", s_craftStatusStyle);
        }

        // -------------------------------------------------------------
        // 3. PANEL PHẢI: SÁCH CÔNG THỨC (MINECRAFT RECIPE BOOK)
        // -------------------------------------------------------------
        float rightX = winX + 618f;
        float rightY = winY + 62f;
        float rightW = winWidth - (rightX - winX) - 16f;
        float rightH = 432f;
        Rect rightRect = new Rect(rightX, rightY, rightW, rightH);

        GUI.color = new Color(0.12f, 0.16f, 0.22f, 0.98f);
        GUI.DrawTexture(rightRect, Texture2D.whiteTexture);
        GUI.color = new Color(0.38f, 0.70f, 0.55f, 0.95f);
        GUI.Box(rightRect, "");
        GUI.color = Color.white;

        GUI.Label(new Rect(rightX + 8f, rightY + 6f, rightW - 16f, 22f), "📖 SÁCH CÔNG THỨC", s_craftHeaderStyle);
        GUI.Label(new Rect(rightX + 8f, rightY + 28f, rightW - 16f, 18f), "Bấm [⚡ Xếp] để tự động đặt nguyên liệu", s_craftStatusStyle);

        float cardW = rightW - 28f;
        float cardH = 68f;
        float cardStartX = 0f;
        float cardStartY = 0f;
        Rect scrollViewRect = new Rect(rightX + 8f, rightY + 50f, rightW - 12f, rightH - 56f);
        float totalContentH = Mathf.Max(scrollViewRect.height, AllRecipes.Count * (cardH + 6f) + 6f);
        Rect scrollContentRect = new Rect(0f, 0f, cardW, totalContentH);

        recipeScrollPos = GUI.BeginScrollView(scrollViewRect, recipeScrollPos, scrollContentRect);
        for (int i = 0; i < AllRecipes.Count; i++)
        {
            RecipeDefinition recipe = AllRecipes[i];
            float cy = cardStartY + i * (cardH + 6f);
            Rect cardRect = new Rect(cardStartX, cy, cardW, cardH);

            // Nền thẻ công thức
            GUI.color = new Color(0.16f, 0.20f, 0.26f, 0.98f);
            GUI.DrawTexture(cardRect, Texture2D.whiteTexture);
            GUI.color = new Color(0.30f, 0.45f, 0.40f, 0.85f);
            GUI.Box(cardRect, "");
            GUI.color = Color.white;

            // Icon sản phẩm của công thức
            Texture2D rIcon = GetItemIconTexture(recipe.resultId);
            Rect rIconRect = new Rect(cardRect.x + 6f, cardRect.y + 6f, 44f, 44f);
            DrawSlotBox(rIconRect, false);
            if (rIcon != null)
            {
                GUI.DrawTexture(new Rect(rIconRect.x + 3f, rIconRect.y + 3f, 38f, 38f), rIcon, ScaleMode.ScaleToFit, true);
            }
            if (recipe.resultQuantity > 1)
            {
                GUI.Label(new Rect(rIconRect.xMax - 26f, rIconRect.yMax - 18f, 24f, 16f), $"x{recipe.resultQuantity}", s_slotQtyStyle);
            }

            // Tên và thông số
            GUI.Label(new Rect(cardRect.x + 56f, cardRect.y + 4f, cardW - 146f, 20f), $"<color=#ffe066>{recipe.recipeName}</color>", s_statStyle);
            GUI.Label(new Rect(cardRect.x + 56f, cardRect.y + 24f, cardW - 146f, 36f), $"<size=11>{recipe.statsDesc}</size>", s_descStyle);

            // Xem trước mini 3x3 (10x10 px mỗi ô)
            float miniBoxX = cardRect.xMax - 86f;
            float miniBoxY = cardRect.y + 6f;
            float miniCell = 9f;
            for (int mr = 0; mr < 3; mr++)
            {
                for (int mc = 0; mc < 3; mc++)
                {
                    int mIdx = mr * 3 + mc;
                    Rect mRect = new Rect(miniBoxX + mc * (miniCell + 2f), miniBoxY + mr * (miniCell + 2f), miniCell, miniCell);
                    bool hasMat = recipe.pattern != null && mIdx < recipe.pattern.Length && !string.IsNullOrEmpty(recipe.pattern[mIdx]);
                    GUI.color = hasMat ? new Color(0.40f, 0.92f, 0.55f, 0.95f) : new Color(0.15f, 0.18f, 0.22f, 0.8f);
                    GUI.DrawTexture(mRect, Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;

            // Nút [⚡ Xếp]
            prevB = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.18f, 0.78f, 0.42f);
            bool autoFillClicked = GUI.Button(new Rect(cardRect.xMax - 88f, cardRect.y + 40f, 82f, 22f), "⚡ Xếp", s_recipeBtnStyle);
            GUI.backgroundColor = prevB;

            if (autoFillClicked)
            {
                AutoFillRecipe(recipe);
            }
        }
        GUI.EndScrollView();

        // -------------------------------------------------------------
        // XỬ LÝ SỰ KIỆN KÉO THẢ & CHUỘT
        // -------------------------------------------------------------
        if (pressedInv >= 0 && dragItemId == null)
        {
            GameAudioManager.PlayClick();
            dragItemId = items[pressedInv].itemId;
            dragFromInv = pressedInv;
            dragFromCell = -1;
            selectedSlotIndex = pressedInv;
            e.Use();
        }
        else if (rightPressedInv >= 0 && dragItemId == null)
        {
            string quickId = items[rightPressedInv].itemId;
            if (!TryAutoPlace(quickId))
            {
                GameAudioManager.PlayPuzzleError();
                ItemPickup.ShowToast("Không còn ô trống trên Bàn Chế Tạo!");
            }
            else
            {
                GameAudioManager.PlayCraftSlotPlace();
            }
            e.Use();
        }
        else if (pressedCell >= 0 && dragItemId == null)
        {
            GameAudioManager.PlayClick();
            dragItemId = craftGrid[pressedCell];
            dragFromCell = pressedCell;
            dragFromInv = -1;
            e.Use();
        }
        else if (leftDown && !string.IsNullOrEmpty(craftResult.itemId) && craftOutRect.Contains(mp))
        {
            CraftResultItem();
            e.Use();
        }
        else if (leftUp && dragItemId != null)
        {
            HandleCraftDrop(mp);
            e.Use();
        }

        // Vẽ Icon vật phẩm bám theo con trỏ chuột khi đang kéo
        if (dragItemId != null && e.type == EventType.Repaint)
        {
            Texture2D dragIcon = GetItemIconTexture(dragItemId);
            if (dragIcon != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.95f);
                GUI.DrawTexture(new Rect(mp.x - 26f, mp.y - 26f, 52f, 52f), dragIcon, ScaleMode.ScaleToFit, true);
                GUI.color = Color.white;
            }
        }
    }

    void DrawOwnedItemHudSlot(float virtualH)
    {
        float remaining = itemHudShowUntilTime - Time.unscaledTime;
        if (remaining <= 0f || string.IsNullOrEmpty(recentPickupItemId)) return;

        float alpha = remaining > 0.45f ? 1f : Mathf.Clamp01(remaining / 0.45f);
        float boxX = 14f;
        float boxY = virtualH - 122f; // Đặt cao hơn thanh nút [M] Chọn Map & Cài Đặt [F10] bên dưới để không đè nhau
        float boxW = 360f;
        float boxH = 70f;

        Color prevCol = GUI.color;
        GUI.color = new Color(0.22f, 0.92f, 0.58f, 0.92f * alpha);
        GUI.DrawTexture(new Rect(boxX - 1.5f, boxY - 1.5f, boxW + 3f, boxH + 3f), Texture2D.whiteTexture);
        GUI.color = new Color(0.06f, 0.10f, 0.14f, 0.93f * alpha);
        GUI.DrawTexture(new Rect(boxX, boxY, boxW, boxH), Texture2D.whiteTexture);

        Texture2D iconTex = GetItemIconTexture(recentPickupItemId);

        Rect iconBox = new Rect(boxX + 7f, boxY + 7f, 56f, 56f);
        GUI.color = new Color(0.12f, 0.24f, 0.27f, 0.98f * alpha);
        GUI.DrawTexture(iconBox, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, alpha);

        if (iconTex != null)
        {
            GUI.DrawTexture(new Rect(iconBox.x + 3f, iconBox.y + 3f, 50f, 50f), iconTex, ScaleMode.ScaleToFit, true);
        }

        int ownedCount = GetItemCount(recentPickupItemId);
        string titleTxt = $"+{recentPickupQty} {recentPickupItemName} (Đang có: {ownedCount})";
        GUI.Label(new Rect(boxX + 70f, boxY + 6f, boxW - 76f, 20f), titleTxt, s_hudNameStyle);

        GetPickupHudHintLines(recentPickupItemId, out string hintLine2, out string hintLine3);
        GUI.Label(new Rect(boxX + 70f, boxY + 27f, boxW - 76f, 18f), hintLine2, s_hudKeyStyle);
        GUI.Label(new Rect(boxX + 70f, boxY + 46f, boxW - 76f, 18f), hintLine3, s_hudKeyStyle);
        GUI.color = prevCol;
    }

    // =========================================================================
    // THANH SỬ DỤNG NHANH 3 Ô (QUICK-USE HOTBAR: [1] MÁU | [2] GIẢI ĐỘC | [3] HÓA LỚN)
    // =========================================================================
    private static readonly string[] QuickSlotItemIds = new string[]
    {
        "health_syringe",
        "antidote_serum",
        "giant_antidote_elixir"
    };

    private static readonly string[] QuickSlotShortLabels = new string[]
    {
        "Hồi Máu",
        "Giải Độc",
        "Hóa Lớn"
    };

    private static GUIStyle s_hotbarKeyStyle;
    private static GUIStyle s_hotbarQtyStyle;
    private static GUIStyle s_hotbarLabelStyle;
    private static GUIStyle s_hotbarBadgeStyle;

    public void UseQuickSlot(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= QuickSlotItemIds.Length) return;
        string targetId = QuickSlotItemIds[slotIndex];

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].itemId == targetId && items[i].quantity > 0)
            {
                UseItemAt(i);
                return;
            }
        }

        GameAudioManager.PlayPuzzleError();
        if (targetId == "health_syringe")
        {
            ItemPickup.ShowToast("💊 Ô [1] trống! Chưa có [Ống Tiêm Sinh Lực] trong túi đồ.");
        }
        else if (targetId == "antidote_serum")
        {
            ItemPickup.ShowToast("🧪 Ô [2] trống! Chưa có [Huyết Thanh Giải Độc] trong túi đồ.");
        }
        else
        {
            if (PlayerHealth.usedAntidote)
                ItemPickup.ShowToast("✨ Bạn đã uống [Thuốc Giải Độc Hóa Lớn] và đã Hóa Lớn (0% Độc)!");
            else
                ItemPickup.ShowToast("⚗️ Ô [3] trống! Hãy mở Bàn Chế Tạo [C] để ghép [Thuốc Giải Độc Hóa Lớn] từ 2 công thức nhỏ!");
        }
    }

    private void DrawQuickUseHotbar3Slots(float virtualW, float virtualH)
    {
        if (s_hotbarKeyStyle == null)
        {
            s_hotbarKeyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft
            };
            s_hotbarKeyStyle.normal.textColor = new Color(1f, 0.88f, 0.35f, 1f);

            s_hotbarQtyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.LowerRight
            };
            s_hotbarQtyStyle.normal.textColor = Color.white;

            s_hotbarLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_hotbarLabelStyle.normal.textColor = new Color(0.84f, 0.92f, 0.98f, 0.95f);

            s_hotbarBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_hotbarBadgeStyle.normal.textColor = new Color(0.35f, 1f, 0.72f, 1f);
        }

        const float slotSize = 54f;
        const float gap = 8f;
        const float padX = 10f;
        const float padY = 6f;
        float barW = padX * 2f + slotSize * 3f + gap * 2f;
        float barH = padY * 2f + slotSize + 15f;
        float barX = (virtualW - barW) * 0.5f;
        float barY = virtualH - barH - 12f;

        Color prevCol = GUI.color;
        Color prevBg = GUI.backgroundColor;

        // Nền thanh 3 ô
        GUI.color = new Color(0.05f, 0.08f, 0.13f, 0.88f);
        GUI.DrawTexture(new Rect(barX, barY, barW, barH), Texture2D.whiteTexture);
        GUI.color = new Color(0.24f, 0.55f, 0.72f, 0.65f);
        GUI.DrawTexture(new Rect(barX, barY, barW, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(barX, barY + barH - 2f, barW, 2f), Texture2D.whiteTexture);

        for (int s = 0; s < 3; s++)
        {
            string itemId = QuickSlotItemIds[s];
            int qty = GetItemCount(itemId);
            bool hasItem = qty > 0;
            bool isGiantDone = (s == 2 && PlayerHealth.usedAntidote);

            float sx = barX + padX + s * (slotSize + gap);
            float sy = barY + padY;
            Rect slotRect = new Rect(sx, sy, slotSize, slotSize);

            // Khung ô
            GUI.color = hasItem
                ? (s == 2 ? new Color(0.10f, 0.24f, 0.34f, 0.96f) : new Color(0.10f, 0.16f, 0.24f, 0.95f))
                : new Color(0.07f, 0.09f, 0.13f, 0.80f);
            GUI.DrawTexture(slotRect, Texture2D.whiteTexture);

            // Viền ô
            Color borderCol = isGiantDone
                ? new Color(0.25f, 0.95f, 0.62f, 0.95f)
                : (hasItem
                    ? (s == 2 ? new Color(0.98f, 0.82f, 0.20f, 0.95f) : new Color(0.32f, 0.78f, 0.95f, 0.85f))
                    : new Color(0.28f, 0.34f, 0.42f, 0.55f));
            GUI.color = borderCol;
            GUI.DrawTexture(new Rect(sx, sy, slotSize, 1.5f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx, sy + slotSize - 1.5f, slotSize, 1.5f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx, sy, 1.5f, slotSize), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx + slotSize - 1.5f, sy, 1.5f, slotSize), Texture2D.whiteTexture);

            // Icon item (mờ đi nếu số lượng = 0)
            Texture2D iconTex = GetItemIconTexture(itemId);
            if (iconTex != null)
            {
                GUI.color = hasItem ? Color.white : new Color(1f, 1f, 1f, 0.26f);
                GUI.DrawTexture(new Rect(sx + 8f, sy + 8f, slotSize - 16f, slotSize - 16f), iconTex, ScaleMode.ScaleToFit, true);
            }

            // Phím tắt [1] [2] [3]
            GUI.color = Color.white;
            GUI.Label(new Rect(sx + 3f, sy + 1f, 22f, 16f), $"[{s + 1}]", s_hotbarKeyStyle);

            // Số lượng hoặc trạng thái Đã Hóa Lớn
            if (hasItem)
            {
                GUI.Label(new Rect(sx, sy + slotSize - 17f, slotSize - 4f, 16f), $"x{qty}", s_hotbarQtyStyle);
            }
            else if (isGiantDone)
            {
                GUI.Label(new Rect(sx, sy + slotSize - 16f, slotSize, 15f), "✓ LỚN", s_hotbarBadgeStyle);
            }

            // Nhãn tên ngắn dưới ô
            string label = isGiantDone ? "✓ Hóa Lớn" : QuickSlotShortLabels[s];
            GUI.Label(new Rect(sx - 4f, sy + slotSize + 1f, slotSize + 8f, 14f), label, isGiantDone ? s_hotbarBadgeStyle : s_hotbarLabelStyle);

            // Cho phép click chuột trực tiếp vào ô để sử dụng
            GUI.backgroundColor = Color.clear;
            if (GUI.Button(slotRect, GUIContent.none, GUIStyle.none))
            {
                UseQuickSlot(s);
            }
        }

        GUI.backgroundColor = prevBg;
        GUI.color = prevCol;
    }

    /// <summary>Gợi ý công dụng + phím tắt phù hợp với đúng loại vật phẩm vừa nhặt.</summary>
    static void GetPickupHudHintLines(string itemId, out string line2, out string line3)
    {
        switch ((itemId ?? "").ToLowerInvariant())
        {
            case "health_syringe":
                line2 = "💊 Vật phẩm Hồi phục (+30 HP)";
                line3 = "⌨️ Nhấn [1] hoặc [H] hồi máu nhanh  •  [B] Túi Đồ";
                break;
            case "antidote_serum":
                line2 = "🧪 Huyết Thanh Giải Độc (-25% Độc tố)";
                line3 = "⌨️ Nhấn [2] hoặc [V] giải độc nhanh  •  [B] Túi Đồ";
                break;
            case "antidote_essence":
                line2 = "🧬 Nguyên liệu 1/2 (Tinh Chất Kháng Độc)";
                line3 = "⌨️ Mở Bàn Chế Tạo [C] ghép Thuốc Giải Độc Hóa Lớn";
                break;
            case "growth_catalyst":
                line2 = "⚗️ Nguyên liệu 2/2 (Dung Dịch Phóng Đại Nano)";
                line3 = "⌨️ Mở Bàn Chế Tạo [C] ghép Thuốc Giải Độc Hóa Lớn";
                break;
            case "giant_antidote_elixir":
                line2 = "✨ Thuốc Giải Độc Hóa Lớn (0% Độc • Hóa Lớn • Good Ending)";
                line3 = "⌨️ Nhấn [3] để uống ngay  •  Hoặc mở Túi Đồ [B]";
                break;
            case "stone_hammer":
                line2 = "🔨 Vũ khí cận chiến";
                line3 = "⌨️ Mở Túi Đồ [B] để cầm lên tay";
                break;
            case "poison_thorn_spear":
                line2 = "⚔️ Vũ khí cận chiến (Giáo Gai Độc)";
                line3 = "⌨️ Mở Túi Đồ [B] để trang bị";
                break;
            case "torch":
                line2 = "🏮 Công cụ thắp sáng & đốt mạng nhện";
                line3 = "⌨️ Mở Túi Đồ [B] để cầm Đuốc";
                break;
            case "ladder":
                line2 = "🪜 Công cụ leo lên vị trí cao";
                line3 = "⌨️ Tới điểm đặt thang nhấn [E]";
                break;
            case "backpack":
                line2 = "🎒 Trang bị mở rộng Túi Đồ";
                line3 = "⌨️ Mở Túi Đồ [B] để trang bị";
                break;
            case "serum_vial":
            case "catalyst_core":
            case "keycard_clue":
                line2 = "🔑 Vật phẩm Nhiệm vụ quan trọng";
                line3 = "⌨️ Mang tới thiết bị nhiệm vụ nhấn [E]";
                break;
            case "gold_coin":
                line2 = "🪙 Tiền tệ trong game";
                line3 = "⌨️ Dùng tại Cửa hàng NPC [E]";
                break;
            default:
                line2 = "🧱 Nguyên liệu dùng để Chế tạo";
                line3 = "⌨️ Nhấn [C] mở Bàn Chế Tạo  •  [B] Túi Đồ";
                break;
        }
    }

    // ============================================================
    // ĐỒNG BỘ VỚI BACKEND DATABASE (API: /api/inventory)
    // ============================================================
    IEnumerator FetchInventoryFromDbRoutine()
    {
        string token = PlayerPrefs.GetString("auth_token", "");
        if (string.IsNullOrEmpty(token)) yield break;

        using (UnityWebRequest req = UnityWebRequest.Get($"{apiBaseUrl}/api/inventory"))
        {
            req.SetRequestHeader("Authorization", "Bearer " + token);
            yield return req.SendWebRequest();
        }
    }

    IEnumerator SyncItemWithDbRoutine(string itemId, int quantity, bool isAdd)
    {
        string token = PlayerPrefs.GetString("auth_token", "");
        if (string.IsNullOrEmpty(token)) yield break;

        string endpoint = isAdd ? $"{apiBaseUrl}/api/inventory/add" : $"{apiBaseUrl}/api/inventory/use";
        string jsonBody = $"{{\"itemId\":\"{itemId}\",\"quantity\":{quantity}}}";

        using (UnityWebRequest req = new UnityWebRequest(endpoint, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(jsonBody);
            req.uploadHandler = new UploadHandlerRaw(bodyRaw);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);

            yield return req.SendWebRequest();
        }
    }

    // ============================================================
    // TẢI CẤU HÌNH & VẬT PHẨM TỪ BACKEND (API: /api/v1/game/...)
    // ============================================================
    public IEnumerator LoadGameDataFromServer(bool isBackgroundPoll = false, bool forceToast = false)
    {
        string combinedJson = "";
        bool anySuccess = false;

        // 1. Tải Base Attributes (Chỉ số nhân vật, quái vật & cấu hình chung)
        string attrsUrl = $"{apiBaseUrl}/api/v1/game/attributes";
        using (UnityWebRequest req = UnityWebRequest.Get(attrsUrl))
        {
            req.timeout = 4;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    string json = req.downloadHandler.text;
                    combinedJson += json;
                    anySuccess = true;
                    ParseAndApplyGameAttributes(json);
                    if (!isBackgroundPoll)
                        Debug.Log("✅ [InventoryManager] Đã tải Game Attributes từ Backend Server!");
                }
                catch (System.Exception ex)
                {
                    if (!isBackgroundPoll)
                        Debug.LogWarning("[InventoryManager] Lỗi xử lý Attributes JSON: " + ex.Message);
                }
            }
            else if (!isBackgroundPoll)
            {
                Debug.Log("[InventoryManager] Backend offline hoặc không phản hồi. Sử dụng chỉ số mặc định.");
            }
        }

        // 2. Tải Item Definitions (Vật phẩm & Thuộc tính)
        string itemsUrl = $"{apiBaseUrl}/api/v1/game/items";
        using (UnityWebRequest req = UnityWebRequest.Get(itemsUrl))
        {
            req.timeout = 4;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    string json = req.downloadHandler.text;
                    combinedJson += "|" + json;
                    anySuccess = true;
                    ParseAndApplyItems(json);
                    if (!isBackgroundPoll)
                        Debug.Log("✅ [InventoryManager] Đã tải Item Definitions từ Backend Server!");
                }
                catch (System.Exception ex)
                {
                    if (!isBackgroundPoll)
                        Debug.LogWarning("[InventoryManager] Lỗi xử lý Items JSON: " + ex.Message);
                }
            }
            else if (!isBackgroundPoll)
            {
                Debug.Log("[InventoryManager] Backend offline. Sử dụng định nghĩa vật phẩm mặc định.");
            }
        }

        // 3. Tải Crafting Recipes (Công thức chế tạo từ Database MongoDB)
        string recipesUrl = $"{apiBaseUrl}/api/v1/game/recipes";
        using (UnityWebRequest req = UnityWebRequest.Get(recipesUrl))
        {
            req.timeout = 4;
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    string json = req.downloadHandler.text;
                    combinedJson += "|" + json;
                    anySuccess = true;
                    ParseAndApplyRecipes(json, !isBackgroundPoll);
                    if (!isBackgroundPoll)
                        Debug.Log("✅ [InventoryManager] Đã tải Crafting Recipes từ Backend Server (MongoDB)!");
                }
                catch (System.Exception ex)
                {
                    if (!isBackgroundPoll)
                        Debug.LogWarning("[InventoryManager] Lỗi xử lý Recipes JSON: " + ex.Message);
                }
            }
            else if (!isBackgroundPoll)
            {
                Debug.Log("[InventoryManager] Backend offline. Sử dụng danh sách công thức mặc định.");
            }
        }

        if (anySuccess)
        {
            string activeToken = GetActiveAuthToken();
            if (!string.IsNullOrEmpty(activeToken))
            {
                using (UnityWebRequest coinReq = UnityWebRequest.Get($"{apiBaseUrl}/api/v1/game/coins"))
                {
                    coinReq.SetRequestHeader("Authorization", $"Bearer {activeToken}");
                    coinReq.timeout = 4;
                    yield return coinReq.SendWebRequest();
                    if (coinReq.result == UnityWebRequest.Result.Success)
                    {
                        try
                        {
                            var coinEnv = JsonUtility.FromJson<BackendCoinsEnvelope>(coinReq.downloadHandler.text);
                            if (coinEnv != null && coinEnv.success && coinEnv.data != null)
                            {
                                int serverCoins = Mathf.Max(0, coinEnv.data.coins);
                                if (s_lastServerUserCoins < 0)
                                {
                                    s_lastServerUserCoins = serverCoins;
                                    if (serverCoins != PlayerHealth.Coins)
                                    {
                                        s_suppressNextCoinSync = true;
                                        PlayerHealth.SetCoinsFromServer(serverCoins, false);
                                        s_suppressNextCoinSync = false;
                                    }
                                }
                                else if (serverCoins != s_lastServerUserCoins)
                                {
                                    s_lastServerUserCoins = serverCoins;
                                    s_suppressNextCoinSync = true;
                                    PlayerHealth.SetCoinsFromServer(serverCoins, true, $"🪙 Admin Web đã cập nhật số Xu tài khoản: {serverCoins:N0} Xu!");
                                    s_suppressNextCoinSync = false;
                                }

                                int serverGold = Mathf.Max(0, coinEnv.data.gold);
                                if (s_lastServerUserGold < 0)
                                {
                                    s_lastServerUserGold = serverGold;
                                    if (serverGold > PlayerHealth.Gold)
                                    {
                                        s_suppressNextGoldSync = true;
                                        PlayerHealth.SetGoldFromServer(serverGold, false);
                                        s_suppressNextGoldSync = false;
                                    }
                                }
                                else if (serverGold != s_lastServerUserGold)
                                {
                                    s_lastServerUserGold = serverGold;
                                    s_suppressNextGoldSync = true;
                                    PlayerHealth.SetGoldFromServer(serverGold, true, $"👑 Admin Web đã cập nhật Đồng Vàng tài khoản: {serverGold:N0} Vàng!");
                                    s_suppressNextGoldSync = false;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }

            backendReachable = true;
            bool changed = !string.IsNullOrEmpty(lastSyncedSignature) && lastSyncedSignature != combinedJson;
            lastSyncedSignature = combinedJson;
            if (forceToast || changed)
            {
                ItemPickup.ShowToast("🔄 Đã áp dụng thông số Game mới nhất từ Admin Web & Backend!");
                Debug.Log("🔄 [InventoryManager] Đã cập nhật trực tiếp thông số Game từ Admin Web!");
            }
        }
        else
        {
            backendReachable = false;
        }
    }

    void ParseAndApplyGameAttributes(string json)
    {
        BackendGameAttrsEnvelope env = JsonUtility.FromJson<BackendGameAttrsEnvelope>(json);
        if (env == null || env.data == null) return;

        float enemyDmgMult = 1.0f;
        if (env.data.globalConfig != null)
        {
            var g = env.data.globalConfig;
            if (g.gameSpeed > 0.1f && !ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen && (ProjectShrink.Shop.ShopManager.Instance == null || !ProjectShrink.Shop.ShopManager.Instance.IsShopOpen))
            {
                Time.timeScale = Mathf.Clamp(g.gameSpeed, 0.2f, 3.0f);
            }
            if (g.enemyDamageMultiplier > 0.01f)
            {
                enemyDmgMult = g.enemyDamageMultiplier;
            }
            if (playerHealth == null)
                playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInParent<PlayerHealth>() ?? FindAnyObjectByType<PlayerHealth>();
            if (playerHealth != null)
            {
                // Cơ chế độc mới: độc chỉ cộng +25% khi nhân vật chết, không tự tăng theo thời gian hay quái đánh
                playerHealth.passivePoisonPerSecond = 0f;
            }
            if (!s_welcomeToastShown && !string.IsNullOrWhiteSpace(g.welcomeMessage))
            {
                s_welcomeToastShown = true;
                ItemPickup.ShowToast($"📢 {g.welcomeMessage}");
            }
            if (g.maintenanceMode)
            {
                ItemPickup.ShowToast("🛠️ Server đang bật Chế Độ Bảo Trì từ Web Admin!");
            }
        }

        if (env.data.character != null)
        {
            var c = env.data.character;
            if (playerController == null)
                playerController = GetComponent<PlayerController>() ?? GetComponentInParent<PlayerController>() ?? FindAnyObjectByType<PlayerController>();

            if (playerController != null)
            {
                if (c.walkSpeed > 0f) playerController.walkSpeed = c.walkSpeed;
                if (c.runSpeed > 0f) playerController.runSpeed = c.runSpeed;
                if (c.jumpForce > 0f) playerController.jumpForce = c.jumpForce;
                if (c.attackDamage > 0f) playerController.baseAttackDamage = c.attackDamage;
            }

            if (playerHealth == null)
                playerHealth = GetComponent<PlayerHealth>() ?? GetComponentInParent<PlayerHealth>() ?? FindAnyObjectByType<PlayerHealth>();

            float targetMaxHp = c.maxHP > 0f
                ? c.maxHP
                : (env.data.globalConfig != null && env.data.globalConfig.playerHealthBase > 0f ? env.data.globalConfig.playerHealthBase : 0f);

            if (playerHealth != null && targetMaxHp > 0f)
            {
                if (Mathf.Abs(playerHealth.maxHealth - targetMaxHp) > 0.01f)
                {
                    playerHealth.maxHealth = targetMaxHp;
                    playerHealth.currentHealth = targetMaxHp;
                }
            }
        }

        if (env.data.enemies != null && env.data.enemies.enemies != null)
        {
            foreach (var e in env.data.enemies.enemies)
            {
                if (!string.IsNullOrEmpty(e.enemyId))
                {
                    ServerEnemyCache[e.enemyId] = new ServerEnemyInfo
                    {
                        enemyId = e.enemyId,
                        hp = e.hp,
                        damage = e.damage * enemyDmgMult,
                        speed = e.speed,
                        attackRange = e.attackRange,
                        detectionRange = e.detectionRange,
                        dropItemId = e.dropItemId,
                        dropRate = e.dropRate
                    };
                }
            }

            foreach (var enemy in EnemyAI.ActiveEnemies)
            {
                if (enemy != null) enemy.ApplyServerConfig();
            }

            foreach (var drone in ProjectShrink.Security.SecurityDroneAI.ActiveDrones)
            {
                if (drone != null) drone.ApplyServerConfig();
            }

            if (FinalBossAI.ActiveBoss != null)
            {
                FinalBossAI.ActiveBoss.ApplyServerConfig();
            }
        }

        if (env.data.playerEconomy != null)
        {
            var econ = env.data.playerEconomy;
            if (econ.goldToCoinsRate > 0)
            {
                var wm = ProjectShrink.Shop.WalletManager.EnsureInstance();
                if (wm != null) wm.goldToCoinsRate = econ.goldToCoinsRate;
            }

            if (!s_economyInitialized)
            {
                s_economyInitialized = true;
                s_lastAppliedCoinsRevision = econ.coinsRevision;
                s_lastAppliedGoldRevision = econ.goldRevision;

                if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn && AuthManager.Instance.CurrentUser != null)
                {
                    s_lastServerUserCoins = Mathf.Max(0, AuthManager.Instance.CurrentUser.coins);
                    if (s_lastServerUserCoins != PlayerHealth.Coins)
                    {
                        s_suppressNextCoinSync = true;
                        PlayerHealth.SetCoinsFromServer(s_lastServerUserCoins, false);
                        s_suppressNextCoinSync = false;
                    }

                    s_lastServerUserGold = Mathf.Max(0, AuthManager.Instance.CurrentUser.gold);
                    if (s_lastServerUserGold != PlayerHealth.Gold)
                    {
                        s_suppressNextGoldSync = true;
                        PlayerHealth.SetGoldFromServer(s_lastServerUserGold, false);
                        s_suppressNextGoldSync = false;
                    }
                }
                else if (econ.coinsRevision > 0)
                {
                    s_suppressNextCoinSync = true;
                    PlayerHealth.SetCoinsFromServer(econ.liveOverrideCoins, false);
                    s_suppressNextCoinSync = false;
                }
                else if (econ.startingCoins > PlayerHealth.Coins)
                {
                    s_suppressNextCoinSync = true;
                    PlayerHealth.SetCoinsFromServer(econ.startingCoins, false);
                    s_suppressNextCoinSync = false;
                }

                if (econ.goldRevision > 0)
                {
                    s_suppressNextGoldSync = true;
                    PlayerHealth.SetGoldFromServer(econ.liveOverrideGold, false);
                    s_suppressNextGoldSync = false;
                }
                else if (econ.startingGold > PlayerHealth.Gold)
                {
                    s_suppressNextGoldSync = true;
                    PlayerHealth.SetGoldFromServer(econ.startingGold, false);
                    s_suppressNextGoldSync = false;
                }
            }
            else
            {
                if (econ.coinsRevision > s_lastAppliedCoinsRevision)
                {
                    s_lastAppliedCoinsRevision = econ.coinsRevision;
                    s_lastServerUserCoins = Mathf.Max(0, econ.liveOverrideCoins);
                    s_suppressNextCoinSync = true;
                    PlayerHealth.SetCoinsFromServer(econ.liveOverrideCoins, true, $"🪙 Admin Web đã cập nhật số Xu: {econ.liveOverrideCoins:N0} Xu!");
                    s_suppressNextCoinSync = false;
                }

                if (econ.goldRevision > s_lastAppliedGoldRevision)
                {
                    s_lastAppliedGoldRevision = econ.goldRevision;
                    s_lastServerUserGold = Mathf.Max(0, econ.liveOverrideGold);
                    s_suppressNextGoldSync = true;
                    PlayerHealth.SetGoldFromServer(econ.liveOverrideGold, true, $"👑 Admin Web đã cập nhật Đồng Vàng: {econ.liveOverrideGold:N0} Vàng!");
                    s_suppressNextGoldSync = false;
                }
            }
        }

        if (env.data.nanoShop != null)
        {
            if (env.data.nanoShop.products != null)
            {
                s_nanoShopProducts.Clear();
                var shopPatches = new List<ProjectShrink.Shop.ShopManager.ServerShopProductPatch>();
                foreach (var sp in env.data.nanoShop.products)
                {
                    if (string.IsNullOrEmpty(sp.itemId)) continue;
                    s_nanoShopProducts.Add(new NanoShopProductEntry
                    {
                        itemId = sp.itemId,
                        itemName = !string.IsNullOrEmpty(sp.itemName) ? sp.itemName : sp.itemId,
                        description = sp.description ?? "",
                        price = Mathf.Max(0, sp.price),
                        stockCount = sp.stockCount,
                        currencyType = string.IsNullOrEmpty(sp.currencyType) ? "Gold" : sp.currencyType,
                    });
                    shopPatches.Add(new ProjectShrink.Shop.ShopManager.ServerShopProductPatch
                    {
                        itemId = sp.itemId,
                        itemName = !string.IsNullOrEmpty(sp.itemName) ? sp.itemName : sp.itemId,
                        description = sp.description ?? "",
                        price = Mathf.Max(1, sp.price),
                        stockCount = sp.stockCount,
                        hpRestore = sp.hpRestore,
                    });
                }

                if (ProjectShrink.Shop.ShopManager.Instance != null)
                {
                    ProjectShrink.Shop.ShopManager.Instance.ApplyServerShopProducts(false, shopPatches);
                }
            }

            if (env.data.nanoShop.spawnConfig != null)
            {
                var sc = env.data.nanoShop.spawnConfig;
                ProjectShrink.Shop.ShopNpcInteractable.ApplyServerNpcPlacement(
                    false,
                    env.data.nanoShop.name,
                    sc.spawnMap,
                    sc.posX,
                    sc.posY,
                    sc.posZ,
                    sc.useCustomPosition,
                    sc.presetSpot,
                    sc.snapToGround
                );
            }
            ProjectShrink.Shop.ShopNpcInteractable.ApplyServerNpcDialogue(
                false, env.data.nanoShop.name, env.data.nanoShop.greetingLine, env.data.nanoShop.farewellLine, env.data.nanoShop.tipLines);
            if (ProjectShrink.Shop.ShopManager.Instance != null)
                ProjectShrink.Shop.ShopManager.Instance.ApplyServerShopMeta(false, env.data.nanoShop.name, env.data.nanoShop.greetingLine);
        }

        if (env.data.vipShop != null)
        {
            if (env.data.vipShop.products != null && ProjectShrink.Shop.ShopManager.Instance != null)
            {
                var vipPatches = new List<ProjectShrink.Shop.ShopManager.ServerShopProductPatch>();
                foreach (var sp in env.data.vipShop.products)
                {
                    if (string.IsNullOrEmpty(sp.itemId)) continue;
                    vipPatches.Add(new ProjectShrink.Shop.ShopManager.ServerShopProductPatch
                    {
                        itemId = sp.itemId,
                        itemName = !string.IsNullOrEmpty(sp.itemName) ? sp.itemName : sp.itemId,
                        description = sp.description ?? "",
                        price = Mathf.Max(1, sp.price),
                        stockCount = sp.stockCount,
                        hpRestore = sp.hpRestore,
                    });
                }
                ProjectShrink.Shop.ShopManager.Instance.ApplyServerShopProducts(true, vipPatches);
            }

            if (env.data.vipShop.spawnConfig != null)
            {
                var sc = env.data.vipShop.spawnConfig;
                ProjectShrink.Shop.ShopNpcInteractable.ApplyServerNpcPlacement(
                    true,
                    env.data.vipShop.name,
                    sc.spawnMap,
                    sc.posX,
                    sc.posY,
                    sc.posZ,
                    sc.useCustomPosition,
                    sc.presetSpot,
                    sc.snapToGround
                );
            }
            ProjectShrink.Shop.ShopNpcInteractable.ApplyServerNpcDialogue(
                true, env.data.vipShop.name, env.data.vipShop.greetingLine, env.data.vipShop.farewellLine, env.data.vipShop.tipLines);
            if (ProjectShrink.Shop.ShopManager.Instance != null)
                ProjectShrink.Shop.ShopManager.Instance.ApplyServerShopMeta(true, env.data.vipShop.name, env.data.vipShop.greetingLine);
        }

        if (env.data.enemyMapSpawns != null)
        {
            ProjectShrink.Enemies.MapEnemySpawnDirector.ApplyServerMapSpawns(
                env.data.enemyMapSpawns.mapCounts,
                env.data.enemyMapSpawns.liveSpawnCommand
            );
        }
    }

    private static void RebuildRecipeGridPattern(RecipeDefinition recipe)
    {
        if (recipe == null || recipe.requiredItems == null) return;
        int currentCount = 0;
        Dictionary<string, int> patCounts = new Dictionary<string, int>();
        if (recipe.pattern != null && recipe.pattern.Length == 9)
        {
            for (int i = 0; i < 9; i++)
            {
                string id = recipe.pattern[i];
                if (string.IsNullOrEmpty(id)) continue;
                currentCount++;
                if (!patCounts.ContainsKey(id)) patCounts[id] = 0;
                patCounts[id]++;
            }
        }

        bool matchesAlready = patCounts.Count == recipe.requiredItems.Count;
        if (matchesAlready)
        {
            foreach (var kv in recipe.requiredItems)
            {
                if (!patCounts.TryGetValue(kv.Key, out int c) || c != kv.Value)
                {
                    matchesAlready = false;
                    break;
                }
            }
        }
        if (matchesAlready) return;

        string[] newPat = new string[9];
        int[] preferSlots = new int[] { 1, 4, 7, 0, 2, 3, 5, 6, 8 };
        int slotIdx = 0;
        foreach (var kv in recipe.requiredItems)
        {
            for (int q = 0; q < kv.Value && slotIdx < 9; q++)
            {
                newPat[preferSlots[slotIdx++]] = kv.Key;
            }
        }
        recipe.pattern = newPat;
    }

    void ParseAndApplyItems(string json)
    {
        BackendItemsEnvelope env = JsonUtility.FromJson<BackendItemsEnvelope>(json);
        if (env == null || env.data == null) return;

        foreach (var item in env.data)
        {
            if (string.IsNullOrEmpty(item.itemId)) continue;
            float healVal = item.attributes != null ? item.attributes.hpRestore : 0f;
            float dmgVal = item.attributes != null ? item.attributes.damage : 0f;

            ServerItemCache[item.itemId] = new ServerItemInfo
            {
                itemId = item.itemId,
                name = item.name,
                description = item.description,
                type = item.type,
                heal = healVal,
                damage = dmgVal
            };

            if (item.itemId == "poison_thorn_spear" && dmgVal > 0f)
            {
                spearBonusDamage = dmgVal;
            }
            else if (item.itemId == "stone_hammer" && dmgVal > 0f)
            {
                hammerBonusDamage = dmgVal;
            }

            // Cập nhật trực tiếp vào các vật phẩm đang có trong Túi Đồ của người chơi
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == item.itemId)
                {
                    if (!string.IsNullOrEmpty(item.name)) items[i].itemName = item.name;
                    if (!string.IsNullOrEmpty(item.description)) items[i].description = item.description;
                    if (healVal > 0f) items[i].healAmount = healVal;
                }
            }

            // Nếu vũ khí có craftingRecipe sửa từ trang CraftingResources trên AdminWeb, đồng bộ luôn vào AllRecipes
            if (item.craftingRecipe != null && item.craftingRecipe.Count > 0)
            {
                var localRecipe = AllRecipes.Find(r => r.resultId == item.itemId);
                if (localRecipe != null)
                {
                    if (!string.IsNullOrEmpty(item.name)) localRecipe.recipeName = item.name;
                    if (!string.IsNullOrEmpty(item.description)) localRecipe.shortDesc = item.description;
                    if (dmgVal > 0f) localRecipe.statsDesc = $"+{dmgVal} Sát Thương";
                    localRecipe.requiredItems.Clear();
                    foreach (var cr in item.craftingRecipe)
                    {
                        if (!string.IsNullOrEmpty(cr.materialItemId) && cr.quantityRequired > 0)
                        {
                            localRecipe.requiredItems[cr.materialItemId] = cr.quantityRequired;
                        }
                    }
                    RebuildRecipeGridPattern(localRecipe);
                }
            }
        }
    }

    void ParseAndApplyRecipes(string json, bool logSuccess = true)
    {
        BackendRecipesEnvelope env = JsonUtility.FromJson<BackendRecipesEnvelope>(json);
        if (env == null || env.data == null) return;

        int updatedCount = 0;
        HashSet<string> activeRecipeIds = new HashSet<string>();

        foreach (var serverRecipe in env.data)
        {
            if (string.IsNullOrEmpty(serverRecipe.outputItemId)) continue;
            string recId = !string.IsNullOrEmpty(serverRecipe.recipeId)
                ? serverRecipe.recipeId
                : ("RECIPE_" + serverRecipe.outputItemId.ToUpperInvariant());
            activeRecipeIds.Add(recId);

            // 1. Tìm đúng theo mã recipeId trước (tránh việc Balo_v2 và Balo gốc ghi đè lẫn nhau!)
            var localRecipe = AllRecipes.Find(r => r.recipeId == recId);

            // 2. Nếu chưa có trong danh sách, tạo mới hoàn toàn và thêm vào Sách Công Thức (AllRecipes)
            if (localRecipe == null)
            {
                localRecipe = new RecipeDefinition(
                    serverRecipe.outputItemId,
                    Mathf.Max(1, serverRecipe.outputQuantity),
                    !string.IsNullOrEmpty(serverRecipe.name) ? serverRecipe.name : serverRecipe.outputItemId,
                    !string.IsNullOrEmpty(serverRecipe.description) ? serverRecipe.description : "Công thức từ Admin Web",
                    !string.IsNullOrEmpty(serverRecipe.description) ? serverRecipe.description : "",
                    new string[9],
                    new Dictionary<string, int>(),
                    recId
                );
                AllRecipes.Add(localRecipe);
            }

            if (!string.IsNullOrEmpty(serverRecipe.name)) localRecipe.recipeName = serverRecipe.name;
            if (!string.IsNullOrEmpty(serverRecipe.description)) localRecipe.shortDesc = serverRecipe.description;
            if (serverRecipe.outputQuantity > 0) localRecipe.resultQuantity = serverRecipe.outputQuantity;

            if (serverRecipe.ingredients != null && serverRecipe.ingredients.Count > 0)
            {
                localRecipe.requiredItems.Clear();
                List<string> ingLabels = new List<string>();
                foreach (var ing in serverRecipe.ingredients)
                {
                    if (!string.IsNullOrEmpty(ing.itemId) && ing.quantity > 0)
                    {
                        localRecipe.requiredItems[ing.itemId] = ing.quantity;
                        string iName, iDesc, iType; float iH;
                        GetItemDefinition(ing.itemId, out iName, out iDesc, out iH, out iType);
                        ingLabels.Add($"{iName} x{ing.quantity}");
                    }
                }
                if (ingLabels.Count > 0)
                {
                    localRecipe.statsDesc = "Cần: " + string.Join(" + ", ingLabels);
                }
                RebuildRecipeGridPattern(localRecipe);
            }
            updatedCount++;
        }

        // Xóa các công thức đã bị xóa trên Admin Web (bảo vệ 3 công thức cốt truyện Thuốc Giải Độc Hóa Lớn nếu DB chưa seed)
        if (activeRecipeIds.Count > 0)
        {
            AllRecipes.RemoveAll(r =>
                !string.IsNullOrEmpty(r.recipeId)
                && !activeRecipeIds.Contains(r.recipeId)
                && r.recipeId != "RECIPE_ANTIDOTE_ESSENCE"
                && r.recipeId != "RECIPE_GROWTH_CATALYST"
                && r.recipeId != "RECIPE_GIANT_ANTIDOTE_ELIXIR");
        }

        if (logSuccess)
        {
            Debug.Log($"✅ [InventoryManager] Đồng bộ thành công {updatedCount}/{env.data.Count} công thức chế tạo từ Database MongoDB!");
        }
    }

    [System.Serializable]
    public class BackendGameAttrsEnvelope
    {
        public bool success;
        public string message;
        public BackendGameAttrsData data;
    }

    [System.Serializable]
    public class BackendGameAttrsData
    {
        public CharacterAttrsDto character;
        public EnemiesListWrapper enemies;
        public GlobalGameConfigDto globalConfig;
        public PlayerEconomyDto playerEconomy;
        public NanoShopDto nanoShop;
        public NanoShopDto vipShop;
        public EnemyMapSpawnsDto enemyMapSpawns;
    }

    [System.Serializable]
    public class EnemyMapSpawnsDto
    {
        public int revision;
        public List<ProjectShrink.Enemies.MapEnemySpawnDirector.MapCountEntry> mapCounts;
        public ProjectShrink.Enemies.MapEnemySpawnDirector.LiveSpawnCommand liveSpawnCommand;
    }

    [System.Serializable]
    public class NpcSpawnConfigDto
    {
        public string spawnMap;
        public float posX;
        public float posY;
        public float posZ;
        public bool useCustomPosition;
        public string presetSpot;
        public bool snapToGround = true;
    }

    [System.Serializable]
    public class PlayerEconomyDto
    {
        public int startingCoins;
        public int liveOverrideCoins;
        public int coinsRevision;
        public int startingGold;
        public int liveOverrideGold;
        public int goldRevision;
        public int goldToCoinsRate;
    }

    [System.Serializable]
    public class NanoShopDto
    {
        public string npcId;
        public string name;
        public string location;
        public string greetingLine;
        public string farewellLine;
        public List<string> tipLines;
        public NpcSpawnConfigDto spawnConfig;
        public List<NanoShopProductDto> products;
    }

    [System.Serializable]
    public class NanoShopProductDto
    {
        public string itemId;
        public int price;
        public string currencyType;
        public int stockCount;
        public string itemName;
        public string description;
        public float hpRestore;
        public float poisonReduce;
        public float damage;
    }

    [System.Serializable]
    public class GlobalGameConfigDto
    {
        public float gameSpeed;
        public float enemyDamageMultiplier;
        public float playerHealthBase;
        public float shrinkDuration;
        public int maxPlayersPerRoom;
        public bool maintenanceMode;
        public string welcomeMessage;
    }

    [System.Serializable]
    public class CharacterAttrsDto
    {
        public float walkSpeed;
        public float runSpeed;
        public float maxHP;
        public float attackDamage;
        public float jumpForce;
    }

    [System.Serializable]
    public class EnemiesListWrapper
    {
        public List<EnemyAttrDto> enemies;
    }

    [System.Serializable]
    public class EnemyAttrDto
    {
        public string enemyId;
        public float hp;
        public float damage;
        public float speed;
        public float attackRange;
        public float detectionRange;
        public string dropItemId;
        public float dropRate;
    }

    [System.Serializable]
    public class ItemCraftRecipeEntryDto
    {
        public string materialItemId;
        public int quantityRequired;
    }

    [System.Serializable]
    public class BackendItemDto
    {
        public string itemId;
        public string name;
        public string description;
        public string type;
        public float weight;
        public int maxStack;
        public bool usable;
        public ItemAttrDto attributes;
        public List<ItemCraftRecipeEntryDto> craftingRecipe;
    }

    [System.Serializable]
    public class ItemAttrDto
    {
        public float damage;
        public float hpRestore;
        public float durability;
    }

    [System.Serializable]
    public class BackendItemsEnvelope
    {
        public bool success;
        public string message;
        public List<BackendItemDto> data;
    }

    [System.Serializable]
    public class BackendRecipeIngredientDto
    {
        public string itemId;
        public int quantity;
    }

    [System.Serializable]
    public class BackendRecipeDto
    {
        public string recipeId;
        public string name;
        public string description;
        public string outputItemId;
        public int outputQuantity;
        public List<BackendRecipeIngredientDto> ingredients;
    }

    [System.Serializable]
    public class BackendCoinsData
    {
        public string username;
        public int coins;
        public int gold;
    }

    [System.Serializable]
    public class BackendCoinsEnvelope
    {
        public bool success;
        public string message;
        public BackendCoinsData data;
    }

    [System.Serializable]
    public class BackendRecipesEnvelope
    {
        public bool success;
        public string message;
        public List<BackendRecipeDto> data;
    }
}
