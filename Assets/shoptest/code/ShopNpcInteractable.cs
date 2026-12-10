using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ProjectShrink.UI;

namespace ProjectShrink.Shop
{
    /// <summary>
    /// Gắn script này lên NPC bán hàng (Npc_male hoặc Npc_female) trong bất kỳ Scene nào.
    /// - Khi người chơi đi vào tầm tương tác: hiện thẻ gợi ý bấm [E] để Trò Chuyện / Mở Cửa Hàng.
    /// - Hỗ trợ hệ thống hội thoại Sci-Fi Dark-Glass (chữ chạy mượt + chọn nhánh trò chuyện + mở Shop).
    /// - Tự động điều khiển Animation NPC (Idle / Talk / Thank) và xoay nhẹ về phía người chơi.
    /// </summary>
    public class ShopNpcInteractable : MonoBehaviour
    {
        public static ShopNpcInteractable ActiveDialogueNpc { get; private set; }
        public static bool IsAnyDialogueOpen => ActiveDialogueNpc != null;

        [Header("1. Thông Tin NPC & Cửa Hàng")]
        public string npcDisplayName = "Thương Nhân Nano";
        public string npcRoleTitle = "Tiếp Tế & Trao Đổi Vật Phẩm";

        [Tooltip("Bật cho NPC Nam (Shop VIP dùng Đồng Vàng). Tắt cho NPC Nữ (Shop Bình Thường dùng Xu).")]
        public bool isVipMerchant = false;

        [Tooltip("Danh mục hàng bán riêng của NPC này (để trống sẽ tự dùng DefaultShopCatalog cho Nữ hoặc VipShopCatalog cho Nam)")]
        public ShopCatalog shopCatalog;

        [Header("2. Tương Tác")]
        public KeyCode interactKey = KeyCode.E;

        [Tooltip("Khoảng cách (m) tối đa để tương tác khi đứng sát NPC (scale nhân vật 0.038 nên để ~0.10m).")]
        public float interactDistance = 0.10f;

        [Tooltip("Tự động xoay NPC nhìn về phía người chơi khi đứng gần")]
        public bool facePlayerWhenNear = true;
        public float turnSpeed = 5f;

        [Header("3. Animation NPC (Tự Gắn Từ AnimatorController)")]
        public Animator npcAnimator;
        public string isTalkingBoolName = "IsTalking";
        public string talkTriggerName = "Talk";
        public string thankTriggerName = "Thank";

        [Header("4. Hội Thoại Với NPC")]
        [Tooltip("Bật để trò chuyện với NPC trước khi mở Cửa Hàng. Tắt để bấm [E] mở thẳng Cửa Hàng.")]
        public bool enableDialogueBeforeShop = true;

        [Min(10f)]
        public float typewriterCharsPerSecond = 52f;

        [TextArea(2, 4)]
        public string greetingLine = "Chào người sống sót! Rất mừng thấy cậu vẫn an toàn sau sự cố thu nhỏ. Cậu cần tiếp tế vật phẩm hay muốn hỏi thông tin gì không?";

        [TextArea(2, 4)]
        public string farewellLine = "Bảo trọng nhé! Lúc nào cần ống tiêm hồi máu, huyết thanh giải độc hay vũ khí thì cứ quay lại gặp tôi.";

        [TextArea(2, 4)]
        public string[] survivalTipLines = new string[]
        {
            "Mẹo sinh tồn: Giữ sẵn [Huyết Thanh Giải Độc] (phím V) và [Ống Tiêm Sinh Lực] (phím H). Độc tố tích tụ quá 100% sẽ khiến cậu gục ngay lập tức!",
            "Mẹo trang bị: [Balo 24 Ô] mở rộng gấp đôi sức chứa túi đồ, còn [Giáo Gai Độc] giúp đánh tầm xa an toàn hơn nhiều trước nhện và bọ khổng lồ.",
            "Mẹo kiếm Xu: Tiêu diệt quái vật dọc đường hoặc mang nguyên liệu dư trong túi tới gặp tôi bán ở tab [Bán Đồ] để đổi lấy Xu Nano.",
            "Mẹo khám phá: Trong đường hầm tối hoặc lối có mạng nhện, hãy trang bị [Đuốc Phát Sáng] và tận dụng [Thang Leo] để lên các vị trí cao."
        };

        [TextArea(2, 4)]
        [Tooltip("Lời gợi ý riêng cho Map hiện tại (để trống sẽ tự nhận diện theo tên Scene).")]
        public string customMapHintLine = "";

        private bool isPlayerInRange = false;
        private Transform cachedPlayer;
        private bool hasIsTalkingParam;
        private bool hasTalkParam;
        private bool hasThankParam;

        // Trạng thái hội thoại hiện tại
        private bool isDialogueOpen;
        private bool isShowingFarewell;
        private string currentDialogueFullText = "";
        private float typewriterProgress;
        private float farewellCloseTimer;
        private int nextTipIndex;

        private static GUIStyle s_npcNameStyle;
        private static GUIStyle s_npcRoleStyle;
        private static GUIStyle s_dialogueBodyStyle;
        private static GUIStyle s_choiceBtnStyle;
        private static GUIStyle s_hintFooterStyle;

        public bool IsPlayerInRange => isPlayerInRange;
        public bool IsDialogueOpen => isDialogueOpen;
        public bool IsVipShopNpc => isVipMerchant || (shopCatalog != null && shopCatalog.IsGoldShop);

        private static readonly List<ShopNpcInteractable> s_activeNpcs = new List<ShopNpcInteractable>();

