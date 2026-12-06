using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Hệ thống Quản Lý Âm Thanh Toàn Cục (GameAudioManager - Gọn sạch, chuẩn 1 hành động = 1 âm thanh duy nhất):
/// - NRO/0  (0.wav)  : Nhặt đồ (PlayItemPickup, PlayCluePickup)
/// - NRO/6  (6.wav)  : Đấm / Đánh cận chiến (PlayAttackSwing, PlayFlyingKick)
/// - NRO/24 (24.wav) : Mở Tab (PlayUiOpen)
/// - NRO/25 (25.wav) : Tắt Tab (PlayUiClose)
/// - NRO/23 (23.wav) : Click đồ & Làm nhiệm vụ (PlayClick, PlayMissionComplete, Chế tạo, Giải đố)
/// - Đã gỡ bỏ hoàn toàn âm thanh Win, Loss, Bắt đầu và tắt nhạc nền lặp gây loạn âm.
/// - Phím tắt [F8]: Bật / Tắt nhanh toàn bộ âm thanh (Mute / Unmute).
/// </summary>
public class GameAudioManager : MonoBehaviour
{
    public static GameAudioManager Instance { get; private set; }

    private const string PREFS_MUTED = "PS_AUDIO_MUTED";
    private const string PREFS_MASTER_VOL = "PS_AUDIO_MASTER_VOL";
    private const string PREFS_BGM_VOL = "PS_AUDIO_BGM_VOL";
    private const string PREFS_SFX_VOL = "PS_AUDIO_SFX_VOL";

    // --- Ánh xạ chuẩn 1-1 từ Game_NRO_DragonBoy ---
    private const string CLIP_ITEM_PICKUP_0 = "Audio/NRO/0";   // 0  = Nhặt đồ
    private const string CLIP_PUNCH_6       = "Audio/NRO/6";   // 6  = Đấm / Tấn công
    private const string CLIP_TAB_OPEN_24   = "Audio/NRO/24";  // 24 = Mở Tab
    private const string CLIP_TAB_CLOSE_25  = "Audio/NRO/25";  // 25 = Tắt Tab
    private const string CLIP_ITEM_CLICK_23 = "Audio/NRO/23";  // 23 = Click đồ / Làm nhiệm vụ

    // --- Di chuyển & Trạng thái nhân vật (mỗi hành động đúng 1 âm thanh) ---
    private const string CLIP_DASH_4        = "Audio/NRO/4";   // Lướt né đòn
    private const string CLIP_HURT_7        = "Audio/NRO/7";   // Bị đánh mất máu
    private const string CLIP_STEP_8        = "Audio/NRO/8";   // Bước chân di chuyển
    private const string CLIP_HEAL_9        = "Audio/NRO/9";   // Dùng ống tiêm hồi máu
    private const string CLIP_ENEMY_DIE_11  = "Audio/NRO/11";  // Quái bị hạ gục
    private const string CLIP_LASER_15      = "Audio/NRO/15";  // Chạm tia Laser
    private const string CLIP_FIRE_19       = "Audio/NRO/19";  // Đốt cháy kén nhện
    private const string CLIP_BOSS_ROAR_20  = "Audio/NRO/20";  // Boss gầm
    private const string CLIP_JUMP_26       = "Audio/NRO/26";  // Nhảy
    private const string CLIP_ERROR_BUMP    = "Audio/Samples/bump"; // Báo lỗi thao tác nhẹ

    [Header("Cấu Hình Âm Lượng")]
    [Range(0f, 1f)] public float masterVolume = 1.0f;
    [Range(0f, 1f)] public float bgmVolume = 0.65f;
    [Range(0f, 1f)] public float sfxVolume = 0.90f;
    public bool isMuted = false;

    private AudioSource bgmSource;
    private AudioSource uiSource;
    private AudioSource pickupSource;
    private AudioSource footstepSource;
    private AudioSource sfxSource;

    private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>(32);
    private readonly HashSet<int> hookedButtonIds = new HashSet<int>();

    private int lastUiSoundFrame = -10;
    private float lastPickupTime = -10f;
    private float lastActionSfxTime = -10f;
    private float lastHurtTime = -10f;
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
        bgmSource = CreateSource("BGM_Channel", volume: bgmVolume);
        bgmSource.loop = true;
        bgmSource.ignoreListenerPause = true;

        uiSource = CreateSource("UI_Tab_Channel", volume: 0.92f * sfxVolume);
        uiSource.ignoreListenerPause = true;

