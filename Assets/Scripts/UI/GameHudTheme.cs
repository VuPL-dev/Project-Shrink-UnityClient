using UnityEngine;

namespace ProjectShrink.UI
{
    /// <summary>
    /// Bộ chuẩn giao diện HUD thống nhất (Dark-Glass Sci-Fi) cho toàn bộ 7 Map:
    /// - Thống nhất tỉ lệ hiển thị (virtual 540p) trên mọi độ phân giải 720p / 1080p / 2K / 4K.
    /// - Cache toàn bộ GUIStyle 1 lần duy nhất (0 GC Allocation mỗi frame).
    /// - Quy hoạch vùng hiển thị không chồng đè:
    ///   + Góc trên trái : Thanh HP & phím tắt nhanh
    ///   + Góc trên phải : Bảng Nhiệm Vụ (Task Tracker) của cả 7 Map
    ///   + Góc dưới trái : Thanh chọn nhanh 7 Map [M]
    ///   + Góc dưới phải : Bảng tương tác Cổng / Vật phẩm [G] / [E]
    /// </summary>
    public static class GameHudTheme
    {
        public const float QuestPanelWidth = 328f;
        public const float QuestPanelMargin = 12f;
        public const float QuestRowHeight = 24f;
        public const float QuestPillWidth = 178f;
        public const float QuestPillHeight = 28f;

        public static readonly Color BgDark = new Color(0.05f, 0.08f, 0.12f, 0.88f);
        public static readonly Color BgHeader = new Color(0.08f, 0.13f, 0.19f, 0.94f);
        public static readonly Color RowActiveBg = new Color(1.00f, 0.84f, 0.25f, 0.14f);
        public static readonly Color BarTrackBg = new Color(0.14f, 0.19f, 0.25f, 0.95f);

        public static readonly Color AccentCyan = new Color(0.24f, 0.86f, 0.98f, 0.92f);
        public static readonly Color AccentEmerald = new Color(0.26f, 0.92f, 0.56f, 0.92f);
        public static readonly Color AccentAmber = new Color(1.00f, 0.82f, 0.28f, 0.95f);
        public static readonly Color AccentCrimson = new Color(0.95f, 0.26f, 0.30f, 0.95f);

        public static readonly Color TextPrimary = new Color(0.95f, 0.97f, 1.00f, 1f);
        public static readonly Color TextDone = new Color(0.45f, 0.96f, 0.60f, 1f);
        public static readonly Color TextActive = new Color(1.00f, 0.93f, 0.45f, 1f);
        public static readonly Color TextMuted = new Color(0.66f, 0.73f, 0.80f, 0.88f);

        private static GUIStyle s_header;
        private static GUIStyle s_countBadge;
        private static GUIStyle s_taskDone;
        private static GUIStyle s_taskActive;
        private static GUIStyle s_taskLocked;
        private static GUIStyle s_footer;
        private static GUIStyle s_pillBtn;
        private static GUIStyle s_toast;

        public static GUIStyle HeaderStyle { get { EnsureStyles(); return s_header; } }
        public static GUIStyle CountBadgeStyle { get { EnsureStyles(); return s_countBadge; } }
        public static GUIStyle TaskDoneStyle { get { EnsureStyles(); return s_taskDone; } }
        public static GUIStyle TaskActiveStyle { get { EnsureStyles(); return s_taskActive; } }
        public static GUIStyle TaskLockedStyle { get { EnsureStyles(); return s_taskLocked; } }
        public static GUIStyle FooterStyle { get { EnsureStyles(); return s_footer; } }
        public static GUIStyle PillBtnStyle { get { EnsureStyles(); return s_pillBtn; } }
        public static GUIStyle ToastStyle { get { EnsureStyles(); return s_toast; } }

        public static float GetUiScale()
        {
            return Mathf.Clamp(Screen.height / 540f, 1f, 4.5f);
        }

