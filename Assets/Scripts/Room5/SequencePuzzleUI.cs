using System;
using UnityEngine;

namespace ProjectShrink.Room5
{
    /// <summary>
    /// Puzzle mới cho Nhiệm vụ 1 Map 5 (MS_ROOM5_DISABLE_LASER_1):
    /// MINIGAME PHÁ NHIỄU TẦN SỐ LASER (LASER FREQUENCY TUNER)
    /// - Điều chỉnh 3 kênh tần số L1, L2, L3 bằng nút [- / +] hoặc phím A/D (mũi tên Trái/Phải)
    ///   để đưa cả 3 thanh vào đúng vùng khóa xanh -> Tắt dãy Laser Tầng 1!
    /// </summary>
    public class SequencePuzzleUI : MonoBehaviour
    {
        public string puzzleKey = "PUZZLE_ROOM5_LASER_FREQUENCY";
        public bool IsOpen { get; private set; }

        private Action onSolvedCallback;
        private readonly float[] currentFreq = new float[3];
        private readonly float[] targetFreq = new float[3];
        private readonly float tolerance = 0.075f;
        private int selectedChannel = 0;

        private PlayerController lockedPlayer;
        private AudioSource sfxSource;

        private static readonly string[] ChannelNames = { "KÊNH LASER L1", "KÊNH LASER L2", "KÊNH LASER L3" };
        private static GUIStyle s_titleStyle;
        private static GUIStyle s_bodyStyle;
        private static GUIStyle s_btnStyle;

        public void OpenPuzzle(Action onSolved)
        {
            onSolvedCallback = onSolved;
            selectedChannel = 0;

            for (int i = 0; i < 3; i++)
            {
                targetFreq[i] = UnityEngine.Random.Range(0.18f, 0.82f);
                // Đảm bảo tần số ban đầu nằm lệch hẳn khỏi vùng khóa mục tiêu
                currentFreq[i] = targetFreq[i] > 0.5f
                    ? UnityEngine.Random.Range(0.08f, 0.25f)
                    : UnityEngine.Random.Range(0.75f, 0.92f);
            }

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

        private bool IsChannelLocked(int idx)
        {
            return Mathf.Abs(currentFreq[idx] - targetFreq[idx]) <= tolerance;
        }

        private int CountLockedChannels()
        {
            int c = 0;
            for (int i = 0; i < 3; i++) if (IsChannelLocked(i)) c++;
            return c;
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                ClosePuzzle();
                return;
            }

            if (InputCompat.GetKeyDown(KeyCode.W) || InputCompat.GetKeyDown(KeyCode.UpArrow))
                selectedChannel = (selectedChannel + 2) % 3;
            else if (InputCompat.GetKeyDown(KeyCode.S) || InputCompat.GetKeyDown(KeyCode.DownArrow))
                selectedChannel = (selectedChannel + 1) % 3;

            float delta = 0f;
            if (InputCompat.GetKey(KeyCode.A) || InputCompat.GetKey(KeyCode.LeftArrow)) delta -= 0.42f * Time.deltaTime;
            if (InputCompat.GetKey(KeyCode.D) || InputCompat.GetKey(KeyCode.RightArrow)) delta += 0.42f * Time.deltaTime;

            if (Mathf.Abs(delta) > 0.0001f)
            {
                currentFreq[selectedChannel] = Mathf.Clamp01(currentFreq[selectedChannel] + delta);
            }

            if (InputCompat.GetKeyDown(KeyCode.Space) || InputCompat.GetKeyDown(KeyCode.Return))
            {
                TryConfirmUnlock();
            }
        }

        private void TryConfirmUnlock()
        {
            if (CountLockedChannels() >= 3)
            {
                GameAudioManager.PlayPuzzleSuccess();
                IsOpen = false;
                LockPlayer(false);
                Debug.Log($"✅ [FREQUENCY PUZZLE] Đồng bộ thành công 3/3 kênh tần số -> Tắt Laser Tầng 1!");
                onSolvedCallback?.Invoke();
            }
            else
            {
                GameAudioManager.PlayPuzzleError();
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
            s_bodyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 14, wordWrap = true };
            s_btnStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15 };
        }

