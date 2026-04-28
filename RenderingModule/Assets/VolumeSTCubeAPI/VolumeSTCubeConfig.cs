using System;
using UnityEngine;

namespace UnityVolumeRendering
{
    public enum VolumeSTCubeRenderMode
    {
        Volume,
        Surface,
        Hybrid,
        PointPreview
    }

    [Serializable]
    public class VolumeSTCubeConfig
    {
        public string viewId;
        public string datasetName;
        public VolumeSTCubeRenderMode renderMode = VolumeSTCubeRenderMode.Volume;
        public bool showBoundingBox = true;
        public bool showTimeAxis = true;
        public bool enableInteraction = true;
        public bool autoGroupUnderVolumeController = true;
        public Vector3 position = Vector3.zero;
        public Vector3 scale = Vector3.one;
        public Vector3 rotation = Vector3.zero;
        public float opacity = 1.0f;
        public string colorMapName;
        public string transferFunctionName;
        public float timeMin = 0.0f;
        public float timeMax = 1.0f;
        public float variableMin = 0.0f;
        public float variableMax = 1.0f;
        public int pointGridDimX = 64;
        public int pointGridDimY = 64;
        public int pointGridDimT = 32;
        public int pointSplatRadius = 2;

        public static VolumeSTCubeConfig Default(string viewId)
        {
            return new VolumeSTCubeConfig
            {
                viewId = viewId,
                renderMode = VolumeSTCubeRenderMode.Volume,
                showBoundingBox = true,
                showTimeAxis = true,
                enableInteraction = true,
                autoGroupUnderVolumeController = true,
                position = Vector3.zero,
                scale = Vector3.one,
                rotation = Vector3.zero,
                opacity = 1.0f,
                timeMin = 0.0f,
                timeMax = 1.0f,
                pointGridDimX = 64,
                pointGridDimY = 64,
                pointGridDimT = 32,
                pointSplatRadius = 2
            };
        }
    }
}
