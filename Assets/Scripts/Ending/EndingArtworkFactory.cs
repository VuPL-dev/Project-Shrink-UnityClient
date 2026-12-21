using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Ending
{
    /// <summary>
    /// Tạo hình ảnh minh họa (Texture2D procedural độ phân giải 480x220) riêng biệt cho từng trong 4 Ending & Game Over.
    /// Lưu cache để tái sử dụng 0 GC Allocation trên màn hình Ending và Lịch Sử.
    /// </summary>
    public static class EndingArtworkFactory
    {
        private static readonly Dictionary<int, Texture2D> s_cache = new Dictionary<int, Texture2D>();

        public static Texture2D GetArtwork(int endingNumber)
        {
            if (s_cache.TryGetValue(endingNumber, out Texture2D existing) && existing != null)
            {
                return existing;
            }

            Texture2D tex = BuildArtworkTexture(endingNumber);
            s_cache[endingNumber] = tex;
            return tex;
        }

        private static Texture2D BuildArtworkTexture(int endingNumber)
        {
            const int w = 480;
            const int h = 220;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color[] pixels = new Color[w * h];

            Color skyTop;
            Color skyBot;
            Color floorCol;
            Color beamCol;
            Color heroCol;
            Color glowCol;

            switch (endingNumber)
            {
                case 1: // True Ending: Vàng Kim & Ngọc Lam rạng rỡ
                    skyTop = new Color(0.04f, 0.14f, 0.24f, 1f);
                    skyBot = new Color(0.10f, 0.34f, 0.42f, 1f);
                    floorCol = new Color(0.08f, 0.16f, 0.22f, 1f);
                    beamCol = new Color(0.32f, 0.96f, 1.00f, 1f);
                    heroCol = new Color(1.00f, 0.92f, 0.56f, 1f);
                    glowCol = new Color(1.00f, 0.84f, 0.26f, 1f);
                    break;
                case 2: // Antidote Survival: Xanh Ngọc & Bạc dịu
                    skyTop = new Color(0.03f, 0.12f, 0.15f, 1f);
                    skyBot = new Color(0.08f, 0.26f, 0.26f, 1f);
                    floorCol = new Color(0.07f, 0.13f, 0.15f, 1f);
                    beamCol = new Color(0.24f, 0.88f, 0.62f, 1f);
                    heroCol = new Color(0.74f, 0.98f, 0.88f, 1f);
                    glowCol = new Color(0.32f, 0.92f, 0.68f, 1f);
                    break;
                case 3: // Data Sacrifice: Tím Bi Tráng & Hổ Phách
                    skyTop = new Color(0.08f, 0.04f, 0.16f, 1f);
                    skyBot = new Color(0.24f, 0.10f, 0.34f, 1f);
                    floorCol = new Color(0.10f, 0.06f, 0.16f, 1f);
                    beamCol = new Color(0.76f, 0.38f, 0.98f, 1f);
                    heroCol = new Color(0.95f, 0.78f, 1.00f, 1f);
                    glowCol = new Color(1.00f, 0.74f, 0.26f, 1f);
                    break;
                case 4: // Incomplete Escape: Đỏ Cam & Xám Thép
                    skyTop = new Color(0.12f, 0.05f, 0.06f, 1f);
                    skyBot = new Color(0.30f, 0.12f, 0.10f, 1f);
                    floorCol = new Color(0.10f, 0.09f, 0.11f, 1f);
                    beamCol = new Color(0.96f, 0.40f, 0.26f, 1f);
                    heroCol = new Color(0.84f, 0.86f, 0.90f, 1f);
                    glowCol = new Color(0.98f, 0.52f, 0.24f, 1f);
                    break;
                default: // Game Over: Độc Tố Đỏ Tím
                    skyTop = new Color(0.08f, 0.02f, 0.08f, 1f);
                    skyBot = new Color(0.26f, 0.05f, 0.16f, 1f);
                    floorCol = new Color(0.09f, 0.03f, 0.08f, 1f);
                    beamCol = new Color(0.92f, 0.18f, 0.42f, 1f);
                    heroCol = new Color(0.65f, 0.45f, 0.58f, 1f);
                    glowCol = new Color(0.92f, 0.22f, 0.48f, 1f);
                    break;
            }

            // 1. Nền gradient + sàn phòng thí nghiệm + lưới sci-fi
            int horizonY = 58;
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)h;
                for (int x = 0; x < w; x++)
                {
                    Color c;
                    if (y < horizonY)
                    {
                        float fy = y / (float)horizonY;
                        c = Color.Lerp(floorCol * 0.65f, floorCol * 1.15f, fy);
                        // Đường lưới phối cảnh
                        float cxOffset = (x - w * 0.5f) / Mathf.Max(0.22f, 1f - fy * 0.65f);
                        if (Mathf.Abs(cxOffset % 44f) < 1.2f || (y % 12 == 0))
                        {
                            c = Color.Lerp(c, beamCol, 0.16f);
                        }
                    }
                    else
                    {
                        float sy = (y - horizonY) / (float)(h - horizonY);
                        c = Color.Lerp(skyBot, skyTop, sy);
                        // Dải sao / hạt lượng tử nhẹ
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        if (hash == 7)
                        {
                            c = Color.Lerp(c, Color.white, 0.42f);
                        }
                    }
                    pixels[y * w + x] = c;
                }
            }

            // 2. Đường chân trời phát sáng
            DrawRectAdditive(pixels, w, h, 0, horizonY - 1, w, 3, beamCol, 0.55f);

            // 3. Đặc trưng từng Ending
            if (endingNumber == 1)
            {
                // Cột sáng Phóng Đại lớn ở giữa + Hào quang vàng kim
                DrawVerticalBeam(pixels, w, h, 240, 52, 220, 68f, beamCol, 0.72f);
                DrawRadialGlow(pixels, w, h, 240f, 132f, 115f, glowCol, 0.46f);
                // Bệ Máy Phục Hồi
                DrawPlatform(pixels, w, h, 240, horizonY, 132, 14, new Color(0.18f, 0.34f, 0.46f, 1f), glowCol);
                // Nhân vật hóa lớn trọn vẹn ở trung tâm
                DrawHeroSilhouette(pixels, w, h, 240f, horizonY + 12f, 1.00f, heroCol, glowCol);
                // Biểu tượng Bình Thuốc Giải Độc (bên trái) & USB Sáng (bên phải)
                DrawAntidoteFlask(pixels, w, h, 108f, 128f, new Color(0.24f, 0.96f, 0.62f, 1f), true);
                DrawUsbDrive(pixels, w, h, 372f, 128f, new Color(0.32f, 0.94f, 1.00f, 1f), true);
            }
            else if (endingNumber == 2)
            {
                // Cột sáng Xanh Ngọc + Nhân vật hóa lớn
                DrawVerticalBeam(pixels, w, h, 210, 52, 220, 54f, beamCol, 0.55f);
                DrawRadialGlow(pixels, w, h, 210f, 125f, 95f, glowCol, 0.36f);
                DrawPlatform(pixels, w, h, 210, horizonY, 116, 13, new Color(0.14f, 0.28f, 0.28f, 1f), glowCol);
                DrawHeroSilhouette(pixels, w, h, 210f, horizonY + 12f, 0.96f, heroCol, glowCol);
                // Bình Thuốc sáng rực bên trái
                DrawAntidoteFlask(pixels, w, h, 96f, 124f, new Color(0.22f, 0.96f, 0.66f, 1f), true);
                // Terminal mờ tối bên phải (USB thiếu / quá ngưỡng)
                DrawTerminalBox(pixels, w, h, 368f, 118f, new Color(0.38f, 0.46f, 0.52f, 1f), false);
            }
            else if (endingNumber == 3)
            {
                // Tia dịch chuyển tím + Nhân vật thu nhỏ ôm USB rực sáng
                DrawVerticalBeam(pixels, w, h, 240, 52, 220, 44f, beamCol, 0.62f);
                DrawRadialGlow(pixels, w, h, 240f, 118f, 98f, glowCol, 0.38f);
                DrawPlatform(pixels, w, h, 240, horizonY, 110, 12, new Color(0.24f, 0.14f, 0.34f, 1f), beamCol);
                // Nhân vật nhỏ hơn (0.58x) vẫn còn di chứng thu nhỏ
                DrawHeroSilhouette(pixels, w, h, 218f, horizonY + 11f, 0.58f, heroCol, beamCol);
                // USB Dữ Liệu Tối Mật phát sáng rực rỡ
                DrawUsbDrive(pixels, w, h, 276f, 108f, glowCol, true);
                // Vòng cảnh báo độc tố xung quanh
                DrawRing(pixels, w, h, 240f, 120f, 76f, 3.2f, new Color(0.86f, 0.24f, 0.88f, 0.55f));
            }
            else if (endingNumber == 4)
            {
                // Cảnh cửa thoát hiểm báo động đỏ & khói
                DrawDoorway(pixels, w, h, 240f, horizonY + 46f, 108f, 112f, beamCol);
                DrawRadialGlow(pixels, w, h, 240f, 114f, 105f, beamCol, 0.34f);
                DrawHeroSilhouette(pixels, w, h, 240f, horizonY + 8f, 0.64f, heroCol, beamCol);
                // Đèn xoay báo động 2 góc trên
                DrawRadialGlow(pixels, w, h, 72f, 188f, 44f, new Color(1f, 0.26f, 0.20f, 1f), 0.50f);
                DrawRadialGlow(pixels, w, h, 408f, 188f, 44f, new Color(1f, 0.26f, 0.20f, 1f), 0.50f);
            }
            else
            {
                // Game Over: Vòng độc tố tím đỏ bao phủ
                DrawRadialGlow(pixels, w, h, 240f, 112f, 110f, beamCol, 0.45f);
                DrawRing(pixels, w, h, 240f, 114f, 52f, 4f, beamCol);
                DrawRing(pixels, w, h, 240f, 114f, 68f, 2.5f, glowCol);
                DrawHeroSilhouette(pixels, w, h, 240f, horizonY + 6f, 0.62f, heroCol, beamCol);
            }

            // 4. Viền khung mảnh
            Color borderCol = glowCol;
            borderCol.a = 0.72f;
            DrawBorder(pixels, w, h, 2, borderCol);

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static void BlendPixel(Color[] pixels, int w, int h, int x, int y, Color src, float alpha)
        {
            if (x < 0 || x >= w || y < 0 || y >= h || alpha <= 0.001f) return;
            int idx = y * w + x;
            Color dst = pixels[idx];
            float a = Mathf.Clamp01(alpha);
            pixels[idx] = new Color(
                Mathf.Clamp01(dst.r * (1f - a) + src.r * a),
                Mathf.Clamp01(dst.g * (1f - a) + src.g * a),
                Mathf.Clamp01(dst.b * (1f - a) + src.b * a),
                1f
            );
        }

        private static void AddPixel(Color[] pixels, int w, int h, int x, int y, Color src, float alpha)
        {
            if (x < 0 || x >= w || y < 0 || y >= h || alpha <= 0.001f) return;
            int idx = y * w + x;
            Color dst = pixels[idx];
            pixels[idx] = new Color(
                Mathf.Clamp01(dst.r + src.r * alpha),
                Mathf.Clamp01(dst.g + src.g * alpha),
                Mathf.Clamp01(dst.b + src.b * alpha),
                1f
            );
        }

        private static void DrawRectAdditive(Color[] pixels, int w, int h, int rx, int ry, int rw, int rh, Color c, float alpha)
        {
            for (int y = ry; y < ry + rh; y++)
            {
                for (int x = rx; x < rx + rw; x++)
                {
                    AddPixel(pixels, w, h, x, y, c, alpha);
                }
            }
        }

        private static void DrawVerticalBeam(Color[] pixels, int w, int h, int cx, int yMin, int yMax, float halfWidth, Color c, float maxAlpha)
        {
            for (int y = yMin; y < yMax; y++)
            {
                for (int x = Mathf.FloorToInt(cx - halfWidth); x <= Mathf.CeilToInt(cx + halfWidth); x++)
                {
                    float dist = Mathf.Abs(x - cx) / halfWidth;
                    if (dist >= 1f) continue;
                    float falloff = Mathf.Pow(1f - dist, 2.2f) * maxAlpha;
                    AddPixel(pixels, w, h, x, y, c, falloff);
                }
            }
        }

        private static void DrawRadialGlow(Color[] pixels, int w, int h, float cx, float cy, float radius, Color c, float maxAlpha)
        {
            int x0 = Mathf.FloorToInt(cx - radius);
            int x1 = Mathf.CeilToInt(cx + radius);
            int y0 = Mathf.FloorToInt(cy - radius);
            int y1 = Mathf.CeilToInt(cy + radius);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / radius;
                    if (d >= 1f) continue;
                    float a = Mathf.Pow(1f - d, 2f) * maxAlpha;
                    AddPixel(pixels, w, h, x, y, c, a);
                }
            }
        }

        private static void DrawPlatform(Color[] pixels, int w, int h, int cx, int baseY, int halfW, int height, Color body, Color rim)
        {
            for (int y = baseY - 2; y < baseY + height; y++)
            {
                float ny = (y - (baseY - 2)) / (float)(height + 2);
                int curHalf = Mathf.RoundToInt(Mathf.Lerp(halfW, halfW * 0.82f, ny));
                for (int x = cx - curHalf; x <= cx + curHalf; x++)
                {
                    Color col = y >= baseY + height - 3 ? rim : body;
                    BlendPixel(pixels, w, h, x, y, col, 0.95f);
                }
            }
        }

        private static void DrawHeroSilhouette(Color[] pixels, int w, int h, float cx, float footY, float scale, Color body, Color aura)
        {
            // Hào quang mảnh quanh nhân vật
            DrawRadialGlow(pixels, w, h, cx, footY + 46f * scale, 40f * scale, aura, 0.30f);

            // Chân trái & phải
            DrawCapsule(pixels, w, h, cx - 7f * scale, footY + 4f * scale, cx - 5f * scale, footY + 34f * scale, 5f * scale, body);
            DrawCapsule(pixels, w, h, cx + 7f * scale, footY + 4f * scale, cx + 5f * scale, footY + 34f * scale, 5f * scale, body);
            // Thân áo thí nghiệm / giáp bảo hộ
            DrawCapsule(pixels, w, h, cx, footY + 32f * scale, cx, footY + 66f * scale, 11f * scale, body);
            // Hai tay
            DrawCapsule(pixels, w, h, cx - 10f * scale, footY + 62f * scale, cx - 17f * scale, footY + 38f * scale, 4f * scale, body);
            DrawCapsule(pixels, w, h, cx + 10f * scale, footY + 62f * scale, cx + 17f * scale, footY + 38f * scale, 4f * scale, body);
            // Đầu + kính bảo hộ
            DrawDisc(pixels, w, h, cx, footY + 80f * scale, 10.5f * scale, body);
            DrawCapsule(pixels, w, h, cx - 5f * scale, footY + 81f * scale, cx + 5f * scale, footY + 81f * scale, 2.5f * scale, aura);
        }

        private static void DrawAntidoteFlask(Color[] pixels, int w, int h, float cx, float cy, Color liquid, bool active)
        {
            DrawRadialGlow(pixels, w, h, cx, cy, 42f, liquid, active ? 0.35f : 0.08f);
            // Thân bình cầu + cổ bình
            DrawDisc(pixels, w, h, cx, cy - 6f, 17f, new Color(0.78f, 0.92f, 0.98f, 1f));
            DrawDisc(pixels, w, h, cx, cy - 7f, 13.5f, liquid);
            DrawCapsule(pixels, w, h, cx, cy + 8f, cx, cy + 20f, 5.5f, new Color(0.82f, 0.95f, 1f, 1f));
            DrawCapsule(pixels, w, h, cx - 6f, cy + 22f, cx + 6f, cy + 22f, 3f, new Color(1f, 0.84f, 0.35f, 1f));
        }

        private static void DrawUsbDrive(Color[] pixels, int w, int h, float cx, float cy, Color glow, bool active)
        {
            DrawRadialGlow(pixels, w, h, cx, cy, 42f, glow, active ? 0.40f : 0.08f);
            // Đầu cắm kim loại + thân USB
            DrawCapsule(pixels, w, h, cx - 7f, cy + 16f, cx + 7f, cy + 16f, 7f, new Color(0.84f, 0.88f, 0.94f, 1f));
            DrawCapsule(pixels, w, h, cx, cy - 14f, cx, cy + 8f, 12f, new Color(0.14f, 0.22f, 0.32f, 1f));
            DrawCapsule(pixels, w, h, cx, cy - 10f, cx, cy + 4f, 6f, glow);
        }

        private static void DrawTerminalBox(Color[] pixels, int w, int h, float cx, float cy, Color col, bool active)
        {
            for (int y = Mathf.RoundToInt(cy - 22f); y <= Mathf.RoundToInt(cy + 22f); y++)
            {
                for (int x = Mathf.RoundToInt(cx - 26f); x <= Mathf.RoundToInt(cx + 26f); x++)
                {
                    bool frame = x < cx - 22f || x > cx + 22f || y < cy - 18f || y > cy + 18f;
                    BlendPixel(pixels, w, h, x, y, frame ? col : new Color(0.08f, 0.11f, 0.14f, 1f), 0.92f);
                }
            }
            if (!active)
            {
                Color redCross = new Color(0.95f, 0.28f, 0.34f, 1f);
                DrawCapsule(pixels, w, h, cx - 10f, cy - 10f, cx + 10f, cy + 10f, 2f, redCross);
                DrawCapsule(pixels, w, h, cx - 10f, cy + 10f, cx + 10f, cy - 10f, 2f, redCross);
            }
        }

        private static void DrawDoorway(Color[] pixels, int w, int h, float cx, float cy, float dw, float dh, Color glow)
        {
            int x0 = Mathf.RoundToInt(cx - dw * 0.5f);
            int x1 = Mathf.RoundToInt(cx + dw * 0.5f);
            int y0 = Mathf.RoundToInt(cy - dh * 0.5f);
            int y1 = Mathf.RoundToInt(cy + dh * 0.5f);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    bool frame = x < x0 + 6 || x > x1 - 6 || y > y1 - 6;
                    Color c = frame ? new Color(0.28f, 0.30f, 0.35f, 1f) : Color.Lerp(glow * 0.7f, new Color(0.98f, 0.85f, 0.65f, 1f), 0.35f);
                    BlendPixel(pixels, w, h, x, y, c, frame ? 0.96f : 0.45f);
                }
            }
        }

        private static void DrawDisc(Color[] pixels, int w, int h, float cx, float cy, float r, Color c)
        {
            int x0 = Mathf.FloorToInt(cx - r);
            int x1 = Mathf.CeilToInt(cx + r);
            int y0 = Mathf.FloorToInt(cy - r);
            int y1 = Mathf.CeilToInt(cy + r);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d <= r)
                    {
                        float aa = Mathf.Clamp01(r - d + 0.5f);
                        BlendPixel(pixels, w, h, x, y, c, aa * c.a);
                    }
                }
            }
        }

        private static void DrawCapsule(Color[] pixels, int w, int h, float ax, float ay, float bx, float by, float r, Color c)
        {
            int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - r - 1f);
            int x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + r + 1f);
            int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - r - 1f);
            int y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + r + 1f);

            Vector2 a = new Vector2(ax, ay);
            Vector2 b = new Vector2(bx, by);
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    float d = Vector2.Distance(p, a + ab * t);
                    if (d <= r)
                    {
                        float aa = Mathf.Clamp01(r - d + 0.5f);
                        BlendPixel(pixels, w, h, x, y, c, aa * c.a);
                    }
                }
            }
        }

        private static void DrawRing(Color[] pixels, int w, int h, float cx, float cy, float radius, float thickness, Color c)
        {
            int x0 = Mathf.FloorToInt(cx - radius - thickness);
            int x1 = Mathf.CeilToInt(cx + radius + thickness);
            int y0 = Mathf.FloorToInt(cy - radius - thickness);
            int y1 = Mathf.CeilToInt(cy + radius + thickness);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Abs(Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius);
                    if (d <= thickness)
                    {
                        float aa = Mathf.Clamp01((thickness - d) / thickness);
                        AddPixel(pixels, w, h, x, y, c, aa * c.a);
                    }
                }
            }
        }

        private static void DrawBorder(Color[] pixels, int w, int h, int t, Color c)
        {
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (x < t || x >= w - t || y < t || y >= h - t)
                    {
                        BlendPixel(pixels, w, h, x, y, c, c.a);
                    }
                }
            }
        }
    }
}
