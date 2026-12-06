using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Công cụ khôi phục chất lượng hiển thị (màu sắc sRGB trung thực, độ nét 4K Aniso 16x,
/// normal map nổi 3D từ rãnh vân ZBrush, tách Material URP/Lit độc lập khỏi FBX,
/// tính lại Normal cạnh cứng và cân chỉnh ánh sáng nội thất + ReflectionProbe)
/// cho mô hình phòng thí nghiệm Map 5 (Assets/map5 test).
/// </summary>
[InitializeOnLoad]
public static class Map5ZBrushVisualFixer
{
    private const string Map5RootFolder = "Assets/map5 test/map5 test";
    private const string Map5FbxPath = "Assets/map5 test/map5 test/map5 test.fbx";
    private const string NormalsFolder = "Assets/map5 test/map5 test/Normals";
    private const string EmissionsFolder = "Assets/map5 test/map5 test/Emissions";
    private const string MaterialsFolder = "Assets/map5 test/map5 test/Materials";
    private const string AutoRunSessionKey = "Map5ZBrushVisualFixer_AutoApplied_v3";
    private const string UrpLitShaderGuid = "933532a4fcc9baf4fa0491de14d08ed7";
    private const int GeneratedNormalSize = 1024;
    private const int GeneratedEmissionSize = 512;

    private struct MaterialPreset
    {
        public float Metallic;
        public float Smoothness;
        public float BumpScale;
        public bool EmitBrightParts;
        public Color EmissionTint;
    }

    static Map5ZBrushVisualFixer()
    {
        EditorApplication.delayCall += AutoApplyFirstTimeIfNeeded;
    }

    private static void AutoApplyFirstTimeIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
            return;

        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += AutoApplyFirstTimeIfNeeded;
            return;
        }

        if (SessionState.GetBool(AutoRunSessionKey, false))
            return;

        if (!File.Exists(Map5FbxPath))
            return;

        if (AreExtractedAssetsReady())
        {
            SessionState.SetBool(AutoRunSessionKey, true);
            return;
        }

        FixMap5VisualsInternal(showDialog: false);
        if (AreExtractedAssetsReady())
        {
            SessionState.SetBool(AutoRunSessionKey, true);
        }
    }

    [MenuItem("Tools/Map 5/Khôi Phục Độ Nét & Màu Sắc Map 5 (ZBrush Fix)", false, 100)]
    public static void FixMap5VisualsMenu()
    {
        FixMap5VisualsInternal(showDialog: true);
    }

    [MenuItem("Tools/Map 5/Cân Chỉnh Ánh Sáng Scene Cho Map 5", false, 101)]
    public static void ApplySceneLightingMenu()
    {
        GameObject map5 = FindMap5InActiveScene();
        if (map5 == null)
        {
            EditorUtility.DisplayDialog(
                "Không tìm thấy Map 5 trong Scene",
                "Không thấy GameObject 'map5 test' trong Scene đang mở. Hãy kéo 'map5 test.fbx' vào Scene rồi bấm lại.",
                "OK");
            return;
        }

        ApplySceneVisualsAndLights(map5);
        Debug.Log("✅ [Map5ZBrushVisualFixer] Đã cân chỉnh lại vị trí, hệ thống đèn nội thất và ReflectionProbe cho Map 5!");
    }

    private static bool AreExtractedAssetsReady()
    {
        if (!Directory.Exists(MaterialsFolder) || !Directory.Exists(NormalsFolder))
            return false;

        int matCount = Directory.GetFiles(MaterialsFolder, "*.mat", SearchOption.TopDirectoryOnly).Length;
        int nrmCount = Directory.GetFiles(NormalsFolder, "*_NRM.png", SearchOption.TopDirectoryOnly).Length;
        return matCount >= 55 && nrmCount >= 55;
    }

    private static void FixMap5VisualsInternal(bool showDialog)
    {
        try
        {
            EnsureFolderRecursive(NormalsFolder);
            EnsureFolderRecursive(EmissionsFolder);
            EnsureFolderRecursive(MaterialsFolder);

            EditorUtility.DisplayProgressBar("Map 5 ZBrush Fix (1/4)", "Đang nâng cấp 55 Texture 4K & khử mờ góc nghiêng...", 0.10f);
            int upgradedTextures = UpgradeSourceTgaTextures();

            EditorUtility.DisplayProgressBar("Map 5 ZBrush Fix (2/4)", "Đang trích xuất Normal Map 3D & mặt nạ phát sáng từ 55 texture 4K...", 0.35f);
            int generatedMaps = GenerateNormalAndEmissionMaps();

            EditorUtility.DisplayProgressBar("Map 5 ZBrush Fix (3/4)", "Đang tạo 55 Material URP/Lit chuẩn sáng trắng & tính lại Normal FBX...", 0.72f);
            int remappedMaterials = ExtractMaterialsAndReimportFbx();

            EditorUtility.DisplayProgressBar("Map 5 ZBrush Fix (4/4)", "Đang bố trí ánh sáng nội thất & ReflectionProbe trong Scene...", 0.92f);
            GameObject map5InScene = FindMap5InActiveScene();
            if (map5InScene != null)
            {
                ApplySceneVisualsAndLights(map5InScene);
            }

            AssetDatabase.SaveAssets();

            string summary =
                $"Hoàn tất khôi phục Map 5 ZBrush: {upgradedTextures} TGA tối ưu 4K Aniso 16x, " +
                $"{generatedMaps} map 3D Normal/Emission mới, {remappedMaterials} Material URP/Lit (_BaseColor=White) gắn vào FBX" +
                (map5InScene != null ? " + hệ thống đèn & ReflectionProbe trong Scene!" : ".");

            Debug.Log("✅ [Map5ZBrushVisualFixer] " + summary);

            if (showDialog)
            {
                EditorUtility.DisplayDialog("Đã Khôi Phục Đồ Họa Map 5!", summary, "OK");
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static int UpgradeSourceTgaTextures()
    {
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { Map5RootFolder });
        int upgradedCount = 0;

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                if (!path.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
                    continue;

                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null)
                    continue;

                bool changed = false;
                if (ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; changed = true; }
                if (ti.anisoLevel < 16) { ti.anisoLevel = 16; changed = true; }
                if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; changed = true; }
                if (!ti.ignoreMipmapLimit) { ti.ignoreMipmapLimit = true; changed = true; }
                if (!ti.sRGBTexture) { ti.sRGBTexture = true; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    changed = true;
                }
                if (ti.mipMapBias > -0.30f)
                {
                    ti.mipMapBias = -0.35f;
                    changed = true;
                }

                if (changed)
                {
                    ti.SaveAndReimport();
                    upgradedCount++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        return upgradedCount;
    }

    private static int GenerateNormalAndEmissionMaps()
    {
        string[] tgaFiles = Directory.GetFiles(Map5RootFolder, "*.tga", SearchOption.TopDirectoryOnly);
        Array.Sort(tgaFiles, StringComparer.OrdinalIgnoreCase);

        List<string> createdAssetPaths = new List<string>();
        Texture2D scratchNormalTex = new Texture2D(GeneratedNormalSize, GeneratedNormalSize, TextureFormat.RGBA32, false, true);
        Texture2D scratchEmissionTex = new Texture2D(GeneratedEmissionSize, GeneratedEmissionSize, TextureFormat.RGBA32, false, false);

        try
        {
            for (int i = 0; i < tgaFiles.Length; i++)
            {
                string tgaPath = tgaFiles[i].Replace('\\', '/');
                string baseName = StripTxtrSuffix(Path.GetFileNameWithoutExtension(tgaPath));
                string nrmAssetPath = $"{NormalsFolder}/{baseName}_NRM.png";
                MaterialPreset preset = GetMaterialPreset(baseName);
                string emisAssetPath = $"{EmissionsFolder}/{baseName}_EMIS.png";

                bool needNormal = !File.Exists(nrmAssetPath);
                bool needEmission = preset.EmitBrightParts && !File.Exists(emisAssetPath);
                if (!needNormal && !needEmission)
                    continue;

                float progress = 0.35f + 0.32f * ((float)i / Math.Max(1, tgaFiles.Length));
                EditorUtility.DisplayProgressBar("Map 5 ZBrush Fix (2/4)", $"Đang tạo chi tiết 3D cho: {baseName} ({i + 1}/{tgaFiles.Length})", progress);

                if (!ReadDownsampledTga(tgaPath, GeneratedNormalSize, out float[] lum, out Color32[] rgbDownsampled))
                    continue;

                if (needNormal)
                {
                    Color32[] normalPixels = BuildHighPassTangentNormals(lum, GeneratedNormalSize, GeneratedNormalSize, strength: 3.4f);
                    scratchNormalTex.SetPixels32(normalPixels);
                    scratchNormalTex.Apply(false, false);
                    File.WriteAllBytes(nrmAssetPath, scratchNormalTex.EncodeToPNG());
                    createdAssetPaths.Add(nrmAssetPath);
                }

                if (needEmission)
                {
                    Color32[] emisPixels = BuildThresholdedEmissionMask(
                        rgbDownsampled,
                        GeneratedNormalSize,
                        GeneratedEmissionSize,
                        baseName.StartsWith("den", StringComparison.OrdinalIgnoreCase));
                    scratchEmissionTex.SetPixels32(emisPixels);
                    scratchEmissionTex.Apply(false, false);
                    File.WriteAllBytes(emisAssetPath, scratchEmissionTex.EncodeToPNG());
                    createdAssetPaths.Add(emisAssetPath);
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(scratchNormalTex);
            UnityEngine.Object.DestroyImmediate(scratchEmissionTex);
        }

        if (createdAssetPaths.Count == 0)
            return 0;

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < createdAssetPaths.Count; i++)
            {
                string assetPath = createdAssetPaths[i];
                TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (ti == null)
                    continue;

                bool isNormal = assetPath.EndsWith("_NRM.png", StringComparison.OrdinalIgnoreCase);
                if (isNormal)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.maxTextureSize = GeneratedNormalSize;
                    ti.filterMode = FilterMode.Trilinear;
                    ti.anisoLevel = 8;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                }
                else
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = true;
                    ti.maxTextureSize = GeneratedEmissionSize;
                    ti.filterMode = FilterMode.Bilinear;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                }

                ti.SaveAndReimport();
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        return createdAssetPaths.Count;
    }

    private static bool ReadDownsampledTga(string tgaPath, int dstSize, out float[] outLum, out Color32[] outRgb)
    {
        outLum = null;
        outRgb = null;

        byte[] bytes = File.ReadAllBytes(tgaPath);
        if (bytes.Length < 18)
            return false;

        int idLen = bytes[0];
        int imgType = bytes[2];
        int srcW = bytes[12] | (bytes[13] << 8);
        int srcH = bytes[14] | (bytes[15] << 8);
        int bpp = bytes[16];
        bool topDown = (bytes[17] & 0x20) != 0;

        if (imgType != 2 || (bpp != 24 && bpp != 32) || srcW < dstSize || srcH < dstSize)
            return false;

        int channels = bpp / 8;
        int dataOffset = 18 + idLen;
        int blockX = srcW / dstSize;
        int blockY = srcH / dstSize;
        if (bytes.Length < dataOffset + srcW * srcH * channels)
            return false;

        float[] lum = new float[dstSize * dstSize];
        Color32[] rgb = new Color32[dstSize * dstSize];
        float invSamples = 1f / (blockX * blockY * 255f);
        int sampleCount = blockX * blockY;

        Parallel.For(0, dstSize, dy =>
        {
            int dstRowOffset = dy * dstSize;
            int srcYBase = topDown ? (srcH - 1 - dy * blockY) : (dy * blockY);

            for (int dx = 0; dx < dstSize; dx++)
            {
                int srcXBase = dx * blockX;
                int sumR = 0;
                int sumG = 0;
                int sumB = 0;

                for (int sy = 0; sy < blockY; sy++)
                {
                    int row = topDown ? (srcYBase - sy) : (srcYBase + sy);
                    int rowByteOffset = dataOffset + (row * srcW + srcXBase) * channels;
                    for (int sx = 0; sx < blockX; sx++)
                    {
                        int px = rowByteOffset + sx * channels;
                        sumB += bytes[px];
                        sumG += bytes[px + 1];
                        sumR += bytes[px + 2];
                    }
                }

                float rf = sumR * invSamples;
                float gf = sumG * invSamples;
                float bf = sumB * invSamples;
                lum[dstRowOffset + dx] = 0.299f * rf + 0.587f * gf + 0.114f * bf;
                rgb[dstRowOffset + dx] = new Color32(
                    (byte)(sumR / sampleCount),
                    (byte)(sumG / sampleCount),
                    (byte)(sumB / sampleCount),
                    255);
            }
        });

        outLum = lum;
        outRgb = rgb;
        return true;
    }

    private static Color32[] BuildHighPassTangentNormals(float[] lum, int width, int height, float strength)
    {
        // Chỉ giữ lại chênh lệch độ sáng cục bộ (rãnh ghép tấm kim loại, đinh tán, viền chạm)
        // bằng lọc tách trục H+V để nhanh và tránh tạo mặt phồng giả trên các mảng màu ZBrush.
        float[] blurH = new float[width * height];
        Parallel.For(0, height, y =>
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int xMin = Math.Max(0, x - 3);
                int xMax = Math.Min(width - 1, x + 3);
                float sum = 0f;
                for (int kx = xMin; kx <= xMax; kx++)
                {
                    sum += lum[row + kx];
                }
                blurH[row + x] = sum / (xMax - xMin + 1);
            }
        });

        float[] highPass = new float[width * height];
        Parallel.For(0, height, y =>
        {
            int yMin = Math.Max(0, y - 3);
            int yMax = Math.Min(height - 1, y + 3);
            int invCount = yMax - yMin + 1;
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                float sum = 0f;
                for (int ky = yMin; ky <= yMax; ky++)
                {
                    sum += blurH[ky * width + x];
                }
                highPass[row + x] = lum[row + x] - (sum / invCount);
            }
        });

        Color32[] pixels = new Color32[width * height];
        Parallel.For(0, height, y =>
        {
            int ym = Math.Max(0, y - 1);
            int yp = Math.Min(height - 1, y + 1);
            for (int x = 0; x < width; x++)
            {
                int xm = Math.Max(0, x - 1);
                int xp = Math.Min(width - 1, x + 1);

                float tl = highPass[ym * width + xm];
                float t  = highPass[ym * width + x];
                float tr = highPass[ym * width + xp];
                float l  = highPass[y  * width + xm];
                float r  = highPass[y  * width + xp];
                float bl = highPass[yp * width + xm];
                float b  = highPass[yp * width + x];
                float br = highPass[yp * width + xp];

                float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                float dY = (bl + 2f * b + br) - (tl + 2f * t + tr);

                Vector3 n = new Vector3(-dX * strength, -dY * strength, 1f).normalized;
                pixels[y * width + x] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                    255);
            }
        });

        return pixels;
    }

    private static Color32[] BuildThresholdedEmissionMask(Color32[] srcRgb, int srcSize, int dstSize, bool isLampStrip)
    {
        Color32[] outPixels = new Color32[dstSize * dstSize];
        int step = Math.Max(1, srcSize / dstSize);

        for (int y = 0; y < dstSize; y++)
        {
            int sy = Math.Min(srcSize - 1, y * step);
            for (int x = 0; x < dstSize; x++)
            {
                int sx = Math.Min(srcSize - 1, x * step);
                Color32 c = srcRgb[sy * srcSize + sx];
                float r = c.r / 255f;
                float g = c.g / 255f;
                float b = c.b / 255f;
                float lum = 0.299f * r + 0.587f * g + 0.114f * b;

                // Chỉ lọc phần bóng đèn sáng hoặc ống chất lỏng phát quang, giữ khung kim loại tối = 0
                float factor;
                if (isLampStrip)
                {
                    factor = Mathf.InverseLerp(0.56f, 0.78f, lum);
                }
                else
                {
                    float purpleGlow = Mathf.Max(0f, b - g * 0.85f) + Mathf.Max(0f, r - g * 0.85f);
                    factor = Mathf.InverseLerp(0.55f, 0.78f, lum) * Mathf.InverseLerp(0.08f, 0.35f, purpleGlow);
                }

                factor = Mathf.Clamp01(factor);
                outPixels[y * dstSize + x] = new Color32(
                    (byte)Mathf.RoundToInt(c.r * factor),
                    (byte)Mathf.RoundToInt(c.g * factor),
                    (byte)Mathf.RoundToInt(c.b * factor),
                    255);
            }
        }

        return outPixels;
    }

    private static Shader TryFindUrpLitShader(string fbxPath)
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
        if (shader != null)
            return shader;

        string guidPath = AssetDatabase.GUIDToAssetPath(UrpLitShaderGuid);
        if (!string.IsNullOrEmpty(guidPath))
        {
            shader = AssetDatabase.LoadAssetAtPath<Shader>(guidPath);
            if (shader != null)
                return shader;
        }

        RenderPipelineAsset rp = QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline ?? GraphicsSettings.defaultRenderPipeline;
        if (rp != null && rp.defaultMaterial != null && rp.defaultMaterial.shader != null)
            return rp.defaultMaterial.shader;

        shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader != null)
            return shader;

        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Material m && m.shader != null)
                return m.shader;
        }

        return null;
    }

    private static int ExtractMaterialsAndReimportFbx()
    {
        ModelImporter mi = AssetImporter.GetAtPath(Map5FbxPath) as ModelImporter;
        if (mi == null)
            return 0;

        Shader urpLit = TryFindUrpLitShader(Map5FbxPath);
        if (urpLit == null)
        {
            Debug.LogError("[Map5ZBrushVisualFixer] Không tìm thấy Shader 'Universal Render Pipeline/Lit' (kể cả qua AssetDatabase GUID / RenderPipelineAsset).");
            return 0;
        }

        // Tạo/cập nhật 55 file .mat độc lập (gồm cả sub-asset chưa remap lẫn material đã remap từ trước)
        // để khắc phục hoàn toàn lỗi FBX ZBrush gán DiffuseColor=(0.5, 0.5, 0.5) & Specular=(0, 0, 0).
        HashSet<string> materialNames = new HashSet<string>(StringComparer.Ordinal);
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(Map5FbxPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Material subMat)
            {
                materialNames.Add(subMat.name);
            }
        }

        Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> extMap = mi.GetExternalObjectMap();
        foreach (AssetImporter.SourceAssetIdentifier key in extMap.Keys)
        {
            if (key.type == typeof(Material) && !string.IsNullOrEmpty(key.name))
            {
                materialNames.Add(key.name);
            }
        }

        int remapped = 0;
        foreach (string matName in materialNames)
        {
            Material extMat = CreateOrUpdateExternalMaterial(matName, urpLit);
            if (extMat != null)
            {
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), extMat);
                remapped++;
            }
        }

        mi.importNormals = ModelImporterNormals.Calculate;
        mi.normalCalculationMode = ModelImporterNormalCalculationMode.AreaAndAngleWeighted;
        mi.normalSmoothingAngle = 38f;
        mi.indexFormat = ModelImporterIndexFormat.UInt32;
        mi.importVertexColors = true;
        mi.SaveAndReimport();

        return remapped;
    }

    private static Material CreateOrUpdateExternalMaterial(string matName, Shader urpLit)
    {
        string matPath = $"{MaterialsFolder}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool isNew = mat == null;

        if (isNew)
        {
            mat = new Material(urpLit);
            mat.name = matName;
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Map5RootFolder}/{matName}_TXTR.tga");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NormalsFolder}/{matName}_NRM.png");
        Texture2D emission = AssetDatabase.LoadAssetAtPath<Texture2D>($"{EmissionsFolder}/{matName}_EMIS.png");

        MaterialPreset preset = GetMaterialPreset(matName);

        mat.SetTexture("_BaseMap", albedo);
        mat.SetTexture("_MainTex", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", preset.Metallic);
        mat.SetFloat("_Smoothness", preset.Smoothness);

        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", preset.BumpScale);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.DisableKeyword("_NORMALMAP");
        }

        if (preset.EmitBrightParts && emission != null)
        {
            mat.SetTexture("_EmissionMap", emission);
            mat.SetColor("_EmissionColor", preset.EmissionTint);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.SetTexture("_EmissionMap", null);
            mat.SetColor("_EmissionColor", Color.black);
            mat.DisableKeyword("_EMISSION");
        }

        if (isNew)
        {
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            EditorUtility.SetDirty(mat);
        }

        return mat;
    }

    private static MaterialPreset GetMaterialPreset(string name)
    {
        string lower = name.ToLowerInvariant();

        if (lower.StartsWith("den"))
        {
            return new MaterialPreset
            {
                Metallic = 0.25f,
                Smoothness = 0.65f,
                BumpScale = 0.45f,
                EmitBrightParts = true,
                EmissionTint = new Color(1.05f, 1.15f, 1.05f),
            };
        }

        if (lower.StartsWith("ong_nghiem"))
        {
            return new MaterialPreset
            {
                Metallic = 0.20f,
                Smoothness = 0.78f,
                BumpScale = 0.42f,
                EmitBrightParts = true,
                EmissionTint = new Color(1.05f, 0.80f, 1.25f),
            };
        }

        if (lower.StartsWith("nen_kim_loai"))
        {
            return new MaterialPreset
            {
                Metallic = 0.42f,
                Smoothness = 0.48f,
                BumpScale = 0.55f,
                EmitBrightParts = false,
                EmissionTint = Color.black,
            };
        }

        if (lower.StartsWith("hop_") || lower.StartsWith("tu_ke") || lower.StartsWith("futuristic_table"))
        {
            return new MaterialPreset
            {
                Metallic = 0.35f,
                Smoothness = 0.56f,
                BumpScale = 0.58f,
                EmitBrightParts = false,
                EmissionTint = Color.black,
            };
        }

        return new MaterialPreset
        {
            Metallic = 0.10f,
            Smoothness = 0.48f,
            BumpScale = 0.24f,
            EmitBrightParts = false,
            EmissionTint = Color.black,
        };
    }

    private static void ApplySceneVisualsAndLights(GameObject map5Root)
    {
        Undo.RecordObject(map5Root.transform, "Fix Map5 Position & Lighting");

        // Đưa mô hình về gốc (0,0,0) để tránh sai số dấu chấm động DirectX ở tọa độ hàng chục nghìn mét
        if (map5Root.transform.position.magnitude > 500f)
        {
            map5Root.transform.position = Vector3.zero;
        }

        SyncAnyStaleSceneMaterials(map5Root);
        Bounds totalBounds = CalculateRendererBounds(map5Root);

        Transform existingRig = map5Root.transform.Find("Map5_ZBrush_InteriorLights");
        if (existingRig != null)
        {
            Undo.DestroyObjectImmediate(existingRig.gameObject);
        }

        GameObject lightRig = new GameObject("Map5_ZBrush_InteriorLights");
        Undo.RegisterCreatedObjectUndo(lightRig, "Create Map5 Interior Lights");
        lightRig.transform.SetParent(map5Root.transform, false);

        Vector3 center = totalBounds.center;
        Vector3 ext = totalBounds.extents;
        Vector3 size = totalBounds.size;

        // Tỉ lệ bình phương nghịch đảo theo kích thước phòng thực tế (4.15 x 1.04 x 2.86m ở scale=1)
        float scaleFactor = Mathf.Max(0.5f, size.y / 1.04f);
        float invSqScale = scaleFactor * scaleFactor;
        float roomDiag = size.magnitude;

        // Chỉ dùng 1 đèn Spot chính đổ bóng mềm (1 pass shadow thay vì 6x5=30 pass trên 10.6M đỉnh)
        GameObject keyGo = new GameObject("LabCeilingKey_Spot");
        keyGo.transform.SetParent(lightRig.transform, true);
        keyGo.transform.position = new Vector3(center.x, totalBounds.max.y - size.y * 0.12f, center.z);
        keyGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Light keyLight = keyGo.AddComponent<Light>();
        keyLight.type = LightType.Spot;
        keyLight.color = new Color(0.96f, 0.98f, 1.00f);
        keyLight.intensity = 1.85f * invSqScale;
        keyLight.range = Mathf.Max(5f, roomDiag * 1.4f);
        keyLight.spotAngle = 152f;
        keyLight.innerSpotAngle = 90f;
        keyLight.shadows = LightShadows.Soft;
        keyLight.shadowResolution = LightShadowResolution.VeryHigh;
        keyLight.shadowBias = 0.004f;
        keyLight.shadowNormalBias = 0.04f;

        // 4 đèn phụ chiếu góc phòng + 1 đèn hắt trần để trần kim loại không bị tối đen
        float fillIntensity = 0.85f * invSqScale;
        float fillRange = Mathf.Max(4f, roomDiag * 1.15f);
        AddPointFillLight(lightRig.transform, "LabFill_NW", center + new Vector3(-ext.x * 0.52f, ext.y * 0.35f,  ext.z * 0.45f), new Color(0.88f, 0.94f, 1.00f), fillIntensity, fillRange);
        AddPointFillLight(lightRig.transform, "LabFill_NE", center + new Vector3( ext.x * 0.52f, ext.y * 0.35f,  ext.z * 0.45f), new Color(1.00f, 0.95f, 0.90f), fillIntensity, fillRange);
        AddPointFillLight(lightRig.transform, "LabFill_SW", center + new Vector3(-ext.x * 0.52f, ext.y * 0.35f, -ext.z * 0.45f), new Color(0.94f, 0.90f, 1.00f), fillIntensity, fillRange);
        AddPointFillLight(lightRig.transform, "LabFill_SE", center + new Vector3( ext.x * 0.52f, ext.y * 0.35f, -ext.z * 0.45f), new Color(0.88f, 0.95f, 1.00f), fillIntensity, fillRange);
        AddPointFillLight(lightRig.transform, "LabFloorBounce_CeilingFill", center + new Vector3(0f, -ext.y * 0.45f, 0f), new Color(0.92f, 0.94f, 1.00f), 0.65f * invSqScale, fillRange);

        // ReflectionProbe dạng hộp bên trong phòng giúp cạnh kim loại bắt sáng kiểu MatCap ZBrush
        GameObject probeGo = new GameObject("Map5_Lab_ReflectionProbe");
        probeGo.transform.SetParent(lightRig.transform, true);
        probeGo.transform.position = center;
        ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.boxProjection = true;
        probe.resolution = 256;
        probe.intensity = 1.1f;
        probe.size = new Vector3(Mathf.Max(2f, size.x * 1.15f), Mathf.Max(1.5f, size.y * 1.25f), Mathf.Max(2f, size.z * 1.15f));
        probe.RenderProbe();

        // Nâng ánh sáng môi trường hướng trần (AmbientGroundColor từ 0.04 -> 0.22) để mặt dưới trần nhà không bị đen kịt
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.32f, 0.35f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.26f, 0.28f, 0.35f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.22f, 0.28f);

        EditorSceneManager.MarkSceneDirty(map5Root.scene);

        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.sceneLighting = true;
            Selection.activeGameObject = map5Root;
            SceneView.lastActiveSceneView.FrameSelected();
        }
    }

    private static void SyncAnyStaleSceneMaterials(GameObject map5Root)
    {
        Renderer[] renderers = map5Root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null)
                continue;

            Material[] mats = r.sharedMaterials;
            bool dirty = false;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null)
                    continue;

                string matAssetPath = AssetDatabase.GetAssetPath(mats[m]);
                if (!matAssetPath.StartsWith(MaterialsFolder, StringComparison.OrdinalIgnoreCase))
                {
                    Material extMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/{mats[m].name}.mat");
                    if (extMat != null)
                    {
                        mats[m] = extMat;
                        dirty = true;
                    }
                }
            }

            if (dirty)
            {
                r.sharedMaterials = mats;
            }
        }
    }

    private static Bounds CalculateRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        Bounds total = new Bounds(root.transform.position, Vector3.one);
        bool hasBounds = false;

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null)
                continue;

            if (!hasBounds)
            {
                total = renderers[i].bounds;
                hasBounds = true;
            }
            else
            {
                total.Encapsulate(renderers[i].bounds);
            }
        }

        return total;
    }

    private static void AddPointFillLight(Transform parent, string lightName, Vector3 pos, Color color, float intensity, float range)
    {
        GameObject go = new GameObject(lightName);
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
    }

    private static GameObject FindMap5InActiveScene()
    {
        GameObject byName = GameObject.Find("map5 test");
        if (byName != null)
            return byName;

        GameObject[] roots = EditorSceneManager.GetActiveScene().GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name.IndexOf("map5", StringComparison.OrdinalIgnoreCase) >= 0)
                return roots[i];
        }
        return null;
    }

    private static string StripTxtrSuffix(string name)
    {
        const string suffix = "_TXTR";
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? name.Substring(0, name.Length - suffix.Length)
            : name;
    }

    private static void EnsureFolderRecursive(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
            return;

        string normalized = folderPath.Replace('\\', '/');
        string[] parts = normalized.Split('/');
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
