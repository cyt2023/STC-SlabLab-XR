using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace UnityVolumeRendering
{
    /// <summary>
    /// Room-scale Quest workbench inspired by the Slab Lab storyboard: a persistent
    /// continuous cube, a directly draggable depth slab, a materialized time x depth
    /// matrix, a drawable XY region and a MatPlotAgent comparison surface.
    /// </summary>
    public sealed class VolumeSTCubeQuestSpatialWorkbench : MonoBehaviour
    {
        private enum Stage { Field, Slab, Matrix, Analyze, Result }

        private readonly List<VolumeSTCubeSliceDataset> datasets = new List<VolumeSTCubeSliceDataset>();
        private readonly List<GameObject> timeMarkers = new List<GameObject>();
        private readonly LineRenderer[] regionLines = new LineRenderer[4];

        private Camera xrCamera;
        private VolumeSTCubeQuestRayInteractor rayInteractor;
        private Font font;
        private Canvas panelCanvas;
        private RectTransform panelContent;
        private Text statusText;
        private Text promptText;
        private Text slabLabel;
        private GameObject spatialRoot;
        private GameObject slabObject;
        private GameObject slabPreviewObject;
        private Material slabPreviewMaterial;
        private GameObject regionRoot;
        private VolumeSTCubeSliceDataset selectedDataset;
        private VolumeSTCubeView currentView;
        private Texture2D slabTexture;
        private Texture2D[] matrixTextures = new Texture2D[0];
        private Texture2D chartImage;
        private int[] matrixTimes = new int[3];
        private int[] matrixDepths = new int[3];
        private int selectedTime;
        private int selectedZ;
        private float slabNormalized = 0.5f;
        private Stage stage = Stage.Field;
        private bool initialized;
        private bool draggingSlab;
        private float slabDragOffset;
#if UNITY_EDITOR
        private float desktopDragStartMouseY;
        private float desktopDragStartSlab;
        private bool desktopEditingPrompt;
#endif
        private bool drawingRegion;
        private bool regionDragging;
        private Vector2 regionStart;
        private Rect region = new Rect(0.28f, 0.28f, 0.44f, 0.44f);
        private bool jobRunning;
        private float progress;
        private TouchScreenKeyboard keyboard;
        private string prompt = "Compare the selected region with the rest of the XY slab and explain the strongest spatial difference.";
        private string matPlotUrl = "http://127.0.0.1:8010";
        private string dataRoot;
        private const float UiFontScale = 1.35f;

        private static readonly Color Ink = new Color(0.98f, 0.995f, 1.0f, 1.0f);
        private static readonly Color Panel = new Color(0.018f, 0.032f, 0.052f, 0.965f);
        private static readonly Color Card = new Color(0.055f, 0.09f, 0.13f, 0.98f);
        private static readonly Color Cyan = new Color(0.05f, 0.92f, 1.0f, 1.0f);
        private static readonly Color Amber = new Color(1.0f, 0.62f, 0.13f, 1.0f);
        private static readonly Color Green = new Color(0.2f, 1.0f, 0.55f, 1.0f);

        public void Initialize(Camera camera, VolumeSTCubeQuestRayInteractor interactor)
        {
            xrCamera = camera;
            rayInteractor = interactor;
            initialized = true;
        }

        private void Start()
        {
            if (!initialized)
                return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            prompt = PlayerPrefs.GetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            matPlotUrl = PlayerPrefs.GetString("VolumeSTCube.Quest.MatPlotUrl", matPlotUrl);
            HideInitialSceneVolumes();
            CreateSpatialCube();
            CreatePanel();
            RefreshDatasets();
        }

        private void Update()
        {
            UpdateKeyboard();
            UpdateSlabInteraction();
        }

        public void TogglePanel()
        {
            if (panelCanvas != null)
                panelCanvas.gameObject.SetActive(!panelCanvas.gameObject.activeSelf);
        }

        public void ResetVolumeLayout()
        {
            FrameVolume();
        }

        private void CreateSpatialCube()
        {
            spatialRoot = new GameObject("Slab Lab Continuous Cube");
            spatialRoot.transform.SetParent(transform, false);
            spatialRoot.transform.localPosition = new Vector3(-0.78f, 1.38f, 2.35f);

            float h = 0.58f;
            Vector3[] corners =
            {
                new Vector3(-h,-h,-h), new Vector3(h,-h,-h), new Vector3(h,-h,h), new Vector3(-h,-h,h),
                new Vector3(-h,h,-h), new Vector3(h,h,-h), new Vector3(h,h,h), new Vector3(-h,h,h)
            };
            int[,] edges =
            {
                {0,1},{1,2},{2,3},{3,0},{4,5},{5,6},{6,7},{7,4},{0,4},{1,5},{2,6},{3,7}
            };
            for (int i = 0; i < edges.GetLength(0); i++)
                CreateWorldLine("Cube edge", spatialRoot.transform, corners[edges[i, 0]], corners[edges[i, 1]], Cyan, 0.007f);

            CreateWorldLabel("CONTINUOUS FIELD", new Vector3(0.0f, h + 0.08f, 0.0f), 0.012f, TextAnchor.MiddleCenter, Cyan);

            slabObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slabObject.name = "Directly draggable slab";
            slabObject.layer = 5;
            slabObject.transform.SetParent(spatialRoot.transform, false);
            slabObject.transform.localScale = new Vector3(1.10f, 0.022f, 1.10f);
            Material slabMaterial = new Material(Shader.Find("Sprites/Default"));
            slabMaterial.color = new Color(0.06f, 0.9f, 1.0f, 0.32f);
            slabObject.GetComponent<Renderer>().material = slabMaterial;
            VolumeSTCubeQuestClickTarget slabTarget = slabObject.AddComponent<VolumeSTCubeQuestClickTarget>();
            slabTarget.Clicked = BeginSlabInteraction;

            slabPreviewObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            slabPreviewObject.name = "Slab XY data texture";
            Destroy(slabPreviewObject.GetComponent<Collider>());
            slabPreviewObject.transform.SetParent(spatialRoot.transform, false);
            slabPreviewObject.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
            slabPreviewObject.transform.localScale = Vector3.one * 1.04f;
            // Sprites/Default is already retained by the controller laser and supports
            // a main texture; Unlit/Texture may be stripped from an Android build.
            slabPreviewMaterial = new Material(Shader.Find("Sprites/Default"));
            slabPreviewObject.GetComponent<Renderer>().material = slabPreviewMaterial;

            regionRoot = new GameObject("Selected XY region");
            regionRoot.transform.SetParent(spatialRoot.transform, false);
            for (int i = 0; i < regionLines.Length; i++)
                regionLines[i] = CreateWorldLine("Region edge", regionRoot.transform, Vector3.zero, Vector3.zero, Green, 0.012f);

            CreateTimeRail();
            UpdateSlabVisual(false);
            UpdateRegionVisual();
        }

        private void CreateTimeRail()
        {
            GameObject rail = new GameObject("Day 1 to Day 30 rail");
            rail.transform.SetParent(spatialRoot.transform, false);
            rail.transform.localPosition = new Vector3(0.0f, -0.73f, 0.0f);
            CreateWorldLine("Time rail", rail.transform, new Vector3(-0.56f, 0.0f, 0.0f), new Vector3(0.56f, 0.0f, 0.0f), Amber, 0.012f);
            CreateWorldLabel("day 1", new Vector3(-0.56f, -0.055f, 0.0f), 0.010f, TextAnchor.MiddleLeft, Ink, rail.transform);
            CreateWorldLabel("day 30", new Vector3(0.56f, -0.055f, 0.0f), 0.010f, TextAnchor.MiddleRight, Ink, rail.transform);
        }

        private void RebuildTimeMarkers()
        {
            for (int i = 0; i < timeMarkers.Count; i++)
                Destroy(timeMarkers[i]);
            timeMarkers.Clear();
            if (selectedDataset == null)
                return;

            Transform rail = spatialRoot.transform.Find("Day 1 to Day 30 rail");
            for (int i = 0; i < selectedDataset.TimeCount; i++)
            {
                int timeIndex = i;
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "Time " + (i + 1);
                marker.layer = 5;
                marker.transform.SetParent(rail, false);
                float x = Mathf.Lerp(-0.55f, 0.55f, i / (float)Mathf.Max(1, selectedDataset.TimeCount - 1));
                marker.transform.localPosition = new Vector3(x, 0.0f, 0.0f);
                marker.transform.localScale = Vector3.one * (i == selectedTime ? 0.055f : 0.026f);
                Material material = new Material(Shader.Find("Sprites/Default"));
                material.color = i == selectedTime ? Amber : new Color(0.25f, 0.45f, 0.55f, 1.0f);
                marker.GetComponent<Renderer>().material = material;
                VolumeSTCubeQuestClickTarget target = marker.AddComponent<VolumeSTCubeQuestClickTarget>();
                target.Clicked = () => SetTime(timeIndex);
                timeMarkers.Add(marker);
            }
        }

        private void CreatePanel()
        {
            GameObject panelObject = new GameObject("Slab Lab Spatial Console", typeof(RectTransform));
            panelObject.transform.SetParent(transform, false);
            panelObject.transform.localPosition = new Vector3(0.62f, 1.52f, 2.42f);
            panelObject.transform.localRotation = Quaternion.Euler(0.0f, -10.0f, 0.0f);
            panelObject.transform.localScale = Vector3.one * 0.00155f;
            panelCanvas = panelObject.AddComponent<Canvas>();
            panelCanvas.renderMode = UnityEngine.RenderMode.WorldSpace;
            panelCanvas.worldCamera = xrCamera;
            panelCanvas.sortingOrder = 100;
            CanvasScaler scaler = panelObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4.0f;
            scaler.referencePixelsPerUnit = 100.0f;
            panelObject.AddComponent<GraphicRaycaster>();

            RectTransform rect = panelObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1120.0f, 720.0f);
            panelObject.AddComponent<Image>().color = Panel;
            CreateText(rect, "SLAB LAB  |  CUBE -> FRAME -> FILL MATRIX -> VERIFY", 29, FontStyle.Bold,
                new Vector2(0, 329), new Vector2(1060, 42), TextAnchor.MiddleLeft, Cyan);
            CreateText(rect, "Point + trigger to select. Hold trigger on the slab to drag depth or draw a region.", 17,
                FontStyle.Normal, new Vector2(0, 294), new Vector2(1060, 28), TextAnchor.MiddleLeft, Ink);

            string[] steps = { "1 Field", "2 Slab", "3 Fill Matrix", "4 Verify", "5 Result" };
            for (int i = 0; i < steps.Length; i++)
            {
                int index = i;
                Button button = CreateButton(rect, steps[i], new Vector2(-432 + i * 216, 253), new Vector2(196, 43),
                    i == 0 ? Cyan : Card, () => Navigate((Stage)index));
                button.gameObject.name = "Spatial step " + i;
            }

            GameObject content = new GameObject("Spatial stage content", typeof(RectTransform));
            content.transform.SetParent(rect, false);
            panelContent = content.GetComponent<RectTransform>();
            panelContent.sizeDelta = new Vector2(1070, 500);
            panelContent.anchoredPosition = new Vector2(0, -20);
            statusText = CreateText(rect, "Starting...", 17, FontStyle.Normal,
                new Vector2(0, -336), new Vector2(1060, 32), TextAnchor.MiddleLeft, Ink);
        }

        private void RefreshDatasets()
        {
            dataRoot = ResolveDataRoot();
            datasets.Clear();
            try
            {
                datasets.AddRange(VolumeSTCubeRawSliceReader.DiscoverDatasets(dataRoot));
                SetStatus(datasets.Count > 0
                    ? "Ready: " + datasets.Count + " continuous fields found. Choose a variable."
                    : "No RAW datasets found at " + dataRoot);
            }
            catch (Exception exception)
            {
                SetStatus("Dataset discovery failed: " + exception.Message);
            }
            BuildStage();
        }

        private string ResolveDataRoot()
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                string privateRoot = Path.Combine("/data/user/0", Application.identifier, "files", "OneDrive_1_4-30-2026");
                return Directory.Exists(privateRoot)
                    ? privateRoot
                    : Path.Combine(Application.persistentDataPath, "OneDrive_1_4-30-2026");
            }
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "OneDrive_1_4-30-2026"));
        }

        private void Navigate(Stage next)
        {
            if (jobRunning)
                return;
            if (selectedDataset == null && next != Stage.Field)
            {
                SetStatus("Choose a field first.");
                return;
            }
            if (next == Stage.Result && chartImage == null)
                return;
            if (next == Stage.Matrix)
                BuildMatrixTextures();
            stage = next;
            BuildStage();
        }

        private void BuildStage()
        {
            if (panelContent == null)
                return;
            ClearChildren(panelContent);
            RefreshStepColors();
            switch (stage)
            {
                case Stage.Field: BuildFieldStage(); break;
                case Stage.Slab: BuildSlabStage(); break;
                case Stage.Matrix: BuildMatrixStage(); break;
                case Stage.Analyze: BuildAnalyzeStage(); break;
                case Stage.Result: BuildResultStage(); break;
            }
        }

        private void RefreshStepColors()
        {
            for (int i = 0; i < 5; i++)
            {
                GameObject item = GameObject.Find("Spatial step " + i);
                if (item != null)
                    item.GetComponent<Image>().color = i == (int)stage ? Cyan : Card;
            }
        }

        private void BuildFieldStage()
        {
            CreateText(panelContent, "1. CONTINUOUS CUBE", 27, FontStyle.Bold,
                new Vector2(0, 216), new Vector2(1030, 42), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent, "Choose a measured variable. The 30 time steps remain one continuous field; the rail below the cube pivots time without leaving the room-scale view.",
                19, FontStyle.Normal, new Vector2(0, 164), new Vector2(1010, 65), TextAnchor.MiddleLeft, Ink);

            float start = -(datasets.Count - 1) * 155.0f;
            for (int i = 0; i < datasets.Count; i++)
            {
                int index = i;
                CreateButton(panelContent, datasets[i].Name, new Vector2(start + i * 310, 92), new Vector2(275, 62),
                    datasets[i] == selectedDataset ? Amber : Card, () => LoadDataset(index));
            }

            if (selectedDataset == null)
            {
                CreateText(panelContent, "Select chlorophyll, NO3 or salt to materialize the cube.", 24,
                    FontStyle.Normal, new Vector2(0, -40), new Vector2(900, 90), TextAnchor.MiddleCenter, Cyan);
                return;
            }

            CreateText(panelContent, "TIME RAIL  |  click any day", 18, FontStyle.Bold,
                new Vector2(0, 25), new Vector2(1010, 28), TextAnchor.MiddleLeft, Amber);
            int count = selectedDataset.TimeCount;
            for (int t = 0; t < count; t++)
            {
                int timeIndex = t;
                int row = t / 15;
                int column = t % 15;
                CreateButton(panelContent, (t + 1).ToString(), new Vector2(-470 + column * 67, -28 - row * 54),
                    new Vector2(58, 42), t == selectedTime ? Amber : Card, () => SetTime(timeIndex));
            }
            CreateButton(panelContent, "Configure slab frame ->", new Vector2(0, -185), new Vector2(390, 58), Cyan,
                () => Navigate(Stage.Slab));
        }

        private void BuildSlabStage()
        {
            CreateText(panelContent, "2. CONFIGURE THE SLAB FRAME", 27, FontStyle.Bold,
                new Vector2(0, 216), new Vector2(1030, 42), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                "Hold the right trigger on the cyan slab and move your hand vertically. The plane snaps to a real RAW Z layer; release to load its XY values.",
                19, FontStyle.Normal, new Vector2(0, 165), new Vector2(1010, 65), TextAnchor.MiddleLeft, Ink);

            string label = selectedDataset.Name + "  |  " + selectedDataset.GetTimeLabel(selectedTime) +
                "  |  z=" + selectedZ + "/" + (selectedDataset.DimZ - 1) +
                "  |  depth " + Mathf.RoundToInt(slabNormalized * 100) + "%";
            slabLabel = CreateText(panelContent, label, 22, FontStyle.Bold,
                new Vector2(0, 92), new Vector2(1000, 45), TextAnchor.MiddleCenter, Cyan);
            CreateButton(panelContent, "Surface", new Vector2(-330, 20), new Vector2(230, 55), Card, () => SetDepth(0.88f));
            CreateButton(panelContent, "Mid-water", new Vector2(0, 20), new Vector2(230, 55), Card, () => SetDepth(0.5f));
            CreateButton(panelContent, "Seafloor", new Vector2(330, 20), new Vector2(230, 55), Card, () => SetDepth(0.12f));

            if (slabTexture != null)
                CreateRawImage(panelContent, slabTexture, new Vector2(-260, -102), new Vector2(430, 205));
            CreateText(panelContent, "The glowing frame is the exact XY plane sent to MatPlotAgent.", 18,
                FontStyle.Normal, new Vector2(260, -85), new Vector2(430, 85), TextAnchor.MiddleCenter, Ink);
            CreateButton(panelContent, "MATERIALIZE 3 x 3", new Vector2(260, -155), new Vector2(370, 60), Amber,
                () => Navigate(Stage.Matrix));
        }

        private void BuildMatrixStage()
        {
            CreateText(panelContent, "3. FILL-MATRIX  |  TIME x DEPTH", 27, FontStyle.Bold,
                new Vector2(0, 220), new Vector2(1030, 38), TextAnchor.MiddleLeft, Ink);
            string[] columns = { "BEFORE", "DURING", "AFTER" };
            string[] rows = { "SURFACE", "MID", "SEAFLOOR" };
            for (int c = 0; c < 3; c++)
                CreateText(panelContent, columns[c], 16, FontStyle.Bold, new Vector2(-285 + c * 300, 178),
                    new Vector2(270, 26), TextAnchor.MiddleCenter, Amber);
            for (int r = 0; r < 3; r++)
                CreateText(panelContent, rows[r], 15, FontStyle.Bold, new Vector2(-470, 115 - r * 112),
                    new Vector2(125, 26), TextAnchor.MiddleRight, Cyan);

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int row = r;
                    int column = c;
                    int index = r * 3 + c;
                    string label = "t" + (matrixTimes[c] + 1) + " / z" + matrixDepths[r];
                    CreateTextureCard(panelContent, matrixTextures.Length > index ? matrixTextures[index] : null,
                        label, new Vector2(-285 + c * 300, 112 - r * 112), new Vector2(275, 100),
                        matrixTimes[c] == selectedTime && matrixDepths[r] == selectedZ ? Amber : Card,
                        () => SelectMatrixCell(column, row));
                }
            }
            CreateButton(panelContent, "Draw / verify a region ->", new Vector2(0, -218), new Vector2(410, 50), Green,
                () => Navigate(Stage.Analyze));
        }

        private void BuildAnalyzeStage()
        {
            CreateText(panelContent, "4. GROUND-TO-VERIFY  |  PIVOT REGION vs REST", 26, FontStyle.Bold,
                new Vector2(0, 220), new Vector2(1030, 38), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                drawingRegion
                    ? "DRAW MODE ACTIVE: hold trigger on the slab, drag an XY rectangle, then release."
                    : "The green footprint is exported as region=selected; every other XY point is region=rest.",
                18, FontStyle.Normal, new Vector2(0, 180), new Vector2(1010, 45), TextAnchor.MiddleLeft,
                drawingRegion ? Amber : Ink);
            CreateButton(panelContent, drawingRegion ? "Cancel drawing" : "Draw a new region", new Vector2(-365, 125),
                new Vector2(290, 50), drawingRegion ? Amber : Green, ToggleRegionDrawing);
            CreateButton(panelContent, "Center footprint", new Vector2(-40, 125), new Vector2(290, 50), Card, CenterRegion);
            CreateButton(panelContent, "Pivot selected vs rest", new Vector2(325, 125), new Vector2(340, 50), Amber,
                () => SetPrompt("Compare the selected region with the rest of the XY slab. Show distributions and explain the strongest difference."));

            promptText = CreateTextBox(panelContent, prompt, new Vector2(-105, 18), new Vector2(805, 145), 18);
            CreateButton(panelContent, "Keyboard", new Vector2(390, 18), new Vector2(170, 58), Card, OpenKeyboard);
            CreateButton(panelContent, "Find anomaly", new Vector2(-330, -95), new Vector2(270, 48), Card,
                () => SetPrompt("Find the strongest spatial anomaly in this XY slab and compare the selected region with the rest."));
            CreateButton(panelContent, "Explain boundary", new Vector2(0, -95), new Vector2(270, 48), Card,
                () => SetPrompt("Analyze whether the selected region boundary separates a meaningful value regime from the rest of the slab."));
            CreateButton(panelContent, "Depth profile", new Vector2(330, -95), new Vector2(270, 48), Card,
                () => SetPrompt("Create a clear statistical comparison of selected versus rest for this depth slab."));

            string run = jobRunning ? "ANALYZING... " + Mathf.RoundToInt(progress * 100) + "%" : "SEND REGION SLAB TO MATPLOT";
            CreateButton(panelContent, run, new Vector2(0, -185), new Vector2(520, 58), jobRunning ? Card : Cyan, StartMatPlotJob);
        }

        private void BuildResultStage()
        {
            CreateText(panelContent, "5. VERIFIED RESULT", 27, FontStyle.Bold,
                new Vector2(-120, 220), new Vector2(790, 38), TextAnchor.MiddleLeft, Ink);
            CreateButton(panelContent, "Rematerialize", new Vector2(390, 220), new Vector2(225, 42), Amber,
                () => Navigate(Stage.Matrix));
            CreateButton(panelContent, "New question", new Vector2(0, 220), new Vector2(200, 42), Card,
                () => Navigate(Stage.Analyze));
            if (chartImage != null)
                CreateRawImage(panelContent, chartImage, new Vector2(0, -18), new Vector2(1020, 430));
        }

        private void LoadDataset(int index)
        {
            if (index < 0 || index >= datasets.Count || jobRunning)
                return;
            VolumeSTCubeSliceDataset next = datasets[index];
            SetStatus("Materializing " + next.Name + " as a continuous cube...");
            if (currentView != null)
                VolumeSTCubeAPI.DestroyView(currentView.viewId);

            VolumeSTCubeConfig config = VolumeSTCubeConfig.Default("quest_spatial_slab_lab");
            config.datasetName = next.Name;
            config.dataLayout = VolumeSTCubeDataLayout.XYZTimeSeries;
            config.showTimeline = false;
            config.timelineAutoPlay = false;
            config.opacity = 0.82f;
            if (!VolumeSTCubeAPI.TryCreateViewFromRawDirectory(next.DirectoryPath, config, out currentView, out string error))
            {
                SetStatus(error);
                return;
            }

            selectedDataset = next;
            selectedTime = Mathf.Clamp(next.TimeCount / 2, 0, Mathf.Max(0, next.TimeCount - 1));
            selectedZ = Mathf.Clamp(next.DimZ / 2, 0, Mathf.Max(0, next.DimZ - 1));
            slabNormalized = next.DimZ > 1 ? selectedZ / (float)(next.DimZ - 1) : 0.5f;
            ClearChart();
            HideLegacyAxis();
            FrameVolume();
            ApplyTimeFilter();
            RefreshSlabTexture();
            RebuildTimeMarkers();
            UpdateSlabVisual(false);
            SetStatus(next.Name + " ready: " + next.TimeCount + " times x " + next.DimZ + " depth layers.");
            BuildStage();
        }

        private void SetTime(int timeIndex)
        {
            if (selectedDataset == null)
                return;
            selectedTime = Mathf.Clamp(timeIndex, 0, selectedDataset.TimeCount - 1);
            ApplyTimeFilter();
            RefreshSlabTexture();
            RebuildTimeMarkers();
            SetStatus("Time pivot: " + selectedDataset.GetTimeLabel(selectedTime) + ", z=" + selectedZ + ".");
            BuildStage();
        }

        private void ApplyTimeFilter()
        {
            if (currentView == null || selectedDataset == null)
                return;
            float minimum = selectedTime / (float)selectedDataset.TimeCount;
            float maximum = (selectedTime + 1) / (float)selectedDataset.TimeCount;
            currentView.ApplyTimeFilter(minimum, maximum);
        }

        private void SetDepth(float normalized)
        {
            slabNormalized = Mathf.Clamp01(normalized);
            UpdateSlabVisual(true);
            RefreshSlabTexture();
            BuildStage();
        }

        private void BeginSlabInteraction()
        {
            if (selectedDataset == null || rayInteractor == null)
                return;
            if (drawingRegion)
            {
                if (TryGetSlabPoint(rayInteractor.PointerRay, out Vector2 point))
                {
                    regionDragging = true;
                    regionStart = point;
                    region = new Rect(point.x, point.y, 0.001f, 0.001f);
                    UpdateRegionVisual();
                }
                return;
            }

            draggingSlab = true;
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                desktopDragStartMouseY = Input.mousePosition.y;
                desktopDragStartSlab = slabNormalized;
                return;
            }
