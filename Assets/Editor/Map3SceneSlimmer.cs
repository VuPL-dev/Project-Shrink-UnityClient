using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ tối ưu thời gian load Map 3 (ROM3.unity):
/// - Unity luôn nạp TOÀN BỘ mesh .glb mà scene tham chiếu, kể cả vật thể đang bị tắt (inactive).
/// - Map 3 có sẵn các vật thể mà code runtime (RoomPortalAndMap2Manager.RemoveMap3ExtraWallAndRailings) luôn ẩn đi ngay khi vào map:
///   langcang*, tuongchuahoachat*, san2, thang  -> vẫn tốn ~120MB mesh để nạp vô ích.
/// - Công cụ này xóa hẳn các vật thể thừa đó khỏi scene (có sao lưu scene trước) để load nhanh hơn, KHÔNG đổi gameplay.
/// </summary>
public static class Map3SceneSlimmer
{
    private const string ScenePath = "Assets/Scenes/ROM3/ROM3.unity";
    private const string BackupFolder = "SceneBackups";

    private static bool IsUnusedRoot(string lowerName)
    {
        return lowerName.StartsWith("langcang")
            || lowerName.StartsWith("tuongchuahoachat")
            || lowerName == "san2"
            || lowerName == "thang";
    }

    [MenuItem("Tools/Project Shrink (Full 7 Maps)/5. Toi Uu Map 3 (Go vat the thua -> Load nhanh hon)")]
    public static void SlimMap3()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Đang ở Play Mode", "Hãy tắt Play Mode trước khi tối ưu Map 3.", "OK");
            return;
        }

        if (!File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("Không thấy Scene", "Không tìm thấy " + ScenePath, "Đóng");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        List<GameObject> targets = new List<GameObject>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            if (IsUnusedRoot(roots[i].name.ToLowerInvariant().Trim()))
            {
                targets.Add(roots[i]);
            }
        }

        if (targets.Count == 0)
        {
            EditorUtility.DisplayDialog("Map 3 đã được tối ưu", "Không còn vật thể thừa nào cần xóa trong ROM3.unity.", "OK");
            return;
        }

        List<string> names = new List<string>();
        for (int i = 0; i < targets.Count; i++) names.Add(targets[i].name);

        bool ok = EditorUtility.DisplayDialog(
            "Tối Ưu Map 3",
            "Sẽ xóa " + targets.Count + " vật thể thừa (luôn bị game ẩn đi khi chơi) khỏi ROM3.unity:\n\n" +
            string.Join(", ", names) +
            "\n\nScene gốc sẽ được sao lưu vào thư mục '" + BackupFolder + "/' ở thư mục gốc project.",
            "Tối Ưu Ngay", "Hủy");
        if (!ok) return;

        Directory.CreateDirectory(BackupFolder);
        string backupPath = Path.Combine(BackupFolder, "ROM3_before_slim_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".unity");
        File.Copy(ScenePath, backupPath, true);

        for (int i = 0; i < targets.Count; i++)
        {
            UnityEngine.Object.DestroyImmediate(targets[i]);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog(
            "Đã Tối Ưu Map 3",
            "Đã xóa " + targets.Count + " vật thể thừa.\nBản sao lưu: " + backupPath + "\n\nHãy Play thử Map 3 để kiểm tra thời gian load.",
            "OK");
    }
}
