using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Công cụ tự động kiểm tra và sửa lỗi toàn bộ Material & Model 3D trong dự án Project Shrink (URP Unity 6):
/// 1. Đảm bảo gói glTFast đã import toàn bộ 74 file .glb thành GameObject 3D hợp lệ (tránh lỗi mất Map / mất Model).
/// 2. Chuyển đổi mọi Material lỗi Shader (màu tím/hồng Magenta, Built-in Standard/Legacy) sang Universal Render Pipeline/Lit.
/// 3. Tạo và gắn (remap) đầy đủ Material URP/Lit kèm Texture Albedo/Normal/AO cho các model FBX/OBJ thiếu màu
///    (Spider Boss, Rhino Beetle, Blight Drone 6 bộ phận, Nightmare Beetle, Player V2, Health Syringe, Tripo FBX).
/// 4. Đồng bộ Enemy_Ant & Enemy_Beetle vào Assets/Resources để bản Build (.exe) không bị thiếu quái.
/// </summary>
[InitializeOnLoad]
public static class ProjectMaterialAndModelRepairTool
{
    private const string AutoRunBaseKey = "ProjectShrink_MaterialRepair_BaseDone_v1";
    private const string AutoRunGlbKey = "ProjectShrink_MaterialRepair_GlbDone_v1";
    private const string UrpLitShaderGuid = "933532a4fcc9baf4fa0491de14d08ed7";

    static ProjectMaterialAndModelRepairTool()
    {
        EditorApplication.delayCall += TryAutoRepairOnEditorLoad;
    }

