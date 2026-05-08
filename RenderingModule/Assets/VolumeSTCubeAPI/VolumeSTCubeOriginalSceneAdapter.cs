using UnityEngine;
using System.Collections.Generic;
using System.Reflection;
using AxisController;

namespace UnityVolumeRendering
{
    public static class VolumeSTCubeOriginalSceneAdapter
    {
        public const string ControllerName = "VolumeController";
        public const int OriginalLayerCount = 8;
        private const float OriginalLayerBottomY = -5.25253f;
        private const float OriginalLayerSpacing = 3.96f;

        public static VolumeControllerObject EnsureController()
        {
            GameObject controllerObject = GameObject.Find(ControllerName);
            if (controllerObject == null)
                controllerObject = new GameObject(ControllerName);

            VolumeControllerObject controller = controllerObject.GetComponent<VolumeControllerObject>();
            if (controller == null)
                controller = controllerObject.AddComponent<VolumeControllerObject>();

            return controller;
        }

        public static void AttachVolume(VolumeRenderedObject volumeObject, VolumeControllerObject controller)
        {
            if (volumeObject == null || controller == null)
                return;

            volumeObject.transform.SetParent(controller.transform, false);
        }

        public static void ClearExistingVolumes(VolumeControllerObject controller)
        {
            VolumeRenderedObject[] existingVolumes = Object.FindObjectsOfType<VolumeRenderedObject>();
            for (int i = 0; i < existingVolumes.Length; i++)
            {
                if (existingVolumes[i] == null)
                    continue;

                if (Application.isPlaying)
                    Object.Destroy(existingVolumes[i].gameObject);
                else
                    Object.DestroyImmediate(existingVolumes[i].gameObject);
            }

            if (controller == null)
                return;

            for (int i = controller.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = controller.transform.GetChild(i);
                if (child == null)
                    continue;

                if (child.GetComponent<VolumeRenderedObject>() != null ||
                    child.name.StartsWith("VolumeSTCubeView_") ||
                    child.name.StartsWith("VolumeSTCubePointPreview_"))
                {
                    if (Application.isPlaying)
                        Object.Destroy(child.gameObject);
                    else
                        Object.DestroyImmediate(child.gameObject);
                }
            }

            controller.meshRenderers = new MeshRenderer[0];
            controller.volumeContainerObjects = new VolumeRenderedObject[0];
            ResetCachedVolumeHeight(controller);
        }

        public static void RefreshController(VolumeControllerObject controller, VolumeSTCubeRenderMode renderMode)
        {
            if (controller == null)
                return;

            List<MeshRenderer> meshRenderers = new List<MeshRenderer>();
            List<VolumeRenderedObject> volumeObjects = new List<VolumeRenderedObject>();

            for (int i = 0; i < controller.transform.childCount; i++)
            {
                Transform child = controller.transform.GetChild(i);
                VolumeRenderedObject volumeObject = child.GetComponent<VolumeRenderedObject>();
                MeshRenderer meshRenderer = child.childCount > 0 ? child.GetChild(0).GetComponent<MeshRenderer>() : null;

                if (volumeObject == null || meshRenderer == null)
                {
                    Debug.LogWarning($"VolumeSTCube original scene preset skipped non-volume child '{child.name}' under {ControllerName}.");
                    continue;
                }

                volumeObjects.Add(volumeObject);
                meshRenderers.Add(meshRenderer);

                Vector2 horizontalScale = controller.originalSceneHorizontalScale;
                if (Mathf.Approximately(horizontalScale.x, 0.0f))
                    horizontalScale.x = 1.0f;
                if (Mathf.Approximately(horizontalScale.y, 0.0f))
                    horizontalScale.y = 1.0f;

                volumeObject.transform.localScale = new Vector3(10.0f * horizontalScale.x, 4.0f, 10.0f * horizontalScale.y);
            }

            controller.meshRenderers = meshRenderers.ToArray();
            controller.volumeContainerObjects = volumeObjects.ToArray();

            if (volumeObjects.Count == 0)
                return;

            float layerSpacing = GetLayerSpacing(volumeObjects.Count) * controller.originalSceneLayerSpacingScale;
            for (int i = 0; i < volumeObjects.Count; i++)
                volumeObjects[i].transform.localPosition = new Vector3(
                    controller.originalSceneHorizontalOffset.x,
                    OriginalLayerBottomY + controller.originalSceneLayerYOffset + layerSpacing * i,
                    controller.originalSceneHorizontalOffset.y);

            controller.transferFunction = volumeObjects[0].transferFunction;
            controller.transferFunction2D = volumeObjects[0].transferFunction2D;
            ResetCachedVolumeHeight(controller);
            ApplyOriginalSceneRenderPreset(controller, renderMode);
            RefreshSceneGuides(controller, volumeObjects.Count);
        }

