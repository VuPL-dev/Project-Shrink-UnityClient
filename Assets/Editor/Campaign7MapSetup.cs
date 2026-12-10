using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Trình tự động đăng ký trọn bộ 7 Map (Map 1 -> Map 7) vào Build Settings theo đúng thứ tự cốt truyện
/// và cung cấp Menu mở nhanh từng Map 1-7 trong Unity Editor.
/// </summary>
public static class Campaign7MapSetup
{
    private const string AutoSyncKey = "Campaign7Maps_BuildSettingsSynced_v3";
    private const string GlbReimportKey = "Campaign7Maps_GlbReimported_v2";
    private const string LoginScenePath = "Assets/Scenes/login.unity";
    private const string AlwaysStartLoginPrefKey = "Campaign7Maps_AlwaysStartAtLoginOnPlay";
    private const string TogglePlayLoginMenuPath = "Tools/Project Shrink (Full 7 Maps)/Luon Vao Trang Login Khi Bam Play";

    private static readonly string[] OrderedScenePaths = new string[]
    {
        "Assets/Scenes/SampleScene.unity",     // Map 1: Phòng Mổ Phẫu Thuật
        "Assets/Models/Model/room2.unity",     // Map 2: Hệ Thống Ống Thông Gió
        "Assets/Scenes/ROM3/ROM3.unity",       // Map 3: Phòng Kho Hóa Chất
        "Assets/Scenes/Room4_Security.unity",  // Map 4: Khu Nuôi Cấy & Tổ Nhện
        "Assets/Scenes/Map5.unity",            // Map 5: Phòng An Ninh & Bẫy Laser
        "Assets/Scenes/Map6.unity",            // Map 6: Phòng Nghiên Cứu Huyết Thanh
        "Assets/Scenes/room7.unity",           // Map 7: Phòng Lõi Trung Tâm & Final Boss
        LoginScenePath                         // Màn hình Đăng nhập
    };