        pickupSource = CreateSource("Pickup_Channel", volume: 0.95f * sfxVolume);
        pickupSource.ignoreListenerPause = true;

        footstepSource = CreateSource("Footstep_Channel", volume: 0.45f * sfxVolume);
        sfxSource = CreateSource("Action_SFX_Channel", volume: sfxVolume);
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
        GetClip(CLIP_JUMP_26);
        GetClip(CLIP_DASH_4);
        GetClip(CLIP_HURT_7);
        GetClip(CLIP_HEAL_9);
        GetClip(CLIP_ENEMY_DIE_11);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureSingleAudioListener();
        HookSceneUiButtons();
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

    public void ToggleMute()
    {
        SetMuted(!isMuted, showToast: true);
    }

    public void SetMuted(bool muted, bool showToast = false)
    {
        isMuted = muted;
        AudioListener.volume = isMuted ? 0f : masterVolume;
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
        AudioListener.volume = isMuted ? 0f : masterVolume;
        PlayerPrefs.SetFloat(PREFS_MASTER_VOL, masterVolume);
        PlayerPrefs.Save();
    }

    public void SetBgmVolume(float volume)
    {
        bgmVolume = Mathf.Clamp01(volume);
        if (bgmSource != null) bgmSource.volume = bgmVolume;

        // Đồng bộ cho bất kỳ AudioSource nhạc nền loop nào trong scene hiện tại
        AudioSource[] allSources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        for (int i = 0; i < allSources.Length; i++)
        {
            AudioSource s = allSources[i];
            if (s != null && s.loop && s != footstepSource && s != sfxSource && s != uiSource && s != pickupSource)
            {
                s.volume = bgmVolume;
            }
        }

        PlayerPrefs.SetFloat(PREFS_BGM_VOL, bgmVolume);
        PlayerPrefs.Save();
    }

    public void SetSfxVolume(float volume)
    {
        sfxVolume = Mathf.Clamp01(volume);
        if (sfxSource != null) sfxSource.volume = sfxVolume;
        if (uiSource != null) uiSource.volume = 0.92f * sfxVolume;
        if (pickupSource != null) pickupSource.volume = 0.95f * sfxVolume;
        if (footstepSource != null) footstepSource.volume = 0.45f * sfxVolume;
        PlayerPrefs.SetFloat(PREFS_SFX_VOL, sfxVolume);
        PlayerPrefs.Save();
    }

    public static void PlayTestSfx()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;
        AudioClip clip = mgr.GetClip(CLIP_ITEM_PICKUP_0) ?? mgr.GetClip(CLIP_ITEM_CLICK_23);
        if (clip != null)
        {
            mgr.uiSource.PlayOneShot(clip, Mathf.Max(0.15f, mgr.sfxVolume));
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

    // =========================================================================
    // 1. GIAO DIỆN: 24 = MỞ TAB, 25 = TẮT TAB, 23 = CLICK ĐỒ (1 ÂM THANH / HÀNH ĐỘNG)
    // =========================================================================
    public static void PlayUiOpen()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        AudioClip clip = mgr.GetClip(CLIP_TAB_OPEN_24);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.uiSource.pitch = 1.0f;
        mgr.uiSource.PlayOneShot(clip, 0.95f);
    }

    public static void PlayUiClose()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        AudioClip clip = mgr.GetClip(CLIP_TAB_CLOSE_25);
        if (clip == null) return;

