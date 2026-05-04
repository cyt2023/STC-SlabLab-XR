using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UnityVolumeRendering
{
    public static class VolumeSTCubeOneClickTest
    {
        private const string TestViewId = "one_click_point_test";
        private const string RunnerObjectName = "VolumeSTCube_OneClickTestRunner";
        private const string CameraObjectName = "VolumeSTCube_SmokeTestCamera";

        [MenuItem("Volume Rendering/Test/One-click API Smoke Test")]
        public static void RunPointDataSmokeTest()
        {
            ClearPreviousSmokeTestObjects();

            VolumeSTCubeJsonRunner runner = GetOrCreateRunner();
            runner.viewId = TestViewId;
            runner.datasetName = "one_click_inline_point_data";
            runner.renderOnStart = false;
            runner.jsonSpec = BuildPointDataJson();
            runner.RenderJson();

            EnsureTestCamera();

            GameObject createdView = GameObject.Find($"VolumeSTCubeView_{TestViewId}");
            if (createdView != null)
            {
                Selection.activeGameObject = createdView;
                SceneView.lastActiveSceneView?.FrameSelected();
                Debug.Log("VolumeSTCube one-click smoke test succeeded. Select the generated VolumeSTCubeView_one_click_point_test object and check the Scene/Game view.");
            }
            else
            {
                Selection.activeGameObject = runner.gameObject;
                Debug.LogWarning("VolumeSTCube one-click smoke test finished, but the generated view object was not found. Check the Console for errors.");
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        [MenuItem("Volume Rendering/Test/Clear One-click Smoke Test")]
        public static void ClearOneClickSmokeTest()
        {
            ClearPreviousSmokeTestObjects();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("VolumeSTCube one-click smoke test objects cleared.");
        }

        private static VolumeSTCubeJsonRunner GetOrCreateRunner()
        {
            GameObject runnerObject = GameObject.Find(RunnerObjectName);
            if (runnerObject == null)
                runnerObject = new GameObject(RunnerObjectName);

            VolumeSTCubeJsonRunner runner = runnerObject.GetComponent<VolumeSTCubeJsonRunner>();
            if (runner == null)
                runner = runnerObject.AddComponent<VolumeSTCubeJsonRunner>();

            runnerObject.transform.position = new Vector3(-1.4f, 0.0f, 0.0f);
            return runner;
        }

        private static void EnsureTestCamera()
        {
            Camera camera = Camera.main;
            if (camera != null)
                return;

            GameObject cameraObject = GameObject.Find(CameraObjectName);
            if (cameraObject == null)
                cameraObject = new GameObject(CameraObjectName);

            camera = cameraObject.GetComponent<Camera>();
            if (camera == null)
                camera = cameraObject.AddComponent<Camera>();

            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0.0f, 0.35f, -3.0f);
            camera.transform.rotation = Quaternion.Euler(8.0f, 0.0f, 0.0f);
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        private static void ClearPreviousSmokeTestObjects()
        {
            VolumeSTCubeAPI.DestroyView(TestViewId);
            DestroyIfExists($"VolumeSTCubeView_{TestViewId}");
            DestroyIfExists($"VolumeSTCubePointPreview_{TestViewId}");
            DestroyIfExists(RunnerObjectName);
            DestroyIfExists(CameraObjectName);
        }

        private static void DestroyIfExists(string objectName)
        {
            GameObject existing = GameObject.Find(objectName);
            if (existing != null)
                Object.DestroyImmediate(existing);
        }

        private static string BuildPointDataJson()
        {
            return "{\n"
                + "  \"viewType\": \"VolumeSTCube\",\n"
                + $"  \"viewId\": \"{TestViewId}\",\n"
                + "  \"datasetName\": \"one_click_inline_point_data\",\n"
                + "  \"dataMode\": \"pointData\",\n"
                + "  \"points\": [\n"
                + "    {\"x\": 0.10, \"y\": 0.12, \"t\": 0.10, \"variable\": 12},\n"
                + "    {\"x\": 0.16, \"y\": 0.38, \"t\": 0.18, \"variable\": 28},\n"
                + "    {\"x\": 0.24, \"y\": 0.66, \"t\": 0.24, \"variable\": 46},\n"
                + "    {\"x\": 0.36, \"y\": 0.22, \"t\": 0.34, \"variable\": 70},\n"
                + "    {\"x\": 0.44, \"y\": 0.52, \"t\": 0.42, \"variable\": 88},\n"
                + "    {\"x\": 0.52, \"y\": 0.80, \"t\": 0.50, \"variable\": 63},\n"
                + "    {\"x\": 0.64, \"y\": 0.32, \"t\": 0.62, \"variable\": 94},\n"
                + "    {\"x\": 0.72, \"y\": 0.60, \"t\": 0.70, \"variable\": 55},\n"
                + "    {\"x\": 0.82, \"y\": 0.18, \"t\": 0.80, \"variable\": 36},\n"
                + "    {\"x\": 0.90, \"y\": 0.74, \"t\": 0.90, \"variable\": 78}\n"
                + "  ],\n"
                + "  \"render\": {\n"
                + "    \"mode\": \"Volume\",\n"
                + "    \"opacity\": 1.0,\n"
                + "    \"showBoundingBox\": true,\n"
                + "    \"showTimeAxis\": true,\n"
                + "    \"enableInteraction\": true\n"
                + "  },\n"
                + "  \"pointGrid\": {\n"
                + "    \"dimX\": 40,\n"
                + "    \"dimY\": 40,\n"
                + "    \"dimT\": 24,\n"
                + "    \"splatRadius\": 3\n"
                + "  },\n"
                + "  \"transform\": {\n"
                + "    \"position\": [0, 0, 0],\n"
                + "    \"rotation\": [0, 0, 0],\n"
                + "    \"scale\": [1, 1, 1]\n"
                + "  }\n"
                + "}";
        }
    }
}
