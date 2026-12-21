using System;
using UnityEngine;
using ProjectShrink.UI;

namespace ProjectShrink.Ending
{
    /// <summary>
    /// Bộ trình chiếu giao diện riêng biệt cho từng cái kết trong 4 Ending:
    /// - Chế độ 1 (Trình chiếu cốt truyện): Hiển thị hình ảnh minh họa riêng, màu sắc chủ đạo, 3 hồi cốt truyện kết thúc.
    /// - Chế độ 2 (Tổng kết lượt chơi): Hiển thị thumbnail Ending, trích dẫn kết, chỉ số chi tiết, vật phẩm đã dùng & nút Xem Lịch Sử.
    /// Dùng chung cho cả lúc vừa phá đảo Map 7 (EndingManager) và lúc xem lại từ Menu/Lịch sử (RunHistoryUI).
    /// </summary>
    public class EndingPresentationSession
    {
        public RunRecord Record { get; private set; }
        public EndingPresentationData Data { get; private set; }
        public int CurrentSlideIndex { get; private set; }
        public bool IsSummaryPage { get; private set; }
        public bool IsLiveEndOfMap7 { get; private set; }

        private Vector2 summaryScroll = Vector2.zero;

        private static GUIStyle s_badgeStyle;
        private static GUIStyle s_titleStyle;
        private static GUIStyle s_subStyle;
        private static GUIStyle s_chapterStyle;
        private static GUIStyle s_headlineStyle;
        private static GUIStyle s_bodyStyle;
        private static GUIStyle s_noteStyle;
        private static GUIStyle s_quoteStyle;
        private static GUIStyle s_statLabelStyle;
        private static GUIStyle s_statValStyle;
        private static GUIStyle s_cloudStyle;
        private static GUIStyle s_btnStyle;

        public void Setup(RunRecord record, bool startAtSlideshow, bool isLiveMap7)
        {
            Record = record;
            int endingNum = record != null ? record.endingNumber : 4;
            Data = EndingCatalog.GetPresentationData(endingNum);
            CurrentSlideIndex = 0;
            IsSummaryPage = !startAtSlideshow;
            IsLiveEndOfMap7 = isLiveMap7;
            summaryScroll = Vector2.zero;
        }

        private static void EnsureStyles()
        {
            if (s_titleStyle != null) return;

            s_badgeStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };

            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 18,
                wordWrap = true
            };

