using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectShrink.Audio;

/// <summary>
/// Hệ thống Quản Lý Âm Thanh Toàn Cục (GameAudioManager):
/// - NRO/0  (0.wav)  : Nhặt đồ thường (PlayItemPickup, PlayCluePickup)
/// - NRO/6  (6.wav)  : Đấm / Đánh cận chiến (PlayAttackSwing, PlayFlyingKick, PlayEnemyAttack)
/// - NRO/24 (24.wav) : Mở Tab (PlayUiOpen)
/// - NRO/25 (25.wav) : Tắt Tab (PlayUiClose)
/// - NRO/23 (23.wav) : Click đồ & Làm nhiệm vụ (PlayClick, PlayMissionComplete, Chế tạo, Giải đố)
/// - Jump / Land     : Âm nhảy gọn sắc nét + tiếp đất êm (AudioFeedbackLibrary, thay thế NRO/26.wav dài/chói)
/// - Cơ chế mới      : Checkpoint, Báo động Độc / Mất mạng, Uống Thuốc Giải Độc & Hóa Lớn, Nhặt USB cốt lõi
/// - Win / Lose      : SFX + Nhạc nền riêng cho 4 Ending & Lose (100% Độc / 3 Mạng / Hết giờ), chống chồng âm khi chuyển cảnh
/// - Phím tắt [F8]   : Bật / Tắt nhanh toàn bộ âm thanh (Mute / Unmute).
/// </summary>
public class GameAudioManager : MonoBehaviour
{
    public static GameAudioManager Instance { get; private set; }

    private const string PREFS_MUTED = "PS_AUDIO_MUTED";
    private const string PREFS_MASTER_VOL = "PS_AUDIO_MASTER_VOL";
    private const string PREFS_BGM_VOL = "PS_AUDIO_BGM_VOL";
    private const string PREFS_SFX_VOL = "PS_AUDIO_SFX_VOL";

    // --- Ánh xạ chuẩn từ Game_NRO_DragonBoy ---
    private const string CLIP_ITEM_PICKUP_0 = "Audio/NRO/0";   // 0  = Nhặt đồ
    private const string CLIP_PUNCH_6       = "Audio/NRO/6";   // 6  = Đấm / Tấn công
    private const string CLIP_TAB_OPEN_24   = "Audio/NRO/24";  // 24 = Mở Tab
    private const string CLIP_TAB_CLOSE_25  = "Audio/NRO/25";  // 25 = Tắt Tab
    private const string CLIP_ITEM_CLICK_23 = "Audio/NRO/23";  // 23 = Click đồ / Làm nhiệm vụ

    // --- Di chuyển & Trạng thái nhân vật ---
    private const string CLIP_DASH_4        = "Audio/NRO/4";   // Lướt né đòn
    private const string CLIP_HURT_7        = "Audio/NRO/7";   // Bị đánh mất máu
    private const string CLIP_STEP_8        = "Audio/NRO/8";   // Bước chân di chuyển
    private const string CLIP_HEAL_9        = "Audio/NRO/9";   // Dùng ống tiêm hồi máu
    private const string CLIP_ENEMY_DIE_11  = "Audio/NRO/11";  // Quái bị hạ gục
    private const string CLIP_LASER_15      = "Audio/NRO/15";  // Chạm tia Laser
    private const string CLIP_FIRE_19       = "Audio/NRO/19";  // Đốt cháy kén nhện
    private const string CLIP_ERROR_BUMP    = "Audio/Samples/bump"; // Báo lỗi thao tác nhẹ

    [Header("Cấu Hình Âm Lượng")]
    [Range(0f, 1f)] public float masterVolume = 1.0f;
    [Range(0f, 1f)] public float bgmVolume = 0.65f;
    [Range(0f, 1f)] public float sfxVolume = 0.90f;
    public bool isMuted = false;

    private AudioSource bgmSource;
    private AudioSource stingerSource;
    private AudioSource uiSource;
    private AudioSource pickupSource;
    private AudioSource footstepSource;
    private AudioSource jumpSource;
    private AudioSource sfxSource;

    private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>(32);
    private readonly HashSet<int> hookedButtonIds = new HashSet<int>();

    private Coroutine bgmTransitionCoroutine;
    private float bgmChannelScale = 0.65f;
    private float bgmFadeMultiplier = 1.0f;
    private bool isPlayingResultBgm = false;