#endif
            float handNormalized = GetHandDepthNormalized();
            slabDragOffset = slabNormalized - handNormalized;
        }

        private void UpdateSlabInteraction()
        {
            if (rayInteractor == null || selectedDataset == null)
                return;
            if (draggingSlab)
            {
                if (rayInteractor.TriggerHeld)
                {
#if UNITY_EDITOR
                    if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
                        slabNormalized = Mathf.Clamp01(desktopDragStartSlab +
                            (Input.mousePosition.y - desktopDragStartMouseY) / Mathf.Max(360.0f, Screen.height * 0.72f));
                    else
#endif
                    slabNormalized = Mathf.Clamp01(GetHandDepthNormalized() + slabDragOffset);
                    UpdateSlabVisual(false);
                }
                if (rayInteractor.TriggerReleased)
                {
                    draggingSlab = false;
                    RefreshSlabTexture();
                    SetStatus("Slab grounded at z=" + selectedZ + ". Materialize or draw a region.");
                    BuildStage();
                }
            }
            if (regionDragging)
            {
                if (rayInteractor.TriggerHeld && TryGetSlabPoint(rayInteractor.PointerRay, out Vector2 point))
                {
                    float xMin = Mathf.Min(regionStart.x, point.x);
                    float yMin = Mathf.Min(regionStart.y, point.y);
                    region = new Rect(xMin, yMin, Mathf.Abs(point.x - regionStart.x), Mathf.Abs(point.y - regionStart.y));
                    UpdateRegionVisual();
                }
                if (rayInteractor.TriggerReleased)
                {
                    regionDragging = false;
                    drawingRegion = false;
                    if (region.width < 0.04f || region.height < 0.04f)
                        region = new Rect(0.28f, 0.28f, 0.44f, 0.44f);
                    UpdateRegionVisual();
                    SetStatus("Region grounded. It will be compared with the rest of the slab.");
                    BuildStage();
                }
            }
        }

        private float GetHandDepthNormalized()
        {
            Vector3 local = spatialRoot.transform.InverseTransformPoint(rayInteractor.transform.position);
            return Mathf.InverseLerp(-0.54f, 0.54f, local.y);
        }

        private bool TryGetSlabPoint(Ray ray, out Vector2 normalized)
        {
            normalized = Vector2.zero;
            Plane plane = new Plane(spatialRoot.transform.up, slabObject.transform.position);
            if (!plane.Raycast(ray, out float distance) || distance < 0.0f || distance > rayInteractor.maxDistance)
                return false;
            Vector3 local = spatialRoot.transform.InverseTransformPoint(ray.GetPoint(distance));
            normalized = new Vector2(Mathf.Clamp01(local.x / 1.08f + 0.5f), Mathf.Clamp01(local.z / 1.08f + 0.5f));
            return true;
        }

        private void UpdateSlabVisual(bool updateLabel)
        {
            if (slabObject == null)
                return;
            float y = Mathf.Lerp(-0.54f, 0.54f, slabNormalized);
            slabObject.transform.localPosition = new Vector3(0.0f, y, 0.0f);
            slabPreviewObject.transform.localPosition = new Vector3(0.0f, y + 0.013f, 0.0f);
            regionRoot.transform.localPosition = new Vector3(0.0f, y + 0.024f, 0.0f);
            if (selectedDataset != null)
                selectedZ = Mathf.Clamp(Mathf.RoundToInt(slabNormalized * (selectedDataset.DimZ - 1)), 0, selectedDataset.DimZ - 1);
            if (updateLabel && slabLabel != null && selectedDataset != null)
                slabLabel.text = selectedDataset.Name + "  |  " + selectedDataset.GetTimeLabel(selectedTime) + "  |  z=" + selectedZ;
        }

        private void RefreshSlabTexture()
        {
            if (selectedDataset == null)
                return;
            try
            {
                if (slabTexture != null)
                    Destroy(slabTexture);
                VolumeSTCubeRawSlice slice = VolumeSTCubeRawSliceReader.ReadSlice(
                    selectedDataset.RawPaths[selectedTime], selectedDataset.IniPaths[selectedTime], selectedZ);
                slabTexture = VolumeSTCubeRawSliceReader.CreatePreviewTexture(slice, 512, 512);
                slabPreviewMaterial.mainTexture = slabTexture;
            }
            catch (Exception exception)
            {
                SetStatus("Slab read failed: " + exception.Message);
            }
        }

        private void BuildMatrixTextures()
        {
            DestroyTextures(matrixTextures);
            matrixTextures = new Texture2D[9];
            if (selectedDataset == null)
                return;
            matrixTimes[0] = Mathf.Max(0, selectedTime - 5);
            matrixTimes[1] = selectedTime;
            matrixTimes[2] = Mathf.Min(selectedDataset.TimeCount - 1, selectedTime + 5);
            matrixDepths[0] = Mathf.Max(0, selectedDataset.DimZ - 2);
            matrixDepths[1] = Mathf.Clamp(selectedDataset.DimZ / 2, 0, selectedDataset.DimZ - 1);
            matrixDepths[2] = Mathf.Min(selectedDataset.DimZ - 1, 1);
            try
            {
                for (int row = 0; row < 3; row++)
                {
                    for (int column = 0; column < 3; column++)
                    {
                        VolumeSTCubeRawSlice slice = VolumeSTCubeRawSliceReader.ReadSlice(
                            selectedDataset.RawPaths[matrixTimes[column]],
                            selectedDataset.IniPaths[matrixTimes[column]], matrixDepths[row]);
                        matrixTextures[row * 3 + column] = VolumeSTCubeRawSliceReader.CreatePreviewTexture(slice, 260, 92);
                    }
                }
                SetStatus("Fill-Matrix materialized: time x depth = 3 x 3 real XY slabs.");
            }
            catch (Exception exception)
            {
                SetStatus("Fill-Matrix failed: " + exception.Message);
            }
        }

        private void SelectMatrixCell(int column, int row)
        {
            selectedTime = matrixTimes[Mathf.Clamp(column, 0, 2)];
            selectedZ = matrixDepths[Mathf.Clamp(row, 0, 2)];
            slabNormalized = selectedDataset.DimZ > 1 ? selectedZ / (float)(selectedDataset.DimZ - 1) : 0.5f;
            ApplyTimeFilter();
            UpdateSlabVisual(false);
            RefreshSlabTexture();
            RebuildTimeMarkers();
            SetStatus("Grounded matrix cell: " + selectedDataset.GetTimeLabel(selectedTime) + ", z=" + selectedZ + ".");
            BuildStage();
        }

        private void ToggleRegionDrawing()
        {
            drawingRegion = !drawingRegion;
            SetStatus(drawingRegion ? "Draw mode: drag directly across the cyan slab." : "Draw mode cancelled.");
            BuildStage();
        }

        private void CenterRegion()
        {
            drawingRegion = false;
            region = new Rect(0.28f, 0.28f, 0.44f, 0.44f);
            UpdateRegionVisual();
            SetStatus("Centered region restored.");
            BuildStage();
        }

        private void UpdateRegionVisual()
        {
            if (regionRoot == null)
                return;
            float x0 = (region.xMin - 0.5f) * 1.08f;
            float x1 = (region.xMax - 0.5f) * 1.08f;
            float z0 = (region.yMin - 0.5f) * 1.08f;
            float z1 = (region.yMax - 0.5f) * 1.08f;
            Vector3 a = new Vector3(x0, 0, z0);
            Vector3 b = new Vector3(x1, 0, z0);
            Vector3 c = new Vector3(x1, 0, z1);
            Vector3 d = new Vector3(x0, 0, z1);
            SetLine(regionLines[0], a, b);
            SetLine(regionLines[1], b, c);
            SetLine(regionLines[2], c, d);
            SetLine(regionLines[3], d, a);
        }

        private void SetPrompt(string value)
        {
            prompt = value;
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            BuildStage();
        }

        private void OpenKeyboard()
        {
            if (jobRunning)
                return;
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                desktopEditingPrompt = true;
                SetStatus("Prompt editing: type in the Game view. Enter or Esc saves and finishes.");
                return;
            }
