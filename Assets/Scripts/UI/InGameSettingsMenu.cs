using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using ProjectShrink.Shop;

namespace ProjectShrink.UI
{
    /// <summary>
    /// Menu Cài Đặt Trong Game (In-Game Settings Menu - Bắt buộc):
    /// - Mở bằng phím [F10], nút [⚙ Cài Đặt] góc dưới trái hoặc phím [Esc] khi không có popup khác đang mở.
    /// - Tab 1 (Âm Thanh): Mute, Âm lượng Tổng (Master), Nhạc Nền (BGM), Hiệu Ứng (SFX) + Nghe thử SFX.
    /// - Tab 2 (Đồ Họa): Chất lượng (Thấp / Trung Bình / Cao), Toàn màn hình, VSync, Giới hạn FPS, Độ sáng môi trường.
    /// - Tab 3 (Điều Khiển & Tài Khoản): Độ nhạy xoay/nhìn, Bảng phím tắt, Thông tin tài khoản, Lưu Cloud, Đăng xuất về Login, Thoát Game.
    /// </summary>
    public class InGameSettingsMenu : MonoBehaviour
    {
        public static InGameSettingsMenu Instance { get; private set; }
        public static bool IsMenuOpen => Instance != null && Instance.isOpen;

        private enum SettingsTab { Audio = 0, Graphics = 1, ControlsAndAccount = 2 }
        private enum ConfirmAction { None = 0, Logout = 1, Quit = 2 }

        private const string PREFS_QUALITY_TIER = "PS_GFX_QUALITY_TIER"; // 0=Low, 1=Medium, 2=High
        private const string PREFS_FULLSCREEN = "PS_GFX_FULLSCREEN";
        private const string PREFS_VSYNC = "PS_GFX_VSYNC";
        private const string PREFS_FPS_CAP = "PS_GFX_FPS_CAP"; // 30, 60, 120, -1
        private const string PREFS_BRIGHTNESS = "PS_GFX_BRIGHTNESS";
        private const string PREFS_MOUSE_SENS = "PS_CTRL_MOUSE_SENS";

        private bool isOpen = false;
        private SettingsTab activeTab = SettingsTab.Audio;
        private ConfirmAction pendingConfirm = ConfirmAction.None;

        private bool wasAnyOtherUiLockedLastFrame = false;
        private float savedTimeScaleBeforePause = 1f;
        private bool hasSavedTimeScale = false;
        private bool isSavingCloud = false;
        private string cloudStatusMsg = "";

        // Audio cached UI state
        private bool muted;
        private float masterVol = 1.0f;
        private float bgmVol = 0.65f;
        private float sfxVol = 0.90f;

        // Graphics cached UI state
        private int qualityTier = 1; // 0=Thấp, 1=Trung Bình, 2=Cao
        private bool isFullscreen = true;
        private bool vsyncEnabled = false;
        private int targetFps = 60;
        private float brightnessBoost = 1.0f;
        private Color baseSceneAmbient = new Color(0.28f, 0.30f, 0.34f, 1f);
        private bool capturedSceneAmbient = false;

        // Controls
        private float mouseSensitivity = 1.0f;
        private Vector2 hotkeysScroll = Vector2.zero;

        // Cached GUIStyles
        private static GUIStyle s_titleStyle;
        private static GUIStyle s_subStyle;
        private static GUIStyle s_secHeaderStyle;
        private static GUIStyle s_labelStyle;
        private static GUIStyle s_valStyle;
        private static GUIStyle s_btnStyle;
        private static GUIStyle s_dangerBtnStyle;
        private static GUIStyle s_mutedStyle;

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

        public static InGameSettingsMenu EnsureInstance()
        {
            if (Instance != null) return Instance;
            if (!Application.isPlaying) return null;

            InGameSettingsMenu existing = FindAnyObjectByType<InGameSettingsMenu>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            GameObject go = new GameObject("InGameSettingsMenu");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<InGameSettingsMenu>();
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
            LoadAllPreferencesAndApply();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                RestoreTimeScaleIfPaused();
                Instance = null;
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            capturedSceneAmbient = false;
            pendingConfirm = ConfirmAction.None;
            cloudStatusMsg = "";
            if (isOpen)
            {
                CloseMenu(playSound: false);
            }
            ApplySavedBrightness();
        }