        public class ServerNpcPlacement
        {
            public bool isVip;
            public string displayName;
            public string spawnMap;
            public float posX;
            public float posY;
            public float posZ;
            public bool useCustomPosition;
            public string presetSpot;
            public bool snapToGround = true;
        }

        public class ServerNpcDialogue
        {
            public string greeting;
            public string farewell;
            public List<string> tips;
        }

        private static readonly Dictionary<bool, ServerNpcPlacement> s_serverNpcPlacements = new Dictionary<bool, ServerNpcPlacement>();
        private static readonly Dictionary<bool, ServerNpcDialogue> s_serverNpcDialogues = new Dictionary<bool, ServerNpcDialogue>();
        private static GameObject s_femaleNpcTemplate;
        private static GameObject s_maleNpcTemplate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveDialogueNpc = null;
            s_activeNpcs.Clear();
            s_serverNpcPlacements.Clear();
            s_serverNpcDialogues.Clear();
            s_femaleNpcTemplate = null;
            s_maleNpcTemplate = null;
        }

        public static void ApplyServerNpcDialogue(bool isVip, string displayName, string greeting, string farewell, List<string> tips)
        {
            s_serverNpcDialogues[isVip] = new ServerNpcDialogue
            {
                greeting = greeting ?? "",
                farewell = farewell ?? "",
                tips = tips
            };
            ShopNpcInteractable[] all = FindObjectsByType<ShopNpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].isVipMerchant == isVip) all[i].ApplyDialogueOverride(displayName);
            }
        }

        private void ApplyDialogueOverride(string displayName)
        {
            if (!string.IsNullOrWhiteSpace(displayName)) npcDisplayName = displayName.Trim();
            if (!s_serverNpcDialogues.TryGetValue(isVipMerchant, out ServerNpcDialogue d) || d == null) return;
            if (!string.IsNullOrWhiteSpace(d.greeting)) greetingLine = d.greeting.Trim();
            if (!string.IsNullOrWhiteSpace(d.farewell)) farewellLine = d.farewell.Trim();
            if (d.tips != null && d.tips.Count > 0) survivalTipLines = d.tips.ToArray();
        }

        public static void ApplyServerNpcPlacement(bool isVip, string displayName, string spawnMap, float posX, float posY, float posZ, bool useCustomPosition, string presetSpot = "", bool snapToGround = true)
        {
            s_serverNpcPlacements[isVip] = new ServerNpcPlacement
            {
                isVip = isVip,
                displayName = displayName ?? "",
                spawnMap = spawnMap ?? "",
                posX = posX,
                posY = posY,
                posZ = posZ,
                useCustomPosition = useCustomPosition,
                presetSpot = presetSpot ?? "",
                snapToGround = snapToGround
            };
            SyncAllNpcsForActiveScene();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RegisterNpcPlacementSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoadedForNpcPlacement;
            SceneManager.sceneLoaded += OnSceneLoadedForNpcPlacement;
        }

        private static void OnSceneLoadedForNpcPlacement(Scene scene, LoadSceneMode mode)
        {
            SyncAllNpcsForActiveScene();
        }

        public static void SyncAllNpcsForActiveScene()
        {
            string activeScene = SceneManager.GetActiveScene().name;
            if (string.Equals(activeScene, "login", StringComparison.OrdinalIgnoreCase)) return;

            // Đảm bảo lưu lại bản mẫu DontDestroyOnLoad để có thể spawn sang Map 2..7 khi Admin điều chỉnh vị trí NPC
            ShopNpcInteractable[] allInScene = FindObjectsByType<ShopNpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allInScene.Length; i++)
            {
                ShopNpcInteractable npc = allInScene[i];
                if (npc == null) continue;
                npc.CacheCrossSceneTemplateIfNeeded();
            }

            foreach (var kv in s_serverNpcPlacements)
            {
                bool isVip = kv.Key;
                ServerNpcPlacement cfg = kv.Value;
                if (cfg == null) continue;

                // Tìm NPC cùng loại trong Scene hiện tại
                ShopNpcInteractable match = null;
                for (int i = 0; i < allInScene.Length; i++)
                {
                    if (allInScene[i] != null && allInScene[i].isVipMerchant == isVip)
                    {
                        match = allInScene[i];
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(cfg.displayName) && match != null)
                {
                    match.npcDisplayName = cfg.displayName;
                }

                if (!cfg.useCustomPosition || string.IsNullOrWhiteSpace(cfg.spawnMap))
                {
                    if (match != null && !match.gameObject.activeSelf) match.gameObject.SetActive(true);
                    continue;
                }

                bool isTargetScene = MatchesSceneName(activeScene, cfg.spawnMap);
                if (isTargetScene)
                {
                    Vector3 targetPos = ResolveSafeNpcPosition(cfg);
                    if (match == null)
                    {
                        GameObject template = isVip ? s_maleNpcTemplate : s_femaleNpcTemplate;
                        if (template != null)
                        {
                            GameObject spawned = Instantiate(template, targetPos, template.transform.rotation);
                            spawned.name = isVip ? "ShopNPC_Male_Web" : "ShopNPC_Female_Web";
                            spawned.SetActive(true);
                            match = spawned.GetComponent<ShopNpcInteractable>();
                        }
                    }
                    if (match != null)
                    {
                        match.transform.position = targetPos;
                        if (!match.gameObject.activeSelf) match.gameObject.SetActive(true);
                        if (!string.IsNullOrWhiteSpace(cfg.displayName)) match.npcDisplayName = cfg.displayName;
                        match.ApplyDialogueOverride(null);
                    }
                }
                else
                {
                    // Admin đã chuyển NPC này sang Map khác -> ẩn ở Map không thuộc cấu hình
                    if (match != null && match.gameObject.activeSelf)
                    {
                        match.gameObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>
        /// Tọa độ NPC an toàn: tự hạ/nâng Y về mặt sàn thật của Map (Map 6, 7 có sàn động) và kéo X/Z vào trong biên phòng
        /// để NPC không bao giờ chìm dưới đất hoặc nằm ngoài tường.
        /// </summary>
        private static Vector3 ResolveSafeNpcPosition(ServerNpcPlacement cfg)
        {
            Vector3 p = new Vector3(cfg.posX, cfg.posY, cfg.posZ);
            PlayerController pc = PlayerController.Instance;
            if (pc == null) return p;

            if (cfg.snapToGround && Mathf.Abs(p.y - pc.groundY) > 0.30f)
            {
                p.y = pc.groundY;
            }
            if (pc.limitToRoom)
            {
                if (pc.maxX > pc.minX + 0.20f) p.x = Mathf.Clamp(p.x, pc.minX + 0.05f, pc.maxX - 0.05f);
                if (pc.maxZ > pc.minZ + 0.20f) p.z = Mathf.Clamp(p.z, pc.minZ + 0.05f, pc.maxZ - 0.05f);
            }
            return p;
        }

        private static bool MatchesSceneName(string activeScene, string targetScene)
        {
            if (string.Equals(activeScene, targetScene, StringComparison.OrdinalIgnoreCase)) return true;
            string a = (activeScene ?? "").Trim().ToLowerInvariant();
            string t = (targetScene ?? "").Trim().ToLowerInvariant();
            if ((t == "map1" || t == "room1") && a == "samplescene") return true;
            if ((t == "map2" || t == "room2") && a == "room2") return true;
            if ((t == "map3" || t == "room3") && a == "room3") return true;
            if ((t == "map4" || t == "room4") && a.Contains("room4")) return true;
            if ((t == "map5" || t == "room5") && a == "map5") return true;
            if ((t == "map6" || t == "room6") && a == "map6") return true;
            if ((t == "map7" || t == "room7") && a == "room7") return true;
            return false;
        }

        private void CacheCrossSceneTemplateIfNeeded()
        {
            if (isVipMerchant && s_maleNpcTemplate == null)
            {
                bool wasActive = gameObject.activeSelf;
                gameObject.SetActive(false);
                s_maleNpcTemplate = Instantiate(gameObject);
                gameObject.SetActive(wasActive);
                s_maleNpcTemplate.name = "Template_ShopNPC_Male";
                s_maleNpcTemplate.SetActive(false);
                DontDestroyOnLoad(s_maleNpcTemplate);
            }
            else if (!isVipMerchant && s_femaleNpcTemplate == null)
            {
                bool wasActive = gameObject.activeSelf;
                gameObject.SetActive(false);
                s_femaleNpcTemplate = Instantiate(gameObject);
                gameObject.SetActive(wasActive);
                s_femaleNpcTemplate.name = "Template_ShopNPC_Female";
                s_femaleNpcTemplate.SetActive(false);
                DontDestroyOnLoad(s_femaleNpcTemplate);
            }
        }

        private float GetEffectiveInteractThreshold(float extraBuffer = 0f)
        {
            float baseDist = Mathf.Clamp(interactDistance, 0.06f, 0.11f);
            float worldMul = PlayerController.Instance != null
                ? Mathf.Clamp(PlayerController.Instance.worldScaleMultiplier, 0.5f, 4.0f)
                : 1.0f;
            return baseDist * worldMul + Mathf.Max(0f, extraBuffer);
        }

        public bool IsPlayerWithinDistance(float extraBuffer = 0f)
        {
            Transform player = ResolvePlayerTransform();
            if (player == null) return false;

            Vector3 delta = player.position - transform.position;
            float threshold = GetEffectiveInteractThreshold(extraBuffer);
            float verticalLimit = Mathf.Max(0.25f, threshold * 2f);
            if (Mathf.Abs(delta.y) > verticalLimit) return false;

            delta.y = 0f;
            return delta.sqrMagnitude <= (threshold * threshold);
        }

        private bool IsClosestInRangeNpc()
        {
            Transform player = ResolvePlayerTransform();
            if (player == null) return false;
            Vector3 pPos = player.position;
            Vector3 myDelta = pPos - transform.position;
            myDelta.y = 0f;
            float mySqr = myDelta.sqrMagnitude;

            for (int i = 0; i < s_activeNpcs.Count; i++)
            {
                ShopNpcInteractable other = s_activeNpcs[i];
                if (other == null || other == this || !other.isActiveAndEnabled || !other.isPlayerInRange) continue;
                Vector3 d = pPos - other.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude < mySqr - 1e-6f) return false;
            }
            return true;
        }

        private Transform ResolvePlayerTransform()
        {
            if (PlayerController.Instance != null)
            {
                cachedPlayer = PlayerController.Instance.transform;
            }
            else if (cachedPlayer == null)
            {
                PlayerController pc = FindAnyObjectByType<PlayerController>();
                if (pc != null) cachedPlayer = pc.transform;
            }
            return cachedPlayer;
        }

        private void Awake()
        {
            if (interactDistance > 0.12f || interactDistance < 0.05f)
            {
                interactDistance = 0.10f;
            }

            // Sửa tự động nếu npcAnimator bị kéo nhầm sang file asset (.fbx) ngoài Scene
            if (npcAnimator == null || !npcAnimator.gameObject.scene.IsValid() || !npcAnimator.transform.IsChildOf(transform))
            {
                npcAnimator = GetComponentInChildren<Animator>();
            }

            if (npcAnimator != null)
            {
                npcAnimator.applyRootMotion = false;
                npcAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                npcAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
                TryAssignDefaultAnimatorController();
            }

            TryApplyDefaultColoredMaterial();
            CacheAnimatorParameters();
        }

        private void OnEnable()
        {
            if (!s_activeNpcs.Contains(this)) s_activeNpcs.Add(this);
        }

        private void Start()
        {
            TryApplyDefaultColoredMaterial();
            ApplyDialogueOverride(null);
            SyncAllNpcsForActiveScene();
            StartCoroutine(DelayedPlacementResync());
        }

        // PlayerController / giới hạn phòng thường khởi tạo muộn hơn NPC -> đồng bộ lại vị trí sau khi Map đã sẵn sàng
        private System.Collections.IEnumerator DelayedPlacementResync()
        {
            yield return new WaitForSeconds(0.6f);
            SyncAllNpcsForActiveScene();
            yield return new WaitForSeconds(1.6f);
            SyncAllNpcsForActiveScene();
        }

        private bool IsFemaleNpcModel()
        {
            if (name.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("male", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return !isVipMerchant;
        }

        private static bool IsSrpActive()
        {
            return GraphicsSettings.currentRenderPipeline != null || QualitySettings.renderPipeline != null;
        }

        private static Shader ResolveActiveLitShader()
        {
            if (IsSrpActive())
            {
                return Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                    ?? Shader.Find("Standard");
            }
            return Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse");
        }

        private static bool NeedsPipelineMaterialFix(Material mat)
        {
            if (mat == null || mat.shader == null || !mat.shader.isSupported) return true;
            string shaderName = mat.shader.name ?? "";
            if (shaderName.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            if (IsSrpActive())
            {
                if (shaderName.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) < 0) return true;
                bool hasBase = mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null;
                bool hasMain = mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null;
                return !hasBase && !hasMain;
            }
            else
            {
                // Built-in Render Pipeline: URP shaders render magenta! Must use Built-in Standard / Diffuse
                if (shaderName.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") == null;
            }
        }

        private static Texture ExtractFirstTexture(Material mat, params string[] propNames)
        {
            if (mat == null) return null;
            for (int i = 0; i < propNames.Length; i++)
            {
                string prop = propNames[i];
                if (mat.HasProperty(prop))
                {
                    Texture t = mat.GetTexture(prop);
                    if (t != null) return t;
                }
            }
            return null;
        }

        private void TryApplyDefaultColoredMaterial()
        {
            bool isFemale = IsFemaleNpcModel();
            string matPath = isFemale ? "Npc/Mat_ShopNPC_Female" : "Npc/Mat_ShopNPC_Male";
            Material coloredMat = Resources.Load<Material>(matPath);
            Shader activeLit = ResolveActiveLitShader();

            Texture editorFallbackAlbedo = null;
            Texture editorFallbackNormal = null;
#if UNITY_EDITOR
            editorFallbackAlbedo = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(
                isFemale
                    ? "Assets/Npc/Npc_female/npc-female/tripo_convert_2627810e-607a-40e7-b9f8-ff79dc10b658.fbm/tripo_node_a0ded0fc-5ac1-4e0d-8086-e803be88974c_BaseColor.png"
                    : "Assets/Npc/Npc_male/npc-male/tripo_convert_3d5576ea-9a7b-4022-b9f8-6ad0c39e0e83.fbm/tripo_node_81cef473-f36f-4106-ad48-5018c0d9bf4a_BaseColor.png");
            editorFallbackNormal = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(
                isFemale
                    ? "Assets/Npc/Npc_female/npc-female/tripo_convert_2627810e-607a-40e7-b9f8-ff79dc10b658.fbm/tripo_node_a0ded0fc-5ac1-4e0d-8086-e803be88974c_Normal_Bake.png"
                    : "Assets/Npc/Npc_male/npc-male/tripo_convert_3d5576ea-9a7b-4022-b9f8-6ad0c39e0e83.fbm/tripo_node_81cef473-f36f-4106-ad48-5018c0d9bf4a_Normal_Bake.png");
#endif

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is LineRenderer || r is ParticleSystemRenderer || r is SpriteRenderer) continue;

                Material[] currentMats = r.sharedMaterials;
                bool anyNeedsFix = currentMats == null || currentMats.Length == 0;
                if (!anyNeedsFix)
                {
                    for (int m = 0; m < currentMats.Length; m++)
                    {
                        if (NeedsPipelineMaterialFix(currentMats[m]))
                        {
                            anyNeedsFix = true;
                            break;
                        }
                    }
                }

                // Luôn áp dụng Mat_ShopNPC_Female / Mat_ShopNPC_Male chuẩn nếu renderer đang gắn material mặc định trắng/xám của FBX
                if (!anyNeedsFix && coloredMat != null)
                {
                    Material firstMat = currentMats[0];
                    if (firstMat == null || ExtractFirstTexture(firstMat, "_BaseMap", "_MainTex") == null)
                    {
                        anyNeedsFix = true;
                    }
                }

                if (!anyNeedsFix) continue;

                Material targetMat = coloredMat;
                if (targetMat == null || NeedsPipelineMaterialFix(targetMat))
                {
                    if (activeLit != null)
                    {
                        Texture baseTex = ExtractFirstTexture(targetMat, "_BaseMap", "_MainTex")
                            ?? ExtractFirstTexture(r.sharedMaterial, "_BaseMap", "_MainTex")
                            ?? editorFallbackAlbedo;
                        Texture normalTex = ExtractFirstTexture(targetMat, "_BumpMap")
                            ?? ExtractFirstTexture(r.sharedMaterial, "_BumpMap")
                            ?? editorFallbackNormal;

                        Color fallbackCol = baseTex != null
                            ? Color.white
                            : (isFemale ? new Color(0.28f, 0.72f, 0.78f, 1f) : new Color(0.84f, 0.68f, 0.28f, 1f));

                        Material runtimeMat = new Material(activeLit)
                        {
                            name = (targetMat != null ? targetMat.name : name) + "_FixedLit",
                            color = fallbackCol
                        };
                        if (runtimeMat.HasProperty("_BaseColor")) runtimeMat.SetColor("_BaseColor", fallbackCol);
                        if (runtimeMat.HasProperty("_Color")) runtimeMat.SetColor("_Color", fallbackCol);
                        if (baseTex != null)
                        {
                            if (runtimeMat.HasProperty("_BaseMap")) runtimeMat.SetTexture("_BaseMap", baseTex);
                            if (runtimeMat.HasProperty("_MainTex")) runtimeMat.SetTexture("_MainTex", baseTex);
                        }
                        if (normalTex != null && runtimeMat.HasProperty("_BumpMap"))
                        {
                            runtimeMat.SetTexture("_BumpMap", normalTex);
                            runtimeMat.EnableKeyword("_NORMALMAP");
                        }
                        if (runtimeMat.HasProperty("_Glossiness")) runtimeMat.SetFloat("_Glossiness", 0.25f);
                        if (runtimeMat.HasProperty("_Smoothness")) runtimeMat.SetFloat("_Smoothness", 0.28f);
                        if (runtimeMat.HasProperty("_Metallic")) runtimeMat.SetFloat("_Metallic", 0.05f);
                        targetMat = runtimeMat;
                    }
                }

                if (targetMat == null) continue;

                Material[] mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int m = 0; m < mats.Length; m++) mats[m] = targetMat;
                r.sharedMaterials = mats;
            }
        }

        private void OnDisable()
        {
            s_activeNpcs.Remove(this);
            if (isDialogueOpen)
            {
                CloseDialogue(playSound: false, unlockInput: true);
            }
        }

        private void OnDestroy()
        {
            if (ActiveDialogueNpc == this)
            {
                ActiveDialogueNpc = null;
            }
        }

        private void TryAssignDefaultAnimatorController()
        {
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController != null) return;

            string resPath = IsFemaleNpcModel() ? "Npc/ShopNPC_Female" : "Npc/ShopNPC_Male";
            RuntimeAnimatorController loaded = Resources.Load<RuntimeAnimatorController>(resPath);
            if (loaded != null)
            {
                npcAnimator.runtimeAnimatorController = loaded;
            }
        }

        private void CacheAnimatorParameters()
        {
            hasIsTalkingParam = false;
            hasTalkParam = false;
            hasThankParam = false;
            if (npcAnimator == null || npcAnimator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = npcAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Bool && parameters[i].name == isTalkingBoolName)
                {
                    hasIsTalkingParam = true;
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Trigger)
                {
                    if (parameters[i].name == talkTriggerName) hasTalkParam = true;
                    if (parameters[i].name == thankTriggerName) hasThankParam = true;
                }
            }
        }

        private bool CanInteractNow()
        {
            if (PlayerHealth.IsPoisonGameOver) return false;
            if (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive) return false;
            if (Map1QuestManager.ActiveTutorialStepLock >= 0) return false;
            if (PlayerController.IsInputLockedByUI) return false;
            if (InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen) return false;
            if (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen) return false;
            if (WalletHistoryAndExchangeUI.IsWalletOpen) return false;
            if (IsAnyDialogueOpen) return false;
            return true;
        }

        private void Update()
        {
            Transform player = ResolvePlayerTransform();
            if (player == null)
            {
                isPlayerInRange = false;
                if (isDialogueOpen) CloseDialogue(playSound: false, unlockInput: true);
                return;
            }

            isPlayerInRange = IsPlayerWithinDistance(0f);

            bool isEngagedWithThisNpc = isDialogueOpen
                || (ShopManager.Instance != null && ShopManager.Instance.IsShopOpen && ShopManager.Instance.ActiveNpc == this);

            Vector3 delta = player.position - transform.position;
            delta.y = 0f;
            if ((isPlayerInRange || isEngagedWithThisNpc) && facePlayerWhenNear && delta.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(delta.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.unscaledDeltaTime * turnSpeed);
            }

            if (isDialogueOpen)
            {
                UpdateActiveDialogue();
                return;
            }

            if (isPlayerInRange && IsClosestInRangeNpc() && CanInteractNow() && InputCompat.GetKeyDown(interactKey))
            {
                BeginInteraction();
            }
        }

        private void BeginInteraction()
        {
            if (enableDialogueBeforeShop)
            {
                OpenDialogue();
            }
            else if (ShopManager.Instance != null)
            {
                ShopManager.Instance.OpenShop(shopCatalog, this);
            }
        }

        public void OpenDialogue()
        {
            if (!CanInteractNow()) return;
            if (!IsPlayerWithinDistance(0f)) return;

            isDialogueOpen = true;
            isShowingFarewell = false;
            farewellCloseTimer = 0f;
            ActiveDialogueNpc = this;

            PlayerController.IsInputLockedByUI = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            string defaultGreeting = IsVipShopNpc
                ? "Chào khách VIP! Tôi chuyên cung cấp trang bị cao cấp giao dịch bằng Đồng Vàng. Cậu muốn ghé Shop VIP hay nạp thêm Đồng Vàng không?"
                : "Chào người sống sót! Cậu muốn mua bán gì không?";
            SetDialogueLine(string.IsNullOrWhiteSpace(greetingLine) ? defaultGreeting : greetingLine);

            SetTalking(true);
            PlayTalkAnimation();
            GameAudioManager.PlayUiOpen();
        }

        public void CloseDialogue(bool playSound = true, bool unlockInput = true)
        {
            if (!isDialogueOpen) return;

            isDialogueOpen = false;
            isShowingFarewell = false;
            farewellCloseTimer = 0f;

            if (ActiveDialogueNpc == this)
            {
                ActiveDialogueNpc = null;
            }

            bool shopOpenWithMe = ShopManager.Instance != null && ShopManager.Instance.IsShopOpen && ShopManager.Instance.ActiveNpc == this;
            if (!shopOpenWithMe)
            {
                SetTalking(false);
            }

            if (unlockInput)
            {
                bool endingActive = EndingManager.Instance != null && EndingManager.Instance.IsEndingActive;
                bool shopStillOpen = ShopManager.Instance != null && ShopManager.Instance.IsShopOpen;
                bool invStillOpen = InventoryManager.Instance != null && InventoryManager.Instance.isInventoryOpen;
                if (!endingActive && !PlayerHealth.IsPoisonGameOver && !shopStillOpen && !invStillOpen)
                {
                    PlayerController.IsInputLockedByUI = false;
                }
            }

            if (playSound)
            {
                GameAudioManager.PlayUiClose();
            }
        }

        private void UpdateActiveDialogue()
        {
            bool abortState = PlayerHealth.IsPoisonGameOver
                || (EndingManager.Instance != null && EndingManager.Instance.IsEndingActive)
                || !IsPlayerWithinDistance(0.35f);

            if (abortState)
            {
                CloseDialogue(playSound: false, unlockInput: true);
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (!string.IsNullOrEmpty(currentDialogueFullText) && typewriterProgress < currentDialogueFullText.Length)
            {
                typewriterProgress = Mathf.Min(currentDialogueFullText.Length, typewriterProgress + typewriterCharsPerSecond * dt);
            }

            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                CloseDialogue(playSound: true, unlockInput: true);
                return;
            }

            if (isShowingFarewell)
            {
                farewellCloseTimer -= dt;
                if (farewellCloseTimer <= 0f || InputCompat.GetKeyDown(KeyCode.Space) || InputCompat.GetKeyDown(interactKey))
                {
                    CloseDialogue(playSound: true, unlockInput: true);
                }
                return;
            }

            if (InputCompat.GetKeyDown(KeyCode.Space) && typewriterProgress < currentDialogueFullText.Length)
            {
                typewriterProgress = currentDialogueFullText.Length;
                return;
            }

            if (InputCompat.GetKeyDown(KeyCode.Alpha1))
            {
                SelectOpenShopChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha2))
            {
                SelectSurvivalTipChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha3))
            {
                SelectAreaHintChoice();
            }
            else if (InputCompat.GetKeyDown(KeyCode.Alpha4))
            {
                SelectFarewellChoice();
            }
        }

        private void SetDialogueLine(string text)
        {
            currentDialogueFullText = text ?? "";
            typewriterProgress = 0f;
        }

        private void SelectOpenShopChoice()
        {
            GameAudioManager.PlayClick();

            if (ShopManager.Instance != null)
            {
                ShopManager.Instance.OpenShop(shopCatalog, this);
                if (!ShopManager.Instance.IsShopOpen && isDialogueOpen)
                {
                    CloseDialogue(playSound: false, unlockInput: true);
                }
            }
            else
            {
                CloseDialogue(playSound: false, unlockInput: true);
            }
        }

        private void SelectSurvivalTipChoice()
        {
            GameAudioManager.PlayClick();
            if (survivalTipLines != null && survivalTipLines.Length > 0)
            {
                string tip = survivalTipLines[nextTipIndex % survivalTipLines.Length];
                nextTipIndex = (nextTipIndex + 1) % survivalTipLines.Length;
                SetDialogueLine(tip);
            }
            else
            {
                SetDialogueLine("Hãy luôn dự trữ thuốc hồi máu và để ý thanh độc tố trước khi tiến sâu hơn!");
            }

            PlayTalkAnimation();
        }

        private void SelectAreaHintChoice()
        {
            GameAudioManager.PlayClick();
            SetDialogueLine(ResolveMapHintLine());
            PlayTalkAnimation();
        }

        private void SelectFarewellChoice()
        {
            GameAudioManager.PlayClick();
            if (string.IsNullOrWhiteSpace(farewellLine))
            {
                CloseDialogue(playSound: true, unlockInput: true);
                return;
            }

            isShowingFarewell = true;
            farewellCloseTimer = 1.65f;
            SetDialogueLine(farewellLine);
            PlayThankAnimation();
        }

        private string ResolveMapHintLine()
        {
            if (!string.IsNullOrWhiteSpace(customMapHintLine))
            {
                return customMapHintLine;
            }

            string scene = SceneManager.GetActiveScene().name;
            if (scene.Equals("SampleScene", StringComparison.OrdinalIgnoreCase))
            {
                return "Khu vực Phòng Thí Nghiệm (Map 1): Hãy thu thập manh mối, chế tạo trang bị cơ bản và giải mật mã cửa thoát để sang khu tiếp theo.";
            }
            if (scene.IndexOf("room2", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 2: Đường đi nhiều chướng ngại và kẻ thù ẩn nấp. Nhớ kiểm tra kỹ các góc tối và chuẩn bị ống tiêm hồi phục.";
            }
            if (scene.IndexOf("rom3", StringComparison.OrdinalIgnoreCase) >= 0 || scene.IndexOf("room3", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 3: Coi chừng bẫy laser và cơ chế khóa điện. Quan sát nhịp bẫy trước khi di chuyển qua hành lang.";
            }
            if (scene.IndexOf("room4", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 4 (Nhện Khổng Lồ): Mạng nhện chắn lối có thể xử lý bằng Đuốc. Đừng quên mang theo Huyết Thanh Giải Độc trước khi đụng độ Boss Nhện!";
            }
            if (scene.IndexOf("map5", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực An Ninh (Map 5): Camera, máy quét và drone tuần tra liên tục. Hãy canh góc khuất và giải bảng mạch để tắt hệ thống bảo vệ.";
            }
            if (scene.IndexOf("map6", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 6: Đường tiến tới lõi trung tâm đầy cạm bẫy. Hãy nâng cấp vũ khí và dự trữ đủ máu trước khi tiến vào phòng cuối.";
            }
            if (scene.IndexOf("room7", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Khu vực Phòng 7 (Trận Chiến Cuối): Đây là chặng cuối cùng! Trang bị vũ khí mạnh nhất, đủ Ống Tiêm Sinh Lực và Huyết Thanh Giải Độc trước khi khai chiến.";
            }

            return "Hãy quan sát kỹ bảng nhiệm vụ ở góc phải màn hình, tận dụng bàn chế tạo [C] và ghé Cửa Hàng khi cần bổ sung trang bị nhé!";
        }

        public void SetTalking(bool talking)
        {
            if (npcAnimator != null && hasIsTalkingParam)
            {
                npcAnimator.SetBool(isTalkingBoolName, talking);
            }
        }

        public void PlayTalkAnimation()
        {
            if (npcAnimator == null) return;
            if (hasIsTalkingParam) npcAnimator.SetBool(isTalkingBoolName, true);
            if (hasTalkParam) npcAnimator.SetTrigger(talkTriggerName);
        }

        public void PlayThankAnimation()
        {
            if (npcAnimator != null && hasThankParam)
            {
                npcAnimator.SetTrigger(thankTriggerName);
            }
        }

        private static void EnsureDialogueStyles()
        {
            if (s_npcNameStyle != null) return;

            s_npcNameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            s_npcNameStyle.normal.textColor = GameHudTheme.AccentAmber;

            s_npcRoleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 9,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };
            s_npcRoleStyle.normal.textColor = GameHudTheme.AccentCyan;

            s_dialogueBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Normal,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };
            s_dialogueBodyStyle.normal.textColor = GameHudTheme.TextPrimary;

            s_choiceBtnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            s_choiceBtnStyle.normal.textColor = Color.white;
            s_choiceBtnStyle.hover.textColor = GameHudTheme.TextActive;

            s_hintFooterStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 8,
                alignment = TextAnchor.MiddleRight
            };
            s_hintFooterStyle.normal.textColor = GameHudTheme.TextMuted;
        }

        private void OnGUI()
        {
            if (isDialogueOpen)
            {
                DrawDialogueGui();
                return;
            }

            if (!isPlayerInRange || !IsClosestInRangeNpc()) return;
            if (!CanInteractNow()) return;

            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            string titleIcon = IsVipShopNpc ? "👑" : (enableDialogueBeforeShop ? "💬" : "🛒");
            bool alreadyHasVip = npcDisplayName.IndexOf("vip", StringComparison.OrdinalIgnoreCase) >= 0;
            string vipSuffix = (IsVipShopNpc && !alreadyHasVip) ? " (VIP)" : "";
            string promptTitle = $"{titleIcon} {npcDisplayName.ToUpper()}{vipSuffix}";
            string promptBtn = enableDialogueBeforeShop
                ? $"⚡ [Phím {interactKey}] hoặc Click để Giao Tiếp"
                : (IsVipShopNpc ? $"⚡ [Phím {interactKey}] hoặc Click để Mở Shop VIP" : $"⚡ [Phím {interactKey}] hoặc Click để Mở Shop");

            if (s_promptTitleStyle == null)
            {
                s_promptTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow
                };
            }
            s_promptTitleStyle.normal.textColor = IsVipShopNpc ? GameHudTheme.AccentAmber : GameHudTheme.AccentCyan;

            float titleW = s_promptTitleStyle.CalcSize(new GUIContent(promptTitle)).x;
            float btnTextW = GameHudTheme.PillBtnStyle.CalcSize(new GUIContent(promptBtn)).x;
            float cardW = Mathf.Clamp(Mathf.Max(320f, titleW + 40f, btnTextW + 48f), 320f, Mathf.Max(324f, vW - 36f));
            float cardH = 66f;
            float cardX = (vW - cardW) * 0.5f;
            float cardY = vH - cardH - 52f; // nằm trên thanh [M] Chọn Map / Cài Đặt [F10]

            GameHudTheme.DrawCard(new Rect(cardX, cardY, cardW, cardH), GameHudTheme.AccentAmber, 0.96f);

            GUI.Label(new Rect(cardX + 10f, cardY + 6f, cardW - 20f, 22f), promptTitle, s_promptTitleStyle);

            if (GUI.Button(new Rect(cardX + 14f, cardY + 33f, cardW - 28f, 26f), promptBtn, GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                BeginInteraction();
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private static GUIStyle s_promptTitleStyle;

        private void DrawDialogueGui()
        {
            EnsureDialogueStyles();
            Matrix4x4 prevMatrix = GameHudTheme.BeginScaledGui(out float vW, out float vH);

            float boxW = Mathf.Min(590f, vW - 36f);
            float boxH = 154f;
            float boxX = (vW - boxW) * 0.5f;
            float boxY = vH - boxH - 22f;

            GameHudTheme.DrawCard(new Rect(boxX, boxY, boxW, boxH), GameHudTheme.AccentCyan, 0.95f);

            // Thanh tiêu đề NPC
            GUI.color = new Color(0.08f, 0.13f, 0.20f, 0.96f);
            GUI.DrawTexture(new Rect(boxX + 3f, boxY + 2f, boxW - 5f, 30f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(boxX + 14f, boxY + 4f, boxW * 0.52f, 18f), $"💬 {npcDisplayName.ToUpper()}", s_npcNameStyle);
            if (!string.IsNullOrWhiteSpace(npcRoleTitle))
            {
                GUI.Label(new Rect(boxX + 14f, boxY + 19f, boxW * 0.65f, 14f), npcRoleTitle, s_npcRoleStyle);
            }

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.76f, 0.54f, 0.12f, 1f);
            if (GUI.Button(new Rect(boxX + boxW - 196f, boxY + 6f, 126f, 20f), "💼 Đổi Vàng & Lịch Sử", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                GameAudioManager.PlayClick();
                WalletHistoryAndExchangeUI.OpenWallet(WalletUiTab.Exchange);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }

            GUI.backgroundColor = GameHudTheme.AccentCrimson;
            if (GUI.Button(new Rect(boxX + boxW - 64f, boxY + 6f, 54f, 20f), "✕ Đóng", GameHudTheme.PillBtnStyle))
            {
                GUI.FocusControl(null);
                CloseDialogue(playSound: true, unlockInput: true);
                GUI.backgroundColor = prevBg;
                GameHudTheme.EndScaledGui(prevMatrix);
                return;
            }
            GUI.backgroundColor = prevBg;

            // Nội dung hội thoại (hiệu ứng chữ chạy + click để hiện nhanh)
            int visibleChars = Mathf.Clamp(Mathf.FloorToInt(typewriterProgress), 0, currentDialogueFullText.Length);
            string shownText = currentDialogueFullText.Substring(0, visibleChars);
            Rect bodyRect = new Rect(boxX + 14f, boxY + 40f, boxW - 28f, 64f);
            if (GUI.Button(bodyRect, GUIContent.none, GUIStyle.none))
            {
                if (typewriterProgress < currentDialogueFullText.Length)
                {
                    typewriterProgress = currentDialogueFullText.Length;
                }
                else if (isShowingFarewell)
                {
                    CloseDialogue(playSound: true, unlockInput: true);
                    GameHudTheme.EndScaledGui(prevMatrix);
                    return;
                }
            }
            GUI.Label(bodyRect, shownText, s_dialogueBodyStyle);

            // Đường kẻ phân cách
            GUI.color = new Color(0.24f, 0.86f, 0.98f, 0.28f);
            GUI.DrawTexture(new Rect(boxX + 12f, boxY + 108f, boxW - 24f, 1f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Hàng nút lựa chọn
            if (!isShowingFarewell)
            {
                float btnY = boxY + 116f;
                float btnH = 28f;
                float gap = 8f;
                float usableW = boxW - 24f - gap * 3f;
                float wShop = usableW * 0.30f;
                float wTip = usableW * 0.25f;
                float wMap = usableW * 0.25f;
                float wBye = usableW * 0.20f;
                float curX = boxX + 12f;

                GUI.backgroundColor = IsVipShopNpc ? GameHudTheme.AccentAmber : GameHudTheme.AccentEmerald;
                string shopBtnLabel = IsVipShopNpc ? "[1] 👑 Mở Shop VIP" : "[1] 🛒 Mở Cửa Hàng";
                if (GUI.Button(new Rect(curX, btnY, wShop, btnH), shopBtnLabel, s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectOpenShopChoice();
                    GUI.backgroundColor = prevBg;
                    GameHudTheme.EndScaledGui(prevMatrix);
                    return;
                }
                curX += wShop + gap;

                GUI.backgroundColor = new Color(0.16f, 0.56f, 0.78f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wTip, btnH), "[2] 💬 Mẹo Sinh Tồn", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectSurvivalTipChoice();
                }
                curX += wTip + gap;

                GUI.backgroundColor = new Color(0.22f, 0.44f, 0.76f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wMap, btnH), "[3] 🧭 Hỏi Khu Vực", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectAreaHintChoice();
                }
                curX += wMap + gap;

                GUI.backgroundColor = new Color(0.32f, 0.36f, 0.44f, 1f);
                if (GUI.Button(new Rect(curX, btnY, wBye, btnH), "[4] 👋 Tạm Biệt", s_choiceBtnStyle))
                {
                    GUI.FocusControl(null);
                    SelectFarewellChoice();
                }
                GUI.backgroundColor = prevBg;
            }
            else
            {
                GUI.Label(new Rect(boxX + 14f, boxY + 118f, boxW - 28f, 22f), "Nhấn [Space] / [ESC] hoặc đợi giây lát để kết thúc...", s_hintFooterStyle);
            }

            GameHudTheme.EndScaledGui(prevMatrix);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.82f, 0.28f, 0.55f);
            Gizmos.DrawWireSphere(transform.position, interactDistance);
        }
    }
}