#endif
            keyboard = TouchScreenKeyboard.Open(prompt, TouchScreenKeyboardType.Default, false, true, false, false,
                "Ask about the grounded slab");
        }

        private void UpdateKeyboard()
        {
#if UNITY_EDITOR
            if (desktopEditingPrompt)
            {
                bool commit = false;
                string typed = Input.inputString;
                for (int index = 0; index < typed.Length; index++)
                {
                    char character = typed[index];
                    if (character == '\b')
                    {
                        if (prompt.Length > 0)
                            prompt = prompt.Substring(0, prompt.Length - 1);
                    }
                    else if (character == '\n' || character == '\r')
                    {
                        commit = true;
                    }
                    else if (!char.IsControl(character))
                    {
                        prompt += character;
                    }
                }
                if (promptText != null)
                    promptText.text = prompt;
                if (Input.GetKeyDown(KeyCode.Escape))
                    commit = true;
                if (!commit)
                    return;

                desktopEditingPrompt = false;
                PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
                PlayerPrefs.Save();
                SetStatus("Prompt saved. Click ANALYZE WITH MATPLOTAGENT.");
                BuildStage();
                return;
            }
#endif
            if (keyboard == null)
                return;
            prompt = keyboard.text;
            if (promptText != null)
                promptText.text = prompt;
            if (keyboard.status == TouchScreenKeyboard.Status.Visible)
                return;
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            keyboard = null;
            BuildStage();
        }

        private void StartMatPlotJob()
        {
            if (selectedDataset == null || jobRunning || string.IsNullOrWhiteSpace(prompt))
                return;
            string csv;
            try
            {
                string output = Path.Combine(Application.temporaryCachePath, "VolumeSTCubeSpatial");
                csv = VolumeSTCubeRawSliceReader.ExportRegionCsv(selectedDataset, selectedTime, selectedZ, output, region);
            }
            catch (Exception exception)
            {
                SetStatus("Region export failed: " + exception.Message);
                return;
            }

            jobRunning = true;
            progress = 0.0f;
            BuildStage();
            string contextualPrompt = prompt.Trim() +
                "\n\nThis CSV is a grounded XY slab from a continuous XYZ+T field." +
                " Columns are x, y, value, region. Region is either selected or rest." +
                " Variable: " + selectedDataset.Name + ". Time: " + selectedDataset.GetTimeLabel(selectedTime) +
                ". Z layer: " + selectedZ + " of " + selectedDataset.DimZ + "." +
                " Clearly distinguish selected from rest and do not invent physical units.";
            VolumeSTCubeMatPlotClient client = new VolumeSTCubeMatPlotClient(matPlotUrl, 180);
            StartCoroutine(client.Run(contextualPrompt, csv, OnJobProgress, OnJobComplete));
        }

        private void OnJobProgress(string message, float value)
        {
            progress = value;
            SetStatus(message + " (" + Mathf.RoundToInt(value * 100) + "%)");
        }

        private void OnJobComplete(VolumeSTCubeMatPlotResult result)
        {
            jobRunning = false;
            if (result == null || !result.Succeeded)
            {
                SetStatus(result != null ? result.Error : "MatPlotAgent returned no result.");
                BuildStage();
                return;
            }
            ClearChart();
            chartImage = result.Image;
            stage = Stage.Result;
            SetStatus("Verified result ready. Job " + result.JobId + ".");
            BuildStage();
        }

        private void FrameVolume()
        {
            VolumeControllerObject controller = FindObjectOfType<VolumeControllerObject>();
            if (controller == null)
                return;
            controller.transform.position = spatialRoot.transform.position;
            controller.transform.rotation = spatialRoot.transform.rotation;
            controller.transform.localScale = Vector3.one * 0.105f;
        }

        private static void HideLegacyAxis()
        {
            MonoBehaviour[] behaviours = FindObjectsOfType<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour != null && behaviour.GetType().Name == "AxisContainer")
                    behaviour.gameObject.SetActive(false);
            }
        }

        private static void HideInitialSceneVolumes()
        {
            VolumeControllerObject[] controllers = FindObjectsOfType<VolumeControllerObject>();
            for (int i = 0; i < controllers.Length; i++)
                controllers[i].gameObject.SetActive(false);
        }

        private Button CreateButton(RectTransform parent, string label, Vector2 position, Vector2 size, Color color, Action action)
        {
            GameObject obj = new GameObject(label, typeof(RectTransform));
            obj.layer = 5;
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            Image image = obj.AddComponent<Image>();
            image.color = color;
            Button button = obj.AddComponent<Button>();
            button.targetGraphic = image;
            CreateText(rect, label, Mathf.RoundToInt(Mathf.Clamp(size.y * 0.37f, 15, 21)), FontStyle.Bold,
                Vector2.zero, size - new Vector2(12, 8), TextAnchor.MiddleCenter, Ink).raycastTarget = false;
            BoxCollider collider = obj.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(size.x, size.y, 12);
            VolumeSTCubeQuestClickTarget target = obj.AddComponent<VolumeSTCubeQuestClickTarget>();
            target.Clicked = action;
            return button;
        }

        private void CreateTextureCard(RectTransform parent, Texture texture, string label, Vector2 position, Vector2 size,
            Color color, Action action)
        {
            GameObject cardObject = new GameObject(label, typeof(RectTransform));
            cardObject.layer = 5;
            cardObject.transform.SetParent(parent, false);
            RectTransform card = cardObject.GetComponent<RectTransform>();
            card.sizeDelta = size;
            card.anchoredPosition = position;
            cardObject.AddComponent<Image>().color = color;
            CreateRawImage(card, texture, new Vector2(0, 8), new Vector2(size.x - 12, size.y - 30));
            CreateText(card, label, 14, FontStyle.Bold, new Vector2(0, -size.y * 0.4f),
                new Vector2(size.x - 8, 18), TextAnchor.MiddleCenter, Ink);
            BoxCollider collider = cardObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(size.x, size.y, 12);
            cardObject.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked = action;
        }

        private RawImage CreateRawImage(RectTransform parent, Texture texture, Vector2 position, Vector2 size)
        {
            GameObject obj = new GameObject("Data image", typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            RawImage image = obj.AddComponent<RawImage>();
            image.texture = texture;
            image.color = Color.white;
            image.raycastTarget = false;
            if (texture != null)
            {
                AspectRatioFitter fitter = obj.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = texture.width / (float)Mathf.Max(1, texture.height);
            }
            return image;
        }

        private Text CreateTextBox(RectTransform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            GameObject obj = new GameObject("Question", typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            obj.AddComponent<Image>().color = new Color(0.008f, 0.017f, 0.028f, 1.0f);
            return CreateText(rect, value, fontSize, FontStyle.Normal, Vector2.zero,
                size - new Vector2(24, 18), TextAnchor.MiddleLeft, Ink);
        }

        private Text CreateText(RectTransform parent, string value, int fontSize, FontStyle style,
            Vector2 position, Vector2 size, TextAnchor anchor, Color color)
        {
            GameObject obj = new GameObject("Text", typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            Text text = obj.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = Mathf.RoundToInt(fontSize * UiFontScale);
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = color;
            text.lineSpacing = 1.05f;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private LineRenderer CreateWorldLine(string name, Transform parent, Vector3 a, Vector3 b, Color color, float width)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            Material material = new Material(Shader.Find("Sprites/Default"));
            material.color = color;
            line.material = material;
            return line;
        }

        private TextMesh CreateWorldLabel(string value, Vector3 localPosition, float characterSize,
            TextAnchor anchor, Color color, Transform customParent = null)
        {
            GameObject obj = new GameObject(value);
            obj.transform.SetParent(customParent != null ? customParent : spatialRoot.transform, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = Quaternion.identity;
            TextMesh text = obj.AddComponent<TextMesh>();
            text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            // Double the glyph raster resolution while preserving the same
            // physical world size. This is much sharper in both Game view and Quest.
            text.fontSize = 128;
            text.characterSize = characterSize * 0.5f;
            text.anchor = anchor;
            text.alignment = TextAlignment.Center;
            text.color = color;
            return text;
        }

        private static void SetLine(LineRenderer line, Vector3 a, Vector3 b)
        {
            if (line == null)
                return;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
            Debug.Log("VolumeSTCube Slab Lab: " + message);
        }

        private void ClearChart()
        {
            if (chartImage != null)
                Destroy(chartImage);
            chartImage = null;
            progress = 0;
        }

        private static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }

        private static void DestroyTextures(Texture2D[] textures)
        {
            if (textures == null)
                return;
            for (int i = 0; i < textures.Length; i++)
                if (textures[i] != null)
                    Destroy(textures[i]);
        }

        private void OnDestroy()
        {
            if (slabTexture != null)
                Destroy(slabTexture);
            DestroyTextures(matrixTextures);
            if (chartImage != null)
                Destroy(chartImage);
            if (currentView != null)
                VolumeSTCubeAPI.DestroyView(currentView.viewId);
        }
    }
}