        public static Matrix4x4 BeginScaledGui(out float vW, out float vH)
        {
            float scale = GetUiScale();
            vW = Screen.width / scale;
            vH = Screen.height / scale;
            Matrix4x4 prev = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            return prev;
        }

        public static void EndScaledGui(Matrix4x4 prevMatrix)
        {
            GUI.matrix = prevMatrix;
            GUI.color = Color.white;
        }

        private static void EnsureStyles()
        {
            if (s_header != null) return;

            s_header = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            s_header.normal.textColor = AccentCyan;

            s_countBadge = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                alignment = TextAnchor.MiddleRight
            };
            s_countBadge.normal.textColor = TextActive;

            s_taskDone = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Normal,
                fontSize = 13,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            s_taskDone.normal.textColor = TextDone;

            s_taskActive = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            s_taskActive.normal.textColor = TextActive;

            s_taskLocked = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Normal,
                fontSize = 13,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            s_taskLocked.normal.textColor = TextMuted;

            s_footer = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Normal,
                fontSize = 11,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                richText = true
            };
            s_footer.normal.textColor = new Color(0.76f, 0.88f, 0.96f, 0.92f);

            s_pillBtn = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter
            };
            s_pillBtn.normal.textColor = TextPrimary;
            s_pillBtn.hover.textColor = TextActive;

            s_toast = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                richText = true
            };
            s_toast.normal.textColor = TextActive;
        }

        /// <summary>
        /// Vẽ thẻ HUD nền kính tối + viền mảnh + thanh nhấn bên trái.
        /// </summary>
        public static void DrawCard(Rect rect, Color accentColor, float bgAlpha = 0.88f)
        {
            // Viền ngoài mảnh 1px
            GUI.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.52f);
            GUI.DrawTexture(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), Texture2D.whiteTexture);

            // Nền kính tối
            GUI.color = new Color(BgDark.r, BgDark.g, BgDark.b, bgAlpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            // Thanh nhấn màu bên trái (3px)
            GUI.color = accentColor;
            GUI.DrawTexture(new Rect(rect.x, rect.y, 3f, rect.height), Texture2D.whiteTexture);

            // Vệt sáng mảnh mép trên
            GUI.color = new Color(1f, 1f, 1f, 0.08f);
            GUI.DrawTexture(new Rect(rect.x + 3f, rect.y, rect.width - 3f, 1f), Texture2D.whiteTexture);

            GUI.color = Color.white;
        }

        /// <summary>
        /// Vẽ thanh tiến độ mảnh kèm ánh sáng nhẹ phía trên.
        /// </summary>
        public static void DrawProgressBar(Rect rect, float fill01, Color fillColor)
        {
            float clamped = Mathf.Clamp01(fill01);
            GUI.color = BarTrackBg;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            if (clamped > 0.005f)
            {
                float fw = rect.width * clamped;
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(rect.x, rect.y, fw, rect.height), Texture2D.whiteTexture);

                GUI.color = new Color(1f, 1f, 1f, 0.24f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, fw, Mathf.Max(1f, rect.height * 0.4f)), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
        }

        public static void DrawActiveRowHighlight(Rect rect)
        {
            GUI.color = RowActiveBg;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        public static void DrawTopToast(float vW, string message, Color accentColor)
        {
            if (string.IsNullOrEmpty(message)) return;
            float leftSafe = 314f;
            float rightSafe = vW - 348f;
            float availW = rightSafe - leftSafe;
            float tw = Mathf.Clamp(availW - 8f, 200f, 310f);
            float th = 38f;
            float tx = (availW >= 200f) ? (leftSafe + (availW - tw) * 0.5f) : (vW - tw) * 0.5f;
            float ty = 10f;

            DrawCard(new Rect(tx, ty, tw, th), accentColor, 0.93f);
            GUI.Label(new Rect(tx + 8f, ty, tw - 16f, th), message, ToastStyle);
        }
    }
}
