using UnityEngine;

namespace ProjectShrink.Shop
{
    public enum ShopItemCategory
    {
        Consumable = 0, // Hồi máu, Giải độc
        WeaponTool = 1, // Vũ khí & Công cụ (Giáo, Búa, Đuốc, Thang, Balo)
        Material = 2    // Nguyên liệu chế tạo (Gỗ, Gậy, Than, Đá, Dây, Vải...)
    }

    /// <summary>
    /// Dữ liệu 1 vật phẩm bán trong Shop (ScriptableObject).
    /// Cách tạo trong Unity 6: Chuột phải Project -> Create -> Project Shrink -> Shop -> Shop Item.
    /// </summary>
    [CreateAssetMenu(fileName = "ShopItem_New", menuName = "Project Shrink/Shop/Shop Item", order = 1)]
    public class ShopItemData : ScriptableObject
    {
        [Header("1. Định Danh Khớp InventoryManager")]
        [Tooltip("ID vật phẩm trong game: health_syringe, antidote_serum, torch, ladder, backpack, stone_hammer, poison_thorn_spear, wood, stick, coal, rope, cloth, stone, spider_silk, poison_thorn, long_bone...")]
        public string itemId = "health_syringe";

        [Tooltip("Tên hiển thị trong Shop (để trống sẽ tự lấy theo InventoryManager)")]
        public string displayName = "Ống Tiêm Sinh Lực";

        [TextArea(2, 4)]
        [Tooltip("Mô tả chi tiết hiển thị ở khung bên phải của Shop")]
        public string description = "Hồi phục ngay 30 HP cho nhân vật.";

        public ShopItemCategory category = ShopItemCategory.Consumable;

        [Header("2. Hình Ảnh (Tùy Chọn)")]
        [Tooltip("Icon 2D dạng Sprite. Nếu để trống, Shop tự lấy icon mặc định từ InventoryManager / Resources/ItemIcons.")]
        public Sprite icon;

        [Header("3. Giá & Số Lượng")]
        [Min(1)]
        [Tooltip("Giá mua (đơn vị: Xu)")]
        public int buyPrice = 25;

        [Min(0)]
        [Tooltip("Giá bán lại từ Túi Đồ (0 = không cho bán)")]
        public int sellPrice = 10;

        [Min(1)]
        [Tooltip("Số lượng nhận được mỗi lần mua (VD: mua 1 gói được 3 Khúc Gỗ)")]
        public int bundleQuantity = 1;

        [Tooltip("Giới hạn số lần mua trong phiên chơi (-1 = không giới hạn)")]
        public int maxStock = -1;

        [Header("4. Thông Số Dự Phòng Cho Vật Phẩm Mới")]
        [Tooltip("Lượng máu hồi phục nếu đây là Consumable tự tạo mới")]
        public float healAmount = 30f;

        [Tooltip("Loại lưu vào InventoryManager: Consumable, Weapon, Tool, Material")]
        public string inventoryItemType = "Consumable";

        public string GetResolvedName()
        {
            if (!string.IsNullOrWhiteSpace(displayName)) return displayName;
            InventoryManager.GetItemDefinition(itemId, out string defName, out _, out _, out _);
            return defName;
        }

        public string GetResolvedDescription()
        {
            if (!string.IsNullOrWhiteSpace(description)) return description;
            InventoryManager.GetItemDefinition(itemId, out _, out string defDesc, out _, out _);
            return defDesc;
        }

        public Texture2D GetResolvedIconTexture()
        {
            if (icon != null && icon.texture != null) return icon.texture;
            return InventoryManager.GetItemIconTexture(itemId);
        }

        public string GetCategoryLabel()
        {
            switch (category)
            {
                case ShopItemCategory.Consumable: return "Hồi Phục";
                case ShopItemCategory.WeaponTool: return "Vũ Khí & Công Cụ";
                case ShopItemCategory.Material: return "Nguyên Liệu";
                default: return "Khác";
            }
        }
    }
}