        mgr.lastUiSoundFrame = Time.frameCount;
        mgr.uiSource.pitch = 1.0f;
        mgr.uiSource.PlayOneShot(clip, 0.95f);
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
        mgr.uiSource.PlayOneShot(clip, 0.92f);
    }

    // =========================================================================
    // 2. DI CHUYỂN, NHẢY, LƯỚT NÉ (KHÔNG CHỒNG BƯỚC CHÂN LÊN NHẢY / LƯỚT / ĐẤM)
    // =========================================================================
    public static void PlayFootstep(bool isRunning)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.footstepSource == null) return;

        // Nhường cho âm thanh đấm / nhảy / lướt vừa phát để không bị chồng âm
        if (Time.unscaledTime - mgr.lastActionSfxTime < 0.22f) return;

        AudioClip clip = mgr.GetClip(CLIP_STEP_8);
        if (clip == null) return;

        mgr.footstepSource.pitch = 1.0f;
        mgr.footstepSource.PlayOneShot(clip, (isRunning ? 0.50f : 0.40f) * mgr.sfxVolume);
    }

    public static void PlayJump()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.PlaySingleActionClip(CLIP_JUMP_26, 0.72f);
    }

    public static void PlayLand()
    {
        // Không phát chồng thêm tiếng tiếp đất lên bước chân để tránh rối âm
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
    // 3. ĐẤM / ĐÁNH CẬN CHIẾN: 6 = ĐẤM (ĐÚNG 1 ÂM THANH DUY NHẤT CHO 1 ĐÒN ĐÁNH)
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
        // Giữ im lặng để 1 cú đấm chỉ phát đúng 1 tiếng 6.wav, không chồng tiếng thứ 2 sau 0.04s
    }

    // =========================================================================
    // 4. BỊ ĐÁNH & QUÁI VẬT (QUÁI CHỈ CÓ DUY NHẤT ÂM THANH ĐẤM SỐ 6 - 6.wav)
    // =========================================================================
    public static void PlayPlayerHurt(bool isCriticalLowHp)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;

        // Chống dồn âm khi nhiều quái cắn cùng lúc hoặc vừa chạm tia Laser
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

    public static void PlayEnemyAlert(bool isBoss = false)
    {
        // Quái chỉ dùng duy nhất âm thanh đấm (6.wav) khi đánh
    }

    public static void PlayEnemyAttack(bool isBoss = false)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastEnemyAttackTime < 0.22f) return;

        mgr.lastEnemyAttackTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_PUNCH_6, isBoss ? 0.88f : 0.78f);
    }

    public static void PlayWebShoot()
    {
        // Quái chỉ dùng duy nhất âm thanh đấm (6.wav) khi đánh
    }

    public static void PlayBossRoar()
    {
        // Quái chỉ dùng duy nhất âm thanh đấm (6.wav) khi đánh
    }

    public static void PlayBossSlam()
    {
        // Không phát chồng thêm âm thanh vì PlayEnemyAttack đã phát 6.wav
    }

    public static void PlayEnemyDeath(bool isBoss)
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        mgr.PlaySingleActionClip(CLIP_ENEMY_DIE_11, 0.82f);
    }

    // =========================================================================
    // 5. NHẶT ĐỒ: 0 = NHẶT ĐỒ (1 ÂM THANH DUY NHẤT, KHÔNG BỊ TIẾNG RỚT ĐỒ HAY NHIỆM VỤ ĐÈ)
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
        mgr.pickupSource.PlayOneShot(clip, 0.95f);
    }

    public static void PlayCluePickup()
    {
        PlayItemPickup();
    }

    public static void PlayLootDrop()
    {
        // Tắt tiếng đồ rớt xuống sàn để khi hạ quái không bị chồng nhiều âm thanh cùng lúc
    }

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
        // Nhận đồ chế tạo xong: phát đúng 1 tiếng nhặt đồ (0.wav)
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
    // 6. LÀM NHIỆM VỤ & GIẢI ĐỐ: DÙNG ÂM THANH CLICK ĐỒ (23.wav), BỎ HẲN WIN / LOSS / BẮT ĐẦU
    // =========================================================================
    public static void PlayMissionComplete()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null || mgr.isMuted || mgr.uiSource == null) return;

        // Nếu nhiệm vụ tăng tiến độ do vừa nhặt đồ (0.wav), không phát đè tiếng click nhiệm vụ lên nữa
        if (Time.unscaledTime - mgr.lastPickupTime < 0.45f) return;
        if (Time.unscaledTime - mgr.lastMissionClickTime < 0.30f) return;

        mgr.lastMissionClickTime = Time.unscaledTime;
        PlayClick();
    }

    public static void PlayPuzzleStep(float pitch = 1.0f)
    {
        PlayClick();
    }

    public static void PlayPuzzleSuccess()
    {
        PlayClick();
    }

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

    public static void PlayFanStop()
    {
        PlayClick();
    }

    public static void PlayCentrifugeStart()
    {
        PlayClick();
    }

    public static void PlayObjectiveDamaged()
    {
        GameAudioManager mgr = EnsureInstance();
        if (mgr == null) return;
        if (Time.unscaledTime - mgr.lastHurtTime < 0.30f) return;
        mgr.lastHurtTime = Time.unscaledTime;
        mgr.PlaySingleActionClip(CLIP_HURT_7, 0.70f);
    }

    public static void PlayMapVictory()
    {
        // Đã bỏ hoàn toàn âm thanh Win theo yêu cầu
    }

    public static void PlayDefeat()
    {
        // Đã bỏ hoàn toàn âm thanh Loss theo yêu cầu
    }

    public static void PlayPortalTransition()
    {
        PlayClick();
    }
}
