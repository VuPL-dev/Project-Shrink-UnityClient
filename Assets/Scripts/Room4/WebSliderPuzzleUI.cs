using System;
using UnityEngine;

namespace ProjectShrink.Room4
{
    /// <summary>
    /// Minigame Puzzle độc quyền cho Map 4 (MS_ROOM4_BURN_WEBS - PUZZLE_ROOM4_BURN_WEBS):
    /// "ĐỐT ĐIỂM YẾU MẠNG KÉN NHỆN" (Spider Web Node Ignition):
    /// - Hoàn toàn khác biệt với mọi Map khác (không dùng thanh trượt timing của Map 6, không dùng nối dây Map 2 hay mật mã Map 3).
    /// - Trên mạng lưới 6 nút neo tơ nhện quanh kén trung tâm, các điểm yếu đánh số 1 -> N xuất hiện ngẫu nhiên.
    /// - Người chơi phải Click đốt đứt từng nút tơ đúng thứ tự 1 -> 2 -> 3... trước khi tơ tự hồi phục (2 đợt: 4 nút & 5 nút).
    /// - Giữ nguyên tên class WebSliderPuzzleUI và API OpenPuzzle/ClosePuzzle/IsOpen để tương thích 100% với Room4_Security.unity.
    /// </summary>
    public class WebSliderPuzzleUI : MonoBehaviour
    {
        [Header("Cấu Hình Puzzle Đốt Kén Nhện (Map 4)")]
        public string puzzleKey = "PUZZLE_ROOM4_BURN_WEBS";
        public int requiredHits = 2; // 2 đợt đốt liên hoàn (Đợt 1: 4 nút, Đợt 2: 5 nút)
        public float baseSliderSpeed = 0.90f;
        public float targetZoneWidth = 0.24f;

        public bool IsOpen { get; private set; }

        private Action onSolvedCallback;
        private int currentStage = 0; // 0 = Đợt 1 (4 nút), 1 = Đợt 2 (5 nút)
        private const int TotalStages = 2;
        private const int NodeSlotCount = 6;

        // Vị trí 6 nút neo trên sơ đồ mạng nhện (tọa độ chuẩn hóa 0..1 trong khung arena)
        private static readonly Vector2[] WebNodeAnchors = new Vector2[]
        {
            new Vector2(0.20f, 0.22f),
            new Vector2(0.50f, 0.14f),
            new Vector2(0.80f, 0.22f),
            new Vector2(0.82f, 0.72f),
            new Vector2(0.50f, 0.82f),
            new Vector2(0.18f, 0.72f)
        };

        // slotOrder[slotIdx] = 0 (không phải mục tiêu) hoặc 1..stageTargetCount (thứ tự cần đốt)
        private readonly int[] slotOrder = new int[NodeSlotCount];
        private readonly bool[] slotBurned = new bool[NodeSlotCount];
        private int stageTargetCount = 4;
        private int nextExpectedNumber = 1;
        private float stageTimeLimit = 8.5f;
        private float stageTimeLeft = 8.5f;

        private string feedbackText = "Click đốt các nút tơ nhện theo đúng thứ tự 1 → 2 → 3 → 4 trước khi tơ hồi phục!";
        private Color feedbackColor = new Color(1.0f, 0.88f, 0.45f, 1f);

        private PlayerController lockedPlayerController;

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_bodyStyle;
        private static GUIStyle s_nodeBtnStyle;
        private static GUIStyle s_actionBtnStyle;

        public void OpenPuzzle(Action onSolved)
        {
            onSolvedCallback = onSolved;
            currentStage = 0;
            SetupStage(0);
            IsOpen = true;
            GameAudioManager.PlayUiOpen();
            LockPlayerControl(true);
        }

        public void ClosePuzzle()
        {
            if (IsOpen) GameAudioManager.PlayUiClose();
            IsOpen = false;
            LockPlayerControl(false);
        }

        private void OnDisable()
        {
            LockPlayerControl(false);
        }

        private void LockPlayerControl(bool locked)
        {
            if (locked)
            {
                lockedPlayerController = PlayerController.Instance ?? FindFirstObjectByType<PlayerController>();
                if (lockedPlayerController != null)
                {
                    lockedPlayerController.enabled = false;
                    if (lockedPlayerController.animator != null)
                    {
                        lockedPlayerController.animator.SetFloat("Speed", 0f);
                    }
                }
            }
            else
            {
                if (lockedPlayerController != null)
                {
                    lockedPlayerController.enabled = true;
                }
            }
        }

