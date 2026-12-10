#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tự động căn chỉnh góc nhìn Scene View về đúng tọa độ Phòng Kho Hóa Chất (-12.5, 0.25, 3.65)
/// ngay khi mở scene Map 3 (rom3.unity hoặc ROM3.unity), tránh trường hợp camera Scene View
/// đang ở tọa độ xa (như Map 5: 26833, -29391) làm màn hình Scene trông như trống rỗng.
/// </summary>
[InitializeOnLoad]
public static class Map3SceneViewFramer
{
    static Map3SceneViewFramer()
    {
        EditorSceneManager.sceneOpened -= OnSceneOpened;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.delayCall += CheckCurrentActiveScene;
    }

    private static void CheckCurrentActiveScene()
    {
        Scene active = SceneManager.GetActiveScene();
        if (IsMap3Scene(active))
        {
            FrameMap3InSceneView();
        }
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        if (IsMap3Scene(scene))
        {
            FrameMap3InSceneView();
        }
    }

    private static bool IsMap3Scene(Scene scene)
    {
        if (!scene.IsValid()) return false;
        return string.Equals(scene.name, "rom3", System.StringComparison.OrdinalIgnoreCase);
    }

    [MenuItem("Tools/Mo Ngay Map 3 (ROM3 - Kho Hoa Chat)")]
    public static void OpenAndFrameMap3()
    {
        string path = "Assets/Scenes/ROM3/ROM3.unity";
        if (!System.IO.File.Exists(path))
        {
            path = "Assets/Scenes/rom3.unity";
        }

        if (System.IO.File.Exists(path))
        {
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            FrameMap3InSceneView();
        }
    }

    public static void FrameMap3InSceneView()
    {
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv == null && SceneView.sceneViews.Count > 0)
        {
            sv = (SceneView)SceneView.sceneViews[0];
        }
        if (sv == null) return;

        // Tọa độ trung tâm của Phòng Kho Hóa Chất Map 3
        Vector3 map3Center = new Vector3(-12.50f, 0.24f, 3.65f);
        sv.LookAt(map3Center, Quaternion.Euler(18f, -35f, 0f), 3.2f);
        sv.Repaint();
    }
}
#endif
