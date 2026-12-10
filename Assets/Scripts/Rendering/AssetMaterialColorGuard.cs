using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ProjectShrink.Room4;
using ProjectShrink.Security;
using ProjectShrink.Shop;

namespace ProjectShrink.Rendering
{
    /// <summary>
    /// Bộ bảo vệ màu sắc & vật liệu toàn cục cho mọi Asset Quái vật, Boss, Drone, Vật phẩm và NPC trên cả 7 Map:
    /// - Tự động phát hiện Render Pipeline đang chạy (URP hoặc Built-in Standard) để chuyển đổi Shader tương thích 100%,
    ///   chống tuyệt đối lỗi tím/hồng (Magenta Error Shader / Standard-in-URP) hoặc trắng bệch mất màu.
    /// - Tự động gỡ lỗi Normal Map bị gắn nhầm vào khe Albedo (_BaseMap / _MainTex) và tự động nạp đúng Texture gốc theo loài.
    /// </summary>
    public class AssetMaterialColorGuard : MonoBehaviour
    {
        private static AssetMaterialColorGuard s_instance;
        private static readonly Dictionary<string, Texture2D> s_editorTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_instance = null;
            s_editorTexCache.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            EnsureInstance();
            SweepActiveSceneImmediate();
        }

        private static void EnsureInstance()
        {
            if (s_instance != null) return;
            GameObject go = new GameObject("AssetMaterialColorGuard");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<AssetMaterialColorGuard>();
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
            SweepActiveSceneImmediate();
            StartCoroutine(DelayedSweepRoutine());
        }

        private IEnumerator DelayedSweepRoutine()
        {
            yield return new WaitForSeconds(0.25f);
            SweepActiveSceneImmediate();
            yield return new WaitForSeconds(0.95f);
            SweepActiveSceneImmediate();
            yield return new WaitForSeconds(1.8f);
            SweepActiveSceneImmediate();
        }

        public static bool IsUrpActive()
        {
            return GraphicsSettings.currentRenderPipeline != null || QualitySettings.renderPipeline != null;
        }

        public static Shader ResolveActiveLitShader()
        {
            if (IsUrpActive())
            {
                return Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                    ?? Shader.Find("Standard");
            }

            return Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse")
                ?? Shader.Find("Universal Render Pipeline/Lit");
        }

