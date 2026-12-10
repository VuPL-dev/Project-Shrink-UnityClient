using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Component gắn trên Prefab mỗi thẻ vật phẩm / gói nạp (ShopItemSlot.prefab) trong danh sách UGUI Shop.
    /// Hỗ trợ 9-slice Sci-Fi, icon đồng xu/khóa sắc nét, màu nhấn theo danh mục và tùy chỉnh màu ngay trong Inspector.
    /// </summary>
    public class ShopItemSlotUI : MonoBehaviour
    {
        [Header("1. Tham Chiếu UI")]
        public Button slotButton;
        public Image backgroundImage;
        public Image selectionBorder;
        public Image iconBoxBorder;
        public Image iconImage;
        public Text nameText;
        public Text subtitleText;
        public Image priceBadgeBg;
        public Image coinIconImage;
        public Image lockIconImage;
        public Text priceText;

        [Header("2. Bảng Màu Thẻ (Có Thể Sửa Tự Do Trong Inspector)")]
        public Color normalBgColor = new Color(0.085f, 0.125f, 0.195f, 0.94f);
        public Color selectedBgColor = new Color(0.135f, 0.215f, 0.315f, 0.98f);
        public Color priceBadgeNormalColor = new Color(0.05f, 0.08f, 0.13f, 0.92f);
        public Color priceBadgeSelectedColor = new Color(0.07f, 0.12f, 0.20f, 0.96f);
        public Color affordableColor = new Color(0.24f, 0.92f, 0.62f, 1f);
        public Color tooExpensiveColor = new Color(0.96f, 0.36f, 0.40f, 1f);
        public Color amberColor = new Color(1.00f, 0.84f, 0.30f, 1f);
        public Color cyanAccentColor = new Color(0.18f, 0.85f, 0.96f, 1f);
        public Color mutedColor = new Color(0.60f, 0.69f, 0.80f, 0.92f);

        [Header("3. Màu Nhấn Theo Danh Mục")]
        public Color consumableAccent = new Color(0.18f, 0.84f, 0.56f, 0.75f);
        public Color weaponToolAccent = new Color(0.18f, 0.84f, 0.96f, 0.75f);
        public Color materialAccent = new Color(0.96f, 0.74f, 0.24f, 0.75f);

        private static readonly Dictionary<Texture2D, Sprite> s_textureSpriteCache = new Dictionary<Texture2D, Sprite>();
        private static Sprite s_goldCoinSpriteCache;
        private static Sprite s_silverCoinSpriteCache;

        public static readonly Color GoldCoinTextColor = new Color(1f, 0.84f, 0.24f, 1f);
        public static readonly Color SilverCoinTextColor = new Color(0.86f, 0.91f, 0.98f, 1f);

        private Action onClickCallback;

        private void Awake()
        {
            if (slotButton != null)
            {
                slotButton.onClick.RemoveListener(HandleClicked);
                slotButton.onClick.AddListener(HandleClicked);
            }
            EnsureReadablePriceBadgeLayout();
        }

        private void EnsureReadablePriceBadgeLayout()
        {
            if (priceBadgeBg != null)
            {
                RectTransform badgeRt = priceBadgeBg.rectTransform;
                if (badgeRt.sizeDelta.x < 192f)
                {
                    badgeRt.sizeDelta = new Vector2(196f, Mathf.Max(46f, badgeRt.sizeDelta.y));
                }
            }

            if (coinIconImage != null)
            {
                RectTransform coinRt = coinIconImage.rectTransform;
                coinRt.anchorMin = new Vector2(0f, 0.5f);
                coinRt.anchorMax = new Vector2(0f, 0.5f);
                coinRt.pivot = new Vector2(0f, 0.5f);
                coinRt.anchoredPosition = new Vector2(10f, 0f);
                coinRt.sizeDelta = new Vector2(22f, 22f);
            }

            if (priceText != null)
            {
                RectTransform pRt = priceText.rectTransform;
                pRt.anchorMin = Vector2.zero;
                pRt.anchorMax = Vector2.one;
                pRt.offsetMin = new Vector2(coinIconImage != null ? 36f : 10f, 4f);
                pRt.offsetMax = new Vector2(-10f, -4f);
                priceText.alignment = TextAnchor.MiddleRight;
                priceText.resizeTextForBestFit = true;
                priceText.resizeTextMinSize = 11;
                priceText.resizeTextMaxSize = 19;
                priceText.horizontalOverflow = HorizontalWrapMode.Wrap;
                priceText.verticalOverflow = VerticalWrapMode.Truncate;
            }
        }

        private void HandleClicked()
        {
            onClickCallback?.Invoke();
        }

        public void ApplyFont(Font customFont)
        {
            if (customFont == null) return;
            if (nameText != null) nameText.font = customFont;
            if (subtitleText != null) subtitleText.font = customFont;
            if (priceText != null) priceText.font = customFont;
        }

        public void BindBuyItem(ShopItemData item, int remainingStock, bool isSelected, Action onClick, bool useGoldCurrency = false)
        {
            onClickCallback = onClick;
            if (item == null) return;

            bool outOfStock = remainingStock == 0;
            int balance = useGoldCurrency ? PlayerHealth.Gold : PlayerHealth.Coins;
            bool canAfford = balance >= item.buyPrice && !outOfStock;

            if (nameText != null)
            {
                string qtySuffix = item.bundleQuantity > 1 ? $"  x{item.bundleQuantity}" : "";
                nameText.text = item.GetResolvedName() + qtySuffix;
                nameText.color = outOfStock ? mutedColor : Color.white;
            }

            if (subtitleText != null)
            {
                subtitleText.text = remainingStock < 0
                    ? item.GetCategoryLabel()
                    : (outOfStock ? "HẾT HÀNG" : $"{item.GetCategoryLabel()}  •  Còn {remainingStock}");
                subtitleText.color = outOfStock ? tooExpensiveColor : mutedColor;
            }

            if (priceText != null)
            {
                EnsureReadablePriceBadgeLayout();
                string suffix = useGoldCurrency ? " VÀNG" : " XU";
                priceText.text = outOfStock ? "HẾT HÀNG" : $"{item.buyPrice:N0}{suffix}";
                priceText.color = outOfStock
                    ? mutedColor
                    : (canAfford ? (useGoldCurrency ? GoldCoinTextColor : SilverCoinTextColor) : tooExpensiveColor);
            }

            if (coinIconImage != null)
            {
                coinIconImage.gameObject.SetActive(!outOfStock);
                ApplyCurrencyCoinVisual(coinIconImage, useGoldCurrency);
            }
            if (lockIconImage != null) lockIconImage.gameObject.SetActive(false);

            if (iconBoxBorder != null)
            {
                iconBoxBorder.color = GetCategoryAccent(item.category);
            }

            ApplyIcon(item.icon, item.GetResolvedIconTexture());
            ApplySelectionVisual(isSelected, cyanAccentColor);
        }

        public void BindSellItem(InventoryManager.SlotItem slot, int sellPrice, bool sellable, bool isSelected, Action onClick)
        {
            onClickCallback = onClick;
            if (slot == null) return;

            if (nameText != null)
            {
                nameText.text = $"{slot.itemName}  (x{slot.quantity})";
                nameText.color = sellable ? Color.white : mutedColor;
            }

            if (subtitleText != null)
            {
                subtitleText.text = sellable ? $"Loại: {slot.type}" : $"Loại: {slot.type}  •  Không thể bán";
                subtitleText.color = mutedColor;
            }

            if (priceText != null)
            {
                priceText.text = sellable ? $"+{sellPrice} XU" : "KHÓA";
                priceText.color = sellable ? SilverCoinTextColor : mutedColor;
            }

            if (coinIconImage != null)
            {
                coinIconImage.gameObject.SetActive(sellable);
                ApplyCurrencyCoinVisual(coinIconImage, isGold: false);
            }
            if (lockIconImage != null) lockIconImage.gameObject.SetActive(!sellable);

            if (iconBoxBorder != null)
            {
                iconBoxBorder.color = sellable ? new Color(1f, 0.82f, 0.30f, 0.65f) : new Color(0.42f, 0.48f, 0.56f, 0.45f);
            }

            Texture2D tex = InventoryManager.GetItemIconTexture(slot.itemId);
            ApplyIcon(null, tex);
            ApplySelectionVisual(isSelected, amberColor);
        }

        public void BindTopUpPackage(TopUpPackage pkg, Sprite defaultCoinSprite, bool isSelected, Action onClick)
        {
            onClickCallback = onClick;
            if (pkg == null) return;

            int bonus = pkg.GetResolvedBonus();
            int total = pkg.GetTotalCoins();

            if (nameText != null)
            {
                nameText.text = $"{pkg.packageName}  (+{total:N0} VÀNG)";
                nameText.color = Color.white;
            }

            if (subtitleText != null)
            {
                string tag = pkg.GetDisplayTag();
                subtitleText.text = bonus > 0
                    ? $"[{tag}]  {pkg.baseCoins:N0} Vàng gốc + {bonus:N0} Vàng thưởng"
                    : $"[{tag}]  Nhận ngay {pkg.baseCoins:N0} Đồng Vàng VIP";
                subtitleText.color = pkg.IsFirstTimeAvailable() ? amberColor : affordableColor;
            }

            if (priceText != null)
            {
                priceText.text = pkg.GetFormattedVnd();
                priceText.color = Color.white;
            }

            if (coinIconImage != null) coinIconImage.gameObject.SetActive(false);
            if (lockIconImage != null) lockIconImage.gameObject.SetActive(false);

            if (iconBoxBorder != null)
            {
                iconBoxBorder.color = amberColor;
            }

            Sprite sp = pkg.customIcon != null ? pkg.customIcon : defaultCoinSprite;
            ApplyIcon(sp, null);
            ApplySelectionVisual(isSelected, amberColor);
        }

        private Color GetCategoryAccent(ShopItemCategory cat)
        {
            switch (cat)
            {
                case ShopItemCategory.Consumable: return consumableAccent;
                case ShopItemCategory.WeaponTool: return weaponToolAccent;
                case ShopItemCategory.Material: return materialAccent;
                default: return cyanAccentColor;
            }
        }

        private void ApplyIcon(Sprite preferredSprite, Texture2D fallbackTex)
        {
            if (iconImage == null) return;
            Sprite spriteToUse = preferredSprite != null ? preferredSprite : GetOrCreateSprite(fallbackTex);
            iconImage.sprite = spriteToUse;
            iconImage.preserveAspect = true;
            iconImage.enabled = spriteToUse != null;
            iconImage.color = Color.white;
        }

        private void ApplySelectionVisual(bool isSelected, Color borderColor)
        {
            if (backgroundImage != null)
            {
                backgroundImage.color = isSelected ? selectedBgColor : normalBgColor;
            }

            if (priceBadgeBg != null)
            {
                priceBadgeBg.color = isSelected ? priceBadgeSelectedColor : priceBadgeNormalColor;
            }

            if (selectionBorder != null)
            {
                selectionBorder.enabled = isSelected;
                selectionBorder.color = borderColor;
            }
        }

        public static Sprite GetOrCreateSprite(Texture2D tex)
        {
            if (tex == null) return null;
            if (s_textureSpriteCache.TryGetValue(tex, out Sprite cached) && cached != null)
                return cached;

            Sprite created = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f
            );
            s_textureSpriteCache[tex] = created;
            return created;
        }

        /// <summary>
        /// Tạo & cache Sprite Đồng Xu Bạc từ Sprite Đồng Vàng gốc (chuyển ánh kim bạc sắc nét).
        /// </summary>
        public static Sprite GetSilverCoinSprite(Sprite goldSource)
        {
            if (s_silverCoinSpriteCache != null) return s_silverCoinSpriteCache;
            if (goldSource == null || goldSource.texture == null) return null;

            Texture srcTex = goldSource.texture;
            int w = srcTex.width;
            int h = srcTex.height;
            if (w <= 0 || h <= 0) return goldSource;

            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Texture2D readable = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(srcTex, rt);
                RenderTexture.active = rt;
                readable.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                readable.Apply();

                Color32[] pixels = readable.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 c = pixels[i];
                    if (c.a == 0) continue;
                    float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 0.98f + 8f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 1.01f + 12f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 1.08f + 20f), 0, 255);
                    pixels[i] = new Color32(r, g, b, c.a);
                }
                readable.SetPixels32(pixels);
                readable.Apply();
                readable.filterMode = FilterMode.Bilinear;
                readable.wrapMode = TextureWrapMode.Clamp;

                s_silverCoinSpriteCache = Sprite.Create(
                    readable,
                    new Rect(0f, 0f, w, h),
                    new Vector2(0.5f, 0.5f),
                    goldSource.pixelsPerUnit > 0f ? goldSource.pixelsPerUnit : 100f
                );
                return s_silverCoinSpriteCache;
            }
            catch
            {
                UnityEngine.Object.Destroy(readable);
                return goldSource;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// Đảm bảo đã tìm và cache Sprite Đồng Vàng gốc từ ShopCanvas (dù người chơi chưa mở Shop).
        /// </summary>
        public static Sprite GetGoldCoinSprite()
        {
            if (s_goldCoinSpriteCache != null) return s_goldCoinSpriteCache;

            GameObject shopCanvasObj = Resources.Load<GameObject>("Shop/ShopCanvas");
            if (shopCanvasObj != null)
            {
                Image[] imgs = shopCanvasObj.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < imgs.Length; i++)
                {
                    if (imgs[i] != null && imgs[i].sprite != null &&
                        imgs[i].name.IndexOf("CoinIcon", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        s_goldCoinSpriteCache = imgs[i].sprite;
                        return s_goldCoinSpriteCache;
                    }
                }
            }

            ShopCanvasUI existingCanvas = UnityEngine.Object.FindAnyObjectByType<ShopCanvasUI>(FindObjectsInactive.Include);
            if (existingCanvas != null)
            {
                Image[] imgs = existingCanvas.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < imgs.Length; i++)
                {
                    if (imgs[i] != null && imgs[i].sprite != null && imgs[i].sprite != s_silverCoinSpriteCache &&
                        imgs[i].name.IndexOf("CoinIcon", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        s_goldCoinSpriteCache = imgs[i].sprite;
                        return s_goldCoinSpriteCache;
                    }
                }
            }

            return s_goldCoinSpriteCache;
        }

        public static Texture GetGoldCoinTexture()
        {
            Sprite sp = GetGoldCoinSprite();
            return sp != null ? sp.texture : null;
        }

        public static Texture GetSilverCoinTexture()
        {
            Sprite gold = GetGoldCoinSprite();
            Sprite silver = GetSilverCoinSprite(gold);
            return silver != null ? silver.texture : null;
        }

        /// <summary>
        /// Đổi hình ảnh icon tiền tệ: isGold = true -> Đồng Vàng, isGold = false -> Đồng Xu Bạc.
        /// </summary>
        public static void ApplyCurrencyCoinVisual(Image target, bool isGold, Sprite goldFallback = null)
        {
            if (target == null) return;

            if (s_goldCoinSpriteCache == null)
            {
                if (goldFallback != null && goldFallback != s_silverCoinSpriteCache)
                    s_goldCoinSpriteCache = goldFallback;
                else if (target.sprite != null && target.sprite != s_silverCoinSpriteCache)
                    s_goldCoinSpriteCache = target.sprite;
            }

            if (isGold)
            {
                if (s_goldCoinSpriteCache != null) target.sprite = s_goldCoinSpriteCache;
                target.color = Color.white;
            }
            else
            {
                Sprite silver = GetSilverCoinSprite(s_goldCoinSpriteCache != null ? s_goldCoinSpriteCache : goldFallback);
                if (silver != null) target.sprite = silver;
                target.color = Color.white;
            }
        }
    }
}