        private void LoadAllPreferencesAndApply()
        {
            GameAudioManager audio = GameAudioManager.EnsureInstance();
            if (audio != null)
            {
                muted = audio.isMuted;
                masterVol = audio.masterVolume;
                bgmVol = audio.bgmVolume;
                sfxVol = audio.sfxVolume;
            }

            qualityTier = Mathf.Clamp(PlayerPrefs.GetInt(PREFS_QUALITY_TIER, 1), 0, 2);
            isFullscreen = PlayerPrefs.GetInt(PREFS_FULLSCREEN, Screen.fullScreen ? 1 : 0) == 1;
            vsyncEnabled = PlayerPrefs.GetInt(PREFS_VSYNC, 0) == 1;
            targetFps = PlayerPrefs.GetInt(PREFS_FPS_CAP, 60);
            brightnessBoost = Mathf.Clamp(PlayerPrefs.GetFloat(PREFS_BRIGHTNESS, 1.0f), 0.6f, 1.6f);
            mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(PREFS_MOUSE_SENS, 1.0f), 0.3f, 2.5f);

            ApplyGraphicsSettings(savePrefs: false);
        }

        private static bool IsLoginScene()
        {
            string s = SceneManager.GetActiveScene().name;
            return string.Equals(s, "login", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAnyOtherModalActive()
        {
            if (PlayerHealth.IsPlayerDownOrGameOver) return true;
            if (ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen) return true;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return true;
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen) return true;
            if (ShopNpcInteractable.IsAnyDialogueOpen) return true;
            if (WalletHistoryAndExchangeUI.IsWalletOpen) return true;
            if (InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) return true;
            if (PlayerController.IsInputLockedByUI) return true;
            return false;
        }

        private void Update()
        {
            if (IsLoginScene())
            {
                if (isOpen) CloseMenu(playSound: false);
                wasAnyOtherUiLockedLastFrame = false;
                return;
            }

            if (isOpen)
            {
                if (InputCompat.GetKeyDown(KeyCode.Escape) || InputCompat.GetKeyDown(KeyCode.F10))
                {
                    if (pendingConfirm != ConfirmAction.None)
                    {
                        pendingConfirm = ConfirmAction.None;
                    }
                    else
                    {
                        CloseMenu(playSound: true);
                    }
                }
                return;
            }

            bool otherLockedNow = IsAnyOtherModalActive();

            if (InputCompat.GetKeyDown(KeyCode.F10) && !otherLockedNow)
            {
                OpenMenu();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Escape) && !otherLockedNow && !wasAnyOtherUiLockedLastFrame)
            {
                OpenMenu();
            }

            wasAnyOtherUiLockedLastFrame = otherLockedNow;
        }

        public void OpenMenu()
        {
            if (IsLoginScene() || isOpen) return;

            GameAudioManager audio = GameAudioManager.EnsureInstance();
            if (audio != null)
            {
                muted = audio.isMuted;
                masterVol = audio.masterVolume;
                bgmVol = audio.bgmVolume;
                sfxVol = audio.sfxVolume;
            }

            if (!hasSavedTimeScale)
            {
                savedTimeScaleBeforePause = Time.timeScale > 0.01f ? Time.timeScale : 1f;
                hasSavedTimeScale = true;
            }
            Time.timeScale = 0f;

            isOpen = true;
            pendingConfirm = ConfirmAction.None;
            PlayerController.IsInputLockedByUI = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameAudioManager.PlayUiOpen();
        }

        public void CloseMenu(bool playSound = true)
        {
            if (!isOpen) return;

            isOpen = false;
            pendingConfirm = ConfirmAction.None;
            RestoreTimeScaleIfPaused();

            if (!IsAnyOtherModalActiveExceptLockFlag())
            {
                PlayerController.IsInputLockedByUI = false;
            }

            if (playSound)
            {
                GameAudioManager.PlayUiClose();
            }
        }

