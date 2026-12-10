using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Giao diện Cửa Hàng (Mua / Bán + Lọc danh mục + Xem chi tiết) đồng bộ phong cách Dark-Glass Sci-Fi của Project Shrink.
    /// Tự chạy cùng ShopManager trên cả 7 Map mà không cần dựng tay Canvas ở từng Scene.
    /// </summary>
    public class ShopUI : MonoBehaviour
    {
        private enum ShopTab { Buy, Sell }

        [Header("Hiển Thị Nút Mở Nhanh Trên HUD")]
        public bool showCornerShopButton = false;

        private ShopTab activeTab = ShopTab.Buy;
        private int selectedCategoryFilter = -1; // -1: Tất cả, 0: Hồi phục, 1: Vũ khí & Công cụ, 2: Nguyên liệu
        private int selectedBuyIndex = 0;
        private int selectedSellIndex = 0;

        private Vector2 listScrollPos = Vector2.zero;

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_subtitleStyle;
        private static GUIStyle s_coinStyle;
        private static GUIStyle s_tabBtnStyle;
        private static GUIStyle s_itemNameStyle;
        private static GUIStyle s_centerItemNameStyle;
        private static GUIStyle s_itemSubStyle;
        private static GUIStyle s_priceStyle;
        private static GUIStyle s_descStyle;
        private static GUIStyle s_actionBtnStyle;
        private static GUIStyle s_centerMutedStyle;

        private readonly List<ShopItemData> filteredBuyItems = new List<ShopItemData>();

        private void OnEnable()
        {
            ShopManager.OnShopOpened += HandleShopOpened;
        }

        private void OnDisable()
        {
            ShopManager.OnShopOpened -= HandleShopOpened;
        }

        private void HandleShopOpened()
        {
            activeTab = ShopTab.Buy;
            selectedCategoryFilter = -1;
            selectedBuyIndex = 0;
            selectedSellIndex = 0;
            listScrollPos = Vector2.zero;
        }

        private static void EnsureStyles()
        {
            if (s_titleStyle != null) return;

            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_titleStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_subtitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            s_subtitleStyle.normal.textColor = GameHudTheme.TextMuted;

            s_coinStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_coinStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_tabBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_tabBtnStyle.normal.textColor = Color.white;

            s_itemNameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_itemNameStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_centerItemNameStyle = new GUIStyle(s_itemNameStyle)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter
            };

            s_itemSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                alignment = TextAnchor.MiddleLeft
            };
            s_itemSubStyle.normal.textColor = GameHudTheme.TextMuted;

            s_priceStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };

            s_descStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            s_descStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_actionBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_actionBtnStyle.normal.textColor = Color.white;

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
            // Nếu đã tạo giao diện UGUI Canvas (ShopCanvasUI) thì nhường hoàn toàn cho Canvas hiển thị
            if (ShopCanvasUI.HasActiveCanvasUI) return;

            ShopManager mgr = ShopManager.Instance;
            if (mgr == null) return;
            if (string.Equals(SceneManager.GetActiveScene().name, "login", StringComparison.OrdinalIgnoreCase)) return;
            if (PlayerHealth.IsPoisonGameOver) return;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return;

            EnsureStyles();
            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // 1. Nút mở nhanh Shop ở góc dưới trái (chỉ hiện khi không bắt buộc mở qua NPC)
            if (!mgr.IsShopOpen)
            {
                if (showCornerShopButton && !mgr.requireNpcToOpen && mgr.enableQuickHotkey && !PlayerController.IsInputLockedByUI)
                {
                    Rect btnRect = new Rect(190f, vH - 30f, 92f, 20f);
                    GameHudTheme.DrawCard(btnRect, GameHudTheme.AccentAmber, 0.85f);
                    if (GUI.Button(btnRect, $"🛒 [{mgr.toggleShopKey}] Shop", GameHudTheme.PillBtnStyle))
                    {
                        GUI.FocusControl(null);
                        mgr.OpenShop();
                    }
                }
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            // 2. Lớp phủ mờ toàn màn hình
            GUI.color = new Color(0f, 0f, 0f, 0.68f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float winW = Mathf.Min(640f, vW - 40f);
            float winH = Mathf.Min(420f, vH - 40f);
            float winX = (vW - winW) * 0.5f;
            float winY = (vH - winH) * 0.5f;

            GameHudTheme.DrawCard(new Rect(winX, winY, winW, winH), GameHudTheme.AccentAmber, 0.96f);

            ShopCatalog catalog = mgr.ActiveCatalog != null ? mgr.ActiveCatalog : mgr.ResolveDefaultCatalog();
            string title = catalog != null && !string.IsNullOrWhiteSpace(catalog.shopTitle) ? catalog.shopTitle : "CỬA HÀNG NANO";
            string greeting = catalog != null ? catalog.greetingMessage : "";
            bool allowSell = catalog == null || catalog.allowSelling;

            // Header
            GUI.Label(new Rect(winX + 16f, winY + 10f, winW - 260f, 22f), $"🛒 {title.ToUpper()}", s_titleStyle);
            if (!string.IsNullOrEmpty(greeting))
            {
                GUI.Label(new Rect(winX + 16f, winY + 30f, winW - 260f, 18f), greeting, s_subtitleStyle);
            }

            // Khung hiển thị Xu / Đồng Vàng
            Rect coinBox = new Rect(winX + winW - 230f, winY + 11f, 146f, 26f);
            GameHudTheme.DrawCard(coinBox, GameHudTheme.AccentAmber, 0.95f);
            string balStr = mgr.IsActiveShopGold ? $"👑 {PlayerHealth.Gold:N0} VÀNG" : $"🪙 {PlayerHealth.Coins:N0} XU";
            GUI.Label(coinBox, balStr, s_coinStyle);

            // Nút Đóng
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = GameHudTheme.AccentCrimson;
            if (GUI.Button(new Rect(winX + winW - 76f, winY + 11f, 64f, 26f), "✕ Đóng", s_tabBtnStyle))
            {
                GUI.FocusControl(null);
                mgr.CloseShop();
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }
            GUI.backgroundColor = prevBg;

            // Thanh Tab Mua / Bán
            float tabY = winY + 54f;
            GUI.backgroundColor = activeTab == ShopTab.Buy ? GameHudTheme.AccentEmerald : new Color(0.22f, 0.27f, 0.34f, 1f);
            if (GUI.Button(new Rect(winX + 16f, tabY, 120f, 24f), "🛒 MUA HÀNG", s_tabBtnStyle))
            {
                GUI.FocusControl(null);
                activeTab = ShopTab.Buy;
                listScrollPos = Vector2.zero;
                GameAudioManager.PlayClick();
            }

            if (allowSell)
            {
                GUI.backgroundColor = activeTab == ShopTab.Sell ? GameHudTheme.AccentCyan : new Color(0.22f, 0.27f, 0.34f, 1f);
                if (GUI.Button(new Rect(winX + 142f, tabY, 120f, 24f), "💰 BÁN ĐỒ", s_tabBtnStyle))
                {
                    GUI.FocusControl(null);
                    activeTab = ShopTab.Sell;
                    listScrollPos = Vector2.zero;
                    GameAudioManager.PlayClick();
                }
            }
            else if (activeTab == ShopTab.Sell)
            {
                activeTab = ShopTab.Buy;
            }
            GUI.backgroundColor = prevBg;

            // Khu vực nội dung chính (Trái: danh sách, Phải: chi tiết)
            float contentY = tabY + 32f;
            float contentH = winH - (contentY - winY) - 14f;
            float leftW = winW * 0.56f;
            float rightX = winX + leftW + 24f;
            float rightW = winW - leftW - 38f;

            if (activeTab == ShopTab.Buy)
            {
                DrawBuyTab(mgr, catalog, winX + 16f, contentY, leftW, contentH, rightX, rightW);
            }
            else
            {
                DrawSellTab(mgr, winX + 16f, contentY, leftW, contentH, rightX, rightW);
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawBuyTab(ShopManager mgr, ShopCatalog catalog, float leftX, float y, float leftW, float h, float rightX, float rightW)
        {
            // Bộ lọc danh mục
            Color prevBg = GUI.backgroundColor;
            string[] filters = { "Tất Cả", "Hồi Phục", "Vũ Khí/C.Cụ", "Nguyên Liệu" };
            float fw = (leftW - 12f) / filters.Length;
            for (int i = 0; i < filters.Length; i++)
            {
                int filterVal = i - 1;
                GUI.backgroundColor = selectedCategoryFilter == filterVal
                    ? GameHudTheme.AccentAmber
                    : new Color(0.18f, 0.23f, 0.30f, 1f);
                if (GUI.Button(new Rect(leftX + i * (fw + 4f), y, fw, 20f), filters[i], GameHudTheme.PillBtnStyle))
                {
                    GUI.FocusControl(null);
                    selectedCategoryFilter = filterVal;
                    selectedBuyIndex = 0;
                    listScrollPos = Vector2.zero;
                    GameAudioManager.PlayClick();
                }
            }
            GUI.backgroundColor = prevBg;

            // Lọc danh sách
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

            float listY = y + 26f;
            float listH = h - 26f;
            GameHudTheme.DrawCard(new Rect(leftX, listY, leftW, listH), new Color(0.28f, 0.36f, 0.46f, 0.8f), 0.72f);

            if (filteredBuyItems.Count == 0)
            {
                GUI.Label(new Rect(leftX + 12f, listY + 12f, leftW - 24f, listH - 24f), "Chưa có vật phẩm nào trong danh mục này.", s_centerMutedStyle);
                DrawEmptyDetail(rightX, y, rightW, h, "Chọn 1 món hàng để xem chi tiết.");
                return;
            }

            if (selectedBuyIndex < 0 || selectedBuyIndex >= filteredBuyItems.Count) selectedBuyIndex = 0;

            float rowH = 44f;
            float viewH = Mathf.Max(listH - 8f, filteredBuyItems.Count * (rowH + 4f) + 6f);
            listScrollPos = GUI.BeginScrollView(
                new Rect(leftX + 4f, listY + 4f, leftW - 8f, listH - 8f),
                listScrollPos,
                new Rect(0f, 0f, leftW - 26f, viewH)
            );

            for (int i = 0; i < filteredBuyItems.Count; i++)
            {
                ShopItemData item = filteredBuyItems[i];
                Rect rowRect = new Rect(2f, 2f + i * (rowH + 4f), leftW - 30f, rowH);
                bool isSelected = (i == selectedBuyIndex);
                int remaining = mgr.GetRemainingStock(item);
                bool outOfStock = (remaining == 0);
                int balance = mgr.GetActiveCurrencyBalance();
                string unit = mgr.GetActiveCurrencyUnit();
                bool canAfford = balance >= item.buyPrice && !outOfStock;

                GUI.color = isSelected ? new Color(1f, 0.82f, 0.28f, 0.25f) : new Color(0.11f, 0.16f, 0.22f, 0.90f);
                GUI.DrawTexture(rowRect, Texture2D.whiteTexture);
                GUI.color = Color.white;

                if (GUI.Button(rowRect, GUIContent.none, GUIStyle.none))
                {
                    selectedBuyIndex = i;
                    GameAudioManager.PlayClick();
                }

                // Icon (hỗ trợ cả Sprite đơn lẫn Sprite Sheet cắt Multiple)
                DrawShopItemIcon(new Rect(rowRect.x + 6f, rowRect.y + 5f, 34f, 34f), item);

                // Tên & trạng thái tồn kho
                string qtySuffix = item.bundleQuantity > 1 ? $" x{item.bundleQuantity}" : "";
                GUI.Label(new Rect(rowRect.x + 46f, rowRect.y + 4f, rowRect.width - 122f, 18f), item.GetResolvedName() + qtySuffix, s_itemNameStyle);

                string stockStr = remaining < 0 ? item.GetCategoryLabel() : (outOfStock ? "HẾT HÀNG" : $"Còn {remaining} lượt mua");
                GUI.Label(new Rect(rowRect.x + 46f, rowRect.y + 22f, rowRect.width - 122f, 16f), stockStr, s_itemSubStyle);

                // Giá Xu / Đồng Vàng
                s_priceStyle.normal.textColor = outOfStock
                    ? GameHudTheme.TextMuted
                    : (canAfford ? GameHudTheme.AccentEmerald : GameHudTheme.AccentCrimson);
                GUI.Label(new Rect(rowRect.x + rowRect.width - 78f, rowRect.y + 11f, 70f, 22f), $"{item.buyPrice} {unit}", s_priceStyle);
            }

            GUI.EndScrollView();

            // Panel chi tiết bên phải
            ShopItemData sel = filteredBuyItems[selectedBuyIndex];
            DrawBuyDetailPanel(mgr, sel, rightX, y, rightW, h);
        }

        private void DrawBuyDetailPanel(ShopManager mgr, ShopItemData item, float x, float y, float w, float h)
        {
            GameHudTheme.DrawCard(new Rect(x, y, w, h), GameHudTheme.AccentCyan, 0.85f);

            Rect iconBox = new Rect(x + (w - 68f) * 0.5f, y + 14f, 68f, 68f);
            GUI.color = new Color(0.12f, 0.18f, 0.25f, 0.95f);
            GUI.DrawTexture(iconBox, Texture2D.whiteTexture);
            GUI.color = Color.white;
            DrawShopItemIcon(new Rect(iconBox.x + 6f, iconBox.y + 6f, 56f, 56f), item);

            string qtySuffix = item.bundleQuantity > 1 ? $" (x{item.bundleQuantity})" : "";
            GUI.Label(new Rect(x + 10f, y + 88f, w - 20f, 20f), item.GetResolvedName() + qtySuffix, s_centerItemNameStyle);

            int owned = InventoryManager.Instance != null ? InventoryManager.Instance.GetItemCount(item.itemId) : 0;
            int remaining = mgr.GetRemainingStock(item);
            string stockInfo = remaining < 0 ? "Kho: Không giới hạn" : $"Kho còn: {remaining}";
            GUI.Label(new Rect(x + 10f, y + 108f, w - 20f, 16f), $"{item.GetCategoryLabel()}  •  Đang có: {owned}  •  {stockInfo}", s_centerMutedStyle);

            GUI.Label(new Rect(x + 12f, y + 132f, w - 24f, h - 196f), item.GetResolvedDescription(), s_descStyle);

            bool outOfStock = (remaining == 0);
            int balance = mgr.GetActiveCurrencyBalance();
            string unit = mgr.GetActiveCurrencyUnit();
            bool canAfford = balance >= item.buyPrice && !outOfStock;

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = canAfford ? GameHudTheme.AccentEmerald : new Color(0.32f, 0.35f, 0.40f, 1f);
            string btnLabel = outOfStock ? "HẾT HÀNG" : $"🛒 MUA NGAY ({item.buyPrice} {unit})";
            if (GUI.Button(new Rect(x + 14f, y + h - 46f, w - 28f, 34f), btnLabel, s_actionBtnStyle))
            {
                GUI.FocusControl(null);
                mgr.TryBuyItem(item);
            }
            GUI.backgroundColor = prevBg;
        }

        private void DrawSellTab(ShopManager mgr, float leftX, float y, float leftW, float h, float rightX, float rightW)
        {
            GameHudTheme.DrawCard(new Rect(leftX, y, leftW, h), new Color(0.24f, 0.72f, 0.88f, 0.8f), 0.72f);

            InventoryManager inv = InventoryManager.Instance;
            if (inv == null || inv.items == null || inv.items.Count == 0)
            {
                GUI.Label(new Rect(leftX + 12f, y + 12f, leftW - 24f, h - 24f), "Túi đồ đang trống.\nNhặt vật phẩm hoặc đánh quái để có đồ bán lấy Xu!", s_centerMutedStyle);
                DrawEmptyDetail(rightX, y, rightW, h, "Không có vật phẩm để bán.");
                return;
            }

            if (selectedSellIndex < 0 || selectedSellIndex >= inv.items.Count) selectedSellIndex = 0;

            float rowH = 44f;
            float viewH = Mathf.Max(h - 8f, inv.items.Count * (rowH + 4f) + 6f);
            listScrollPos = GUI.BeginScrollView(
                new Rect(leftX + 4f, y + 4f, leftW - 8f, h - 8f),
                listScrollPos,
                new Rect(0f, 0f, leftW - 26f, viewH)
            );

            for (int i = 0; i < inv.items.Count; i++)
            {
                InventoryManager.SlotItem slot = inv.items[i];
                if (slot == null) continue;

                Rect rowRect = new Rect(2f, 2f + i * (rowH + 4f), leftW - 30f, rowH);
                bool isSelected = (i == selectedSellIndex);
                bool sellable = mgr.CanSellItem(slot);
                int sellPrice = mgr.GetSellPriceForItem(slot.itemId, slot.type);

                GUI.color = isSelected ? new Color(0.24f, 0.86f, 0.98f, 0.25f) : new Color(0.11f, 0.16f, 0.22f, 0.90f);
                GUI.DrawTexture(rowRect, Texture2D.whiteTexture);
                GUI.color = Color.white;

                if (GUI.Button(rowRect, GUIContent.none, GUIStyle.none))
                {
                    selectedSellIndex = i;
                    GameAudioManager.PlayClick();
                }

                Texture2D tex = InventoryManager.GetItemIconTexture(slot.itemId);
                if (tex != null)
                {
                    GUI.DrawTexture(new Rect(rowRect.x + 6f, rowRect.y + 5f, 34f, 34f), tex, ScaleMode.ScaleToFit);
                }

                GUI.Label(new Rect(rowRect.x + 46f, rowRect.y + 4f, rowRect.width - 122f, 18f), $"{slot.itemName} (x{slot.quantity})", s_itemNameStyle);
                GUI.Label(new Rect(rowRect.x + 46f, rowRect.y + 22f, rowRect.width - 122f, 16f), slot.type, s_itemSubStyle);

                s_priceStyle.normal.textColor = sellable ? GameHudTheme.AccentAmber : GameHudTheme.TextMuted;
                GUI.Label(new Rect(rowRect.x + rowRect.width - 82f, rowRect.y + 11f, 74f, 22f), sellable ? $"+{sellPrice} Xu" : "Khóa", s_priceStyle);
            }

            GUI.EndScrollView();

            InventoryManager.SlotItem sel = inv.items[selectedSellIndex];
            DrawSellDetailPanel(mgr, sel, selectedSellIndex, rightX, y, rightW, h);
        }

        private void DrawSellDetailPanel(ShopManager mgr, InventoryManager.SlotItem slot, int slotIdx, float x, float y, float w, float h)
        {
            GameHudTheme.DrawCard(new Rect(x, y, w, h), GameHudTheme.AccentAmber, 0.85f);

            Texture2D tex = InventoryManager.GetItemIconTexture(slot.itemId);
            Rect iconBox = new Rect(x + (w - 68f) * 0.5f, y + 14f, 68f, 68f);
            GUI.color = new Color(0.12f, 0.18f, 0.25f, 0.95f);
            GUI.DrawTexture(iconBox, Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (tex != null)
            {
                GUI.DrawTexture(new Rect(iconBox.x + 6f, iconBox.y + 6f, 56f, 56f), tex, ScaleMode.ScaleToFit);
            }

            GUI.Label(new Rect(x + 10f, y + 88f, w - 20f, 20f), $"{slot.itemName} (x{slot.quantity})", s_centerItemNameStyle);
            GUI.Label(new Rect(x + 10f, y + 108f, w - 20f, 16f), $"Loại: {slot.type}", s_centerMutedStyle);
            GUI.Label(new Rect(x + 12f, y + 132f, w - 24f, h - 196f), slot.description, s_descStyle);

            bool sellable = mgr.CanSellItem(slot);
            int price = mgr.GetSellPriceForItem(slot.itemId, slot.type);

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = sellable ? GameHudTheme.AccentAmber : new Color(0.32f, 0.35f, 0.40f, 1f);
            string btnText = sellable ? $"💰 BÁN 1 CÁI (+{price} XU)" : "🔒 KHÔNG THỂ BÁN";
            if (GUI.Button(new Rect(x + 14f, y + h - 46f, w - 28f, 34f), btnText, s_actionBtnStyle))
            {
                GUI.FocusControl(null);
                mgr.TrySellInventorySlot(slotIdx);
            }
            GUI.backgroundColor = prevBg;
        }

        private void DrawEmptyDetail(float x, float y, float w, float h, string msg)
        {
            GameHudTheme.DrawCard(new Rect(x, y, w, h), GameHudTheme.AccentCyan, 0.72f);
            GUI.Label(new Rect(x + 14f, y + 14f, w - 28f, h - 28f), msg, s_centerMutedStyle);
        }

        private static void DrawShopItemIcon(Rect targetRect, ShopItemData item)
        {
            if (item == null) return;

            if (item.icon != null && item.icon.texture != null)
            {
                Texture2D tex = item.icon.texture;
                Rect tr = item.icon.textureRect;
                if (tex.width > 0 && tex.height > 0 && tr.width > 0f && tr.height > 0f)
                {
                    Rect uv = new Rect(
                        tr.x / tex.width,
                        tr.y / tex.height,
                        tr.width / tex.width,
                        tr.height / tex.height
                    );

                    float aspect = tr.width / tr.height;
                    Rect drawRect = targetRect;
                    if (aspect > 1f)
                    {
                        float fittedH = targetRect.width / aspect;
                        drawRect = new Rect(targetRect.x, targetRect.y + (targetRect.height - fittedH) * 0.5f, targetRect.width, fittedH);
                    }
                    else if (aspect < 1f)
                    {
                        float fittedW = targetRect.height * aspect;
                        drawRect = new Rect(targetRect.x + (targetRect.width - fittedW) * 0.5f, targetRect.y, fittedW, targetRect.height);
                    }

                    GUI.DrawTextureWithTexCoords(drawRect, tex, uv, true);
                    return;
                }
            }

            Texture2D fallbackTex = item.GetResolvedIconTexture();
            if (fallbackTex != null)
            {
                GUI.DrawTexture(targetRect, fallbackTex, ScaleMode.ScaleToFit);
            }
        }
    }
}