    private int lastUiSoundFrame = -10;
    private float lastPickupTime = -10f;
    private float lastActionSfxTime = -10f;
    private float lastJumpTime = -10f;
    private float lastLandTime = -10f;
    private float lastHurtTime = -10f;
    private float lastPoisonAlertTime = -10f;
    private float lastEnemyAttackTime = -10f;
    private float lastMissionClickTime = -10f;
    private float lastLaserZapTime = -10f;
    private float listenerCheckTimer = 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        EnsureInstance();
    }

    public static GameAudioManager EnsureInstance()
    {
        if (Instance != null) return Instance;
        if (!Application.isPlaying) return null;

        GameObject go = new GameObject("GameAudioManager");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GameAudioManager>();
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

        isMuted = PlayerPrefs.GetInt(PREFS_MUTED, 0) == 1;
        masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PREFS_MASTER_VOL, 1.0f));
        bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PREFS_BGM_VOL, 0.65f));
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PREFS_SFX_VOL, 0.90f));
        AudioListener.volume = isMuted ? 0f : masterVolume;

        CreateAudioChannels();
        PreloadCoreClips();
        EnsureSingleAudioListener();
        HookSceneUiButtons();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void CreateAudioChannels()
    {
        bgmSource = CreateSource("BGM_Channel", volume: bgmVolume * bgmChannelScale);
        bgmSource.loop = true;
        bgmSource.ignoreListenerPause = true;

        stingerSource = CreateSource("Result_And_Event_SFX_Channel", volume: sfxVolume);
        stingerSource.ignoreListenerPause = true;

        uiSource = CreateSource("UI_Tab_Channel", volume: 0.92f * sfxVolume);
        uiSource.ignoreListenerPause = true;

        pickupSource = CreateSource("Pickup_Channel", volume: 0.95f * sfxVolume);
        pickupSource.ignoreListenerPause = true;

        footstepSource = CreateSource("Footstep_Channel", volume: 0.45f * sfxVolume);

        jumpSource = CreateSource("Jump_SFX_Channel", volume: 0.72f * sfxVolume);

        sfxSource = CreateSource("Action_SFX_Channel", volume: sfxVolume);
        ApplyAllChannelVolumes();
    }

    private AudioSource CreateSource(string childName, float volume)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        AudioSource src = child.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0f;
        src.volume = volume;
        return src;
    }

    private AudioClip GetClip(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return null;
        if (clipCache.TryGetValue(resourcePath, out AudioClip cached))
            return cached;

        AudioClip loaded = Resources.Load<AudioClip>(resourcePath);
        clipCache[resourcePath] = loaded;
        return loaded;
    }

    private void PreloadCoreClips()
    {
        GetClip(CLIP_ITEM_PICKUP_0);
        GetClip(CLIP_PUNCH_6);
        GetClip(CLIP_TAB_OPEN_24);
        GetClip(CLIP_TAB_CLOSE_25);
        GetClip(CLIP_ITEM_CLICK_23);
        GetClip(CLIP_STEP_8);
        GetClip(CLIP_DASH_4);
        GetClip(CLIP_HURT_7);
        GetClip(CLIP_HEAL_9);
        GetClip(CLIP_ENEMY_DIE_11);

        // Nạp trước thư viện nhảy & âm thanh cơ chế mới (không chờ khựng frame đầu)
        AudioFeedbackLibrary.GetJumpClip();
        AudioFeedbackLibrary.GetLandClip();
        AudioFeedbackLibrary.GetCheckpointClip();
        AudioFeedbackLibrary.GetPoisonAlertClip();
        AudioFeedbackLibrary.GetLifeLostAlarmClip();
        AudioFeedbackLibrary.GetDrinkAntidoteClip();
        AudioFeedbackLibrary.GetGiantAntidoteGrowClip();
        AudioFeedbackLibrary.GetUsbPickupClip();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureSingleAudioListener();
        HookSceneUiButtons();

        // Khi nạp vào màn chơi mới (hoặc quay lại Login sau thoát game), ngắt nhạc Win/Lose cũ để không chồng âm
        if (scene.IsValid())
        {
            string sName = scene.name ?? "";
            bool isMenuScene = sName.Equals("login", System.StringComparison.OrdinalIgnoreCase)
                            || sName.Equals("MainMenu", System.StringComparison.OrdinalIgnoreCase);

            if (!isMenuScene && isPlayingResultBgm)
            {
                StopResultBgmInternal(0f);
            }
        }
    }

    private void EnsureSingleAudioListener()
    {
        AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
        Camera mainCam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();

        AudioListener preferred = null;
        if (mainCam != null)
        {
            preferred = mainCam.GetComponent<AudioListener>();
            if (preferred == null)
            {
                preferred = mainCam.gameObject.AddComponent<AudioListener>();
            }
            preferred.enabled = true;
        }
        else if (listeners != null && listeners.Length > 0)
        {
            preferred = listeners[0];
            preferred.enabled = true;
        }
        else
        {
            preferred = gameObject.GetComponent<AudioListener>();
            if (preferred == null) preferred = gameObject.AddComponent<AudioListener>();
            preferred.enabled = true;
        }

        if (listeners != null)
        {
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i] != preferred)
                {
                    listeners[i].enabled = false;
                }
            }
        }

        AudioListener selfListener = gameObject.GetComponent<AudioListener>();
        if (selfListener != null && selfListener != preferred)
        {
            selfListener.enabled = false;
        }
    }

    private void HookSceneUiButtons()
    {
        Button[] buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (buttons == null) return;

        for (int i = 0; i < buttons.Length; i++)
        {
            Button btn = buttons[i];
            if (btn == null) continue;
            int id = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(btn);
            if (hookedButtonIds.Add(id))
            {
                btn.onClick.AddListener(() => PlayClick());
            }
        }
    }

    private void Update()
    {
        if (InputCompat.GetKeyDown(KeyCode.F8))
        {
            ToggleMute();
        }

        listenerCheckTimer += Time.unscaledDeltaTime;
        if (listenerCheckTimer >= 1.5f)
        {
            listenerCheckTimer = 0f;
            EnsureSingleAudioListener();
        }
    }

    private void ApplyAllChannelVolumes()
    {
        AudioListener.volume = isMuted ? 0f : masterVolume;

        if (bgmSource != null)
        {
            bgmSource.mute = isMuted;
            bgmSource.volume = bgmVolume * bgmChannelScale * bgmFadeMultiplier;
        }

        if (stingerSource != null)
        {
            stingerSource.mute = isMuted;
            stingerSource.volume = sfxVolume;
        }
        if (uiSource != null)
        {
            uiSource.mute = isMuted;
            uiSource.volume = 0.92f * sfxVolume;
        }
        if (pickupSource != null)
        {
            pickupSource.mute = isMuted;
            pickupSource.volume = 0.95f * sfxVolume;
        }
        if (footstepSource != null)
        {
            footstepSource.mute = isMuted;
            footstepSource.volume = 0.45f * sfxVolume;
        }
        if (jumpSource != null)
        {
            jumpSource.mute = isMuted;
            jumpSource.volume = 0.72f * sfxVolume;
        }
        if (sfxSource != null)
        {
            sfxSource.mute = isMuted;
            sfxSource.volume = sfxVolume;
        }

        // Đồng bộ cho mọi AudioSource nhạc nền loop bên ngoài (nếu có)
        AudioSource[] allSources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        if (allSources != null)
        {
            for (int i = 0; i < allSources.Length; i++)
            {
                AudioSource s = allSources[i];
                if (s == null || IsManagedChannel(s)) continue;
                if (s.loop)
                {
                    s.mute = isMuted;
                    s.volume = bgmVolume * 0.55f;
                }
            }
        }
    }

    private bool IsManagedChannel(AudioSource s)
    {
        return s == bgmSource
            || s == stingerSource
            || s == uiSource
            || s == pickupSource
            || s == footstepSource
            || s == jumpSource
            || s == sfxSource;
    }

    public void ToggleMute()
    {
        SetMuted(!isMuted, showToast: true);
    }

    public void SetMuted(bool muted, bool showToast = false)
    {
        isMuted = muted;
        ApplyAllChannelVolumes();
        PlayerPrefs.SetInt(PREFS_MUTED, isMuted ? 1 : 0);
        PlayerPrefs.Save();
        if (showToast)
        {
            ItemPickup.ShowToast(isMuted
                ? "🔇 Đã TẮT âm thanh (Bấm [F8] để bật lại)"
                : "🔊 Đã BẬT âm thanh (Bấm [F8] để tắt)");
        }
    }

    public void SetMasterVolume(float volume)
    {
        masterVolume = Mathf.Clamp01(volume);
        ApplyAllChannelVolumes();
        PlayerPrefs.SetFloat(PREFS_MASTER_VOL, masterVolume);
        PlayerPrefs.Save();
    }

    public void SetBgmVolume(float volume)
    {
        bgmVolume = Mathf.Clamp01(volume);
        ApplyAllChannelVolumes();
        PlayerPrefs.SetFloat(PREFS_BGM_VOL, bgmVolume);
        PlayerPrefs.Save();
    }

    public void SetSfxVolume(float volume)
    {
        sfxVolume = Mathf.Clamp01(volume);
        ApplyAllChannelVolumes();
        PlayerPrefs.SetFloat(PREFS_SFX_VOL, sfxVolume);
        PlayerPrefs.Save();
    }

    public static void PlayTestSfx()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;
        AudioClip clip = AudioFeedbackLibrary.GetCheckpointClip()
            ?? mgr.GetClip(CLIP_ITEM_PICKUP_0)
            ?? mgr.GetClip(CLIP_ITEM_CLICK_23);
        if (clip != null)
        {
            mgr.uiSource.PlayOneShot(clip, Mathf.Max(0.20f, mgr.sfxVolume));
        }
    }

    public static void PlayTestBgmSample()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.bgmSource == null) return;
        if (mgr.bgmSource.isPlaying && mgr.bgmSource.clip != null)
        {
            mgr.ApplyAllChannelVolumes();
            return;
        }
        AudioClip sample = AudioFeedbackLibrary.GetEndingWinBgm(1) ?? Map7AudioHelper.GetReactorAmbientClip();
        if (sample != null)
        {
            mgr.StartBgmInternal(sample, channelScale: 0.55f, delaySec: 0f, fadeInSec: 0.25f, markAsResultBgm: false);
        }
    }

    private void PlaySingleActionClip(string clipPath, float volumeScale = 1.0f)
    {
        if (isMuted || sfxSource == null) return;
        AudioClip clip = GetClip(clipPath);
        if (clip == null) return;

        lastActionSfxTime = Time.unscaledTime;
        sfxSource.pitch = 1.0f;
        sfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale * sfxVolume));
    }

    private void PlayStingerClip(AudioClip clip, float volumeScale = 1.0f, float pitch = 1.0f)
    {
        if (isMuted || clip == null) return;
        AudioSource target = stingerSource != null ? stingerSource : sfxSource;
        if (target == null) return;

        target.pitch = Mathf.Clamp(pitch, 0.6f, 1.5f);
        target.PlayOneShot(clip, Mathf.Clamp01(volumeScale * sfxVolume));
    }

    // =========================================================================
    // 1. GIAO DIỆN: 24 = MỞ TAB, 25 = TẮT TAB, 23 = CLICK ĐỒ
    // =========================================================================
    public static void PlayUiOpen()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        AudioClip clip = mgr.GetClip(CLIP_TAB_OPEN_24);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.uiSource.pitch = 1.0f;
        mgr.uiSource.PlayOneShot(clip, Mathf.Clamp01(0.95f * mgr.sfxVolume));
    }

    public static void PlayUiClose()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        AudioClip clip = mgr.GetClip(CLIP_TAB_CLOSE_25);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.uiSource.pitch = 1.0f;
        mgr.uiSource.PlayOneShot(clip, Mathf.Clamp01(0.95f * mgr.sfxVolume));
    }

    public static void PlayClick(float pitch = 1.0f)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;
        if (Time.frameCount == mgr.lastUiSoundFrame) return;

        AudioClip clip = mgr.GetClip(CLIP_ITEM_CLICK_23);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.uiSource.pitch = 1.0f;
        mgr.uiSource.PlayOneShot(clip, Mathf.Clamp01(0.92f * mgr.sfxVolume));
    }

    // =========================================================================
    // 2. DI CHUYỂN, NHẢY (ĐÃ SỬA GỌN & SẮC NÉT), TIẾP ĐẤT, LƯỚT NÉ
    // =========================================================================
    public static void PlayFootstep(bool isRunning)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.footstepSource == null) return;

        // Nhường cho âm thanh đấm / nhảy / lướt vừa phát để không bị chồng âm
        if (Time.unscaledTime - mgr.lastActionSfxTime < 0.22f) return;
        if (Time.unscaledTime - mgr.lastJumpTime < 0.24f) return;

        AudioClip clip = mgr.GetClip(CLIP_STEP_8);
        if (clip == null) return;

        mgr.footstepSource.pitch = 1.0f;
        mgr.footstepSource.PlayOneShot(clip, Mathf.Clamp01((isRunning ? 0.50f : 0.40f) * mgr.sfxVolume));
    }

    /// <summary>
    /// Âm thanh nhảy mới: gọn 0.17s, sắc nét và không bị dài/chói như NRO/26.wav,
    /// tự điều chỉnh cao độ theo trạng thái Hóa Lớn của nhân vật.
    /// </summary>
    public static void PlayJump(bool isGiantRestored = false)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.jumpSource == null) return;
        if (Time.unscaledTime - mgr.lastJumpTime < 0.14f) return;

        AudioClip clip = AudioFeedbackLibrary.GetJumpClip();
        if (clip == null) return;

        mgr.lastJumpTime = Time.unscaledTime;
        mgr.lastActionSfxTime = Time.unscaledTime;
        mgr.jumpSource.Stop();
        mgr.jumpSource.clip = clip;
        mgr.jumpSource.pitch = isGiantRestored ? 0.86f : 1.02f;
        mgr.jumpSource.volume = Mathf.Clamp01(0.75f * mgr.sfxVolume);
        mgr.jumpSource.Play();
    }

    public static void PlayLand(float impactSpeed = 1f, bool isGiantRestored = false)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.jumpSource == null) return;
        if (Time.unscaledTime - mgr.lastLandTime < 0.18f) return;

        AudioClip clip = AudioFeedbackLibrary.GetLandClip();
        if (clip == null) return;

        mgr.lastLandTime = Time.unscaledTime;
        float strength = Mathf.Clamp(impactSpeed / 2.2f, 0.35f, 0.85f);
        mgr.jumpSource.pitch = isGiantRestored ? 0.82f : 1.0f;
        mgr.jumpSource.PlayOneShot(clip, Mathf.Clamp01(strength * 0.55f * mgr.sfxVolume));
    }

    public static void PlayDodge()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.PlaySingleActionClip(CLIP_DASH_4, 0.65f);
    }

    public static void PlayDodgeSuccess()
    {
        // Không phát chồng lần 2 khi né thành công vì lúc bấm Shift đã phát PlayDodge()
    }

    public static void PlayLadderStep()
    {
        PlayFootstep(false);
    }

    // =========================================================================
    // 3. ĐẤM / ĐÁNH CẬN CHIẾN: 6 = ĐẤM
    // =========================================================================
    public static void PlayAttackSwing(bool spearEquipped, bool hammerEquipped, bool isKickOrHeavy)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlaySingleActionClip(CLIP_PUNCH_6, 0.90f);
    }

    public static void PlayFlyingKick()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlaySingleActionClip(CLIP_PUNCH_6, 0.95f);
    }

    public static void PlayAttackHitEnemy(bool isHeavyOrWeapon)
    {
        // Giữ 1 cú đấm phát đúng 1 tiếng 6.wav
    }

    // =========================================================================
    // 4. SÁT THƯƠNG, CHECKPOINT, BÁO ĐỘNG ĐỘC / MẤT MẠNG, THUỐC GIẢI ĐỘC & HÓA LỚN
    // =========================================================================
    public static void PlayPlayerHurt(bool isCriticalLowHp)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        if (Time.unscaledTime - mgr.lastHurtTime < 0.28f) return;
        if (Time.unscaledTime - mgr.lastLaserZapTime < 0.28f) return;

        mgr.lastHurtTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_HURT_7, 0.85f);
    }

    public static void PlayPlayerEmergencyRevive()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.PlaySingleActionClip(CLIP_HEAL_9, 0.85f);
    }

    /// <summary>SFX chạm / kích hoạt lưu điểm Checkpoint.</summary>
    public static void PlayCheckpointActivated()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetCheckpointClip(), 0.90f, 1.0f);
    }

    /// <summary>SFX báo động sinh học khi nhân vật dính thêm độc (cao độ tăng theo % Độc).</summary>
    public static void PlayPoisonWarningAlert(float currentPoisonPercent = 50f)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastPoisonAlertTime < 0.35f) return;

        mgr.lastPoisonAlertTime = Time.unscaledTime;
        float pitch = Mathf.Lerp(0.95f, 1.24f, Mathf.Clamp01(currentPoisonPercent / 100f));
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetPoisonAlertClip(), 0.88f, pitch);
    }

    /// <summary>SFX báo động mất mạng khi gục xuống và chuyển sang chờ [R] hồi sinh.</summary>
    public static void PlayLifeLostAlarm(int remainingLives = 1)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        mgr.lastHurtTime = Time.unscaledTime;
        mgr.lastPoisonAlertTime = Time.unscaledTime;
        float pitch = remainingLives <= 1 ? 1.08f : 1.0f;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetLifeLostAlarmClip(), 0.95f, pitch);
    }

    /// <summary>SFX uống Huyết Thanh Giải Độc thường (-25% độc).</summary>
    public static void PlayDrinkAntidote(bool isGiantAntidote = false)
    {
        if (isGiantAntidote)
        {
            PlayDrinkGiantAntidoteAndGrow();
            return;
        }
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetDrinkAntidoteClip(), 0.92f, 1.0f);
    }

    /// <summary>SFX uống Thuốc Giải Độc Hóa Lớn + hiệu ứng Hóa Lớn cơ thể (đồng bộ 1.15s).</summary>
    public static void PlayDrinkGiantAntidoteAndGrow()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetGiantAntidoteGrowClip(), 0.98f, 1.0f);
    }

    /// <summary>SFX riêng khi nhặt item USB Dữ Liệu Nghiên Cứu cốt lõi.</summary>
    public static void PlayResearchUsbPickup()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.lastPickupTime = Time.unscaledTime;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetUsbPickupClip(), 0.96f, 1.0f);
    }

    public static void PlayEnemyAlert(bool isBoss = false) { }

    public static void PlayEnemyAttack(bool isBoss = false)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastEnemyAttackTime < 0.22f) return;

        mgr.lastEnemyAttackTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_PUNCH_6, isBoss ? 0.88f : 0.78f);
    }

    public static void PlayWebShoot() { }
    public static void PlayBossRoar() { }
    public static void PlayBossSlam() { }

    public static void PlayEnemyDeath(bool isBoss)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.PlaySingleActionClip(CLIP_ENEMY_DIE_11, 0.82f);
    }

    // =========================================================================
    // 5. NHẶT ĐỒ: 0 = NHẶT ĐỒ THƯỜNG
    // =========================================================================
    public static void PlayItemPickup()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.pickupSource == null) return;

        AudioClip clip = mgr.GetClip(CLIP_ITEM_PICKUP_0);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.lastPickupTime = Time.unscaledTime;
        mgr.pickupSource.pitch = 1.0f;
        mgr.pickupSource.PlayOneShot(clip, Mathf.Clamp01(0.95f * mgr.sfxVolume));
    }

    public static void PlayCluePickup()
    {
        PlayItemPickup();
    }

    public static void PlayLootDrop() { }

    public static void PlayItemDiscard()
    {
        PlayClick();
    }

    public static void PlayHeal()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlaySingleActionClip(CLIP_HEAL_9, 0.90f);
    }

    public static void PlayCraftSuccess()
    {
        PlayItemPickup();
    }

    public static void PlayCraftSlotPlace()
    {
        PlayClick();
    }

    public static void PlayEquip(bool isTorch, bool equippedOn)
    {
        PlayClick();
    }

    public static void PlayPlaceLadder()
    {
        PlayClick();
    }

    // =========================================================================
    // 6. LÀM NHIỆM VỤ, GIẢI ĐỐ, CHỐNG CHỒNG ÂM & HỆ THỐNG WIN / LOSE
    // =========================================================================
    public static void PlayMissionComplete()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        if (Time.unscaledTime - mgr.lastPickupTime < 0.45f) return;
        if (Time.unscaledTime - mgr.lastMissionClickTime < 0.30f) return;

        mgr.lastMissionClickTime = Time.unscaledTime;
        PlayClick();
    }

    public static void PlayPuzzleStep(float pitch = 1.0f) { PlayClick(); }
    public static void PlayPuzzleSuccess() { PlayClick(); }

    public static void PlayPuzzleError()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.frameCount == mgr.lastUiSoundFrame) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlaySingleActionClip(CLIP_ERROR_BUMP, 0.75f);
    }

    public static void PlayFireBurn(bool bigExplosion = false)
    {
        if (bigExplosion)
        {
            GameAudioManager mgr = EnsureInstance();
            if (mgr == null) return;
            mgr.lastUiSoundFrame = Time.frameCount;
            mgr.PlaySingleActionClip(CLIP_FIRE_19, 0.72f);
        }
        else
        {
            PlayClick();
        }
    }

    public static void PlayLaserZap()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastLaserZapTime < 0.30f) return;

        mgr.lastLaserZapTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_LASER_15, 0.72f);
    }

    public static void PlayFanStop() { PlayClick(); }
    public static void PlayCentrifugeStart() { PlayClick(); }

    public static void PlayObjectiveDamaged()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastHurtTime < 0.30f) return;
        mgr.lastHurtTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_HURT_7, 0.70f);
    }

    /// <summary>Phát SFX chiến thắng gọn khi hoàn thành từng Map (Map 2–6).</summary>
    public static void PlayMapVictory()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.PlayStingerClip(AudioFeedbackLibrary.GetMapVictorySfx(), 0.90f, 1.0f);
    }

    /// <summary>Phát SFX + nhạc Lose khi hết giờ hoặc thất bại phòng thủ.</summary>
    public static void PlayDefeat(bool isTimeout = true)
    {
        PlayGameOverLoseSequence(isTimeout);
    }

    /// <summary>Phát SFX từ Clip bất kỳ qua kênh Action/Stinger tuân thủ Âm lượng Setting.</summary>
    public static void PlayCustomSfxClip(AudioClip clip, float volumeScale = 0.9f)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || clip == null) return;
        mgr.PlayStingerClip(clip, volumeScale, 1.0f);
    }

    /// <summary>Phát nhạc nền gameplay (Map 7, Boss...) qua kênh BGM chuẩn hóa Setting.</summary>
    public static void PlayGameplayBgm(AudioClip clip, float channelScale = 0.50f, float fadeSec = 0.45f)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || clip == null) return;
        mgr.StartBgmInternal(clip, channelScale, delaySec: 0f, fadeInSec: fadeSec, markAsResultBgm: false);
    }

    /// <summary>
    /// Dừng toàn bộ nhạc nền và SFX gameplay đang phát (kể cả các AudioSource gắn trên room/quái/bẫy)
    /// để chuyển cảnh sang Ending / Lose hoàn toàn sạch, không bị chồng âm.
    /// </summary>
    public static void StopAllGameplayAudioForResult()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        if (mgr.bgmTransitionCoroutine != null)
        {
            mgr.StopCoroutine(mgr.bgmTransitionCoroutine);
            mgr.bgmTransitionCoroutine = null;
        }

        if (mgr.bgmSource != null) mgr.bgmSource.Stop();
        if (mgr.sfxSource != null) mgr.sfxSource.Stop();
        if (mgr.footstepSource != null) mgr.footstepSource.Stop();
        if (mgr.jumpSource != null) mgr.jumpSource.Stop();

        // Dừng toàn bộ AudioSource đang phát trong Scene hiện tại (nhạc Map 7, laser, quạt, quái...)
        AudioSource[] allSources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        if (allSources != null)
        {
            for (int i = 0; i < allSources.Length; i++)
            {
                AudioSource s = allSources[i];
                if (s == null || mgr.IsManagedChannel(s)) continue;
                if (s.isPlaying) s.Stop();
            }
        }
    }

    /// <summary>
    /// Kích hoạt luồng Âm thanh Chiến Thắng (Win) riêng theo từng nhánh Ending 1–4:
    /// Ngắt nhạc gameplay -> Phát Win SFX -> Nối mượt nhạc nền Ending lặp tuần hoàn.
    /// </summary>
    public static void PlayEndingWinSequence(int endingNumber)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        StopAllGameplayAudioForResult();

        AudioClip winSfx = AudioFeedbackLibrary.GetEndingWinSfx(endingNumber);
        AudioClip winBgm = AudioFeedbackLibrary.GetEndingWinBgm(endingNumber);

        float stingerLeadSec = winSfx != null ? Mathf.Clamp(winSfx.length * 0.55f, 1.2f, 2.2f) : 0.2f;
        mgr.PlayStingerClip(winSfx, 0.96f, 1.0f);
        mgr.StartBgmInternal(winBgm, channelScale: 0.60f, delaySec: stingerLeadSec, fadeInSec: 0.85f, markAsResultBgm: true);
    }

    /// <summary>
    /// Kích hoạt luồng Âm thanh Thất Bại (Lose - hết 3 mạng / 100% Độc / Hết giờ):
    /// Ngắt nhạc gameplay -> Phát Lose SFX -> Nối mượt nhạc nền Game Over lặp tuần hoàn.
    /// </summary>
    public static void PlayGameOverLoseSequence(bool isTimeout = false)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        StopAllGameplayAudioForResult();

        AudioClip loseSfx = AudioFeedbackLibrary.GetLoseSfx(isTimeout);
        AudioClip loseBgm = AudioFeedbackLibrary.GetLoseBgm();

        float stingerLeadSec = loseSfx != null ? Mathf.Clamp(loseSfx.length * 0.58f, 1.1f, 1.8f) : 0.2f;
        mgr.PlayStingerClip(loseSfx, 0.96f, 1.0f);
        mgr.StartBgmInternal(loseBgm, channelScale: 0.55f, delaySec: stingerLeadSec, fadeInSec: 0.90f, markAsResultBgm: true);
    }

    public static void StopResultBgm(float fadeOutSec = 0f)
    {
        if (Instance == null) return;
        Instance.StopResultBgmInternal(fadeOutSec);
    }

    private void StopResultBgmInternal(float fadeOutSec)
    {
        if (bgmTransitionCoroutine != null)
        {
            StopCoroutine(bgmTransitionCoroutine);
            bgmTransitionCoroutine = null;
        }

        if (stingerSource != null && isPlayingResultBgm)
        {
            stingerSource.Stop();
        }

        if (bgmSource != null && bgmSource.isPlaying && isPlayingResultBgm)
        {
            if (fadeOutSec > 0.02f && gameObject.activeInHierarchy)
            {
                bgmTransitionCoroutine = StartCoroutine(FadeOutBgmRoutine(fadeOutSec));
                return;
            }
            bgmSource.Stop();
        }

        isPlayingResultBgm = false;
        bgmFadeMultiplier = 1f;
        ApplyAllChannelVolumes();
    }

    private void StartBgmInternal(AudioClip clip, float channelScale, float delaySec, float fadeInSec, bool markAsResultBgm)
    {
        if (clip == null || bgmSource == null) return;

        if (bgmTransitionCoroutine != null)
        {
            StopCoroutine(bgmTransitionCoroutine);
            bgmTransitionCoroutine = null;
        }

        isPlayingResultBgm = markAsResultBgm;
        bgmChannelScale = Mathf.Clamp(channelScale, 0.1f, 1.0f);

        if (delaySec <= 0.01f && fadeInSec <= 0.01f)
        {
            if (bgmSource.clip != clip || !bgmSource.isPlaying)
            {
                bgmSource.clip = clip;
                bgmSource.loop = true;
                bgmFadeMultiplier = 1f;
                ApplyAllChannelVolumes();
                bgmSource.Play();
            }
            return;
        }

        bgmTransitionCoroutine = StartCoroutine(DelayedFadeInBgmRoutine(clip, delaySec, fadeInSec));
    }

    private IEnumerator DelayedFadeInBgmRoutine(AudioClip clip, float delaySec, float fadeInSec)
    {
        if (delaySec > 0f)
        {
            yield return new WaitForSecondsRealtime(delaySec);
        }

        if (bgmSource == null || clip == null) yield break;

        bgmSource.Stop();
        bgmSource.clip = clip;
        bgmSource.loop = true;
        bgmFadeMultiplier = fadeInSec > 0.01f ? 0f : 1f;
        ApplyAllChannelVolumes();
        bgmSource.Play();

        if (fadeInSec > 0.01f)
        {
            float elapsed = 0f;
            while (elapsed < fadeInSec)
            {
                elapsed += Time.unscaledDeltaTime;
                bgmFadeMultiplier = Mathf.Clamp01(elapsed / fadeInSec);
                ApplyAllChannelVolumes();
                yield return null;
            }
        }

        bgmFadeMultiplier = 1f;
        ApplyAllChannelVolumes();
        bgmTransitionCoroutine = null;
    }

    private IEnumerator FadeOutBgmRoutine(float duration)
    {
        float startMul = bgmFadeMultiplier;
        float elapsed = 0f;
        while (elapsed < duration && bgmSource != null && bgmSource.isPlaying)
        {
            elapsed += Time.unscaledDeltaTime;
            bgmFadeMultiplier = Mathf.Lerp(startMul, 0f, Mathf.Clamp01(elapsed / duration));
            ApplyAllChannelVolumes();
            yield return null;
        }
        if (bgmSource != null) bgmSource.Stop();
        isPlayingResultBgm = false;
        bgmFadeMultiplier = 1f;
        ApplyAllChannelVolumes();
        bgmTransitionCoroutine = null;
    }

    public static void PlayPortalTransition()
    {
        PlayClick();
    }
}
