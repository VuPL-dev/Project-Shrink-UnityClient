using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Shop
{
    public enum ShopCurrencyType
    {
        Coins = 0, // Xu thường (Shop NPC Nữ — kiếm từ quái / bán đồ)
        Gold = 1   // Đồng Vàng VIP (Shop NPC Nam — nhận từ Nạp Tiền)
    }

    /// <summary>
    /// Danh mục hàng hóa của 1 cửa hàng (ScriptableObject).
    /// - Shop Bình Thường (NPC Nữ): currencyType = Coins (Xu), giữ nguyên danh mục mặc định.
    /// - Shop VIP (NPC Nam): currencyType = Gold (Đồng Vàng), dùng Đồng Vàng nạp tiền để mua.
    /// </summary>
    [CreateAssetMenu(fileName = "ShopCatalog_Default", menuName = "Project Shrink/Shop/Shop Catalog", order = 2)]
    public class ShopCatalog : ScriptableObject
    {
        [Header("Thông Tin Cửa Hàng")]
        public string shopTitle = "CỬA HÀNG NANO";

        [TextArea(1, 3)]
        public string greetingMessage = "Chào người sống sót! Dùng Xu kiếm được từ quái để mua trang bị sinh tồn.";

        [Tooltip("Loại tiền tệ dùng để mua hàng: Coins = Xu thường (NPC Nữ), Gold = Đồng Vàng (NPC Nam VIP)")]
        public ShopCurrencyType currencyType = ShopCurrencyType.Coins;

        [Tooltip("Cho phép người chơi bán lại vật phẩm trong Túi Đồ để lấy Xu")]
        public bool allowSelling = true;

        [Header("Danh Sách Vật Phẩm Đang Bán")]
        public List<ShopItemData> items = new List<ShopItemData>();

        public bool IsGoldShop => currencyType == ShopCurrencyType.Gold;
        public string GetCurrencyUnit() => IsGoldShop ? "VÀNG" : "XU";
        public string GetCurrencyFullName() => IsGoldShop ? "Đồng Vàng" : "Xu";
    }
}