        private void SetupStage(int stageIndex)
        {
            currentStage = stageIndex;
            stageTargetCount = (stageIndex == 0) ? 4 : 5;
            stageTimeLimit = (stageIndex == 0) ? 9.0f : 10.0f;
            stageTimeLeft = stageTimeLimit;
            nextExpectedNumber = 1;

            for (int i = 0; i < NodeSlotCount; i++)
            {
                slotOrder[i] = 0;
                slotBurned[i] = false;
            }

            // Xáo trộn 6 vị trí neo và gán thứ tự 1..stageTargetCount
            int[] perm = new int[] { 0, 1, 2, 3, 4, 5 };
            for (int i = perm.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                int tmp = perm[i];
                perm[i] = perm[j];
                perm[j] = tmp;
            }

            for (int k = 0; k < stageTargetCount; k++)
            {
                slotOrder[perm[k]] = k + 1;
            }

            feedbackText = $"ĐỢT {currentStage + 1}/{TotalStages}: Click đốt lần lượt nút lửa từ 1 → {stageTargetCount}!";
            feedbackColor = new Color(1.0f, 0.90f, 0.45f, 1f);
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                ClosePuzzle();
                return;
            }

            stageTimeLeft -= Time.deltaTime;
            if (stageTimeLeft <= 0f)
            {
                GameAudioManager.PlayPuzzleError();
                feedbackText = "🕸️ Tơ nhện đã tái tạo! Đã tạo lại điểm yếu — hãy đốt nhanh hơn!";
                feedbackColor = new Color(1f, 0.45f, 0.35f, 1f);
                SetupStage(currentStage);
            }
        }

        private void HandleNodeClicked(int slotIdx)
        {
            int orderNum = slotOrder[slotIdx];
            if (orderNum <= 0 || slotBurned[slotIdx]) return;

            if (orderNum == nextExpectedNumber)
            {
                slotBurned[slotIdx] = true;
                nextExpectedNumber++;

                if (nextExpectedNumber > stageTargetCount)
                {
                    if (currentStage + 1 >= TotalStages)
                    {
                        feedbackText = "🔥 TOÀN BỘ MẠNG KÉN NHỆN ĐÃ CHÁY RỤI! Lối sang Map 5 đã mở!";
                        feedbackColor = new Color(0.35f, 1f, 0.55f, 1f);
                        IsOpen = false;
                        LockPlayerControl(false);
                        GameAudioManager.PlayPuzzleSuccess();
                        onSolvedCallback?.Invoke();
                    }
                    else
                    {
                        GameAudioManager.PlayFireBurn(false);
                        SetupStage(currentStage + 1);
                        feedbackText = "🔥 Xong Đợt 1! Đợt 2: Đốt nhanh 5 điểm yếu từ 1 → 5!";
                        feedbackColor = new Color(0.45f, 1f, 0.65f, 1f);
                    }
                }
                else
                {
                    GameAudioManager.PlayFireBurn(false);
                    feedbackText = $"🔥 Đốt trúng nút #{orderNum}! Tiếp theo: Click nút #{nextExpectedNumber}!";
                    feedbackColor = new Color(0.45f, 1f, 0.65f, 1f);
                }
            }
            else
            {
                // Bấm sai thứ tự -> tơ nhện co giật, reset lại các nút chưa xong của đợt hiện tại
                GameAudioManager.PlayPuzzleError();
                for (int i = 0; i < NodeSlotCount; i++) slotBurned[i] = false;
                nextExpectedNumber = 1;
                stageTimeLeft = Mathf.Max(3.5f, stageTimeLeft - 1.2f);
                feedbackText = $"✖ Sai thứ tự! Phải đốt từ nút #1 trước (bạn vừa bấm #{orderNum})!";
                feedbackColor = new Color(1f, 0.40f, 0.35f, 1f);
            }
        }

