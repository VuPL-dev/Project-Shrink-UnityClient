using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectShrink.EditorTools
{
    /// <summary>
    /// Tự động cố định cửa sổ Game View ở định dạng QHD (2560x1440) và tỉ lệ thu phóng 0.33x
    /// khi mở hoặc Play bất kỳ scene gameplay nào (7 Map).
    /// </summary>
    [InitializeOnLoad]
    public static class GameViewQhdEnforcer
    {
        private const string PrefKey = "ProjectShrink_AutoQhdGameView";
        private const string MenuPath = "Tools/Project Shrink/Co Dinh GameView QHD (2560x1440 - 0.33x)";
        private const int TargetWidth = 2560;
        private const int TargetHeight = 1440;
        private const float TargetScale = 0.33f;

        private static readonly HashSet<string> GameScenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SampleScene", "room2", "ROM3", "Room4_Security", "Map5", "Map6", "room7"
        };

        private static string lastCheckedScene = "";
        private static bool lastPlayState = false;

        static GameViewQhdEnforcer()
        {
            EditorApplication.delayCall += () => ApplyIfEnabledForCurrentScene(forceScale: true);
            EditorSceneManager.activeSceneChangedInEditMode += (_, __) => ApplyIfEnabledForCurrentScene(forceScale: true);
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update += OnEditorUpdate;
        }

        public static bool IsEnabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        [MenuItem(MenuPath, false, 50)]
        private static void ToggleEnforcer()
        {
            IsEnabled = !IsEnabled;
            Menu.SetChecked(MenuPath, IsEnabled);
            if (IsEnabled) ApplyIfEnabledForCurrentScene(forceScale: true);
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateToggleEnforcer()
        {
            Menu.SetChecked(MenuPath, IsEnabled);
            return true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.delayCall += () => ApplyIfEnabledForCurrentScene(forceScale: true);
            }
        }

        private static void OnEditorUpdate()
        {
            if (!IsEnabled) return;
            string active = SceneManager.GetActiveScene().name ?? "";
            bool playing = EditorApplication.isPlaying;
            if (active != lastCheckedScene || playing != lastPlayState)
            {
                lastCheckedScene = active;
                lastPlayState = playing;
                if (GameScenes.Contains(active))
                {
                    EditorApplication.delayCall += () => ApplyQhdAndScale(TargetScale);
                }
            }
        }

        private static void ApplyIfEnabledForCurrentScene(bool forceScale)
        {
            if (!IsEnabled) return;
            string active = SceneManager.GetActiveScene().name ?? "";
            if (GameScenes.Contains(active))
            {
                ApplyQhdAndScale(forceScale ? TargetScale : -1f);
            }
        }

        public static void ApplyQhdAndScale(float zoomScale)
        {
            try
            {
                Assembly editorAsm = typeof(EditorWindow).Assembly;
                Type gvType = editorAsm.GetType("UnityEditor.GameView");
                Type sizesType = editorAsm.GetType("UnityEditor.GameViewSizes");
                Type sizeTypeEnum = editorAsm.GetType("UnityEditor.GameViewSizeType");
                Type gvSizeType = editorAsm.GetType("UnityEditor.GameViewSize");
                if (gvType == null || sizesType == null || sizeTypeEnum == null || gvSizeType == null) return;

                UnityEngine.Object[] gvWindows = Resources.FindObjectsOfTypeAll(gvType);
                if (gvWindows == null || gvWindows.Length == 0) return;

                PropertyInfo instanceProp = sizesType.BaseType?.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                    ?? sizesType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                object sizesInstance = instanceProp?.GetValue(null);
                if (sizesInstance == null) return;

                PropertyInfo currentGroupProp = sizesType.GetProperty("currentGroup", BindingFlags.Public | BindingFlags.Instance);
                object currentGroup = currentGroupProp?.GetValue(sizesInstance);
                if (currentGroup == null) return;

                int qhdIndex = FindOrCreateQhdSizeIndex(currentGroup, gvSizeType, sizeTypeEnum);
                if (qhdIndex < 0) return;

                MethodInfo sizeCallback = gvType.GetMethod("SizeSelectionCallback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                PropertyInfo selectedIdxProp = gvType.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo zoomAreaField = gvType.GetField("m_ZoomArea", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? gvType.BaseType?.GetField("m_ZoomArea", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo defaultScaleField = gvType.GetField("m_defaultScale", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? gvType.BaseType?.GetField("m_defaultScale", BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo updateZoomMethod = gvType.GetMethod("UpdateZoomAreaAndParent", BindingFlags.NonPublic | BindingFlags.Instance);

                for (int i = 0; i < gvWindows.Length; i++)
                {
                    EditorWindow win = gvWindows[i] as EditorWindow;
                    if (win == null) continue;

                    if (selectedIdxProp != null)
                    {
                        int cur = (int)selectedIdxProp.GetValue(win);
                        if (cur != qhdIndex)
                        {
                            if (sizeCallback != null) sizeCallback.Invoke(win, new object[] { qhdIndex, null });
                            else selectedIdxProp.SetValue(win, qhdIndex);
                        }
                    }

                    if (zoomScale > 0.05f && zoomAreaField != null)
                    {
                        object zoomArea = zoomAreaField.GetValue(win);
                        if (zoomArea != null)
                        {
                            FieldInfo scaleField = zoomArea.GetType().GetField("m_Scale", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (scaleField != null)
                            {
                                scaleField.SetValue(zoomArea, new Vector2(zoomScale, zoomScale));
                            }
                            if (defaultScaleField != null)
                            {
                                defaultScaleField.SetValue(win, zoomScale);
                            }
                            updateZoomMethod?.Invoke(win, null);
                        }
                    }

                    win.Repaint();
                }
            }
            catch
            {
                // Giữ an toàn tuyệt đối nếu Unity thay đổi API nội bộ ở bản khác
            }
        }

        private static int FindOrCreateQhdSizeIndex(object group, Type gvSizeType, Type sizeTypeEnum)
        {
            Type groupType = group.GetType();
            MethodInfo getTotalCount = groupType.GetMethod("GetTotalCount", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getGameViewSize = groupType.GetMethod("GetGameViewSize", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo addCustomSize = groupType.GetMethod("AddCustomSize", BindingFlags.Public | BindingFlags.Instance);
            if (getTotalCount == null || getGameViewSize == null) return -1;

            PropertyInfo widthProp = gvSizeType.GetProperty("width", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo heightProp = gvSizeType.GetProperty("height", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo sizeTypeProp = gvSizeType.GetProperty("sizeType", BindingFlags.Public | BindingFlags.Instance);
            object fixedResEnum = Enum.Parse(sizeTypeEnum, "FixedResolution");

            int total = (int)getTotalCount.Invoke(group, null);
            for (int i = 0; i < total; i++)
            {
                object sz = getGameViewSize.Invoke(group, new object[] { i });
                if (sz == null) continue;
                int w = (int)widthProp.GetValue(sz);
                int h = (int)heightProp.GetValue(sz);
                object st = sizeTypeProp.GetValue(sz);
                if (w == TargetWidth && h == TargetHeight && Equals(st, fixedResEnum))
                {
                    return i;
                }
            }

            if (addCustomSize == null) return -1;
            object newSize = Activator.CreateInstance(gvSizeType, fixedResEnum, TargetWidth, TargetHeight, "QHD (2560x1440)");
            addCustomSize.Invoke(group, new object[] { newSize });
            return total;
        }
    }
}