        public static bool HasOriginalSceneGuides()
        {
            return GameObject.Find("Map") != null && Object.FindObjectOfType<AxisContainer>() != null;
        }

        public static void SetTopDownCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
            }

            Bounds bounds = GetSceneVolumeBounds();
            Vector3 center = bounds.center;
            float size = Mathf.Max(bounds.size.x, bounds.size.z, 10.0f);
            float height = Mathf.Max(bounds.size.y + size * 1.25f, 18.0f);

            camera.transform.position = new Vector3(center.x, bounds.max.y + height, center.z);
            camera.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
            camera.orthographic = true;
            camera.orthographicSize = size * 0.62f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = Mathf.Max(height * 3.0f, 1000.0f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.white;
        }

        private static void ResetCachedVolumeHeight(VolumeControllerObject controller)
        {
            FieldInfo volumeHeightField = typeof(VolumeControllerObject).GetField("volumeHeight", BindingFlags.Instance | BindingFlags.NonPublic);
            volumeHeightField?.SetValue(controller, 0.0f);
        }

        private static Bounds GetSceneVolumeBounds()
        {
            VolumeControllerObject controller = Object.FindObjectOfType<VolumeControllerObject>();
            Renderer[] renderers = controller != null ? controller.GetComponentsInChildren<Renderer>() : Object.FindObjectsOfType<Renderer>();

            bool hasBounds = false;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 10.0f);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled)
                    continue;

                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            return bounds;
        }

        private static float GetLayerSpacing(int importedLayerCount)
        {
            if (importedLayerCount <= 1)
                return 0.0f;

            float originalStackSpan = OriginalLayerSpacing * (OriginalLayerCount - 1);
            return originalStackSpan / (importedLayerCount - 1);
        }

        private static void ApplyOriginalSceneRenderPreset(VolumeControllerObject controller, VolumeSTCubeRenderMode renderMode)
        {
            switch (renderMode)
            {
                case VolumeSTCubeRenderMode.Volume:
                case VolumeSTCubeRenderMode.Hybrid:
                case VolumeSTCubeRenderMode.PointPreview:
                    controller.SetRenderMode(RenderMode.DirectVolumeRendering);
                    break;
                case VolumeSTCubeRenderMode.Surface:
                    controller.SetRenderMode(RenderMode.IsosurfaceRendering);
                    break;
            }

            controller.SetHighlightPosition(new Vector2(0.5f, 0.5f));
            controller.SetHighlightRadius(1.0f);
            controller.SetOpacity(0.5f);
            controller.SetVisibilityWindow(renderMode == VolumeSTCubeRenderMode.Volume ? 0.08f : 0.35f, 1.0f);
            controller.SetLightIntensity(renderMode == VolumeSTCubeRenderMode.Volume ? 0.15f : 0.5f);
            controller.SetIsosurfaceValue(0.5f);
        }

        private static void RefreshSceneGuides(VolumeControllerObject controller, int volumeCount)
        {
            AxisContainer axisContainer = Object.FindObjectOfType<AxisContainer>();
            if (axisContainer != null)
            {
                axisContainer.volumeHeight = controller.GetHeight();
                axisContainer.setAxisLength(Mathf.Clamp(volumeCount * 3, 8, 32));
                axisContainer.resetAxis();
            }

            TClipper clipper = Object.FindObjectOfType<TClipper>();
            if (clipper != null && Application.isPlaying)
                clipper.resetAll();
        }
    }
}
