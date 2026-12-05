using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Dữ liệu 1 gói Nạp Xu (Top-Up) hiển thị trong Tab Nạp Xu của Cửa Hàng.
    /// Có thể chỉnh sửa tên gói, số Xu, thưởng nạp đầu và giá VNĐ trực tiếp trên Inspector của ShopCanvas.
    /// </summary>
    [Serializable]
    public class TopUpPackage
    {
        public string packageId = "pack_starter";
        public string packageName = "Gói Khởi Đầu";
        [Min(1)] public int baseCoins = 50;
        [Min(0)] public int bonusCoins = 10;
        [Tooltip("Bật để nhân đôi Xu gốc trong lần nạp đầu tiên của gói này")]
        public bool firstTimeDouble = true;
        [Min(1000)] public int priceVnd = 10000;
        public string badgeTag = "LẦN ĐẦU X2";
        [TextArea(2, 3)] public string description = "Gói nạp nhỏ gọn giúp bạn mua nhanh Ống Tiêm Sinh Lực và Huyết Thanh Giải Độc.";
        public Sprite customIcon;

        private string PrefKey => "SHOP_TOPUP_BOUGHT_" + packageId;

        public bool IsFirstTimeAvailable()
        {
            return firstTimeDouble && PlayerPrefs.GetInt(PrefKey, 0) == 0;
        }

        public int GetResolvedBonus()
        {
            return IsFirstTimeAvailable() ? baseCoins : bonusCoins;
        }

        public int GetTotalCoins()
        {
            return baseCoins + GetResolvedBonus();
        }

        public void MarkPurchased()
        {
            PlayerPrefs.SetInt(PrefKey, 1);
            PlayerPrefs.Save();
        }

        public void ResetFirstTimeFlag()
        {
            PlayerPrefs.DeleteKey(PrefKey);
        }

        public string GetFormattedVnd()
        {
            return string.Format("{0:#,0} đ", priceVnd).Replace(",", ".");
        }

        public string GetDisplayTag()
        {
            if (IsFirstTimeAvailable()) return "X2 LẦN ĐẦU";
            return string.IsNullOrWhiteSpace(badgeTag) ? "NHẬN NGAY" : badgeTag;
        }

        public static List<TopUpPackage> CreateDefaultPackages()
        {
            return new List<TopUpPackage>
            {
                new TopUpPackage
                {
                    packageId = "pack_starter",
                    packageName = "Gói Khởi Đầu",
                    baseCoins = 50,
                    bonusCoins = 5,
                    firstTimeDouble = true,
                    priceVnd = 10000,
                    badgeTag = "TIẾT KIỆM",
                    description = "Gói nạp nhẹ nhận Đồng Vàng VIP: đủ mua ngay Gói Ống Tiêm Sinh Lực và Huyết Thanh tại Shop VIP (NPC Nam)."
                },
                new TopUpPackage
                {
                    packageId = "pack_survivor",
                    packageName = "Gói Sinh Tồn",
                    baseCoins = 120,
                    bonusCoins = 20,
                    firstTimeDouble = true,
                    priceVnd = 20000,
                    badgeTag = "+17% THƯỞNG",
                    description = "Lựa chọn cân bằng nhận Đồng Vàng để sắm Bộ Đuốc VIP, Bộ Thang Leo VIP và thuốc hồi phục tại Shop VIP."
                },
                new TopUpPackage
                {
                    packageId = "pack_warrior",
                    packageName = "Gói Chiến Binh",
                    baseCoins = 300,
                    bonusCoins = 60,
                    firstTimeDouble = true,
                    priceVnd = 50000,
                    badgeTag = "PHỔ BIẾN",
                    description = "Gói được chọn nhiều nhất! Đủ Đồng Vàng sắm ngay Balo 24 Ô VIP, Búa Đá Chiến và Giáo Gai Độc tại Shop VIP."
                },
                new TopUpPackage
                {
                    packageId = "pack_hunter",
                    packageName = "Gói Thợ Săn Nano",
                    baseCoins = 650,
                    bonusCoins = 150,
                    firstTimeDouble = true,
                    priceVnd = 100000,
                    badgeTag = "+23% THƯỞNG",
                    description = "Nguồn Đồng Vàng dồi dào cho hành trình chinh phục toàn bộ 7 Map và đối đầu Boss cuối."
                },
                new TopUpPackage
                {
                    packageId = "pack_tycoon",
                    packageName = "Gói Đại Gia Nano",
                    baseCoins = 1500,
                    bonusCoins = 450,
                    firstTimeDouble = true,
                    priceVnd = 200000,
                    badgeTag = "SIÊU HỜI",
                    description = "Tỷ lệ quy đổi vượt trội kèm lượng Đồng Vàng thưởng cực lớn — sở hữu trọn bộ trang bị VIP trong tích tắc."
                },
                new TopUpPackage
                {
                    packageId = "pack_vip",
                    packageName = "Gói Siêu Cấp VIP",
                    baseCoins = 4000,
                    bonusCoins = 1500,
                    firstTimeDouble = false,
                    priceVnd = 500000,
                    badgeTag = "VIP +37%",
                    description = "Gói đặc quyền tối thượng dành cho nhà thám hiểm tối cao, tặng kèm ngay +1.500 Đồng Vàng thưởng không giới hạn số lần nạp."
                }
            };
        }
    }
}