            s_subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true
            };

            s_chapterStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };

            s_headlineStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 14,
                wordWrap = true
            };

            s_bodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontStyle = FontStyle.Normal,
                fontSize = 12,
                wordWrap = true
            };
            s_bodyStyle.normal.textColor = new Color(0.92f, 0.96f, 1.0f, 1f);

            s_noteStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Italic,
                fontSize = 11,
                wordWrap = true
            };

            s_quoteStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Italic,
                fontSize = 11,
                wordWrap = true
            };

            s_statLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };
            s_statLabelStyle.normal.textColor = new Color(0.82f, 0.90f, 0.96f, 1f);

            s_statValStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };

            s_cloudStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Italic,
                fontSize = 10
            };

            s_btnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };
            s_btnStyle.normal.textColor = Color.white;
        }

        public void Draw(
            float vW,
            float vH,
            string cloudStatusText,
            Color cloudStatusColor,
            Action onOpenHistory,
            Action onReturnMenuOrClose,
            Action onReplayMap7)
        {
            if (Data == null || Record == null) return;
            EnsureStyles();

            // Lớp nền phủ tối dịu theo gam màu Ending
            GUI.color = new Color(Data.bgTint.r * 0.45f, Data.bgTint.g * 0.45f, Data.bgTint.b * 0.45f, 0.86f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float cardW = Mathf.Min(720f, vW - 28f);
            float cardH = Mathf.Min(488f, vH - 20f);
            float cx = (vW - cardW) * 0.5f;
            float cy = (vH - cardH) * 0.5f;

            // Viền phát quang màu chủ đạo của Ending
            GUI.color = new Color(Data.primaryAccent.r, Data.primaryAccent.g, Data.primaryAccent.b, 0.92f);
            GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, cardW + 4f, cardH + 4f), Texture2D.whiteTexture);
            GUI.color = Data.bgTint;
            GUI.DrawTexture(new Rect(cx, cy, cardW, cardH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Header Badge + Title + Subtitle
            Rect badgeRect = new Rect(cx + (cardW - 260f) * 0.5f, cy + 10f, 260f, 20f);
            GUI.color = new Color(Data.primaryAccent.r, Data.primaryAccent.g, Data.primaryAccent.b, 0.20f);
            GUI.DrawTexture(badgeRect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            s_badgeStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(badgeRect, Data.badgeText, s_badgeStyle);

            s_titleStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(cx + 16f, cy + 32f, cardW - 32f, 28f), Data.title, s_titleStyle);

            s_subStyle.normal.textColor = Data.secondaryAccent;
            GUI.Label(new Rect(cx + 20f, cy + 60f, cardW - 40f, 20f), Data.subtitle, s_subStyle);

            // Hai nút chuyển chế độ Trình chiếu Cốt truyện <-> Tổng Kết Chỉ Số ở góc trên phải
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = !IsSummaryPage ? Data.primaryAccent * 0.85f : new Color(0.18f, 0.24f, 0.34f, 1f);
            if (GUI.Button(new Rect(cx + 16f, cy + 10f, 138f, 24f), "🎬 Trình Chiếu Cốt Truyện", s_btnStyle))
            {
                IsSummaryPage = false;
                GameAudioManager.PlayClick();
            }

            GUI.backgroundColor = IsSummaryPage ? Data.primaryAccent * 0.85f : new Color(0.18f, 0.24f, 0.34f, 1f);
            if (GUI.Button(new Rect(cx + cardW - 154f, cy + 10f, 138f, 24f), "📊 Tổng Kết Lượt Chơi", s_btnStyle))
            {
                IsSummaryPage = true;
                GameAudioManager.PlayClick();
            }
            GUI.backgroundColor = prevBg;

            if (!IsSummaryPage)
            {
                DrawStorySlideshowContent(cx, cy, cardW, cardH, onOpenHistory, onReturnMenuOrClose);
            }
            else
            {
                DrawSummaryContent(cx, cy, cardW, cardH, cloudStatusText, cloudStatusColor, onOpenHistory, onReturnMenuOrClose, onReplayMap7);
            }
        }

        private void DrawStorySlideshowContent(
            float cx,
            float cy,
            float cardW,
            float cardH,
            Action onOpenHistory,
            Action onReturnMenuOrClose)
        {
            EndingSlidePage[] slides = Data.slides;
            int totalSlides = (slides != null && slides.Length > 0) ? slides.Length : 1;
            CurrentSlideIndex = Mathf.Clamp(CurrentSlideIndex, 0, totalSlides - 1);
            EndingSlidePage slide = slides[CurrentSlideIndex];

            // Khung tranh minh họa riêng cho Ending
            float artW = Mathf.Min(430f, cardW - 48f);
            float artH = 194f;
            float artX = cx + (cardW - artW) * 0.5f;
            float artY = cy + 86f;

            Texture2D artwork = EndingArtworkFactory.GetArtwork(Data.endingNumber);
            if (artwork != null)
            {
                GUI.DrawTexture(new Rect(artX, artY, artW, artH), artwork, ScaleMode.StretchToFill);
            }

            // Nhãn trang cảnh trên góc ảnh
            Rect pagePill = new Rect(artX + artW - 86f, artY + 8f, 78f, 20f);
            GUI.color = new Color(0.03f, 0.05f, 0.09f, 0.84f);
            GUI.DrawTexture(pagePill, Texture2D.whiteTexture);
            GUI.color = Color.white;
            s_badgeStyle.normal.textColor = Data.secondaryAccent;
            GUI.Label(pagePill, $"CẢNH {CurrentSlideIndex + 1}/{totalSlides}", s_badgeStyle);

            // Hộp nội dung cốt truyện kết thúc
            float boxX = cx + 22f;
            float boxY = artY + artH + 10f;
            float boxW = cardW - 44f;
            float boxH = cardH - (boxY - cy) - 62f;

            GameHudTheme.DrawCard(new Rect(boxX, boxY, boxW, boxH), Data.secondaryAccent, 0.92f);

            s_chapterStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(boxX + 14f, boxY + 8f, boxW - 28f, 20f), slide.chapterTag, s_chapterStyle);

            s_headlineStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(boxX + 14f, boxY + 28f, boxW - 28f, 24f), slide.headline, s_headlineStyle);

            GUI.Label(new Rect(boxX + 14f, boxY + 54f, boxW - 28f, Mathf.Max(46f, boxH - 86f)), slide.bodyText, s_bodyStyle);

            s_noteStyle.normal.textColor = Data.secondaryAccent;
            GUI.Label(new Rect(boxX + 14f, boxY + boxH - 26f, boxW - 28f, 20f), $"✦ {slide.sceneNote}", s_noteStyle);

            // Thanh nút điều hướng đáy
            float btnY = cy + cardH - 48f;
            Color prevBg = GUI.backgroundColor;

            GUI.backgroundColor = CurrentSlideIndex > 0 ? new Color(0.24f, 0.40f, 0.56f, 1f) : new Color(0.16f, 0.19f, 0.24f, 0.65f);
            GUI.enabled = CurrentSlideIndex > 0;
            if (GUI.Button(new Rect(cx + 22f, btnY, 118f, 34f), "◀ Cảnh Trước", s_btnStyle))
            {
                CurrentSlideIndex--;
                GameAudioManager.PlayClick();
            }
            GUI.enabled = true;

            GUI.backgroundColor = new Color(0.32f, 0.44f, 0.72f, 1f);
            if (GUI.Button(new Rect(cx + 150f, btnY, 176f, 34f), "📜 Lịch Sử Các Màn Đã Đánh", s_btnStyle))
            {
                GameAudioManager.PlayUiOpen();
                onOpenHistory?.Invoke();
            }

            if (CurrentSlideIndex < totalSlides - 1)
            {
                GUI.backgroundColor = new Color(0.16f, 0.66f, 0.86f, 1f);
                if (GUI.Button(new Rect(cx + cardW - 280f, btnY, 134f, 34f), "Cảnh Tiếp ▶", s_btnStyle))
                {
                    CurrentSlideIndex++;
                    GameAudioManager.PlayClick();
                }
            }
            else
            {
                GUI.backgroundColor = new Color(0.16f, 0.78f, 0.48f, 1f);
                if (GUI.Button(new Rect(cx + cardW - 280f, btnY, 134f, 34f), "📊 Xem Tổng Kết", s_btnStyle))
                {
                    IsSummaryPage = true;
                    GameAudioManager.PlayClick();
                }
            }

            GUI.backgroundColor = new Color(0.26f, 0.34f, 0.44f, 1f);
            string exitText = IsLiveEndOfMap7 ? "⏭ Bỏ Qua Sang Tổng Kết" : "✖ Đóng";
            if (GUI.Button(new Rect(cx + cardW - 138f, btnY, 116f, 34f), exitText, s_btnStyle))
            {
                if (IsLiveEndOfMap7) IsSummaryPage = true;
                else onReturnMenuOrClose?.Invoke();
                GameAudioManager.PlayClick();
            }

            GUI.backgroundColor = prevBg;
        }

        private void DrawSummaryContent(
            float cx,
            float cy,
            float cardW,
            float cardH,
            string cloudStatusText,
            Color cloudStatusColor,
            Action onOpenHistory,
            Action onReturnMenuOrClose,
            Action onReplayMap7)
        {
            // Khối trên: Artwork thumbnail bên trái + Trích dẫn Epilogue bên phải
            float topY = cy + 84f;
            float thumbW = 198f;
            float thumbH = 92f;
            float thumbX = cx + 20f;

            Texture2D artwork = EndingArtworkFactory.GetArtwork(Data.endingNumber);
            if (artwork != null)
            {
                GUI.DrawTexture(new Rect(thumbX, topY, thumbW, thumbH), artwork, ScaleMode.StretchToFill);
            }

            float quoteBoxX = thumbX + thumbW + 12f;
            float quoteBoxW = cardW - 40f - thumbW - 12f;
            GameHudTheme.DrawCard(new Rect(quoteBoxX, topY, quoteBoxW, thumbH), Data.primaryAccent, 0.88f);

            s_quoteStyle.normal.textColor = new Color(0.96f, 0.94f, 0.82f, 1f);
            GUI.Label(new Rect(quoteBoxX + 12f, topY + 6f, quoteBoxW - 24f, 52f), Data.epilogueQuote, s_quoteStyle);

            s_statLabelStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(quoteBoxX + 12f, topY + 62f, quoteBoxW * 0.52f, 22f), $"🏅 Xếp Hạng: {Record.rankGrade}", s_statLabelStyle);
            s_statValStyle.normal.textColor = Data.secondaryAccent;
            GUI.Label(new Rect(quoteBoxX + 12f, topY + 62f, quoteBoxW - 24f, 22f), $"⏱ Tổng thời gian: {RunHistoryManager.FormatDuration(Record.totalDurationSeconds)}", s_statValStyle);

            // Khối giữa: Scrollable bảng Tổng Kết Chỉ Số + Thời Gian Từng Map + Vật Phẩm Đã Dùng
            float tableY = topY + thumbH + 10f;
            float tableH = cardH - (tableY - cy) - (IsLiveEndOfMap7 ? 74f : 56f);
            Rect tableOuter = new Rect(cx + 20f, tableY, cardW - 40f, tableH);
            GameHudTheme.DrawCard(tableOuter, Data.secondaryAccent, 0.90f);

            float innerW = tableOuter.width - 28f;
            int mapRows = (Record.mapStats != null && Record.mapStats.Count > 0) ? Record.mapStats.Count : 7;
            int itemRows = Record.usedItems != null ? Mathf.Max(1, Mathf.CeilToInt(Record.usedItems.Count / 2f)) : 1;
            float contentHeight = 165f + mapRows * 20f + itemRows * 20f + 56f;

            summaryScroll = GUI.BeginScrollView(
                new Rect(tableOuter.x + 6f, tableOuter.y + 6f, tableOuter.width - 12f, tableOuter.height - 12f),
                summaryScroll,
                new Rect(0f, 0f, innerW - 14f, contentHeight)
            );

            float ry = 4f;
            float rw = innerW - 18f;

            s_chapterStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(4f, ry, rw, 20f), "I. TỔNG KẾT CHỈ SỐ LƯỢT CHƠI", s_chapterStyle);
            ry += 22f;

            DrawStatRow(4f, ry, rw, "💾 USB Dữ Liệu Nghiên Cứu:", Record.hasResearchUsb ? "Đã thu thập (1/1)" : "Chưa thu thập (0/1)", Data.secondaryAccent); ry += 20f;
            DrawStatRow(4f, ry, rw, "🧪 Thuốc Giải Độc Hóa Lớn:", Record.usedGiantAntidote ? "Đã sử dụng (Hóa Lớn)" : "Chưa sử dụng", Data.secondaryAccent); ry += 20f;
            DrawStatRow(4f, ry, rw, "☣️ Mức Độc / Mạng còn / Số lần chết:", $"{Mathf.RoundToInt(Record.finalPoisonPercent)}% Độc • {Record.remainingLives}/3 Mạng • {Record.deathCount} lần chết", Data.primaryAccent); ry += 20f;
            DrawStatRow(4f, ry, rw, "⏱️ Thời gian Phòng Lõi (Map 7):", RunHistoryManager.FormatDuration(Record.map7DurationSeconds), Color.white); ry += 20f;
            DrawStatRow(4f, ry, rw, "⚔️ Thủ Lĩnh & Quái đã hạ (Map 7):", $"{Record.enemiesDefeated} mục tiêu", Color.white); ry += 20f;
            DrawStatRow(4f, ry, rw, "❤️ Lượng máu còn lại cuối lượt:", $"{Mathf.CeilToInt(Record.remainingHp)} / {Mathf.CeilToInt(Record.maxHp)} HP", new Color(0.45f, 1f, 0.68f)); ry += 26f;

            s_chapterStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(4f, ry, rw, 20f), "II. THỜI GIAN HOÀN THÀNH TỪNG MAP (1 → 7)", s_chapterStyle);
            ry += 22f;

            if (Record.mapStats != null)
            {
                for (int i = 0; i < Record.mapStats.Count; i++)
                {
                    MapRunStat m = Record.mapStats[i];
                    string statusTag = m.completed ? "✔ Hoàn thành" : (m.visited ? "● Đã đi qua" : "— Chưa vào");
                    Color c = m.completed ? new Color(0.42f, 0.96f, 0.64f) : (m.visited ? new Color(1f, 0.88f, 0.45f) : new Color(0.58f, 0.65f, 0.74f));
                    string rightVal = $"{statusTag}  •  {RunHistoryManager.FormatDuration(m.timeSpentSeconds)}" + (m.deathsInMap > 0 ? $"  •  💀 {m.deathsInMap}" : "");
                    DrawStatRow(8f, ry, rw - 8f, m.mapDisplayName, rightVal, c);
                    ry += 20f;
                }
            }

            ry += 8f;
            s_chapterStyle.normal.textColor = Data.primaryAccent;
            GUI.Label(new Rect(4f, ry, rw, 20f), "III. DANH SÁCH VẬT PHẨM ĐÃ SỬ DỤNG", s_chapterStyle);
            ry += 22f;

            if (Record.usedItems == null || Record.usedItems.Count == 0)
            {
                s_noteStyle.normal.textColor = new Color(0.70f, 0.78f, 0.86f);
                GUI.Label(new Rect(8f, ry, rw, 20f), "Chưa ghi nhận vật phẩm tiêu thụ/trang bị nào trong lượt này.", s_noteStyle);
            }
            else
            {
                float colW = (rw - 16f) * 0.5f;
                for (int i = 0; i < Record.usedItems.Count; i++)
                {
                    UsedItemStat item = Record.usedItems[i];
                    int col = i % 2;
                    int row = i / 2;
                    float ix = 8f + col * (colW + 8f);
                    float iy = ry + row * 20f;
                    DrawStatRow(ix, iy, colW, $"• {item.itemName}", $"x{item.useCount} lần", new Color(0.68f, 0.94f, 1f));
                }
            }

            GUI.EndScrollView();

            if (IsLiveEndOfMap7 && !string.IsNullOrEmpty(cloudStatusText))
            {
                s_cloudStyle.normal.textColor = cloudStatusColor;
                GUI.Label(new Rect(cx + 20f, tableOuter.yMax + 4f, cardW - 40f, 18f), cloudStatusText, s_cloudStyle);
            }

            // Hàng nút đáy
            float btnY = cy + cardH - 46f;
            Color prevBg = GUI.backgroundColor;

            if (IsLiveEndOfMap7)
            {
                float bw = (cardW - 64f) / 4f;
                GUI.backgroundColor = new Color(0.28f, 0.44f, 0.76f, 1f);
                if (GUI.Button(new Rect(cx + 20f, btnY, bw, 34f), "🎬 Xem Lại Ending", s_btnStyle))
                {
                    IsSummaryPage = false;
                    CurrentSlideIndex = 0;
                    GameAudioManager.PlayClick();
                }

                GUI.backgroundColor = new Color(0.56f, 0.36f, 0.84f, 1f);
                if (GUI.Button(new Rect(cx + 28f + bw, btnY, bw, 34f), "📜 Lịch Sử Màn Đánh", s_btnStyle))
                {
                    GameAudioManager.PlayUiOpen();
                    onOpenHistory?.Invoke();
                }

                GUI.backgroundColor = new Color(0.16f, 0.76f, 0.46f, 1f);
                if (GUI.Button(new Rect(cx + 36f + bw * 2f, btnY, bw, 34f), "🏠 Về Menu Chính", s_btnStyle))
                {
                    GameAudioManager.PlayClick();
                    onReturnMenuOrClose?.Invoke();
                }

                GUI.backgroundColor = new Color(0.20f, 0.56f, 0.86f, 1f);
                if (GUI.Button(new Rect(cx + 44f + bw * 3f, btnY, bw, 34f), "🔄 Chơi Lại Map 7", s_btnStyle))
                {
                    GameAudioManager.PlayClick();
                    onReplayMap7?.Invoke();
                }
            }
            else
            {
                float bw = (cardW - 56f) / 3f;
                GUI.backgroundColor = new Color(0.28f, 0.44f, 0.76f, 1f);
                if (GUI.Button(new Rect(cx + 20f, btnY, bw, 34f), "🎬 Xem Lại Cốt Truyện", s_btnStyle))
                {
                    IsSummaryPage = false;
                    CurrentSlideIndex = 0;
                    GameAudioManager.PlayClick();
                }

                GUI.backgroundColor = new Color(0.56f, 0.36f, 0.84f, 1f);
                if (GUI.Button(new Rect(cx + 28f + bw, btnY, bw, 34f), "📜 Về Danh Sách Lịch Sử", s_btnStyle))
                {
                    GameAudioManager.PlayClick();
                    onReturnMenuOrClose?.Invoke();
                }

                GUI.backgroundColor = new Color(0.76f, 0.26f, 0.34f, 1f);
                if (GUI.Button(new Rect(cx + 36f + bw * 2f, btnY, bw, 34f), "✖ Đóng", s_btnStyle))
                {
                    GameAudioManager.PlayUiClose();
                    onReturnMenuOrClose?.Invoke();
                }
            }

            GUI.backgroundColor = prevBg;
        }

        private static void DrawStatRow(float x, float y, float w, string label, string val, Color valueColor)
        {
            s_statLabelStyle.normal.textColor = new Color(0.84f, 0.90f, 0.96f, 1f);
            GUI.Label(new Rect(x, y, w * 0.56f, 19f), label, s_statLabelStyle);
            s_statValStyle.normal.textColor = valueColor;
            GUI.Label(new Rect(x + w * 0.42f, y, w * 0.58f, 19f), val, s_statValStyle);
        }
    }
}