        private void EnsureStyles()
        {
            if (s_titleStyle != null) return;
            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter
            };
            s_bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 10,
                wordWrap = true,
                alignment = TextAnchor.MiddleCenter
            };
            s_nodeBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter
            };
            s_actionBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter
            };
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            EnsureStyles();

            Matrix4x4 prevMatrix = ProjectShrink.UI.GameHudTheme.BeginScaledGui(out float vW, out float vH);

            GUI.color = new Color(0f, 0f, 0f, 0.68f);
            GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float w = 390f;
            float h = 300f;
            float x = (vW - w) * 0.5f;
            float y = (vH - h) * 0.5f;

            ProjectShrink.UI.GameHudTheme.DrawCard(new Rect(x, y, w, h), new Color(1f, 0.56f, 0.16f, 1f), 0.96f);

            s_titleStyle.normal.textColor = new Color(1f, 0.72f, 0.28f, 1f);
            GUI.Label(new Rect(x + 10f, y + 8f, w - 20f, 22f), $"🔥 ĐỐT KÉN NHỆN — ĐỢT {currentStage + 1}/{TotalStages}", s_titleStyle);

            s_bodyStyle.normal.textColor = feedbackColor;
            GUI.Label(new Rect(x + 14f, y + 30f, w - 28f, 26f), feedbackText, s_bodyStyle);

            // Thanh thời gian trước khi tơ nhện tự hồi phục
            float timeRatio = Mathf.Clamp01(stageTimeLeft / stageTimeLimit);
            Color timerCol = timeRatio > 0.35f ? new Color(1f, 0.62f, 0.16f, 1f) : new Color(0.96f, 0.24f, 0.24f, 1f);
            ProjectShrink.UI.GameHudTheme.DrawProgressBar(new Rect(x + 18f, y + 58f, w - 36f, 7f), timeRatio, timerCol);

            // Vùng sơ đồ mạng nhện chứa 6 nút neo
            Rect arena = new Rect(x + 18f, y + 72f, w - 36f, 184f);
            GUI.color = new Color(0.06f, 0.09f, 0.13f, 0.96f);
            GUI.DrawTexture(arena, Texture2D.whiteTexture);
            GUI.color = new Color(0.42f, 0.48f, 0.56f, 0.30f);

            // Vẽ các sợi tơ chéo nối các nút neo với tâm Kén Nhện
            Vector2 center = new Vector2(arena.x + arena.width * 0.5f, arena.y + arena.height * 0.5f);
            GUI.DrawTexture(new Rect(arena.x + 16f, center.y - 0.75f, arena.width - 32f, 1.5f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - 0.75f, arena.y + 14f, 1.5f, arena.height - 28f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Biểu tượng Kén Nhện ở giữa
            Rect coreRect = new Rect(center.x - 36f, center.y - 14f, 72f, 28f);
            GUI.color = new Color(0.18f, 0.12f, 0.24f, 0.92f);
            GUI.DrawTexture(coreRect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            s_bodyStyle.normal.textColor = new Color(0.92f, 0.80f, 1f, 1f);
            GUI.Label(coreRect, $"🕸️ {nextExpectedNumber - 1}/{stageTargetCount}", s_bodyStyle);

            // Vẽ 6 nút neo tơ nhện
            Color prevBg = GUI.backgroundColor;
            float btnW = 58f;
            float btnH = 38f;
            for (int i = 0; i < NodeSlotCount; i++)
            {
                float nx = arena.x + WebNodeAnchors[i].x * arena.width - btnW * 0.5f;
                float ny = arena.y + WebNodeAnchors[i].y * arena.height - btnH * 0.5f;
                Rect nodeRect = new Rect(nx, ny, btnW, btnH);

                int orderNum = slotOrder[i];
                if (orderNum <= 0)
                {
                    // Nút tơ thường (không cần đốt)
                    GUI.backgroundColor = new Color(0.20f, 0.24f, 0.30f, 0.65f);
                    GUI.Button(nodeRect, "—", s_nodeBtnStyle);
                }
                else if (slotBurned[i])
                {
                    // Đã đốt xong
                    GUI.backgroundColor = new Color(0.18f, 0.78f, 0.42f, 0.95f);
                    GUI.Button(nodeRect, "✔", s_nodeBtnStyle);
                }
                else
                {
                    bool isNext = (orderNum == nextExpectedNumber);
                    float pulse = isNext ? (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 10f)) : 1f;
                    GUI.backgroundColor = isNext
                        ? new Color(1.0f * pulse, 0.52f * pulse, 0.12f, 1f)
                        : new Color(0.82f, 0.30f, 0.20f, 0.92f);

                    if (GUI.Button(nodeRect, $"🔥 {orderNum}", s_nodeBtnStyle))
                    {
                        GUI.FocusControl(null);
                        HandleNodeClicked(i);
                    }
                }
            }

            // Nút đóng bên dưới
            GUI.backgroundColor = new Color(0.42f, 0.46f, 0.52f, 1f);
            if (GUI.Button(new Rect(x + (w - 110f) * 0.5f, y + h - 34f, 110f, 24f), "Hủy [ESC]", s_actionBtnStyle))
            {
                GUI.FocusControl(null);
                ClosePuzzle();
            }

            GUI.backgroundColor = prevBg;
            ProjectShrink.UI.GameHudTheme.EndScaledGui(prevMatrix);
        }
    }
}