        private void OnGUI()
        {
            if (!IsOpen) return;
            EnsureStyles();

            int lockedCount = CountLockedChannels();
            float w = 600f;
            float h = 360f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;

            GUI.color = new Color(0f, 0f, 0f, 0.70f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

            GUI.color = new Color(0.06f, 0.09f, 0.13f, 0.97f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = new Color(0.25f, 0.85f, 1f, 1f);
            GUI.Box(new Rect(x, y, w, h), "");
            GUI.color = Color.white;

            s_titleStyle.normal.textColor = new Color(0.45f, 0.94f, 1f, 1f);
            GUI.Label(new Rect(x, y + 12f, w, 32f), $"PHÁ NHIỄU TẦN SỐ LASER ({lockedCount}/3 KÊNH ĐÃ KHÓA)", s_titleStyle);

            s_bodyStyle.normal.textColor = (lockedCount >= 3) ? new Color(0.35f, 1f, 0.55f, 1f) : new Color(0.95f, 0.92f, 0.55f, 1f);
            string hint = (lockedCount >= 3)
                ? "ĐÃ ĐỒNG BỘ 3/3 KÊNH! Bấm nút [NGẮT LASER] hoặc nhấn [SPACE]!"
                : "Kéo thanh trượt hoặc dùng [W/S] chọn kênh + [A/D] chỉnh vạch trắng vào VÙNG XANH.";
            GUI.Label(new Rect(x + 20f, y + 48f, w - 40f, 36f), hint, s_bodyStyle);

            for (int i = 0; i < 3; i++)
            {
                float rowY = y + 98f + i * 64f;
                bool isLocked = IsChannelLocked(i);
                bool isSel = (selectedChannel == i);

                // Khung dòng kênh
                GUI.color = isSel ? new Color(0.14f, 0.22f, 0.30f, 0.95f) : new Color(0.10f, 0.14f, 0.19f, 0.85f);
                GUI.DrawTexture(new Rect(x + 24f, rowY, w - 48f, 54f), Texture2D.whiteTexture);
                GUI.color = Color.white;

                s_bodyStyle.normal.textColor = isLocked ? new Color(0.35f, 1f, 0.55f, 1f) : Color.white;
                GUI.Label(new Rect(x + 30f, rowY + 12f, 130f, 30f), isLocked ? $"✔ {ChannelNames[i]}" : ChannelNames[i], s_bodyStyle);

                // Nút giảm
                GUI.color = new Color(0.28f, 0.52f, 0.72f, 1f);
                if (GUI.Button(new Rect(x + 165f, rowY + 11f, 36f, 32f), "◀", s_btnStyle))
                {
                    GUI.FocusControl(null);
                    selectedChannel = i;
                    currentFreq[i] = Mathf.Clamp01(currentFreq[i] - 0.05f);
                }

                // Thanh tần số có vùng xanh mục tiêu
                float barX = x + 210f;
                float barY = rowY + 14f;
                float barW = 290f;
                float barH = 26f;

                GUI.color = new Color(0.18f, 0.20f, 0.25f, 1f);
                GUI.DrawTexture(new Rect(barX, barY, barW, barH), Texture2D.whiteTexture);

                float zoneLeft = Mathf.Clamp01(targetFreq[i] - tolerance);
                float zoneRight = Mathf.Clamp01(targetFreq[i] + tolerance);
                GUI.color = isLocked ? new Color(0.20f, 0.95f, 0.45f, 0.95f) : new Color(0.18f, 0.65f, 0.38f, 0.85f);
                GUI.DrawTexture(new Rect(barX + zoneLeft * barW, barY, (zoneRight - zoneLeft) * barW, barH), Texture2D.whiteTexture);

                // Kéo trực tiếp bằng HorizontalSlider trong suốt đè lên thanh tần số
                GUI.color = Color.white;
                float newVal = GUI.HorizontalSlider(new Rect(barX, barY + 5f, barW, barH), currentFreq[i], 0f, 1f);
                if (Mathf.Abs(newVal - currentFreq[i]) > 0.0001f)
                {
                    selectedChannel = i;
                    currentFreq[i] = newVal;
                }

                // Vạch trắng chỉ thị vị trí hiện tại
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(barX + currentFreq[i] * barW - 3f, barY - 3f, 6f, barH + 6f), Texture2D.whiteTexture);

                // Nút tăng
                GUI.color = new Color(0.28f, 0.52f, 0.72f, 1f);
                if (GUI.Button(new Rect(x + 510f, rowY + 11f, 36f, 32f), "▶", s_btnStyle))
                {
                    GUI.FocusControl(null);
                    selectedChannel = i;
                    currentFreq[i] = Mathf.Clamp01(currentFreq[i] + 0.05f);
                }
            }

            // Nút Ngắt Laser & Đóng
            GUI.color = (lockedCount >= 3) ? new Color(0.18f, 0.85f, 0.42f, 1f) : new Color(0.32f, 0.36f, 0.40f, 1f);
            if (GUI.Button(new Rect(x + 110f, y + 300f, 230f, 42f), "NGẮT LASER TẦNG 1 [SPACE]", s_btnStyle))
            {
                GUI.FocusControl(null);
                TryConfirmUnlock();
            }

            GUI.color = new Color(0.45f, 0.48f, 0.52f, 1f);
            if (GUI.Button(new Rect(x + 365f, y + 300f, 130f, 42f), "ĐÓNG [ESC]", s_btnStyle))
            {
                GUI.FocusControl(null);
                ClosePuzzle();
            }
            GUI.color = Color.white;
        }
    }
}
