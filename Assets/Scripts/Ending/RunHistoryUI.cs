using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Ending
{
    /// <summary>
    /// Giao diện Lịch Sử Các Màn Đã Đánh (Run History UI) & Menu Chính sau khi xong game:
    /// - Mở được ngay từ Màn hình Ending, Màn hình Game Over, và tại Menu chính (login.unity).
    /// - Hiển thị danh sách lượt chơi, thời gian từng Map (1->7), danh sách vật phẩm đã sử dụng, số lần chết, mức độc & Ending đạt được.
    /// - Cho phép bấm xem lại Trình Chiếu Ending riêng biệt của bất kỳ lượt chiến thắng nào.
    /// </summary>
    public class RunHistoryUI : MonoBehaviour
    {
        public static RunHistoryUI Instance { get; private set; }
        public static bool IsHistoryOpen => Instance != null && (Instance.isOpen || Instance.isReplayingEnding);
        public static bool IsPostGameMainMenuActive =>
            Instance != null &&
            RunHistoryManager.JustFinishedGameForMainMenu &&
            IsLoginOrMenuScene();

        private bool isOpen = false;
        private bool isReplayingEnding = false;
        private bool pendingClearConfirm = false;

        private List<RunRecord> cachedRuns = new List<RunRecord>();
        private int selectedRunIndex = 0;
        private Vector2 listScroll = Vector2.zero;
        private Vector2 detailScroll = Vector2.zero;

        private readonly EndingPresentationSession replaySession = new EndingPresentationSession();

        private static GUIStyle s_titleStyle;
        private static GUIStyle s_subStyle;
        private static GUIStyle s_secStyle;
        private static GUIStyle s_itemTitleStyle;
        private static GUIStyle s_itemSubStyle;
        private static GUIStyle s_labelStyle;
        private static GUIStyle s_valStyle;
        private static GUIStyle s_btnStyle;
        private static GUIStyle s_cardTitleStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            EnsureInstance();
        }

        public static RunHistoryUI EnsureInstance()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;

            RunHistoryUI existing = FindAnyObjectByType<RunHistoryUI>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("RunHistoryUI");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<RunHistoryUI>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsLoginOrMenuScene())
            {
                RunHistoryManager.JustFinishedGameForMainMenu = false;
                isOpen = false;
                isReplayingEnding = false;
                pendingClearConfirm = false;
            }
            else
            {
                RefreshRuns();
            }
        }

        public static bool IsLoginOrMenuScene()
        {
            string s = SceneManager.GetActiveScene().name;
            return string.Equals(s, "login", StringComparison.OrdinalIgnoreCase);
        }

        public static void OpenHistory()
        {
            RunHistoryUI ui = EnsureInstance();
            if (ui == null) return;
            ui.RefreshRuns();
            ui.selectedRunIndex = 0;
            ui.listScroll = Vector2.zero;
            ui.detailScroll = Vector2.zero;
            ui.pendingClearConfirm = false;
            ui.isReplayingEnding = false;
            ui.isOpen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public static void OpenEndingPresentationForRun(RunRecord record)
        {
            RunHistoryUI ui = EnsureInstance();
            if (ui == null || record == null) return;
            ui.replaySession.Setup(record, startAtSlideshow: true, isLiveMap7: false);
            ui.isReplayingEnding = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (record.isVictory)
                GameAudioManager.PlayEndingWinSequence(record.endingNumber);
            else
                GameAudioManager.PlayGameOverLoseSequence(isTimeout: false);
        }

        public static void CloseHistory()
        {
            if (Instance == null) return;
            bool wasReplaying = Instance.isReplayingEnding;
            Instance.isOpen = false;
            Instance.isReplayingEnding = false;
            Instance.pendingClearConfirm = false;
            if (wasReplaying) GameAudioManager.StopResultBgm(0.20f);
        }

        private void RefreshRuns()
        {
            cachedRuns = RunHistoryManager.GetAllRuns();
            if (cachedRuns == null) cachedRuns = new List<RunRecord>();
            if (selectedRunIndex >= cachedRuns.Count)
            {
                selectedRunIndex = Mathf.Max(0, cachedRuns.Count - 1);
            }
        }

        private void Update()
        {
            if (isReplayingEnding || isOpen)
            {
                if (InputCompat.GetKeyDown(KeyCode.Escape))
                {
                    if (isReplayingEnding)
                    {
                        isReplayingEnding = false;
                    }
                    else
                    {
                        isOpen = false;
                        pendingClearConfirm = false;
                    }
                    GameAudioManager.PlayUiClose();
                }
            }
        }

        private static void EnsureStyles()
        {
            if (s_titleStyle != null) return;

            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 16
            };
            s_titleStyle.normal.textColor = GameHudTheme.AccentCyan;

            s_subStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Normal,
                fontSize = 10
            };
            s_subStyle.normal.textColor = GameHudTheme.TextMuted;

            s_secStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };
            s_secStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_itemTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true
            };

            s_itemSubStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Normal,
                fontSize = 10
            };
            s_itemSubStyle.normal.textColor = new Color(0.76f, 0.84f, 0.92f, 1f);

            s_labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };
            s_labelStyle.normal.textColor = new Color(0.84f, 0.90f, 0.96f, 1f);

            s_valStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };

            s_btnStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 11
            };
            s_btnStyle.normal.textColor = Color.white;

            s_cardTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = 15,
                wordWrap = true
            };
        }

        private void OnGUI()
        {
            EnsureStyles();
            GUI.depth = -350;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            // 1. Đang trình chiếu lại Ending từ Lịch sử / Menu chính
            if (isReplayingEnding)
            {
                replaySession.Draw(
                    vW,
                    vH,
                    "",
                    Color.white,
                    onOpenHistory: () =>
                    {
                        isReplayingEnding = false;
                        GameAudioManager.StopResultBgm(0.20f);
                        OpenHistory();
                    },
                    onReturnMenuOrClose: () =>
                    {
                        isReplayingEnding = false;
                        GameAudioManager.StopResultBgm(0.20f);
                    },
                    onReplayMap7: null
                );
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            // 2. Bảng Lịch Sử Các Màn Đã Đánh (Modal)
            if (isOpen)
            {
                DrawHistoryModal(vW, vH);
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            // 3. Menu Chính sau khi hoàn thành game hoặc nút mở nhanh Lịch sử ở Login Menu
            if (IsLoginOrMenuScene())
            {
                if (RunHistoryManager.JustFinishedGameForMainMenu)
                {
                    DrawPostGameMainMenuHub(vW, vH);
                }
                else if (RunHistoryManager.HasAnyHistory() || RunHistoryManager.HasCompletedGame())
                {
                    DrawLoginCornerHistoryTriggers(vW, vH);
                }
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawLoginCornerHistoryTriggers(float vW, float vH)
        {
            int count = RunHistoryManager.GetAllRuns().Count;
            int unlocked = RunHistoryManager.GetUnlockedEndingNumbers().Count;

            float bx = vW - 236f;
            float by = 14f;
            Color prevBg = GUI.backgroundColor;

            Rect histCard = new Rect(bx, by, 224f, 34f);
            GameHudTheme.DrawCard(histCard, GameHudTheme.AccentCyan, 0.92f);
            GUI.backgroundColor = new Color(0.14f, 0.42f, 0.68f, 0.96f);
            if (GUI.Button(new Rect(bx + 6f, by + 4f, 212f, 26f), $"📜 Lịch Sử Các Màn Đã Đánh ({count})", s_btnStyle))
            {
                GameAudioManager.PlayUiOpen();
                OpenHistory();
            }

            RunRecord latestVic = RunHistoryManager.GetLatestVictoryRun();
            if (latestVic != null)
            {
                Rect endCard = new Rect(bx, by + 40f, 224f, 34f);
                GameHudTheme.DrawCard(endCard, GameHudTheme.AccentAmber, 0.92f);
                GUI.backgroundColor = new Color(0.68f, 0.48f, 0.14f, 0.96f);
                if (GUI.Button(new Rect(bx + 6f, by + 44f, 212f, 26f), $"🏆 Bộ Sưu Tập Ending ({unlocked}/4)", s_btnStyle))
                {
                    GameAudioManager.PlayUiOpen();
                    OpenEndingPresentationForRun(latestVic);
                }
            }

            GUI.backgroundColor = prevBg;
        }

        private void DrawPostGameMainMenuHub(float vW, float vH)
        {
            GUI.color = new Color(0.02f, 0.04f, 0.08f, 0.72f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float mw = Mathf.Min(650f, vW - 28f);
            float mh = Mathf.Min(452f, vH - 24f);
            float mx = (vW - mw) * 0.5f;
            float my = (vH - mh) * 0.5f;

            GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), GameHudTheme.AccentAmber, 0.97f);

            string userDisplay = (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn && AuthManager.Instance.CurrentUser != null)
                ? AuthManager.Instance.CurrentUser.username
                : "Người Chơi";

            s_cardTitleStyle.normal.textColor = GameHudTheme.AccentAmber;
            GUI.Label(new Rect(mx + 16f, my + 12f, mw - 32f, 26f), "PROJECT SHRINK — MENU CHÍNH", s_cardTitleStyle);

            s_subStyle.alignment = TextAnchor.MiddleCenter;
            s_subStyle.normal.textColor = GameHudTheme.AccentCyan;
            GUI.Label(new Rect(mx + 16f, my + 38f, mw - 32f, 18f), $"Chào mừng {userDisplay} trở lại!  •  Chế độ tra cứu Ending & Lịch Sử Chiến Dịch", s_subStyle);
            s_subStyle.alignment = TextAnchor.MiddleLeft;

            // Khung Bộ sưu tập 4 Ending đã mở khóa
            HashSet<int> unlocked = RunHistoryManager.GetUnlockedEndingNumbers();
            float colBoxY = my + 66f;
            float colBoxH = 148f;
            Rect colRect = new Rect(mx + 18f, colBoxY, mw - 36f, colBoxH);
            GameHudTheme.DrawCard(colRect, GameHudTheme.AccentCyan, 0.85f);

            GUI.Label(new Rect(colRect.x + 12f, colRect.y + 8f, colRect.width - 24f, 20f),
                $"🏆 BỘ SƯU TẬP 4 ENDING ĐÃ MỞ KHÓA ({unlocked.Count} / 4)", s_secStyle);

            float cardGap = 8f;
            float miniW = (colRect.width - 24f - cardGap * 3f) / 4f;
            float miniH = 104f;
            float miniY = colRect.y + 34f;
            Color prevBg = GUI.backgroundColor;

            for (int e = 1; e <= 4; e++)
            {
                float miniX = colRect.x + 12f + (e - 1) * (miniW + cardGap);
                bool hasUnlocked = unlocked.Contains(e);
                EndingPresentationData ed = EndingCatalog.GetPresentationData(e);

                Rect mRect = new Rect(miniX, miniY, miniW, miniH);
                GameHudTheme.DrawCard(mRect, hasUnlocked ? ed.primaryAccent : new Color(0.28f, 0.34f, 0.42f, 0.8f), 0.90f);

                Texture2D art = EndingArtworkFactory.GetArtwork(e);
                if (art != null)
                {
                    GUI.color = hasUnlocked ? Color.white : new Color(0.25f, 0.28f, 0.34f, 0.55f);
                    GUI.DrawTexture(new Rect(miniX + 6f, miniY + 6f, miniW - 12f, 52f), art, ScaleMode.StretchToFill);
                    GUI.color = Color.white;
                }

                s_itemTitleStyle.normal.textColor = hasUnlocked ? ed.primaryAccent : GameHudTheme.TextMuted;
                GUI.Label(new Rect(miniX + 6f, miniY + 60f, miniW - 12f, 22f),
                    hasUnlocked ? $"✔ Ending {e}" : $"🔒 Ending {e}", s_itemTitleStyle);

                if (hasUnlocked)
                {
                    GUI.backgroundColor = new Color(ed.primaryAccent.r * 0.7f, ed.primaryAccent.g * 0.7f, ed.primaryAccent.b * 0.7f, 1f);
                    if (GUI.Button(new Rect(miniX + 6f, miniY + miniH - 24f, miniW - 12f, 19f), "Xem Trình Chiếu", s_btnStyle))
                    {
                        RunRecord matching = FindLatestRunByEnding(e);
                        if (matching == null)
                        {
                            matching = new RunRecord
                            {
                                endingNumber = e,
                                endingId = ed.endingId,
                                endingTitle = ed.title,
                                endingSubtitle = ed.subtitle,
                                isVictory = true,
                                rankGrade = "—",
                                mapStats = new List<MapRunStat>(),
                                usedItems = new List<UsedItemStat>()
                            };
                        }
                        GameAudioManager.PlayUiOpen();
                        OpenEndingPresentationForRun(matching);
                    }
                }
                else
                {
                    s_itemSubStyle.normal.textColor = GameHudTheme.TextMuted;
                    GUI.Label(new Rect(miniX + 6f, miniY + miniH - 22f, miniW - 12f, 18f), "Chưa đạt được", s_itemSubStyle);
                }
            }

            // Các nút Menu Chính
            RefreshRuns();
            RunRecord latestVictory = RunHistoryManager.GetLatestVictoryRun();
            float btnAreaY = colBoxY + colBoxH + 18f;
            float bigBtnW = mw - 120f;
            float bigBtnX = mx + 60f;

            GUI.backgroundColor = new Color(0.14f, 0.76f, 0.48f, 1f);
            if (GUI.Button(new Rect(bigBtnX, btnAreaY, bigBtnW, 40f), "▶ CHƠI MỚI (BẮT ĐẦU LẠI TỪ MAP 1)", s_btnStyle))
            {
                GameAudioManager.PlayClick();
                StartNewGameFromMenu();
            }

            GUI.backgroundColor = new Color(0.24f, 0.54f, 0.88f, 1f);
            if (GUI.Button(new Rect(bigBtnX, btnAreaY + 48f, bigBtnW, 38f), $"📜 LỊCH SỬ CÁC MÀN ĐÃ ĐÁNH ({cachedRuns.Count} LƯỢT CHƠI)", s_btnStyle))
            {
                GameAudioManager.PlayUiOpen();
                OpenHistory();
            }

            GUI.backgroundColor = latestVictory != null ? new Color(0.84f, 0.62f, 0.18f, 1f) : new Color(0.24f, 0.28f, 0.34f, 0.75f);
            GUI.enabled = latestVictory != null;
            if (GUI.Button(new Rect(bigBtnX, btnAreaY + 94f, bigBtnW, 36f), "🏆 XEM LẠI ENDING GẦN NHẤT", s_btnStyle))
            {
                GameAudioManager.PlayUiOpen();
                OpenEndingPresentationForRun(latestVictory);
            }
            GUI.enabled = true;

            GUI.backgroundColor = new Color(0.46f, 0.28f, 0.34f, 1f);
            if (GUI.Button(new Rect(bigBtnX, btnAreaY + 138f, bigBtnW, 34f), "🔄 Quay Lại Màn Hình Đăng Nhập / Đổi Tài Khoản", s_btnStyle))
            {
                GameAudioManager.PlayClick();
                ReturnToLoginFormFromHub();
            }

            GUI.backgroundColor = prevBg;
        }

        private RunRecord FindLatestRunByEnding(int endingNumber)
        {
            RefreshRuns();
            for (int i = 0; i < cachedRuns.Count; i++)
            {
                if (cachedRuns[i] != null && cachedRuns[i].endingNumber == endingNumber)
                    return cachedRuns[i];
            }
            return null;
        }

        private void StartNewGameFromMenu()
        {
            GameAudioManager.StopResultBgm(0.15f);
            RunHistoryManager.JustFinishedGameForMainMenu = false;
            RunHistoryManager.ResetActiveRun();
            ProjectShrink.Campaign.Campaign7MapManager.ResetCampaignProgressForNewRun();
            ProjectShrink.Gameplay.CheckpointManager.ClearAllCheckpoints();
            PlayerHealth.ResetRunPoisonState();

            string[] questPrefsToReset =
            {
                "PS_MAP1_QUEST_COMPLETED",
                "QUEST_MAP2_MS_ROOM2_CRAFT_TORCH",
                "QUEST_MAP2_MS_ROOM2_CLEAR_BEETLES",
                "QUEST_MAP2_MS_ROOM2_STOP_FAN",
                "QUEST_MAP2_MS_ROOM2_ENTER_MAP3",
                "QUEST_MAIN_MAP3_COMPLETED",
                "PS_MAP6_QUEST_COMPLETED",
                "PS_MAP7_QUEST_COMPLETED",
                "PS_USB_COLLECTED",
                "PS_USED_ANTIDOTE_GIANT"
            };
            for (int i = 0; i < questPrefsToReset.Length; i++)
            {
                if (PlayerPrefs.HasKey(questPrefsToReset[i]))
                    PlayerPrefs.DeleteKey(questPrefsToReset[i]);
            }
            PlayerPrefs.Save();

            LoginUIController loginCtrl = FindAnyObjectByType<LoginUIController>();
            if (loginCtrl != null && AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
            {
                loginCtrl.StartCampaignFromMainMenu();
                return;
            }

            if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
            {
                SceneManager.LoadScene("SampleScene");
            }
            else
            {
                // Nếu chưa đăng nhập, đưa về form Login để đăng nhập vào Map 1
                ReturnToLoginFormFromHub();
            }
        }

        private void ReturnToLoginFormFromHub()
        {
            GameAudioManager.StopResultBgm(0.15f);
            RunHistoryManager.JustFinishedGameForMainMenu = false;
            if (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn)
            {
                AuthManager.Instance.Logout();
            }
            LoginUIController loginCtrl = FindAnyObjectByType<LoginUIController>();
            if (loginCtrl != null)
            {
                loginCtrl.ShowLoginFormFromMainMenu();
            }
        }

        private void DrawHistoryModal(float vW, float vH)
        {
            GUI.color = new Color(0.01f, 0.03f, 0.06f, 0.86f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float mw = Mathf.Min(780f, vW - 24f);
            float mh = Mathf.Min(492f, vH - 20f);
            float mx = (vW - mw) * 0.5f;
            float my = (vH - mh) * 0.5f;

            GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), GameHudTheme.AccentCyan, 0.98f);

            // Header
            GUI.Label(new Rect(mx + 16f, my + 10f, mw - 240f, 26f), "📜 LỊCH SỬ CÁC MÀN ĐÃ ĐÁNH (RUN HISTORY)", s_titleStyle);
            GUI.Label(new Rect(mx + 16f, my + 34f, mw - 240f, 18f),
                $"Tổng số lượt đã lưu: {cachedRuns.Count} lượt  •  Bấm vào từng lượt để xem thời gian từng Map & Vật phẩm đã dùng", s_subStyle);

            Color prevBg = GUI.backgroundColor;

            // Nút Xóa Lịch Sử (có xác nhận)
            if (cachedRuns.Count > 0)
            {
                if (!pendingClearConfirm)
                {
                    GUI.backgroundColor = new Color(0.54f, 0.24f, 0.28f, 1f);
                    if (GUI.Button(new Rect(mx + mw - 216f, my + 14f, 108f, 28f), "🗑 Xóa Lịch Sử", s_btnStyle))
                    {
                        pendingClearConfirm = true;
                        GameAudioManager.PlayClick();
                    }
                }
                else
                {
                    GUI.backgroundColor = new Color(0.86f, 0.20f, 0.26f, 1f);
                    if (GUI.Button(new Rect(mx + mw - 260f, my + 14f, 96f, 28f), "✔ Xác Nhận Xóa", s_btnStyle))
                    {
                        RunHistoryManager.ClearHistory();
                        RefreshRuns();
                        pendingClearConfirm = false;
                        GameAudioManager.PlayClick();
                    }
                    GUI.backgroundColor = new Color(0.32f, 0.38f, 0.46f, 1f);
                    if (GUI.Button(new Rect(mx + mw - 160f, my + 14f, 54f, 28f), "Hủy", s_btnStyle))
                    {
                        pendingClearConfirm = false;
                    }
                }
            }

            GUI.backgroundColor = new Color(0.84f, 0.24f, 0.30f, 1f);
            if (GUI.Button(new Rect(mx + mw - 100f, my + 14f, 84f, 28f), "✖ Đóng", s_btnStyle))
            {
                CloseHistory();
                GameAudioManager.PlayUiClose();
                GUI.backgroundColor = prevBg;
                return;
            }
            GUI.backgroundColor = prevBg;

            // Body: Left list + Right detail
            float bodyY = my + 60f;
            float bodyH = mh - 74f;
            float leftW = 248f;
            float rightX = mx + 16f + leftW + 10f;
            float rightW = mw - 32f - leftW - 10f;

            Rect leftBox = new Rect(mx + 16f, bodyY, leftW, bodyH);
            Rect rightBox = new Rect(rightX, bodyY, rightW, bodyH);
            GameHudTheme.DrawCard(leftBox, new Color(0.24f, 0.44f, 0.62f, 0.8f), 0.90f);
            GameHudTheme.DrawCard(rightBox, new Color(0.24f, 0.44f, 0.62f, 0.8f), 0.92f);

            if (cachedRuns.Count == 0)
            {
                s_itemTitleStyle.normal.textColor = GameHudTheme.TextMuted;
                GUI.Label(new Rect(leftBox.x + 12f, leftBox.y + 18f, leftBox.width - 24f, 54f),
                    "Chưa có lượt chơi nào được lưu.\nHãy hoàn thành Map 7 hoặc kết thúc một lượt chơi để ghi nhận lịch sử!", s_itemTitleStyle);
                return;
            }

            // Cột trái: Danh sách các lượt chơi
            float rowH = 62f;
            listScroll = GUI.BeginScrollView(
                new Rect(leftBox.x + 6f, leftBox.y + 6f, leftBox.width - 12f, leftBox.height - 12f),
                listScroll,
                new Rect(0f, 0f, leftBox.width - 28f, Mathf.Max(bodyH - 16f, cachedRuns.Count * (rowH + 6f)))
            );

            for (int i = 0; i < cachedRuns.Count; i++)
            {
                RunRecord r = cachedRuns[i];
                if (r == null) continue;
                EndingPresentationData ed = EndingCatalog.GetPresentationData(r.endingNumber);
                bool isSel = (i == selectedRunIndex);
                float ry = i * (rowH + 6f);
                Rect rowRect = new Rect(2f, ry, leftBox.width - 32f, rowH);

                GameHudTheme.DrawCard(rowRect, isSel ? ed.primaryAccent : new Color(0.24f, 0.30f, 0.38f, 0.7f), isSel ? 0.96f : 0.78f);

                if (GUI.Button(rowRect, GUIContent.none, GUIStyle.none))
                {
                    selectedRunIndex = i;
                    detailScroll = Vector2.zero;
                    GameAudioManager.PlayClick();
                }

                string head = r.isVictory ? $"🏆 Ending {r.endingNumber}: {ed.endingId.Replace("ENDING_", "")}" : "☠ GAME OVER (ĐỘC 100%)";
                s_itemTitleStyle.normal.textColor = isSel ? ed.primaryAccent : Color.white;
                GUI.Label(new Rect(rowRect.x + 10f, rowRect.y + 5f, rowRect.width - 16f, 18f), head, s_itemTitleStyle);

                s_itemSubStyle.normal.textColor = new Color(0.78f, 0.86f, 0.94f, 1f);
                GUI.Label(new Rect(rowRect.x + 10f, rowRect.y + 23f, rowRect.width - 16f, 16f),
                    $"🕒 {r.endedAtDisplay}  •  ⏱ {RunHistoryManager.FormatDuration(r.totalDurationSeconds)}", s_itemSubStyle);
                GUI.Label(new Rect(rowRect.x + 10f, rowRect.y + 40f, rowRect.width - 16f, 16f),
                    $"☠ Độc: {Mathf.RoundToInt(r.finalPoisonPercent)}%  •  💀 Chết: {r.deathCount}  •  Hạng: {r.rankGrade}", s_itemSubStyle);
            }

            GUI.EndScrollView();

            // Cột phải: Chi tiết lượt chơi được chọn
            selectedRunIndex = Mathf.Clamp(selectedRunIndex, 0, cachedRuns.Count - 1);
            RunRecord sel = cachedRuns[selectedRunIndex];
            if (sel != null)
            {
                DrawRunDetailPanel(rightBox, sel);
            }
        }

        private void DrawRunDetailPanel(Rect box, RunRecord run)
        {
            EndingPresentationData ed = EndingCatalog.GetPresentationData(run.endingNumber);

            float innerW = box.width - 28f;
            int mapRows = (run.mapStats != null && run.mapStats.Count > 0) ? run.mapStats.Count : 7;
            int itemRows = (run.usedItems != null && run.usedItems.Count > 0) ? Mathf.CeilToInt(run.usedItems.Count / 2f) : 1;
            float totalContentH = 264f + mapRows * 21f + itemRows * 21f + 36f;

            detailScroll = GUI.BeginScrollView(
                new Rect(box.x + 6f, box.y + 6f, box.width - 12f, box.height - 12f),
                detailScroll,
                new Rect(0f, 0f, innerW - 14f, totalContentH)
            );

            float rw = innerW - 18f;
            float y = 4f;

            // Top Banner: Artwork + Ending title + Replay button
            float artW = 190f;
            float artH = 88f;
            Texture2D art = EndingArtworkFactory.GetArtwork(run.endingNumber);
            if (art != null)
            {
                GUI.DrawTexture(new Rect(4f, y, artW, artH), art, ScaleMode.StretchToFill);
            }

            float infoX = 4f + artW + 12f;
            float infoW = rw - artW - 12f;
            s_itemTitleStyle.normal.textColor = ed.primaryAccent;
            GUI.Label(new Rect(infoX, y, infoW, 22f), ed.title, s_itemTitleStyle);

            s_itemSubStyle.normal.textColor = ed.secondaryAccent;
            GUI.Label(new Rect(infoX, y + 22f, infoW, 30f), ed.subtitle, s_itemSubStyle);

            Color prevBg = GUI.backgroundColor;
            if (run.isVictory)
            {
                GUI.backgroundColor = new Color(ed.primaryAccent.r * 0.72f, ed.primaryAccent.g * 0.72f, ed.primaryAccent.b * 0.72f, 1f);
                if (GUI.Button(new Rect(infoX, y + 56f, Mathf.Min(210f, infoW), 28f), "🎬 Xem Trình Chiếu Ending Này", s_btnStyle))
                {
                    GameAudioManager.PlayUiOpen();
                    OpenEndingPresentationForRun(run);
                }
            }
            else
            {
                GUI.backgroundColor = new Color(0.68f, 0.20f, 0.34f, 0.9f);
                if (GUI.Button(new Rect(infoX, y + 56f, Mathf.Min(210f, infoW), 28f), "📖 Xem Tóm Tắt Kết Thúc", s_btnStyle))
                {
                    GameAudioManager.PlayUiOpen();
                    OpenEndingPresentationForRun(run);
                }
            }
            GUI.backgroundColor = prevBg;

            y += artH + 12f;

            // Section 1: Tổng quan lượt chơi
            s_secStyle.normal.textColor = ed.primaryAccent;
            GUI.Label(new Rect(4f, y, rw, 20f), "I. THÔNG TIN CHUNG CỦA LƯỢT CHƠI", s_secStyle);
            y += 22f;

            DrawDetailRow(4f, y, rw, "👤 Tài khoản / Thời điểm kết thúc:", $"{run.accountName}  •  {run.endedAtDisplay}", Color.white); y += 20f;
            DrawDetailRow(4f, y, rw, "⏱️ Tổng thời gian chiến dịch:", RunHistoryManager.FormatDuration(run.totalDurationSeconds), ed.secondaryAccent); y += 20f;
            DrawDetailRow(4f, y, rw, "💀 Số lần chết / Mức độc cuối / Mạng:", $"{run.deathCount} lần chết  •  {Mathf.RoundToInt(run.finalPoisonPercent)}% Độc  •  {run.remainingLives}/3 Mạng", ed.primaryAccent); y += 20f;
            DrawDetailRow(4f, y, rw, "💾 USB Dữ Liệu / Thuốc Hóa Lớn:", $"{(run.hasResearchUsb ? "Có USB (1/1)" : "Không USB")}  •  {(run.usedGiantAntidote ? "Đã uống Hóa Lớn" : "Chưa uống Hóa Lớn")}", Color.white); y += 20f;
            DrawDetailRow(4f, y, rw, "🏅 Xếp hạng lượt chơi:", run.rankGrade, new Color(0.45f, 1f, 0.68f)); y += 26f;

            // Section 2: Thời gian từng Map 1 -> 7
            s_secStyle.normal.textColor = ed.primaryAccent;
            GUI.Label(new Rect(4f, y, rw, 20f), "II. THỜI GIAN HOÀN THÀNH TỪNG MAP (MAP 1 → MAP 7)", s_secStyle);
            y += 22f;

            if (run.mapStats != null)
            {
                for (int i = 0; i < run.mapStats.Count; i++)
                {
                    MapRunStat m = run.mapStats[i];
                    string st = m.completed ? "✔ Hoàn thành" : (m.visited ? "● Đã đi qua" : "— Chưa vào");
                    Color stCol = m.completed ? new Color(0.42f, 0.96f, 0.64f) : (m.visited ? new Color(1f, 0.88f, 0.45f) : GameHudTheme.TextMuted);
                    string right = $"{st}  •  {RunHistoryManager.FormatDuration(m.timeSpentSeconds)}" + (m.deathsInMap > 0 ? $"  •  💀 {m.deathsInMap}" : "");
                    DrawDetailRow(8f, y, rw - 8f, m.mapDisplayName, right, stCol);
                    y += 21f;
                }
            }

            y += 8f;

            // Section 3: Danh sách vật phẩm đã sử dụng
            s_secStyle.normal.textColor = ed.primaryAccent;
            GUI.Label(new Rect(4f, y, rw, 20f), "III. DANH SÁCH VẬT PHẨM ĐÃ SỬ DỤNG", s_secStyle);
            y += 22f;

            if (run.usedItems == null || run.usedItems.Count == 0)
            {
                s_itemSubStyle.normal.textColor = GameHudTheme.TextMuted;
                GUI.Label(new Rect(8f, y, rw, 20f), "Không có vật phẩm nào được sử dụng trong lượt chơi này.", s_itemSubStyle);
            }
            else
            {
                float colW = (rw - 16f) * 0.5f;
                for (int i = 0; i < run.usedItems.Count; i++)
                {
                    UsedItemStat it = run.usedItems[i];
                    int col = i % 2;
                    int row = i / 2;
                    DrawDetailRow(8f + col * (colW + 8f), y + row * 21f, colW, $"• {it.itemName}", $"x{it.useCount}", new Color(0.68f, 0.94f, 1f));
                }
            }

            GUI.EndScrollView();
        }

        private static void DrawDetailRow(float x, float y, float w, string label, string val, Color valueColor)
        {
            s_labelStyle.normal.textColor = new Color(0.84f, 0.90f, 0.96f, 1f);
            GUI.Label(new Rect(x, y, w * 0.56f, 19f), label, s_labelStyle);
            s_valStyle.normal.textColor = valueColor;
            GUI.Label(new Rect(x + w * 0.42f, y, w * 0.58f, 19f), val, s_valStyle);
        }
    }
}
