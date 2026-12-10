using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Quản lý Đuốc Phát Sáng cầm tay (TorchLight) cho Map 2 (Hệ Thống Ống Thông Gió - Bạn 3):
/// - Tự động gắn PointLight ấm áp + hiệu ứng ngọn lửa bập bùng lên Đuốc khi người chơi chế tạo hoặc trang bị torch.
/// - Hỗ trợ bấm phím [T] để bật/tắt nhanh Đuốc Phát Sáng khi trong Túi Đồ có torch.
/// - Khi thắp sáng đuốc trong Map 2 (room2), xua tan bóng tối trong lòng ống thông gió và hoàn thành
///   nhiệm vụ 1: MS_ROOM2_CRAFT_TORCH (Thắp sáng đường ống).
/// </summary>
public class TorchLight : MonoBehaviour
{
    public static TorchLight Instance { get; private set; }

    [Header("Thông Số Ánh Sáng Đuốc (Map 2 Ventilation)")]
    public KeyCode quickToggleKey = KeyCode.T;
    public Color flameLightColor = new Color(1.0f, 0.73f, 0.35f, 1f);
    public float baseIntensity = 1.75f;
    public float flickerAmplitude = 0.14f;
    public float flickerFrequency = 12.5f;
    public float lightRange = 1.55f;

    private Light attachedPointLight;
    private Light playerAuraFillLight;
    private Transform flameCoreVisual;
    private Transform flameOuterHalo;
    private bool hadTorchInInventoryLastFrame = false;
    private bool isInRoom2 = false;