        private static bool IsAnyOtherModalActiveExceptLockFlag()
        {
            if (PlayerHealth.IsPlayerDownOrGameOver) return true;
            if (ProjectShrink.Ending.RunHistoryUI.IsHistoryOpen) return true;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return true;
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen) return true;
            if (ShopNpcInteractable.IsAnyDialogueOpen) return true;
            if (WalletHistoryAndExchangeUI.IsWalletOpen) return true;
            if (InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen)) return true;
            return false;
        }

        private void RestoreTimeScaleIfPaused()
        {
            if (hasSavedTimeScale)
            {
                Time.timeScale = savedTimeScaleBeforePause > 0.01f ? savedTimeScaleBeforePause : 1f;
                hasSavedTimeScale = false;
            }
            else if (Time.timeScale == 0f)
            {
                Time.timeScale = 1f;
            }
        }

        private void ApplyGraphicsSettings(bool savePrefs = true)
        {
            int available = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            if (available > 0)
            {
                int targetIdx = qualityTier == 0 ? 0 : (qualityTier == 2 ? available - 1 : available / 2);
                QualitySettings.SetQualityLevel(Mathf.Clamp(targetIdx, 0, available - 1), true);
            }

            if (qualityTier == 0)
            {
                QualitySettings.shadows = ShadowQuality.Disable;
                QualitySettings.antiAliasing = 0;
                QualitySettings.lodBias = 0.75f;
            }
            else if (qualityTier == 1)
            {
                QualitySettings.shadows = ShadowQuality.HardOnly;
                QualitySettings.antiAliasing = 2;
                QualitySettings.lodBias = 1.2f;
            }
            else
            {
                QualitySettings.shadows = ShadowQuality.All;
                QualitySettings.antiAliasing = 4;
                QualitySettings.lodBias = 2.0f;
            }

            QualitySettings.vSyncCount = vsyncEnabled ? 1 : 0;
            Application.targetFrameRate = targetFps;
            if (Screen.fullScreen != isFullscreen)
            {
                Screen.fullScreen = isFullscreen;
            }

            ApplySavedBrightness();

            if (savePrefs)
            {
                PlayerPrefs.SetInt(PREFS_QUALITY_TIER, qualityTier);
                PlayerPrefs.SetInt(PREFS_FULLSCREEN, isFullscreen ? 1 : 0);
                PlayerPrefs.SetInt(PREFS_VSYNC, vsyncEnabled ? 1 : 0);
                PlayerPrefs.SetInt(PREFS_FPS_CAP, targetFps);
                PlayerPrefs.SetFloat(PREFS_BRIGHTNESS, brightnessBoost);
                PlayerPrefs.Save();
            }
        }

        private void ApplySavedBrightness()
        {
            if (!capturedSceneAmbient)
            {
                baseSceneAmbient = RenderSettings.ambientLight;
                capturedSceneAmbient = true;
            }

            Color c = baseSceneAmbient * brightnessBoost;
            c.r = Mathf.Clamp(c.r, 0.08f, 0.95f);
            c.g = Mathf.Clamp(c.g, 0.08f, 0.95f);
            c.b = Mathf.Clamp(c.b, 0.08f, 0.95f);
            c.a = 1f;
            RenderSettings.ambientLight = c;
        }

        private void ApplyMouseSensitivity(bool savePrefs = true)
        {
            if (savePrefs)
            {
                PlayerPrefs.SetFloat(PREFS_MOUSE_SENS, mouseSensitivity);
                PlayerPrefs.Save();
            }
        }

        public static float GetMouseSensitivityMultiplier()
        {
            return Instance != null ? Instance.mouseSensitivity : PlayerPrefs.GetFloat(PREFS_MOUSE_SENS, 1.0f);
        }

        private void PerformLogoutToLoginScene()
        {
            CloseMenu(playSound: false);
            Time.timeScale = 1f;
            PlayerController.IsInputLockedByUI = false;
            if (AuthManager.Instance != null)
            {
                AuthManager.Instance.Logout();
            }
            SceneManager.LoadScene("login");
        }

        private void PerformQuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void TriggerCloudSave()
        {
            if (isSavingCloud) return;
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                cloudStatusMsg = "⚠️ Bạn đang chơi Offline (chưa đăng nhập tài khoản Server).";
                return;
            }
            StartCoroutine(CloudSaveRoutine());
        }

        private IEnumerator CloudSaveRoutine()
        {
            isSavingCloud = true;
            cloudStatusMsg = "Đang đồng bộ tiến trình lên Server...";

            PlayerController pc = PlayerController.Instance ?? FindAnyObjectByType<PlayerController>();
            PlayerHealth ph = PlayerHealth.Instance ?? FindAnyObjectByType<PlayerHealth>();
            Vector3 pos = pc != null ? pc.transform.position : Vector3.zero;
            float hp = ph != null ? ph.currentHealth : 100f;
            string sceneName = SceneManager.GetActiveScene().name;

            string json = $"{{\"lastCheckpoint\":\"{sceneName}\",\"playerStats\":{{\"hp\":{hp.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"stamina\":100}},\"coordinates\":{{\"x\":{pos.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"y\":{pos.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},\"z\":{pos.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}}}}}";
            byte[] body = Encoding.UTF8.GetBytes(json);

            using (UnityWebRequest req = new UnityWebRequest(ApiConfig.GAME_SAVE, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(body);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Authorization", "Bearer " + AuthManager.Instance.CurrentToken);
                req.timeout = 5;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    cloudStatusMsg = $"✅ Đã lưu tiến trình Cloud ({sceneName}) thành công!";
                }
                else
                {
                    cloudStatusMsg = "⚠️ Không thể lưu Cloud lúc này (Server đang tắt hoặc lỗi mạng).";
                }
            }
            isSavingCloud = false;
        }

        private static void EnsureStyles()
        {
            if (s_titleStyle != null) return;

            s_titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_titleStyle.normal.textColor = GameHudTheme.AccentCyan;

            s_subStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };
            s_subStyle.normal.textColor = GameHudTheme.TextMuted;

            s_secHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_secHeaderStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            s_labelStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_valStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            s_valStyle.normal.textColor = GameHudTheme.AccentEmerald;

            s_btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_btnStyle.normal.textColor = Color.white;

            s_dangerBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_dangerBtnStyle.normal.textColor = Color.white;

            s_mutedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            s_mutedStyle.normal.textColor = GameHudTheme.TextMuted;
        }

        private void OnGUI()
        {
            if (IsLoginScene()) return;
            EnsureStyles();

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            if (!isOpen)
            {
                // Nút Cài Đặt nhỏ gọn ngay cạnh nút [M] Chọn Map ở góc dưới trái (không che UI khác)
                bool otherLocked = IsAnyOtherModalActive();
                if (!otherLocked)
                {
                    Rect gearRect = new Rect(222f, vH - 36f, 128f, 26f);
                    GameHudTheme.DrawCard(gearRect, GameHudTheme.AccentCyan, 0.85f);
                    if (GUI.Button(gearRect, "⚙ Cài Đặt [F10]", GameHudTheme.PillBtnStyle))
                    {
                        OpenMenu();
                    }
                }

                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            // Nền tối che khi đang Pause & Mở Cài Đặt
            GUI.color = new Color(0.02f, 0.04f, 0.08f, 0.80f);
            GUI.DrawTexture(new Rect(0f, 0f, vW, vH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float mw = Mathf.Min(650f, vW - 28f);
            float mh = Mathf.Min(450f, vH - 24f);
            float mx = (vW - mw) * 0.5f;
            float my = (vH - mh) * 0.5f;

            GameHudTheme.DrawCard(new Rect(mx, my, mw, mh), GameHudTheme.AccentCyan, 0.97f);

            // Header
            GUI.Label(new Rect(mx + 16f, my + 10f, mw - 140f, 26f), "⚙ CÀI ĐẶT HỆ THỐNG (SETTINGS)", s_titleStyle);
            GUI.Label(new Rect(mx + 16f, my + 34f, mw - 140f, 18f), $"Map hiện tại: {SceneManager.GetActiveScene().name}  •  Game đang tạm dừng (Paused)", s_subStyle);

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.84f, 0.24f, 0.30f, 1f);
            if (GUI.Button(new Rect(mx + mw - 102f, my + 14f, 86f, 28f), "✖ Đóng", s_btnStyle))
            {
                CloseMenu(playSound: true);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }
            GUI.backgroundColor = prevBg;

            // Tabs Row
            float tabY = my + 58f;
            float tabW = (mw - 48f) / 3f;
            DrawTabButton(new Rect(mx + 16f, tabY, tabW, 28f), "🔊 Âm Thanh", SettingsTab.Audio);
            DrawTabButton(new Rect(mx + 24f + tabW, tabY, tabW, 28f), "🖥 Đồ Họa", SettingsTab.Graphics);
            DrawTabButton(new Rect(mx + 32f + tabW * 2f, tabY, tabW, 28f), "🎮 Điều Khiển & Tài Khoản", SettingsTab.ControlsAndAccount);

            // Content Area
            Rect contentRect = new Rect(mx + 16f, tabY + 36f, mw - 32f, mh - 166f);
            GameHudTheme.DrawCard(contentRect, new Color(0.20f, 0.35f, 0.50f, 0.7f), 0.75f);

            if (activeTab == SettingsTab.Audio)
            {
                DrawAudioTab(contentRect);
            }
            else if (activeTab == SettingsTab.Graphics)
            {
                DrawGraphicsTab(contentRect);
            }
            else
            {
                DrawControlsAndAccountTab(contentRect);
            }

            // Footer Actions (Resume / Save Cloud / Logout / Quit)
            DrawFooterActions(mx, my, mw, mh);

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void DrawTabButton(Rect rect, string label, SettingsTab tab)
        {
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = activeTab == tab
                ? new Color(0.14f, 0.64f, 0.86f, 1f)
                : new Color(0.16f, 0.22f, 0.30f, 1f);
            if (GUI.Button(rect, label, s_btnStyle))
            {
                activeTab = tab;
                pendingConfirm = ConfirmAction.None;
                GameAudioManager.PlayClick();
            }
            GUI.backgroundColor = prevBg;
        }

        private void DrawAudioTab(Rect area)
        {
            float x = area.x + 16f;
            float w = area.width - 32f;
            float y = area.y + 14f;

            GUI.Label(new Rect(x, y, w, 20f), "TINH CHỈNH ÂM THANH", s_secHeaderStyle);
            y += 28f;

            // Mute toggle
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = muted ? new Color(0.86f, 0.24f, 0.32f, 1f) : new Color(0.14f, 0.70f, 0.44f, 1f);
            if (GUI.Button(new Rect(x, y, 240f, 28f), muted ? "🔇 ĐANG TẮT TIẾNG (Bật lại [F8])" : "🔊 ÂM THANH ĐANG BẬT [F8]", s_btnStyle))
            {
                muted = !muted;
                GameAudioManager.EnsureInstance()?.SetMuted(muted, showToast: false);
            }

            GUI.backgroundColor = new Color(0.22f, 0.56f, 0.86f, 1f);
            if (GUI.Button(new Rect(x + 252f, y, 112f, 28f), "🔔 Thử SFX", s_btnStyle))
            {
                GameAudioManager.PlayTestSfx();
            }

            GUI.backgroundColor = new Color(0.46f, 0.38f, 0.82f, 1f);
            if (GUI.Button(new Rect(x + 370f, y, 118f, 28f), "🎵 Thử Nhạc Nền", s_btnStyle))
            {
                GameAudioManager.PlayTestBgmSample();
            }

            GUI.backgroundColor = new Color(0.32f, 0.38f, 0.46f, 1f);
            if (GUI.Button(new Rect(x + w - 102f, y, 102f, 28f), "↺ Mặc định", s_btnStyle))
            {
                muted = false;
                masterVol = 1.0f;
                bgmVol = 0.65f;
                sfxVol = 0.90f;
                var a = GameAudioManager.EnsureInstance();
                if (a != null)
                {
                    a.SetMuted(false);
                    a.SetMasterVolume(masterVol);
                    a.SetBgmVolume(bgmVol);
                    a.SetSfxVolume(sfxVol);
                }
                GameAudioManager.PlayTestSfx();
            }
            GUI.backgroundColor = prevBg;
            y += 42f;

            // Master Volume
            GUI.Label(new Rect(x, y, 220f, 22f), "Âm lượng Tổng (Master):", s_labelStyle);
            GUI.Label(new Rect(x + w - 70f, y, 70f, 22f), $"{Mathf.RoundToInt(masterVol * 100f)}%", s_valStyle);
            float nextMaster = GUI.HorizontalSlider(new Rect(x + 225f, y + 4f, w - 305f, 18f), masterVol, 0f, 1f);
            if (Mathf.Abs(nextMaster - masterVol) > 0.005f)
            {
                masterVol = nextMaster;
                GameAudioManager.EnsureInstance()?.SetMasterVolume(masterVol);
            }
            y += 38f;

            // BGM Volume
            GUI.Label(new Rect(x, y, 220f, 22f), "Âm lượng Nhạc nền (BGM):", s_labelStyle);
            GUI.Label(new Rect(x + w - 70f, y, 70f, 22f), $"{Mathf.RoundToInt(bgmVol * 100f)}%", s_valStyle);
            float nextBgm = GUI.HorizontalSlider(new Rect(x + 225f, y + 4f, w - 305f, 18f), bgmVol, 0f, 1f);
            if (Mathf.Abs(nextBgm - bgmVol) > 0.005f)
            {
                bgmVol = nextBgm;
                GameAudioManager.EnsureInstance()?.SetBgmVolume(bgmVol);
            }
            y += 38f;

            // SFX Volume
            GUI.Label(new Rect(x, y, 220f, 22f), "Âm lượng Hiệu ứng (SFX):", s_labelStyle);
            GUI.Label(new Rect(x + w - 70f, y, 70f, 22f), $"{Mathf.RoundToInt(sfxVol * 100f)}%", s_valStyle);
            float nextSfx = GUI.HorizontalSlider(new Rect(x + 225f, y + 4f, w - 305f, 18f), sfxVol, 0f, 1f);
            if (Mathf.Abs(nextSfx - sfxVol) > 0.005f)
            {
                sfxVol = nextSfx;
                GameAudioManager.EnsureInstance()?.SetSfxVolume(sfxVol);
            }
            y += 42f;

            GUI.Label(new Rect(x, y, w, 34f),
                "💡 Mọi kênh BGM (Nhạc nền / Ending / Lose) & SFX (Nhảy / Checkpoint / Độc / Thuốc / USB) đồng bộ tức thì và giữ nguyên qua 7 Map.",
                s_mutedStyle);
        }

        private void DrawGraphicsTab(Rect area)
        {
            float x = area.x + 16f;
            float w = area.width - 32f;
            float y = area.y + 14f;

            GUI.Label(new Rect(x, y, w, 20f), "CẤU HÌNH ĐỒ HỌA & HIỂN THỊ", s_secHeaderStyle);
            y += 28f;

            // Quality Preset
            GUI.Label(new Rect(x, y, 175f, 26f), "Chất lượng Đồ họa:", s_labelStyle);
            string[] qLabels = { "Thấp (Mượt nhẹ)", "Trung Bình", "Cao (Sắc nét)" };
            float qBtnW = (w - 185f) / 3f;
            Color prevBg = GUI.backgroundColor;
            for (int i = 0; i < 3; i++)
            {
                GUI.backgroundColor = qualityTier == i ? new Color(0.14f, 0.74f, 0.50f, 1f) : new Color(0.20f, 0.26f, 0.34f, 1f);
                if (GUI.Button(new Rect(x + 180f + i * (qBtnW + 4f), y, qBtnW - 2f, 26f), qLabels[i], s_btnStyle))
                {
                    qualityTier = i;
                    ApplyGraphicsSettings(savePrefs: true);
                    GameAudioManager.PlayClick();
                }
            }
            y += 38f;

            // Fullscreen & VSync toggles
            GUI.Label(new Rect(x, y, 175f, 26f), "Chế độ Màn hình:", s_labelStyle);
            GUI.backgroundColor = isFullscreen ? new Color(0.18f, 0.62f, 0.88f, 1f) : new Color(0.24f, 0.30f, 0.38f, 1f);
            if (GUI.Button(new Rect(x + 180f, y, 180f, 26f), isFullscreen ? "🖥 Toàn màn hình (Fullscreen)" : "🗗 Cửa sổ (Windowed)", s_btnStyle))
            {
                isFullscreen = !isFullscreen;
                ApplyGraphicsSettings(savePrefs: true);
                GameAudioManager.PlayClick();
            }

            GUI.backgroundColor = vsyncEnabled ? new Color(0.18f, 0.72f, 0.48f, 1f) : new Color(0.24f, 0.30f, 0.38f, 1f);
            if (GUI.Button(new Rect(x + 370f, y, w - 370f, 26f), vsyncEnabled ? "VSync: BẬT" : "VSync: TẮT", s_btnStyle))
            {
                vsyncEnabled = !vsyncEnabled;
                ApplyGraphicsSettings(savePrefs: true);
                GameAudioManager.PlayClick();
            }
            y += 38f;

            // FPS Cap
            GUI.Label(new Rect(x, y, 175f, 26f), "Giới hạn FPS:", s_labelStyle);
            int[] fpsOpts = { 30, 60, 120, -1 };
            string[] fpsNames = { "30 FPS", "60 FPS", "120 FPS", "Không giới hạn" };
            float fBtnW = (w - 185f) / 4f;
            for (int i = 0; i < fpsOpts.Length; i++)
            {
                GUI.backgroundColor = targetFps == fpsOpts[i] ? new Color(0.18f, 0.66f, 0.88f, 1f) : new Color(0.20f, 0.26f, 0.34f, 1f);
                if (GUI.Button(new Rect(x + 180f + i * (fBtnW + 2f), y, fBtnW - 2f, 26f), fpsNames[i], s_btnStyle))
                {
                    targetFps = fpsOpts[i];
                    ApplyGraphicsSettings(savePrefs: true);
                    GameAudioManager.PlayClick();
                }
            }
            GUI.backgroundColor = prevBg;
            y += 40f;

            // Brightness
            GUI.Label(new Rect(x, y, 180f, 22f), "Độ sáng Môi trường:", s_labelStyle);
            GUI.Label(new Rect(x + w - 70f, y, 70f, 22f), $"{Mathf.RoundToInt(brightnessBoost * 100f)}%", s_valStyle);
            float nextBright = GUI.HorizontalSlider(new Rect(x + 185f, y + 4f, w - 265f, 18f), brightnessBoost, 0.6f, 1.6f);
            if (Mathf.Abs(nextBright - brightnessBoost) > 0.01f)
            {
                brightnessBoost = nextBright;
                ApplyGraphicsSettings(savePrefs: true);
            }
            y += 36f;

            GUI.Label(new Rect(x, y, w, 28f),
                $"Độ phân giải hiện tại: {Screen.width} x {Screen.height}  •  Mức đồ họa: {qLabels[qualityTier]}",
                s_mutedStyle);
        }

        private void DrawControlsAndAccountTab(Rect area)
        {
            float x = area.x + 16f;
            float w = area.width - 32f;
            float y = area.y + 12f;

            // Account box
            string userStr = (AuthManager.Instance != null && AuthManager.Instance.IsLoggedIn && AuthManager.Instance.CurrentUser != null)
                ? $"{AuthManager.Instance.CurrentUser.username} ({AuthManager.Instance.CurrentUser.role})"
                : "Khách (Chơi Offline)";

            GUI.Label(new Rect(x, y, w, 20f), $"TÀI KHOẢN: {userStr}   |   🪙 {PlayerHealth.Coins:N0} Xu   •   👑 {PlayerHealth.Gold:N0} Đồng Vàng", s_secHeaderStyle);
            y += 22f;
            GUI.Label(new Rect(x, y, w, 18f), ProjectShrink.Config.ServerSystemMonitor.GetCompactHealthSummary(), s_mutedStyle);
            y += 22f;

            // Mouse sensitivity
            GUI.Label(new Rect(x, y, 210f, 22f), "Độ nhạy điều khiển (Sensitivity):", s_labelStyle);
            GUI.Label(new Rect(x + w - 70f, y, 70f, 22f), $"{mouseSensitivity:F2}x", s_valStyle);
            float nextSens = GUI.HorizontalSlider(new Rect(x + 215f, y + 4f, w - 295f, 18f), mouseSensitivity, 0.3f, 2.5f);
            if (Mathf.Abs(nextSens - mouseSensitivity) > 0.01f)
            {
                mouseSensitivity = nextSens;
                ApplyMouseSensitivity(savePrefs: true);
            }
            y += 30f;

            // Hotkeys quick sheet
            GUI.Label(new Rect(x, y, w, 20f), "BẢNG PHÍM TẮT TRONG GAME:", s_secHeaderStyle);
            y += 22f;

            Rect listView = new Rect(x, y, w, area.yMax - y - 28f);
            hotkeysScroll = GUI.BeginScrollView(listView, hotkeysScroll, new Rect(0f, 0f, w - 20f, 145f));
            GUI.Label(new Rect(4f, 0f, w - 28f, 140f),
                "• [A / D / W / S] hoặc [Mũi tên]: Di chuyển nhân vật   |   [Space]: Nhảy   |   [Shift]: Lướt né\n" +
                "• [J] hoặc [Chuột Trái]: Tấn công cận chiến   |   [E]: Nhặt đồ / Thoại NPC Shop / Giải đố\n" +
                "• [B / Tab]: Mở Túi đồ   |   [C]: Bàn chế tạo 3x3   |   [K]: Mở Ví Quy Đổi Vàng ↔ Xu & Lịch sử\n" +
                "• [H]: Dùng nhanh Ống Tiêm (+HP)   |   [V]: Dùng nhanh Huyết Thanh Giải Độc\n" +
                "• [O]: Bật/tắt bảng Nhiệm vụ chính   |   [P]: Bật/tắt bảng Nhiệm vụ mở rộng từ Web   |   [M]: Chọn Map 1–7\n" +
                "• [F8]: Tắt/Bật nhanh Âm thanh   |   [F10] hoặc [Esc]: Mở/Đóng Menu Cài đặt",
                s_mutedStyle);
            GUI.EndScrollView();

            if (!string.IsNullOrEmpty(cloudStatusMsg))
            {
                GUI.Label(new Rect(x, area.yMax - 24f, w, 20f), cloudStatusMsg, s_valStyle);
            }
        }

        private void DrawFooterActions(float mx, float my, float mw, float mh)
        {
            float fy = my + mh - 52f;
            Color prevBg = GUI.backgroundColor;

            if (pendingConfirm != ConfirmAction.None)
            {
                string prompt = pendingConfirm == ConfirmAction.Logout
                    ? "Xác nhận Đăng xuất và quay về màn hình Login?"
                    : "Xác nhận Thoát trò chơi ngay bây giờ?";
                GUI.Label(new Rect(mx + 16f, fy + 4f, mw - 270f, 30f), prompt, s_secHeaderStyle);

                GUI.backgroundColor = new Color(0.86f, 0.22f, 0.28f, 1f);
                if (GUI.Button(new Rect(mx + mw - 244f, fy, 112f, 34f), "✔ Đồng ý", s_dangerBtnStyle))
                {
                    if (pendingConfirm == ConfirmAction.Logout) PerformLogoutToLoginScene();
                    else PerformQuitGame();
                }

                GUI.backgroundColor = new Color(0.30f, 0.36f, 0.44f, 1f);
                if (GUI.Button(new Rect(mx + mw - 124f, fy, 108f, 34f), "Hủy bỏ", s_btnStyle))
                {
                    pendingConfirm = ConfirmAction.None;
                }

                GUI.backgroundColor = prevBg;
                return;
            }

            float btnW = (mw - 56f) / 4f;

            GUI.backgroundColor = new Color(0.14f, 0.74f, 0.48f, 1f);
            if (GUI.Button(new Rect(mx + 16f, fy, btnW, 34f), "▶ Tiếp tục", s_btnStyle))
            {
                CloseMenu(playSound: true);
            }

            GUI.backgroundColor = new Color(0.18f, 0.54f, 0.86f, 1f);
            if (GUI.Button(new Rect(mx + 24f + btnW, fy, btnW, 34f), isSavingCloud ? "Đang lưu..." : "☁ Lưu Cloud", s_btnStyle))
            {
                activeTab = SettingsTab.ControlsAndAccount;
                TriggerCloudSave();
            }

            GUI.backgroundColor = new Color(0.86f, 0.56f, 0.14f, 1f);
            if (GUI.Button(new Rect(mx + 32f + btnW * 2f, fy, btnW, 34f), "🔄 Đăng xuất", s_btnStyle))
            {
                pendingConfirm = ConfirmAction.Logout;
                GameAudioManager.PlayClick();
            }

            GUI.backgroundColor = new Color(0.82f, 0.22f, 0.28f, 1f);
            if (GUI.Button(new Rect(mx + 40f + btnW * 3f, fy, btnW, 34f), "⏻ Thoát Game", s_dangerBtnStyle))
            {
                pendingConfirm = ConfirmAction.Quit;
                GameAudioManager.PlayClick();
            }

            GUI.backgroundColor = prevBg;
        }
    }
}