    private static void TryAutoRepairOnEditorLoad()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
            return;

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += TryAutoRepairOnEditorLoad;
            return;
        }

        bool baseDone = SessionState.GetBool(AutoRunBaseKey, false);
        bool glbDone = SessionState.GetBool(AutoRunGlbKey, false);
        bool gltfInstalled = IsGltfFastInstalled();

        if (!baseDone)
        {
            SessionState.SetBool(AutoRunBaseKey, true);
            RunFullRepair(showDialog: false, forceReimportGlbs: false);
        }

        if (gltfInstalled && !glbDone)
        {
            SessionState.SetBool(AutoRunGlbKey, true);
            int reimported = ReimportBrokenGlbs(forceAll: false);
            if (reimported > 0)
            {
                FixAllBrokenMaterialsInProject(out int fixedAfterGlb);
                ReloadActiveSceneSafely();
                Debug.Log($"✅ [ProjectMaterialAndModelRepairTool] Đã tự động khôi phục {reimported} file .glb và sửa {fixedAfterGlb} material lỗi.");
            }
        }
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Sua Toan Bo Vat Lieu & Model (Chong Tim & Mat Model)", false, 5)]
    public static void MenuRunFullRepair()
    {
        RunFullRepair(showDialog: true, forceReimportGlbs: false);
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Reimport Tat Ca 74 Model GLB & Reload Scene", false, 6)]
    public static void MenuForceReimportAllGlbs()
    {
        if (!IsGltfFastInstalled())
        {
            EditorUtility.DisplayDialog(
                "Thiếu gói com.unity.cloud.gltfast",
                "Gói com.unity.cloud.gltfast chưa được cài đặt xong.\nHãy đợi Package Manager tải xong (đã được thêm sẵn vào Packages/manifest.json) rồi chạy lại.",
                "OK");
            return;
        }

        int count = ReimportBrokenGlbs(forceAll: true);
        FixAllBrokenMaterialsInProject(out int fixedMats);
        ReloadActiveSceneSafely();
        EditorUtility.DisplayDialog(
            "Đã Reimport Toàn Bộ Model GLB!",
            $"Đã reimport {count} file .glb, kiểm tra & sửa {fixedMats} material lỗi, và nạp lại Scene hiện tại.",
            "OK");
    }

    public static void RunFullRepair(bool showDialog, bool forceReimportGlbs)
    {
        try
        {
            EditorUtility.DisplayProgressBar("Sửa Lỗi Material & Model (1/5)", "Đang kiểm tra Render Pipeline & Normal Map...", 0.10f);
            EnsureDefaultRenderPipelineAssigned();
            int fixedNormalMaps = EnsureKnownNormalMapsImportedCorrectly();

            EditorUtility.DisplayProgressBar("Sửa Lỗi Material & Model (2/5)", "Đang tạo & gắn Material URP/Lit cho các model FBX/OBJ...", 0.35f);
            int remappedModels = RepairKnownFbxAndObjModels();

            EditorUtility.DisplayProgressBar("Sửa Lỗi Material & Model (3/5)", "Đang quét & sửa toàn bộ Material màu tím / thiếu Shader...", 0.60f);
            FixAllBrokenMaterialsInProject(out int fixedMaterials);

            EditorUtility.DisplayProgressBar("Sửa Lỗi Material & Model (4/5)", "Đang đồng bộ Prefab quái trong Resources...", 0.78f);
            int syncedResources = EnsureEnemyPrefabsInResources();

            EditorUtility.DisplayProgressBar("Sửa Lỗi Material & Model (5/5)", "Đang kiểm tra các file 3D .glb...", 0.90f);
            int reimportedGlbs = 0;
            bool gltfInstalled = IsGltfFastInstalled();
            if (gltfInstalled)
            {
                reimportedGlbs = ReimportBrokenGlbs(forceAll: forceReimportGlbs);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (reimportedGlbs > 0)
            {
                ReloadActiveSceneSafely();
            }

            string report =
                $"• Normal Map chuẩn hóa: {fixedNormalMaps}\n" +
                $"• Model FBX/OBJ đã gắn Material URP/Lit: {remappedModels}\n" +
                $"• Material lỗi Shader (tím/Built-in) đã chuyển URP: {fixedMaterials}\n" +
                $"• Prefab quái đồng bộ vào Resources: {syncedResources}\n" +
                (gltfInstalled
                    ? $"• Model .glb đã khôi phục: {reimportedGlbs}"
                    : "• Lưu ý: Package Manager đang cài com.unity.cloud.gltfast để khôi phục 74 file .glb.");

            Debug.Log("✅ [ProjectMaterialAndModelRepairTool] Hoàn tất kiểm tra & sửa lỗi:\n" + report);

            if (showDialog)
            {
                EditorUtility.DisplayDialog("Hoàn Tất Sửa Lỗi Material & Model!", report, "Tuyệt vời!");
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static bool IsGltfFastInstalled()
    {
        var importers = TypeCache.GetTypesDerivedFrom<UnityEditor.AssetImporters.ScriptedImporter>();
        for (int i = 0; i < importers.Count; i++)
        {
            string fullName = importers[i].FullName;
            if (fullName != null && fullName.IndexOf("Gltf", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static Shader GetUrpLitShader()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
        if (shader != null) return shader;

        string guidPath = AssetDatabase.GUIDToAssetPath(UrpLitShaderGuid);
        if (!string.IsNullOrEmpty(guidPath))
        {
            shader = AssetDatabase.LoadAssetAtPath<Shader>(guidPath);
            if (shader != null) return shader;
        }

        RenderPipelineAsset rp = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
        if (rp != null && rp.defaultMaterial != null && rp.defaultMaterial.shader != null)
            return rp.defaultMaterial.shader;

        return Shader.Find("Universal Render Pipeline/Lit");
    }

    private static void EnsureDefaultRenderPipelineAssigned()
    {
        if (GraphicsSettings.defaultRenderPipeline != null)
            return;

        RenderPipelineAsset pcRp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        if (pcRp != null)
        {
            GraphicsSettings.defaultRenderPipeline = pcRp;
            Debug.Log("✅ [ProjectMaterialAndModelRepairTool] Đã gán Assets/Settings/PC_RPAsset.asset làm Default Render Pipeline trong GraphicsSettings.");
        }
    }

    private static int EnsureKnownNormalMapsImportedCorrectly()
    {
        string[] normalPaths = new[]
        {
            "Assets/character_V2/tripo_node_3e936052-38ac-478d-8be0-29902ccec24b_Normal_Bake.png",
            "Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/textures/rhino_normal.png",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Body_Normal.jpeg",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Eyes_Normal.jpeg",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Fore_Pincers_Norma.jpeg",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Fore_Teeth_Normal.jpeg",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Legs_Normal.jpeg",
            "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures/Vampirical_Blight_Drone_Stinger_Normal.jpeg"
        };

        int count = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < normalPaths.Length; i++)
            {
                TextureImporter ti = AssetImporter.GetAtPath(normalPaths[i]) as TextureImporter;
                if (ti == null) continue;
                if (ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.sRGBTexture = false;
                    ti.SaveAndReimport();
                    count++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        return count;
    }

    private static int FixAllBrokenMaterialsInProject(out int fixedCount)
    {
        fixedCount = 0;
        Shader urpLit = GetUrpLitShader();
        if (urpLit == null) return 0;

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        for (int i = 0; i < matGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                continue;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            if (!NeedsUrpUpgrade(mat))
                continue;

            UpgradeMaterialToUrpLit(mat, urpLit);
            EditorUtility.SetDirty(mat);
            fixedCount++;
            Debug.Log($"🔧 [ProjectMaterialAndModelRepairTool] Đã sửa Material lỗi Shader sang URP/Lit: {path}");
        }

        return fixedCount;
    }

    private static bool NeedsUrpUpgrade(Material mat)
    {
        if (mat == null) return false;
        Shader sh = mat.shader;
        if (sh == null || !sh.isSupported) return true;

        string sn = sh.name ?? string.Empty;
        if (sn.IndexOf("InternalErrorShader", StringComparison.OrdinalIgnoreCase) >= 0 ||
            sn.IndexOf("Hidden/InternalError", StringComparison.OrdinalIgnoreCase) >= 0 ||
            sn.Equals("Standard", StringComparison.OrdinalIgnoreCase) ||
            sn.Equals("Standard (Specular setup)", StringComparison.OrdinalIgnoreCase) ||
            sn.StartsWith("Legacy Shaders/", StringComparison.OrdinalIgnoreCase) ||
            sn.StartsWith("Mobile/", StringComparison.OrdinalIgnoreCase) ||
            sn.StartsWith("Autodesk", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static void UpgradeMaterialToUrpLit(Material mat, Shader urpLit)
    {
        // Đọc các thuộc tính đã lưu (kể cả khi shader hiện tại đang là InternalErrorShader bằng SerializedObject)
        SerializedObject so = new SerializedObject(mat);
        Texture albedo = FindSavedTexture(so, "_BaseMap")
            ?? FindSavedTexture(so, "_MainTex")
            ?? FindSavedTexture(so, "baseColorTexture");
        Texture normal = FindSavedTexture(so, "_BumpMap")
            ?? FindSavedTexture(so, "normalTexture");
        Texture emission = FindSavedTexture(so, "_EmissionMap")
            ?? FindSavedTexture(so, "emissiveTexture");
        Texture occlusion = FindSavedTexture(so, "_OcclusionMap")
            ?? FindSavedTexture(so, "occlusionTexture");

        Color baseColor = FindSavedColor(so, "_BaseColor",
            FindSavedColor(so, "_Color",
                FindSavedColor(so, "baseColorFactor", Color.white)));

        bool wasTransparent = mat.renderQueue >= 2900 || baseColor.a < 0.95f;

        mat.shader = urpLit;
        mat.SetColor("_BaseColor", baseColor);
        mat.SetColor("_Color", baseColor);

        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }

        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (occlusion != null)
        {
            mat.SetTexture("_OcclusionMap", occlusion);
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        if (emission != null)
        {
            mat.SetTexture("_EmissionMap", emission);
            mat.SetColor("_EmissionColor", Color.white);
            mat.EnableKeyword("_EMISSION");
        }

        if (wasTransparent)
        {
            ConfigureTransparentUrp(mat, baseColor);
        }
    }

    private static Texture FindSavedTexture(SerializedObject so, string propName)
    {
        SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
        if (texEnvs == null || !texEnvs.isArray) return null;

        for (int i = 0; i < texEnvs.arraySize; i++)
        {
            SerializedProperty entry = texEnvs.GetArrayElementAtIndex(i);
            SerializedProperty first = entry.FindPropertyRelative("first");
            if (first != null && string.Equals(first.stringValue, propName, StringComparison.Ordinal))
            {
                SerializedProperty texProp = entry.FindPropertyRelative("second.m_Texture");
                if (texProp != null && texProp.objectReferenceValue is Texture t)
                    return t;
            }
        }
        return null;
    }

    private static Color FindSavedColor(SerializedObject so, string propName, Color fallback)
    {
        SerializedProperty colors = so.FindProperty("m_SavedProperties.m_Colors");
        if (colors == null || !colors.isArray) return fallback;

        for (int i = 0; i < colors.arraySize; i++)
        {
            SerializedProperty entry = colors.GetArrayElementAtIndex(i);
            SerializedProperty first = entry.FindPropertyRelative("first");
            if (first != null && string.Equals(first.stringValue, propName, StringComparison.Ordinal))
            {
                SerializedProperty second = entry.FindPropertyRelative("second");
                if (second != null)
                    return second.colorValue;
            }
        }
        return fallback;
    }

    private static int RepairKnownFbxAndObjModels()
    {
        Shader urpLit = GetUrpLitShader();
        if (urpLit == null) return 0;

        int remappedCount = 0;

        // 1. Spider Boss (Map 4)
        Material spiderMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/AssetStorage/Room4/Spider/SpiderBoss_URP.mat");
        if (spiderMat != null)
        {
            if (RemapAllModelMaterials("Assets/AssetStorage/Room4/Spider/fbx/model.fbx", _ => spiderMat))
                remappedCount++;
        }

        // 2. Rhino Beetle (Map 2)
        Material rhinoMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/Materials/rhino_normal.mat");
        if (rhinoMat != null)
        {
            if (RemapAllModelMaterials("Assets/enemy côn trùng/enemy côn trùng/a-rhino-beetle/a-rhino-beetle/source/rhino_beetle_study.fbx", _ => rhinoMat))
                remappedCount++;
        }

        // 3. Nightmare Beetle Base Mesh
        Material beetleMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/materials/body material.mat");
        if (beetleMat != null)
        {
            if (RemapAllModelMaterials("Assets/enemy côn trùng/enemy côn trùng/Nightmare Beetle/Nightmare Beetle/Base mesh/Base mesh.fbx", _ => beetleMat))
                remappedCount++;
        }

        // 4. Vampirical Blight Drone (6 bộ phận với Albedo + Normal + AO riêng biệt)
        if (RepairBlightDroneMaterialsAndPrefab(urpLit))
            remappedCount++;

        // 5. Player V2 (character_V2)
        Material playerMat = CreateOrUpdateUrpMaterial(
            "Assets/character_V2/Player_V2_URP.mat",
            urpLit,
            albedoPath: "Assets/character_V2/tripo_node_3e936052-38ac-478d-8be0-29902ccec24b_BaseColor.png",
            normalPath: "Assets/character_V2/tripo_node_3e936052-38ac-478d-8be0-29902ccec24b_Normal_Bake.png",
            occlusionPath: null,
            metallicPath: "Assets/character_V2/bare-chested_man_3d_model_metallic.PNG",
            baseColor: Color.white,
            metallic: 0.15f,
            smoothness: 0.42f);
        if (playerMat != null)
        {
            if (RemapAllModelMaterials("Assets/character_V2/tripo_convert_b0f0bc7c-8966-417d-8980-40dfb7dbabb6@Idle.fbx", _ => playerMat))
                remappedCount++;
        }

        // 6. Tripo FBX ở thư mục gốc Assets/
        Material tripoMat = CreateOrUpdateUrpMaterial(
            "Assets/Models/TripoModel_URP.mat",
            urpLit,
            albedoPath: "Assets/tripo_rgb_88da692e-cb16-4e86-b5ca-6561b619eaf3.png",
            normalPath: null,
            occlusionPath: null,
            metallicPath: null,
            baseColor: Color.white,
            metallic: 0.1f,
            smoothness: 0.4f);
        if (tripoMat != null)
        {
            if (RemapAllModelMaterials("Assets/tripo_convert_357eea21-0c9f-4266-acbf-1536cca0c668.fbx", _ => tripoMat))
                remappedCount++;
        }

        // 7. Health Syringe (.obj) - tách 5 material URP/Lit chuẩn để không bị Built-in Standard (tím)
        if (RepairHealthSyringeMaterials(urpLit))
            remappedCount++;

        return remappedCount;
    }

    private static bool RepairBlightDroneMaterialsAndPrefab(Shader urpLit)
    {
        const string texRoot = "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/textures";
        const string matFolder = "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/Materials";
        const string fbxPath = "Assets/enemy côn trùng/enemy côn trùng/vampirical-blight-drone/vampirical-blight-drone/source/Fireborne Blight.fbx";
        const string prefabPath = "Assets/Resources/Room2_BlightDrone.prefab";

        if (!Directory.Exists(texRoot)) return false;
        EnsureFolderRecursive(matFolder);

        Material bodyMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_Body.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Body_Albedo.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Body_Normal.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Body_AO.jpeg",
            null, Color.white, 0.18f, 0.48f);

        Material eyesMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_Eyes.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Eyes_Albedo.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Eyes_Normal.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Eyes_AO.jpeg",
            null, Color.white, 0.15f, 0.78f);

        Material pincersMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_ForePincers.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Pincers_Albed.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Pincers_Norma.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Pincers_AO.jpeg",
            null, Color.white, 0.25f, 0.52f);

        Material teethMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_ForeTeeth.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Teeth_Albedo.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Teeth_Normal.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Fore_Teeth_AO.jpeg",
            null, Color.white, 0.12f, 0.55f);

        Material legsMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_Legs.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Legs_Albedo.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Legs_Normal.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Legs_AO.jpeg",
            null, Color.white, 0.20f, 0.45f);

        Material stingerMat = CreateOrUpdateUrpMaterial($"{matFolder}/BlightDrone_Stinger.mat", urpLit,
            $"{texRoot}/Vampirical_Blight_Drone_Stinger_Albedo.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Stinger_Normal.jpeg",
            $"{texRoot}/Vampirical_Blight_Drone_Stinger_AO.jpeg",
            null, Color.white, 0.25f, 0.55f);

        Material ResolvePartMat(string name)
        {
            string l = (name ?? string.Empty).ToLowerInvariant();
            if (l.Contains("eye")) return eyesMat ?? bodyMat;
            if (l.Contains("pincer")) return pincersMat ?? bodyMat;
            if (l.Contains("tooth") || l.Contains("teeth") || l.Contains("jaw") || l.Contains("mandible")) return teethMat ?? bodyMat;
            if (l.Contains("leg")) return legsMat ?? bodyMat;
            if (l.Contains("sting")) return stingerMat ?? bodyMat;
            return bodyMat;
        }

        bool changed = RemapAllModelMaterials(fbxPath, ResolvePartMat);

        if (File.Exists(prefabPath) && bodyMat != null)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            if (prefabRoot != null)
            {
                bool prefabModified = false;
                Renderer[] renderers = prefabRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null) continue;
                    Material target = ResolvePartMat(r.gameObject.name);
                    if (target == null) continue;

                    Material[] mats = r.sharedMaterials;
                    bool slotChanged = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != target)
                        {
                            mats[m] = target;
                            slotChanged = true;
                        }
                    }
                    if (slotChanged)
                    {
                        r.sharedMaterials = mats;
                        prefabModified = true;
                    }
                }

                if (prefabModified)
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
                    changed = true;
                }
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        return changed;
    }

    private static bool RepairHealthSyringeMaterials(Shader urpLit)
    {
        const string objPath = "Assets/health_syringe.obj";
        const string matFolder = "Assets/Prefabs/HealthSyringe_Materials";
        if (!File.Exists(objPath)) return false;

        EnsureFolderRecursive(matFolder);

        Material needle = CreateOrUpdateUrpMaterial($"{matFolder}/Mat_Needle.mat", urpLit, null, null, null, null,
            new Color(0.85f, 0.88f, 0.90f, 1f), 0.85f, 0.78f);
        Material plastic = CreateOrUpdateUrpMaterial($"{matFolder}/Mat_Plastic.mat", urpLit, null, null, null, null,
            new Color(0.92f, 0.95f, 0.98f, 1f), 0.05f, 0.62f);
        Material glass = CreateOrUpdateUrpMaterial($"{matFolder}/Mat_Glass.mat", urpLit, null, null, null, null,
            new Color(0.60f, 0.85f, 0.90f, 0.42f), 0.10f, 0.90f, transparent: true);
        Material liquid = CreateOrUpdateUrpMaterial($"{matFolder}/Mat_Liquid.mat", urpLit, null, null, null, null,
            new Color(0.10f, 0.95f, 0.35f, 0.88f), 0.05f, 0.75f, transparent: true,
            emissionColor: new Color(0.08f, 0.75f, 0.28f, 1f));
        Material rubber = CreateOrUpdateUrpMaterial($"{matFolder}/Mat_Rubber.mat", urpLit, null, null, null, null,
            new Color(0.20f, 0.22f, 0.25f, 1f), 0.0f, 0.25f);

        return RemapAllModelMaterials(objPath, matName =>
        {
            string l = (matName ?? string.Empty).ToLowerInvariant();
            if (l.Contains("needle")) return needle;
            if (l.Contains("glass")) return glass;
            if (l.Contains("liquid")) return liquid;
            if (l.Contains("rubber")) return rubber;
            return plastic;
        });
    }

    private static bool RemapAllModelMaterials(string modelAssetPath, Func<string, Material> resolver)
    {
        if (!File.Exists(modelAssetPath)) return false;
        ModelImporter mi = AssetImporter.GetAtPath(modelAssetPath) as ModelImporter;
        if (mi == null) return false;

        HashSet<string> matNames = new HashSet<string>(StringComparer.Ordinal);
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(modelAssetPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Material subMat && !string.IsNullOrEmpty(subMat.name))
            {
                matNames.Add(subMat.name);
            }
        }

        Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> extMap = mi.GetExternalObjectMap();
        foreach (var kv in extMap)
        {
            if (kv.Key.type == typeof(Material) && !string.IsNullOrEmpty(kv.Key.name))
            {
                matNames.Add(kv.Key.name);
            }
        }

        if (matNames.Count == 0)
            return false;

        bool anyChange = false;
        foreach (string matName in matNames)
        {
            Material target = resolver(matName);
            if (target == null) continue;

            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), matName);
            if (!extMap.TryGetValue(id, out UnityEngine.Object existing) || existing != target)
            {
                mi.AddRemap(id, target);
                anyChange = true;
            }
        }

        if (anyChange)
        {
            mi.SaveAndReimport();
        }
        return anyChange;
    }

    private static Material CreateOrUpdateUrpMaterial(
        string matPath,
        Shader urpLit,
        string albedoPath,
        string normalPath,
        string occlusionPath,
        string metallicPath,
        Color baseColor,
        float metallic,
        float smoothness,
        bool transparent = false,
        Color? emissionColor = null)
    {
        string dir = Path.GetDirectoryName(matPath)?.Replace('\\', '/');
        if (!string.IsNullOrEmpty(dir))
            EnsureFolderRecursive(dir);

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool isNew = mat == null;
        if (isNew)
        {
            mat = new Material(urpLit);
            mat.name = Path.GetFileNameWithoutExtension(matPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        Texture2D albedo = !string.IsNullOrEmpty(albedoPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) : null;
        Texture2D normal = !string.IsNullOrEmpty(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;
        Texture2D occlusion = !string.IsNullOrEmpty(occlusionPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(occlusionPath) : null;
        Texture2D metallicTex = !string.IsNullOrEmpty(metallicPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(metallicPath) : null;

        mat.SetColor("_BaseColor", baseColor);
        mat.SetColor("_Color", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;

        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_MainTex", albedo);
        }

        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (occlusion != null)
        {
            mat.SetTexture("_OcclusionMap", occlusion);
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        if (metallicTex != null)
        {
            mat.SetTexture("_MetallicGlossMap", metallicTex);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        if (emissionColor.HasValue)
        {
            mat.SetColor("_EmissionColor", emissionColor.Value);
            mat.EnableKeyword("_EMISSION");
        }

        if (transparent)
        {
            ConfigureTransparentUrp(mat, baseColor);
        }

        if (isNew)
            AssetDatabase.CreateAsset(mat, matPath);
        else
            EditorUtility.SetDirty(mat);

        return mat;
    }

    private static void ConfigureTransparentUrp(Material m, Color baseColor)
    {
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetColor("_BaseColor", baseColor);
    }

    private static int EnsureEnemyPrefabsInResources()
    {
        EnsureFolderRecursive("Assets/Resources");
        int copied = 0;

        string[,] pairs = new string[,]
        {
            { "Assets/Prefabs/Enemy_Ant.prefab", "Assets/Resources/Enemy_Ant.prefab" },
            { "Assets/Prefabs/Enemy_Beetle.prefab", "Assets/Resources/Enemy_Beetle.prefab" }
        };

        for (int i = 0; i < pairs.GetLength(0); i++)
        {
            string src = pairs[i, 0];
            string dst = pairs[i, 1];
            if (File.Exists(src) && !File.Exists(dst))
            {
                if (AssetDatabase.CopyAsset(src, dst))
                {
                    copied++;
                    Debug.Log($"✅ [ProjectMaterialAndModelRepairTool] Đã đồng bộ '{src}' -> '{dst}' cho bản Build.");
                }
            }
        }
        return copied;
    }

    private static int ReimportBrokenGlbs(bool forceAll)
    {
        if (!Directory.Exists("Assets")) return 0;

        string[] glbFiles = Directory.GetFiles("Assets", "*.glb", SearchOption.AllDirectories);
        int count = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < glbFiles.Length; i++)
            {
                string assetPath = glbFiles[i].Replace('\\', '/');
                UnityEngine.Object mainObj = AssetDatabase.LoadMainAssetAtPath(assetPath);
                if (forceAll || mainObj == null || !(mainObj is GameObject))
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    count++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        return count;
    }

    private static void ReloadActiveSceneSafely()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var active = EditorSceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(active.path) && File.Exists(active.path))
        {
            EditorSceneManager.OpenScene(active.path, OpenSceneMode.Single);
        }
    }

    private static void EnsureFolderRecursive(string folderPath)
    {
        folderPath = folderPath.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(folderPath))
            return;

        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
