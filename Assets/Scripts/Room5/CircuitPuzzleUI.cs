using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Puzzle mới cho Nhiệm vụ 4 Map 5 (MS_ROOM5_OVERRIDE_SECURITY):
    /// MINIGAME BẺ KHÓA MA TRẬN AN NINH 3x3 (LIGHTS OUT / SECURITY MATRIX HACK)
    /// - Bấm vào 1 nút trên lưới 3x3 sẽ đảo màu nút đó cùng các nút kề cạnh (Trên/Dưới/Trái/Phải).
    /// - Đưa toàn bộ 9/9 ô sang màu XANH (UNLOCKED) để Hack Trạm An Ninh Trung Tâm, tắt toàn bộ Laser & mở cửa Map 6!
    /// - Có nút GỢI Ý [HINT] đảm bảo luôn giải được 100%, không bao giờ bị thế bí.
    /// </summary>
    public class CircuitPuzzleUI : MonoBehaviour
    {
        public string puzzleKey = "PUZZLE_ROOM5_SECURITY_MATRIX";
        public bool IsOpen { get; private set; }

        private Action onSolvedCallback;
        private readonly bool[] cellUnlocked = new bool[9];
        private readonly bool[] solutionToggleMask = new bool[9];
        private int hintCellIndex = -1;
        private string statusText = "";
        private Color statusColor = Color.white;

        private PlayerController lockedPlayer;
        private AudioSource sfxSource;

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_bodyStyle;
        private static GUIStyle s_btnStyle;

        public void OpenPuzzle(Action onSolved)
        {
            onSolvedCallback = onSolved;
            GenerateSolvableMatrix();
            IsOpen = true;
            GameAudioManager.PlayUiOpen();
            LockPlayer(true);

            if (sfxSource == null)
            {
                sfxSource = gameObject.GetComponent<AudioSource>();
                if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
            }
        }

        public void ClosePuzzle()
        {
            if (IsOpen) GameAudioManager.PlayUiClose();
            IsOpen = false;
            LockPlayer(false);
        }

        private void OnDisable()
        {
            LockPlayer(false);
        }

        private void GenerateSolvableMatrix()
        {
            hintCellIndex = -1;
            for (int i = 0; i < 9; i++)
            {
                cellUnlocked[i] = true;
                solutionToggleMask[i] = false;
            }

            // Chọn ngẫu nhiên 3-4 ô khác nhau và đảo trạng thái để tạo đề bài CHẮC CHẮN 100% giải được trong 3-4 bước
            List<int> pool = new List<int> { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            int steps = UnityEngine.Random.Range(3, 5);
            for (int s = 0; s < steps; s++)
            {
                int pick = UnityEngine.Random.Range(0, pool.Count);
                int idx = pool[pick];
                pool.RemoveAt(pick);
                ToggleCellAndNeighbors(idx, recordInSolution: true);
            }

            statusText = "Bấm vào các ô ĐỎ để chuyển toàn bộ 9/9 ô sang XANH! (Mỗi lần bấm sẽ đảo ô đó + các ô kề cạnh)";
            statusColor = new Color(0.65f, 0.95f, 1f, 1f);
        }

        private void ToggleCellAndNeighbors(int idx, bool recordInSolution)
        {
            int row = idx / 3;
            int col = idx % 3;

            cellUnlocked[idx] = !cellUnlocked[idx];
            if (row > 0) cellUnlocked[(row - 1) * 3 + col] = !cellUnlocked[(row - 1) * 3 + col];
            if (row < 2) cellUnlocked[(row + 1) * 3 + col] = !cellUnlocked[(row + 1) * 3 + col];
            if (col > 0) cellUnlocked[row * 3 + (col - 1)] = !cellUnlocked[row * 3 + (col - 1)];
            if (col < 2) cellUnlocked[row * 3 + (col + 1)] = !cellUnlocked[row * 3 + (col + 1)];

            if (recordInSolution)
            {
                solutionToggleMask[idx] = !solutionToggleMask[idx];
            }
        }

        private void ClickMatrixCell(int idx)
        {
            ToggleCellAndNeighbors(idx, recordInSolution: true);
            hintCellIndex = -1;

            int greenCount = CountGreenCells();
            if (greenCount >= 9)
            {
                GameAudioManager.PlayPuzzleSuccess();
                IsOpen = false;
                LockPlayer(false);
                Debug.Log($"✅ [MATRIX PUZZLE] Đã bẻ khóa thành công Ma trận an ninh 3x3! Tắt toàn bộ Laser & Mở cửa Map 6.");
                onSolvedCallback?.Invoke();
            }
            else
            {
                GameAudioManager.PlayPuzzleStep(0.96f + greenCount * 0.02f);
                statusText = $"Đang mở khóa ma trận: {greenCount}/9 ô XANH — tiếp tục!";
                statusColor = new Color(0.95f, 0.92f, 0.55f, 1f);
            }
        }

        private int CountGreenCells()
        {
            int c = 0;
            for (int i = 0; i < 9; i++) if (cellUnlocked[i]) c++;
            return c;
        }

        private void ShowHint()
        {
            for (int i = 0; i < 9; i++)
            {
                if (solutionToggleMask[i])
                {
                    hintCellIndex = i;
                    statusText = $"GỢI Ý: Hãy bấm vào ô số [{i + 1}] đang nhấp nháy VÀNG!";
                    statusColor = new Color(1f, 0.88f, 0.25f, 1f);
                    return;
                }
            }
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                ClosePuzzle();
            }
        }

        private void LockPlayer(bool locked)
        {
            if (locked)
            {
                if (lockedPlayer == null)
                {
                    GameObject p = GameObject.FindGameObjectWithTag("Player");
                    if (p != null) lockedPlayer = p.GetComponent<PlayerController>();
                }
                if (lockedPlayer != null)
                {
                    lockedPlayer.enabled = false;
                    if (lockedPlayer.animator != null) lockedPlayer.animator.SetFloat("Speed", 0f);
                }
            }
            else if (lockedPlayer != null)
            {
                lockedPlayer.enabled = true;
            }
        }

        private void EnsureStyles()
        {
            if (s_titleStyle != null) return;
            s_titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 19 };
            s_bodyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 13, wordWrap = true };
            s_btnStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            EnsureStyles();

            int greenCount = CountGreenCells();
            float w = 520f;
            float h = 430f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

            GUI.color = new Color(0.06f, 0.09f, 0.13f, 0.97f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = new Color(0.22f, 0.95f, 0.62f, 1f);
            GUI.Box(new Rect(x, y, w, h), "");
            GUI.color = Color.white;

            s_titleStyle.normal.textColor = new Color(0.35f, 1f, 0.70f, 1f);
            GUI.Label(new Rect(x, y + 12f, w, 32f), $"BẺ KHÓA MA TRẬN AN NINH 3x3 ({greenCount}/9 XANH)", s_titleStyle);

            s_bodyStyle.normal.textColor = statusColor;
            GUI.Label(new Rect(x + 20f, y + 46f, w - 40f, 38f), statusText, s_bodyStyle);

            // Lưới 3x3 nút bảo mật
            float cellSize = 82f;
            float gap = 12f;
            float gridW = cellSize * 3f + gap * 2f;
            float startX = x + (w - gridW) * 0.5f;
            float startY = y + 94f;

            for (int i = 0; i < 9; i++)
            {
                int r = i / 3;
                int c = i % 3;
                float cx = startX + c * (cellSize + gap);
                float cy = startY + r * (cellSize + gap);

                bool isHint = (hintCellIndex == i);
                if (isHint)
                {
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8f);
                    GUI.color = Color.Lerp(new Color(1f, 0.82f, 0.15f, 1f), Color.white, pulse * 0.4f);
                }
                else
                {
                    GUI.color = cellUnlocked[i]
                        ? new Color(0.20f, 0.85f, 0.45f, 1f)
                        : new Color(0.88f, 0.22f, 0.24f, 1f);
                }

                string label = cellUnlocked[i] ? $"{i + 1}\nOPEN" : $"{i + 1}\nLOCK";
                if (GUI.Button(new Rect(cx, cy, cellSize, cellSize), label, s_btnStyle))
                {
                    GUI.FocusControl(null);
                    ClickMatrixCell(i);
                }
            }

            // Nút Gợi ý & Đóng
            GUI.color = new Color(0.92f, 0.72f, 0.18f, 1f);
            if (GUI.Button(new Rect(x + 95f, y + h - 52f, 165f, 38f), "GỢI Ý [HINT]", s_btnStyle))
            {
                GUI.FocusControl(null);
                ShowHint();
            }

            GUI.color = new Color(0.45f, 0.48f, 0.52f, 1f);
            if (GUI.Button(new Rect(x + 285f, y + h - 52f, 140f, 38f), "ĐÓNG [ESC]", s_btnStyle))
            {
                GUI.FocusControl(null);
                ClosePuzzle();
            }
            GUI.color = Color.white;
        }
    }
}
