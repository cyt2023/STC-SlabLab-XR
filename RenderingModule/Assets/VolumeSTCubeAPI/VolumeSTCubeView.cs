using System.Collections.Generic;
using UnityEngine;

namespace UnityVolumeRendering
{
    public class VolumeSTCubeView
    {
        public string viewId;
        public string datasetName;
        public GameObject rootObject;
        public List<GameObject> volumeObjects = new List<GameObject>();
        public VolumeSTCubeConfig config;
        public VolumeSTCubeData data;
        public bool isVisible = true;
        public bool ownsRootObject = true;

        public void SetVisible(bool visible)
        {
            isVisible = visible;
            if (rootObject != null)
                rootObject.SetActive(visible);
        }

        public void ApplyTransform(Vector3 position, Vector3 rotation, Vector3 scale)
        {
            if (rootObject == null)
            {
                Debug.LogWarning("VolumeSTCubeView.ApplyTransform skipped: rootObject is missing.");
                return;
            }

            rootObject.transform.position = position;
            rootObject.transform.rotation = Quaternion.Euler(rotation);
            rootObject.transform.localScale = scale;
        }

        public void ApplyTimeFilter(float tMin, float tMax)
        {
            if (config != null)
            {
                config.timeMin = tMin;
                config.timeMax = tMax;
            }

            VolumeControllerObject controller = rootObject != null ? rootObject.GetComponent<VolumeControllerObject>() : null;
            if (controller == null && rootObject != null)
                controller = rootObject.GetComponentInParent<VolumeControllerObject>();

            if (controller != null)
            {
                controller.SetClipedHeight(new Vector2(Mathf.Clamp01(tMin), Mathf.Clamp01(tMax)));
                return;
            }

            TClipper clipper = Object.FindObjectOfType<TClipper>();
            if (clipper != null)
            {
                VolumeControllerObject sceneController = Object.FindObjectOfType<VolumeControllerObject>();
                if (sceneController != null)
                {
                    float bottom = sceneController.GetBottomY();
                    float height = sceneController.GetHeight();
                    clipper.setClipWindowByTime(bottom + height * Mathf.Clamp01(tMin), bottom + height * Mathf.Clamp01(tMax));
                    return;
                }
            }

            Debug.LogWarning("VolumeSTCubeView.ApplyTimeFilter is not connected: no VolumeControllerObject or TClipper was found for this view.");
        }

        public void ApplyOpacity(float opacity)
        {
            if (config != null)
                config.opacity = opacity;

            VolumeControllerObject controller = rootObject != null ? rootObject.GetComponent<VolumeControllerObject>() : null;
            if (controller == null && rootObject != null)
                controller = rootObject.GetComponentInParent<VolumeControllerObject>();

            if (controller != null)
            {
                controller.SetOpacity(Mathf.Clamp01(opacity));
                return;
            }

            Debug.LogWarning("VolumeSTCubeView.ApplyOpacity is not connected for ungrouped VolumeRenderedObject instances. Use a VolumeControllerObject or connect a transfer-function preset.");
        }

        public void Destroy()
        {
            if (!ownsRootObject)
            {
                VolumeControllerObject controller = rootObject != null ? rootObject.GetComponent<VolumeControllerObject>() : null;
                for (int i = 0; i < volumeObjects.Count; i++)
                {
                    if (volumeObjects[i] == null)
                        continue;

                    if (Application.isPlaying)
                        Object.Destroy(volumeObjects[i]);
                    else
                        Object.DestroyImmediate(volumeObjects[i]);
                }

                if (controller != null && config != null)
                    VolumeSTCubeOriginalSceneAdapter.RefreshController(controller, config.renderMode);

                volumeObjects.Clear();
                rootObject = null;
                return;
            }

            if (rootObject == null)
                return;

            if (Application.isPlaying)
                Object.Destroy(rootObject);
            else
                Object.DestroyImmediate(rootObject);
            rootObject = null;
            volumeObjects.Clear();
        }
    }
}
