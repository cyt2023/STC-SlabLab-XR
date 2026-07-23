using UnityEditor;
using UnityEngine;

namespace VolumeSTCubeQuest.EditorTools
{
    /// <summary>Runs the Quest Slab Lab workbench in the normal Unity Game view.</summary>
    public static class VolumeSTCubeSlabLabPreview
    {
        private const string PreferenceKey = "VolumeSTCube.SlabLabDesktopPreview";
        private const string ToggleMenu = "VolumeSTCube/Slab Lab/Enable Desktop Preview";

        [MenuItem("VolumeSTCube/Slab Lab/Start Desktop Preview", priority = 1)]
        private static void StartPreview()
        {
            EditorPrefs.SetBool(PreferenceKey, true);
            Menu.SetChecked(ToggleMenu, true);
            if (!EditorApplication.isPlaying)
                EditorApplication.isPlaying = true;
            else
                Debug.Log("Slab Lab desktop preview will be installed the next time Play Mode starts.");
        }

        [MenuItem(ToggleMenu, priority = 20)]
        private static void TogglePreview()
        {
            bool enabled = !EditorPrefs.GetBool(PreferenceKey, true);
            EditorPrefs.SetBool(PreferenceKey, enabled);
            Menu.SetChecked(ToggleMenu, enabled);
            Debug.Log("Slab Lab desktop preview " + (enabled ? "enabled." : "disabled."));
        }

        [MenuItem(ToggleMenu, true)]
        private static bool ValidateTogglePreview()
        {
            Menu.SetChecked(ToggleMenu, EditorPrefs.GetBool(PreferenceKey, true));
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        [MenuItem("VolumeSTCube/Slab Lab/Stop Desktop Preview", priority = 2)]
        private static void StopPreview()
        {
            if (EditorApplication.isPlaying)
                EditorApplication.isPlaying = false;
        }

        [MenuItem("VolumeSTCube/Slab Lab/Stop Desktop Preview", true)]
        private static bool ValidateStopPreview()
        {
            return EditorApplication.isPlaying;
        }
    }
}