    private static bool IsGltfFastInstalled()
    {
        var importers = TypeCache.GetTypesDerivedFrom<UnityEditor.AssetImporters.ScriptedImporter>();
        for (int i = 0; i < importers.Count; i++)
        {
            string fullName = importers[i].FullName;
            if (fullName != null && fullName.IndexOf("Gltf", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    private static bool AnyGlbNeedsReimport()
    {
        string[] glbFiles = Directory.GetFiles("Assets", "*.glb", SearchOption.AllDirectories);
        for (int i = 0; i < glbFiles.Length; i++)
        {
            string assetPath = glbFiles[i].Replace("\\", "/");
            Object mainObj = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (mainObj == null || !(mainObj is GameObject))
            {
                return true;
            }
        }
        return false;
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/0. Sua Loi Mat Map (Import GLB & Nap Lai Scene)")]
    public static void MenuRepairMissingGlbMaps()
    {
        RepairGlbModelsAndReloadActiveScene(forceAll: true, showDialog: true);
    }

    public static void RepairGlbModelsAndReloadActiveScene(bool forceAll, bool showDialog)
    {
        if (!IsGltfFastInstalled())
        {
            UnityEditor.PackageManager.Client.Add("com.unity.cloud.gltfast@6.21.0");
            Debug.Log("📦 [Campaign7MapSetup] Đang tự động cài đặt gói com.unity.cloud.gltfast để đọc model 3D (.glb) của các Map...");
            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Đang Cài Đặt Bộ Đọc Map 3D (glTFast)",
                    "Unity đang tải gói com.unity.cloud.gltfast để hiển thị toàn bộ mô hình phòng 3D (.glb).\nVui lòng đợi thanh tiến trình chạy xong (khoảng vài giây)!",
                    "OK"
                );
            }
            return;
        }

        string[] glbFiles = Directory.GetFiles("Assets", "*.glb", SearchOption.AllDirectories);
        int reimported = 0;

        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < glbFiles.Length; i++)
            {
                string assetPath = glbFiles[i].Replace("\\", "/");
                Object mainObj = AssetDatabase.LoadMainAssetAtPath(assetPath);
                if (forceAll || mainObj == null || !(mainObj is GameObject))
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    reimported++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        if (reimported > 0)
        {
            AssetDatabase.Refresh();
        }

        RegisterAll7MapsInBuildSettings(showDialog: false);

        // Nạp lại Scene hiện tại trực tiếp từ ổ cứng (KHÔNG Save đè trạng thái thiếu Prefab) để khôi phục toàn bộ Map 3D ngay lập tức
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        {
            var activeScene = EditorSceneManager.GetActiveScene();
            string scenePathToReload = (!string.IsNullOrEmpty(activeScene.path) && File.Exists(activeScene.path))
                ? activeScene.path
                : "Assets/Scenes/SampleScene.unity";

            if (File.Exists(scenePathToReload))
            {
                EditorSceneManager.OpenScene(scenePathToReload, OpenSceneMode.Single);
                Debug.Log($"✅ [Campaign7MapSetup] Đã khôi phục {reimported} mô hình 3D (.glb) và nạp lại '{scenePathToReload}' thành công!");
            }
        }

        if (showDialog)
        {
            EditorUtility.DisplayDialog(
                "Đã Khôi Phục Bản Đồ Thành Công!",
                $"Đã nạp lại {reimported} mô hình 3D (.glb) và khôi phục đầy đủ toàn bộ 7 Map!\nBấm Play để vào game kiểm tra ngay.",
                "Tuyệt vời!"
            );
        }
    }

    [InitializeOnLoadMethod]
    private static void AutoSyncBuildSettingsOnce()
    {
        EditorApplication.delayCall += () =>
        {
            // Bật lại Domain Reload & Scene Reload để [RuntimeInitializeOnLoadMethod] (Âm thanh, Nhiệm vụ, Input) luôn khởi chạy chuẩn xác
            if (EditorSettings.enterPlayModeOptionsEnabled)
            {
                EditorSettings.enterPlayModeOptionsEnabled = false;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            // Luôn đặt Play Mode Start Scene là trang Login (khi bật tùy chọn mặc định)
            ApplyPlayModeStartScene();

            if (!SessionState.GetBool(AutoSyncKey, false))
            {
                SessionState.SetBool(AutoSyncKey, true);
                RegisterAll7MapsInBuildSettings(showDialog: false);
            }

            // Tự động phát hiện và khôi phục ngay nếu các file .glb của Map chưa được import thành GameObject (lỗi mất map sau khi import package)
            if (IsGltfFastInstalled() && !SessionState.GetBool(GlbReimportKey, false))
            {
                if (AnyGlbNeedsReimport())
                {
                    SessionState.SetBool(GlbReimportKey, true);
                    RepairGlbModelsAndReloadActiveScene(forceAll: false, showDialog: false);
                    return;
                }
                SessionState.SetBool(GlbReimportKey, true);
            }

            // Nếu Scene đang mở trong RAM vẫn là SampleScene trống của URP Template (chưa có Player sau khi import .unitypackage), tự nạp lại SampleScene thật từ ổ cứng
            var activeScene = EditorSceneManager.GetActiveScene();
            if ((string.IsNullOrEmpty(activeScene.path) || activeScene.path == "Assets/Scenes/SampleScene.unity")
                && (Object.FindAnyObjectByType<PlayerController>() == null || GameObject.Find("wall1 (2)") == null)
                && File.Exists("Assets/Scenes/SampleScene.unity")
                && IsGltfFastInstalled()
                && !AnyGlbNeedsReimport())
            {
                EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
                Debug.Log("✅ [Campaign7MapSetup] Đã tự động nạp lại SampleScene (Map 1 đầy đủ mô hình phòng, nhân vật & âm thanh) từ ổ cứng!");
            }
        };
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/1. Dang Ky Du 7 Map vao Build Settings")]
    public static void MenuRegister7Maps()
    {
        RegisterAll7MapsInBuildSettings(showDialog: true);
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/2. Xuat Goi Full 7 Map (.unitypackage)")]
    public static void MenuExportFull7MapsPackage()
    {
        RegisterAll7MapsInBuildSettings(showDialog: false);

        string savePath = EditorUtility.SaveFilePanel(
            "Lưu Gói Trọn Bộ 7 Map (.unitypackage)",
            "",
            "ProjectShrink_Full7Maps.unitypackage",
            "unitypackage"
        );
        if (string.IsNullOrEmpty(savePath)) return;

        List<string> exportAssets = new List<string>();

        // 1. Đúng 7 Scene Map 1 -> Map 7 + Login (gồm cả Assets/Scenes/rom3.unity fallback nếu dùng)
        for (int i = 0; i < OrderedScenePaths.Length; i++)
        {
            if (File.Exists(OrderedScenePaths[i]))
                exportAssets.Add(OrderedScenePaths[i]);
        }
        if (File.Exists("Assets/Scenes/rom3.unity"))
            exportAssets.Add("Assets/Scenes/rom3.unity");

        // 2. Toàn bộ thư mục Resources, Prefabs, Nhân vật, Quái, Vật phẩm, Shop NPC, Scripts & Settings
        string[] coreFolders = new string[]
        {
            "Assets/Resources",
            "Assets/Prefabs",
            "Assets/character_V2",
            "Assets/enemy côn trùng",
            "Assets/Item",
            "Assets/shoptest",
            "Assets/Npc",
            "Assets/Scripts",
            "Assets/UnityScripts",
            "Assets/Editor",
            "Assets/Settings",
            "Assets/Volumetric Lighting",
            "Assets/mau",
            "Assets/mate",
            "Assets/Stylized Ant Character"
        };
        for (int i = 0; i < coreFolders.Length; i++)
        {
            if (Directory.Exists(coreFolders[i]) || File.Exists(coreFolders[i]))
                exportAssets.Add(coreFolders[i]);
        }

        // 3. Toàn bộ file code & asset nằm ở thư mục gốc Assets/
        string[] rootFiles = Directory.GetFiles("Assets", "*", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < rootFiles.Length; i++)
        {
            string p = rootFiles[i].Replace("\\", "/");
            if (p.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".rar", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            exportAssets.Add(p);
        }

        AssetDatabase.ExportPackage(
            exportAssets.ToArray(),
            savePath,
            ExportPackageOptions.IncludeDependencies | ExportPackageOptions.Recurse
        );

        EditorUtility.RevealInFinder(savePath);
        EditorUtility.DisplayDialog(
            "Xuất Gói 7 Map Thành Công!",
            $"Đã xuất đầy đủ trọn bộ Map 1 → Map 7 (kèm toàn bộ model, texture, prefab & code) tới:\n\n{savePath}",
            "Tuyệt vời!"
        );
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/3. Build Game Full 7 Map (.exe Windows)")]
    public static void MenuBuildWindowsExe()
    {
        RegisterAll7MapsInBuildSettings(showDialog: false);

        string folder = EditorUtility.SaveFolderPanel("Chọn thư mục xuất Game (.exe)", "", "Build_ProjectShrink_7Maps");
        if (string.IsNullOrEmpty(folder)) return;

        List<string> validScenes = new List<string>();
        foreach (var s in EditorBuildSettings.scenes)
        {
            if (s.enabled && File.Exists(s.path)) validScenes.Add(s.path);
        }

        string exePath = Path.Combine(folder, "ProjectShrink.exe");
        var report = BuildPipeline.BuildPlayer(validScenes.ToArray(), exePath, BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            EditorUtility.RevealInFinder(exePath);
            EditorUtility.DisplayDialog("Build Game Thành Công!", $"File game đã sẵn sàng tại:\n\n{exePath}", "OK");
        }
        else
        {
            EditorUtility.DisplayDialog("Build Thất Bại", "Hãy xem chi tiết lỗi trong cửa sổ Console của Unity.", "Đóng");
        }
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/4. Gop 7 Map vao 1 Scene Duy Nhat & Export (Full7Maps_AllInOne)")]
    public static void MenuMergeAndExport7MapsInOneScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Đang ở Play Mode", "Hãy tắt Play Mode trước khi gộp & xuất 7 Map vào 1 Scene.", "OK");
            return;
        }

        if (!IsGltfFastInstalled() || AnyGlbNeedsReimport())
        {
            RepairGlbModelsAndReloadActiveScene(forceAll: false, showDialog: false);
        }

        string combinedScenePath = "Assets/Scenes/Full7Maps_AllInOne.unity";
        Scene combinedScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        string[] mapGroupNames = new string[]
        {
            "Map1_PhongMoPhauThuat",
            "Map2_HeThongOngThongGio",
            "Map3_PhongKhoHoaChat",
            "Map4_KhuNuoiCayToNhen",
            "Map5_PhongAnNinhBayLaser",
            "Map6_PhongNghienCuuHuyetThanh",
            "Map7_PhongLoiTrungTamFinalBoss"
        };

        float cursorX = 0f;

        for (int i = 0; i < 7; i++)
        {
            string scenePath = OrderedScenePaths[i];
            if (scenePath == "Assets/Scenes/ROM3/ROM3.unity" && !File.Exists(scenePath) && File.Exists("Assets/Scenes/rom3.unity"))
            {
                scenePath = "Assets/Scenes/rom3.unity";
            }

            GameObject mapContainer = new GameObject(mapGroupNames[i]);
            SceneManager.MoveGameObjectToScene(mapContainer, combinedScene);

            if (i == 1)
            {
                // Map 2 vốn dựng đường ống thông gió bằng code ở Runtime -> tạo sẵn khối đường ống 3D tĩnh trong Scene gộp
                BuildStaticMap2DuctPreview(mapContainer.transform);
            }
            else if (File.Exists(scenePath))
            {
                Scene subScene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                GameObject[] roots = subScene.GetRootGameObjects();

                for (int r = 0; r < roots.Length; r++)
                {
                    GameObject go = roots[r];
                    if (go == null) continue;

                    string n = go.name;
                    // Chỉ giữ lại Main Camera, Directional Light và Nhân vật của Map 1 để không bị trùng lặp 7 Camera / 7 Đèn / 7 Player trong cùng 1 Scene
                    if (i > 0)
                    {
                        if (n == "Main Camera" || n == "Directional Light" || n == "Global Volume" || n == "EventSystem"
                            || go.GetComponent<Camera>() != null
                            || go.GetComponentInChildren<PlayerController>(true) != null)
                        {
                            Object.DestroyImmediate(go);
                            continue;
                        }

                        // Tắt các AudioListener phụ nếu có
                        AudioListener[] listeners = go.GetComponentsInChildren<AudioListener>(true);
                        for (int a = 0; a < listeners.Length; a++)
                        {
                            Object.DestroyImmediate(listeners[a]);
                        }
                    }

                    SceneManager.MoveGameObjectToScene(go, combinedScene);
                    go.transform.SetParent(mapContainer.transform, true);
                }

                EditorSceneManager.CloseScene(subScene, true);
            }

            // Căn chỉnh từng Map xếp thẳng hàng cạnh nhau theo trục X, cách nhau 4m gọn gàng không chồng lấn
            Renderer[] mapRenderers = mapContainer.GetComponentsInChildren<Renderer>(true);
            if (mapRenderers != null && mapRenderers.Length > 0)
            {
                Bounds b = mapRenderers[0].bounds;
                for (int k = 1; k < mapRenderers.Length; k++)
                {
                    b.Encapsulate(mapRenderers[k].bounds);
                }

                if (i > 0)
                {
                    Vector3 shift = new Vector3(cursorX - b.min.x, -b.min.y, -b.center.z);
                    mapContainer.transform.position += shift;
                    cursorX += b.size.x + 4.0f;
                }
                else
                {
                    cursorX = b.max.x + 4.0f;
                }
            }
            else
            {
                cursorX += 6.0f;
            }
        }

        EditorSceneManager.MarkSceneDirty(combinedScene);
        EditorSceneManager.SaveScene(combinedScene, combinedScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        bool wantExport = EditorUtility.DisplayDialog(
            "Đã Gộp Đủ 7 Map Vào 1 Scene!",
            $"Đã tạo thành công Scene chứa trọn bộ 7 Map xếp cạnh nhau tại:\n{combinedScenePath}\n\nBạn có muốn xuất luôn Scene 7 Map này ra file .unitypackage ngay bây giờ không?",
            "Xuất .unitypackage Ngay",
            "Chỉ Lưu Scene"
        );

        if (wantExport)
        {
            string pkgPath = EditorUtility.SaveFilePanel(
                "Xuất Scene Gộp 7 Map (.unitypackage)",
                "",
                "Full7Maps_InOneScene.unitypackage",
                "unitypackage"
            );

            if (!string.IsNullOrEmpty(pkgPath))
            {
                string[] assetsToPack = new string[]
                {
                    combinedScenePath,
                    "Assets/Editor/Campaign7MapSetup.cs",
                    "Assets/Settings"
                };
                AssetDatabase.ExportPackage(
                    assetsToPack,
                    pkgPath,
                    ExportPackageOptions.IncludeDependencies | ExportPackageOptions.Recurse
                );
                EditorUtility.RevealInFinder(pkgPath);
            }
        }
    }

    private static Material GetOrCreateSavedMaterial(string assetPath, Color col)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (existing != null) return existing;

        string dir = Path.GetDirectoryName(assetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = new Material(sh) { color = col };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        AssetDatabase.CreateAsset(m, assetPath);
        return m;
    }

    private static void BuildStaticMap2DuctPreview(Transform parent)
    {
        Material wallMat = GetOrCreateSavedMaterial("Assets/Models/Model/Map2_DuctWall.mat", new Color(0.46f, 0.50f, 0.54f));
        Material floorMat = GetOrCreateSavedMaterial("Assets/Models/Model/Map2_DuctFloor.mat", new Color(0.33f, 0.35f, 0.37f));

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Map2_Duct_Floor";
        floor.transform.SetParent(parent, false);
        floor.transform.localPosition = new Vector3(0f, 0.025f, 0f);
        floor.transform.localScale = new Vector3(0.65f, 0.05f, 4.30f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;

        GameObject backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        backWall.name = "Map2_Duct_BackWall";
        backWall.transform.SetParent(parent, false);
        backWall.transform.localPosition = new Vector3(-0.30f, 0.20f, 0f);
        backWall.transform.localScale = new Vector3(0.04f, 0.35f, 4.30f);
        backWall.GetComponent<Renderer>().sharedMaterial = wallMat;

        GameObject ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ceiling.name = "Map2_Duct_Ceiling";
        ceiling.transform.SetParent(parent, false);
        ceiling.transform.localPosition = new Vector3(0f, 0.38f, 0f);
        ceiling.transform.localScale = new Vector3(0.65f, 0.04f, 4.30f);
        ceiling.GetComponent<Renderer>().sharedMaterial = wallMat;
    }

    public static void ApplyPlayModeStartScene()
    {
        bool alwaysStartLogin = EditorPrefs.GetBool(AlwaysStartLoginPrefKey, true);
        if (alwaysStartLogin && File.Exists(LoginScenePath))
        {
            SceneAsset loginAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(LoginScenePath);
            if (loginAsset != null && EditorSceneManager.playModeStartScene != loginAsset)
            {
                EditorSceneManager.playModeStartScene = loginAsset;
            }
        }
        else if (!alwaysStartLogin && EditorSceneManager.playModeStartScene != null)
        {
            EditorSceneManager.playModeStartScene = null;
        }
    }

    [MenuItem(TogglePlayLoginMenuPath, false, 15)]
    public static void MenuToggleAlwaysStartAtLogin()
    {
        bool next = !EditorPrefs.GetBool(AlwaysStartLoginPrefKey, true);
        EditorPrefs.SetBool(AlwaysStartLoginPrefKey, next);
        ApplyPlayModeStartScene();
        Debug.Log(next
            ? "✅ [Campaign7MapSetup] Đã BẬT: Bấm Play trong Unity sẽ luôn vào trang Login trước."
            : "ℹ️ [Campaign7MapSetup] Đã TẮT: Bấm Play trong Unity sẽ chạy trực tiếp Scene đang mở.");
    }

    [MenuItem(TogglePlayLoginMenuPath, true)]
    private static bool MenuToggleAlwaysStartAtLoginValidate()
    {
        Menu.SetChecked(TogglePlayLoginMenuPath, EditorPrefs.GetBool(AlwaysStartLoginPrefKey, true));
        return true;
    }

    public static void RegisterAll7MapsInBuildSettings(bool showDialog)
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
        List<string> found = new List<string>();
        List<string> missing = new List<string>();

        // Đặt trang Login ở vị trí đầu tiên (Index 0) để cả Editor lẫn bản Build (.exe) luôn mở Login trước
        if (File.Exists(LoginScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(LoginScenePath, true));
            found.Add(LoginScenePath);
        }
        else
        {
            missing.Add(LoginScenePath);
        }

        for (int i = 0; i < OrderedScenePaths.Length; i++)
        {
            string p = OrderedScenePaths[i];
            if (string.Equals(p, LoginScenePath, System.StringComparison.OrdinalIgnoreCase))
                continue;

            if (File.Exists(p))
            {
                scenes.Add(new EditorBuildSettingsScene(p, true));
                found.Add(p);
            }
            else
            {
                // Fallback cho Map 3 nếu nằm ở Assets/Scenes/rom3.unity
                if (p == "Assets/Scenes/ROM3/ROM3.unity" && File.Exists("Assets/Scenes/rom3.unity"))
                {
                    scenes.Add(new EditorBuildSettingsScene("Assets/Scenes/rom3.unity", true));
                    found.Add("Assets/Scenes/rom3.unity");
                }
                else
                {
                    missing.Add(p);
                }
            }
        }

        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();

        Debug.Log($"✅ [Campaign7MapSetup] Đã đăng ký {found.Count} Scene vào Build Settings (Login ở vị trí 0, tiếp theo là Map 1 -> Map 7).");
        if (missing.Count > 0)
        {
            Debug.LogWarning("⚠️ [Campaign7MapSetup] Chưa thấy các Scene: " + string.Join(", ", missing));
        }

        if (showDialog)
        {
            EditorUtility.DisplayDialog(
                "Đã Ghép Trọn Bộ 7 Map!",
                $"Đã đăng ký {found.Count} Scene vào Build Settings theo đúng thứ tự (Login đầu tiên):\n\n" +
                string.Join("\n", found) +
                (missing.Count > 0 ? "\n\nChưa thấy:\n" + string.Join("\n", missing) : "\n\nTrong Play Mode, nhấn [M] hoặc phím [F1]..[F7] để chuyển giữa 7 Map!"),
                "OK"
            );
        }
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Trang Dang Nhap (Login)")]
    public static void OpenLogin() => OpenSceneSafe(LoginScenePath);

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 1 (SampleScene)")]
    public static void OpenMap1() => OpenSceneSafe("Assets/Scenes/SampleScene.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 2 (Ong Thong Gio)")]
    public static void OpenMap2() => OpenSceneSafe("Assets/Models/Model/room2.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 3 (Kho Hoa Chat)")]
    public static void OpenMap3() => OpenSceneSafe(File.Exists("Assets/Scenes/ROM3/ROM3.unity") ? "Assets/Scenes/ROM3/ROM3.unity" : "Assets/Scenes/rom3.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 4 (To Nhen)")]
    public static void OpenMap4() => OpenSceneSafe("Assets/Scenes/Room4_Security.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 5 (Phong An Ninh)")]
    public static void OpenMap5() => OpenSceneSafe("Assets/Scenes/Map5.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 6 (Phong Huyet Thanh)")]
    public static void OpenMap6() => OpenSceneSafe("Assets/Scenes/Map6.unity");

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/Mo Map 7 (Phong Loi Trung Tam)")]
    public static void OpenMap7() => OpenSceneSafe("Assets/Scenes/room7.unity");

    private static void OpenSceneSafe(string path)
    {
        if (!File.Exists(path))
        {
            EditorUtility.DisplayDialog("Không tìm thấy Scene", "Không thấy file: " + path, "Đóng");
            return;
        }
        if (IsGltfFastInstalled() && !AnyGlbNeedsReimport())
        {
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
    }
}