    private static readonly Color DarkVentAmbient = new Color(0.17f, 0.20f, 0.24f, 1f);
    private static readonly Color LitVentAmbient = new Color(0.24f, 0.25f, 0.27f, 1f);

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        isInRoom2 = SceneManager.GetActiveScene().name == "room2";
        ApplyVentilationDarknessState();
    }

    void Update()
    {
        isInRoom2 = SceneManager.GetActiveScene().name == "room2";
        InventoryManager inv = InventoryManager.Instance;
        if (inv == null) return;

        int torchCount = inv.GetItemCount("torch");
        bool hasTorch = torchCount > 0;

        // Tự động trang bị và thắp sáng Đuốc ngay khi người chơi vừa chế tạo xong torch trong Map 2
        if (hasTorch && !hadTorchInInventoryLastFrame)
        {
            hadTorchInInventoryLastFrame = true;
            if (!inv.isTorchEquipped)
            {
                inv.EquipTorch(true);
                ItemPickup.ShowToast("🔥 Đã thắp sáng [Đuốc Phát Sáng]! Đường ống thông gió đã được soi sáng! (Phím T: Bật/Tắt)");
            }

            if (Map2QuestManager.Instance != null)
            {
                Map2QuestManager.Instance.NotifyTorchCraftedOrEquipped();
            }
        }
        else if (!hasTorch)
        {
            hadTorchInInventoryLastFrame = false;
        }

        // Phím tắt [T] để bật/tắt nhanh Đuốc Phát Sáng khi đang có Đuốc trong túi
        if (hasTorch && !inv.isInventoryOpen && InputCompat.GetKeyDown(quickToggleKey))
        {
            inv.EquipTorch(!inv.isTorchEquipped);
            ItemPickup.ShowToast(inv.isTorchEquipped
                ? "🔥 Đã thắp sáng [Đuốc Phát Sáng] trên tay!"
                : "🌑 Đã tạm tắt [Đuốc Phát Sáng]. (Bấm phím T để thắp lại)");
        }

        if (inv.isTorchEquipped)
        {
            EnsureTorchVisualAndLight();
            if (attachedPointLight != null) attachedPointLight.enabled = true;
            if (playerAuraFillLight != null) playerAuraFillLight.enabled = true;
            if (flameCoreVisual != null) flameCoreVisual.gameObject.SetActive(true);
            if (flameOuterHalo != null) flameOuterHalo.gameObject.SetActive(true);
            UpdateFlameAnimation();

            if (Map2QuestManager.Instance != null)
            {
                Map2QuestManager.Instance.NotifyTorchCraftedOrEquipped();
            }
        }
        else
        {
            if (playerAuraFillLight != null && playerAuraFillLight.enabled)
            {
                playerAuraFillLight.enabled = false;
            }
            if (attachedPointLight != null && attachedPointLight.enabled)
            {
                attachedPointLight.enabled = false;
            }
            if (flameCoreVisual != null && flameCoreVisual.gameObject.activeSelf)
            {
                flameCoreVisual.gameObject.SetActive(false);
            }
            if (flameOuterHalo != null && flameOuterHalo.gameObject.activeSelf)
            {
                flameOuterHalo.gameObject.SetActive(false);
            }
            GameObject eqTorch = GameObject.Find("Equipped_Torch");
            if (eqTorch != null && eqTorch.activeSelf)
            {
                eqTorch.SetActive(false);
            }
        }

        if (isInRoom2)
        {
            ApplyVentilationDarknessState();
        }
    }

    private void ApplyVentilationDarknessState()
    {
        if (!isInRoom2) return;
        bool torchLit = InventoryManager.Instance != null && InventoryManager.Instance.isTorchEquipped;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = torchLit ? LitVentAmbient : DarkVentAmbient;
    }

    private void EnsureTorchVisualAndLight()
    {
        GameObject eqTorch = GameObject.Find("Equipped_Torch");
        if (eqTorch != null)
        {
            if (attachedPointLight == null)
            {
                attachedPointLight = eqTorch.GetComponentInChildren<Light>(true);
                if (attachedPointLight == null)
                {
                    GameObject lGo = new GameObject("TorchPointLight");
                    lGo.transform.SetParent(eqTorch.transform, false);
                    lGo.transform.localPosition = new Vector3(0f, 0.0195f, 0f);
                    attachedPointLight = lGo.AddComponent<Light>();
                }
                attachedPointLight.transform.localPosition = new Vector3(0f, 0.0195f, 0f);
                attachedPointLight.type = LightType.Point;
                attachedPointLight.color = flameLightColor;
                attachedPointLight.range = lightRange;
                attachedPointLight.shadows = LightShadows.None;
                attachedPointLight.renderMode = LightRenderMode.ForcePixel;
            }

            if (flameCoreVisual == null)
            {
                Transform existingCore = eqTorch.transform.Find("TorchFlameCore");
                if (existingCore != null)
                {
                    flameCoreVisual = existingCore;
                }
                else
                {
                    GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    core.name = "TorchFlameCore";
                    core.transform.SetParent(eqTorch.transform, false);
                    core.transform.localPosition = new Vector3(0f, 0.0195f, 0f);
                    core.transform.localScale = new Vector3(0.010f, 0.016f, 0.010f);
                    Collider col = core.GetComponent<Collider>();
                    if (col != null) { col.enabled = false; Destroy(col); }

                    Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    Material flameMat = new Material(sh);
                    flameMat.color = new Color(1f, 0.82f, 0.25f, 1f);
                    if (flameMat.HasProperty("_BaseColor")) flameMat.SetColor("_BaseColor", new Color(1f, 0.82f, 0.25f, 1f));
                    if (flameMat.HasProperty("_EmissionColor"))
                    {
                        flameMat.EnableKeyword("_EMISSION");
                        flameMat.SetColor("_EmissionColor", new Color(2.4f, 1.45f, 0.35f, 1f));
                    }
                    Renderer r = core.GetComponent<Renderer>();
                    r.sharedMaterial = flameMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    flameCoreVisual = core.transform;

                    GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    halo.name = "TorchFlameHalo";
                    halo.transform.SetParent(core.transform, false);
                    halo.transform.localPosition = new Vector3(0f, 0.32f, 0f);
                    halo.transform.localScale = new Vector3(0.62f, 1.10f, 0.62f);
                    Collider hCol = halo.GetComponent<Collider>();
                    if (hCol != null) { hCol.enabled = false; Destroy(hCol); }
                    Material tipMat = new Material(sh);
                    tipMat.color = new Color(1f, 0.45f, 0.10f, 1f);
                    if (tipMat.HasProperty("_BaseColor")) tipMat.SetColor("_BaseColor", new Color(1f, 0.45f, 0.10f, 1f));
                    if (tipMat.HasProperty("_EmissionColor"))
                    {
                        tipMat.EnableKeyword("_EMISSION");
                        tipMat.SetColor("_EmissionColor", new Color(2.1f, 0.78f, 0.18f, 1f));
                    }
                    Renderer hr = halo.GetComponent<Renderer>();
                    hr.sharedMaterial = tipMat;
                    hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    hr.receiveShadows = false;
                    flameOuterHalo = halo.transform;
                }
            }
        }

        // Đèn phụ gắn theo vị trí nhân vật để đảm bảo lòng đường ống 2.5D luôn sáng rõ vùng xung quanh khi cầm đuốc
        if (playerAuraFillLight == null && PlayerController.Instance != null)
        {
            Transform existingAura = PlayerController.Instance.transform.Find("PlayerTorchAuraLight");
            if (existingAura != null)
            {
                playerAuraFillLight = existingAura.GetComponent<Light>();
            }
            else
            {
                GameObject auraGo = new GameObject("PlayerTorchAuraLight");
                auraGo.transform.SetParent(PlayerController.Instance.transform, false);
                auraGo.transform.localPosition = new Vector3(0.08f, 1.05f, 0.10f);
                playerAuraFillLight = auraGo.AddComponent<Light>();
                playerAuraFillLight.type = LightType.Point;
                playerAuraFillLight.color = flameLightColor;
                playerAuraFillLight.range = 1.45f;
                playerAuraFillLight.shadows = LightShadows.None;
                playerAuraFillLight.renderMode = LightRenderMode.ForcePixel;
            }
        }

        if (playerAuraFillLight != null)
        {
            playerAuraFillLight.enabled = true;
        }
    }

    void OnDestroy()
    {
        if (playerAuraFillLight != null)
        {
            Destroy(playerAuraFillLight.gameObject);
            playerAuraFillLight = null;
        }
        if (attachedPointLight != null)
        {
            attachedPointLight.enabled = false;
        }
        if (Instance == this) Instance = null;
    }

    private void UpdateFlameAnimation()
    {
        float wave = Mathf.Sin(Time.time * flickerFrequency) * 0.6f + Mathf.Cos(Time.time * (flickerFrequency * 1.73f)) * 0.4f;
        float currentIntensity = baseIntensity + wave * flickerAmplitude;

        if (attachedPointLight != null)
        {
            attachedPointLight.enabled = true;
            attachedPointLight.intensity = currentIntensity;
            attachedPointLight.range = lightRange + wave * 0.08f;
        }

        if (playerAuraFillLight != null)
        {
            playerAuraFillLight.intensity = currentIntensity * 0.58f;
            playerAuraFillLight.range = 1.40f + wave * 0.06f;
        }

        if (flameCoreVisual != null)
        {
            float scalePulse = 1f + wave * 0.12f;
            flameCoreVisual.localScale = new Vector3(0.010f * scalePulse, 0.016f * (1f + wave * 0.18f), 0.010f * scalePulse);
        }
    }
}