        public static void SweepActiveSceneImmediate()
        {
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null) EnsureEnemyColored(enemies[i]);
            }

            SecurityDroneAI[] drones = FindObjectsByType<SecurityDroneAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < drones.Length; i++)
            {
                if (drones[i] != null) EnsureDroneColored(drones[i]);
            }

            ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null) EnsureItemColored(pickups[i]);
            }

            ShopNpcInteractable[] npcs = FindObjectsByType<ShopNpcInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                if (npcs[i] != null) EnsureNpcColored(npcs[i]);
            }

            // Quét toàn bộ Renderer môi trường / vật thể khác trong Scene để cứu mọi vật liệu bị tím (Error/Standard-in-URP) hoặc bị null
            RescueAllSceneBrokenOrNullMaterials();
        }

        public static void RescueAllSceneBrokenOrNullMaterials()
        {
            Shader targetShader = ResolveActiveLitShader();
            if (targetShader == null) return;

            bool urpActive = IsUrpActive();
            Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (!IsMeshSurfaceRenderer(r)) continue;

                // Bỏ qua SkinnedMeshRenderer không có Mesh (tránh lỗi)
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh == null) continue;
                if (r is MeshRenderer)
                {
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh == null) continue;
                }

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    r.sharedMaterial = BuildCleanLitMaterial(targetShader, new Color(0.75f, 0.77f, 0.80f, 1f), null, null, null);
                    continue;
                }

                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    bool brokenShader = (mat == null || IsShaderBrokenOrMismatched(mat.shader, urpActive));

                    // Cứu trường hợp vật liệu đã là URP/Lit nhưng bị mất kết nối _BaseMap (texture vẫn nằm ở _MainTex hoặc baseColorTexture)
                    if (!brokenShader && urpActive && mat != null)
                    {
                        if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") == null)
                        {
                            Texture hiddenTex = null;
                            if (mat.HasProperty("_MainTex")) hiddenTex = mat.GetTexture("_MainTex");
                            if (hiddenTex == null && mat.HasProperty("baseColorTexture")) hiddenTex = mat.GetTexture("baseColorTexture");
                            if (hiddenTex != null && !IsLikelyNormalMapName(hiddenTex.name))
                            {
                                Material fixedTexMat = new Material(mat);
                                fixedTexMat.SetTexture("_BaseMap", hiddenTex);
                                if (fixedTexMat.HasProperty("_BaseColor") && fixedTexMat.GetColor("_BaseColor").maxColorComponent < 0.08f)
                                    fixedTexMat.SetColor("_BaseColor", Color.white);
                                mats[m] = fixedTexMat;
                                changed = true;
                            }
                        }
                        continue;
                    }

                    Texture albedo = ExtractAlbedoTexture(mat);
                    Texture normal = ExtractNormalTexture(mat);
                    Color col = ExtractColor(mat, new Color(0.75f, 0.77f, 0.80f, 1f));
                    if (albedo != null && col.maxColorComponent < 0.1f) col = Color.white;

                    Material rescued = BuildCleanLitMaterial(targetShader, col, albedo, normal, null);
                    rescued.name = (mat != null ? mat.name : r.gameObject.name) + "_UrpRescued";
                    if (mat != null && (mat.renderQueue >= 2900 || col.a < 0.92f))
                    {
                        ConfigureTransparentMaterial(rescued, col);
                    }

                    mats[m] = rescued;
                    changed = true;
                }

                if (changed)
                {
                    r.sharedMaterials = mats;
                }
            }
        }

        public static void EnsureEnemyColored(EnemyAI enemy)
        {
            if (enemy == null) return;

            bool isFinalBoss = enemy.GetComponent<FinalBossAI>() != null || enemy.species == EnemyAI.EnemySpecies.FinalBoss;
            bool isSpiderBoss = enemy is SpiderBossAI;

            Color fallbackTint = GetSpeciesFallbackColor(enemy.species, isSpiderBoss, isFinalBoss);
            Texture2D speciesAlbedo = LoadSpeciesAlbedoTexture(enemy.species, isSpiderBoss, isFinalBoss);
            Texture2D speciesNormal = LoadSpeciesNormalTexture(enemy.species, isSpiderBoss, isFinalBoss);

            EnsureGameObjectColored(
                enemy.gameObject,
                fallbackTint,
                speciesAlbedo,
                speciesNormal,
                tintWhiteUntextured: true,
                forceMultiplierTint: isFinalBoss ? new Color(0.90f, 0.36f, 0.32f, 1f) : (Color?)null
            );
        }

        public static void EnsureDroneColored(SecurityDroneAI drone)
        {
            if (drone == null) return;
            Texture2D droneAlbedo = LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Body_Albedo.jpeg");
            EnsureGameObjectColored(drone.gameObject, new Color(0.24f, 0.32f, 0.42f, 1f), droneAlbedo, null, tintWhiteUntextured: true);
        }

        public static void EnsureItemColored(ItemPickup pickup)
        {
            if (pickup == null) return;
            Color itemTint = GetItemFallbackColor(pickup.GetItemId(), pickup.itemType);
            EnsureGameObjectColored(pickup.gameObject, itemTint, null, null, tintWhiteUntextured: true);
        }

        public static void EnsureNpcColored(ShopNpcInteractable npc)
        {
            if (npc == null) return;
            bool isFemale = npc.name.IndexOf("female", StringComparison.OrdinalIgnoreCase) >= 0
                || (npc.name.IndexOf("male", StringComparison.OrdinalIgnoreCase) < 0 && !npc.isVipMerchant);
            Color npcTint = isFemale
                ? new Color(0.26f, 0.72f, 0.78f, 1f)
                : new Color(0.86f, 0.68f, 0.26f, 1f);
            Texture2D npcAlbedo = LoadEditorTexture(
                isFemale
                    ? "Assets/Npc/Npc_female/npc-female/tripo_convert_2627810e-607a-40e7-b9f8-ff79dc10b658.fbm/tripo_node_a0ded0fc-5ac1-4e0d-8086-e803be88974c_BaseColor.png"
                    : "Assets/Npc/Npc_male/npc-male/tripo_convert_3d5576ea-9a7b-4022-b9f8-6ad0c39e0e83.fbm/tripo_node_81cef473-f36f-4106-ad48-5018c0d9bf4a_BaseColor.png");
            Texture2D npcNormal = LoadEditorTexture(
                isFemale
                    ? "Assets/Npc/Npc_female/npc-female/tripo_convert_2627810e-607a-40e7-b9f8-ff79dc10b658.fbm/tripo_node_a0ded0fc-5ac1-4e0d-8086-e803be88974c_Normal_Bake.png"
                    : "Assets/Npc/Npc_male/npc-male/tripo_convert_3d5576ea-9a7b-4022-b9f8-6ad0c39e0e83.fbm/tripo_node_81cef473-f36f-4106-ad48-5018c0d9bf4a_Normal_Bake.png");
            EnsureGameObjectColored(npc.gameObject, npcTint, npcAlbedo, npcNormal, tintWhiteUntextured: true);
        }

        public static void EnsureGameObjectColored(
            GameObject root,
            Color fallbackTint,
            Texture fallbackAlbedo = null,
            Texture fallbackNormal = null,
            bool tintWhiteUntextured = true,
            Color? forceMultiplierTint = null)
        {
            if (root == null) return;
            Shader targetShader = ResolveActiveLitShader();
            if (targetShader == null) return;

            bool urpActive = IsUrpActive();
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return;

            // Tìm material hợp lệ sẵn có trên cùng object (nếu một số sub-mesh bị mất material)
            Material validSiblingMat = null;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!IsMeshSurfaceRenderer(r)) continue;
                Material sm = r.sharedMaterial;
                if (sm != null && !IsShaderBrokenOrMismatched(sm.shader, urpActive) && ExtractAlbedoTexture(sm) != null)
                {
                    validSiblingMat = sm;
                    break;
                }
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!IsMeshSurfaceRenderer(r)) continue;

                // Bỏ qua mặt đế/plane trang trí ẩn nếu có
                if (r.gameObject.name.IndexOf("Stand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.Equals("Plane", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    Material created = BuildCleanLitMaterial(targetShader, fallbackTint, fallbackAlbedo, fallbackNormal, forceMultiplierTint);
                    r.sharedMaterial = created;
                    continue;
                }

                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null && validSiblingMat != null)
                    {
                        mats[m] = validSiblingMat;
                        changed = true;
                        continue;
                    }

                    Texture albedo = ExtractAlbedoTexture(mat);
                    Texture normal = ExtractNormalTexture(mat);
                    Texture emissionTex = mat != null && mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
                    Color currentCol = ExtractColor(mat, Color.white);

                    bool normalMistakenAsAlbedo = albedo != null && IsLikelyNormalMapName(albedo.name);
                    if (normalMistakenAsAlbedo)
                    {
                        if (normal == null) normal = albedo;
                        albedo = null;
                    }

                    // Nếu sub-mesh của BlightDrone có texture riêng theo tên bộ phận (Legs / Eyes / Pincers)
                    if (albedo == null)
                    {
                        albedo = TryResolveSubmeshSpecificTexture(root.name, r.gameObject.name, mat != null ? mat.name : "") ?? fallbackAlbedo;
                    }
                    if (normal == null && fallbackNormal != null)
                    {
                        normal = fallbackNormal;
                    }

                    bool brokenShader = mat == null || IsShaderBrokenOrMismatched(mat.shader, urpActive);
                    bool untexturedNeutral = albedo == null && tintWhiteUntextured && IsDefaultOrNeutralWhiteMaterial(mat, currentCol);
                    bool missingFallbackBinding = (ExtractAlbedoTexture(mat) == null && albedo != null) || normalMistakenAsAlbedo;
                    bool needsForceTint = forceMultiplierTint.HasValue;

                    if (!brokenShader && !untexturedNeutral && !missingFallbackBinding && !needsForceTint)
                    {
                        continue;
                    }

                    Color finalColor;
                    if (forceMultiplierTint.HasValue)
                    {
                        finalColor = forceMultiplierTint.Value;
                    }
                    else if (albedo != null)
                    {
                        // Có texture màu thật -> giữ hệ số nhân sáng tự nhiên (tránh bị tối hoặc ám xám)
                        finalColor = (normalMistakenAsAlbedo || currentCol.maxColorComponent < 0.15f)
                            ? Color.white
                            : currentCol;
                    }
                    else
                    {
                        finalColor = (untexturedNeutral || normalMistakenAsAlbedo || mat == null)
                            ? fallbackTint
                            : currentCol;
                    }

                    float smoothness = ExtractSmoothness(mat, 0.38f);
                    float metallic = mat != null && mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0.12f;

                    Material fixedMat = new Material(targetShader);
                    fixedMat.name = (mat != null ? mat.name : root.name) + "_PipelineSafe";
                    fixedMat.enableInstancing = true;

                    if (fixedMat.HasProperty("_BaseColor")) fixedMat.SetColor("_BaseColor", finalColor);
                    if (fixedMat.HasProperty("_Color")) fixedMat.SetColor("_Color", finalColor);

                    if (albedo != null)
                    {
                        if (fixedMat.HasProperty("_BaseMap")) fixedMat.SetTexture("_BaseMap", albedo);
                        if (fixedMat.HasProperty("_MainTex")) fixedMat.SetTexture("_MainTex", albedo);
                    }

                    if (normal != null && fixedMat.HasProperty("_BumpMap"))
                    {
                        fixedMat.SetTexture("_BumpMap", normal);
                        fixedMat.EnableKeyword("_NORMALMAP");
                    }

                    if (emissionTex != null && fixedMat.HasProperty("_EmissionMap"))
                    {
                        fixedMat.SetTexture("_EmissionMap", emissionTex);
                        fixedMat.EnableKeyword("_EMISSION");
                        Color emCol = (mat != null && mat.HasProperty("_EmissionColor")) ? mat.GetColor("_EmissionColor") : new Color(0.35f, 0.35f, 0.35f, 1f);
                        if (emCol.maxColorComponent < 0.05f) emCol = new Color(0.45f, 0.45f, 0.45f, 1f);
                        if (fixedMat.HasProperty("_EmissionColor")) fixedMat.SetColor("_EmissionColor", emCol);
                    }
                    else if (mat != null && mat.IsKeywordEnabled("_EMISSION") && mat.HasProperty("_EmissionColor") && fixedMat.HasProperty("_EmissionColor"))
                    {
                        Color emCol = mat.GetColor("_EmissionColor");
                        if (emCol.maxColorComponent > 0.02f)
                        {
                            fixedMat.EnableKeyword("_EMISSION");
                            fixedMat.SetColor("_EmissionColor", emCol);
                        }
                    }

                    if (fixedMat.HasProperty("_Smoothness")) fixedMat.SetFloat("_Smoothness", smoothness);
                    if (fixedMat.HasProperty("_Glossiness")) fixedMat.SetFloat("_Glossiness", smoothness);
                    if (fixedMat.HasProperty("_Metallic")) fixedMat.SetFloat("_Metallic", metallic);

                    // Bảo toàn chế độ trong suốt nếu vật liệu gốc là kính (ống tiêm, lọ huyết thanh)
                    bool wasTransparent = mat != null && (mat.renderQueue >= 2900 || (finalColor.a < 0.92f));
                    if (wasTransparent)
                    {
                        ConfigureTransparentMaterial(fixedMat, finalColor);
                    }

                    mats[m] = fixedMat;
                    changed = true;
                }

                if (changed)
                {
                    r.sharedMaterials = mats;
                }
            }
        }

        private static Material BuildCleanLitMaterial(Shader shader, Color tint, Texture albedo, Texture normal, Color? forceTint)
        {
            Material m = new Material(shader);
            m.enableInstancing = true;
            Color col = forceTint ?? (albedo != null ? Color.white : tint);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (albedo != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", albedo);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
            }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.38f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.38f);
            return m;
        }

        private static void ConfigureTransparentMaterial(Material m, Color c)
        {
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        private static bool IsMeshSurfaceRenderer(Renderer r)
        {
            if (r == null) return false;
            if (r is LineRenderer || r is TrailRenderer || r is ParticleSystemRenderer || r is SpriteRenderer)
                return false;
            return true;
        }

        private static bool IsShaderBrokenOrMismatched(Shader shader, bool urpActive)
        {
            if (shader == null || !shader.isSupported) return true;
            string sn = shader.name ?? "";
            if (sn.IndexOf("InternalErrorShader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                sn.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (urpActive)
            {
                if (sn == "Standard" ||
                    sn == "Standard (Specular setup)" ||
                    sn.StartsWith("Legacy Shaders/", StringComparison.OrdinalIgnoreCase) ||
                    sn.StartsWith("Mobile/", StringComparison.OrdinalIgnoreCase) ||
                    sn.StartsWith("Autodesk", StringComparison.OrdinalIgnoreCase) ||
                    sn.StartsWith("Nature/", StringComparison.OrdinalIgnoreCase) ||
                    sn.StartsWith("Particles/", StringComparison.OrdinalIgnoreCase) ||
                    sn.StartsWith("Unlit/", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else
            {
                if (sn.IndexOf("Universal Render Pipeline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("Shader Graphs", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsDefaultOrNeutralWhiteMaterial(Material mat, Color c)
        {
            if (mat == null) return true;
            string mn = mat.name ?? "";
            if (mn.IndexOf("Default", StringComparison.OrdinalIgnoreCase) >= 0 ||
                mn.IndexOf("lambert", StringComparison.OrdinalIgnoreCase) >= 0 ||
                mn.IndexOf("No Name", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            // Gần trắng tinh hoặc xám trung tính mặc định của FBX không gắn texture
            float maxC = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float minC = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            return (maxC - minC) < 0.035f && maxC > 0.72f;
        }

        private static bool IsLikelyNormalMapName(string texName)
        {
            if (string.IsNullOrEmpty(texName)) return false;
            return texName.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0
                || texName.IndexOf("_nrm", StringComparison.OrdinalIgnoreCase) >= 0
                || texName.IndexOf("_nor", StringComparison.OrdinalIgnoreCase) >= 0
                || texName.IndexOf("bump", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Texture ExtractAlbedoTexture(Material mat)
        {
            if (mat == null) return null;
            if (mat.HasProperty("_BaseMap"))
            {
                Texture t = mat.GetTexture("_BaseMap");
                if (t != null) return t;
            }
            if (mat.HasProperty("_MainTex"))
            {
                Texture t = mat.GetTexture("_MainTex");
                if (t != null) return t;
            }
            if (mat.HasProperty("baseColorTexture"))
            {
                Texture t = mat.GetTexture("baseColorTexture");
                if (t != null) return t;
            }
            return null;
        }

        private static Texture ExtractNormalTexture(Material mat)
        {
            if (mat == null) return null;
            if (mat.HasProperty("_BumpMap"))
            {
                Texture t = mat.GetTexture("_BumpMap");
                if (t != null) return t;
            }
            if (mat.HasProperty("normalTexture"))
            {
                Texture t = mat.GetTexture("normalTexture");
                if (t != null) return t;
            }
            return null;
        }

        private static Color ExtractColor(Material mat, Color fallback)
        {
            if (mat == null) return fallback;
            if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor");
            if (mat.HasProperty("_Color")) return mat.GetColor("_Color");
            if (mat.HasProperty("baseColorFactor")) return mat.GetColor("baseColorFactor");
            return fallback;
        }

        private static float ExtractSmoothness(Material mat, float fallback)
        {
            if (mat == null) return fallback;
            if (mat.HasProperty("_Smoothness")) return mat.GetFloat("_Smoothness");
            if (mat.HasProperty("_Glossiness")) return mat.GetFloat("_Glossiness");
            return fallback;
        }

        public static Color GetSpeciesFallbackColor(EnemyAI.EnemySpecies species, bool isSpiderBoss = false, bool isFinalBoss = false)
        {
            if (isFinalBoss || species == EnemyAI.EnemySpecies.FinalBoss)
                return new Color(0.58f, 0.14f, 0.16f, 1f);
            if (isSpiderBoss)
                return new Color(0.28f, 0.22f, 0.18f, 1f);

            switch (species)
            {
                case EnemyAI.EnemySpecies.Ant:
                    return new Color(0.68f, 0.24f, 0.14f, 1f);
                case EnemyAI.EnemySpecies.MutantBlueAnt:
                    return new Color(0.16f, 0.56f, 0.88f, 1f);
                case EnemyAI.EnemySpecies.RhinoBeetle:
                    return new Color(0.24f, 0.20f, 0.28f, 1f);
                case EnemyAI.EnemySpecies.BlightDrone:
                    return new Color(0.52f, 0.18f, 0.26f, 1f);
                case EnemyAI.EnemySpecies.Beetle:
                default:
                    return new Color(0.38f, 0.24f, 0.16f, 1f);
            }
        }

        public static Color GetItemFallbackColor(string itemId, ItemPickup.ItemType itemType)
        {
            string id = (itemId ?? "").Trim().ToLowerInvariant();
            switch (id)
            {
                case "health_syringe": return new Color(0.86f, 0.22f, 0.28f, 1f);
                case "antidote_serum": return new Color(0.18f, 0.78f, 0.52f, 1f);
                case "spider_silk": return new Color(0.78f, 0.88f, 0.94f, 1f);
                case "poison_thorn": return new Color(0.36f, 0.76f, 0.28f, 1f);
                case "poison_thorn_spear": return new Color(0.32f, 0.68f, 0.34f, 1f);
                case "long_bone": return new Color(0.86f, 0.82f, 0.72f, 1f);
                case "wood": return new Color(0.52f, 0.34f, 0.18f, 1f);
                case "stick": return new Color(0.48f, 0.32f, 0.18f, 1f);
                case "rope": return new Color(0.72f, 0.58f, 0.36f, 1f);
                case "cloth": return new Color(0.74f, 0.70f, 0.62f, 1f);
                case "stone": return new Color(0.46f, 0.48f, 0.52f, 1f);
                case "stone_hammer": return new Color(0.48f, 0.46f, 0.44f, 1f);
                case "coal": return new Color(0.18f, 0.18f, 0.20f, 1f);
                case "torch": return new Color(0.88f, 0.48f, 0.16f, 1f);
                case "ladder": return new Color(0.56f, 0.38f, 0.20f, 1f);
                case "backpack": return new Color(0.42f, 0.26f, 0.16f, 1f);
                case "gold_coin": return new Color(0.94f, 0.76f, 0.18f, 1f);
                case "serum_vial": return new Color(0.24f, 0.82f, 0.76f, 1f);
                case "catalyst_core": return new Color(0.26f, 0.74f, 0.96f, 1f);
            }

            switch (itemType)
            {
                case ItemPickup.ItemType.Health: return new Color(0.86f, 0.22f, 0.28f, 1f);
                case ItemPickup.ItemType.SpiderSilk: return new Color(0.78f, 0.88f, 0.94f, 1f);
                case ItemPickup.ItemType.PoisonThorn: return new Color(0.36f, 0.76f, 0.28f, 1f);
                case ItemPickup.ItemType.LongBone: return new Color(0.86f, 0.82f, 0.72f, 1f);
                case ItemPickup.ItemType.SerumVial: return new Color(0.24f, 0.82f, 0.76f, 1f);
                case ItemPickup.ItemType.CatalystCore: return new Color(0.26f, 0.74f, 0.96f, 1f);
                default: return new Color(0.72f, 0.62f, 0.42f, 1f);
            }
        }

        public static Texture2D LoadSpeciesAlbedoTexture(EnemyAI.EnemySpecies species, bool isSpiderBoss = false, bool isFinalBoss = false)
        {
            if (isSpiderBoss)
            {
                return LoadEditorTexture("Assets/AssetStorage/Room4/Spider/fbx/textures/Texture.png");
            }
            if (isFinalBoss || species == EnemyAI.EnemySpecies.FinalBoss)
            {
                return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/textures/Bug 1_Albedo.tga");
            }

            switch (species)
            {
                case EnemyAI.EnemySpecies.Ant:
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/Stylized Ant Character/Stylized Ant Character/Textures/ant_albedo.png");
                case EnemyAI.EnemySpecies.MutantBlueAnt:
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/Stylized Ant Character/Stylized Ant Character/Textures/ant_albedo_v2.png");
                case EnemyAI.EnemySpecies.RhinoBeetle:
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/textures/rhino_albedom.png");
                case EnemyAI.EnemySpecies.BlightDrone:
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Body_Albedo.jpeg");
                case EnemyAI.EnemySpecies.Beetle:
                default:
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/textures/Bug 1_Albedo.tga");
            }
        }

        public static Texture2D LoadSpeciesNormalTexture(EnemyAI.EnemySpecies species, bool isSpiderBoss = false, bool isFinalBoss = false)
        {
            if (isSpiderBoss) return null;
            if (isFinalBoss || species == EnemyAI.EnemySpecies.FinalBoss || species == EnemyAI.EnemySpecies.Beetle)
            {
                return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/textures/Bug 1_Normal.tga");
            }
            if (species == EnemyAI.EnemySpecies.RhinoBeetle)
            {
                return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/textures/rhino_normal.png");
            }
            return null;
        }

        private static Texture TryResolveSubmeshSpecificTexture(string rootName, string meshObjName, string matName)
        {
            string combined = $"{rootName} {meshObjName} {matName}".ToLowerInvariant();
            if (combined.Contains("blight") || combined.Contains("fireborne") || combined.Contains("drone"))
            {
                if (combined.Contains("leg"))
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Legs_Albedo.jpeg");
                if (combined.Contains("eye"))
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Eyes_Albedo.jpeg");
                if (combined.Contains("pincer") || combined.Contains("fore"))
                    return LoadEditorTexture("Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Fore_Pincers_Albed.jpeg");
            }
            return null;
        }

        private static Texture2D LoadEditorTexture(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return null;
            if (s_editorTexCache.TryGetValue(assetPath, out Texture2D cached) && cached != null)
            {
                return cached;
            }
#if UNITY_EDITOR
            Texture2D tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (tex != null)
            {
                s_editorTexCache[assetPath] = tex;
                return tex;
            }
#endif
            return null;
        }
    }
}
