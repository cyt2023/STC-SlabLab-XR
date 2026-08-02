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
        private const int MaxFacetAxisBuckets = 9;
        private const int MaxFacetCells = MaxFacetAxisBuckets * MaxFacetAxisBuckets;
        private enum Stage { DatasetImport, Field, Slab, Matrix, Analyze, Result }
        private enum DimensionRole { Fixed, Faceted, Mapped }
        private enum BoundaryDimension { Time, Depth, Horizontal, Variable }
        private enum DraftOperation { None, Pivot, Drill, RollUp }
        private enum GroundMode { Aggregate, Playback }

        private sealed class AnalysisNodeState
        {
            public string nodeId;
            public string parentNodeId;
            public DraftOperation bornFrom;
            public string jobId;
            public string snapshotId;
            public string datasetId;
            public string variableId;
            public string rawIntent;
            public string analyticTask;
            public string intentDisplayLabel;
            public bool hasResolvedIntent;
            public S4DDigestResult digest;
            public string digestError;
            public bool digestPending;
            public string title;
            public string subtitle;
            public Texture2D gridImage;
            public string chartResultJson;
            public int timeBoundaryStart;
            public int timeBoundaryEnd;
            public float depthBoundaryLow;
            public float depthBoundaryHigh;
            public int[] roleValues;
            public S4DIndexBucketRequest[] timeBuckets;
            public S4DIndexBucketRequest[] depthBuckets;
            public bool gridTransposed;
            public bool inspected;
            public bool boundarySuspect;
            public bool pinned;
            public bool dismissed;
            public bool stale;
            public bool[] staleCells;
            public bool[] verifiedCells;
            public bool[] suspectCells;
            public bool[] pinnedCells;
            public float sharedMinimum;
            public float sharedMaximum;
            public string sharedUnit;
            public string[] cellSnapshotIds;
        }

        private sealed class TrailEventState
        {
            public int sequence;
            public string nodeId;
            public string kind;
            public string detail;
        }

        private readonly List<VolumeSTCubeSliceDataset> datasets = new List<VolumeSTCubeSliceDataset>();
        private readonly List<GameObject> timeMarkers = new List<GameObject>();
        private readonly List<AnalysisNodeState> analysisNodes = new List<AnalysisNodeState>();
        private readonly List<TrailEventState> trailEvents =
            new List<TrailEventState>();
        private int nextTrailEventSequence = 1;
        private readonly LineRenderer[] regionLines = new LineRenderer[40];
        private readonly GameObject[] timeBoundaryHandles = new GameObject[2];
        private readonly GameObject[] depthBoundaryPlanes = new GameObject[2];
        private readonly TextMesh[] timeBoundaryValueLabels = new TextMesh[2];
        private readonly TextMesh[] depthBoundaryValueLabels = new TextMesh[2];

        private Camera xrCamera;
        private VolumeSTCubeQuestRayInteractor rayInteractor;
        private Transform leftController;
        private Transform grabbedPanel;
        private float grabbedPanelDistance;
        private bool groundDocked;
        private Vector3 panelPreGroundPosition;
        private Quaternion panelPreGroundRotation;
        private Vector3 panelPreGroundScale;
        private Font font;
        private Canvas panelCanvas;
        private Canvas mainMenuCanvas;
        private Canvas boundaryCanvas;
        private Canvas trailCanvas;
        private Canvas facetGridCanvas;
        private Canvas slabPreviewCanvas;
        private Canvas intentCanvas;
        private RectTransform panelContent;
        private RectTransform mainMenuContent;
        private RectTransform boundaryContent;
        private RectTransform trailContent;
        private RectTransform facetGridContent;
        private RectTransform slabPreviewContent;
        private RectTransform intentContent;
        private Text statusText;
        private Text panelTitleText;
        private Text panelFlowText;
        private Text mainMenuDataLabel;
        private Text promptText;
        private Text intentPromptText;
        private Text slabLabel;
        private GameObject spatialRoot;
        private GameObject slabObject;
        private GameObject slabPreviewObject;
        private Material slabPreviewMaterial;
        private GameObject regionRoot;
        private Transform timeRail;
        private LineRenderer groundLink;
        private LineRenderer groundTimeRangeLine;
        private TextMesh groundTimeRangeLabel;
        private GameObject groundDepthBand;
        private readonly GameObject[] groundDepthRangePlanes = new GameObject[2];
        private TextMesh groundDepthRangeLabel;
        private Transform selectedFacetCellAnchor;
        private Coroutine groundPlaybackCoroutine;
        private TextMesh timeAxisLabel;
        private TextMesh variableAxisLabel;
        private TextMesh depthAxisLabel;
        private readonly LineRenderer[] timeBucketAxisSegments = new LineRenderer[3];
        private readonly LineRenderer[] depthBucketAxisSegments = new LineRenderer[3];
        private readonly TextMesh[] timeBucketAxisLabels = new TextMesh[3];
        private readonly TextMesh[] depthBucketAxisLabels = new TextMesh[3];
        private GameObject depthInspectionUpperStack;
        private GameObject depthInspectionLowerStack;
        private readonly List<Renderer> depthInspectionStackRenderers =
            new List<Renderer>();
        private TextMesh depthInspectionLabel;
        private Coroutine depthInspectionCoroutine;
        private bool depthInspectionActive;
        private int depthInspectionZ = -1;
        private int depthInspectionOriginalZ;
        private float depthInspectionOriginalNormalized;
        private VolumeSTCubeSliceDataset selectedDataset;
        private VolumeSTCubeView currentView;
        private VolumeRenderedObject groundAggregateVolume;
        private VolumeDataset groundAggregateDataset;
        private Texture2D slabTexture;
        private Texture2D[] matrixTextures = new Texture2D[0];
        private readonly Texture2D[] streamingCellTextures = new Texture2D[MaxFacetCells];
        private Texture2D matrixPreviewAtlas;
        private readonly float[] matrixMinimums = new float[MaxFacetCells];
        private readonly float[] matrixMaximums = new float[MaxFacetCells];
        private readonly float[] matrixMeans = new float[MaxFacetCells];
        private Texture2D s4dGridImage;
        private Texture2D sharedColorbarTexture;
        private Texture2D chartImage;
        private string s4dGridFailure = string.Empty;
        private string s4dChartResultJson;
        private string s4dSnapshotId;
        private string s4dJobId;
        private S4DDigestResult currentDigest;
        private string digestError = string.Empty;
        private bool digestRunning;
        private string groundAggregateSnapshotId;
        private float s4dSharedMinimum;
        private float s4dSharedMaximum = 1.0f;
        private string s4dSharedUnit = string.Empty;
        private VolumeSTCubeS4DAnalysisClient s4dClient;
        private bool datasetManifestResolving;
        private string datasetManifestError = string.Empty;
        private bool groundAggregateLoading;
        private int[] matrixTimes = new int[MaxFacetAxisBuckets];
        private int[] matrixDepths = new int[MaxFacetAxisBuckets];
        private S4DIndexBucketRequest[] activeTimeBuckets;
        private S4DIndexBucketRequest[] activeDepthBuckets;
        private S4DIndexBucketRequest[] authoredTimeBuckets;
        private S4DIndexBucketRequest[] authoredDepthBuckets;
        private int activeGridColumns = 3;
        private int activeGridRows = 3;
        private bool activeGridTransposed;
        private bool facetGridLayered;
        private int facetGridPeeledLayers;
        private bool facetGridPreviousTransposed;
        private int facetGridPreviousColumns = 3;
        private int facetGridPreviousRows = 3;
        private bool pivotTransposed;
        private int selectedTime;
        private int selectedZ;
        private float slabNormalized = 0.5f;
        private Stage stage = Stage.DatasetImport;
        private bool datasetImportConfirmed;
        private bool initialized;
        private bool draggingSlab;
        private float slabDragOffset;
#if UNITY_EDITOR
        private float desktopDragStartMouseY;
        private float desktopDragStartSlab;
        private float desktopDepthBoundaryStartMouseY;
        private float desktopDepthBoundaryStartValue;
        private bool desktopEditingPrompt;
#endif
        private bool drawingRegion;
        private bool regionDragging;
        private bool timeBoundaryDragging;
        private int activeTimeBoundary;
        private int timeBoundaryStart = 9;
        private int timeBoundaryEnd = 19;
        private bool depthBoundaryDragging;
        private int activeDepthBoundary;
        private float depthBoundaryLow = 0.24f;
        private float depthBoundaryHigh = 0.68f;
        private bool boundaryEditActive;
        private Stage boundaryReturnStage = Stage.Slab;
        private bool authorBoundaryConfirmed;
        private bool initialBoundarySetupActive;
        private bool initialTimeBoundaryComplete;
        private bool initialDepthBoundaryComplete;
        private int savedTimeBoundaryStart;
        private int savedTimeBoundaryEnd;
        private int savedSelectedTime;
        private float savedDepthBoundaryLow;
        private float savedDepthBoundaryHigh;
        private float volumeLocalMinY = -FieldHalfHeight * 0.82f;
        private float volumeLocalMaxY = FieldHalfHeight * 0.82f;
        private Vector2 regionStart;
        private Rect region = new Rect(0.28f, 0.28f, 0.44f, 0.44f);
        private bool jobRunning;
        private bool gridStale;
        private bool cubeVisible = true;
        private bool smallMultiples;
        private bool slabPreviewBuilt;
        private bool intentConfigured;
        private bool intentResolving;
        private string intentMode = "CHARACTERIZE DISTRIBUTION";
        private string intentFocus = string.Empty;
        private string intentTask = "characterize_distribution";
        private bool fullMatrixPendingIntent;
        private string intentResolutionError = string.Empty;
        private float intentConfidence;
        private bool intentUsedFallback;
        private bool placementConfirmed;
        private bool inspected;
        private bool boundarySuspect;
        private BoundaryDimension boundaryDimension = BoundaryDimension.Time;
        private DraftOperation draftOperation = DraftOperation.None;
        private AnalysisNodeState currentAnalysisNode;
        private string draftSourceNodeId;
        private string pendingDeleteNodeId;
        private int nextAnalysisNodeNumber = 1;
        private GroundMode groundMode = GroundMode.Aggregate;
        private int selectedGridColumn = 1;
        private int selectedGridRow;
        private bool gridCellSelected;
        private bool selectedCellPinned;
        private readonly bool[] facetCellPinned = new bool[MaxFacetCells];
        private readonly bool[] facetCellInspected = new bool[MaxFacetCells];
        private readonly bool[] facetCellBoundarySuspect = new bool[MaxFacetCells];
        private readonly bool[] facetCellStale = new bool[MaxFacetCells];
        private readonly bool[] rematerializedCellMask = new bool[MaxFacetCells];
        private readonly string[] facetCellSnapshotIds = new string[MaxFacetCells];
        private bool rematerializingStaleCells;
        private readonly DimensionRole[] roles =
        {
            DimensionRole.Faceted,
            DimensionRole.Faceted,
            DimensionRole.Mapped,
            DimensionRole.Fixed
        };
        private readonly bool[] selectedTimeTicks = new bool[MaxFacetAxisBuckets];
        private readonly bool[] selectedDepthTicks = new bool[MaxFacetAxisBuckets];
        private readonly int[] timeRollupGroups = new int[MaxFacetAxisBuckets];
        private readonly int[] depthRollupGroups = new int[MaxFacetAxisBuckets];
        private int draftTargetDimension;
        private int activeRollupGroup = 1;
        private int digestColumnPage;
        private int digestRowPage;
        private float progress;
        private TouchScreenKeyboard keyboard;
        private bool voiceInputActive;
        private bool voiceReviewPending;
        private string prompt = "Compare the selected region with the rest of the XY slab and explain the strongest spatial difference.";
        private string matPlotUrl = "http://127.0.0.1:8010";
        private string s4dUrl = "http://127.0.0.1:8020";
        private string dataRoot;
        // A restrained scale keeps dense analytical panels readable in Quest without
        // making labels collide with their cards and controls.
        private const float UiFontScale = 1.22f;
        private const float FieldOpacity = 0.82f;
        private const float GroundContextOpacity = 0.16f;
        private const float FieldHalfWidth = 0.90f;
        private const float FieldHalfHeight = 0.84f;
        private const float FieldHalfDepth = 0.66f;
        private const float TimeRailHalfWidth = 0.82f;
        private const float FieldVerticalExaggeration = 2.15f;

        private static readonly Color Ink = new Color(0.98f, 0.995f, 1.0f, 1.0f);
        private static readonly Color Panel = new Color(0.010f, 0.022f, 0.036f, 0.975f);
        private static readonly Color Card = new Color(0.036f, 0.063f, 0.090f, 0.985f);
        private static readonly Color Cyan = new Color(0.05f, 0.92f, 1.0f, 1.0f);
        private static readonly Color Amber = new Color(1.0f, 0.62f, 0.13f, 1.0f);
        private static readonly Color Green = new Color(0.2f, 1.0f, 0.55f, 1.0f);
        private static readonly Color Purple = new Color(0.66f, 0.23f, 0.88f, 1.0f);
        private static readonly Color Muted = new Color(0.53f, 0.65f, 0.73f, 1.0f);
        private static readonly Color Danger = new Color(1.0f, 0.28f, 0.28f, 1.0f);
        private static readonly Color TimeColor = new Color(1.0f, 0.70f, 0.0f, 1.0f);
        private static readonly Color DepthColor = new Color(0.0f, 0.72f, 0.83f, 1.0f);
        private static readonly Color DepthAxisColor = new Color(0.34f, 0.56f, 1.0f, 1.0f);
        private static readonly Color HorizontalColor = new Color(0.26f, 0.63f, 0.28f, 1.0f);
        private static readonly Color VariableColor = new Color(0.56f, 0.14f, 0.67f, 1.0f);
        private static readonly Vector3 PrimaryToolDockPosition =
            new Vector3(0.44f, 1.48f, 1.05f);
        private static readonly Vector3 BoundaryToolDockPosition =
            new Vector3(0.20f, 1.48f, 1.02f);
        private static readonly Vector3 SlabPreviewDockPosition =
            new Vector3(-0.25f, 2.02f, 1.10f);
        private static readonly Vector3 IntentToolDockPosition =
            new Vector3(0.46f, 2.02f, 1.08f);
        private static Sprite roundedUiSprite;

        public bool IsBoundaryEditing
        {
            get { return boundaryEditActive; }
        }

        public void Initialize(Camera camera, VolumeSTCubeQuestRayInteractor interactor,
            Transform leftControllerTransform = null)
        {
            xrCamera = camera;
            rayInteractor = interactor;
            leftController = leftControllerTransform;
            initialized = true;
        }

        private void Start()
        {
            if (!initialized)
                return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            prompt = PlayerPrefs.GetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            ResetSelectedTicksToActiveBuckets();
            matPlotUrl = PlayerPrefs.GetString("VolumeSTCube.Quest.MatPlotUrl", matPlotUrl);
            s4dUrl = PlayerPrefs.GetString("VolumeSTCube.Quest.S4DUrl", s4dUrl);
            HideInitialSceneVolumes();
            CreateSpatialCube();
            if (spatialRoot != null)
                spatialRoot.SetActive(false);
            CreatePanel();
            CreateMainMenu();
            CreateBoundaryPanel();
            CreateTrailPanel();
            CreateFacetGridPanel();
            CreateSlabPreviewPanel();
            CreateIntentPanel();
            RefreshDatasets();
#if UNITY_EDITOR
            panelCanvas.gameObject.SetActive(true);
            mainMenuCanvas.gameObject.SetActive(false);
            slabPreviewCanvas.gameObject.SetActive(false);
            intentCanvas.gameObject.SetActive(false);
#else
            panelCanvas.gameObject.SetActive(false);
            mainMenuCanvas.gameObject.SetActive(false);
            slabPreviewCanvas.gameObject.SetActive(false);
            intentCanvas.gameObject.SetActive(false);
#endif
        }

        private void Update()
        {
            UpdateKeyboard();
            UpdateSlabInteraction();
            UpdateTimeBoundaryInteraction();
            UpdateDepthBoundaryInteraction();
            UpdatePanelGrab();
            UpdateGroundEvidenceLink();
        }

        public void TogglePanel()
        {
            if (mainMenuCanvas == null)
                return;
            bool next = !mainMenuCanvas.gameObject.activeSelf;
            if (next)
            {
                ShowPrimaryTool(mainMenuCanvas);
                BuildMainMenu();
            }
            else
            {
                mainMenuCanvas.gameObject.SetActive(false);
            }
        }

        public void ToggleSlabFrame()
        {
            if (panelCanvas == null)
                return;
            bool next = !panelCanvas.gameObject.activeSelf;
            if (!next)
            {
                panelCanvas.gameObject.SetActive(false);
                if (slabPreviewCanvas != null)
                    slabPreviewCanvas.gameObject.SetActive(false);
                if (intentCanvas != null)
                    intentCanvas.gameObject.SetActive(false);
                return;
            }
            ShowPrimaryTool(panelCanvas);
            if (slabPreviewBuilt && slabPreviewCanvas != null)
            {
                slabPreviewCanvas.gameObject.SetActive(true);
                BuildSlabPreviewPanel();
            }
#if !UNITY_EDITOR
            if (leftController != null)
                PlaceSlabFrameNearLeftHand();
#endif
        }

        private void ShowPrimaryTool(Canvas tool)
        {
            if (tool == null)
                return;
            HidePrimaryToolsExcept(tool);
            tool.gameObject.SetActive(true);
        }

        private void HidePrimaryToolsExcept(Canvas exception)
        {
            if (mainMenuCanvas != null && mainMenuCanvas != exception)
                mainMenuCanvas.gameObject.SetActive(false);
            if (boundaryCanvas != null && boundaryCanvas != exception)
            {
                boundaryCanvas.gameObject.SetActive(false);
                SetTimeBoundaryHandleVisibility(false);
                SetDepthBoundaryVisibility(false);
            }
            if (trailCanvas != null && trailCanvas != exception)
                trailCanvas.gameObject.SetActive(false);
            if (panelCanvas != null && panelCanvas != exception)
            {
                SetGroundDock(false);
                panelCanvas.gameObject.SetActive(false);
                if (slabPreviewCanvas != null)
                    slabPreviewCanvas.gameObject.SetActive(false);
                if (intentCanvas != null)
                    intentCanvas.gameObject.SetActive(false);
            }
        }

        public void ToggleFacetGrid()
        {
            if (facetGridCanvas == null)
                return;
            bool next = !facetGridCanvas.gameObject.activeSelf;
            facetGridCanvas.gameObject.SetActive(next);
            if (next)
                BuildFacetGridPanel();
        }

        public void ResetVolumeLayout()
        {
            FrameVolume();
        }

        private void PlaceSlabFrameNearLeftHand()
        {
            if (panelCanvas == null || leftController == null || xrCamera == null)
                return;
            Vector3 towardView = Vector3.ProjectOnPlane(xrCamera.transform.forward, Vector3.up).normalized;
            if (towardView.sqrMagnitude < 0.01f)
                towardView = transform.forward;
            panelCanvas.transform.position =
                leftController.position + towardView * 0.42f + Vector3.up * 0.14f;
            FacePanelTowardViewer(panelCanvas.transform);
        }

        private void UpdatePanelGrab()
        {
            if (rayInteractor == null)
                return;
            if (rayInteractor.GripPressed)
            {
                if (UnityEngine.Physics.Raycast(rayInteractor.PointerRay, out UnityEngine.RaycastHit hit,
                    rayInteractor.maxDistance, 1 << 5, QueryTriggerInteraction.Collide))
                {
                    VolumeSTCubeQuestPanelHandle handle =
                        hit.collider.GetComponentInParent<VolumeSTCubeQuestPanelHandle>();
                    if (handle != null)
                    {
                        grabbedPanel = handle.transform;
                        grabbedPanelDistance = Mathf.Clamp(hit.distance, 0.45f, 2.2f);
                        SetStatus("Panel released from its anchor. Move the controller; release Grip to pin.");
                    }
                }
            }

            if (grabbedPanel != null && rayInteractor.GripHeld)
            {
                grabbedPanel.position = rayInteractor.PointerRay.origin +
                    rayInteractor.PointerRay.direction * grabbedPanelDistance;
                FacePanelTowardViewer(grabbedPanel);
            }

            if (grabbedPanel != null && rayInteractor.GripReleased)
            {
                SetStatus(grabbedPanel.name + " pinned in the workspace.");
                grabbedPanel = null;
            }
        }

        private void FacePanelTowardViewer(Transform panel)
        {
            if (panel == null || xrCamera == null)
                return;
            Vector3 awayFromViewer = panel.position - xrCamera.transform.position;
            awayFromViewer.y = 0.0f;
            if (awayFromViewer.sqrMagnitude > 0.001f)
                panel.rotation = Quaternion.LookRotation(awayFromViewer.normalized, Vector3.up);
        }

        private void CreateSpatialCube()
        {
            spatialRoot = new GameObject("Slab Lab Continuous Cube");
            spatialRoot.transform.SetParent(transform, false);
            spatialRoot.transform.localPosition = new Vector3(-0.90f, 1.47f, 2.35f);

            Vector3[] corners =
            {
                new Vector3(-FieldHalfWidth,-FieldHalfHeight,-FieldHalfDepth),
                new Vector3(FieldHalfWidth,-FieldHalfHeight,-FieldHalfDepth),
                new Vector3(FieldHalfWidth,-FieldHalfHeight,FieldHalfDepth),
                new Vector3(-FieldHalfWidth,-FieldHalfHeight,FieldHalfDepth),
                new Vector3(-FieldHalfWidth,FieldHalfHeight,-FieldHalfDepth),
                new Vector3(FieldHalfWidth,FieldHalfHeight,-FieldHalfDepth),
                new Vector3(FieldHalfWidth,FieldHalfHeight,FieldHalfDepth),
                new Vector3(-FieldHalfWidth,FieldHalfHeight,FieldHalfDepth)
            };
            int[,] edges =
            {
                {0,1},{1,2},{2,3},{3,0},{4,5},{5,6},{6,7},{7,4},{0,4},{1,5},{2,6},{3,7}
            };
            for (int i = 0; i < edges.GetLength(0); i++)
                CreateWorldLine("Cube edge", spatialRoot.transform,
                    corners[edges[i, 0]], corners[edges[i, 1]],
                    new Color(Cyan.r, Cyan.g, Cyan.b, 0.72f), 0.005f);

            CreateWorldLabel("CONTINUOUS FIELD",
                new Vector3(0.0f, FieldHalfHeight + 0.085f, 0.0f),
                0.014f, TextAnchor.MiddleCenter, Cyan);
            CreateAnalysisAxes();

            slabObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slabObject.name = "Directly draggable slab";
            slabObject.layer = 5;
            slabObject.transform.SetParent(spatialRoot.transform, false);
            slabObject.transform.localScale = new Vector3(
                FieldHalfWidth * 1.72f, 0.024f, FieldHalfDepth * 1.70f);
            Material slabMaterial = new Material(Shader.Find("Sprites/Default"));
            slabMaterial.color = new Color(0.06f, 0.9f, 1.0f, 0.32f);
            slabObject.GetComponent<Renderer>().material = slabMaterial;
            VolumeSTCubeQuestClickTarget slabTarget = slabObject.AddComponent<VolumeSTCubeQuestClickTarget>();
            slabTarget.Clicked = BeginSlabInteraction;
            CreateDepthBoundaryPlane(0);
            CreateDepthBoundaryPlane(1);
            UpdateDepthBoundaryPlanes();
            SetDepthBoundaryVisibility(false);

            slabPreviewObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            slabPreviewObject.name = "Slab XY data texture";
            Destroy(slabPreviewObject.GetComponent<Collider>());
            slabPreviewObject.transform.SetParent(spatialRoot.transform, false);
            slabPreviewObject.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
            slabPreviewObject.transform.localScale =
                new Vector3(FieldHalfWidth * 1.64f, FieldHalfDepth * 1.64f, 1.0f);
            // Sprites/Default is already retained by the controller laser and supports
            // a main texture; Unlit/Texture may be stripped from an Android build.
            slabPreviewMaterial = new Material(Shader.Find("Sprites/Default"));
            slabPreviewObject.GetComponent<Renderer>().material = slabPreviewMaterial;
            CreateDepthInspectionVisuals();

            regionRoot = new GameObject("Selected XY region");
            regionRoot.transform.SetParent(spatialRoot.transform, false);
            for (int i = 0; i < regionLines.Length; i++)
                regionLines[i] = CreateWorldLine("Region edge", regionRoot.transform, Vector3.zero, Vector3.zero, Green, 0.012f);

            CreateTimeRail();
            CreateGroundEvidenceVisuals();
            groundLink = CreateWorldLine("Ground evidence link", transform,
                Vector3.zero, Vector3.zero, Purple, 0.008f);
            groundLink.useWorldSpace = true;
            groundLink.gameObject.SetActive(false);
            UpdateSlabVisual(false);
            UpdateRegionVisual();
        }

        private void CreateAnalysisAxes()
        {
            float bottom = -FieldHalfHeight + 0.115f;
            float innerDepth = FieldHalfDepth - 0.070f;
            float left = -FieldHalfWidth + 0.075f;

            CreateWorldLine("Analysis axis Y Variable", spatialRoot.transform,
                new Vector3(left, bottom, -FieldHalfDepth + 0.07f),
                new Vector3(left, bottom, innerDepth),
                new Color(VariableColor.r, VariableColor.g, VariableColor.b, 0.82f),
                0.009f);
            CreateWorldLine("Analysis axis Z Depth", spatialRoot.transform,
                new Vector3(left, -FieldHalfHeight + 0.075f, innerDepth),
                new Vector3(left, FieldHalfHeight - 0.075f, innerDepth),
                new Color(DepthAxisColor.r, DepthAxisColor.g, DepthAxisColor.b, 0.92f),
                0.010f);

            variableAxisLabel = CreateWorldLabel("Y  VARIABLE", new Vector3(
                    left + 0.025f, bottom + 0.050f, -FieldHalfDepth + 0.12f),
                0.0080f, TextAnchor.LowerLeft, VariableColor);
            depthAxisLabel = CreateWorldLabel("Z  DEPTH", new Vector3(
                    left + 0.035f, FieldHalfHeight - 0.055f, innerDepth - 0.020f),
                0.0080f, TextAnchor.UpperLeft, DepthAxisColor);

            Color[] depthColors =
            {
                new Color(0.20f, 0.82f, 1.0f, 0.95f),
                new Color(0.36f, 0.55f, 1.0f, 0.95f),
                new Color(0.63f, 0.36f, 0.96f, 0.95f)
            };
            for (int index = 0; index < 3; index++)
            {
                depthBucketAxisSegments[index] = CreateWorldLine(
                    "Depth bucket axis " + index, spatialRoot.transform,
                    Vector3.zero, Vector3.zero, depthColors[index], 0.018f);
                depthBucketAxisLabels[index] = CreateWorldLabel(
                    "DEPTH BUCKET", Vector3.zero, 0.0065f,
                    TextAnchor.MiddleLeft, depthColors[index]);
                depthBucketAxisSegments[index].gameObject.SetActive(false);
                depthBucketAxisLabels[index].gameObject.SetActive(false);
            }
            UpdateAnalysisAxisLabels();
        }

        private void UpdateAnalysisAxisLabels()
        {
            if (timeAxisLabel != null)
            {
                timeAxisLabel.text = selectedDataset == null
                    ? "X  TIME"
                    : "X  ·  TIME";
                timeAxisLabel.transform.localPosition = new Vector3(
                    0.0f,
                    boundaryEditActive &&
                    boundaryDimension == BoundaryDimension.Time ? 0.335f : 0.205f,
                    -0.045f);
            }
            if (variableAxisLabel != null)
            {
                variableAxisLabel.text = selectedDataset == null
                    ? "Y  VARIABLE"
                    : "Y  ·  " + selectedDataset.Name;
            }
            if (depthAxisLabel != null)
            {
                depthAxisLabel.text = selectedDataset == null
                    ? "Z  DEPTH"
                    : "Z  ·  DEPTH";
            }
            UpdateAxisBucketGuides();
        }

        private void UpdateAxisBucketGuides()
        {
            // CUT handles and finalized buckets are two different visual modes.
            // Never draw both at once: the shared corner becomes unreadable in VR.
            bool hasSavedBuckets =
                authoredTimeBuckets != null && authoredTimeBuckets.Length == 3 &&
                authoredDepthBuckets != null && authoredDepthBuckets.Length == 3;
            bool showBuckets = selectedDataset != null &&
                hasSavedBuckets && !boundaryEditActive;
            if (selectedDataset == null)
            {
                for (int index = 0; index < 3; index++)
                {
                    if (timeBucketAxisSegments[index] != null)
                        timeBucketAxisSegments[index].gameObject.SetActive(false);
                    if (timeBucketAxisLabels[index] != null)
                        timeBucketAxisLabels[index].gameObject.SetActive(false);
                    if (depthBucketAxisSegments[index] != null)
                        depthBucketAxisSegments[index].gameObject.SetActive(false);
                    if (depthBucketAxisLabels[index] != null)
                        depthBucketAxisLabels[index].gameObject.SetActive(false);
                }
                return;
            }
            int timeCount = selectedDataset != null
                ? Mathf.Max(1, selectedDataset.TimeCount)
                : 30;
            int depthCount = selectedDataset != null
                ? Mathf.Max(1, selectedDataset.DimZ)
                : 92;

            int[] timeFirst = { 0, timeBoundaryStart + 1, timeBoundaryEnd + 1 };
            int[] timeLast = { timeBoundaryStart, timeBoundaryEnd, timeCount - 1 };
            int depthCutA = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryLow * depthCount),
                1, Mathf.Max(1, depthCount - 2));
            int depthCutB = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryHigh * depthCount),
                depthCutA + 1, depthCount - 1);
            int[] depthFirst = { 0, depthCutA, depthCutB };
            int[] depthLast = { depthCutA - 1, depthCutB - 1, depthCount - 1 };

            if (authorBoundaryConfirmed)
            {
                for (int index = 0; index < 3; index++)
                {
                    if (authoredTimeBuckets != null &&
                        index < authoredTimeBuckets.Length)
                        TryGetIndexRange(authoredTimeBuckets[index],
                            out timeFirst[index], out timeLast[index]);
                    if (authoredDepthBuckets != null &&
                        index < authoredDepthBuckets.Length)
                        TryGetIndexRange(authoredDepthBuckets[index],
                            out depthFirst[index], out depthLast[index]);
                }
            }

            string[] timeNames = { "BEFORE", "DURING", "AFTER" };
            string[] depthNames = { "SURFACE", "MIDDLE", "DEEP" };
            float timeDenominator = Mathf.Max(1, timeCount - 1);
            float depthDenominator = Mathf.Max(1, depthCount - 1);
            float depthAxisBottom = -FieldHalfHeight + 0.075f;
            float depthAxisTop = FieldHalfHeight - 0.075f;
            float depthAxisX = -FieldHalfWidth + 0.075f;
            float depthAxisZ = FieldHalfDepth - 0.070f;

            for (int index = 0; index < 3; index++)
            {
                if (timeBucketAxisSegments[index] != null)
                {
                    timeBucketAxisSegments[index].gameObject.SetActive(showBuckets);
                    float x0 = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                        timeFirst[index] / timeDenominator);
                    float x1 = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                        timeLast[index] / timeDenominator);
                    SetLine(timeBucketAxisSegments[index],
                        new Vector3(x0, 0.025f, -0.008f),
                        new Vector3(x1, 0.025f, -0.008f));
                    if (timeBucketAxisLabels[index] != null)
                    {
                        timeBucketAxisLabels[index].gameObject.SetActive(showBuckets);
                        timeBucketAxisLabels[index].text = timeNames[index] + "  " +
                            selectedDataset.GetTimeLabel(timeFirst[index]) + "–" +
                            selectedDataset.GetTimeLabel(timeLast[index]);
                        timeBucketAxisLabels[index].transform.localPosition =
                            new Vector3((x0 + x1) * 0.5f, 0.105f, -0.012f);
                    }
                }

                if (depthBucketAxisSegments[index] != null)
                {
                    depthBucketAxisSegments[index].gameObject.SetActive(showBuckets);
                    float y0 = Mathf.Lerp(depthAxisBottom, depthAxisTop,
                        depthFirst[index] / depthDenominator);
                    float y1 = Mathf.Lerp(depthAxisBottom, depthAxisTop,
                        depthLast[index] / depthDenominator);
                    SetLine(depthBucketAxisSegments[index],
                        new Vector3(depthAxisX, y0, depthAxisZ),
                        new Vector3(depthAxisX, y1, depthAxisZ));
                    if (depthBucketAxisLabels[index] != null)
                    {
                        depthBucketAxisLabels[index].gameObject.SetActive(showBuckets);
                        depthBucketAxisLabels[index].text = depthNames[index] +
                            "  z" + depthFirst[index] + "–" + depthLast[index];
                        depthBucketAxisLabels[index].transform.localPosition =
                            new Vector3(depthAxisX + 0.045f, (y0 + y1) * 0.5f,
                                depthAxisZ - 0.018f);
                    }
                }
            }
        }

        private void CreateDepthInspectionVisuals()
        {
            depthInspectionUpperStack = CreateDepthInspectionStack(
                "Depth inspection upper remainder", 1.0f);
            depthInspectionLowerStack = CreateDepthInspectionStack(
                "Depth inspection lower remainder", -1.0f);
            depthInspectionLabel = CreateWorldLabel(
                "Z DEPTH SLICE", new Vector3(0.0f, 0.56f, -FieldHalfDepth * 0.98f),
                0.010f, TextAnchor.MiddleCenter, DepthColor);
            depthInspectionUpperStack.SetActive(false);
            depthInspectionLowerStack.SetActive(false);
            depthInspectionLabel.gameObject.SetActive(false);
        }

        private GameObject CreateDepthInspectionStack(string name, float direction)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(spatialRoot.transform, false);
            for (int layer = 0; layer < 4; layer++)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Context layer " + (layer + 1);
                quad.transform.SetParent(root.transform, false);
                Destroy(quad.GetComponent<Collider>());
                quad.transform.localRotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
                quad.transform.localPosition =
                    new Vector3(0.0f, direction * layer * 0.040f, 0.0f);
                quad.transform.localScale = new Vector3(
                    FieldHalfWidth * 1.74f, FieldHalfDepth * 1.74f, 1.0f);
                Material material = new Material(Shader.Find("Sprites/Default"));
                material.color = new Color(0.70f, 0.80f, 1.0f,
                    Mathf.Lerp(0.34f, 0.10f, layer / 3.0f));
                quad.GetComponent<Renderer>().material = material;
                depthInspectionStackRenderers.Add(quad.GetComponent<Renderer>());
            }
            return root;
        }

        private void CreateGroundEvidenceVisuals()
        {
            groundTimeRangeLine = CreateWorldLine("Ground time bucket range", timeRail,
                Vector3.zero, Vector3.zero, TimeColor, 0.052f);
            groundTimeRangeLine.gameObject.SetActive(false);
            groundTimeRangeLabel = CreateWorldLabel("TIME BUCKET", Vector3.zero, 0.007f,
                TextAnchor.MiddleCenter, TimeColor, timeRail);
            groundTimeRangeLabel.gameObject.SetActive(false);

            groundDepthBand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            groundDepthBand.name = "Ground depth bucket band";
            groundDepthBand.transform.SetParent(spatialRoot.transform, false);
            Destroy(groundDepthBand.GetComponent<Collider>());
            Material bandMaterial = new Material(Shader.Find("Sprites/Default"));
            // The range volume is only a spatial hint.  Keep it extremely faint so
            // it never turns into an opaque wall in Quest's forward renderer.
            bandMaterial.color = new Color(Purple.r, Purple.g, Purple.b, 0.022f);
            groundDepthBand.GetComponent<Renderer>().material = bandMaterial;

            for (int index = 0; index < groundDepthRangePlanes.Length; index++)
            {
                GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plane.name = index == 0
                    ? "Ground depth bucket lower"
                    : "Ground depth bucket upper";
                plane.transform.SetParent(spatialRoot.transform, false);
                plane.transform.localScale = new Vector3(
                    FieldHalfWidth * 1.84f, 0.010f, FieldHalfDepth * 1.78f);
                Destroy(plane.GetComponent<Collider>());
                Material planeMaterial = new Material(Shader.Find("Sprites/Default"));
                // Ground selection is an immutable MatPlot footprint, not an
                // editable depth boundary.  Both cuts therefore use the same
                // purple evidence colour; cyan remains reserved for authoring.
                Color boundaryColor = Purple;
                planeMaterial.color = new Color(
                    boundaryColor.r, boundaryColor.g, boundaryColor.b,
                    0.16f);
                plane.GetComponent<Renderer>().material = planeMaterial;
                groundDepthRangePlanes[index] = plane;
            }
            groundDepthRangeLabel = CreateWorldLabel("DEPTH BUCKET", Vector3.zero, 0.0065f,
                TextAnchor.MiddleLeft, Purple);
            SetGroundEvidenceVisuals(false);
        }

        private void CreateDepthBoundaryPlane(int index)
        {
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plane.name = index == 0 ? "Depth boundary lower" : "Depth boundary upper";
            plane.layer = 5;
            plane.transform.SetParent(spatialRoot.transform, false);
            plane.transform.localScale = new Vector3(
                FieldHalfWidth * 1.72f, 0.020f, FieldHalfDepth * 1.72f);
            Material material = new Material(Shader.Find("Sprites/Default"));
            material.color = index == 0
                ? new Color(DepthColor.r, DepthColor.g, DepthColor.b, 0.28f)
                : new Color(Cyan.r, Cyan.g, Cyan.b, 0.20f);
            plane.GetComponent<Renderer>().material = material;
            int boundaryIndex = index;
            plane.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked =
                () => BeginDepthBoundaryDrag(boundaryIndex);
            depthBoundaryPlanes[index] = plane;
            depthBoundaryValueLabels[index] = CreateWorldLabel(
                index == 0 ? "LOWER  z=00" : "UPPER  z=00",
                Vector3.zero, 0.010f, TextAnchor.MiddleRight,
                index == 0 ? DepthColor : Cyan);
        }

        private void BeginDepthBoundaryDrag(int index)
        {
            if (boundaryCanvas == null || !boundaryCanvas.gameObject.activeSelf ||
                boundaryDimension != BoundaryDimension.Depth)
            {
                SetStatus("Open Author Boundary / Depth before moving depth planes.");
                return;
            }
            activeDepthBoundary = Mathf.Clamp(index, 0, 1);
            depthBoundaryDragging = true;
            BeginDepthSliceInspection(
                activeDepthBoundary == 0 ? depthBoundaryLow : depthBoundaryHigh);
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                desktopDepthBoundaryStartMouseY = Input.mousePosition.y;
                desktopDepthBoundaryStartValue =
                    activeDepthBoundary == 0 ? depthBoundaryLow : depthBoundaryHigh;
            }
#endif
            SetStatus("Dragging the " + (activeDepthBoundary == 0 ? "lower" : "upper") +
                " depth boundary plane.");
        }

        private void UpdateDepthBoundaryInteraction()
        {
            if (!depthBoundaryDragging || rayInteractor == null)
                return;
            if (rayInteractor.TriggerHeld)
            {
                float next;
#if UNITY_EDITOR
                if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
                    next = Mathf.Clamp01(desktopDepthBoundaryStartValue +
                        (Input.mousePosition.y - desktopDepthBoundaryStartMouseY) /
                        Mathf.Max(360.0f, Screen.height * 0.72f));
                else
#endif
                    next = GetHandDepthNormalized();

                if (activeDepthBoundary == 0)
                    depthBoundaryLow = Mathf.Clamp(next, 0.0f, depthBoundaryHigh - 0.05f);
                else
                    depthBoundaryHigh = Mathf.Clamp(next, depthBoundaryLow + 0.05f, 1.0f);
                UpdateDepthBoundaryPlanes();
                UpdateDepthSliceInspection(next);
            }
            if (rayInteractor.TriggerReleased)
            {
                depthBoundaryDragging = false;
                EndDepthSliceInspection(false);
                SetStatus("Depth band grounded: " + DepthBoundaryLabel() + ".");
                if (boundaryCanvas != null && boundaryCanvas.gameObject.activeSelf)
                    BuildBoundaryPanel();
            }
        }

        private void BeginDepthSliceInspection(float normalized)
        {
            if (selectedDataset == null || slabPreviewObject == null)
                return;
            normalized = Mathf.Clamp01(normalized);
            if (!depthInspectionActive)
            {
                depthInspectionOriginalZ = selectedZ;
                depthInspectionOriginalNormalized = slabNormalized;
            }
            UpdateDepthSliceInspection(normalized);
            if (depthInspectionActive)
            {
                if (depthInspectionCoroutine != null)
                    StopCoroutine(depthInspectionCoroutine);
                float reopeningY = Mathf.Lerp(
                    volumeLocalMinY, volumeLocalMaxY, normalized);
                depthInspectionCoroutine = StartCoroutine(
                    AnimateDepthInspection(true, reopeningY));
                return;
            }

            depthInspectionActive = true;

            float selectedY = Mathf.Lerp(
                volumeLocalMinY, volumeLocalMaxY, normalized);
            // Keep the 3D field unobstructed. The old exploded context stacks
            // remain disabled; only the exact selected slice travels outward.
            depthInspectionUpperStack.SetActive(false);
            depthInspectionLowerStack.SetActive(false);
            depthInspectionLabel.gameObject.SetActive(true);
            slabPreviewObject.transform.localPosition =
                new Vector3(0.0f, selectedY, 0.0f);
            slabPreviewObject.transform.localRotation =
                Quaternion.Euler(90.0f, 0.0f, 0.0f);
            slabPreviewObject.transform.localScale =
                new Vector3(FieldHalfWidth * 1.64f, FieldHalfDepth * 1.64f, 1.0f);

            if (depthInspectionCoroutine != null)
                StopCoroutine(depthInspectionCoroutine);
            depthInspectionCoroutine = StartCoroutine(
                AnimateDepthInspection(true, selectedY));
        }

        private void UpdateDepthSliceInspection(float normalized)
        {
            if (selectedDataset == null)
                return;
            normalized = Mathf.Clamp01(normalized);
            int nextZ = Mathf.Clamp(
                Mathf.RoundToInt(normalized * (selectedDataset.DimZ - 1)),
                0, selectedDataset.DimZ - 1);
            slabNormalized = normalized;
            selectedZ = nextZ;
            if (depthInspectionZ != nextZ || slabTexture == null)
            {
                depthInspectionZ = nextZ;
                RefreshSlabTexture();
                for (int index = 0;
                    index < depthInspectionStackRenderers.Count; index++)
                {
                    Material material =
                        depthInspectionStackRenderers[index].material;
                    material.mainTexture = slabTexture;
                    material.mainTextureScale = Vector2.one;
                    material.mainTextureOffset = Vector2.zero;
                }
            }
            if (depthInspectionLabel != null)
            {
                depthInspectionLabel.text =
                    "Z  DEPTH SLICE  |  z=" + nextZ +
                    "\n90° INSPECTION VIEW";
                depthInspectionLabel.transform.localPosition = new Vector3(
                    FieldHalfWidth + 0.31f,
                    activeDepthBoundary == 1 ? 0.72f : -0.27f,
                    -FieldHalfDepth * 0.78f);
            }
            UpdateAnalysisAxisLabels();
        }

        private void EndDepthSliceInspection(bool immediate)
        {
            if (!depthInspectionActive)
                return;
            if (depthInspectionCoroutine != null)
                StopCoroutine(depthInspectionCoroutine);
            // Close back into the cut that produced the inspection view.
            // The original browsing depth is restored only after the visual
            // pieces have reached this exact cut plane.
            float selectedY = Mathf.Lerp(
                volumeLocalMinY, volumeLocalMaxY, slabNormalized);
            if (immediate)
            {
                FinishDepthInspectionRestore(selectedY);
                return;
            }
            depthInspectionCoroutine = StartCoroutine(
                AnimateDepthInspection(false, selectedY));
        }

        private System.Collections.IEnumerator AnimateDepthInspection(
            bool opening, float selectedY)
        {
            Vector3 previewStartPosition =
                slabPreviewObject.transform.localPosition;
            Quaternion previewStartRotation =
                slabPreviewObject.transform.localRotation;
            Vector3 previewStartScale =
                slabPreviewObject.transform.localScale;
            Vector3 previewTargetPosition = opening
                ? new Vector3(
                    FieldHalfWidth + 0.31f,
                    activeDepthBoundary == 1 ? 0.50f : -0.50f,
                    -FieldHalfDepth * 0.78f)
                : new Vector3(0.0f, selectedY + 0.013f, 0.0f);
            Quaternion previewTargetRotation = opening
                ? Quaternion.identity
                : Quaternion.Euler(90.0f, 0.0f, 0.0f);
            Vector3 previewTargetScale = opening
                ? new Vector3(
                    0.46f, 0.34f, 1.0f)
                : new Vector3(
                    FieldHalfWidth * 1.64f, FieldHalfDepth * 1.64f, 1.0f);

            float elapsed = 0.0f;
            const float duration = 0.34f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(
                    0.0f, 1.0f, Mathf.Clamp01(elapsed / duration));
                slabPreviewObject.transform.localPosition =
                    Vector3.Lerp(previewStartPosition, previewTargetPosition, t);
                slabPreviewObject.transform.localRotation =
                    Quaternion.Slerp(previewStartRotation, previewTargetRotation, t);
                slabPreviewObject.transform.localScale =
                    Vector3.Lerp(previewStartScale, previewTargetScale, t);
                yield return null;
            }

            if (!opening)
                FinishDepthInspectionRestore(selectedY);
            depthInspectionCoroutine = null;
        }

        private void FinishDepthInspectionRestore(float selectedY)
        {
            depthInspectionActive = false;
            depthInspectionCoroutine = null;
            depthInspectionUpperStack.SetActive(false);
            depthInspectionLowerStack.SetActive(false);
            depthInspectionLabel.gameObject.SetActive(false);
            slabPreviewObject.transform.localPosition =
                new Vector3(0.0f, selectedY + 0.013f, 0.0f);
            slabPreviewObject.transform.localRotation =
                Quaternion.Euler(90.0f, 0.0f, 0.0f);
            slabPreviewObject.transform.localScale =
                new Vector3(FieldHalfWidth * 1.64f, FieldHalfDepth * 1.64f, 1.0f);
            if (slabObject != null)
                slabObject.SetActive(true);
            if (regionRoot != null)
                regionRoot.SetActive(true);
            if (currentView != null)
                currentView.SetVisible(cubeVisible);
            slabNormalized = depthInspectionOriginalNormalized;
            selectedZ = depthInspectionOriginalZ;
            depthInspectionZ = -1;
            RefreshSlabTexture();
            UpdateSlabVisual(true);
        }

        private void UpdateDepthBoundaryPlanes()
        {
            int maxDepth = selectedDataset != null
                ? Mathf.Max(1, selectedDataset.DimZ - 1)
                : 90;
            for (int index = 0; index < depthBoundaryPlanes.Length; index++)
            {
                if (depthBoundaryPlanes[index] == null)
                    continue;
                float value = index == 0 ? depthBoundaryLow : depthBoundaryHigh;
                float y = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY, value);
                bool highlighted = true;
                depthBoundaryPlanes[index].transform.localPosition =
                    new Vector3(0.0f, y, 0.0f);
                depthBoundaryPlanes[index].transform.localScale =
                    new Vector3(FieldHalfWidth * 1.72f,
                        highlighted ? 0.028f : 0.012f,
                        FieldHalfDepth * 1.72f);
                Renderer planeRenderer = depthBoundaryPlanes[index].GetComponent<Renderer>();
                if (planeRenderer != null)
                {
                    Color planeColor = index == 0 ? DepthColor : Cyan;
                    planeColor.a = highlighted ? 0.38f : 0.10f;
                    planeRenderer.material.color = planeColor;
                }
                if (depthBoundaryValueLabels[index] != null)
                {
                    int z = Mathf.RoundToInt(value * maxDepth);
                    depthBoundaryValueLabels[index].text =
                        (index == 0 ? "LOWER  " : "UPPER  ") + "z=" + z;
                    depthBoundaryValueLabels[index].transform.localPosition =
                        new Vector3(FieldHalfWidth - 0.025f, y + 0.035f,
                            -FieldHalfDepth * 0.92f);
                }
            }
            UpdateAxisBucketGuides();
        }

        private void SetDepthBoundaryVisibility(bool visible)
        {
            for (int index = 0; index < depthBoundaryPlanes.Length; index++)
            {
                if (depthBoundaryPlanes[index] != null)
                    depthBoundaryPlanes[index].SetActive(visible);
                if (depthBoundaryValueLabels[index] != null)
                    depthBoundaryValueLabels[index].gameObject.SetActive(visible);
            }
        }

        private string DepthBoundaryLabel()
        {
            int maxDepth = selectedDataset != null ? Mathf.Max(1, selectedDataset.DimZ - 1) : 90;
            int lower = Mathf.RoundToInt(depthBoundaryLow * maxDepth);
            int upper = Mathf.RoundToInt(depthBoundaryHigh * maxDepth);
            return "z" + lower.ToString("00") + "-z" + upper.ToString("00");
        }

        private void CreateTimeRail()
        {
            GameObject rail = new GameObject("Day 1 to Day 30 rail");
            rail.transform.SetParent(spatialRoot.transform, false);
            rail.transform.localPosition =
                new Vector3(0.0f, -FieldHalfHeight + 0.095f, FieldHalfDepth * 0.88f);
            timeRail = rail.transform;
            CreateWorldLine("Time rail backing", rail.transform,
                new Vector3(-TimeRailHalfWidth, 0.0f, 0.0f),
                new Vector3(TimeRailHalfWidth, 0.0f, 0.0f), Card, 0.032f);
            CreateWorldLine("Time rail", rail.transform,
                new Vector3(-TimeRailHalfWidth, 0.0f, -0.002f),
                new Vector3(TimeRailHalfWidth, 0.0f, -0.002f), Amber, 0.016f);
            timeAxisLabel = CreateWorldLabel("X  ·  TIME / DAY",
                new Vector3(0.0f, 0.235f, -0.045f),
                0.0090f, TextAnchor.MiddleCenter, TimeColor, rail.transform);
            CreateWorldLabel("day 1", new Vector3(-TimeRailHalfWidth, -0.075f, 0.0f),
                0.011f, TextAnchor.MiddleLeft, Ink, rail.transform);
            CreateWorldLabel("day 30", new Vector3(TimeRailHalfWidth, -0.075f, 0.0f),
                0.011f, TextAnchor.MiddleRight, Ink, rail.transform);

            Color[] timeColors =
            {
                new Color(1.0f, 0.48f, 0.10f, 0.96f),
                new Color(1.0f, 0.72f, 0.06f, 0.98f),
                new Color(1.0f, 0.88f, 0.24f, 0.96f)
            };
            for (int index = 0; index < 3; index++)
            {
                timeBucketAxisSegments[index] = CreateWorldLine(
                    "Time bucket axis " + index, rail.transform,
                    Vector3.zero, Vector3.zero, timeColors[index], 0.025f);
                timeBucketAxisLabels[index] = CreateWorldLabel(
                    "TIME BUCKET", Vector3.zero, 0.0058f,
                    TextAnchor.MiddleCenter, timeColors[index], rail.transform);
                timeBucketAxisSegments[index].gameObject.SetActive(false);
                timeBucketAxisLabels[index].gameObject.SetActive(false);
            }
            CreateTimeBoundaryHandle(0, "START");
            CreateTimeBoundaryHandle(1, "END");
            UpdateTimeBoundaryHandles();
            SetTimeBoundaryHandleVisibility(false);
            UpdateAxisBucketGuides();
        }

        private void CreateTimeBoundaryHandle(int index, string label)
        {
            GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "Time boundary " + label;
            handle.layer = 5;
            handle.transform.SetParent(timeRail, false);
            handle.transform.localScale = new Vector3(0.035f, 0.135f, 0.035f);
            Material material = new Material(Shader.Find("Sprites/Default"));
            material.color = index == 0 ? TimeColor : Amber;
            handle.GetComponent<Renderer>().material = material;
            int boundaryIndex = index;
            handle.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked =
                () => BeginTimeBoundaryDrag(boundaryIndex);
            timeBoundaryHandles[index] = handle;
            timeBoundaryValueLabels[index] = CreateWorldLabel(
                label + "  day --", Vector3.zero, 0.0072f,
                TextAnchor.MiddleCenter, index == 0 ? TimeColor : Amber, timeRail);
        }

        private void BeginTimeBoundaryDrag(int index)
        {
            if (boundaryCanvas == null || !boundaryCanvas.gameObject.activeSelf ||
                boundaryDimension != BoundaryDimension.Time)
            {
                SetStatus("Open Author Boundary / Time before moving interval flags.");
                return;
            }
            activeTimeBoundary = Mathf.Clamp(index, 0, 1);
            timeBoundaryDragging = true;
            SetStatus("Dragging " + (activeTimeBoundary == 0 ? "start" : "end") +
                " flag on the continuous time rail.");
        }

        private void UpdateTimeBoundaryInteraction()
        {
            if (!timeBoundaryDragging || rayInteractor == null || timeRail == null)
                return;
            if (rayInteractor.TriggerHeld)
            {
                Plane railPlane = new Plane(spatialRoot.transform.forward, timeRail.position);
                if (railPlane.Raycast(rayInteractor.PointerRay, out float distance))
                {
                    Vector3 local = timeRail.InverseTransformPoint(
                        rayInteractor.PointerRay.GetPoint(distance));
                    int count = selectedDataset != null ? selectedDataset.TimeCount : 30;
                    int index = Mathf.RoundToInt(Mathf.InverseLerp(
                        -TimeRailHalfWidth, TimeRailHalfWidth, local.x) *
                        Mathf.Max(1, count - 1));
                    if (activeTimeBoundary == 0)
                        timeBoundaryStart = Mathf.Clamp(index, 0, timeBoundaryEnd - 1);
                    else
                        timeBoundaryEnd = Mathf.Clamp(index, timeBoundaryStart + 1, count - 1);
                    UpdateTimeBoundaryHandles();
                    PreviewBoundaryTime(activeTimeBoundary == 0
                        ? timeBoundaryStart
                        : timeBoundaryEnd);
                }
            }
            if (rayInteractor.TriggerReleased)
            {
                timeBoundaryDragging = false;
                FrameVolume();
                StartCoroutine(RefitVolumeAfterFrameChange());
                SetStatus("Time interval grounded: day " + (timeBoundaryStart + 1) +
                    " to day " + (timeBoundaryEnd + 1) + ".");
                if (boundaryCanvas != null && boundaryCanvas.gameObject.activeSelf)
                    BuildBoundaryPanel();
            }
        }

        private void PreviewBoundaryTime(int timeIndex)
        {
            if (selectedDataset == null)
                return;
            int nextTime = Mathf.Clamp(timeIndex, 0, selectedDataset.TimeCount - 1);
            if (selectedTime == nextTime)
                return;
            selectedTime = nextTime;
            ApplyTimeFilter();
            RefreshSlabTexture();
            RebuildTimeMarkers();
            UpdateSlabVisual(false);
            SetStatus("Boundary preview: " +
                selectedDataset.GetTimeLabel(selectedTime) +
                ". The Continuous Field now shows this day.");
        }

        private void UpdateTimeBoundaryHandles()
        {
            int count = selectedDataset != null ? selectedDataset.TimeCount : 30;
            for (int index = 0; index < timeBoundaryHandles.Length; index++)
            {
                if (timeBoundaryHandles[index] == null)
                    continue;
                int value = index == 0 ? timeBoundaryStart : timeBoundaryEnd;
                bool highlighted = true;
                float x = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                    value / (float)Mathf.Max(1, count - 1));
                timeBoundaryHandles[index].transform.localPosition = new Vector3(x, 0.085f, 0.0f);
                timeBoundaryHandles[index].transform.localScale =
                    new Vector3(highlighted ? 0.050f : 0.026f,
                        highlighted ? 0.170f : 0.105f,
                        highlighted ? 0.050f : 0.026f);
                Renderer handleRenderer = timeBoundaryHandles[index].GetComponent<Renderer>();
                if (handleRenderer != null)
                {
                    Color handleColor = index == 0 ? TimeColor : Amber;
                    handleColor.a = highlighted ? 1.0f : 0.28f;
                    handleRenderer.material.color = handleColor;
                }
                if (timeBoundaryValueLabels[index] != null)
                {
                    timeBoundaryValueLabels[index].text =
                        (index == 0 ? "CUT A" : "CUT B") + "  day " + (value + 1);
                    timeBoundaryValueLabels[index].transform.localPosition =
                        new Vector3(x, 0.225f, 0.0f);
                }
            }
            UpdateAxisBucketGuides();
        }

        private void SetTimeBoundaryHandleVisibility(bool visible)
        {
            for (int index = 0; index < timeBoundaryHandles.Length; index++)
            {
                if (timeBoundaryHandles[index] != null)
                    timeBoundaryHandles[index].SetActive(visible);
                if (timeBoundaryValueLabels[index] != null)
                    timeBoundaryValueLabels[index].gameObject.SetActive(visible);
            }
        }

        private void RebuildTimeMarkers()
        {
            for (int i = 0; i < timeMarkers.Count; i++)
                Destroy(timeMarkers[i]);
            timeMarkers.Clear();
            if (selectedDataset == null)
                return;

            Transform rail = spatialRoot.transform.Find("Day 1 to Day 30 rail");
            int groundTimeFirst = 0;
            int groundTimeLast = -1;
            int ignoredDepthFirst;
            int ignoredDepthLast;
            bool hasGroundRange = false;
            if (groundDocked)
                hasGroundRange = TryGetGroundBucketRanges(
                    out groundTimeFirst, out groundTimeLast,
                    out ignoredDepthFirst, out ignoredDepthLast);
            for (int i = 0; i < selectedDataset.TimeCount; i++)
            {
                int timeIndex = i;
                bool inGroundRange = hasGroundRange &&
                    i >= groundTimeFirst && i <= groundTimeLast;
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "Time " + (i + 1);
                marker.layer = 5;
                marker.transform.SetParent(rail, false);
                float x = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                    i / (float)Mathf.Max(1, selectedDataset.TimeCount - 1));
                marker.transform.localPosition = new Vector3(x, 0.0f, 0.0f);
                marker.transform.localScale = Vector3.one *
                    (i == selectedTime ? 0.074f : inGroundRange ? 0.046f : 0.026f);
                Material material = new Material(Shader.Find("Sprites/Default"));
                material.color = i == selectedTime
                    ? Amber
                    : inGroundRange
                        ? TimeColor
                        : new Color(0.20f, 0.37f, 0.44f, 0.78f);
                marker.GetComponent<Renderer>().material = material;
                VolumeSTCubeQuestClickTarget target = marker.AddComponent<VolumeSTCubeQuestClickTarget>();
                target.Clicked = () => SetTime(timeIndex);
                timeMarkers.Add(marker);
            }
        }

        private Canvas CreateFloatingCanvas(string name, Vector3 position, Vector2 size, float scale, Color accent)
        {
            GameObject panelObject = new GameObject(name, typeof(RectTransform));
            panelObject.layer = 5;
            panelObject.transform.SetParent(transform, false);
            panelObject.transform.localPosition = position;
            panelObject.transform.localRotation = Quaternion.identity;
            panelObject.transform.localScale = Vector3.one * scale;

            Canvas canvas = panelObject.AddComponent<Canvas>();
            canvas.renderMode = UnityEngine.RenderMode.WorldSpace;
            canvas.worldCamera = xrCamera;
            canvas.sortingOrder = 120;
            CanvasScaler scaler = panelObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 5.0f;
            scaler.referencePixelsPerUnit = 100.0f;
            panelObject.AddComponent<GraphicRaycaster>();

            RectTransform rect = panelObject.GetComponent<RectTransform>();
            rect.sizeDelta = size;
            Image background = panelObject.AddComponent<Image>();
            background.color = Panel;
            background.sprite = RoundedUiSprite();
            background.type = Image.Type.Sliced;
            Shadow panelShadow = panelObject.AddComponent<Shadow>();
            panelShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.68f);
            panelShadow.effectDistance = new Vector2(12.0f, -14.0f);
            Outline outline = panelObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.62f);
            outline.effectDistance = new Vector2(2, -2);

            BoxCollider panelCollider = panelObject.AddComponent<BoxCollider>();
            panelCollider.isTrigger = true;
            panelCollider.center = new Vector3(0.0f, 0.0f, 14.0f);
            panelCollider.size = new Vector3(size.x, size.y, 8.0f);
            panelObject.AddComponent<VolumeSTCubeQuestPanelHandle>().accent = accent;

            GameObject chromeObject = new GameObject("Persistent panel chrome", typeof(RectTransform));
            chromeObject.transform.SetParent(rect, false);
            RectTransform chrome = chromeObject.GetComponent<RectTransform>();
            chrome.anchorMin = Vector2.zero;
            chrome.anchorMax = Vector2.one;
            chrome.sizeDelta = Vector2.zero;
            chrome.anchoredPosition = Vector2.zero;

            GameObject headerWash = new GameObject("Header wash", typeof(RectTransform));
            headerWash.transform.SetParent(chrome, false);
            RectTransform headerRect = headerWash.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0, 1);
            headerRect.anchorMax = new Vector2(1, 1);
            headerRect.pivot = new Vector2(0.5f, 1);
            headerRect.anchoredPosition = new Vector2(0, -5);
            headerRect.sizeDelta = new Vector2(-12, 66);
            Image headerWashImage = headerWash.AddComponent<Image>();
            headerWashImage.sprite = RoundedUiSprite();
            headerWashImage.type = Image.Type.Sliced;
            headerWashImage.color =
                new Color(accent.r * 0.12f, accent.g * 0.12f, accent.b * 0.12f, 0.72f);
            headerWashImage.raycastTarget = false;

            GameObject topRule = new GameObject("Accent rule", typeof(RectTransform));
            topRule.transform.SetParent(chrome, false);
            RectTransform ruleRect = topRule.GetComponent<RectTransform>();
            ruleRect.anchorMin = new Vector2(0, 1);
            ruleRect.anchorMax = new Vector2(1, 1);
            ruleRect.pivot = new Vector2(0.5f, 1);
            ruleRect.anchoredPosition = Vector2.zero;
            ruleRect.sizeDelta = new Vector2(0, 5);
            Image topRuleImage = topRule.AddComponent<Image>();
            topRuleImage.color = accent;
            topRuleImage.raycastTarget = false;

            GameObject sideRule = new GameObject("Accent edge", typeof(RectTransform));
            sideRule.transform.SetParent(chrome, false);
            RectTransform sideRect = sideRule.GetComponent<RectTransform>();
            sideRect.anchorMin = new Vector2(0, 0);
            sideRect.anchorMax = new Vector2(0, 1);
            sideRect.pivot = new Vector2(0, 0.5f);
            sideRect.anchoredPosition = new Vector2(2, 0);
            sideRect.sizeDelta = new Vector2(3, -10);
            Image sideRuleImage = sideRule.AddComponent<Image>();
            sideRuleImage.color = new Color(accent.r, accent.g, accent.b, 0.34f);
            sideRuleImage.raycastTarget = false;
            CreateText(chrome, "GRIP TO MOVE  /  RELEASE TO PIN", 11, FontStyle.Bold,
                new Vector2(-18, -size.y * 0.5f + 15), new Vector2(size.x - 36, 20),
                TextAnchor.MiddleRight, new Color(accent.r, accent.g, accent.b, 0.72f));
            return canvas;
        }

        private static Sprite RoundedUiSprite()
        {
            if (roundedUiSprite != null)
                return roundedUiSprite;

            const int textureSize = 64;
            const float radius = 15.0f;
            Texture2D texture = new Texture2D(textureSize, textureSize,
                TextureFormat.RGBA32, false);
            texture.name = "S4D Rounded UI";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[textureSize * textureSize];
            Vector2 center = new Vector2(textureSize * 0.5f, textureSize * 0.5f);
            Vector2 half = new Vector2(textureSize * 0.5f - radius,
                textureSize * 0.5f - radius);
            for (int y = 0; y < textureSize; y++)
            {
                for (int x = 0; x < textureSize; x++)
                {
                    Vector2 point = new Vector2(x + 0.5f, y + 0.5f) - center;
                    Vector2 corner = new Vector2(
                        Mathf.Max(Mathf.Abs(point.x) - half.x, 0.0f),
                        Mathf.Max(Mathf.Abs(point.y) - half.y, 0.0f));
                    float distance = corner.magnitude - radius;
                    byte alpha = (byte)Mathf.RoundToInt(
                        Mathf.Clamp01(0.5f - distance) * 255.0f);
                    pixels[y * textureSize + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            texture.hideFlags = HideFlags.HideAndDontSave;
            roundedUiSprite = Sprite.Create(texture,
                new Rect(0, 0, textureSize, textureSize),
                new Vector2(0.5f, 0.5f), 100.0f, 0, SpriteMeshType.FullRect,
                new Vector4(18, 18, 18, 18));
            roundedUiSprite.name = "S4D Rounded UI Sprite";
            roundedUiSprite.hideFlags = HideFlags.HideAndDontSave;
            return roundedUiSprite;
        }

        private static Image CreateDecorativeSurface(RectTransform parent, string name,
            Vector2 position, Vector2 size, Color color)
        {
            GameObject surfaceObject = new GameObject(name, typeof(RectTransform));
            surfaceObject.transform.SetParent(parent, false);
            RectTransform surface = surfaceObject.GetComponent<RectTransform>();
            surface.sizeDelta = size;
            surface.anchoredPosition = position;
            Image image = surfaceObject.AddComponent<Image>();
            image.sprite = RoundedUiSprite();
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void CreateMainMenu()
        {
            mainMenuCanvas = CreateFloatingCanvas(
                "S4D Main Menu",
                PrimaryToolDockPosition,
                new Vector2(560, 700),
                0.00072f,
                Cyan);
            mainMenuContent = mainMenuCanvas.GetComponent<RectTransform>();
            BuildMainMenu();
        }

        private void BuildMainMenu()
        {
            if (mainMenuContent == null)
                return;
            ClearChildren(mainMenuContent);
            CreateText(mainMenuContent, "S4D CANVAS", 18, FontStyle.Bold,
                new Vector2(0, 300), new Vector2(480, 28), TextAnchor.MiddleLeft, Muted);
            CreateText(mainMenuContent, "MAIN MENU", 34, FontStyle.Bold,
                new Vector2(0, 258), new Vector2(480, 48), TextAnchor.MiddleLeft, Ink);
            CreateText(mainMenuContent, "Continuous evidence and analysis workspace",
                16, FontStyle.Normal, new Vector2(0, 222), new Vector2(480, 28),
                TextAnchor.MiddleLeft, Muted);

            mainMenuDataLabel = CreateText(mainMenuContent,
                cubeVisible ? "DATA CONTAINER  /  VISIBLE" : "DATA CONTAINER  /  HIDDEN",
                15, FontStyle.Bold, new Vector2(0, 166), new Vector2(460, 26),
                TextAnchor.MiddleLeft, cubeVisible ? Green : Muted);

            CreateMenuButton(mainMenuContent,
                cubeVisible ? "Hide continuous data" : "Show continuous data",
                "Toggle the S4D Cube Container",
                new Vector2(0, 105), Cyan, ToggleDataVisibility);
            CreateMenuButton(mainMenuContent,
                "Author Boundary",
                "Time / Depth / Horizontal buckets",
                new Vector2(0, 8), Amber, ToggleBoundaryPanel);
            CreateMenuButton(mainMenuContent,
                smallMultiples ? "Display: small multiples" : "Display: animated volume",
                "Switch the continuous-field presentation",
                new Vector2(0, -89), Green, ToggleDataPresentation);
            CreateMenuButton(mainMenuContent,
                "Slab Frame",
                "Configure a new analysis",
                new Vector2(0, -186), Purple, ToggleSlabFrame);
            CreateMenuButton(mainMenuContent,
                "SlabTrail",
                "History, snapshots and workspace navigation",
                new Vector2(0, -283), Cyan, ToggleTrailPanel);
        }

        private void CreateMenuButton(RectTransform parent, string title, string subtitle,
            Vector2 position, Color accent, Action action)
        {
            GameObject cardObject = new GameObject(title, typeof(RectTransform));
            cardObject.layer = 5;
            cardObject.transform.SetParent(parent, false);
            RectTransform card = cardObject.GetComponent<RectTransform>();
            card.sizeDelta = new Vector2(480, 82);
            card.anchoredPosition = position;
            Image image = cardObject.AddComponent<Image>();
            image.sprite = RoundedUiSprite();
            image.type = Image.Type.Sliced;
            image.color = Card;
            Shadow cardShadow = cardObject.AddComponent<Shadow>();
            cardShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.44f);
            cardShadow.effectDistance = new Vector2(4, -5);
            Outline outline = cardObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.36f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject stripeObject = new GameObject("Dimension stripe", typeof(RectTransform));
            stripeObject.transform.SetParent(card, false);
            RectTransform stripe = stripeObject.GetComponent<RectTransform>();
            stripe.anchorMin = new Vector2(0, 0);
            stripe.anchorMax = new Vector2(0, 1);
            stripe.pivot = new Vector2(0, 0.5f);
            stripe.anchoredPosition = Vector2.zero;
            stripe.sizeDelta = new Vector2(7, 0);
            stripeObject.AddComponent<Image>().color = accent;

            CreateText(card, title, 20, FontStyle.Bold, new Vector2(16, 14),
                new Vector2(420, 30), TextAnchor.MiddleLeft, Ink);
            CreateText(card, subtitle, 14, FontStyle.Normal, new Vector2(16, -17),
                new Vector2(420, 24), TextAnchor.MiddleLeft, Muted);
            BoxCollider collider = cardObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(480, 82, 12);
            cardObject.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked = action;
        }

        private void CreateBoundaryPanel()
        {
            boundaryCanvas = CreateFloatingCanvas(
                "Author Boundary Panel",
                BoundaryToolDockPosition,
                new Vector2(900, 760),
                0.00060f,
                Amber);
            boundaryContent = boundaryCanvas.GetComponent<RectTransform>();
            boundaryCanvas.gameObject.SetActive(false);
        }

        private void ToggleBoundaryPanel()
        {
            if (boundaryCanvas == null)
                return;
            bool next = !boundaryCanvas.gameObject.activeSelf;
            if (next)
            {
                initialBoundarySetupActive = false;
                BeginBoundaryEditSession(boundaryDimension);
            }
            else
            {
                CancelBoundaryEdit();
            }
        }

        private void BeginBoundaryEditSession(BoundaryDimension dimension)
        {
            // A panel may have been grabbed in an earlier step. Every authored
            // boundary session starts from the tested, fully visible dock.
            if (boundaryCanvas != null)
                boundaryCanvas.transform.localPosition = BoundaryToolDockPosition;
            boundaryReturnStage = stage;
            boundaryDimension = dimension;
            savedTimeBoundaryStart = timeBoundaryStart;
            savedTimeBoundaryEnd = timeBoundaryEnd;
            savedSelectedTime = selectedTime;
            savedDepthBoundaryLow = depthBoundaryLow;
            savedDepthBoundaryHigh = depthBoundaryHigh;
            boundaryEditActive = true;
            FrameVolume();
            UpdateTimeBoundaryHandles();
            UpdateDepthBoundaryPlanes();
            ShowPrimaryTool(boundaryCanvas);
            if (!cubeVisible)
                ToggleDataVisibility();
            BuildBoundaryPanel();
        }

        private void CancelBoundaryEdit()
        {
            bool cancelledInitialSetup = initialBoundarySetupActive;
            EndDepthSliceInspection(true);
            if (boundaryEditActive)
            {
                timeBoundaryStart = savedTimeBoundaryStart;
                timeBoundaryEnd = savedTimeBoundaryEnd;
                depthBoundaryLow = savedDepthBoundaryLow;
                depthBoundaryHigh = savedDepthBoundaryHigh;
                UpdateTimeBoundaryHandles();
                UpdateDepthBoundaryPlanes();
                PreviewBoundaryTime(savedSelectedTime);
                FrameVolume();
            }
            boundaryEditActive = false;
            initialBoundarySetupActive = false;
            timeBoundaryDragging = false;
            depthBoundaryDragging = false;
            if (boundaryCanvas != null)
                boundaryCanvas.gameObject.SetActive(false);
            SetTimeBoundaryHandleVisibility(false);
            SetDepthBoundaryVisibility(false);
            if (panelCanvas != null)
                ShowPrimaryTool(panelCanvas);
            stage = cancelledInitialSetup && !authorBoundaryConfirmed
                ? Stage.Field
                : boundaryReturnStage;
            BuildStage();
            SetStatus(cancelledInitialSetup
                ? "Author Boundary cancelled. Choose a variable to start again."
                : "Boundary edit cancelled. Previous bucket ranges restored.");
        }

        private void BuildBoundaryPanel()
        {
            if (boundaryContent == null)
                return;
            ClearChildren(boundaryContent);
            SetTimeBoundaryHandleVisibility(boundaryDimension == BoundaryDimension.Time);
            SetDepthBoundaryVisibility(boundaryDimension == BoundaryDimension.Depth);
            UpdateTimeBoundaryHandles();
            UpdateDepthBoundaryPlanes();
            CreateText(boundaryContent, "AUTHOR BOUNDARY", 31, FontStyle.Bold,
                new Vector2(0, 330), new Vector2(820, 44), TextAnchor.MiddleLeft, Ink);
            CreateText(boundaryContent,
                initialBoundarySetupActive
                    ? "Define the shared Time and Depth bucket ladder before opening Slab Frame."
                    : "Edit the Field directly. Nothing is saved until Confirm & Save.",
                15, FontStyle.Normal, new Vector2(0, 292), new Vector2(820, 28),
                TextAnchor.MiddleLeft, Muted);

            string[] tabs = initialBoundarySetupActive
                ? new[]
                {
                    initialTimeBoundaryComplete ? "1  TIME SAVED" : "1  TIME",
                    initialDepthBoundaryComplete ? "2  DEPTH SAVED" : "2  DEPTH"
                }
                : new[] { "TIME", "DEPTH", "HORIZONTAL", "VARIABLE" };
            Color[] colors = { TimeColor, DepthColor, HorizontalColor, VariableColor };
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                float tabX = tabs.Length == 2 ? -210 + i * 420 : -315 + i * 210;
                float tabWidth = tabs.Length == 2 ? 390 : 192;
                CreateButton(boundaryContent, tabs[i], new Vector2(tabX, 235),
                    new Vector2(tabWidth, 48), (int)boundaryDimension == i ? colors[i] : Card,
                    () => SelectBoundaryDimension(index));
            }

            string instruction;
            string current;
            Color active = colors[(int)boundaryDimension];
            switch (boundaryDimension)
            {
                case BoundaryDimension.Time:
                    instruction = "PLACE TWO CUTS — drag CUT A and CUT B on the orange day rail.";
                    current = "The two cuts produce BEFORE / DURING / AFTER.\nCUT A  day " +
                        (timeBoundaryStart + 1) +
                        "      CUT B  day " + (timeBoundaryEnd + 1) +
                        "    |    the Field previews the moved day.";
                    break;
                case BoundaryDimension.Depth:
                    instruction = "PLACE TWO CUTS — drag LOWER and UPPER through the data volume.";
                    current = "The two cuts produce SURFACE / MIDDLE / DEEP.\nLOWER / UPPER  " +
                        DepthBoundaryLabel() + "    |    z is shown beside each plane.";
                    break;
                case BoundaryDimension.Horizontal:
                    instruction = "Draw a green circle: trigger sets the centre, drag sets the radius.";
                    current = "Region 1    centre + radius    |    outside = basin minus region";
                    break;
                default:
                    instruction = "Create a named variable group. Variables remain independent measurements.";
                    current = DatasetNamesSummary();
                    break;
            }

            CreatePanelCard(boundaryContent, new Vector2(0, 105), new Vector2(820, 190), active);
            CreateText(boundaryContent, instruction, 19, FontStyle.Bold,
                new Vector2(0, 146), new Vector2(750, 52), TextAnchor.MiddleLeft, Ink);
            CreateText(boundaryContent, current, 15, FontStyle.Normal,
                new Vector2(0, 83), new Vector2(750, 58), TextAnchor.MiddleLeft, active);

            if (boundaryDimension == BoundaryDimension.Horizontal)
            {
                CreateButton(boundaryContent, drawingRegion ? "Cancel circle" : "Draw circle on Cube",
                    new Vector2(-205, -38), new Vector2(380, 62),
                    drawingRegion ? Danger : HorizontalColor, ToggleRegionDrawing);
                CreateButton(boundaryContent, "Reset region", new Vector2(225, -38),
                    new Vector2(360, 62), Card, CenterRegion);
            }
            else
            {
                string lower = boundaryDimension == BoundaryDimension.Time
                    ? "MOVE CUT A  -"
                    : "MOVE LOWER  -";
                string upper = boundaryDimension == BoundaryDimension.Time
                    ? "MOVE CUT B  +"
                    : "MOVE UPPER  +";
                CreateButton(boundaryContent, lower, new Vector2(-205, -38),
                    new Vector2(380, 62), Card, () => NudgeActiveBoundary(-1));
                CreateButton(boundaryContent, upper, new Vector2(225, -38),
                    new Vector2(360, 62), Card, () => NudgeActiveBoundary(1));
            }

            CreatePanelCard(boundaryContent, new Vector2(0, -135), new Vector2(820, 92), Muted);
            CreateText(boundaryContent,
                "DESKTOP  Hold the left mouse button on a boundary and drag.\n" +
                "QUEST  Point, hold trigger, then move the controller.",
                14, FontStyle.Normal, new Vector2(0, -135),
                new Vector2(750, 60), TextAnchor.MiddleLeft, Muted);

            CreateButton(boundaryContent,
                initialBoundarySetupActive ? "BACK TO DATA" : "CANCEL",
                new Vector2(-220, -285),
                new Vector2(330, 64), Card, CancelBoundaryEdit);
            string confirmLabel = initialBoundarySetupActive
                ? boundaryDimension == BoundaryDimension.Time
                    ? "SAVE TIME  >  DEPTH"
                    : "SAVE BUCKETS  >  OPEN SLAB"
                : "CONFIRM & SAVE";
            CreateButton(boundaryContent, confirmLabel, new Vector2(205, -285),
                new Vector2(430, 64), active, ApplyBoundaryChange);
        }

        private void CreateTrailPanel()
        {
            trailCanvas = CreateFloatingCanvas(
                "S4D SlabTrail",
                PrimaryToolDockPosition,
                new Vector2(920, 650),
                0.00068f,
                Purple);
            trailContent = trailCanvas.GetComponent<RectTransform>();
            trailCanvas.gameObject.SetActive(false);
        }

        private void CreateFacetGridPanel()
        {
            facetGridCanvas = CreateFloatingCanvas(
                "S4D Anchored Facet Grid",
                new Vector3(0.28f, 1.76f, 1.20f),
                new Vector2(1460, 820),
                0.00060f,
                Cyan);
            facetGridContent = facetGridCanvas.GetComponent<RectTransform>();
            facetGridCanvas.sortingOrder = 105;
            facetGridCanvas.gameObject.SetActive(false);
        }

        private void CreateSlabPreviewPanel()
        {
            slabPreviewCanvas = CreateFloatingCanvas(
                "FacetSlab Configuration Preview",
                // Upper-left lane, inside the default Quest/desktop forward view.
                // Its right edge stops before the intent composer begins.
                SlabPreviewDockPosition,
                new Vector2(900, 610),
                0.00066f,
                Green);
            slabPreviewContent = slabPreviewCanvas.GetComponent<RectTransform>();
            slabPreviewCanvas.sortingOrder = 118;
            slabPreviewCanvas.gameObject.SetActive(false);
        }

        private void CreateIntentPanel()
        {
            intentCanvas = CreateFloatingCanvas(
                "MatPlotAgent Intent Composer",
                // Separate upper-right lane. Keep the entire prompt and action row
                // inside the initial forward view instead of requiring a head turn.
                IntentToolDockPosition,
                new Vector2(650, 520),
                0.00060f,
                Purple);
            intentContent = intentCanvas.GetComponent<RectTransform>();
            intentCanvas.sortingOrder = 122;
            intentCanvas.gameObject.SetActive(false);
        }

        private void BuildIntentPanel()
        {
            if (intentContent == null)
                return;
            ClearChildren(intentContent);

            CreateText(intentContent, "MATPLOTAGENT  /  INTENT",
                13, FontStyle.Bold, new Vector2(0, 220), new Vector2(585, 22),
                TextAnchor.MiddleLeft, Purple);
            CreateText(intentContent, "WHAT SHOULD THE 3 x 3 GRID SHOW?",
                24, FontStyle.Bold, new Vector2(0, 184), new Vector2(585, 34),
                TextAnchor.MiddleLeft, Ink);
            CreateText(intentContent,
                "Describe the question in your own words. The service resolves one analytic task; confirm it before MatPlotAgent renders nine cells.",
                13, FontStyle.Normal, new Vector2(0, 143), new Vector2(585, 45),
                TextAnchor.MiddleLeft, Muted);

            CreateText(intentContent, "1  DESCRIBE", 11, FontStyle.Bold,
                new Vector2(-235, 108), new Vector2(120, 22),
                TextAnchor.MiddleLeft, Purple);

            intentPromptText = CreateTextBox(intentContent, prompt,
                new Vector2(-58, 54), new Vector2(450, 82), 15);
            if (voiceReviewPending)
            {
                CreateButton(intentContent, "CONFIRM", new Vector2(242, 72),
                    new Vector2(112, 34), Green, ConfirmVoiceInput);
                CreateButton(intentContent, "RE-RECORD", new Vector2(242, 34),
                    new Vector2(112, 34), Purple, OpenKeyboard);
            }
            else
            {
                CreateButton(intentContent,
                    voiceInputActive ? "LISTENING..." : "VOICE / TEXT",
                    new Vector2(242, 54), new Vector2(112, 48),
                    voiceInputActive ? Amber : Card, OpenKeyboard);
            }
            CreateText(intentContent,
                intentResolving ? "2  RESOLVING" :
                intentConfigured ? "2  RESOLVED TASK" : "2  RESOLVE TASK",
                12, FontStyle.Bold, new Vector2(-205, -18),
                new Vector2(210, 22), TextAnchor.MiddleLeft,
                intentConfigured ? Green : intentResolving ? Amber : Muted);
            CreateText(intentContent,
                intentMode + "\n9 cells  •  identical encoding  •  shared color scale",
                1, FontStyle.Bold, new Vector2(72, -142), new Vector2(1, 1),
                TextAnchor.MiddleLeft, intentConfigured ? Green : Amber);
            CreateText(intentContent,
                "9 CELLS  /  IDENTICAL ENCODING  /  SHARED COLOR SCALE",
                10, FontStyle.Bold, new Vector2(45, -132),
                new Vector2(485, 20), TextAnchor.MiddleLeft,
                intentConfigured ? Green : Amber);

            CreateText(intentContent,
                intentResolving
                    ? "Reading the question and validating one analytic task..."
                    : intentConfigured
                        ? intentMode + "  /  " +
                            Mathf.RoundToInt(intentConfidence * 100.0f) +
                            "% confidence\n" + intentFocus
                        : string.IsNullOrWhiteSpace(intentResolutionError)
                            ? "No task resolved yet."
                            : intentResolutionError,
                13, FontStyle.Bold, new Vector2(45, -82),
                new Vector2(485, 76), TextAnchor.UpperLeft,
                intentConfigured ? Green :
                    intentResolving ? Amber :
                    string.IsNullOrWhiteSpace(intentResolutionError) ? Ink : Danger);

            CreateButton(intentContent,
                intentResolving ? "RESOLVING..." : "RESOLVE & APPLY",
                new Vector2(-150, -182),
                new Vector2(260, 52), intentResolving ? Card : Purple,
                ApplyIntentToFrame);
            CreateButton(intentContent,
                intentConfigured ? "FULL MATRIX" : "FULL MATRIX / USE DEFAULT",
                new Vector2(165, -182),
                new Vector2(280, 52), intentConfigured ? Amber : Cyan, BeginGridPlacement);
            CreateButton(intentContent, "CLOSE", new Vector2(250, 214),
                new Vector2(100, 34), Card, () => intentCanvas.gameObject.SetActive(false));
        }

        private void ApplyIntentToFrame()
        {
            if (intentResolving)
                return;
            if (voiceReviewPending)
                ConfirmVoiceInput();
            fullMatrixPendingIntent = false;
            ResolveCurrentIntent();
        }

        private void ConfirmVoiceInput()
        {
            voiceInputActive = false;
            voiceReviewPending = false;
            intentConfigured = false;
            intentResolutionError = string.Empty;
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            SetStatus("Recognized intent text confirmed. Select Resolve & Apply.");
            if (intentCanvas != null && intentCanvas.gameObject.activeSelf)
                BuildIntentPanel();
            RefreshIntentSurfaces();
        }

        private void ResolveCurrentIntent()
        {
            intentConfigured = false;
            intentResolving = true;
            intentResolutionError = string.Empty;
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            BuildIntentPanel();
            SetStatus("Resolving the natural-language analysis intent...");
            VolumeSTCubeS4DAnalysisClient client =
                new VolumeSTCubeS4DAnalysisClient(s4dUrl, 30);
            StartCoroutine(client.ResolveIntent(
                new S4DIntentResolutionRequest
                {
                    text = prompt,
                    variableId = selectedDataset != null
                        ? selectedDataset.VariableId
                        : string.Empty,
                    variableDisplayName = selectedDataset != null
                        ? selectedDataset.Name
                        : string.Empty,
                    unit = selectedDataset != null
                        ? selectedDataset.Unit
                        : string.Empty
                },
                OnIntentResolved));
        }

        private void OnIntentResolved(S4DIntentResolution resolution, string error)
        {
            intentResolving = false;
            if (resolution == null)
            {
                fullMatrixPendingIntent = false;
                intentConfigured = false;
                intentResolutionError = string.IsNullOrWhiteSpace(error)
                    ? "The intent could not be resolved."
                    : error;
                BuildIntentPanel();
                SetStatus(intentResolutionError);
                return;
            }
            intentConfigured = true;
            intentMode = string.IsNullOrWhiteSpace(resolution.displayLabel)
                ? resolution.analyticTask.Replace("_", " ").ToUpperInvariant()
                : resolution.displayLabel;
            intentTask = string.IsNullOrWhiteSpace(resolution.analyticTask)
                ? "characterize_distribution"
                : resolution.analyticTask;
            intentFocus = resolution.focus;
            intentConfidence = resolution.confidence;
            intentUsedFallback = resolution.usedFallback;
            intentResolutionError = string.Empty;
            // Keep the user's raw text intact. The normalized instruction is
            // resolved metadata, not a replacement for the authored prompt.
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            if (slabPreviewCanvas != null)
                slabPreviewCanvas.gameObject.SetActive(true);
            BuildIntentPanel();
            RefreshIntentSurfaces();
            SetStatus(intentMode +
                " resolved and applied to all nine Frame cells. Confirm Full Matrix.");
            if (fullMatrixPendingIntent)
            {
                fullMatrixPendingIntent = false;
                ContinueGridPlacement();
            }
        }

        private void RefreshIntentSurfaces()
        {
            if (slabPreviewCanvas != null && slabPreviewCanvas.gameObject.activeSelf)
                BuildSlabPreviewPanel();
            if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
        }

        private void BuildSlabPreviewPanel()
        {
            if (slabPreviewContent == null)
                return;
            ClearChildren(slabPreviewContent);

            CreateText(slabPreviewContent, "FACETSLAB  /  LIVE CONFIGURATION PREVIEW",
                14, FontStyle.Bold, new Vector2(0, 266), new Vector2(820, 24),
                TextAnchor.MiddleLeft, Muted);
            CreateText(slabPreviewContent, "SLAB FRAME  -  3 x 3 DATA PREVIEW",
                27, FontStyle.Bold, new Vector2(0, 232), new Vector2(820, 38),
                TextAnchor.MiddleLeft, Ink);
            CreateText(slabPreviewContent,
                matrixPreviewAtlas != null
                    ? "Interval-mean XY fields for every selected " +
                        (activeGridTransposed ? "Depth x Time" : "Time x Depth") +
                        " bucket. Missing values excluded; all cells share one scale."
                    : jobRunning
                        ? "Showing representative XY slices now. The S4D service is replacing them with nine interval-mean previews."
                        : "Representative XY slices are shown locally. Regenerate to request nine interval-mean previews.",
                14, FontStyle.Normal, new Vector2(0, 199), new Vector2(820, 25),
                TextAnchor.MiddleLeft, matrixPreviewAtlas != null ? Green : Amber);

            string[] timeLabels = { "before", "during", "after" };
            string[] depthLabels = { "surface", "middle", "deep" };
            string[] columnLabels = activeGridTransposed ? depthLabels : timeLabels;
            string[] rowLabels = activeGridTransposed ? timeLabels : depthLabels;
            Color columnColor = activeGridTransposed ? DepthColor : TimeColor;
            Color rowColor = activeGridTransposed ? TimeColor : DepthColor;
            const float cellWidth = 190.0f;
            const float cellHeight = 96.0f;
            Vector2 gridCenter = new Vector2(58, 30);

            for (int column = 0; column < 3; column++)
            {
                CreateText(slabPreviewContent, columnLabels[column], 15, FontStyle.Bold,
                    gridCenter + new Vector2((column - 1) * cellWidth, 166),
                    new Vector2(cellWidth - 10, 24), TextAnchor.MiddleCenter, columnColor);
            }

            for (int row = 0; row < 3; row++)
            {
                CreateText(slabPreviewContent, rowLabels[row], 14, FontStyle.Bold,
                    gridCenter + new Vector2(-cellWidth * 2.0f, (1 - row) * cellHeight),
                    new Vector2(150, 28), TextAnchor.MiddleRight, rowColor);
                for (int column = 0; column < 3; column++)
                {
                    int timeIndex = activeGridTransposed ? row : column;
                    int depthIndex = activeGridTransposed ? column : row;
                    GameObject cellObject = new GameObject(
                        depthLabels[depthIndex] + " x " + timeLabels[timeIndex] +
                            " data preview",
                        typeof(RectTransform));
                    cellObject.layer = 5;
                    cellObject.transform.SetParent(slabPreviewContent, false);
                    RectTransform cell = cellObject.GetComponent<RectTransform>();
                    cell.sizeDelta = new Vector2(cellWidth - 14, cellHeight - 14);
                    cell.anchoredPosition = gridCenter + new Vector2(
                        (column - 1) * cellWidth, (1 - row) * cellHeight);
                    Image cellBackground = cellObject.AddComponent<Image>();
                    cellBackground.sprite = RoundedUiSprite();
                    cellBackground.type = Image.Type.Sliced;
                    cellBackground.color = new Color(0.015f, 0.033f, 0.050f, 1.0f);
                    Shadow cellShadow = cellObject.AddComponent<Shadow>();
                    cellShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.48f);
                    cellShadow.effectDistance = new Vector2(3, -4);
                    Outline outline = cellObject.AddComponent<Outline>();
                    outline.effectColor = new Color(Green.r, Green.g, Green.b, 0.48f);
                    outline.effectDistance = new Vector2(1.5f, -1.5f);

                    if (matrixPreviewAtlas != null)
                    {
                        RawImage preview = CreateRawImage(
                            cell, matrixPreviewAtlas, new Vector2(0, -5),
                            new Vector2(cellWidth - 22, cellHeight - 28));
                        preview.uvRect = new Rect(
                            timeIndex / 3.0f,
                            (2 - depthIndex) / 3.0f,
                            1.0f / 3.0f,
                            1.0f / 3.0f);
                    }
                    else if (matrixTextures != null)
                    {
                        int fallbackIndex = depthIndex * 3 + timeIndex;
                        Texture2D fallback = fallbackIndex >= 0 &&
                            fallbackIndex < matrixTextures.Length
                                ? matrixTextures[fallbackIndex]
                                : null;
                        if (fallback != null)
                        {
                            CreateRawImage(cell, fallback, new Vector2(0, -5),
                                new Vector2(cellWidth - 22, cellHeight - 28));
                        }
                        else
                        {
                            CreateText(cell, jobRunning
                                    ? "COMPUTING\nLOCAL PREVIEW"
                                    : "PREVIEW\nUNAVAILABLE",
                                10, FontStyle.Bold, new Vector2(0, -5),
                                new Vector2(cellWidth - 22, cellHeight - 28),
                                TextAnchor.MiddleCenter, Muted);
                        }
                    }
                    else
                    {
                        CreateText(cell, jobRunning
                                ? "COMPUTING\nINTERVAL MEAN"
                                : "AGGREGATE PREVIEW\nUNAVAILABLE",
                            10, FontStyle.Bold, new Vector2(0, -5),
                            new Vector2(cellWidth - 22, cellHeight - 28),
                            TextAnchor.MiddleCenter, Muted);
                    }

                    CreateText(cell,
                        depthLabels[depthIndex] + "  x  " + timeLabels[timeIndex],
                        10, FontStyle.Bold, new Vector2(0, cellHeight * 0.5f - 12),
                        new Vector2(cellWidth - 20, 18), TextAnchor.MiddleLeft,
                        intentConfigured ? Purple : Color.Lerp(TimeColor, DepthColor, 0.5f));
                }
            }

            CreateText(slabPreviewContent,
                activeGridTransposed
                    ? "DEPTH COLUMNS  x  TIME ROWS"
                    : "TIME COLUMNS  x  DEPTH ROWS",
                13, FontStyle.Bold, new Vector2(-240, -222), new Vector2(360, 25),
                TextAnchor.MiddleLeft, Color.Lerp(TimeColor, DepthColor, 0.5f));
            CreateText(slabPreviewContent,
                "HORIZONTAL MAPPED  /  VARIABLE FIXED: " +
                (selectedDataset != null ? selectedDataset.Name : "-"),
                12, FontStyle.Normal, new Vector2(-190, -248), new Vector2(460, 24),
                TextAnchor.MiddleLeft, Muted);
            CreateText(slabPreviewContent,
                intentConfigured ? "GRID TASK  /  " + intentMode : "GRID TASK  /  WAITING FOR INTENT",
                11, FontStyle.Bold, new Vector2(-190, -272), new Vector2(460, 22),
                TextAnchor.MiddleLeft, intentConfigured ? Purple : Amber);
            CreateButton(slabPreviewContent, "REGENERATE FRAME",
                new Vector2(305, -242), new Vector2(235, 48), Green, PreviewSlab);
            CreateButton(slabPreviewContent, "CLOSE",
                new Vector2(355, 240), new Vector2(105, 36), Card,
                () => slabPreviewCanvas.gameObject.SetActive(false));
        }

        private void BuildLegacySlabPreviewPanel()
        {
            if (slabPreviewContent == null)
                return;
            ClearChildren(slabPreviewContent);

            CreateText(slabPreviewContent, "FACETSLAB  /  CONFIGURATION PREVIEW",
                14, FontStyle.Bold, new Vector2(0, 240), new Vector2(750, 24),
                TextAnchor.MiddleLeft, Muted);
            CreateText(slabPreviewContent, "SLAB FRAME  —  FRAME",
                28, FontStyle.Bold, new Vector2(0, 207), new Vector2(750, 38),
                TextAnchor.MiddleLeft, Ink);
            CreateText(slabPreviewContent,
                "Wire skeleton only  •  selected buckets become tick-blocks  •  no charts",
                14, FontStyle.Normal, new Vector2(0, 174), new Vector2(750, 25),
                TextAnchor.MiddleLeft, Green);

            string[] timeLabels = { "before", "during", "after" };
            string[] depthLabels = { "surface", "middle", "deep" };
            const float cellWidth = 165.0f;
            const float cellHeight = 86.0f;
            Vector2 gridCenter = new Vector2(55, 18);

            for (int column = 0; column < 3; column++)
            {
                CreateText(slabPreviewContent, timeLabels[column], 15, FontStyle.Bold,
                    gridCenter + new Vector2((column - 1) * cellWidth, 145),
                    new Vector2(cellWidth - 10, 24), TextAnchor.MiddleCenter, TimeColor);
            }

            for (int row = 0; row < 3; row++)
            {
                CreateText(slabPreviewContent, depthLabels[row], 14, FontStyle.Bold,
                    gridCenter + new Vector2(-cellWidth * 2.0f, (1 - row) * cellHeight),
                    new Vector2(135, 28), TextAnchor.MiddleRight, DepthColor);
                for (int column = 0; column < 3; column++)
                {
                    GameObject cellObject = new GameObject(
                        depthLabels[row] + " x " + timeLabels[column] + " skeleton cell",
                        typeof(RectTransform));
                    cellObject.layer = 5;
                    cellObject.transform.SetParent(slabPreviewContent, false);
                    RectTransform cell = cellObject.GetComponent<RectTransform>();
                    cell.sizeDelta = new Vector2(cellWidth - 10, cellHeight - 10);
                    cell.anchoredPosition = gridCenter + new Vector2(
                        (column - 1) * cellWidth, (1 - row) * cellHeight);
                    Image skeletonBackground = cellObject.AddComponent<Image>();
                    skeletonBackground.sprite = RoundedUiSprite();
                    skeletonBackground.type = Image.Type.Sliced;
                    skeletonBackground.color = new Color(0.018f, 0.045f, 0.062f, 0.96f);
                    Outline outline = cellObject.AddComponent<Outline>();
                    outline.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.42f);
                    outline.effectDistance = new Vector2(1.5f, -1.5f);
                    CreateText(cell,
                        intentConfigured
                            ? intentMode.Replace("CHARACTERIZE ", string.Empty) + "\nSPEC READY"
                            : depthLabels[row] + " × " + timeLabels[column] + "\nPENDING INTENT",
                        10, FontStyle.Bold, Vector2.zero,
                        new Vector2(cellWidth - 22, 42), TextAnchor.MiddleCenter,
                        intentConfigured ? Purple : new Color(Muted.r, Muted.g, Muted.b, 0.82f));
                }
            }

            CreateText(slabPreviewContent,
                "TIME  FACETED  ×  DEPTH  FACETED", 13, FontStyle.Bold,
                new Vector2(-205, -194), new Vector2(340, 25),
                TextAnchor.MiddleLeft, Color.Lerp(TimeColor, DepthColor, 0.5f));
            CreateText(slabPreviewContent,
                "HORIZONTAL  MAPPED   •   VARIABLE  FIXED: " +
                (selectedDataset != null ? selectedDataset.Name : "—"),
                12, FontStyle.Normal, new Vector2(-160, -220), new Vector2(430, 24),
                TextAnchor.MiddleLeft, Muted);
            CreateText(slabPreviewContent,
                intentConfigured ? "GRID TASK  /  " + intentMode : "GRID TASK  /  WAITING FOR INTENT",
                11, FontStyle.Bold, new Vector2(-160, -244), new Vector2(430, 22),
                TextAnchor.MiddleLeft, intentConfigured ? Purple : Amber);
            CreateButton(slabPreviewContent, "REGENERATE FRAME",
                new Vector2(265, -205), new Vector2(225, 46), Green, PreviewSlab);
            CreateButton(slabPreviewContent, "CLOSE",
                new Vector2(315, 215), new Vector2(105, 36), Card,
                () => slabPreviewCanvas.gameObject.SetActive(false));
        }

        private void BuildFacetGridPanel()
        {
            if (facetGridContent == null)
                return;
            ClearChildren(facetGridContent);
            CreateText(facetGridContent, "FACET GRID  /  IMMUTABLE SNAPSHOT", 16, FontStyle.Bold,
                new Vector2(0, 366), new Vector2(1370, 26), TextAnchor.MiddleLeft, Muted);
            CreateText(facetGridContent, gridStale ? "TIME x DEPTH  —  STALE" : "TIME x DEPTH", 33,
                FontStyle.Bold, new Vector2(0, 326), new Vector2(1370, 46),
                TextAnchor.MiddleLeft, gridStale ? Amber : Ink);

            if (placementConfirmed && s4dGridImage != null)
            {
                CreateButton(facetGridContent, facetGridLayered ? "2D GRID" : "3D LAYERS",
                    new Vector2(338, 330), new Vector2(180, 42),
                    facetGridLayered ? Purple : Card, ToggleFacetGridViewMode);
                if (facetGridLayered)
                {
                    CreateButton(facetGridContent, "PEEL +",
                        new Vector2(500, 330), new Vector2(125, 42), Amber,
                        PeelFacetGridLayer);
                    CreateButton(facetGridContent, "RESET",
                        new Vector2(625, 330), new Vector2(110, 42), Card,
                        ResetFacetGridPeel);
                }
            }

            CreatePanelCard(facetGridContent, new Vector2(0, 266), new Vector2(1370, 72), Cyan);
            CreateText(facetGridContent,
                selectedDataset == null
                    ? "Variable  —     Facets  Time x Depth     Mapped  Horizontal"
                    : "Variable  " + selectedDataset.Name + "     Facets  Time x Depth     Mapped  Horizontal",
                16, FontStyle.Bold, new Vector2(0, 279), new Vector2(1300, 24),
                TextAnchor.MiddleLeft, Ink);
            CreateText(facetGridContent,
                "Time mean / equal-frame     Depth mean / voxel     Missing excluded     Shared scale across Grid",
                14, FontStyle.Normal, new Vector2(0, 249), new Vector2(1300, 22),
                TextAnchor.MiddleLeft, Muted);

            if (!placementConfirmed)
            {
                CreateFacetPreviewCells(facetGridContent, new Vector2(-230, 5),
                    new Vector2(900, 500), false);
                BuildFacetSelectionCard(true);
            }
            else if (s4dGridImage == null)
            {
                CreateMaterializedFacetCells(facetGridContent, null,
                    new Vector2(-230, 5), new Vector2(900, 500));
                CreatePanelCard(facetGridContent, new Vector2(500, 10), new Vector2(330, 390), Amber);
                CreateText(facetGridContent,
                    jobRunning ? Mathf.RoundToInt(progress * 100.0f) + "%" : "FAILED",
                    48, FontStyle.Bold,
                    new Vector2(500, 78), new Vector2(270, 70), TextAnchor.MiddleCenter, Amber);
                CreateText(facetGridContent,
                    jobRunning ? MaterializationStageLabel() : "NO MATPLOT GRID COMMITTED",
                    18, FontStyle.Bold,
                    new Vector2(500, 25), new Vector2(270, 58), TextAnchor.MiddleCenter, Ink);
                CreateText(facetGridContent,
                    !jobRunning && !string.IsNullOrWhiteSpace(s4dGridFailure)
                        ? s4dGridFailure
                        : s4dGridImage != null
                        ? "Old snapshot remains valid until the replacement succeeds."
                        : "SOURCE PREVIEW ONLY\nThe MatPlot Grid appears after validation succeeds.",
                    14, FontStyle.Normal, new Vector2(500, -58), new Vector2(270, 72),
                    TextAnchor.MiddleCenter, Muted);
            }
            else
            {
                CreateMaterializedFacetCells(facetGridContent, s4dGridImage,
                    new Vector2(-235, 10), new Vector2(900, 500));
                BuildSharedColorScale(facetGridContent);
                BuildFacetSelectionCard(false);
                if (jobRunning)
                    CreateText(facetGridContent,
                        Mathf.RoundToInt(progress * 100.0f) +
                        "%  /  UPDATING STALE CELLS",
                        13, FontStyle.Bold, new Vector2(-235, -274),
                        new Vector2(880, 24), TextAnchor.MiddleCenter, Amber);
            }

            if (!placementConfirmed)
            {
                CreateButton(facetGridContent, "Back to Slab", new Vector2(-205, -350),
                    new Vector2(330, 56), Card, ReturnToSlabFromPlacement);
                CreateButton(facetGridContent, "Confirm Placement", new Vector2(205, -350),
                    new Vector2(380, 56), Cyan, ConfirmGridPlacement);
            }
            else if (jobRunning)
            {
                CreateButton(facetGridContent, "Cancel Generation", new Vector2(-170, -350),
                    new Vector2(340, 56), Amber, CancelS4DGridJob);
                CreateButton(facetGridContent, "Keep Working", new Vector2(205, -350),
                    new Vector2(300, 56), Card, ToggleFacetGrid);
            }
            else if (s4dGridImage == null)
            {
                CreateButton(facetGridContent, "Retry MatPlotAgent", new Vector2(-170, -350),
                    new Vector2(360, 56), Purple, RematerializeS4DGrid);
                CreateButton(facetGridContent, "Close Grid", new Vector2(235, -350),
                    new Vector2(260, 56), Card, ToggleFacetGrid);
            }
            else
            {
                CreateButton(facetGridContent, "Edit Draft", new Vector2(-455, -350),
                    new Vector2(250, 56), Purple, OpenDraftFromGrid);
                CreateButton(facetGridContent, "Re-materialize", new Vector2(-145, -350),
                    new Vector2(310, 56), gridStale ? Amber : Card, RematerializeS4DGrid);
                CreateButton(facetGridContent, "Ground Selected", new Vector2(195, -350),
                    new Vector2(300, 56), gridCellSelected ? Cyan : Card, OpenGroundFromGrid);
                CreateButton(facetGridContent, "Close Grid", new Vector2(495, -350),
                    new Vector2(220, 56), Card, ToggleFacetGrid);
            }
        }

        private void ToggleFacetGridViewMode()
        {
            int selectedTimeIndex = DisplayTimeBucketIndex(
                selectedGridColumn, selectedGridRow);
            int selectedDepthIndex = DisplayDepthBucketIndex(
                selectedGridColumn, selectedGridRow);
            if (!facetGridLayered)
            {
                facetGridPreviousTransposed = activeGridTransposed;
                facetGridPreviousColumns = activeGridColumns;
                facetGridPreviousRows = activeGridRows;
                facetGridLayered = true;
                activeGridTransposed = false;
                activeGridColumns = Mathf.Max(1,
                    activeTimeBuckets != null ? activeTimeBuckets.Length : 3);
                activeGridRows = Mathf.Max(1,
                    activeDepthBuckets != null ? activeDepthBuckets.Length : 3);
                selectedGridColumn = Mathf.Clamp(selectedTimeIndex, 0,
                    activeGridColumns - 1);
                selectedGridRow = Mathf.Clamp(selectedDepthIndex, 0,
                    activeGridRows - 1);
            }
            else
            {
                facetGridLayered = false;
                activeGridTransposed = facetGridPreviousTransposed;
                activeGridColumns = facetGridPreviousColumns;
                activeGridRows = facetGridPreviousRows;
                selectedGridColumn = activeGridTransposed
                    ? Mathf.Clamp(selectedDepthIndex, 0, activeGridColumns - 1)
                    : Mathf.Clamp(selectedTimeIndex, 0, activeGridColumns - 1);
                selectedGridRow = activeGridTransposed
                    ? Mathf.Clamp(selectedTimeIndex, 0, activeGridRows - 1)
                    : Mathf.Clamp(selectedDepthIndex, 0, activeGridRows - 1);
            }
            facetGridPeeledLayers = 0;
            SetStatus(facetGridLayered
                ? "Facet Grid switched to 3D depth layers. Use PEEL to reveal deeper evidence."
                : "Facet Grid returned to the flat 2D comparison layout.");
            BuildFacetGridPanel();
        }

        private void PeelFacetGridLayer()
        {
            int rowCount = Mathf.Clamp(activeGridRows, 1, MaxFacetAxisBuckets);
            facetGridPeeledLayers = (facetGridPeeledLayers + 1) % rowCount;
            SetStatus(facetGridPeeledLayers == 0
                ? "Layer peel reset; all depth layers are visible."
                : facetGridPeeledLayers + " front depth layer(s) peeled away.");
            BuildFacetGridPanel();
        }

        private void ResetFacetGridPeel()
        {
            facetGridPeeledLayers = 0;
            SetStatus("Layer peel reset; surface, middle, and deep are visible.");
            BuildFacetGridPanel();
        }

        private void BuildFacetSelectionCard(bool placementPreview)
        {
            Color accent = gridCellSelected
                ? (selectedCellPinned ? Amber : Purple)
                : Cyan;
            CreatePanelCard(facetGridContent, new Vector2(515, 5),
                new Vector2(340, 500), accent);
            BuildFacetAxisGizmo();

            if (!gridCellSelected)
            {
                CreateText(facetGridContent,
                    placementPreview ? "READY TO ANCHOR" : "SELECT A CELL",
                    21, FontStyle.Bold, new Vector2(515, 198),
                    new Vector2(280, 32), TextAnchor.MiddleLeft, Cyan);
                CreateText(facetGridContent,
                    (activeGridColumns * activeGridRows) + " INDEPENDENT PANELS",
                    12, FontStyle.Bold,
                    new Vector2(515, 166), new Vector2(280, 22),
                    TextAnchor.MiddleLeft, Muted);
                CreateText(facetGridContent,
                    IntentDisplayLabel() +
                    "\n\nShared color scale\nIdentical encoding\nTime x Depth ordering\nReal XY slice preview",
                    15, FontStyle.Bold, new Vector2(515, 45), new Vector2(280, 210),
                    TextAnchor.UpperLeft, Ink);
                CreateText(facetGridContent,
                    placementPreview
                        ? "Select a cell to inspect it.\nGrip moves the Grid; trigger anchors it."
                        : "Select a cell to inspect, pin, or ground it back to the continuous field.",
                    13, FontStyle.Normal, new Vector2(515, -174),
                    new Vector2(280, 52), TextAnchor.UpperLeft, Muted);
                BuildGridSnapshotActions();
                return;
            }

            int index = SourceCellIndex(selectedGridColumn, selectedGridRow);
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            string time = selectedDataset != null && matrixTimes.Length > timeIndex
                ? selectedDataset.GetTimeLabel(matrixTimes[timeIndex])
                : "-";
            string variable = selectedDataset != null ? selectedDataset.Name : "-";
            CreateText(facetGridContent, "CELL DIGEST", 21, FontStyle.Bold,
                new Vector2(515, 204), new Vector2(280, 32),
                TextAnchor.MiddleLeft, accent);
            CreateText(facetGridContent,
                CellLabel(selectedGridColumn, selectedGridRow),
                15, FontStyle.Bold, new Vector2(515, 168),
                new Vector2(280, 26), TextAnchor.MiddleLeft, Ink);
            CreateText(facetGridContent,
                variable + "  /  " + time + "  /  z " +
                    matrixDepths[Mathf.Clamp(depthIndex, 0, matrixDepths.Length - 1)],
                12, FontStyle.Bold, new Vector2(515, 139),
                new Vector2(280, 24), TextAnchor.MiddleLeft, Muted);
            CreateText(facetGridContent, "DATA RANGE", 11, FontStyle.Bold,
                new Vector2(515, 101), new Vector2(280, 20),
                TextAnchor.MiddleLeft, Cyan);
            CreateText(facetGridContent,
                "min  " + matrixMinimums[index].ToString("0.##") +
                "\nmean  " + matrixMeans[index].ToString("0.##") +
                "\nmax  " + matrixMaximums[index].ToString("0.##"),
                16, FontStyle.Bold, new Vector2(515, 48),
                new Vector2(280, 74), TextAnchor.UpperLeft, Ink);
            CreateText(facetGridContent, "GRID TASK  /  " + IntentDisplayLabel(),
                11, FontStyle.Bold, new Vector2(515, -13),
                new Vector2(280, 22), TextAnchor.MiddleLeft, Purple);
            CreateText(facetGridContent,
                selectedCellPinned
                    ? "PINNED  /  selection remains attached to this snapshot"
                    : "Selected cell is synchronized with the STC volume.",
                12, FontStyle.Normal, new Vector2(515, -52),
                new Vector2(280, 48), TextAnchor.UpperLeft,
                selectedCellPinned ? Amber : Green);
            CreateButton(facetGridContent,
                selectedCellPinned ? "UNPIN" : "PIN CELL",
                new Vector2(445, -170), new Vector2(135, 44),
                selectedCellPinned ? Amber : Card, ToggleSelectedCellPin);
            CreateButton(facetGridContent, "DISMISS",
                new Vector2(595, -170), new Vector2(135, 44),
                Card, DismissSelectedCell);
            BuildGridSnapshotActions();
        }

        private void BuildFacetAxisGizmo()
        {
            CreateText(facetGridContent, "AXIS GIZMO", 9, FontStyle.Bold,
                new Vector2(608, 218), new Vector2(90, 16),
                TextAnchor.MiddleRight, Muted);
            CreateUiRule(facetGridContent, new Vector2(630, 198),
                new Vector2(42, 4), TimeColor, 0.0f);
            CreateUiRule(facetGridContent, new Vector2(609, 177),
                new Vector2(42, 4), VariableColor, 90.0f);
            CreateUiRule(facetGridContent, new Vector2(614, 185),
                new Vector2(34, 4), DepthAxisColor, 42.0f);
            CreateText(facetGridContent, "X", 9, FontStyle.Bold,
                new Vector2(655, 198), new Vector2(14, 14),
                TextAnchor.MiddleCenter, TimeColor);
            CreateText(facetGridContent, "Y", 9, FontStyle.Bold,
                new Vector2(609, 153), new Vector2(14, 14),
                TextAnchor.MiddleCenter, VariableColor);
            CreateText(facetGridContent, "Z", 9, FontStyle.Bold,
                new Vector2(638, 165), new Vector2(14, 14),
                TextAnchor.MiddleCenter, DepthAxisColor);
        }

        private static void CreateUiRule(RectTransform parent, Vector2 position,
            Vector2 size, Color color, float angle)
        {
            GameObject ruleObject = new GameObject("Axis rule",
                typeof(RectTransform), typeof(Image));
            ruleObject.layer = 5;
            ruleObject.transform.SetParent(parent, false);
            RectTransform rule = ruleObject.GetComponent<RectTransform>();
            rule.sizeDelta = size;
            rule.anchoredPosition = position;
            rule.localRotation = Quaternion.Euler(0.0f, 0.0f, angle);
            ruleObject.GetComponent<Image>().color = color;
        }

        private void BuildGridSnapshotActions()
        {
            bool pinned = currentAnalysisNode != null &&
                currentAnalysisNode.pinned;
            bool confirmingDelete = currentAnalysisNode != null &&
                pendingDeleteNodeId == currentAnalysisNode.nodeId;
            CreateButton(facetGridContent, pinned ? "UNPIN GRID" : "PIN GRID",
                new Vector2(420, -221), new Vector2(94, 34),
                pinned ? Amber : Card, ToggleCurrentGridPin);
            CreateButton(facetGridContent, "DISMISS",
                new Vector2(520, -221), new Vector2(94, 34),
                Card, DismissCurrentGrid);
            CreateButton(facetGridContent,
                confirmingDelete ? "CONFIRM" : "DELETE",
                new Vector2(620, -221), new Vector2(94, 34),
                confirmingDelete ? Danger : Card, DeleteCurrentGridLeaf);
        }

        private void ToggleCurrentGridPin()
        {
            if (currentAnalysisNode == null)
                return;
            currentAnalysisNode.pinned = !currentAnalysisNode.pinned;
            SetStatus(currentAnalysisNode.pinned
                ? currentAnalysisNode.nodeId +
                    " pinned in the workspace and SlabTrail."
                : currentAnalysisNode.nodeId + " grid pin released.");
            BuildFacetGridPanel();
            if (trailCanvas != null && trailCanvas.gameObject.activeSelf)
                BuildTrailPanel();
        }

        private void DismissCurrentGrid()
        {
            if (currentAnalysisNode != null)
                currentAnalysisNode.dismissed = true;
            if (facetGridCanvas != null)
                facetGridCanvas.gameObject.SetActive(false);
            ShowPrimaryTool(trailCanvas);
            BuildTrailPanel();
            SetStatus("Grid dismissed from the workspace. Select its SlabTrail " +
                "node to restore the immutable snapshot.");
        }

        private void DeleteCurrentGridLeaf()
        {
            if (currentAnalysisNode == null)
                return;
            AnalysisNodeState target = currentAnalysisNode;
            DeleteAnalysisLeaf(target);
            if (currentAnalysisNode == target &&
                facetGridCanvas != null &&
                facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
        }

        private void SelectFacetPreviewCell(int column, int row)
        {
            selectedGridColumn = Mathf.Clamp(column, 0, Mathf.Max(0, activeGridColumns - 1));
            selectedGridRow = Mathf.Clamp(row, 0, Mathf.Max(0, activeGridRows - 1));
            gridCellSelected = true;
            int selectedIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            selectedCellPinned = facetCellPinned[Mathf.Clamp(
                selectedIndex, 0, facetCellPinned.Length - 1)];
            BuildMatrixBucketSelections();
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            selectedTime = matrixTimes[Mathf.Clamp(timeIndex, 0, matrixTimes.Length - 1)];
            selectedZ = matrixDepths[Mathf.Clamp(depthIndex, 0, matrixDepths.Length - 1)];
            slabNormalized = selectedDataset != null && selectedDataset.DimZ > 1
                ? selectedZ / (float)(selectedDataset.DimZ - 1)
                : 0.5f;
            ApplyTimeFilter();
            UpdateSlabVisual(false);
            int textureIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            if (matrixTextures != null && textureIndex < matrixTextures.Length &&
                matrixTextures[textureIndex] != null)
            {
                slabTexture = matrixTextures[textureIndex];
                if (slabPreviewMaterial != null)
                    slabPreviewMaterial.mainTexture = slabTexture;
            }
            RebuildTimeMarkers();
            SetStatus("Selected " + CellLabel(selectedGridColumn, selectedGridRow) +
                ". The continuous field now shows its representative time and depth.");
            if (stage == Stage.Matrix && panelCanvas != null &&
                panelCanvas.gameObject.activeSelf)
                BuildStage();
            BuildFacetGridPanel();
        }

        private void ToggleSelectedCellPin()
        {
            if (!gridCellSelected)
                return;
            selectedCellPinned = !selectedCellPinned;
            int index = SourceCellIndex(selectedGridColumn, selectedGridRow);
            facetCellPinned[Mathf.Clamp(index, 0, facetCellPinned.Length - 1)] =
                selectedCellPinned;
            if (currentAnalysisNode != null)
            {
                EnsureNodeGroundStatus(currentAnalysisNode);
                currentAnalysisNode.pinnedCells[Mathf.Clamp(index, 0,
                    currentAnalysisNode.pinnedCells.Length - 1)] =
                    selectedCellPinned;
            }
            SetStatus(selectedCellPinned
                ? CellLabel(selectedGridColumn, selectedGridRow) + " pinned to this Grid snapshot."
                : "Cell pin released; the selection remains active.");
            if (stage == Stage.Matrix && panelCanvas != null &&
                panelCanvas.gameObject.activeSelf)
                BuildStage();
            BuildFacetGridPanel();
        }

        private void DismissSelectedCell()
        {
            gridCellSelected = false;
            selectedCellPinned = false;
            SetStatus("Cell Digest dismissed. The Full Matrix remains anchored.");
            if (stage == Stage.Matrix && panelCanvas != null &&
                panelCanvas.gameObject.activeSelf)
                BuildStage();
            BuildFacetGridPanel();
        }

        private void ReturnToSlabFromPlacement()
        {
            facetGridCanvas.gameObject.SetActive(false);
            ShowPrimaryTool(panelCanvas);
            Navigate(Stage.Slab);
        }

        private void OpenDraftFromGrid()
        {
            facetGridCanvas.gameObject.SetActive(false);
            ShowPrimaryTool(panelCanvas);
            BeginDraft(DraftOperation.Pivot);
        }

        private void OpenGroundFromGrid()
        {
            if (!gridCellSelected)
            {
                SetStatus("Select one Time x Depth cell before opening Ground.");
                BuildFacetGridPanel();
                return;
            }
            SelectS4DGridCell(selectedGridColumn, selectedGridRow);
        }

        private void ReturnToFacetGrid()
        {
            SetGroundDock(false);
            if (panelCanvas != null)
                panelCanvas.gameObject.SetActive(false);
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            stage = Stage.Matrix;
            SetStatus("Returned to the anchored Facet Grid. Ground evidence remains linked to its snapshot.");
        }

        private void SetGroundDock(bool active)
        {
            if (panelCanvas == null)
                return;
            if (active && !groundDocked)
            {
                panelPreGroundPosition = panelCanvas.transform.localPosition;
                panelPreGroundRotation = panelCanvas.transform.localRotation;
                panelPreGroundScale = panelCanvas.transform.localScale;
                groundDocked = true;
                // Ground is the next workflow stage, so it temporarily replaces the
                // immutable grid instead of competing with it for space and pointer
                // hits. Return to Grid restores the snapshot at its anchored dock.
                panelCanvas.transform.localPosition = PrimaryToolDockPosition;
                panelCanvas.transform.localScale = Vector3.one * 0.00062f;
                FacePanelTowardViewer(panelCanvas.transform);
            }
            else if (!active && groundDocked)
            {
                StopGroundPlayback();
                groundDocked = false;
                panelCanvas.transform.localPosition = panelPreGroundPosition;
                panelCanvas.transform.localRotation = panelPreGroundRotation;
                panelCanvas.transform.localScale = panelPreGroundScale;
            }

            SetGroundEvidenceVisuals(active);
            if (groundLink != null)
            {
                groundLink.gameObject.SetActive(active);
                if (active)
                    UpdateGroundEvidenceLink();
            }
        }

        private void UpdateGroundEvidenceLink()
        {
            if (!groundDocked || groundLink == null || !groundLink.gameObject.activeSelf)
                return;
            Vector3 source = groundDepthBand != null
                ? groundDepthBand.transform.position
                : slabObject != null
                    ? slabObject.transform.position
                    : spatialRoot.transform.position;
            Vector3 target = selectedFacetCellAnchor != null
                ? selectedFacetCellAnchor.TransformPoint(Vector3.zero)
                : facetGridCanvas != null
                    ? facetGridCanvas.transform.position
                    : panelCanvas.transform.position;
            groundLink.SetPosition(0, source);
            groundLink.SetPosition(1, target);
        }

        private void SetGroundEvidenceVisuals(bool visible)
        {
            if (!visible)
            {
                SetGroundAggregateVisible(false);
                if (currentView != null)
                {
                    currentView.SetVisible(cubeVisible);
                    currentView.ApplyOpacity(FieldOpacity);
                }
            }
            int timeFirst = 0;
            int timeLast = 0;
            int depthFirst = 0;
            int depthLast = 0;
            bool show = false;
            if (visible && selectedDataset != null && gridCellSelected)
                show = TryGetGroundBucketRanges(
                    out timeFirst, out timeLast, out depthFirst, out depthLast);
            if (groundTimeRangeLine != null)
                groundTimeRangeLine.gameObject.SetActive(show);
            if (groundTimeRangeLabel != null)
                groundTimeRangeLabel.gameObject.SetActive(show);
            if (groundDepthBand != null)
                groundDepthBand.SetActive(show);
            for (int index = 0; index < groundDepthRangePlanes.Length; index++)
                if (groundDepthRangePlanes[index] != null)
                    groundDepthRangePlanes[index].SetActive(show);
            if (groundDepthRangeLabel != null)
                groundDepthRangeLabel.gameObject.SetActive(show);
            bool boundaryEditorVisible = boundaryCanvas != null &&
                boundaryCanvas.gameObject.activeSelf;
            if (show && gridStale)
            {
                UpdateTimeBoundaryHandles();
                UpdateDepthBoundaryPlanes();
                SetTimeBoundaryHandleVisibility(true);
                SetDepthBoundaryVisibility(true);
            }
            else if (!boundaryEditorVisible)
            {
                SetTimeBoundaryHandleVisibility(false);
                SetDepthBoundaryVisibility(false);
            }
            if (!show)
                return;

            float timeDenominator = Mathf.Max(1, selectedDataset.TimeCount - 1);
            float timeX0 = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                timeFirst / timeDenominator);
            float timeX1 = Mathf.Lerp(-TimeRailHalfWidth, TimeRailHalfWidth,
                timeLast / timeDenominator);
            SetLine(groundTimeRangeLine,
                new Vector3(timeX0, 0.018f, -0.006f),
                new Vector3(timeX1, 0.018f, -0.006f));
            groundTimeRangeLabel.text =
                "SELECTED  " + selectedDataset.GetTimeLabel(timeFirst) + "–" +
                selectedDataset.GetTimeLabel(timeLast);
            groundTimeRangeLabel.transform.localPosition =
                new Vector3((timeX0 + timeX1) * 0.5f, 0.165f, 0.0f);

            float depthDenominator = Mathf.Max(1, selectedDataset.DimZ - 1);
            float depthY0 = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY,
                depthFirst / depthDenominator);
            float depthY1 = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY,
                depthLast / depthDenominator);
            float lowerY = Mathf.Min(depthY0, depthY1);
            float upperY = Mathf.Max(depthY0, depthY1);
            groundDepthBand.transform.localPosition =
                new Vector3(0.0f, (lowerY + upperY) * 0.5f, 0.0f);
            groundDepthBand.transform.localScale = new Vector3(
                FieldHalfWidth * 1.94f, Mathf.Max(0.025f, upperY - lowerY),
                FieldHalfDepth * 1.94f);
            groundDepthRangePlanes[0].transform.localPosition =
                new Vector3(0.0f, lowerY, 0.0f);
            groundDepthRangePlanes[1].transform.localPosition =
                new Vector3(0.0f, upperY, 0.0f);
            groundDepthRangeLabel.text =
                "Z RANGE  " + depthFirst + "–" + depthLast;
            // Keep the annotation inside the cube and just above the upper cut.
            // This avoids colliding with the analysis panel or floating outside
            // the field when the user views it from an oblique Quest angle.
            groundDepthRangeLabel.anchor = TextAnchor.MiddleRight;
            groundDepthRangeLabel.alignment = TextAlignment.Right;
            groundDepthRangeLabel.transform.localPosition =
                new Vector3(FieldHalfWidth - 0.045f,
                    Mathf.Min(volumeLocalMaxY - 0.035f, upperY + 0.065f),
                    -FieldHalfDepth * 0.91f);
            RebuildTimeMarkers();
        }

        private bool TryGetGroundBucketRanges(
            out int timeFirst, out int timeLast, out int depthFirst, out int depthLast)
        {
            timeFirst = timeLast = selectedTime;
            depthFirst = depthLast = selectedZ;
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            if (activeTimeBuckets == null || timeIndex < 0 ||
                timeIndex >= activeTimeBuckets.Length ||
                activeDepthBuckets == null || depthIndex < 0 ||
                depthIndex >= activeDepthBuckets.Length)
                return false;
            if (!TryGetIndexRange(activeTimeBuckets[timeIndex], out timeFirst, out timeLast) ||
                !TryGetIndexRange(activeDepthBuckets[depthIndex], out depthFirst, out depthLast))
                return false;
            timeFirst = Mathf.Clamp(timeFirst, 0, selectedDataset.TimeCount - 1);
            timeLast = Mathf.Clamp(timeLast, timeFirst, selectedDataset.TimeCount - 1);
            depthFirst = Mathf.Clamp(depthFirst, 0, selectedDataset.DimZ - 1);
            depthLast = Mathf.Clamp(depthLast, depthFirst, selectedDataset.DimZ - 1);
            return true;
        }

        private static bool TryGetIndexRange(
            S4DIndexBucketRequest bucket, out int first, out int last)
        {
            first = last = 0;
            if (bucket == null || bucket.indices == null || bucket.indices.Length == 0)
                return false;
            first = int.MaxValue;
            last = int.MinValue;
            for (int index = 0; index < bucket.indices.Length; index++)
            {
                first = Mathf.Min(first, bucket.indices[index]);
                last = Mathf.Max(last, bucket.indices[index]);
            }
            return true;
        }

        private void ToggleTrailPanel()
        {
            if (trailCanvas == null)
                return;
            bool next = !trailCanvas.gameObject.activeSelf;
            if (next)
            {
                ShowPrimaryTool(trailCanvas);
                BuildTrailPanel();
            }
            else
            {
                trailCanvas.gameObject.SetActive(false);
            }
        }

        private void BuildTrailPanel()
        {
            if (trailContent == null)
                return;
            ClearChildren(trailContent);
            CreateText(trailContent, "SLABTRAIL", 31, FontStyle.Bold,
                new Vector2(0, 270), new Vector2(840, 44), TextAnchor.MiddleLeft, Ink);
            CreateText(trailContent, "Analysis tree + event history  /  select a node to return",
                15, FontStyle.Normal, new Vector2(0, 235), new Vector2(840, 28),
                TextAnchor.MiddleLeft, Muted);

            Vector2 rootPosition = new Vector2(-315, 55);
            CreateTrailNode(trailContent, "CONTINUOUS FIELD", "ROOT", rootPosition,
                Cyan, () => NavigateFromTrail(Stage.Field));

            Dictionary<string, Vector2> positions = new Dictionary<string, Vector2>();
            List<AnalysisNodeState> visibleNodes = VisibleTrailNodes();
            Dictionary<int, int> nodesAtDepth = new Dictionary<int, int>();
            for (int index = 0; index < visibleNodes.Count; index++)
            {
                AnalysisNodeState node = visibleNodes[index];
                int depth = Mathf.Clamp(AnalysisNodeDepth(node), 1, 3);
                nodesAtDepth[depth] = nodesAtDepth.TryGetValue(depth, out int count)
                    ? count + 1
                    : 1;
            }
            Dictionary<int, int> placedAtDepth = new Dictionary<int, int>();
            for (int index = 0; index < visibleNodes.Count; index++)
            {
                AnalysisNodeState node = visibleNodes[index];
                int depth = Mathf.Clamp(AnalysisNodeDepth(node), 1, 3);
                int lane = placedAtDepth.TryGetValue(depth, out int placed)
                    ? placed
                    : 0;
                placedAtDepth[depth] = lane + 1;
                int laneCount = nodesAtDepth[depth];
                float y = laneCount == 1
                    ? 55
                    : 165 - lane * (300.0f / (laneCount - 1));
                Vector2 nodePosition = new Vector2(-315 + depth * 225, y);
                positions[node.nodeId] = nodePosition;
            }
            for (int index = 0; index < visibleNodes.Count; index++)
            {
                AnalysisNodeState node = visibleNodes[index];
                Vector2 nodePosition = positions[node.nodeId];
                Vector2 parentPosition = rootPosition;
                if (!string.IsNullOrEmpty(node.parentNodeId) &&
                    positions.TryGetValue(node.parentNodeId, out Vector2 visibleParent))
                    parentPosition = visibleParent;
                CreateTrailLink(parentPosition + Vector2.right * 105,
                    nodePosition - Vector2.right * 105, OperationLabel(node.bornFrom));
                Color accent = node.stale || node.boundarySuspect ? Amber :
                    node == currentAnalysisNode ? Green : OperationColor(node.bornFrom);
                AnalysisNodeState selectedNode = node;
                CreateTrailNode(trailContent, node.title,
                    TrailNodeSubtitle(node), nodePosition, accent,
                    () => NavigateToAnalysisNode(selectedNode));
                if (IsLeafNode(node.nodeId))
                {
                    bool confirmingDelete = pendingDeleteNodeId == node.nodeId;
                    CreateButton(trailContent,
                        confirmingDelete ? "CONFIRM" : "DELETE",
                        nodePosition + new Vector2(62, -62), new Vector2(92, 26),
                        Danger, () => DeleteAnalysisLeaf(selectedNode));
                }
            }

            CreateText(trailContent,
                analysisNodes.Count == 0
                    ? "No committed analysis yet. Drafts do not enter SlabTrail."
                    : analysisNodes.Count + " COMMITTED  /  " + LeafNodeCount() +
                        " LEAF  /  Latest: " +
                        analysisNodes[analysisNodes.Count - 1].nodeId + "  " +
                        OperationLabel(analysisNodes[analysisNodes.Count - 1].bornFrom),
                14, FontStyle.Bold, new Vector2(0, -190), new Vector2(820, 28),
                TextAnchor.MiddleLeft, inspected ? Green : boundarySuspect ? Amber : Muted);
            CreateText(trailContent, RecentTrailEventSummary(),
                11, FontStyle.Bold, new Vector2(0, -226),
                new Vector2(820, 40), TextAnchor.MiddleLeft, Purple);
            CreateButton(trailContent, "Arrange Workspace", new Vector2(-190, -286),
                new Vector2(330, 56), Cyan, ArrangeWorkspace);
            CreateButton(trailContent, "Close", new Vector2(230, -286),
                new Vector2(220, 56), Card, ToggleTrailPanel);
        }

        private string RecentTrailEventSummary()
        {
            if (trailEvents.Count == 0)
                return "EVENT LOG  /  Ground, inspection and boundary edits will appear here.";
            int start = Mathf.Max(0, trailEvents.Count - 3);
            List<string> labels = new List<string>();
            for (int index = start; index < trailEvents.Count; index++)
            {
                TrailEventState item = trailEvents[index];
                labels.Add("#" + item.sequence + " " + item.nodeId + " " +
                    item.kind + "  " + item.detail);
            }
            return "EVENT LOG  /  " + string.Join("   >   ", labels.ToArray());
        }

        private void RecordTrailEvent(string kind, string detail,
            AnalysisNodeState node = null)
        {
            AnalysisNodeState owner = node ?? currentAnalysisNode;
            if (owner == null)
                return;
            trailEvents.Add(new TrailEventState
            {
                sequence = nextTrailEventSequence++,
                nodeId = owner.nodeId,
                kind = kind,
                detail = detail
            });
            if (trailEvents.Count > 48)
                trailEvents.RemoveAt(0);
            if (trailCanvas != null && trailCanvas.gameObject.activeSelf)
                BuildTrailPanel();
        }

        private List<AnalysisNodeState> VisibleTrailNodes()
        {
            const int recentNodeCount = 6;
            HashSet<string> visibleIds = new HashSet<string>();
            int recentStart = Mathf.Max(0, analysisNodes.Count - recentNodeCount);
            for (int index = recentStart; index < analysisNodes.Count; index++)
            {
                visibleIds.Add(analysisNodes[index].nodeId);
                AnalysisNodeState ancestor = FindAnalysisNode(
                    analysisNodes[index].parentNodeId);
                int ancestorGuard = 0;
                while (ancestor != null && ancestorGuard++ <= analysisNodes.Count)
                {
                    visibleIds.Add(ancestor.nodeId);
                    ancestor = FindAnalysisNode(ancestor.parentNodeId);
                }
            }

            AnalysisNodeState cursor = currentAnalysisNode ??
                (analysisNodes.Count > 0 ? analysisNodes[analysisNodes.Count - 1] : null);
            int guard = 0;
            while (cursor != null && guard++ <= analysisNodes.Count)
            {
                visibleIds.Add(cursor.nodeId);
                cursor = FindAnalysisNode(cursor.parentNodeId);
            }

            List<AnalysisNodeState> result = new List<AnalysisNodeState>();
            for (int index = 0; index < analysisNodes.Count; index++)
                if (visibleIds.Contains(analysisNodes[index].nodeId))
                    result.Add(analysisNodes[index]);
            return result;
        }

        private string TrailNodeSubtitle(AnalysisNodeState node)
        {
            string parent = string.IsNullOrWhiteSpace(node.parentNodeId)
                ? "FIELD"
                : node.parentNodeId;
            string state = node.stale ? "STALE" :
                node.boundarySuspect ? "SUSPECT" :
                node.inspected ? "VERIFIED" :
                node.pinned ? "PINNED" : "READY";
            string digestState = node.digestPending ? "  /  DIGEST..." :
                node.digest != null ? "  /  DIGEST READY" :
                !string.IsNullOrWhiteSpace(node.digestError)
                    ? "  /  DIGEST FALLBACK" : string.Empty;
            return node.nodeId + "  /  " + OperationLabel(node.bornFrom) +
                "\nFROM " + parent + "  /  " + state + digestState;
        }

        private static string OperationLabel(DraftOperation operation)
        {
            switch (operation)
            {
                case DraftOperation.Pivot: return "Pivot";
                case DraftOperation.Drill: return "Drill";
                case DraftOperation.RollUp: return "Roll-up";
                default: return "Full Matrix";
            }
        }

        private static Color OperationColor(DraftOperation operation)
        {
            switch (operation)
            {
                case DraftOperation.Pivot: return Purple;
                case DraftOperation.Drill: return TimeColor;
                case DraftOperation.RollUp: return Green;
                default: return Cyan;
            }
        }

        private bool IsLeafNode(string nodeId)
        {
            for (int index = 0; index < analysisNodes.Count; index++)
                if (analysisNodes[index].parentNodeId == nodeId)
                    return false;
            return true;
        }

        private int AnalysisNodeDepth(AnalysisNodeState node)
        {
            int depth = 1;
            string parentId = node != null ? node.parentNodeId : string.Empty;
            int guard = 0;
            while (!string.IsNullOrEmpty(parentId) && guard++ < analysisNodes.Count)
            {
                AnalysisNodeState parent = FindAnalysisNode(parentId);
                if (parent == null)
                    break;
                depth++;
                parentId = parent.parentNodeId;
            }
            return depth;
        }

        private int LeafNodeCount()
        {
            int count = 0;
            for (int index = 0; index < analysisNodes.Count; index++)
                if (IsLeafNode(analysisNodes[index].nodeId))
                    count++;
            return count;
        }

        private void CreateTrailNode(RectTransform parent, string title, string subtitle,
            Vector2 position, Color accent, Action action)
        {
            GameObject nodeObject = new GameObject(title, typeof(RectTransform));
            nodeObject.layer = 5;
            nodeObject.transform.SetParent(parent, false);
            RectTransform node = nodeObject.GetComponent<RectTransform>();
            node.sizeDelta = new Vector2(230, 104);
            node.anchoredPosition = position;
            nodeObject.AddComponent<Image>().color = Card;
            Outline outline = nodeObject.AddComponent<Outline>();
            outline.effectColor = accent;
            outline.effectDistance = new Vector2(3, -3);
            CreateText(node, title, 16, FontStyle.Bold, new Vector2(0, 20),
                new Vector2(200, 30), TextAnchor.MiddleCenter, Ink);
            CreateText(node, subtitle, 10, FontStyle.Bold, new Vector2(0, -22),
                new Vector2(204, 44), TextAnchor.MiddleCenter, accent);
            BoxCollider collider = nodeObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(230, 104, 12);
            nodeObject.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked = action;
        }

        private void CreateTrailLink(Vector2 from, Vector2 to, string label)
        {
            Vector2 delta = to - from;
            GameObject linkObject = new GameObject(label, typeof(RectTransform));
            linkObject.transform.SetParent(trailContent, false);
            RectTransform link = linkObject.GetComponent<RectTransform>();
            link.sizeDelta = new Vector2(delta.magnitude, 3);
            link.anchoredPosition = (from + to) * 0.5f;
            link.localRotation = Quaternion.Euler(0, 0,
                Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            linkObject.AddComponent<Image>().color = new Color(Muted.r, Muted.g, Muted.b, 0.72f);
            CreateText(trailContent, label, 11, FontStyle.Bold, (from + to) * 0.5f + Vector2.up * 14,
                new Vector2(100, 20), TextAnchor.MiddleCenter, Muted);
        }

        private void CreatePanel()
        {
            GameObject panelObject = new GameObject("Slab Lab Spatial Console", typeof(RectTransform));
            panelObject.layer = 5;
            panelObject.transform.SetParent(transform, false);
            panelObject.transform.localPosition = PrimaryToolDockPosition;
            panelObject.transform.localRotation = Quaternion.identity;
            // About 69 cm wide at the default Quest placement: comfortably readable
            // without requiring the user to lean in, while remaining a hand-scale tool.
            panelObject.transform.localScale = Vector3.one * 0.00070f;
            panelCanvas = panelObject.AddComponent<Canvas>();
            panelCanvas.renderMode = UnityEngine.RenderMode.WorldSpace;
            panelCanvas.worldCamera = xrCamera;
            panelCanvas.sortingOrder = 100;
            CanvasScaler scaler = panelObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4.0f;
            scaler.referencePixelsPerUnit = 100.0f;
            panelObject.AddComponent<GraphicRaycaster>();

            RectTransform rect = panelObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1120.0f, 840.0f);
            Image panelBackground = panelObject.AddComponent<Image>();
            panelBackground.color = Panel;
            panelBackground.sprite = RoundedUiSprite();
            panelBackground.type = Image.Type.Sliced;
            Shadow panelShadow = panelObject.AddComponent<Shadow>();
            panelShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.70f);
            panelShadow.effectDistance = new Vector2(14.0f, -16.0f);
            Outline panelOutline = panelObject.AddComponent<Outline>();
            panelOutline.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.56f);
            panelOutline.effectDistance = new Vector2(2, -2);
            BoxCollider panelCollider = panelObject.AddComponent<BoxCollider>();
            panelCollider.isTrigger = true;
            panelCollider.center = new Vector3(0.0f, 0.0f, 14.0f);
            panelCollider.size = new Vector3(1120.0f, 840.0f, 8.0f);
            panelObject.AddComponent<VolumeSTCubeQuestPanelHandle>().accent = Cyan;

            GameObject headerWash = new GameObject("Console header wash", typeof(RectTransform));
            headerWash.transform.SetParent(rect, false);
            RectTransform headerWashRect = headerWash.GetComponent<RectTransform>();
            headerWashRect.anchorMin = new Vector2(0, 1);
            headerWashRect.anchorMax = new Vector2(1, 1);
            headerWashRect.pivot = new Vector2(0.5f, 1);
            headerWashRect.anchoredPosition = new Vector2(0, -3);
            headerWashRect.sizeDelta = new Vector2(-6, 132);
            Image headerWashImage = headerWash.AddComponent<Image>();
            headerWashImage.sprite = RoundedUiSprite();
            headerWashImage.type = Image.Type.Sliced;
            headerWashImage.color = new Color(0.02f, 0.12f, 0.16f, 0.28f);
            headerWashImage.raycastTarget = false;

            GameObject topAccent = new GameObject("Console top accent", typeof(RectTransform));
            topAccent.transform.SetParent(rect, false);
            RectTransform topAccentRect = topAccent.GetComponent<RectTransform>();
            topAccentRect.anchorMin = new Vector2(0, 1);
            topAccentRect.anchorMax = new Vector2(1, 1);
            topAccentRect.pivot = new Vector2(0.5f, 1);
            topAccentRect.anchoredPosition = Vector2.zero;
            topAccentRect.sizeDelta = new Vector2(0, 6);
            Image topAccentImage = topAccent.AddComponent<Image>();
            topAccentImage.color = Cyan;
            topAccentImage.raycastTarget = false;

            CreateDecorativeSurface(rect, "Navigation dock", new Vector2(0, 298),
                new Vector2(1070, 58), new Color(0.018f, 0.043f, 0.064f, 0.94f));
            Image contentSurface = CreateDecorativeSurface(rect, "Stage surface",
                new Vector2(0, -50), new Vector2(1070, 620),
                new Color(0.014f, 0.030f, 0.047f, 0.82f));
            Shadow contentShadow = contentSurface.gameObject.AddComponent<Shadow>();
            contentShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.26f);
            contentShadow.effectDistance = new Vector2(0, -7);

            CreateText(rect, "S4D CANVAS  /  ANALYSIS CONTROLLER", 15, FontStyle.Bold,
                new Vector2(0, 399), new Vector2(1060, 24), TextAnchor.MiddleLeft, Muted);
            CreateText(rect, "GRIP TO MOVE  /  RELEASE TO PIN", 11, FontStyle.Bold,
                new Vector2(0, 399), new Vector2(1060, 24), TextAnchor.MiddleRight, Cyan);
            panelTitleText = CreateText(rect, "DATASET IMPORT", 31, FontStyle.Bold,
                new Vector2(0, 367), new Vector2(1060, 42), TextAnchor.MiddleLeft, Ink);
            panelFlowText = CreateText(rect, "Upload -> Detect variables -> Confirm -> Continuous Field", 16,
                FontStyle.Normal, new Vector2(0, 336), new Vector2(1060, 26), TextAnchor.MiddleLeft, Cyan);

            string[] steps = { "DATA", "SLAB", "FACET GRID", "GROUND", "FINDING" };
            for (int i = 0; i < steps.Length; i++)
            {
                int index = i;
                Button button = CreateButton(rect, steps[i], new Vector2(-432 + i * 216, 298), new Vector2(196, 43),
                    Card, () => Navigate((Stage)(index + 1)));
                button.gameObject.name = "Spatial step " + i;
            }

            GameObject content = new GameObject("Spatial stage content", typeof(RectTransform));
            content.transform.SetParent(rect, false);
            panelContent = content.GetComponent<RectTransform>();
            panelContent.sizeDelta = new Vector2(1070, 595);
            panelContent.anchoredPosition = new Vector2(0, -34);
            statusText = CreateText(rect, "Starting...", 17, FontStyle.Normal,
                new Vector2(0, -396), new Vector2(1060, 32), TextAnchor.MiddleLeft, Ink);
        }

        private void RefreshDatasets()
        {
            RefreshDatasets(null);
        }

        private void RefreshDatasets(string requestedRoot)
        {
            dataRoot = string.IsNullOrWhiteSpace(requestedRoot)
                ? ResolveDataRoot()
                : Path.GetFullPath(requestedRoot);
            datasets.Clear();
            try
            {
                datasets.AddRange(VolumeSTCubeRawSliceReader.DiscoverDatasets(dataRoot));
                if (datasets.Count == 0 &&
                    VolumeSTCubeRawSliceReader.TryOpenDataset(
                        dataRoot, out VolumeSTCubeSliceDataset directDataset, out _))
                {
                    datasets.Add(directDataset);
                }
                SetStatus(datasets.Count > 0
                    ? "Detected " + datasets.Count + " variable" +
                      (datasets.Count == 1 ? "" : "s") + " in " + dataRoot + "."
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
            string savedRoot = PlayerPrefs.GetString("VolumeSTCube.Quest.DatasetRoot", string.Empty);
            if (!string.IsNullOrWhiteSpace(savedRoot) && Directory.Exists(savedRoot))
                return Path.GetFullPath(savedRoot);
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
            if (!datasetImportConfirmed && next != Stage.DatasetImport)
            {
                SetStatus("Import and confirm a compatible dataset first.");
                stage = Stage.DatasetImport;
                BuildStage();
                return;
            }
            if (selectedDataset == null && next != Stage.Field)
            {
                SetStatus("Choose a field first.");
                return;
            }
            if (next == Stage.Slab && !authorBoundaryConfirmed &&
                draftOperation == DraftOperation.None)
            {
                OpenInitialAuthorBoundary();
                return;
            }
            if (next == Stage.Result && s4dGridImage == null)
            {
                SetStatus("Finding is available after a Full Matrix is committed.");
                return;
            }
            if (next != Stage.Analyze && next != Stage.Result)
                SetGroundDock(false);
            stage = next;
            BuildStage();
            if (next == Stage.Slab && slabPreviewBuilt && slabPreviewCanvas != null)
            {
                slabPreviewCanvas.gameObject.SetActive(true);
                BuildSlabPreviewPanel();
            }
        }

        private void BuildStage()
        {
            if (panelContent == null)
                return;
            ClearChildren(panelContent);
            RefreshStepColors();
            switch (stage)
            {
                case Stage.DatasetImport: BuildDatasetImportStage(); break;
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
                {
                    bool active = datasetImportConfirmed && i == (int)stage - 1;
                    Color accent = active ? Cyan : Card;
                    Image image = item.GetComponent<Image>();
                    if (image != null)
                        image.color = ThemedButtonFill(accent);
                    Transform accentTransform = item.transform.Find("Button accent");
                    if (accentTransform != null)
                    {
                        Image accentImage = accentTransform.GetComponent<Image>();
                        if (accentImage != null)
                            accentImage.color = active
                                ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.96f)
                                : new Color(Muted.r, Muted.g, Muted.b, 0.30f);
                    }
                    Text label = item.GetComponentInChildren<Text>();
                    if (label != null)
                        label.color = IdealButtonLabel(ThemedButtonFill(accent));
                }
            }
            if (panelTitleText != null)
                panelTitleText.text = stage == Stage.DatasetImport
                    ? "DATASET IMPORT"
                    : stage == Stage.Field
                        ? "CONTINUOUS FIELD"
                        : "SLAB FRAME";
            if (panelFlowText != null)
                panelFlowText.text = stage == Stage.DatasetImport
                    ? "Upload -> Detect variables -> Confirm -> Continuous Field"
                    : "Author Boundary -> Configure Slab -> MatPlot Grid -> Ground -> Re-materialize";
        }

        private void BuildDatasetImportStage()
        {
            CreateText(panelContent, "OPEN A DATASET", 29, FontStyle.Bold,
                new Vector2(0, 224), new Vector2(1030, 44), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                "Choose a root folder. Each variable is one subfolder containing a time-ordered RAW series and matching .raw.ini metadata. Variable names are detected from folder names.",
                18, FontStyle.Normal, new Vector2(0, 166), new Vector2(1010, 72),
                TextAnchor.MiddleLeft, Ink);

            CreatePanelCard(panelContent, new Vector2(0, 76), new Vector2(1010, 72),
                datasets.Count > 0 ? Green : Amber);
            CreateText(panelContent,
                datasets.Count > 0
                    ? datasets.Count + " VARIABLE" + (datasets.Count == 1 ? "" : "S") +
                      " DETECTED     " + DatasetCompatibilitySummary()
                    : "NO COMPATIBLE VARIABLES DETECTED",
                18, FontStyle.Bold, new Vector2(0, 76), new Vector2(960, 38),
                TextAnchor.MiddleCenter, datasets.Count > 0 ? Green : Amber);

            int visibleCount = Mathf.Min(6, datasets.Count);
            for (int i = 0; i < visibleCount; i++)
            {
                VolumeSTCubeSliceDataset dataset = datasets[i];
                int row = i / 3;
                int column = i % 3;
                float x = -340.0f + column * 340.0f;
                float y = 2.0f - row * 78.0f;
                CreatePanelCard(panelContent, new Vector2(x, y), new Vector2(310, 62), Cyan);
                CreateText(panelContent,
                    dataset.Name + "\n" + dataset.TimeCount + " times  ·  " +
                    dataset.DimX + "×" + dataset.DimY + "×" + dataset.DimZ,
                    15, FontStyle.Bold, new Vector2(x, y), new Vector2(286, 50),
                    TextAnchor.MiddleCenter, Ink);
            }
            if (datasets.Count > visibleCount)
            {
                CreateText(panelContent, "+" + (datasets.Count - visibleCount) + " more variables",
                    15, FontStyle.Bold, new Vector2(0, -84), new Vector2(400, 24),
                    TextAnchor.MiddleCenter, Muted);
            }

            CreateButton(panelContent, "CHOOSE DATASET FOLDER", new Vector2(-270, -164),
                new Vector2(430, 58), Purple, ChooseDatasetFolder);
            CreateButton(panelContent, "RESCAN CURRENT FOLDER", new Vector2(245, -164),
                new Vector2(410, 58), Card, () => RefreshDatasets(dataRoot));
            CreateButton(panelContent,
                datasets.Count > 0 ? "CONTINUE TO CONTINUOUS FIELD  →" : "WAITING FOR DATASET",
                new Vector2(0, -238), new Vector2(640, 62),
                datasets.Count > 0 ? Cyan : Card, ConfirmDatasetImport);
        }

        private string DatasetCompatibilitySummary()
        {
            if (datasets.Count == 0)
                return "no layout";
            VolumeSTCubeSliceDataset first = datasets[0];
            for (int i = 1; i < datasets.Count; i++)
            {
                VolumeSTCubeSliceDataset current = datasets[i];
                if (current.DimX != first.DimX || current.DimY != first.DimY ||
                    current.DimZ != first.DimZ || current.TimeCount != first.TimeCount)
                    return "mixed layouts (usable individually)";
            }
            return "common layout  " + first.TimeCount + "T × " + first.DimZ + "Z";
        }

        private string DatasetNamesSummary()
        {
            if (datasets.Count == 0)
                return "no variables";
            string[] names = new string[datasets.Count];
            for (int i = 0; i < datasets.Count; i++)
                names[i] = datasets[i].Name;
            return string.Join(" / ", names);
        }

        private void ChooseDatasetFolder()
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                SetStatus("Quest: copy the dataset root to " + ResolveDataRoot() +
                          ", then choose RESCAN CURRENT FOLDER.");
                return;
            }
            RuntimeFileBrowser.ShowOpenDirectoryDialog(OnDatasetFolderSelected, dataRoot);
        }

        private void OnDatasetFolderSelected(RuntimeFileBrowser.DialogResult result)
        {
            if (result.cancelled || string.IsNullOrWhiteSpace(result.path))
            {
                SetStatus("Dataset selection cancelled.");
                return;
            }
            if (!Directory.Exists(result.path))
            {
                SetStatus("Dataset folder does not exist: " + result.path);
                return;
            }

            if (currentView != null)
            {
                VolumeSTCubeAPI.DestroyView(currentView.viewId);
                currentView = null;
            }
            selectedDataset = null;
            datasetImportConfirmed = false;
            stage = Stage.DatasetImport;
            if (spatialRoot != null)
                spatialRoot.SetActive(false);
            PlayerPrefs.SetString("VolumeSTCube.Quest.DatasetRoot", Path.GetFullPath(result.path));
            PlayerPrefs.Save();
            RefreshDatasets(result.path);
        }

        private void ConfirmDatasetImport()
        {
            if (datasets.Count == 0)
            {
                SetStatus("Choose a folder containing variable subfolders with RAW + .raw.ini files.");
                return;
            }
            datasetImportConfirmed = true;
            stage = Stage.Field;
            if (spatialRoot != null)
                spatialRoot.SetActive(true);
            if (currentView != null)
                currentView.SetVisible(true);
            SetStatus("Dataset confirmed. Choose one of the detected variables.");
            BuildStage();
        }

        private void BuildFieldStage()
        {
            CreateText(panelContent, "1. CONTINUOUS CUBE", 27, FontStyle.Bold,
                new Vector2(-140, 216), new Vector2(750, 42), TextAnchor.MiddleLeft, Ink);
            CreateButton(panelContent, "CHANGE DATASET", new Vector2(405, 216),
                new Vector2(230, 42), Card, OpenDatasetImportStage);
            CreateText(panelContent, "Choose a measured variable. Its detected time steps remain one continuous field; the rail below the cube pivots time without leaving the room-scale view.",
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
                CreateText(panelContent,
                    "Select one of the detected variables to materialize the cube:\n" +
                    DatasetNamesSummary(),
                    22,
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
            CreateButton(panelContent,
                authorBoundaryConfirmed
                    ? "Open Slab Frame ->"
                    : "Author Time + Depth Buckets ->",
                new Vector2(0, -185), new Vector2(460, 58),
                authorBoundaryConfirmed ? Cyan : Amber,
                () => Navigate(Stage.Slab));
        }

        private void OpenInitialAuthorBoundary()
        {
            if (selectedDataset == null || boundaryCanvas == null)
            {
                SetStatus("Choose a variable before defining Author Boundary buckets.");
                return;
            }
            initialBoundarySetupActive = true;
            initialTimeBoundaryComplete = false;
            initialDepthBoundaryComplete = false;
            BeginBoundaryEditSession(BoundaryDimension.Time);
            SetStatus(
                "Author Boundary step 1 of 2: place two Time cuts for Before, During, and After.");
        }

        private void OpenDatasetImportStage()
        {
            datasetImportConfirmed = false;
            stage = Stage.DatasetImport;
            if (spatialRoot != null)
                spatialRoot.SetActive(false);
            if (currentView != null)
                currentView.SetVisible(false);
            SetStatus("Choose another dataset folder or reconfirm the detected variables.");
            BuildStage();
        }

        private void BuildSlabStage()
        {
            CreateText(panelContent,
                draftOperation == DraftOperation.None ? "CONFIGURE ANALYSIS" : draftOperation.ToString().ToUpperInvariant() + " DRAFT",
                27, FontStyle.Bold, new Vector2(0, 266), new Vector2(1030, 38),
                TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                draftOperation == DraftOperation.None
                    ? "Assign one role to every dimension. Fixed/Faceted select buckets; Mapped stays continuous."
                    : DraftInstruction(),
                16, FontStyle.Normal, new Vector2(0, 234), new Vector2(1030, 28),
                TextAnchor.MiddleLeft, draftOperation == DraftOperation.None ? Muted : Amber);

            string[] names = { "TIME", "DEPTH", "HORIZONTAL", "VARIABLE" };
            string[] summaries =
            {
                roles[0] == DimensionRole.Faceted
                    ? TimeRangeSummary()
                    : selectedDataset.GetTimeLabel(selectedTime),
                roles[1] == DimensionRole.Faceted
                    ? DepthRangeSummary()
                    : "z " + selectedZ,
                roles[2] == DimensionRole.Mapped ? "continuous XY map" : "full basin",
                roles[3] == DimensionRole.Fixed ? selectedDataset.Name : DatasetNamesSummary()
            };
            Color[] colors = { TimeColor, DepthColor, HorizontalColor, VariableColor };
            for (int i = 0; i < names.Length; i++)
                CreateDimensionRow(i, names[i], summaries[i], colors[i], 174 - i * 55);

            if (draftOperation == DraftOperation.Pivot)
            {
                BuildPivotAxisControls();
            }
            else if (draftOperation == DraftOperation.Drill ||
                draftOperation == DraftOperation.RollUp)
            {
                BuildDraftTickBlockControls();
            }
            else
            {
                CreateBucketSummaryGroup(panelContent, -260, -94, "TIME RANGES",
                    TimeBucketButtonLabels(), TimeColor,
                    () => OpenBoundaryFromSlab(BoundaryDimension.Time));
                CreateBucketSummaryGroup(panelContent, 260, -94, "DEPTH RANGES",
                    DepthBucketButtonLabels(), DepthColor,
                    () => OpenBoundaryFromSlab(BoundaryDimension.Depth));
            }

            CreateButton(panelContent, slabPreviewBuilt ? "REGENERATE SLAB FRAME" : "GENERATE SLAB FRAME",
                new Vector2(-350, -206), new Vector2(280, 52), Cyan, PreviewSlab);
            CreateButton(panelContent, "NEXT: MATPLOT INTENT", new Vector2(-32, -206),
                new Vector2(290, 50), slabPreviewBuilt ? Purple : Card, OpenIntentEditor);
            CreateButton(panelContent, "FULL MATRIX", new Vector2(340, -206),
                new Vector2(330, 50), slabPreviewBuilt && intentConfigured ? Amber : Card, BeginGridPlacement);

            CreateText(panelContent, "1  PREVIEW", 11, FontStyle.Bold,
                new Vector2(-350, -169), new Vector2(280, 20), TextAnchor.MiddleCenter, Cyan);
            CreateText(panelContent, "2  MATPLOTAGENT", 11, FontStyle.Bold,
                new Vector2(-32, -169), new Vector2(290, 20), TextAnchor.MiddleCenter, Purple);
            CreateText(panelContent, "3  MATERIALIZE", 11, FontStyle.Bold,
                new Vector2(340, -169), new Vector2(330, 20), TextAnchor.MiddleCenter, Amber);

            CreateButton(panelContent, draftOperation == DraftOperation.Pivot ? "PIVOT DRAFT" : "PIVOT",
                new Vector2(-315, -276), new Vector2(210, 42),
                draftOperation == DraftOperation.Pivot ? Purple : Card,
                () => BeginDraft(DraftOperation.Pivot));
            CreateButton(panelContent, draftOperation == DraftOperation.Drill ? "DRILL DRAFT" : "DRILL",
                new Vector2(-75, -276), new Vector2(210, 42),
                draftOperation == DraftOperation.Drill ? TimeColor : Card,
                () => BeginDraft(DraftOperation.Drill));
            CreateButton(panelContent, draftOperation == DraftOperation.RollUp ? "ROLL-UP DRAFT" : "ROLL-UP",
                new Vector2(165, -276), new Vector2(210, 42),
                draftOperation == DraftOperation.RollUp ? Green : Card,
                () => BeginDraft(DraftOperation.RollUp));
            if (draftOperation != DraftOperation.None)
                CreateButton(panelContent, "CANCEL DRAFT", new Vector2(410, -276),
                    new Vector2(210, 42), Danger, CancelDraft);
        }

        private void BuildMatrixStage()
        {
            CreateText(panelContent,
                "FACET GRID  /  " +
                    (activeGridTransposed ? "DEPTH x TIME" : "TIME x DEPTH"),
                27, FontStyle.Bold,
                new Vector2(0, 206), new Vector2(1030, 38), TextAnchor.MiddleLeft, Ink);

            if (!placementConfirmed && s4dGridImage == null)
            {
                CreateText(panelContent, "PLACE GRID", 15, FontStyle.Bold,
                    new Vector2(0, 160), new Vector2(1030, 24), TextAnchor.MiddleLeft, Amber);
                CreateText(panelContent,
                    "A translucent 3 x 3 preview appears 1.5 m ahead. Grip adjusts pose; trigger confirms.",
                    17, FontStyle.Normal, new Vector2(0, 129), new Vector2(980, 30),
                    TextAnchor.MiddleLeft, Muted);
                CreateWireGrid(panelContent, new Vector2(0, -5), new Vector2(720, 260), 3, 3, Cyan);
                CreateText(panelContent, "No collision  /  shared scale  /  9 cells",
                    15, FontStyle.Bold, new Vector2(0, -154), new Vector2(720, 24),
                    TextAnchor.MiddleCenter, Green);
                CreateButton(panelContent, "Back to Slab", new Vector2(-205, -207),
                    new Vector2(300, 52), Card, () => Navigate(Stage.Slab));
                CreateButton(panelContent, "Confirm Placement", new Vector2(205, -207),
                    new Vector2(360, 52), Amber, ConfirmGridPlacement);
                return;
            }

            CreateTransformSummary();

            if (jobRunning && s4dGridImage == null)
            {
                CreateText(panelContent,
                    "Materializing immutable snapshot",
                    21, FontStyle.Bold, new Vector2(0, 70), new Vector2(920, 34),
                    TextAnchor.MiddleCenter, Ink);
                int progressColumns = Mathf.Clamp(activeGridColumns, 1,
                    MaxFacetAxisBuckets);
                int progressRows = Mathf.Clamp(activeGridRows, 1,
                    MaxFacetAxisBuckets);
                CreateWireGrid(panelContent, new Vector2(0, -52), new Vector2(720, 220),
                    progressColumns, progressRows, Muted);
                for (int row = 0; row < progressRows; row++)
                    for (int column = 0; column < progressColumns; column++)
                    {
                        int cellNumber = column + row * progressColumns;
                        int cellCount = progressColumns * progressRows;
                        CreateText(panelContent,
                            (cellNumber + 1) / (float)cellCount <= progress
                                ? "READY" : "COMPUTING",
                            Mathf.Clamp(18 - progressColumns, 9, 12),
                            FontStyle.Bold,
                            new Vector2(
                                progressColumns == 1 ? 0 :
                                    -310 + column * (620.0f / (progressColumns - 1)),
                                progressRows == 1 ? -52 :
                                    16 - row * (146.0f / (progressRows - 1))),
                            new Vector2(680.0f / progressColumns, 20),
                            TextAnchor.MiddleCenter,
                            (cellNumber + 1) / (float)cellCount <= progress
                                ? Green : Amber);
                    }
                CreateText(panelContent, Mathf.RoundToInt(progress * 100) + "%  /  " +
                    MaterializationStageLabel(), 17, FontStyle.Bold,
                    new Vector2(0, -185), new Vector2(700, 30),
                    TextAnchor.MiddleCenter, Amber);
                CreateButton(panelContent, "Cancel Job", new Vector2(0, -225),
                    new Vector2(250, 42), Card, CancelS4DGridJob);
                return;
            }

            if (s4dGridImage == null)
            {
                CreateText(panelContent,
                    "The grid could not be materialized. The Slab configuration is still available.",
                    20, FontStyle.Normal, new Vector2(0, 42), new Vector2(900, 70),
                    TextAnchor.MiddleCenter, Ink);
                CreateButton(panelContent, "Retry Full Matrix",
                    new Vector2(0, -62), new Vector2(420, 58), Amber, StartS4DGridJob);
                return;
            }

            if (gridStale)
            {
                CreatePanelCard(panelContent, new Vector2(0, 108), new Vector2(1010, 38), Amber);
                CreateText(panelContent,
                    "STALE  /  Boundary changed since this snapshot was generated",
                    15, FontStyle.Bold, new Vector2(-90, 108), new Vector2(790, 26),
                    TextAnchor.MiddleLeft, Amber);
                CreateButton(panelContent, "Re-materialize", new Vector2(400, 108),
                    new Vector2(195, 32), Amber, RematerializeS4DGrid);
            }

            // The Matrix is nine real UI panels, not one atlas-shaped button.
            // Each cell owns its cropped chart, border, label and click target.
            CreateMaterializedFacetCells(panelContent, s4dGridImage,
                new Vector2(-112, -55), new Vector2(760, 332));
            BuildDigestCard();
            if (jobRunning)
                CreateText(panelContent, "UPDATING - old snapshot remains visible",
                    15, FontStyle.Bold, new Vector2(-112, -226), new Vector2(700, 28),
                    TextAnchor.MiddleCenter, Amber);
            else
                CreateText(panelContent, "Point to a cell to inspect its generation footprint.",
                    14, FontStyle.Bold, new Vector2(-112, -226), new Vector2(700, 28),
                    TextAnchor.MiddleCenter, Cyan);
        }

        private void SelectS4DGridCell(int column, int row)
        {
            selectedGridColumn = Mathf.Clamp(column, 0, Mathf.Max(0, activeGridColumns - 1));
            selectedGridRow = Mathf.Clamp(row, 0, Mathf.Max(0, activeGridRows - 1));
            gridCellSelected = true;
            BuildMatrixBucketSelections();
            SelectMatrixCell(
                DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow),
                DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow));
            groundMode = GroundMode.Aggregate;
            stage = Stage.Analyze;
            if (!cubeVisible)
                ToggleDataVisibility();
            if (facetGridCanvas != null)
                facetGridCanvas.gameObject.SetActive(false);
            if (panelCanvas != null)
                ShowPrimaryTool(panelCanvas);
            SetGroundDock(true);
            LoadGroundAggregateVolume();
            SetStatus("Ground opened for " + CellLabel(column, row) +
                " using the snapshot footprint.");
            BuildStage();
        }

        private string CellLabel(int column, int row)
        {
            int timeIndex = DisplayTimeBucketIndex(column, row);
            int depthIndex = DisplayDepthBucketIndex(column, row);
            string columnLabel = ActiveBucketLabel(activeTimeBuckets, timeIndex,
                new[] { "BEFORE", "DURING", "AFTER" });
            string rowLabel = ActiveBucketLabel(activeDepthBuckets, depthIndex,
                new[] { "SURFACE", "MID", "SEAFLOOR" });
            return columnLabel.ToUpperInvariant() + " x " + rowLabel.ToUpperInvariant();
        }

        private void BuildAnalyzeStage()
        {
            CreateText(panelContent, "GROUND TO CONTINUOUS EVIDENCE", 27, FontStyle.Bold,
                new Vector2(0, 206), new Vector2(1030, 38), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent, GroundSelectionHeadline(), 17, FontStyle.Bold,
                new Vector2(0, 174), new Vector2(1030, 28), TextAnchor.MiddleLeft, Cyan);

            CreateButton(panelContent, "AGGREGATE", new Vector2(-365, 122),
                new Vector2(285, 48), groundMode == GroundMode.Aggregate ? Green : Card,
                () => SetGroundMode(GroundMode.Aggregate));
            CreateButton(panelContent, "PLAYBACK", new Vector2(-58, 122),
                new Vector2(285, 48), groundMode == GroundMode.Playback ? TimeColor : Card,
                () => SetGroundMode(GroundMode.Playback));
            CreateButton(panelContent, "Return to Grid", new Vector2(337, 122),
                new Vector2(310, 48), Card, ReturnToFacetGrid);

            CreatePanelCard(panelContent, new Vector2(-242, -3), new Vector2(540, 190),
                groundMode == GroundMode.Aggregate ? Green : TimeColor);
            if (s4dGridImage != null)
            {
                RawImage selectedPreview = CreateRawImage(panelContent, s4dGridImage,
                    new Vector2(-395, -4), new Vector2(205, 148));
                selectedPreview.uvRect = SelectedGridCellUv();
            }
            CreateText(panelContent,
                groundMode == GroundMode.Aggregate ? "AGGREGATE VOLUME" : "SOURCE FRAME PLAYBACK",
                17, FontStyle.Bold, new Vector2(-105, 57), new Vector2(255, 28),
                TextAnchor.MiddleLeft, groundMode == GroundMode.Aggregate ? Green : TimeColor);
            CreateText(panelContent,
                groundMode == GroundMode.Aggregate
                    ? "The selected MatPlot cell is placed on the representative slab; the full Time x Depth footprint is highlighted in the Cube."
                    : "The orange cursor advances only through source frames inside this bucket.",
                14, FontStyle.Normal, new Vector2(-105, 10), new Vector2(255, 66),
                TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent, GroundFootprintSummary(), 14, FontStyle.Bold,
                new Vector2(-105, -59), new Vector2(255, 40), TextAnchor.MiddleLeft, Muted);

            CreatePanelCard(panelContent, new Vector2(328, -3), new Vector2(480, 190),
                gridStale ? Amber : Cyan);
            CreateText(panelContent, "BOUNDARY COMPARISON", 17, FontStyle.Bold,
                new Vector2(328, 57), new Vector2(420, 28), TextAnchor.MiddleLeft,
                gridStale ? Amber : Cyan);
            CreateText(panelContent,
                gridStale
                    ? "Solid: snapshot footprint\nDashed: current boundary\nBoundary changed since this panel was generated."
                    : "Snapshot and current boundaries match.\nGround is faithful to the materialized snapshot.",
                15, FontStyle.Normal, new Vector2(328, 0), new Vector2(420, 82),
                TextAnchor.MiddleLeft, Ink);
            if (gridStale)
                CreateButton(panelContent, "Re-materialize Grid", new Vector2(328, -67),
                    new Vector2(360, 38), Amber, RematerializeS4DGrid);

            CreateText(panelContent, "INSPECTION", 14, FontStyle.Bold,
                new Vector2(0, -123), new Vector2(1010, 22), TextAnchor.MiddleLeft, Muted);
            CreateButton(panelContent, "Boundary accepted", new Vector2(-330, -172),
                new Vector2(330, 54), Green, AcceptBoundary);
            CreateButton(panelContent, "Boundary suspect", new Vector2(20, -172),
                new Vector2(330, 54), Amber, MarkBoundarySuspect);
            CreateButton(panelContent, "Edit Boundary", new Vector2(370, -172),
                new Vector2(300, 54), Card, ToggleBoundaryPanel);
            CreateText(panelContent,
                "Human judgement only. The system never auto-verifies a boundary.",
                13, FontStyle.Normal, new Vector2(0, -222), new Vector2(1010, 24),
                TextAnchor.MiddleCenter, Muted);
        }

        private void BuildResultStage()
        {
            FindDigestExtremes(out int minimumIndex, out int maximumIndex,
                out int widestIndex);
            int columnPageCount = Mathf.Max(1,
                Mathf.CeilToInt(activeGridColumns / 3.0f));
            int rowPageCount = Mathf.Max(1,
                Mathf.CeilToInt(activeGridRows / 3.0f));
            digestColumnPage = Mathf.Clamp(digestColumnPage, 0,
                columnPageCount - 1);
            digestRowPage = Mathf.Clamp(digestRowPage, 0,
                rowPageCount - 1);
            CreateText(panelContent, "GRID DIGEST  /  FINDING", 26, FontStyle.Bold,
                new Vector2(0, 214), new Vector2(1030, 36),
                TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                (activeGridColumns * activeGridRows) +
                " independent MatPlot panels with one shared encoding  /  " +
                IntentDisplayLabel(),
                13, FontStyle.Bold, new Vector2(-170, 184),
                new Vector2(690, 24),
                TextAnchor.MiddleLeft, Muted);
            if (columnPageCount > 1 || rowPageCount > 1)
            {
                CreateButton(panelContent, "PREV PAGE",
                    new Vector2(315, 184), new Vector2(145, 30), Card,
                    () => ChangeDigestPage(-1));
                CreateButton(panelContent, "NEXT PAGE",
                    new Vector2(475, 184), new Vector2(145, 30), Cyan,
                    () => ChangeDigestPage(1));
            }

            CreatePanelCard(panelContent, new Vector2(-242, 12),
                new Vector2(570, 318), Cyan);
            CreateText(panelContent,
                "TIME COLUMNS  x  DEPTH ROWS  /  PAGE " +
                (digestColumnPage + 1) + " of " + columnPageCount,
                12,
                FontStyle.Bold, new Vector2(-242, 145), new Vector2(530, 22),
                TextAnchor.MiddleLeft, Cyan);
            float cellWidth = 170.0f;
            float cellHeight = 78.0f;
            for (int localRow = 0; localRow < 3; localRow++)
            {
                int row = digestRowPage * 3 + localRow;
                if (row >= activeGridRows)
                    continue;
                for (int localColumn = 0; localColumn < 3; localColumn++)
                {
                    int column = digestColumnPage * 3 + localColumn;
                    if (column >= activeGridColumns)
                        continue;
                    int selectedColumn = column;
                    int selectedRow = row;
                    int sourceIndex = SourceCellIndex(column, row);
                    string tag = DigestTaskTag(sourceIndex, minimumIndex,
                        maximumIndex, widestIndex);
                    Color accent = DigestTaskColor(sourceIndex, minimumIndex,
                        maximumIndex, widestIndex);
                    Vector2 cellPosition = new Vector2(
                        -412 + localColumn * cellWidth,
                        91 - localRow * cellHeight);
                    CreateButton(panelContent, string.Empty, cellPosition,
                        new Vector2(cellWidth - 10, cellHeight - 10), accent,
                        () => SelectDigestCell(selectedColumn, selectedRow));
                    CreateText(panelContent,
                        CellLabel(column, row).ToUpperInvariant(),
                        11, FontStyle.Bold, cellPosition + new Vector2(0, 14),
                        new Vector2(cellWidth - 28, 22),
                        TextAnchor.MiddleLeft, Ink).raycastTarget = false;
                    CreateText(panelContent,
                        "MEAN " + matrixMeans[sourceIndex].ToString("0.##") +
                        "   " + tag,
                        10, FontStyle.Bold, cellPosition + new Vector2(0, -13),
                        new Vector2(cellWidth - 28, 20),
                        TextAnchor.MiddleLeft, accent).raycastTarget = false;
                }
            }

            int selectedIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            CreatePanelCard(panelContent, new Vector2(360, 48),
                new Vector2(360, 246), Purple);
            CreateText(panelContent, "SELECTED CELL", 13, FontStyle.Bold,
                new Vector2(360, 146), new Vector2(314, 22),
                TextAnchor.MiddleLeft, Purple);
            CreateText(panelContent,
                CellLabel(selectedGridColumn, selectedGridRow).ToUpperInvariant(),
                18, FontStyle.Bold, new Vector2(360, 111),
                new Vector2(314, 30), TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                "minimum   " + matrixMinimums[selectedIndex].ToString("0.##") +
                "\nmean       " + matrixMeans[selectedIndex].ToString("0.##") +
                "\nmaximum   " + matrixMaximums[selectedIndex].ToString("0.##"),
                15, FontStyle.Bold, new Vector2(360, 47),
                new Vector2(314, 86), TextAnchor.UpperLeft, Ink);
            CreateText(panelContent,
                facetCellStale[selectedIndex] ? "STALE / RE-MATERIALIZE" :
                facetCellBoundarySuspect[selectedIndex] ? "BOUNDARY SUSPECT" :
                facetCellInspected[selectedIndex] ? "BOUNDARY VERIFIED" :
                DigestTaskTag(selectedIndex, minimumIndex, maximumIndex, widestIndex),
                12, FontStyle.Bold, new Vector2(360, -22),
                new Vector2(314, 22), TextAnchor.MiddleLeft,
                DigestTaskColor(selectedIndex, minimumIndex, maximumIndex,
                    widestIndex));
            CreateButton(panelContent, "GROUND SELECTED",
                new Vector2(360, -55), new Vector2(314, 42), Green,
                () =>
                {
                    gridCellSelected = true;
                    SelectS4DGridCell(selectedGridColumn, selectedGridRow);
                });

            CreatePanelCard(panelContent, new Vector2(360, -132),
                new Vector2(360, 94), Amber);
            CreateText(panelContent, ActiveDigestHeadline(), 11,
                FontStyle.Bold, new Vector2(360, -105),
                new Vector2(314, 20), TextAnchor.MiddleLeft,
                currentDigest != null ? Green :
                digestRunning ? Cyan : Amber);
            CreateText(panelContent,
                ActiveDigestSummary(minimumIndex, maximumIndex, widestIndex),
                10, FontStyle.Normal, new Vector2(360, -142),
                new Vector2(314, 52), TextAnchor.UpperLeft, Ink);

            CreateButton(panelContent, "BACK TO GRID", new Vector2(-315, -207),
                new Vector2(260, 46), Cyan, ReturnToFacetGrid);
            CreateButton(panelContent, "SLABTRAIL", new Vector2(-30, -207),
                new Vector2(260, 46), Purple, ToggleTrailPanel);
            CreateButton(panelContent, "GROUND", new Vector2(255, -207),
                new Vector2(260, 46), Card, () => Navigate(Stage.Analyze));
        }

        private string ActiveDigestHeadline()
        {
            if (currentDigest != null &&
                !string.IsNullOrWhiteSpace(currentDigest.headline))
                return currentDigest.headline + "  /  EVIDENCE SNAPSHOT";
            if (digestRunning)
                return "GENERATING GRID DIGEST...";
            if (!string.IsNullOrWhiteSpace(digestError))
                return "DETERMINISTIC FALLBACK  /  DIGEST SERVICE ERROR";
            return "DETERMINISTIC GRID COMPARISON";
        }

        private string ActiveDigestSummary(int minimumIndex, int maximumIndex,
            int widestIndex)
        {
            if (currentDigest != null &&
                !string.IsNullOrWhiteSpace(currentDigest.summary))
                return HumanizeDigestCellIds(currentDigest.summary);
            string fallback = DigestComparativeSummary(minimumIndex,
                maximumIndex, widestIndex);
            if (digestRunning)
                return fallback + "\nSnapshot statistics remain visible while the " +
                    "asynchronous Digest is prepared.";
            if (!string.IsNullOrWhiteSpace(digestError))
                return fallback + "\nThe comparison remains evidence-only.";
            return fallback;
        }

        private string HumanizeDigestCellIds(string value)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                activeTimeBuckets == null || activeDepthBuckets == null)
                return value;
            string result = value;
            for (int time = 0; time < activeTimeBuckets.Length; time++)
            {
                for (int depth = 0; depth < activeDepthBuckets.Length; depth++)
                {
                    string cellId = activeTimeBuckets[time].id + "__" +
                        activeDepthBuckets[depth].id;
                    string label = activeTimeBuckets[time].label + " / " +
                        activeDepthBuckets[depth].label;
                    result = result.Replace(cellId, label);
                }
            }
            return result;
        }

        private void SelectDigestCell(int column, int row)
        {
            selectedGridColumn = Mathf.Clamp(column, 0,
                Mathf.Max(0, activeGridColumns - 1));
            selectedGridRow = Mathf.Clamp(row, 0,
                Mathf.Max(0, activeGridRows - 1));
            gridCellSelected = true;
            int sourceIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            selectedCellPinned = facetCellPinned[Mathf.Clamp(sourceIndex, 0,
                facetCellPinned.Length - 1)];
            BuildStage();
            if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
        }

        private void ChangeDigestPage(int direction)
        {
            int columnPageCount = Mathf.Max(1,
                Mathf.CeilToInt(activeGridColumns / 3.0f));
            int rowPageCount = Mathf.Max(1,
                Mathf.CeilToInt(activeGridRows / 3.0f));
            int flatPage = digestRowPage * columnPageCount +
                digestColumnPage;
            int pageCount = columnPageCount * rowPageCount;
            flatPage = (flatPage + direction + pageCount) % pageCount;
            digestColumnPage = flatPage % columnPageCount;
            digestRowPage = flatPage / columnPageCount;
            BuildStage();
        }

        private void FocusDigestPageOnSelection()
        {
            digestColumnPage = Mathf.Max(0, selectedGridColumn / 3);
            digestRowPage = Mathf.Max(0, selectedGridRow / 3);
        }

        private void FindDigestExtremes(out int minimumIndex,
            out int maximumIndex, out int widestIndex)
        {
            minimumIndex = 0;
            maximumIndex = 0;
            widestIndex = 0;
            float widestRange = float.MinValue;
            int timeCount = Mathf.Max(1,
                activeTimeBuckets != null ? activeTimeBuckets.Length : 3);
            int depthCount = Mathf.Max(1,
                activeDepthBuckets != null ? activeDepthBuckets.Length : 3);
            int activeCellCount = Mathf.Clamp(timeCount * depthCount, 1,
                matrixMeans.Length);
            for (int index = 0; index < activeCellCount; index++)
            {
                if (matrixMeans[index] < matrixMeans[minimumIndex])
                    minimumIndex = index;
                if (matrixMeans[index] > matrixMeans[maximumIndex])
                    maximumIndex = index;
                float range = matrixMaximums[index] - matrixMinimums[index];
                if (range > widestRange)
                {
                    widestRange = range;
                    widestIndex = index;
                }
            }
        }

        private string DigestTaskTag(int sourceIndex, int minimumIndex,
            int maximumIndex, int widestIndex)
        {
            sourceIndex = Mathf.Clamp(sourceIndex, 0, facetCellStale.Length - 1);
            if (facetCellStale[sourceIndex])
                return "STALE";
            if (facetCellBoundarySuspect[sourceIndex])
                return "SUSPECT";
            if (facetCellInspected[sourceIndex])
                return "VERIFIED";
            string task = (intentTask ?? string.Empty).ToLowerInvariant();
            if (task.Contains("anomal") && sourceIndex == widestIndex)
                return "ANOMALY";
            if (task.Contains("range"))
            {
                if (sourceIndex == maximumIndex)
                    return "HIGHEST";
                if (sourceIndex == minimumIndex)
                    return "LOWEST";
            }
            return sourceIndex == maximumIndex ? "HIGH" :
                sourceIndex == minimumIndex ? "LOW" : "COMPARED";
        }

        private Color DigestTaskColor(int sourceIndex, int minimumIndex,
            int maximumIndex, int widestIndex)
        {
            sourceIndex = Mathf.Clamp(sourceIndex, 0, facetCellStale.Length - 1);
            if (facetCellStale[sourceIndex] ||
                facetCellBoundarySuspect[sourceIndex])
                return Amber;
            if (facetCellInspected[sourceIndex])
                return Green;
            string task = (intentTask ?? string.Empty).ToLowerInvariant();
            if (task.Contains("anomal") && sourceIndex == widestIndex)
                return Purple;
            if (sourceIndex == maximumIndex)
                return TimeColor;
            if (sourceIndex == minimumIndex)
                return DepthColor;
            return Card;
        }

        private string DigestComparativeSummary(int minimumIndex,
            int maximumIndex, int widestIndex)
        {
            return "Highest mean: " + DigestSourceCellLabel(maximumIndex) +
                "; lowest: " + DigestSourceCellLabel(minimumIndex) + ".\n" +
                "Widest range: " + DigestSourceCellLabel(widestIndex) +
                "; all cells use the same scale.";
        }

        private string DigestSourceCellLabel(int sourceIndex)
        {
            int sourceColumns = Mathf.Max(1,
                activeTimeBuckets != null ? activeTimeBuckets.Length : 3);
            int timeIndex = Mathf.Clamp(sourceIndex % sourceColumns, 0, 2);
            int depthIndex = Mathf.Clamp(sourceIndex / sourceColumns, 0, 2);
            int column = activeGridTransposed ? depthIndex : timeIndex;
            int row = activeGridTransposed ? timeIndex : depthIndex;
            return CellLabel(column, row);
        }

        private void CreatePanelCard(RectTransform parent, Vector2 position, Vector2 size, Color accent)
        {
            GameObject cardObject = new GameObject("Panel card", typeof(RectTransform));
            cardObject.transform.SetParent(parent, false);
            RectTransform card = cardObject.GetComponent<RectTransform>();
            card.sizeDelta = size;
            card.anchoredPosition = position;
            Image background = cardObject.AddComponent<Image>();
            background.sprite = RoundedUiSprite();
            background.type = Image.Type.Sliced;
            background.color = Color.Lerp(Card,
                new Color(accent.r * 0.25f, accent.g * 0.25f, accent.b * 0.25f, 1.0f), 0.18f);
            background.raycastTarget = false;
            Shadow shadow = cardObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.38f);
            shadow.effectDistance = new Vector2(4.0f, -5.0f);
            Outline outline = cardObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.28f);
            outline.effectDistance = new Vector2(1, -1);

            GameObject railObject = new GameObject("Card accent rail", typeof(RectTransform));
            railObject.transform.SetParent(card, false);
            RectTransform rail = railObject.GetComponent<RectTransform>();
            rail.anchorMin = new Vector2(0, 0);
            rail.anchorMax = new Vector2(0, 1);
            rail.pivot = new Vector2(0, 0.5f);
            rail.anchoredPosition = new Vector2(0, 0);
            rail.sizeDelta = new Vector2(5, -4);
            Image railImage = railObject.AddComponent<Image>();
            railImage.color = new Color(accent.r, accent.g, accent.b, 0.86f);
            railImage.raycastTarget = false;

            GameObject sheenObject = new GameObject("Card top sheen", typeof(RectTransform));
            sheenObject.transform.SetParent(card, false);
            RectTransform sheen = sheenObject.GetComponent<RectTransform>();
            sheen.anchorMin = new Vector2(0, 1);
            sheen.anchorMax = new Vector2(1, 1);
            sheen.pivot = new Vector2(0.5f, 1);
            sheen.anchoredPosition = new Vector2(0, -1);
            sheen.sizeDelta = new Vector2(-8, 2);
            Image sheenImage = sheenObject.AddComponent<Image>();
            sheenImage.color = new Color(accent.r, accent.g, accent.b, 0.24f);
            sheenImage.raycastTarget = false;
        }

        private void CreateDimensionRow(int index, string name, string summary, Color color, float y)
        {
            CreatePanelCard(panelContent, new Vector2(0, y), new Vector2(1010, 48), color);
            CreateText(panelContent, name, 15, FontStyle.Bold,
                new Vector2(-420, y), new Vector2(170, 28), TextAnchor.MiddleLeft, color);
            CreateButton(panelContent, RoleLabel(roles[index]),
                new Vector2(-210, y), new Vector2(180, 36),
                RoleColor(roles[index], color), () => CycleDimensionRole(index));
            CreateText(panelContent, summary, 13, FontStyle.Bold,
                new Vector2(88, y), new Vector2(390, 28), TextAnchor.MiddleLeft,
                roles[index] == DimensionRole.Mapped ? color : Ink);
            CreateText(panelContent,
                roles[index] == DimensionRole.Fixed ? "LOCKED" :
                roles[index] == DimensionRole.Faceted ? "GRID AXIS" : "PANEL AXIS",
                12, FontStyle.Bold, new Vector2(402, y), new Vector2(130, 24),
                TextAnchor.MiddleRight, Muted);
        }

        private static string RoleLabel(DimensionRole role)
        {
            return role == DimensionRole.Fixed ? "FIXED" :
                role == DimensionRole.Faceted ? "FACETED" : "MAPPED";
        }

        private static Color RoleColor(DimensionRole role, Color dimensionColor)
        {
            return role == DimensionRole.Fixed
                ? new Color(dimensionColor.r * 0.45f, dimensionColor.g * 0.45f,
                    dimensionColor.b * 0.45f, 1.0f)
                : role == DimensionRole.Faceted ? dimensionColor :
                new Color(dimensionColor.r, dimensionColor.g, dimensionColor.b, 0.72f);
        }

        private void CycleDimensionRole(int index)
        {
            if (index < 0 || index >= roles.Length || jobRunning)
                return;
            int next = ((int)roles[index] + 1) % 3;
            if (index == 3 && next == (int)DimensionRole.Mapped)
                next = (int)DimensionRole.Fixed;
            roles[index] = (DimensionRole)next;
            slabPreviewBuilt = false;
            intentConfigured = false;
            if (slabPreviewCanvas != null)
                slabPreviewCanvas.gameObject.SetActive(false);
            if (intentCanvas != null)
                intentCanvas.gameObject.SetActive(false);
            UpdateAnalysisAxisLabels();
            SetStatus("Role changed. Generate the Slab Frame again before Full Matrix.");
            BuildStage();
        }

        private void PreviewSlab()
        {
            if (!authorBoundaryConfirmed ||
                authoredTimeBuckets == null || authoredDepthBuckets == null)
            {
                SetStatus(
                    "Generate blocked: save the Author Boundary Time and Depth buckets first.");
                OpenInitialAuthorBoundary();
                return;
            }
            if (!HasResolvedDatasetManifest())
            {
                SetStatus(datasetManifestResolving
                    ? "Waiting for the S4D service to match this RAW series to a validated manifest."
                    : "Generate blocked: " + datasetManifestError);
                return;
            }
            int mappedCount = 0;
            int facetedCount = 0;
            for (int i = 0; i < roles.Length; i++)
            {
                if (roles[i] == DimensionRole.Mapped)
                    mappedCount++;
                if (roles[i] == DimensionRole.Faceted)
                    facetedCount++;
            }
            if (mappedCount == 0)
            {
                SetStatus("Generate blocked: at least one dimension must be Mapped.");
                return;
            }
            if (mappedCount > 2 || facetedCount > 3)
            {
                SetStatus("Generate blocked: the first version supports <=2 Mapped and <=3 Faceted dimensions.");
                return;
            }
            if (roles[2] == DimensionRole.Mapped &&
                (roles[0] == DimensionRole.Mapped || roles[1] == DimensionRole.Mapped))
            {
                SetStatus("Generate blocked: Horizontal Mapped occupies the full XY panel and cannot share it with Time/Depth.");
                return;
            }
            int selectedTimeCount = CountSelectedTicks(selectedTimeTicks);
            int selectedDepthCount = CountSelectedTicks(selectedDepthTicks);
            int expectedTimeCount = DraftBucketCount(0);
            int expectedDepthCount = DraftBucketCount(1);
            if ((draftOperation == DraftOperation.None ||
                  draftOperation == DraftOperation.Pivot) &&
                ((roles[0] == DimensionRole.Faceted &&
                    selectedTimeCount != expectedTimeCount) ||
                 (roles[1] == DimensionRole.Faceted &&
                    selectedDepthCount != expectedDepthCount)))
            {
                SetStatus("Select every active tick-block on each Faceted dimension before generating the comparison.");
                return;
            }
            if (draftOperation == DraftOperation.Drill &&
                ((roles[0] != DimensionRole.Faceted || selectedTimeCount == 0) &&
                 (roles[1] != DimensionRole.Faceted || selectedDepthCount == 0)))
            {
                SetStatus("Drill needs one or more parent tick-blocks on one Faceted dimension.");
                return;
            }
            if (draftOperation == DraftOperation.RollUp &&
                !((draftTargetDimension == 0 &&
                    roles[0] == DimensionRole.Faceted &&
                    RollupGroupsAreValid(timeRollupGroups,
                        expectedTimeCount)) ||
                  (draftTargetDimension == 1 &&
                    roles[1] == DimensionRole.Faceted &&
                    RollupGroupsAreValid(depthRollupGroups,
                        expectedDepthCount))))
            {
                SetStatus("Every Roll-up group needs two or more adjacent tick-blocks.");
                return;
            }
            gridCellSelected = false;
            selectedCellPinned = false;
            activeGridTransposed = draftOperation != DraftOperation.None
                ? pivotTransposed
                : currentAnalysisNode != null && currentAnalysisNode.gridTransposed;
            activeGridColumns = 3;
            activeGridRows = 3;
            slabPreviewBuilt = true;
            BuildMatrixTextures();
            BuildMatrixBucketSelections();
            if (slabPreviewCanvas != null)
            {
                slabPreviewCanvas.transform.localPosition = SlabPreviewDockPosition;
                slabPreviewCanvas.gameObject.SetActive(true);
                BuildSlabPreviewPanel();
            }
            if (matrixPreviewAtlas != null)
                Destroy(matrixPreviewAtlas);
            matrixPreviewAtlas = null;
            jobRunning = true;
            SetStatus("Computing nine interval-mean previews on the S4D service...");
            s4dClient = new VolumeSTCubeS4DAnalysisClient(s4dUrl, 300, 1.0f);
            StartCoroutine(s4dClient.PreviewAtlas(
                BuildS4DGridRequest(), OnAggregatePreviewComplete));
            BuildStage();
        }

        private void OnAggregatePreviewComplete(Texture2D atlas, string error)
        {
            jobRunning = false;
            if (atlas == null)
            {
                SetStatus(string.IsNullOrWhiteSpace(error)
                    ? "Aggregate preview returned no image."
                    : error);
            }
            else
            {
                matrixPreviewAtlas = atlas;
                SetStatus(
                    "Preview ready: interval mean, missing values excluded, shared scale across all nine cells.");
            }
            if (slabPreviewCanvas != null && slabPreviewCanvas.gameObject.activeSelf)
                BuildSlabPreviewPanel();
            BuildStage();
        }

        private static int CountSelectedTicks(bool[] ticks)
        {
            int count = 0;
            if (ticks == null)
                return count;
            for (int i = 0; i < ticks.Length; i++)
                if (ticks[i])
                    count++;
            return count;
        }

        private static bool RollupGroupsAreValid(int[] groups, int count)
        {
            if (groups == null || count <= 0)
                return false;
            bool foundGroup = false;
            for (int group = 1; group <= 3; group++)
            {
                int first = -1;
                int last = -1;
                int groupCount = 0;
                for (int index = 0; index < count && index < groups.Length;
                    index++)
                {
                    if (groups[index] != group)
                        continue;
                    if (first < 0)
                        first = index;
                    last = index;
                    groupCount++;
                }
                if (groupCount == 0)
                    continue;
                foundGroup = true;
                if (groupCount < 2 || last - first + 1 != groupCount)
                    return false;
            }
            return foundGroup;
        }

        private void BuildDraftTickBlockControls()
        {
            bool drill = draftOperation == DraftOperation.Drill;
            Color accent = drill ? TimeColor : Green;
            CreatePanelCard(panelContent, new Vector2(0, -91),
                new Vector2(1010, 150), accent);
            CreateText(panelContent,
                drill ? "SELECT ONE OR MORE PARENT TICK-BLOCKS" :
                    "ASSIGN ADJACENT BLOCKS TO ROLL-UP GROUPS",
                13, FontStyle.Bold, new Vector2(-310, -39),
                new Vector2(390, 22),
                TextAnchor.MiddleLeft, accent);
            CreateButton(panelContent, "TIME", new Vector2(185, -39),
                new Vector2(150, 28),
                draftTargetDimension == 0 ? TimeColor : Card,
                () => SetDraftTargetDimension(0));
            CreateButton(panelContent, "DEPTH", new Vector2(355, -39),
                new Vector2(150, 28),
                draftTargetDimension == 1 ? DepthColor : Card,
                () => SetDraftTargetDimension(1));
            CreateTrackPreview(panelContent, new Vector2(0, -83),
                draftTargetDimension);
            if (drill)
            {
                CreateText(panelContent,
                    "Selected parents expand into three children each; unselected buckets remain unchanged.",
                    10, FontStyle.Normal, new Vector2(0, -132),
                    new Vector2(930, 20), TextAnchor.MiddleCenter, Muted);
            }
            else
            {
                CreateText(panelContent, "ACTIVE GROUP", 10, FontStyle.Bold,
                    new Vector2(-330, -132), new Vector2(150, 20),
                    TextAnchor.MiddleLeft, Muted);
                CreateButton(panelContent, "GROUP 1", new Vector2(-105, -132),
                    new Vector2(130, 26),
                    activeRollupGroup == 1 ? Green : Card,
                    () => SelectRollupGroup(1));
                CreateButton(panelContent, "GROUP 2", new Vector2(45, -132),
                    new Vector2(130, 26),
                    activeRollupGroup == 2 ? Purple : Card,
                    () => SelectRollupGroup(2));
                CreateButton(panelContent, "GROUP 3", new Vector2(195, -132),
                    new Vector2(130, 26),
                    activeRollupGroup == 3 ? Amber : Card,
                    () => SelectRollupGroup(3));
                CreateButton(panelContent, "ERASE", new Vector2(345, -132),
                    new Vector2(130, 26),
                    activeRollupGroup == 0 ? Danger : Card,
                    () => SelectRollupGroup(0));
            }
        }

        private void CreateTrackPreview(RectTransform parent, Vector2 position,
            int dimension)
        {
            S4DIndexBucketRequest[] buckets = DraftSourceBuckets(dimension);
            int count = DraftBucketCount(dimension);
            float width = Mathf.Min(104, 900.0f / count - 6);
            float step = width + 6;
            float start = -(count - 1) * step * 0.5f;
            bool[] selected = dimension == 0
                ? selectedTimeTicks : selectedDepthTicks;
            int[] groups = dimension == 0
                ? timeRollupGroups : depthRollupGroups;
            Color dimensionColor = dimension == 0 ? TimeColor : DepthColor;
            for (int index = 0; index < count; index++)
            {
                int tick = index;
                string label = buckets != null && index < buckets.Length &&
                    !string.IsNullOrWhiteSpace(buckets[index].label)
                        ? buckets[index].label
                        : "bucket " + (index + 1);
                Color color = draftOperation == DraftOperation.RollUp &&
                    groups[index] > 0
                        ? RollupGroupColor(groups[index])
                        : selected[index] ? dimensionColor : Card;
                string prefix = draftOperation == DraftOperation.RollUp &&
                    groups[index] > 0 ? "G" + groups[index] + "  " : string.Empty;
                CreateButton(parent, prefix + label,
                    position + new Vector2(start + index * step, 0),
                    new Vector2(width, 30), color,
                    () => ToggleDraftTick(dimension, tick));
            }
        }

        private static Color RollupGroupColor(int group)
        {
            return group == 1 ? Green : group == 2 ? Purple :
                group == 3 ? Amber : Card;
        }

        private void SelectRollupGroup(int group)
        {
            activeRollupGroup = Mathf.Clamp(group, 0, 3);
            SetStatus(activeRollupGroup == 0
                ? "Roll-up erase mode: select a tick-block to remove its group."
                : "Assign adjacent tick-blocks to Roll-up group " +
                    activeRollupGroup + ".");
            BuildStage();
        }

        private void SetDraftTargetDimension(int dimension)
        {
            if (dimension < 0 || dimension > 1 ||
                roles[dimension] != DimensionRole.Faceted)
            {
                SetStatus("Drill and Roll-up are available only on a Faceted dimension.");
                return;
            }
            if (draftTargetDimension == dimension)
                return;
            draftTargetDimension = dimension;
            ClearDraftTickSelections();
            if (draftOperation == DraftOperation.Drill)
            {
                int count = DraftBucketCount(dimension);
                (dimension == 0 ? selectedTimeTicks : selectedDepthTicks)[
                    Mathf.Clamp(count / 2, 0, MaxFacetAxisBuckets - 1)] = true;
            }
            else if (draftOperation == DraftOperation.RollUp)
            {
                int[] groups = dimension == 0
                    ? timeRollupGroups : depthRollupGroups;
                bool[] ticks = dimension == 0
                    ? selectedTimeTicks : selectedDepthTicks;
                for (int index = 0;
                    index < Mathf.Min(2, DraftBucketCount(dimension)); index++)
                {
                    groups[index] = 1;
                    ticks[index] = true;
                }
            }
            slabPreviewBuilt = false;
            intentConfigured = false;
            SetStatus((dimension == 0 ? "Time" : "Depth") +
                " selected as the operation target.");
            BuildStage();
        }

        private void CreateBucketSummaryGroup(RectTransform parent, float centerX, float centerY,
            string title, string[] labels, Color color, Action editAction)
        {
            CreatePanelCard(parent, new Vector2(centerX, centerY), new Vector2(490, 118), color);
            CreateText(parent, title, 13, FontStyle.Bold,
                new Vector2(centerX - 120, centerY + 40), new Vector2(220, 22),
                TextAnchor.MiddleLeft, color);
            CreateButton(parent, "EDIT CUTS", new Vector2(centerX + 155, centerY + 40),
                new Vector2(150, 28), new Color(color.r, color.g, color.b, 0.72f), editAction);

            for (int i = 0; i < 3; i++)
            {
                float x = centerX + (i - 1) * 150;
                CreatePanelCard(parent, new Vector2(x, centerY - 15),
                    new Vector2(136, 54),
                    new Color(color.r, color.g, color.b, 0.72f));
                CreateText(parent, labels[i], 12, FontStyle.Bold,
                    new Vector2(x, centerY - 15), new Vector2(128, 48),
                    TextAnchor.MiddleCenter, Ink);
            }
        }

        private string[] TimeBucketButtonLabels()
        {
            if (authorBoundaryConfirmed && authoredTimeBuckets != null &&
                authoredTimeBuckets.Length == 3)
                return AuthoredBucketButtonLabels(authoredTimeBuckets, true);
            int count = selectedDataset != null ? selectedDataset.TimeCount : 30;
            int firstCut = Mathf.Clamp(timeBoundaryStart, 1, Mathf.Max(1, count - 2));
            int secondCut = Mathf.Clamp(timeBoundaryEnd + 1, firstCut + 1, count - 1);
            return new[]
            {
                "BEFORE\n1-" + firstCut,
                "DURING\n" + (firstCut + 1) + "-" + secondCut,
                "AFTER\n" + (secondCut + 1) + "-" + count
            };
        }

        private string TimeRangeSummary()
        {
            if (authorBoundaryConfirmed && authoredTimeBuckets != null &&
                authoredTimeBuckets.Length == 3)
                return AuthoredBucketSummary(authoredTimeBuckets, true);
            int count = selectedDataset != null ? selectedDataset.TimeCount : 30;
            int firstCut = Mathf.Clamp(timeBoundaryStart, 1, Mathf.Max(1, count - 2));
            int secondCut = Mathf.Clamp(timeBoundaryEnd + 1, firstCut + 1, count - 1);
            return "before 1-" + firstCut + "  /  during " + (firstCut + 1) + "-" + secondCut +
                "  /  after " + (secondCut + 1) + "-" + count;
        }

        private string[] DepthBucketButtonLabels()
        {
            if (authorBoundaryConfirmed && authoredDepthBuckets != null &&
                authoredDepthBuckets.Length == 3)
                return AuthoredBucketButtonLabels(authoredDepthBuckets, false);
            int count = selectedDataset != null ? selectedDataset.DimZ : 3;
            int firstCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryLow * count),
                1, Mathf.Max(1, count - 2));
            int secondCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryHigh * count),
                firstCut + 1, count - 1);
            return new[]
            {
                "SURFACE\n0-" + (firstCut - 1),
                "MIDDLE\n" + firstCut + "-" + (secondCut - 1),
                "DEEP\n" + secondCut + "-" + (count - 1)
            };
        }

        private string DepthRangeSummary()
        {
            if (authorBoundaryConfirmed && authoredDepthBuckets != null &&
                authoredDepthBuckets.Length == 3)
                return AuthoredBucketSummary(authoredDepthBuckets, false);
            int count = selectedDataset != null ? selectedDataset.DimZ : 3;
            int firstCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryLow * count),
                1, Mathf.Max(1, count - 2));
            int secondCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryHigh * count),
                firstCut + 1, count - 1);
            return "surface 0-" + (firstCut - 1) + "  /  middle " + firstCut + "-" +
                (secondCut - 1) + "  /  deep " + secondCut + "-" + (count - 1);
        }

        private static string[] AuthoredBucketButtonLabels(
            S4DIndexBucketRequest[] buckets, bool oneBased)
        {
            string[] labels = new string[buckets.Length];
            for (int index = 0; index < buckets.Length; index++)
            {
                S4DIndexBucketRequest bucket = buckets[index];
                int first = bucket.indices != null && bucket.indices.Length > 0
                    ? bucket.indices[0]
                    : 0;
                int last = bucket.indices != null && bucket.indices.Length > 0
                    ? bucket.indices[bucket.indices.Length - 1]
                    : first;
                if (oneBased)
                {
                    first++;
                    last++;
                }
                labels[index] = bucket.label.ToUpperInvariant() +
                    "\n" + first + "-" + last;
            }
            return labels;
        }

        private static string AuthoredBucketSummary(
            S4DIndexBucketRequest[] buckets, bool oneBased)
        {
            string[] labels = AuthoredBucketButtonLabels(buckets, oneBased);
            for (int index = 0; index < labels.Length; index++)
                labels[index] = labels[index].Replace("\n", " ").ToLowerInvariant();
            return string.Join("  /  ", labels);
        }

        private void OpenBoundaryFromSlab(BoundaryDimension dimension)
        {
            if (boundaryCanvas == null)
                return;
            initialBoundarySetupActive = false;
            BeginBoundaryEditSession(dimension);
            SetStatus(dimension == BoundaryDimension.Time
                ? "Place CUT A and CUT B. They divide time into Before, During, and After."
                : "Place LOWER and UPPER. They divide depth into Surface, Middle, and Deep.");
        }

        private void ToggleDraftTick(int dimension, int tick)
        {
            if (tick < 0 || tick >= DraftBucketCount(dimension) ||
                dimension != draftTargetDimension)
                return;
            bool[] ticks = dimension == 0 ? selectedTimeTicks : selectedDepthTicks;
            bool[] otherTicks = dimension == 0 ? selectedDepthTicks : selectedTimeTicks;
            SetAllTicks(otherTicks, false);
            if (draftOperation == DraftOperation.RollUp)
            {
                int[] groups = dimension == 0
                    ? timeRollupGroups : depthRollupGroups;
                groups[tick] = groups[tick] == activeRollupGroup
                    ? 0 : activeRollupGroup;
                ticks[tick] = groups[tick] > 0;
            }
            else
            {
                ticks[tick] = !ticks[tick];
            }
            slabPreviewBuilt = false;
            intentConfigured = false;
            if (slabPreviewCanvas != null)
                slabPreviewCanvas.gameObject.SetActive(false);
            if (intentCanvas != null)
                intentCanvas.gameObject.SetActive(false);
            string operation = draftOperation == DraftOperation.Drill ? "drill" :
                draftOperation == DraftOperation.RollUp ? "roll-up" : "selection";
            string groupSuffix = draftOperation == DraftOperation.RollUp &&
                ticks[tick] ? " group " +
                    (dimension == 0 ? timeRollupGroups[tick] :
                        depthRollupGroups[tick]) : string.Empty;
            SetStatus((ticks[tick] ? "Added to " : "Removed from ") + operation +
                groupSuffix + ": " + (dimension == 0 ? "Time" : "Depth") +
                " tick " + (tick + 1) + ".");
            BuildStage();
        }

        private string IntentDisplayLabel()
        {
            if (!intentConfigured)
                return "WAITING FOR MATPLOTAGENT INTENT";
            return intentMode.Replace("CHARACTERIZE ", string.Empty)
                .Replace("DETERMINE ", string.Empty);
        }

        private void CreateFacetPreviewCells(RectTransform parent, Vector2 position,
            Vector2 size, bool showProgress)
        {
            string[] timeLabels = { "BEFORE", "DURING", "AFTER" };
            string[] depthLabels = { "SURFACE", "MIDDLE", "DEEP" };
            float cellWidth = size.x / 3.0f;
            float cellHeight = size.y / 3.0f;

            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    int timeIndex = activeGridTransposed ? row : column;
                    int depthIndex = activeGridTransposed ? column : row;
                    int index = depthIndex * 3 + timeIndex;
                    bool ready = showProgress && progress >= (index + 1) / 9.0f;
                    bool selected = gridCellSelected &&
                        selectedGridColumn == column && selectedGridRow == row;
                    int cellSourceIndex = SourceCellIndex(column, row);
                    bool pinned = facetCellPinned[Mathf.Clamp(
                        cellSourceIndex, 0, facetCellPinned.Length - 1)];
                    Color accent = selected
                        ? (selectedCellPinned ? Amber : Green)
                        : pinned ? Amber
                        : showProgress
                            ? (ready ? Green : Amber)
                            : (intentConfigured ? Purple : Cyan);

                    GameObject cellObject = new GameObject(
                        depthLabels[depthIndex] + " x " + timeLabels[timeIndex] +
                            " pending panel",
                        typeof(RectTransform));
                    cellObject.layer = 5;
                    cellObject.transform.SetParent(parent, false);
                    RectTransform cell = cellObject.GetComponent<RectTransform>();
                    cell.sizeDelta = new Vector2(cellWidth - 14, cellHeight - 14);
                    cell.anchoredPosition = position + new Vector2(
                        -size.x * 0.5f + cellWidth * (column + 0.5f),
                        size.y * 0.5f - cellHeight * (row + 0.5f));
                    Image pendingBackground = cellObject.AddComponent<Image>();
                    pendingBackground.sprite = RoundedUiSprite();
                    pendingBackground.type = Image.Type.Sliced;
                    pendingBackground.color = new Color(0.015f, 0.033f, 0.050f, 1.0f);
                    Shadow pendingShadow = cellObject.AddComponent<Shadow>();
                    pendingShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.42f);
                    pendingShadow.effectDistance = new Vector2(3, -4);
                    Outline outline = cellObject.AddComponent<Outline>();
                    outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.52f);
                    outline.effectDistance = new Vector2(1.5f, -1.5f);

                    Texture2D texture = showProgress
                        ? streamingCellTextures[index]
                        : matrixTextures != null && index < matrixTextures.Length
                            ? matrixTextures[index]
                            : null;
                    if (texture != null)
                    {
                        CreateRawImage(cell, texture, new Vector2(0, -2),
                            new Vector2(cellWidth - 30, cellHeight - 58));
                    }
                    else
                    {
                        CreateText(cell, "XY SLICE\nUNAVAILABLE", 12, FontStyle.Bold,
                            new Vector2(0, -2), new Vector2(cellWidth - 30, cellHeight - 58),
                            TextAnchor.MiddleCenter, Muted);
                    }

                    CreateText(cell,
                        timeLabels[timeIndex] + "  /  " + depthLabels[depthIndex],
                        12, FontStyle.Bold, new Vector2(0, cellHeight * 0.5f - 18),
                        new Vector2(cellWidth - 30, 24), TextAnchor.MiddleLeft,
                        Color.Lerp(TimeColor, DepthColor, 0.5f));
                    CreateText(cell,
                        showProgress
                            ? (ready ? "VALIDATED" : "GENERATING")
                            : IntentDisplayLabel(),
                        10, FontStyle.Bold, new Vector2(0, -cellHeight * 0.5f + 18),
                        new Vector2(cellWidth - 30, 22), TextAnchor.MiddleLeft, accent);

                    int selectedColumn = column;
                    int selectedRow = row;
                    if (selected)
                        selectedFacetCellAnchor = cell;
                    BoxCollider collider = cellObject.AddComponent<BoxCollider>();
                    collider.isTrigger = true;
                    collider.size = new Vector3(cell.sizeDelta.x, cell.sizeDelta.y, 12);
                    cellObject.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked =
                        () => SelectFacetPreviewCell(selectedColumn, selectedRow);
                }
            }
        }

        private void CreateMaterializedFacetCells(RectTransform parent, Texture texture,
            Vector2 position, Vector2 size)
        {
            int columnCount = Mathf.Clamp(activeGridColumns, 1,
                MaxFacetAxisBuckets);
            int rowCount = Mathf.Clamp(activeGridRows, 1,
                MaxFacetAxisBuckets);
            bool layered = facetGridLayered && parent == facetGridContent;
            float cellWidth = size.x / columnCount;
            float cellHeight = layered
                ? Mathf.Min(142.0f, size.y / Mathf.Max(1, rowCount))
                : size.y / rowCount;
            int labelFontSize = columnCount > 6 ? 8 :
                columnCount > 3 ? 9 : 11;
            int stateFontSize = columnCount > 6 ? 7 :
                columnCount > 3 ? 8 : 10;

            for (int row = 0; row < rowCount; row++)
            {
                if (layered && row < facetGridPeeledLayers)
                    continue;
                for (int column = 0; column < columnCount; column++)
                {
                    int selectedColumn = column;
                    int selectedRow = row;
                    bool selected = gridCellSelected &&
                        selectedGridColumn == column && selectedGridRow == row;
                    int cellSourceIndex = SourceCellIndex(column, row);
                    bool pinned = facetCellPinned[Mathf.Clamp(
                        cellSourceIndex, 0, facetCellPinned.Length - 1)];
                    int timeIndex = DisplayTimeBucketIndex(column, row);
                    int depthIndex = DisplayDepthBucketIndex(column, row);
                    string timeLabel = ActiveBucketLabel(activeTimeBuckets, timeIndex,
                        new[] { "before", "during", "after" });
                    string depthLabel = ActiveBucketLabel(activeDepthBuckets, depthIndex,
                        new[] { "surface", "middle", "deep" });
                    GameObject cellObject = new GameObject(
                        depthLabel + " x " + timeLabel + " panel",
                        typeof(RectTransform));
                    cellObject.layer = 5;
                    cellObject.transform.SetParent(parent, false);
                    RectTransform cell = cellObject.GetComponent<RectTransform>();
                    cell.sizeDelta = new Vector2(cellWidth - 12, cellHeight - 12);
                    if (layered)
                    {
                        int visibleLayer = row - facetGridPeeledLayers;
                        float layerX = visibleLayer * 28.0f;
                        float layerY = size.y * 0.31f - visibleLayer * 142.0f;
                        cell.anchoredPosition = position + new Vector2(
                            -size.x * 0.5f + cellWidth * (column + 0.5f) + layerX,
                            layerY);
                        Vector3 local = cell.localPosition;
                        local.z = visibleLayer * 24.0f;
                        cell.localPosition = local;
                        cell.localRotation = Quaternion.Euler(7.0f, -3.0f, 0.0f);
                    }
                    else
                    {
                        cell.anchoredPosition = position + new Vector2(
                            -size.x * 0.5f + cellWidth * (column + 0.5f),
                            size.y * 0.5f - cellHeight * (row + 0.5f));
                    }
                    Image materializedBackground = cellObject.AddComponent<Image>();
                    materializedBackground.sprite = RoundedUiSprite();
                    materializedBackground.type = Image.Type.Sliced;
                    materializedBackground.color =
                        new Color(0.015f, 0.030f, 0.046f, 1.0f);
                    Shadow materializedShadow = cellObject.AddComponent<Shadow>();
                    materializedShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.46f);
                    materializedShadow.effectDistance = new Vector2(3, -4);
                    Outline outline = cellObject.AddComponent<Outline>();
                    bool stale = facetCellStale[Mathf.Clamp(
                        cellSourceIndex, 0, facetCellStale.Length - 1)];
                    bool suspect = facetCellBoundarySuspect[Mathf.Clamp(
                        cellSourceIndex, 0, facetCellBoundarySuspect.Length - 1)];
                    bool verified = facetCellInspected[Mathf.Clamp(
                        cellSourceIndex, 0, facetCellInspected.Length - 1)];
                    Color accent = stale || suspect ? Amber : verified ? Green : selected
                        ? (selectedCellPinned ? Amber : Green)
                        : pinned ? Amber : Cyan;
                    outline.effectColor = new Color(accent.r, accent.g, accent.b,
                        selected ? 0.86f : 0.44f);
                    outline.effectDistance = new Vector2(selected ? 2.5f : 1.5f,
                        selected ? -2.5f : -1.5f);

                    Texture2D streamedTexture = texture == null &&
                        cellSourceIndex >= 0 &&
                        cellSourceIndex < streamingCellTextures.Length
                            ? streamingCellTextures[cellSourceIndex]
                            : null;
                    if (texture != null || streamedTexture != null)
                    {
                        GameObject imageObject = new GameObject(
                            "Cell chart", typeof(RectTransform));
                        imageObject.transform.SetParent(cell, false);
                        RectTransform imageRect =
                            imageObject.GetComponent<RectTransform>();
                        imageRect.sizeDelta = new Vector2(
                            Mathf.Max(28, cellWidth - 20),
                            Mathf.Max(24, cellHeight - 55));
                        imageRect.anchoredPosition = new Vector2(0, 3);
                        RawImage image = imageObject.AddComponent<RawImage>();
                        image.texture = texture != null ? texture : streamedTexture;
                        image.color = Color.white;
                        image.raycastTarget = false;
                        if (texture != null)
                        {
                            int sourceColumns = Mathf.Max(1,
                                activeTimeBuckets != null
                                    ? activeTimeBuckets.Length : 3);
                            int sourceRows = Mathf.Max(1,
                                activeDepthBuckets != null
                                    ? activeDepthBuckets.Length : 3);
                            image.uvRect = new Rect(
                                timeIndex / (float)sourceColumns,
                                (sourceRows - 1 - depthIndex) /
                                    (float)sourceRows,
                                1.0f / sourceColumns,
                                1.0f / sourceRows);
                        }
                    }
                    else
                    {
                        CreateText(cell, jobRunning
                                ? "MATPLOTAGENT\nCOMPUTING"
                                : "PANEL\nUNAVAILABLE",
                            stateFontSize, FontStyle.Bold, new Vector2(0, 3),
                            new Vector2(Mathf.Max(30, cellWidth - 16),
                                Mathf.Max(24, cellHeight - 55)),
                            TextAnchor.MiddleCenter,
                            jobRunning ? Amber : Muted);
                    }

                    CreateText(cell, depthLabel + "  x  " + timeLabel,
                        labelFontSize, FontStyle.Bold,
                        new Vector2(0, cellHeight * 0.5f - 14),
                        new Vector2(Mathf.Max(30, cellWidth - 16), 20),
                        TextAnchor.MiddleLeft,
                        Color.Lerp(TimeColor, DepthColor, 0.5f));
                    CreateText(cell,
                        texture == null && streamedTexture == null && jobRunning
                            ? "GENERATING" :
                        stale ? "STALE / RE-MATERIALIZE" :
                        suspect ? "BOUNDARY SUSPECT" :
                        verified ? "BOUNDARY VERIFIED" :
                        selected ? "SELECTED" :
                        pinned ? "PINNED" :
                        "CLICK TO INSPECT",
                        stateFontSize, FontStyle.Bold,
                        new Vector2(0, -cellHeight * 0.5f + 17),
                        new Vector2(Mathf.Max(30, cellWidth - 16), 20),
                        TextAnchor.MiddleCenter, accent);
                    if (selected)
                        selectedFacetCellAnchor = cell;
                    BoxCollider collider = cellObject.AddComponent<BoxCollider>();
                    collider.isTrigger = true;
                    collider.size = new Vector3(cell.sizeDelta.x, cell.sizeDelta.y, 12);
                    cellObject.AddComponent<VolumeSTCubeQuestClickTarget>().Clicked =
                        () => SelectFacetPreviewCell(selectedColumn, selectedRow);
                }

                if (layered)
                {
                    int visibleLayer = row - facetGridPeeledLayers;
                    int depthIndex = activeGridTransposed ? 0 : row;
                    string layerLabel = ActiveBucketLabel(activeDepthBuckets, depthIndex,
                        new[] { "surface", "middle", "deep" });
                    CreateText(parent,
                        "Z  " + layerLabel.ToUpperInvariant() +
                        "  /  LAYER " + (row + 1),
                        11, FontStyle.Bold,
                        position + new Vector2(-size.x * 0.5f + 18 + visibleLayer * 28.0f,
                            size.y * 0.31f - visibleLayer * 142.0f),
                        new Vector2(135, 30), TextAnchor.MiddleLeft, DepthAxisColor);
                }
            }
        }

        private int DisplayTimeBucketIndex(int column, int row)
        {
            return activeGridTransposed ? row : column;
        }

        private int DisplayDepthBucketIndex(int column, int row)
        {
            return activeGridTransposed ? column : row;
        }

        private int SourceCellIndex(int column, int row)
        {
            int sourceColumns = Mathf.Max(1,
                activeTimeBuckets != null ? activeTimeBuckets.Length : 3);
            int timeIndex = Mathf.Clamp(DisplayTimeBucketIndex(column, row), 0, sourceColumns - 1);
            int sourceRows = Mathf.Max(1,
                activeDepthBuckets != null ? activeDepthBuckets.Length : 3);
            int depthIndex = Mathf.Clamp(DisplayDepthBucketIndex(column, row), 0, sourceRows - 1);
            return Mathf.Clamp(depthIndex * sourceColumns + timeIndex, 0,
                matrixMinimums.Length - 1);
        }

        private static string ActiveBucketLabel(
            S4DIndexBucketRequest[] buckets, int index, string[] fallback)
        {
            if (buckets != null && index >= 0 && index < buckets.Length &&
                !string.IsNullOrWhiteSpace(buckets[index].label))
                return buckets[index].label;
            return index >= 0 && index < fallback.Length ? fallback[index] : "bucket";
        }

        private void CreateWireGrid(RectTransform parent, Vector2 position, Vector2 size,
            int columns, int rows, Color color)
        {
            float cellWidth = size.x / columns;
            float cellHeight = size.y / rows;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    GameObject cellObject = new GameObject("Placement cell", typeof(RectTransform));
                    cellObject.transform.SetParent(parent, false);
                    RectTransform cell = cellObject.GetComponent<RectTransform>();
                    cell.sizeDelta = new Vector2(cellWidth - 10, cellHeight - 10);
                    cell.anchoredPosition = position + new Vector2(
                        -size.x * 0.5f + cellWidth * (column + 0.5f),
                        size.y * 0.5f - cellHeight * (row + 0.5f));
                    Image cellImage = cellObject.AddComponent<Image>();
                    cellImage.color = Color.Lerp(Panel,
                        new Color(color.r * 0.22f, color.g * 0.22f,
                            color.b * 0.22f, 1.0f), 0.34f);
                    cellImage.raycastTarget = false;
                    Shadow shadow = cellObject.AddComponent<Shadow>();
                    shadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.38f);
                    shadow.effectDistance = new Vector2(3, -4);
                    Outline outline = cellObject.AddComponent<Outline>();
                    outline.effectColor = new Color(color.r, color.g, color.b, 0.50f);
                    outline.effectDistance = new Vector2(1.5f, -1.5f);

                    GameObject corner = new GameObject("Cell corner accent",
                        typeof(RectTransform));
                    corner.transform.SetParent(cell, false);
                    RectTransform cornerRect = corner.GetComponent<RectTransform>();
                    cornerRect.anchorMin = new Vector2(0, 1);
                    cornerRect.anchorMax = new Vector2(0, 1);
                    cornerRect.pivot = new Vector2(0, 1);
                    cornerRect.anchoredPosition = new Vector2(0, 0);
                    cornerRect.sizeDelta = new Vector2(38, 4);
                    Image cornerImage = corner.AddComponent<Image>();
                    cornerImage.color = new Color(color.r, color.g, color.b, 0.90f);
                    cornerImage.raycastTarget = false;
                }
            }
        }

        private string DraftInstruction()
        {
            switch (draftOperation)
            {
                case DraftOperation.Pivot:
                    return "Copied from the current analysis. Change roles or fixed buckets, then preview and submit.";
                case DraftOperation.Drill:
                    return "Copied from the current analysis. Select one or more parent buckets to expand into an explicit child comparison.";
                case DraftOperation.RollUp:
                    return "Copied from the current analysis. Group adjacent faceted tick-blocks into coarser buckets.";
                default:
                    return string.Empty;
            }
        }

        private void BuildPivotAxisControls()
        {
            CreatePanelCard(panelContent, new Vector2(0, -91), new Vector2(1010, 126), Purple);
            CreateText(panelContent, "CHOOSE COMPARISON ORIENTATION", 13, FontStyle.Bold,
                new Vector2(-315, -52), new Vector2(390, 22),
                TextAnchor.MiddleLeft, Purple);
            CreateText(panelContent,
                "Pivot copies the current Slab. It changes only the Grid axes; the source snapshot remains in SlabTrail.",
                12, FontStyle.Normal, new Vector2(0, -77), new Vector2(940, 22),
                TextAnchor.MiddleLeft, Muted);
            CreateButton(panelContent, "TIME COLUMNS  /  DEPTH ROWS",
                new Vector2(-245, -117), new Vector2(450, 40),
                pivotTransposed ? Card : TimeColor, () => SetPivotOrientation(false));
            CreateButton(panelContent, "DEPTH COLUMNS  /  TIME ROWS",
                new Vector2(245, -117), new Vector2(450, 40),
                pivotTransposed ? Purple : Card, () => SetPivotOrientation(true));
        }

        private void SetPivotOrientation(bool transposed)
        {
            if (draftOperation != DraftOperation.Pivot || pivotTransposed == transposed)
                return;
            pivotTransposed = transposed;
            slabPreviewBuilt = false;
            intentConfigured = false;
            SetStatus(transposed
                ? "Pivot draft set to Depth columns x Time rows."
                : "Pivot draft set to Time columns x Depth rows.");
            BuildStage();
        }

        private void BeginDraft(DraftOperation operation)
        {
            if (selectedDataset == null)
            {
                SetStatus("Choose a dataset before creating an analysis draft.");
                return;
            }
            if (draftOperation == operation && stage == Stage.Slab)
                return;
            draftSourceNodeId = currentAnalysisNode != null
                ? currentAnalysisNode.nodeId
                : string.Empty;
            draftOperation = operation;
            pivotTransposed = operation == DraftOperation.Pivot
                ? currentAnalysisNode == null || !currentAnalysisNode.gridTransposed
                : currentAnalysisNode != null && currentAnalysisNode.gridTransposed;
            slabPreviewBuilt = operation != DraftOperation.Pivot;
            ClearDraftTickSelections();
            draftTargetDimension = roles[0] == DimensionRole.Faceted
                ? 0 : 1;
            if (operation == DraftOperation.Pivot)
            {
                ResetSelectedTicksToActiveBuckets();
            }
            else if (operation == DraftOperation.Drill)
            {
                int count = DraftBucketCount(draftTargetDimension);
                (draftTargetDimension == 0
                    ? selectedTimeTicks
                    : selectedDepthTicks)[Mathf.Clamp(count / 2, 0,
                        MaxFacetAxisBuckets - 1)] = true;
            }
            else if (operation == DraftOperation.RollUp)
            {
                int[] groups = draftTargetDimension == 0
                    ? timeRollupGroups : depthRollupGroups;
                bool[] ticks = draftTargetDimension == 0
                    ? selectedTimeTicks : selectedDepthTicks;
                int count = DraftBucketCount(draftTargetDimension);
                for (int index = 0; index < Mathf.Min(2, count); index++)
                {
                    groups[index] = 1;
                    ticks[index] = true;
                }
            }
            stage = Stage.Slab;
            ShowPrimaryTool(panelCanvas);
            SetStatus(operation + " draft created. Cancel leaves no AnalysisNode or Grid.");
            BuildStage();
        }

        private static void SetAllTicks(bool[] ticks, bool value)
        {
            if (ticks == null)
                return;
            for (int index = 0; index < ticks.Length; index++)
                ticks[index] = value;
        }

        private void ClearDraftTickSelections()
        {
            Array.Clear(selectedTimeTicks, 0, selectedTimeTicks.Length);
            Array.Clear(selectedDepthTicks, 0, selectedDepthTicks.Length);
            Array.Clear(timeRollupGroups, 0, timeRollupGroups.Length);
            Array.Clear(depthRollupGroups, 0, depthRollupGroups.Length);
            activeRollupGroup = 1;
        }

        private void ResetSelectedTicksToActiveBuckets()
        {
            ClearDraftTickSelections();
            int timeCount = Mathf.Clamp(DraftBucketCount(0), 1,
                selectedTimeTicks.Length);
            int depthCount = Mathf.Clamp(DraftBucketCount(1), 1,
                selectedDepthTicks.Length);
            for (int index = 0; index < timeCount; index++)
                selectedTimeTicks[index] = true;
            for (int index = 0; index < depthCount; index++)
                selectedDepthTicks[index] = true;
        }

        private int DraftBucketCount(int dimension)
        {
            S4DIndexBucketRequest[] buckets = DraftSourceBuckets(dimension);
            return buckets != null && buckets.Length > 0
                ? Mathf.Min(buckets.Length, MaxFacetAxisBuckets)
                : 3;
        }

        private S4DIndexBucketRequest[] DraftSourceBuckets(int dimension)
        {
            AnalysisNodeState source = FindAnalysisNode(draftSourceNodeId) ??
                currentAnalysisNode;
            S4DIndexBucketRequest[] buckets = source != null
                ? dimension == 0 ? source.timeBuckets : source.depthBuckets
                : dimension == 0 ? activeTimeBuckets : activeDepthBuckets;
            return buckets;
        }

        private void CancelDraft()
        {
            draftOperation = DraftOperation.None;
            draftSourceNodeId = string.Empty;
            pivotTransposed = currentAnalysisNode != null &&
                currentAnalysisNode.gridTransposed;
            slabPreviewBuilt = false;
            ResetSelectedTicksToActiveBuckets();
            SetStatus("Draft cancelled. No analysis node was created.");
            BuildStage();
        }

        private void OpenIntentEditor()
        {
            if (!slabPreviewBuilt)
            {
                SetStatus("Generate the Slab Frame before adding an analysis intent.");
                return;
            }
            if (slabPreviewCanvas != null)
            {
                slabPreviewCanvas.transform.localPosition = SlabPreviewDockPosition;
                slabPreviewCanvas.gameObject.SetActive(true);
                BuildSlabPreviewPanel();
            }
            if (intentCanvas != null)
            {
                intentCanvas.transform.localPosition = IntentToolDockPosition;
                intentCanvas.gameObject.SetActive(true);
                BuildIntentPanel();
            }
            SetStatus("Intent composer opened. Changes apply to the large 3 x 3 Frame.");
        }

        private void BeginGridPlacement()
        {
            if (!slabPreviewBuilt)
            {
                SetStatus("Full Matrix is locked until the Slab Frame skeleton is generated.");
                return;
            }
            if (!intentConfigured)
            {
                if (intentResolving)
                {
                    SetStatus("Full Matrix will continue when the intent is resolved.");
                    fullMatrixPendingIntent = true;
                    return;
                }
                fullMatrixPendingIntent = true;
                SetStatus(string.IsNullOrWhiteSpace(prompt)
                    ? "Using the default distribution intent, then opening Full Matrix..."
                    : "Resolving the saved intent, then opening Full Matrix...");
                ResolveCurrentIntent();
                return;
            }
            ContinueGridPlacement();
        }

        private void ContinueGridPlacement()
        {
            placementConfirmed = false;
            stage = Stage.Matrix;
            SetStatus("Placement preview ready. Grip to adjust, trigger to confirm.");
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            if (panelCanvas != null)
                panelCanvas.gameObject.SetActive(false);
            if (slabPreviewCanvas != null)
                slabPreviewCanvas.gameObject.SetActive(false);
            if (intentCanvas != null)
                intentCanvas.gameObject.SetActive(false);
            BuildStage();
        }

        private void ConfirmGridPlacement()
        {
            placementConfirmed = true;
            SetStatus("Grid anchored. Starting immutable snapshot materialization.");
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            StartS4DGridJob();
        }

        private void CreateTransformSummary()
        {
            CreatePanelCard(panelContent, new Vector2(0, 146), new Vector2(1010, 70), Cyan);
            CreateText(panelContent,
                "Variable  " + selectedDataset.Name + "     Facets  Time x Depth     Mapped  Horizontal",
                14, FontStyle.Bold, new Vector2(0, 159), new Vector2(950, 24),
                TextAnchor.MiddleLeft, Ink);
            CreateText(panelContent,
                "Time mean  equal-frame     Depth mean  voxel     Missing  excluded     Scale  shared across Grid",
                13, FontStyle.Normal, new Vector2(0, 130), new Vector2(950, 22),
                TextAnchor.MiddleLeft, Muted);
        }

        private string MaterializationStageLabel()
        {
            if (progress < 0.08f)
                return "resolving footprints";
            if (progress < 0.3f)
                return "computing cells";
            if (progress < 0.9f)
                return "rendering shared-scale panels";
            return "validating snapshot";
        }

        private void BuildDigestCard()
        {
            CreatePanelCard(panelContent, new Vector2(400, -55), new Vector2(250, 332), Purple);
            CreateText(panelContent, "DIGEST", 18, FontStyle.Bold,
                new Vector2(400, 84), new Vector2(205, 28), TextAnchor.MiddleLeft, Purple);
            CreateText(panelContent,
                gridCellSelected
                    ? CellLabel(selectedGridColumn, selectedGridRow)
                    : "9 CELLS  /  CURRENT GRID",
                11, FontStyle.Bold,
                new Vector2(400, 58), new Vector2(205, 20), TextAnchor.MiddleLeft, Muted);
            if (gridCellSelected)
            {
                int index = SourceCellIndex(selectedGridColumn, selectedGridRow);
                int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
                int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
                CreateDigestRow("minimum", matrixMinimums[index].ToString("0.##"), 20, Cyan);
                CreateDigestRow("mean", matrixMeans[index].ToString("0.##"), -27, Green);
                CreateDigestRow("maximum", matrixMaximums[index].ToString("0.##"), -74, Amber);
                CreateText(panelContent,
                    selectedDataset.Name + "\n" +
                    selectedDataset.GetTimeLabel(matrixTimes[Mathf.Clamp(
                        timeIndex, 0, matrixTimes.Length - 1)]) +
                    "  /  z " + matrixDepths[Mathf.Clamp(
                        depthIndex, 0, matrixDepths.Length - 1)],
                    13, FontStyle.Normal, new Vector2(400, -139), new Vector2(205, 76),
                    TextAnchor.UpperLeft, Ink);
            }
            else
            {
                CreateText(panelContent,
                    "Select one bordered cell to inspect its actual range and ground it to the continuous field.",
                    13, FontStyle.Normal, new Vector2(400, -42), new Vector2(205, 124),
                    TextAnchor.UpperLeft, Ink);
            }
            CreateText(panelContent,
                gridStale ? "PREVIOUSLY INSPECTED" :
                inspected ? "BOUNDARY ACCEPTED" :
                boundarySuspect ? "BOUNDARY SUSPECT" :
                gridCellSelected ? (selectedCellPinned ? "PINNED" : "READY TO GROUND") :
                "SELECT A CELL TO GROUND",
                11, FontStyle.Bold, new Vector2(400, -145), new Vector2(205, 22),
                TextAnchor.MiddleLeft,
                gridStale ? Muted : inspected ? Green : boundarySuspect ? Amber :
                selectedCellPinned ? Amber : Cyan);
            if (gridCellSelected)
                CreateButton(panelContent, "GROUND THIS CELL",
                    new Vector2(400, -184), new Vector2(205, 38),
                    Cyan, () => SelectS4DGridCell(
                        selectedGridColumn, selectedGridRow));
        }

        private void CreateDigestRow(string title, string detail, float y, Color color)
        {
            CreateText(panelContent, title, 12, FontStyle.Bold,
                new Vector2(400, y), new Vector2(205, 20), TextAnchor.MiddleLeft, color);
            CreateText(panelContent, detail, 11, FontStyle.Normal,
                new Vector2(400, y - 18), new Vector2(205, 18), TextAnchor.MiddleLeft, Muted);
        }

        private void SetGroundMode(GroundMode mode)
        {
            groundMode = mode;
            if (mode == GroundMode.Playback)
            {
                StopGroundPlayback();
                SetGroundAggregateVisible(false);
                if (currentView != null)
                {
                    currentView.SetVisible(cubeVisible);
                    currentView.ApplyOpacity(FieldOpacity);
                }
                groundPlaybackCoroutine = StartCoroutine(PlayGroundTimeBucket());
            }
            else
            {
                StopGroundPlayback();
                RestoreGroundRepresentative();
                ApplyGroundAggregateVisual();
            }
            SetStatus(mode == GroundMode.Aggregate
                ? "Aggregate selected: the MatPlot cell is grounded on its complete T x Z footprint."
                : "Playback running: only source frames in the selected time bucket are shown.");
            RecordTrailEvent("GROUND",
                mode == GroundMode.Aggregate ? "aggregate" : "playback");
            BuildStage();
        }

        private System.Collections.IEnumerator PlayGroundTimeBucket()
        {
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            if (activeTimeBuckets == null || timeIndex < 0 ||
                timeIndex >= activeTimeBuckets.Length ||
                activeTimeBuckets[timeIndex] == null ||
                activeTimeBuckets[timeIndex].indices == null ||
                activeTimeBuckets[timeIndex].indices.Length == 0)
            {
                groundPlaybackCoroutine = null;
                yield break;
            }

            int[] frames = activeTimeBuckets[timeIndex].indices;
            int cursor = 0;
            while (groundDocked && stage == Stage.Analyze &&
                   groundMode == GroundMode.Playback)
            {
                int frame = Mathf.Clamp(frames[cursor], 0, selectedDataset.TimeCount - 1);
                selectedTime = frame;
                ApplyTimeFilter();
                RefreshSlabTexture();
                UpdateSlabVisual(false);
                RebuildTimeMarkers();
                SetStatus("Playback  " + CellLabel(selectedGridColumn, selectedGridRow) +
                    "  |  " + selectedDataset.GetTimeLabel(frame) +
                    "  (" + (cursor + 1) + "/" + frames.Length + ")");
                cursor = (cursor + 1) % frames.Length;
                yield return new WaitForSeconds(1.35f);
            }
            groundPlaybackCoroutine = null;
        }

        private void StopGroundPlayback()
        {
            if (groundPlaybackCoroutine == null)
                return;
            StopCoroutine(groundPlaybackCoroutine);
            groundPlaybackCoroutine = null;
        }

        private void RestoreGroundRepresentative()
        {
            if (selectedDataset == null)
                return;
            int timeIndex = Mathf.Clamp(
                DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow),
                0, matrixTimes.Length - 1);
            int depthIndex = Mathf.Clamp(
                DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow),
                0, matrixDepths.Length - 1);
            selectedTime = Mathf.Clamp(matrixTimes[timeIndex], 0, selectedDataset.TimeCount - 1);
            selectedZ = Mathf.Clamp(matrixDepths[depthIndex], 0, selectedDataset.DimZ - 1);
            slabNormalized = selectedDataset.DimZ > 1
                ? selectedZ / (float)(selectedDataset.DimZ - 1)
                : 0.5f;
            ApplyTimeFilter();
            UpdateSlabVisual(false);
            RebuildTimeMarkers();
        }

        private void ApplyGroundAggregateVisual()
        {
            if (groundAggregateVolume == null && !groundAggregateLoading)
                LoadGroundAggregateVolume();
            SetGroundAggregateVisible(groundAggregateVolume != null);
            if (currentView != null)
            {
                currentView.SetVisible(cubeVisible);
                currentView.ApplyOpacity(GroundContextOpacity);
            }
            SetGroundEvidenceVisuals(true);
        }

        private void LoadGroundAggregateVolume()
        {
            if (groundAggregateLoading || !gridCellSelected)
                return;
            groundAggregateSnapshotId = SelectedCellSnapshotId();
            if (string.IsNullOrWhiteSpace(groundAggregateSnapshotId))
            {
                SetStatus(
                    "Ground blocked: this Grid has no completed immutable snapshot. Re-materialize it.");
                return;
            }
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            if (activeTimeBuckets == null || activeDepthBuckets == null ||
                timeIndex < 0 || timeIndex >= activeTimeBuckets.Length ||
                depthIndex < 0 || depthIndex >= activeDepthBuckets.Length)
            {
                SetStatus("Ground blocked: selected cell footprint is unavailable.");
                return;
            }
            DestroyGroundAggregateVolume();
            groundAggregateLoading = true;
            string cellId = activeTimeBuckets[timeIndex].id + "__" +
                activeDepthBuckets[depthIndex].id;
            VolumeSTCubeS4DAnalysisClient client =
                new VolumeSTCubeS4DAnalysisClient(s4dUrl, 300, 1.0f);
            SetStatus("Loading the snapshot aggregate volume for " +
                CellLabel(selectedGridColumn, selectedGridRow) + "...");
            StartCoroutine(client.GroundAggregateVolume(
                groundAggregateSnapshotId, cellId,
                OnGroundAggregateVolumeComplete));
        }

        private string SelectedCellSnapshotId()
        {
            int index = SourceCellIndex(
                selectedGridColumn, selectedGridRow);
            index = Mathf.Clamp(index, 0, facetCellSnapshotIds.Length - 1);
            return !string.IsNullOrWhiteSpace(facetCellSnapshotIds[index])
                ? facetCellSnapshotIds[index]
                : s4dSnapshotId;
        }

        private void OnGroundAggregateVolumeComplete(S4DGroundVolumeResult result)
        {
            groundAggregateLoading = false;
            if (result == null || !result.Succeeded)
            {
                SetStatus(result != null
                    ? result.Error
                    : "Ground aggregate service returned no volume.");
                BuildStage();
                return;
            }
            float replacement = result.Minimum -
                Mathf.Max(0.0001f, result.Maximum - result.Minimum);
            float[] values = result.Values;
            for (int index = 0; index < values.Length; index++)
                if (float.IsNaN(values[index]) || float.IsInfinity(values[index]))
                    values[index] = replacement;
            groundAggregateDataset = ScriptableObject.CreateInstance<VolumeDataset>();
            groundAggregateDataset.datasetName =
                "Ground " + CellLabel(selectedGridColumn, selectedGridRow);
            groundAggregateDataset.filePath =
                "snapshot://" + groundAggregateSnapshotId;
            groundAggregateDataset.dimX = result.DimX;
            groundAggregateDataset.dimY = result.DimY;
            groundAggregateDataset.dimZ = result.DimZ;
            groundAggregateDataset.data = values;
            groundAggregateDataset.normalizationMinimum = result.Minimum;
            groundAggregateDataset.normalizationMaximum = result.Maximum;
            groundAggregateDataset.scale = Vector3.one;
            groundAggregateVolume = VolumeSTCubeRawVolumeFactory.CreateObject(
                groundAggregateDataset, groundAggregateDataset.filePath);
            if (groundAggregateVolume == null)
            {
                Destroy(groundAggregateDataset);
                groundAggregateDataset = null;
                SetStatus("Ground aggregate was computed but Unity could not create its volume.");
                return;
            }
            // The raw factory starts with its generic white transfer function.  In
            // Ground this used to flash as an opaque white slab and then compete
            // with the contextual field.  Keep the object hidden until it has the
            // exact same colour language as the source variable.
            groundAggregateVolume.gameObject.SetActive(false);
            VolumeControllerObject sourceController = currentView != null
                ? currentView.GetManagedController()
                : null;
            if (sourceController != null && sourceController.transferFunction != null)
            {
                groundAggregateVolume.SetTransferFunctionMode(TFRenderMode.TF1D);
                groundAggregateVolume.SetTransferFunction(sourceController.transferFunction);
            }
            groundAggregateVolume.SetLightingEnabled(false);
            groundAggregateVolume.name = "Snapshot Ground Aggregate Volume";
            groundAggregateVolume.transform.SetParent(spatialRoot.transform, false);
            int depthFirst;
            int depthLast;
            int ignoredTimeFirst;
            int ignoredTimeLast;
            TryGetGroundBucketRanges(
                out ignoredTimeFirst, out ignoredTimeLast, out depthFirst, out depthLast);
            float denominator = Mathf.Max(1, selectedDataset.DimZ - 1);
            float y0 = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY,
                depthFirst / (float)denominator);
            float y1 = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY,
                depthLast / (float)denominator);
            float lower = Mathf.Min(y0, y1);
            float upper = Mathf.Max(y0, y1);
            groundAggregateVolume.transform.localPosition =
                new Vector3(0.0f, (lower + upper) * 0.5f, 0.0f);
            groundAggregateVolume.transform.localRotation =
                Quaternion.Euler(90.0f, 0.0f, 0.0f);
            groundAggregateVolume.transform.localScale = new Vector3(
                FieldHalfWidth * 1.60f,
                FieldHalfDepth * 1.60f,
                Mathf.Max(0.08f, upper - lower));
            SetGroundAggregateVisible(
                groundDocked && groundMode == GroundMode.Aggregate);
            if (currentView != null)
            {
                currentView.SetVisible(cubeVisible);
                currentView.ApplyOpacity(GroundContextOpacity);
            }
            SetStatus(
                "Snapshot aggregate loaded: time was averaged while all selected depth layers were preserved.");
            BuildStage();
        }

        private void SetGroundAggregateVisible(bool visible)
        {
            if (groundAggregateVolume != null)
                groundAggregateVolume.gameObject.SetActive(visible && cubeVisible);
        }

        private void DestroyGroundAggregateVolume()
        {
            if (groundAggregateVolume != null)
                Destroy(groundAggregateVolume.gameObject);
            if (groundAggregateDataset != null)
                Destroy(groundAggregateDataset);
            groundAggregateVolume = null;
            groundAggregateDataset = null;
        }

        private Rect SelectedGridCellUv()
        {
            int columns = Mathf.Max(1,
                activeTimeBuckets != null ? activeTimeBuckets.Length : activeGridColumns);
            int rows = Mathf.Max(1,
                activeDepthBuckets != null ? activeDepthBuckets.Length : activeGridRows);
            int timeIndex = Mathf.Clamp(
                DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow), 0, columns - 1);
            int depthIndex = Mathf.Clamp(
                DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow), 0, rows - 1);
            return new Rect(
                timeIndex / (float)columns,
                (rows - 1 - depthIndex) / (float)rows,
                1.0f / columns,
                1.0f / rows);
        }

        private string GroundSelectionHeadline()
        {
            return CellLabel(selectedGridColumn, selectedGridRow) + "  |  " +
                SelectedTimeRangeLabel() + "  |  " + SelectedDepthRangeLabel();
        }

        private string GroundFootprintSummary()
        {
            int timeIndex = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            int depthIndex = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            return selectedDataset.Name + "\nRepresentative: " +
                selectedDataset.GetTimeLabel(matrixTimes[Mathf.Clamp(
                    timeIndex, 0, matrixTimes.Length - 1)]) +
                ", z " + matrixDepths[Mathf.Clamp(
                    depthIndex, 0, matrixDepths.Length - 1)];
        }

        private string SelectedTimeRangeLabel()
        {
            int index = DisplayTimeBucketIndex(selectedGridColumn, selectedGridRow);
            if (activeTimeBuckets == null || index < 0 || index >= activeTimeBuckets.Length)
                return "time bucket";
            return BucketRangeLabel(activeTimeBuckets[index], "frames");
        }

        private string SelectedDepthRangeLabel()
        {
            int index = DisplayDepthBucketIndex(selectedGridColumn, selectedGridRow);
            if (activeDepthBuckets == null || index < 0 || index >= activeDepthBuckets.Length)
                return "depth bucket";
            return BucketRangeLabel(activeDepthBuckets[index], "z");
        }

        private static string BucketRangeLabel(S4DIndexBucketRequest bucket, string prefix)
        {
            if (bucket == null || bucket.indices == null || bucket.indices.Length == 0)
                return prefix + " -";
            return prefix + " " + bucket.indices[0] + "-" +
                bucket.indices[bucket.indices.Length - 1];
        }

        private void AcceptBoundary()
        {
            inspected = true;
            boundarySuspect = false;
            int cellIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            cellIndex = Mathf.Clamp(cellIndex, 0, facetCellInspected.Length - 1);
            facetCellInspected[cellIndex] = true;
            facetCellBoundarySuspect[cellIndex] = false;
            if (currentAnalysisNode != null)
            {
                currentAnalysisNode.inspected = true;
                currentAnalysisNode.boundarySuspect = false;
                EnsureNodeGroundStatus(currentAnalysisNode);
                currentAnalysisNode.verifiedCells[cellIndex] = true;
                currentAnalysisNode.suspectCells[cellIndex] = false;
            }
            FocusDigestPageOnSelection();
            stage = Stage.Result;
            RecordTrailEvent("INSPECT", "boundary accepted");
            SetStatus("Inspection recorded: Boundary accepted.");
            BuildStage();
        }

        private void MarkBoundarySuspect()
        {
            inspected = false;
            boundarySuspect = true;
            int cellIndex = SourceCellIndex(selectedGridColumn, selectedGridRow);
            cellIndex = Mathf.Clamp(cellIndex, 0, facetCellInspected.Length - 1);
            facetCellInspected[cellIndex] = false;
            facetCellBoundarySuspect[cellIndex] = true;
            if (currentAnalysisNode != null)
            {
                currentAnalysisNode.inspected = false;
                currentAnalysisNode.boundarySuspect = true;
                EnsureNodeGroundStatus(currentAnalysisNode);
                currentAnalysisNode.verifiedCells[cellIndex] = false;
                currentAnalysisNode.suspectCells[cellIndex] = true;
            }
            FocusDigestPageOnSelection();
            stage = Stage.Result;
            RecordTrailEvent("INSPECT", "boundary suspect");
            SetStatus("Inspection recorded: Boundary suspect. Edit boundaries before re-materializing.");
            BuildStage();
        }

        private static void EnsureNodeGroundStatus(AnalysisNodeState node)
        {
            if (node.verifiedCells == null ||
                node.verifiedCells.Length != MaxFacetCells)
                node.verifiedCells = new bool[MaxFacetCells];
            if (node.suspectCells == null ||
                node.suspectCells.Length != MaxFacetCells)
                node.suspectCells = new bool[MaxFacetCells];
            if (node.pinnedCells == null ||
                node.pinnedCells.Length != MaxFacetCells)
                node.pinnedCells = new bool[MaxFacetCells];
        }

        private void ToggleDataVisibility()
        {
            cubeVisible = !cubeVisible;
            if (spatialRoot != null)
                spatialRoot.SetActive(cubeVisible);
            if (currentView != null)
                currentView.SetVisible(cubeVisible &&
                    !(groundDocked && groundMode == GroundMode.Aggregate &&
                      groundAggregateVolume != null));
            SetGroundAggregateVisible(cubeVisible && groundDocked &&
                groundMode == GroundMode.Aggregate);
            SetStatus(cubeVisible ? "Continuous Data Container shown." : "Continuous Data Container hidden.");
            BuildMainMenu();
        }

        private void ToggleDataPresentation()
        {
            smallMultiples = !smallMultiples;
            SetStatus(smallMultiples
                ? "Small-multiples presentation selected. Time remains linked to the same continuous field."
                : "Animated-volume presentation selected. Use the time rail to scrub.");
            BuildMainMenu();
        }

        private void SelectBoundaryDimension(int index)
        {
            int maximum = initialBoundarySetupActive ? 1 : 3;
            if (initialBoundarySetupActive && index == 1 &&
                !initialTimeBoundaryComplete)
            {
                SetStatus("Save the two Time cuts before continuing to Depth.");
                return;
            }
            if (boundaryDimension == BoundaryDimension.Depth &&
                index != (int)BoundaryDimension.Depth)
                EndDepthSliceInspection(true);
            boundaryDimension = (BoundaryDimension)Mathf.Clamp(index, 0, maximum);
            BuildBoundaryPanel();
        }

        private string BoundaryDefaultLabel()
        {
            switch (boundaryDimension)
            {
                case BoundaryDimension.Time: return "during";
                case BoundaryDimension.Depth: return "middle";
                case BoundaryDimension.Horizontal: return "Region 1";
                default: return "ocean variables";
            }
        }

        private void NudgeActiveBoundary(int direction)
        {
            if (selectedDataset == null)
                return;
            if (boundaryDimension == BoundaryDimension.Time)
            {
                if (direction < 0)
                    timeBoundaryStart = Mathf.Clamp(timeBoundaryStart - 1,
                        0, timeBoundaryEnd - 1);
                else
                    timeBoundaryEnd = Mathf.Clamp(timeBoundaryEnd + 1,
                        timeBoundaryStart + 1, selectedDataset.TimeCount - 1);
                UpdateTimeBoundaryHandles();
                PreviewBoundaryTime(direction < 0 ? timeBoundaryStart : timeBoundaryEnd);
            }
            else if (boundaryDimension == BoundaryDimension.Depth)
            {
                if (direction < 0)
                    depthBoundaryLow = Mathf.Clamp(depthBoundaryLow - 0.04f,
                        0.0f, depthBoundaryHigh - 0.05f);
                else
                    depthBoundaryHigh = Mathf.Clamp(depthBoundaryHigh + 0.04f,
                        depthBoundaryLow + 0.05f, 1.0f);
                UpdateDepthBoundaryPlanes();
                BeginDepthSliceInspection(
                    direction < 0 ? depthBoundaryLow : depthBoundaryHigh);
            }
            SetStatus("Boundary preview moved. Apply to update the shared bucket ladder.");
            BuildBoundaryPanel();
        }

        private void ApplyBoundaryChange()
        {
            if (initialBoundarySetupActive &&
                boundaryDimension == BoundaryDimension.Time)
            {
                initialTimeBoundaryComplete = true;
                boundaryDimension = BoundaryDimension.Depth;
                UpdateTimeBoundaryHandles();
                UpdateDepthBoundaryPlanes();
                BuildBoundaryPanel();
                SetStatus(
                    "Author Boundary step 2 of 2: place two Depth cuts for Surface, Middle, and Deep.");
                return;
            }

            bool completedInitialSetup = initialBoundarySetupActive;
            EndDepthSliceInspection(true);
            CommitAuthorBoundaryBuckets();
            authorBoundaryConfirmed = true;
            initialTimeBoundaryComplete = true;
            initialDepthBoundaryComplete = true;
            initialBoundarySetupActive = false;
            boundaryEditActive = false;
            // CommitAuthorBoundaryBuckets runs while the editor is still active.
            // Refresh once more after leaving edit mode so the finalized ranges
            // replace the CUT handles immediately on the world axes.
            UpdateAnalysisAxisLabels();
            for (int index = 0; index < analysisNodes.Count; index++)
                UpdateNodeStaleDependencies(analysisNodes[index]);
            Array.Clear(facetCellStale, 0, facetCellStale.Length);
            if (currentAnalysisNode != null &&
                currentAnalysisNode.staleCells != null)
                Array.Copy(currentAnalysisNode.staleCells, facetCellStale,
                    Mathf.Min(facetCellStale.Length,
                        currentAnalysisNode.staleCells.Length));
            gridStale = currentAnalysisNode != null
                ? currentAnalysisNode.stale
                : s4dGridImage != null;
            RecordTrailEvent("BOUNDARY EDIT",
                boundaryDimension == BoundaryDimension.Time
                    ? "time buckets changed"
                    : boundaryDimension == BoundaryDimension.Depth
                        ? "depth buckets changed"
                        : "author buckets changed");
            slabPreviewBuilt = false;
            intentConfigured = false;
            SetStatus(gridStale
                ? "Boundary applied. Dependent Grid marked stale; old snapshot remains valid and visible."
                : "Boundary applied. Regenerate the Slab Frame with the new three bucket ranges.");
            boundaryCanvas.gameObject.SetActive(false);
            SetTimeBoundaryHandleVisibility(false);
            SetDepthBoundaryVisibility(false);
            if (slabPreviewCanvas != null)
                slabPreviewCanvas.gameObject.SetActive(false);
            if (intentCanvas != null)
                intentCanvas.gameObject.SetActive(false);
            if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
            stage = completedInitialSetup ? Stage.Slab : boundaryReturnStage;
            ShowPrimaryTool(panelCanvas);
            BuildStage();
            BuildMainMenu();
        }

        private void UpdateNodeStaleDependencies(AnalysisNodeState node)
        {
            if (node == null)
                return;
            if (node.staleCells == null ||
                node.staleCells.Length != MaxFacetCells)
                node.staleCells = new bool[MaxFacetCells];
            Array.Clear(node.staleCells, 0, node.staleCells.Length);
            bool timeDependsOnBuckets = node.roleValues == null ||
                node.roleValues.Length < 1 ||
                (DimensionRole)node.roleValues[0] != DimensionRole.Mapped;
            bool depthDependsOnBuckets = node.roleValues == null ||
                node.roleValues.Length < 2 ||
                (DimensionRole)node.roleValues[1] != DimensionRole.Mapped;
            int timeBucketCount = node.timeBuckets != null
                ? Mathf.Min(node.timeBuckets.Length, MaxFacetAxisBuckets) : 0;
            int depthBucketCount = node.depthBuckets != null
                ? Mathf.Min(node.depthBuckets.Length, MaxFacetAxisBuckets) : 0;
            for (int depth = 0; depth < depthBucketCount; depth++)
            {
                for (int time = 0; time < timeBucketCount; time++)
                {
                    bool timeChanged = timeDependsOnBuckets &&
                        BucketChanged(node.timeBuckets, authoredTimeBuckets, time);
                    bool depthChanged = depthDependsOnBuckets &&
                        BucketChanged(node.depthBuckets, authoredDepthBuckets, depth);
                    node.staleCells[depth * timeBucketCount + time] =
                        timeChanged || depthChanged;
                }
            }
            node.stale = Array.Exists(node.staleCells, value => value);
        }

        private static bool BucketChanged(S4DIndexBucketRequest[] previous,
            S4DIndexBucketRequest[] current, int index)
        {
            if (previous == null || current == null ||
                index >= previous.Length || index >= current.Length)
                return true;
            int[] left = previous[index] != null ? previous[index].indices : null;
            int[] right = current[index] != null ? current[index].indices : null;
            if (left == null || right == null || left.Length != right.Length)
                return true;
            for (int value = 0; value < left.Length; value++)
                if (left[value] != right[value])
                    return true;
            return false;
        }

        private void CommitAuthorBoundaryBuckets()
        {
            if (selectedDataset == null)
                return;

            int timeCount = Mathf.Max(3, selectedDataset.TimeCount);
            int timeCutA = Mathf.Clamp(
                timeBoundaryStart + 1, 1, timeCount - 2);
            int timeCutB = Mathf.Clamp(
                timeBoundaryEnd + 1, timeCutA + 1, timeCount - 1);
            authoredTimeBuckets = new[]
            {
                Bucket("before", "Before", CreateIndexRange(0, timeCutA)),
                Bucket("during", "During", CreateIndexRange(timeCutA, timeCutB)),
                Bucket("after", "After", CreateIndexRange(timeCutB, timeCount))
            };

            int depthCount = Mathf.Max(3, selectedDataset.DimZ);
            int analyzableDepthCount = depthCount == 92 ? 91 : depthCount;
            int depthCutA = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryLow * analyzableDepthCount),
                1, analyzableDepthCount - 2);
            int depthCutB = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryHigh * analyzableDepthCount),
                depthCutA + 1, analyzableDepthCount - 1);
            authoredDepthBuckets = new[]
            {
                Bucket("surface", "Surface", CreateIndexRange(0, depthCutA)),
                Bucket("middle", "Middle", CreateIndexRange(depthCutA, depthCutB)),
                Bucket("deep", "Deep",
                    CreateIndexRange(depthCutB, analyzableDepthCount))
            };

            activeTimeBuckets = authoredTimeBuckets;
            activeDepthBuckets = authoredDepthBuckets;
            UpdateActiveRepresentativeIndices();
            UpdateAnalysisAxisLabels();
        }

        private void NavigateFromTrail(Stage next)
        {
            trailCanvas.gameObject.SetActive(false);
            if (next == Stage.Matrix && placementConfirmed && facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
                if (panelCanvas != null)
                    panelCanvas.gameObject.SetActive(false);
                return;
            }
            if (panelCanvas != null)
                ShowPrimaryTool(panelCanvas);
            Navigate(next);
        }

        private void NavigateToAnalysisNode(AnalysisNodeState node)
        {
            if (node == null || node.gridImage == null)
                return;
            node.dismissed = false;
            currentAnalysisNode = node;
            s4dGridImage = node.gridImage;
            s4dChartResultJson = node.chartResultJson;
            s4dSnapshotId = node.snapshotId;
            s4dJobId = node.jobId;
            s4dSharedMinimum = node.sharedMinimum;
            s4dSharedMaximum = node.sharedMaximum;
            s4dSharedUnit = node.sharedUnit;
            prompt = node.rawIntent ?? string.Empty;
            intentTask = string.IsNullOrWhiteSpace(node.analyticTask)
                ? "characterize_distribution"
                : node.analyticTask;
            intentMode = string.IsNullOrWhiteSpace(node.intentDisplayLabel)
                ? intentTask.Replace("_", " ").ToUpperInvariant()
                : node.intentDisplayLabel;
            intentConfigured = node.hasResolvedIntent;
            currentDigest = node.digest;
            digestError = node.digestError ?? string.Empty;
            digestRunning = node.digestPending;
            Array.Clear(facetCellSnapshotIds, 0, facetCellSnapshotIds.Length);
            if (node.cellSnapshotIds != null)
                Array.Copy(node.cellSnapshotIds, facetCellSnapshotIds,
                    Mathf.Min(facetCellSnapshotIds.Length,
                        node.cellSnapshotIds.Length));
            timeBoundaryStart = node.timeBoundaryStart;
            timeBoundaryEnd = node.timeBoundaryEnd;
            depthBoundaryLow = node.depthBoundaryLow;
            depthBoundaryHigh = node.depthBoundaryHigh;
            if (node.roleValues != null)
                for (int index = 0; index < roles.Length && index < node.roleValues.Length; index++)
                    roles[index] = (DimensionRole)node.roleValues[index];
            activeTimeBuckets = node.timeBuckets;
            activeDepthBuckets = node.depthBuckets;
            facetGridLayered = false;
            facetGridPeeledLayers = 0;
            activeGridTransposed = node.gridTransposed;
            pivotTransposed = node.gridTransposed;
            int timeBucketCount = activeTimeBuckets != null
                ? Mathf.Max(1, activeTimeBuckets.Length) : 3;
            int depthBucketCount = activeDepthBuckets != null
                ? Mathf.Max(1, activeDepthBuckets.Length) : 3;
            activeGridColumns = activeGridTransposed
                ? depthBucketCount : timeBucketCount;
            activeGridRows = activeGridTransposed
                ? timeBucketCount : depthBucketCount;
            UpdateActiveRepresentativeIndices();
            inspected = node.inspected;
            boundarySuspect = node.boundarySuspect;
            placementConfirmed = true;
            gridStale = node.stale;
            Array.Clear(facetCellStale, 0, facetCellStale.Length);
            if (node.staleCells != null)
                Array.Copy(node.staleCells, facetCellStale,
                    Mathf.Min(facetCellStale.Length, node.staleCells.Length));
            Array.Clear(facetCellInspected, 0, facetCellInspected.Length);
            Array.Clear(facetCellBoundarySuspect, 0,
                facetCellBoundarySuspect.Length);
            if (node.verifiedCells != null)
                Array.Copy(node.verifiedCells, facetCellInspected,
                    Mathf.Min(facetCellInspected.Length,
                        node.verifiedCells.Length));
            if (node.suspectCells != null)
                Array.Copy(node.suspectCells, facetCellBoundarySuspect,
                    Mathf.Min(facetCellBoundarySuspect.Length,
                        node.suspectCells.Length));
            Array.Clear(facetCellPinned, 0, facetCellPinned.Length);
            if (node.pinnedCells != null)
                Array.Copy(node.pinnedCells, facetCellPinned,
                    Mathf.Min(facetCellPinned.Length,
                        node.pinnedCells.Length));
            selectedCellPinned = false;
            draftOperation = DraftOperation.None;
            draftSourceNodeId = string.Empty;
            ResetSelectedTicksToActiveBuckets();
            trailCanvas.gameObject.SetActive(false);
            if (panelCanvas != null)
                panelCanvas.gameObject.SetActive(false);
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            stage = Stage.Matrix;
            SetStatus("Returned to " + node.nodeId + "  /  " +
                OperationLabel(node.bornFrom) + ".");
        }

        private void DeleteAnalysisLeaf(AnalysisNodeState node)
        {
            if (node == null || !IsLeafNode(node.nodeId))
            {
                SetStatus("Only a leaf analysis node can be deleted.");
                return;
            }
            if (pendingDeleteNodeId != node.nodeId)
            {
                pendingDeleteNodeId = node.nodeId;
                SetStatus("Delete " + node.nodeId +
                    "? Select CONFIRM to remove its Grid and resources.");
                BuildTrailPanel();
                return;
            }
            pendingDeleteNodeId = string.Empty;
            AnalysisNodeState parent = FindAnalysisNode(node.parentNodeId);
            bool deletingCurrent = node == currentAnalysisNode;
            if (deletingCurrent)
            {
                currentAnalysisNode = null;
                s4dGridImage = null;
                s4dChartResultJson = string.Empty;
                s4dSnapshotId = string.Empty;
            }
            analysisNodes.Remove(node);
            if (node.gridImage != null)
                Destroy(node.gridImage);
            if (deletingCurrent && parent != null)
                NavigateToAnalysisNode(parent);
            else if (deletingCurrent)
            {
                placementConfirmed = false;
                stage = Stage.Field;
                if (facetGridCanvas != null)
                    facetGridCanvas.gameObject.SetActive(false);
                if (panelCanvas != null)
                    ShowPrimaryTool(panelCanvas);
                BuildStage();
            }
            SetStatus("Deleted leaf " + node.nodeId + " and its Facet Grid.");
            if (trailCanvas != null)
            {
                trailCanvas.gameObject.SetActive(true);
                BuildTrailPanel();
            }
        }

        private AnalysisNodeState FindAnalysisNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId))
                return null;
            for (int index = 0; index < analysisNodes.Count; index++)
                if (analysisNodes[index].nodeId == nodeId)
                    return analysisNodes[index];
            return null;
        }

        private void ArrangeWorkspace()
        {
            if (panelCanvas != null)
                panelCanvas.transform.localPosition = PrimaryToolDockPosition;
            if (mainMenuCanvas != null)
                mainMenuCanvas.transform.localPosition = PrimaryToolDockPosition;
            if (boundaryCanvas != null)
                boundaryCanvas.transform.localPosition = BoundaryToolDockPosition;
            if (trailCanvas != null)
                trailCanvas.transform.localPosition = PrimaryToolDockPosition;
            SetStatus("Workspace arranged. The cube stays central and the active tool is docked on its right.");
            BuildTrailPanel();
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
            config.opacity = FieldOpacity;
            if (!VolumeSTCubeAPI.TryCreateViewFromRawDirectory(next.DirectoryPath, config, out currentView, out string error))
            {
                SetStatus(error);
                return;
            }

            selectedDataset = next;
            ResolveSelectedDatasetManifest();
            authorBoundaryConfirmed = false;
            initialBoundarySetupActive = false;
            initialTimeBoundaryComplete = false;
            initialDepthBoundaryComplete = false;
            authoredTimeBuckets = null;
            authoredDepthBuckets = null;
            activeTimeBuckets = null;
            activeDepthBuckets = null;
            timeBoundaryStart = Mathf.Clamp(
                Mathf.FloorToInt(next.TimeCount / 3.0f) - 1,
                0, Mathf.Max(0, next.TimeCount - 2));
            timeBoundaryEnd = Mathf.Clamp(
                Mathf.FloorToInt(next.TimeCount * 2.0f / 3.0f) - 1,
                timeBoundaryStart + 1, Mathf.Max(timeBoundaryStart + 1, next.TimeCount - 1));
            depthBoundaryLow = 1.0f / 3.0f;
            depthBoundaryHigh = 2.0f / 3.0f;
            ClearAnalysisHistory();
            selectedTime = Mathf.Clamp(next.TimeCount / 2, 0, Mathf.Max(0, next.TimeCount - 1));
            selectedZ = Mathf.Clamp(next.DimZ / 2, 0, Mathf.Max(0, next.DimZ - 1));
            slabNormalized = next.DimZ > 1 ? selectedZ / (float)(next.DimZ - 1) : 0.5f;
            ClearChart();
            HideLegacyAxis();
            ApplyTimeFilter();
            FrameVolume();
            StartCoroutine(RevealVolumeWhenTexturesReady(currentView));
            StartCoroutine(RefitVolumeAfterFrameChange());
            RefreshSlabTexture();
            RebuildTimeMarkers();
            UpdateTimeBoundaryHandles();
            UpdateDepthBoundaryPlanes();
            UpdateSlabVisual(false);
            SetStatus(next.Name + " ready: " + next.TimeCount + " times x " + next.DimZ + " depth layers.");
            BuildStage();
        }

        private System.Collections.IEnumerator RevealVolumeWhenTexturesReady(
            VolumeSTCubeView targetView)
        {
            if (targetView == null || targetView.rootObject == null)
                yield break;

            Renderer[] renderers =
                targetView.rootObject.GetComponentsInChildren<Renderer>(true);
            for (int index = 0; index < renderers.Length; index++)
                if (renderers[index] != null)
                    renderers[index].enabled = false;

            SetStatus("Preparing the 3D field colour and gradient textures...");
            float deadline = Time.realtimeSinceStartup + 45.0f;
            bool ready = false;
            while (targetView == currentView && Time.realtimeSinceStartup < deadline)
            {
                ready = renderers.Length > 0;
                for (int index = 0; index < renderers.Length && ready; index++)
                {
                    Renderer renderer = renderers[index];
                    Material material = renderer != null ? renderer.sharedMaterial : null;
                    if (material == null)
                        continue;
                    Texture data = material.HasProperty("_DataTex")
                        ? material.GetTexture("_DataTex")
                        : null;
                    Texture gradient = material.HasProperty("_GradientTex")
                        ? material.GetTexture("_GradientTex")
                        : null;
                    ready = data is Texture3D && gradient is Texture3D;
                }
                if (ready)
                    break;
                yield return null;
            }

            if (targetView != currentView)
                yield break;
            for (int index = 0; index < renderers.Length; index++)
                if (renderers[index] != null)
                    renderers[index].enabled = cubeVisible;
            FrameVolume();
            SetStatus(ready
                ? selectedDataset.Name + " ready: " + selectedDataset.TimeCount +
                    " times x " + selectedDataset.DimZ + " depth layers."
                : "3D texture preparation timed out; showing the available field.");
            BuildStage();
        }

        private void ResolveSelectedDatasetManifest()
        {
            if (selectedDataset == null)
                return;
            datasetManifestResolving = true;
            datasetManifestError = string.Empty;
            selectedDataset.DatasetId = string.Empty;
            selectedDataset.VariableId = string.Empty;
            VolumeSTCubeS4DAnalysisClient resolver =
                new VolumeSTCubeS4DAnalysisClient(s4dUrl, 30, 1.0f);
            StartCoroutine(resolver.ResolveDataset(
                selectedDataset.Name,
                selectedDataset.DimX,
                selectedDataset.DimY,
                selectedDataset.DimZ,
                selectedDataset.TimeCount,
                OnDatasetManifestResolved));
        }

        private void OnDatasetManifestResolved(
            S4DDatasetResolution resolution,
            string error)
        {
            datasetManifestResolving = false;
            if (selectedDataset == null)
                return;
            if (resolution == null)
            {
                datasetManifestError = string.IsNullOrWhiteSpace(error)
                    ? "No validated S4D manifest matches this variable."
                    : error;
                SetStatus(datasetManifestError);
                BuildStage();
                return;
            }
            selectedDataset.DatasetId = resolution.datasetId;
            selectedDataset.DatasetVersion = resolution.datasetVersion;
            selectedDataset.VariableId = resolution.variableId;
            selectedDataset.Unit = resolution.unit;
            selectedDataset.ValueSemantics = resolution.valueSemantics;
            datasetManifestError = string.Empty;
            SetStatus(
                selectedDataset.Name + " linked to manifest " +
                resolution.datasetId + " / " + resolution.datasetVersion + ".");
            BuildStage();
        }

        private void SetTime(int timeIndex)
        {
            if (selectedDataset == null)
                return;
            selectedTime = Mathf.Clamp(timeIndex, 0, selectedDataset.TimeCount - 1);
            ApplyTimeFilter();
            FrameVolume();
            StartCoroutine(RefitVolumeAfterFrameChange());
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
            VolumeControllerObject controller = currentView.GetManagedController();
            if (controller == null && currentView.rootObject != null)
                controller = currentView.rootObject.GetComponent<VolumeControllerObject>();
            VolumeSTCubeOriginalSceneAdapter.ApplyVariableOpacityPreset(
                controller, selectedDataset.Name, 0.82f);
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
                    region = new Rect(point.x - 0.001f, point.y - 0.001f, 0.002f, 0.002f);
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
                    float radius = Mathf.Clamp(Vector2.Distance(regionStart, point), 0.002f, 0.48f);
                    region = new Rect(
                        regionStart.x - radius,
                        regionStart.y - radius,
                        radius * 2.0f,
                        radius * 2.0f);
                    UpdateRegionVisual();
                }
                if (rayInteractor.TriggerReleased)
                {
                    regionDragging = false;
                    drawingRegion = false;
                    if (region.width < 0.04f)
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
            return Mathf.InverseLerp(volumeLocalMinY, volumeLocalMaxY, local.y);
        }

        private bool TryGetSlabPoint(Ray ray, out Vector2 normalized)
        {
            normalized = Vector2.zero;
            Plane plane = new Plane(spatialRoot.transform.up, slabObject.transform.position);
            if (!plane.Raycast(ray, out float distance) || distance < 0.0f || distance > rayInteractor.maxDistance)
                return false;
            Vector3 local = spatialRoot.transform.InverseTransformPoint(ray.GetPoint(distance));
            normalized = new Vector2(
                Mathf.Clamp01(local.x / (FieldHalfWidth * 1.88f) + 0.5f),
                Mathf.Clamp01(local.z / (FieldHalfDepth * 1.88f) + 0.5f));
            return true;
        }

        private void UpdateSlabVisual(bool updateLabel)
        {
            if (slabObject == null)
                return;
            float y = Mathf.Lerp(volumeLocalMinY, volumeLocalMaxY, slabNormalized);
            slabObject.transform.localPosition = new Vector3(0.0f, y, 0.0f);
            if (!depthInspectionActive)
            {
                slabPreviewObject.transform.localPosition =
                    new Vector3(0.0f, y + 0.013f, 0.0f);
                regionRoot.transform.localPosition =
                    new Vector3(0.0f, y + 0.024f, 0.0f);
            }
            if (selectedDataset != null)
                selectedZ = Mathf.Clamp(Mathf.RoundToInt(slabNormalized * (selectedDataset.DimZ - 1)), 0, selectedDataset.DimZ - 1);
            if (updateLabel && slabLabel != null && selectedDataset != null)
                slabLabel.text = selectedDataset.Name + "  |  " + selectedDataset.GetTimeLabel(selectedTime) + "  |  z=" + selectedZ;
            UpdateAnalysisAxisLabels();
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
                slabPreviewMaterial.mainTextureScale = Vector2.one;
                slabPreviewMaterial.mainTextureOffset = Vector2.zero;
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
            int timeCount = selectedDataset.TimeCount;
            int firstTimeCut = Mathf.Clamp(timeBoundaryStart, 1, Mathf.Max(1, timeCount - 2));
            int secondTimeCut = Mathf.Clamp(timeBoundaryEnd + 1, firstTimeCut + 1, timeCount - 1);
            matrixTimes[0] = Mathf.Clamp((firstTimeCut - 1) / 2, 0, timeCount - 1);
            matrixTimes[1] = Mathf.Clamp((firstTimeCut + secondTimeCut - 1) / 2, 0, timeCount - 1);
            matrixTimes[2] = Mathf.Clamp((secondTimeCut + timeCount - 1) / 2, 0, timeCount - 1);

            int depthCount = selectedDataset.DimZ;
            int firstDepthCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryLow * depthCount),
                1, Mathf.Max(1, depthCount - 2));
            int secondDepthCut = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryHigh * depthCount),
                firstDepthCut + 1, depthCount - 1);
            matrixDepths[0] = Mathf.Clamp((firstDepthCut - 1) / 2, 0, depthCount - 1);
            matrixDepths[1] = Mathf.Clamp((firstDepthCut + secondDepthCut - 1) / 2, 0, depthCount - 1);
            matrixDepths[2] = Mathf.Clamp((secondDepthCut + depthCount - 1) / 2, 0, depthCount - 1);
            try
            {
                for (int row = 0; row < 3; row++)
                {
                    for (int column = 0; column < 3; column++)
                    {
                        VolumeSTCubeRawSlice slice = VolumeSTCubeRawSliceReader.ReadSlice(
                            selectedDataset.RawPaths[matrixTimes[column]],
                            selectedDataset.IniPaths[matrixTimes[column]], matrixDepths[row]);
                        int index = row * 3 + column;
                        matrixTextures[index] = VolumeSTCubeRawSliceReader.CreatePreviewTexture(slice, 260, 92);
                        matrixMinimums[index] = slice.Minimum;
                        matrixMaximums[index] = slice.Maximum;
                        double sum = 0.0;
                        if (slice.Values != null)
                            for (int valueIndex = 0; valueIndex < slice.Values.Length; valueIndex++)
                                sum += slice.Values[valueIndex];
                        matrixMeans[index] = slice.Values != null && slice.Values.Length > 0
                            ? (float)(sum / slice.Values.Length)
                            : 0.0f;
                    }
                }
                SetStatus("Fill-Matrix materialized: time x depth = 3 x 3 real XY slabs.");
            }
            catch (Exception exception)
            {
                SetStatus("Fill-Matrix failed: " + exception.Message);
            }
        }

        private void StartS4DGridJob()
        {
            if (selectedDataset == null || jobRunning)
                return;
            if (!HasResolvedDatasetManifest())
            {
                SetStatus(datasetManifestResolving
                    ? "Waiting for validated dataset metadata..."
                    : "Full Matrix blocked: " + datasetManifestError);
                return;
            }
            BuildMatrixBucketSelections();
            jobRunning = true;
            progress = 0.0f;
            DestroyTextures(streamingCellTextures);
            s4dGridFailure = string.Empty;
            stage = Stage.Matrix;
            SetStatus("Preparing the complete Time x Depth Grid for MatPlotAgent...");
            BuildStage();
            s4dClient = new VolumeSTCubeS4DAnalysisClient(s4dUrl, 300, 1.0f);
            StartCoroutine(s4dClient.Materialize(
                BuildS4DGridRequest(),
                OnS4DGridProgress,
                OnS4DGridComplete,
                OnS4DCellReady));
        }

        private void OnS4DCellReady(string cellId, Texture2D texture)
        {
            if (texture == null || string.IsNullOrWhiteSpace(cellId))
                return;
            int target = -1;
            for (int depth = 0; activeDepthBuckets != null &&
                depth < activeDepthBuckets.Length; depth++)
            {
                for (int time = 0; activeTimeBuckets != null &&
                    time < activeTimeBuckets.Length; time++)
                {
                    string expected = activeTimeBuckets[time].id + "__" +
                        activeDepthBuckets[depth].id;
                    if (expected == cellId)
                    {
                        target = depth * activeTimeBuckets.Length + time;
                        break;
                    }
                }
                if (target >= 0)
                    break;
            }
            if (target < 0 || target >= streamingCellTextures.Length)
            {
                Destroy(texture);
                return;
            }
            if (streamingCellTextures[target] != null)
                Destroy(streamingCellTextures[target]);
            streamingCellTextures[target] = texture;
            SetStatus("MatPlotAgent cell ready: " + cellId + ".");
            if (stage == Stage.Matrix)
                BuildStage();
            if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
        }

        private void MergeCellIntoGridAtlas(int sourceIndex, Texture2D cell)
        {
            if (s4dGridImage == null || cell == null)
                return;
            int columns = Mathf.Max(1, activeTimeBuckets != null
                ? activeTimeBuckets.Length : 3);
            int rows = Mathf.Max(1, activeDepthBuckets != null
                ? activeDepthBuckets.Length : 3);
            int time = Mathf.Clamp(sourceIndex % columns, 0, columns - 1);
            int depth = Mathf.Clamp(sourceIndex / columns, 0, rows - 1);
            int targetWidth = Mathf.Max(1, s4dGridImage.width / columns);
            int targetHeight = Mathf.Max(1, s4dGridImage.height / rows);
            Color[] pixels = new Color[targetWidth * targetHeight];
            for (int y = 0; y < targetHeight; y++)
            {
                float v = (y + 0.5f) / targetHeight;
                for (int x = 0; x < targetWidth; x++)
                {
                    float u = (x + 0.5f) / targetWidth;
                    pixels[y * targetWidth + x] =
                        cell.GetPixelBilinear(u, v);
                }
            }
            int xOffset = time * targetWidth;
            int yOffset = (rows - 1 - depth) * targetHeight;
            s4dGridImage.SetPixels(
                xOffset, yOffset, targetWidth, targetHeight, pixels);
            s4dGridImage.Apply(false, false);
        }

        private S4DFacetGridRequest BuildS4DGridRequest()
        {
            int timeCount = selectedDataset != null ? selectedDataset.TimeCount : 30;
            int depthCount = selectedDataset != null ? selectedDataset.DimZ : 92;
            int analyzableDepthCount = depthCount == 92 ? 91 : depthCount;

            int timeA = Mathf.Clamp(timeBoundaryStart, 1, Mathf.Max(1, timeCount - 2));
            int timeB = Mathf.Clamp(timeBoundaryEnd + 1, timeA + 1, timeCount - 1);
            int surfaceEnd = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryLow * analyzableDepthCount),
                1, Mathf.Max(1, analyzableDepthCount - 2));
            int middleEnd = Mathf.Clamp(
                Mathf.RoundToInt(depthBoundaryHigh * analyzableDepthCount),
                surfaceEnd + 1, analyzableDepthCount - 1);

            S4DIndexBucketRequest[] timeBuckets =
            {
                Bucket("before", "Before", CreateIndexRange(0, timeA)),
                Bucket("during", "During", CreateIndexRange(timeA, timeB)),
                Bucket("after", "After", CreateIndexRange(timeB, timeCount))
            };
            S4DIndexBucketRequest[] depthBuckets =
            {
                Bucket("surface", "Surface", CreateIndexRange(0, surfaceEnd)),
                Bucket("middle", "Middle", CreateIndexRange(surfaceEnd, middleEnd)),
                Bucket("deep", "Deep", CreateIndexRange(middleEnd, analyzableDepthCount))
            };
            // Slab Frame consumes the exact Author Boundary ladder that the
            // user confirmed before entering configuration.  It must not
            // silently derive a second, independent set of buckets.
            if (authorBoundaryConfirmed &&
                authoredTimeBuckets != null && authoredTimeBuckets.Length > 0)
                timeBuckets = authoredTimeBuckets;
            if (authorBoundaryConfirmed &&
                authoredDepthBuckets != null && authoredDepthBuckets.Length > 0)
                depthBuckets = authoredDepthBuckets;
            AnalysisNodeState draftSource = FindAnalysisNode(draftSourceNodeId);
            if (draftOperation != DraftOperation.None && draftSource != null)
            {
                if (draftSource.timeBuckets != null && draftSource.timeBuckets.Length > 0)
                    timeBuckets = draftSource.timeBuckets;
                if (draftSource.depthBuckets != null && draftSource.depthBuckets.Length > 0)
                    depthBuckets = draftSource.depthBuckets;
            }
            ApplyDraftBucketOperation(ref timeBuckets, ref depthBuckets);
            activeTimeBuckets = timeBuckets;
            activeDepthBuckets = depthBuckets;
            activeGridTransposed = draftOperation != DraftOperation.None
                ? pivotTransposed
                : currentAnalysisNode != null && currentAnalysisNode.gridTransposed;
            if (draftOperation == DraftOperation.Drill)
            {
                // Keep the expanded axis horizontal so its child panels remain
                // legible in VR instead of becoming nine compressed rows.
                if (depthBuckets.Length > 3 && timeBuckets.Length <= 3)
                    activeGridTransposed = true;
                else if (timeBuckets.Length > 3 && depthBuckets.Length <= 3)
                    activeGridTransposed = false;
            }
            activeGridColumns = activeGridTransposed
                ? depthBuckets.Length
                : timeBuckets.Length;
            activeGridRows = activeGridTransposed
                ? timeBuckets.Length
                : depthBuckets.Length;
            UpdateActiveRepresentativeIndices();

            return new S4DFacetGridRequest
            {
                datasetId = selectedDataset.DatasetId,
                variableId = selectedDataset.VariableId,
                timeBuckets = timeBuckets,
                depthBuckets = depthBuckets,
                dimensionRoles = BuildDimensionRoleRequest(),
                rawIntent = prompt,
                analyticTask = intentTask,
                // A re-materialization is committed atomically as a complete
                // Grid snapshot.  Streaming cells are previews only; they must
                // never be blended into the stale Grid that remains in
                // SlabTrail while the job is running.
                requestedCellIds = new string[0],
                hasSharedScaleOverride = rematerializingStaleCells,
                sharedScaleMinimum = s4dSharedMinimum,
                sharedScaleMaximum = s4dSharedMaximum
            };
        }

        private string[] RequestedRematerializationCellIds(
            S4DIndexBucketRequest[] timeBuckets,
            S4DIndexBucketRequest[] depthBuckets)
        {
            if (!rematerializingStaleCells)
                return new string[0];
            List<string> result = new List<string>();
            for (int depth = 0; depth < depthBuckets.Length; depth++)
                for (int time = 0; time < timeBuckets.Length; time++)
                {
                    int index = depth * timeBuckets.Length + time;
                    if (index < rematerializedCellMask.Length &&
                        rematerializedCellMask[index])
                        result.Add(timeBuckets[time].id + "__" +
                            depthBuckets[depth].id);
                }
            return result.ToArray();
        }

        private S4DDimensionRoleRequest[] BuildDimensionRoleRequest()
        {
            string[] dimensions = { "time", "depth", "horizontal", "variable" };
            S4DDimensionRoleRequest[] assignments =
                new S4DDimensionRoleRequest[dimensions.Length];
            for (int index = 0; index < dimensions.Length; index++)
            {
                assignments[index] = new S4DDimensionRoleRequest
                {
                    dimension = dimensions[index],
                    role = RoleLabel(roles[index]).ToLowerInvariant()
                };
            }
            return assignments;
        }

        private bool HasResolvedDatasetManifest()
        {
            return selectedDataset != null &&
                !string.IsNullOrWhiteSpace(selectedDataset.DatasetId) &&
                !string.IsNullOrWhiteSpace(selectedDataset.VariableId);
        }

        private void ApplyDraftBucketOperation(
            ref S4DIndexBucketRequest[] timeBuckets,
            ref S4DIndexBucketRequest[] depthBuckets)
        {
            if (draftOperation == DraftOperation.Drill)
            {
                if (roles[0] == DimensionRole.Faceted &&
                    CountSelectedTicks(selectedTimeTicks) > 0)
                    timeBuckets = ExpandSelectedBuckets(
                        timeBuckets, selectedTimeTicks, "time");
                else if (roles[1] == DimensionRole.Faceted &&
                    CountSelectedTicks(selectedDepthTicks) > 0)
                    depthBuckets = ExpandSelectedBuckets(
                        depthBuckets, selectedDepthTicks, "depth");
            }
            else if (draftOperation == DraftOperation.RollUp)
            {
                if (draftTargetDimension == 0 &&
                    roles[0] == DimensionRole.Faceted)
                    timeBuckets = MergeBucketGroups(timeBuckets,
                        timeRollupGroups, "time_group");
                else if (draftTargetDimension == 1 &&
                    roles[1] == DimensionRole.Faceted)
                    depthBuckets = MergeBucketGroups(depthBuckets,
                        depthRollupGroups, "depth_group");
            }
        }

        private static S4DIndexBucketRequest[] ExpandSelectedBuckets(
            S4DIndexBucketRequest[] source, bool[] selected, string prefix)
        {
            List<S4DIndexBucketRequest> result =
                new List<S4DIndexBucketRequest>();
            for (int index = 0; index < source.Length; index++)
            {
                if (index >= selected.Length || !selected[index])
                {
                    result.Add(source[index]);
                    continue;
                }
                S4DIndexBucketRequest[] children = SplitBucketIntoChildren(
                    source[index], prefix + "_" + source[index].id);
                result.AddRange(children);
            }
            return result.ToArray();
        }

        private static S4DIndexBucketRequest[] SplitBucketIntoChildren(
            S4DIndexBucketRequest source, string prefix)
        {
            int count = source.indices != null ? source.indices.Length : 0;
            if (count < 3)
                return new[] { source };
            S4DIndexBucketRequest[] children = new S4DIndexBucketRequest[3];
            for (int child = 0; child < 3; child++)
            {
                int start = Mathf.FloorToInt(child * count / 3.0f);
                int end = child == 2
                    ? count
                    : Mathf.FloorToInt((child + 1) * count / 3.0f);
                int[] indices = new int[Mathf.Max(1, end - start)];
                for (int index = 0; index < indices.Length; index++)
                    indices[index] = source.indices[Mathf.Min(start + index, count - 1)];
                children[child] = Bucket(
                    prefix + "_child_" + (child + 1),
                    source.label + " " + (child + 1),
                    indices);
            }
            return children;
        }

        private static S4DIndexBucketRequest[] MergeBucketGroups(
            S4DIndexBucketRequest[] source, int[] groups, string mergedId)
        {
            List<S4DIndexBucketRequest> result = new List<S4DIndexBucketRequest>();
            for (int index = 0; index < source.Length; index++)
            {
                int group = index < groups.Length ? groups[index] : 0;
                if (group <= 0)
                {
                    result.Add(source[index]);
                    continue;
                }
                bool firstInGroup = index == 0 || groups[index - 1] != group;
                if (!firstInGroup)
                    continue;
                List<int> mergedIndices = new List<int>();
                List<string> mergedLabels = new List<string>();
                for (int member = index; member < source.Length &&
                    member < groups.Length && groups[member] == group; member++)
                {
                    if (source[member].indices != null)
                        mergedIndices.AddRange(source[member].indices);
                    mergedLabels.Add(source[member].label);
                }
                result.Add(Bucket(
                    mergedId + "_" + group,
                    "Group " + group + " (" +
                        string.Join("+", mergedLabels.ToArray()) + ")",
                    mergedIndices.ToArray()));
            }
            return result.ToArray();
        }

        private void UpdateActiveRepresentativeIndices()
        {
            for (int column = 0; column < matrixTimes.Length; column++)
                if (activeTimeBuckets != null && column < activeTimeBuckets.Length)
                    matrixTimes[column] = RepresentativeIndex(activeTimeBuckets[column].indices);
            for (int row = 0; row < matrixDepths.Length; row++)
                if (activeDepthBuckets != null && row < activeDepthBuckets.Length)
                    matrixDepths[row] = RepresentativeIndex(activeDepthBuckets[row].indices);
        }

        private static int RepresentativeIndex(int[] indices)
        {
            return indices == null || indices.Length == 0
                ? 0
                : indices[indices.Length / 2];
        }

        private static S4DIndexBucketRequest Bucket(string id, string label, int[] indices)
        {
            return new S4DIndexBucketRequest
            {
                id = id,
                label = label,
                indices = indices
            };
        }

        private static int[] CreateIndexRange(int startInclusive, int endExclusive)
        {
            int count = Mathf.Max(0, endExclusive - startInclusive);
            int[] values = new int[count];
            for (int index = 0; index < count; index++)
                values[index] = startInclusive + index;
            return values;
        }

        private void BuildMatrixBucketSelections()
        {
            if (selectedDataset == null)
                return;
            if (s4dGridImage != null && draftOperation == DraftOperation.None &&
                activeTimeBuckets != null && activeDepthBuckets != null)
            {
                UpdateActiveRepresentativeIndices();
                return;
            }
            int timeCount = selectedDataset.TimeCount;
            int depthCount = selectedDataset.DimZ;
            int timeA = Mathf.Clamp(timeBoundaryStart, 1, Mathf.Max(1, timeCount - 2));
            int timeB = Mathf.Clamp(timeBoundaryEnd + 1, timeA + 1, timeCount - 1);
            int depthA = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryLow * depthCount),
                1, Mathf.Max(1, depthCount - 2));
            int depthB = Mathf.Clamp(Mathf.RoundToInt(depthBoundaryHigh * depthCount),
                depthA + 1, depthCount - 1);
            matrixTimes[0] = Mathf.Clamp((timeA - 1) / 2, 0, timeCount - 1);
            matrixTimes[1] = Mathf.Clamp((timeA + timeB - 1) / 2, 0, timeCount - 1);
            matrixTimes[2] = Mathf.Clamp((timeB + timeCount - 1) / 2, 0, timeCount - 1);
            matrixDepths[0] = Mathf.Clamp((depthA - 1) / 2, 0, depthCount - 1);
            matrixDepths[1] = Mathf.Clamp((depthA + depthB - 1) / 2, 0, depthCount - 1);
            matrixDepths[2] = Mathf.Clamp((depthB + depthCount - 1) / 2, 0, depthCount - 1);
        }

        private void OnS4DGridProgress(string message, float value)
        {
            progress = Mathf.Clamp01(value);
            SetStatus(message + " (" + Mathf.RoundToInt(progress * 100) + "%)");
            if (stage == Stage.Matrix)
                BuildStage();
            if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                BuildFacetGridPanel();
        }

        private void OnS4DGridComplete(S4DFacetGridResult result)
        {
            jobRunning = false;
            s4dClient = null;
            bool completedRematerialization = rematerializingStaleCells;
            if (result == null || !result.Succeeded)
            {
                rematerializingStaleCells = false;
                Array.Clear(rematerializedCellMask, 0,
                    rematerializedCellMask.Length);
                progress = 0.0f;
                s4dGridFailure = result != null
                    ? result.Error
                    : "S4D analysis service returned no Grid result.";
                SetStatus(s4dGridFailure);
                BuildStage();
                if (facetGridCanvas != null && facetGridCanvas.gameObject.activeSelf)
                    BuildFacetGridPanel();
                return;
            }
            Texture2D previousImage = s4dGridImage;
            if (previousImage != null && !IsAnalysisNodeTexture(previousImage))
                Destroy(previousImage);
            s4dGridImage = result.Panel;
            s4dChartResultJson = result.ChartResultJson;
            s4dSnapshotId = result.SnapshotId;
            s4dJobId = result.JobId;
            if (result.SharedScale != null)
            {
                s4dSharedMinimum = result.SharedScale.minimum;
                s4dSharedMaximum = result.SharedScale.maximum;
                s4dSharedUnit = result.SharedScale.unit;
            }
            s4dGridFailure = string.Empty;
            gridStale = false;
            Array.Clear(facetCellStale, 0, facetCellStale.Length);
            Array.Clear(facetCellInspected, 0, facetCellInspected.Length);
            Array.Clear(facetCellBoundarySuspect, 0,
                facetCellBoundarySuspect.Length);
            Array.Clear(facetCellPinned, 0, facetCellPinned.Length);
            selectedCellPinned = false;
            for (int index = 0; index < facetCellSnapshotIds.Length; index++)
                facetCellSnapshotIds[index] = result.SnapshotId;
            rematerializingStaleCells = false;
            Array.Clear(rematerializedCellMask, 0,
                rematerializedCellMask.Length);
            placementConfirmed = true;
            progress = 1.0f;
            AnalysisNodeState committed = CommitAnalysisNode(result);
            if (completedRematerialization)
                RecordTrailEvent("RE-MATERIALIZE",
                    "complete snapshot " + result.SnapshotId, committed);
            StartDigestForNode(committed);
            draftOperation = DraftOperation.None;
            draftSourceNodeId = string.Empty;
            ResetSelectedTicksToActiveBuckets();
            SetStatus(completedRematerialization
                ? "Complete Grid re-materialized atomically as " +
                    committed.nodeId + ". The stale parent snapshot remains in SlabTrail."
                : "Validated MatPlotAgent Grid committed as " + committed.nodeId +
                    ". Job " + result.JobId + ".");
            BuildStage();
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            if (trailCanvas != null && trailCanvas.gameObject.activeSelf)
                BuildTrailPanel();
        }

        private AnalysisNodeState CommitAnalysisNode(S4DFacetGridResult result)
        {
            DraftOperation operation = draftOperation;
            string parentId = !string.IsNullOrWhiteSpace(draftSourceNodeId)
                ? draftSourceNodeId
                : currentAnalysisNode != null ? currentAnalysisNode.nodeId : string.Empty;
            AnalysisNodeState node = new AnalysisNodeState
            {
                nodeId = "SLAB-" + (nextAnalysisNodeNumber++).ToString("00"),
                parentNodeId = parentId,
                bornFrom = operation,
                jobId = result != null ? result.JobId : string.Empty,
                snapshotId = result != null ? result.SnapshotId : string.Empty,
                datasetId = selectedDataset != null ? selectedDataset.DatasetId : string.Empty,
                variableId = selectedDataset != null ? selectedDataset.VariableId : string.Empty,
                rawIntent = prompt,
                analyticTask = intentTask,
                intentDisplayLabel = intentMode,
                hasResolvedIntent = intentConfigured,
                title = OperationNodeTitle(operation),
                subtitle = DraftSelectionSummary(operation),
                gridImage = s4dGridImage,
                chartResultJson = s4dChartResultJson,
                timeBoundaryStart = timeBoundaryStart,
                timeBoundaryEnd = timeBoundaryEnd,
                depthBoundaryLow = depthBoundaryLow,
                depthBoundaryHigh = depthBoundaryHigh,
                roleValues = new[]
                {
                    (int)roles[0], (int)roles[1], (int)roles[2], (int)roles[3]
                },
                timeBuckets = activeTimeBuckets,
                depthBuckets = activeDepthBuckets,
                gridTransposed = activeGridTransposed,
                inspected = inspected,
                boundarySuspect = boundarySuspect,
                pinned = false,
                dismissed = false,
                staleCells = new bool[MaxFacetCells],
                verifiedCells = new bool[MaxFacetCells],
                suspectCells = new bool[MaxFacetCells],
                pinnedCells = new bool[MaxFacetCells],
                sharedMinimum = s4dSharedMinimum,
                sharedMaximum = s4dSharedMaximum,
                sharedUnit = s4dSharedUnit,
                cellSnapshotIds = (string[])facetCellSnapshotIds.Clone(),
                digest = null,
                digestError = string.Empty,
                digestPending = false
            };
            analysisNodes.Add(node);
            currentAnalysisNode = node;
            return node;
        }

        private void StartDigestForNode(AnalysisNodeState node)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.jobId))
                return;
            node.digest = null;
            node.digestError = string.Empty;
            node.digestPending = true;
            if (node == currentAnalysisNode)
            {
                currentDigest = null;
                digestError = string.Empty;
                digestRunning = true;
            }
            VolumeSTCubeS4DAnalysisClient digestClient =
                new VolumeSTCubeS4DAnalysisClient(s4dUrl, 90, 0.5f);
            StartCoroutine(digestClient.GenerateDigest(node.jobId,
                (digest, error) => OnDigestComplete(node, digest, error)));
        }

        private void OnDigestComplete(AnalysisNodeState node,
            S4DDigestResult digest, string error)
        {
            if (node == null || FindAnalysisNode(node.nodeId) != node)
                return;
            node.digestPending = false;
            node.digest = digest;
            node.digestError = error ?? string.Empty;
            if (node == currentAnalysisNode)
            {
                currentDigest = digest;
                digestError = node.digestError;
                digestRunning = false;
                if (stage == Stage.Result)
                    BuildStage();
            }
            if (trailCanvas != null && trailCanvas.gameObject.activeSelf)
                BuildTrailPanel();
            SetStatus(digest != null
                ? "Evidence-based Grid Digest ready for " + node.nodeId + "."
                : "Grid Digest fallback active for " + node.nodeId + ": " +
                    node.digestError);
        }

        private static string OperationNodeTitle(DraftOperation operation)
        {
            switch (operation)
            {
                case DraftOperation.Pivot: return "PIVOT VIEW";
                case DraftOperation.Drill: return "DRILLED VIEW";
                case DraftOperation.RollUp: return "ROLLED-UP VIEW";
                default: return "FULL MATRIX";
            }
        }

        private string DraftSelectionSummary(DraftOperation operation)
        {
            if (operation == DraftOperation.Pivot)
                return RoleLabel(roles[0]) + " Time  /  " +
                    RoleLabel(roles[1]) + " Depth";
            if (operation == DraftOperation.Drill)
                return "EXPAND  " + TickSelectionSummary();
            if (operation == DraftOperation.RollUp)
                return "MERGE  " + TickSelectionSummary();
            return "TIME x DEPTH  /  " +
                (selectedDataset != null ? selectedDataset.Name : "dataset");
        }

        private string TickSelectionSummary()
        {
            string time = SelectedDraftBucketLabels(0);
            string depth = SelectedDraftBucketLabels(1);
            if (!string.IsNullOrEmpty(time) && !string.IsNullOrEmpty(depth))
                return time + " + " + depth;
            return !string.IsNullOrEmpty(time) ? time :
                !string.IsNullOrEmpty(depth) ? depth : "no buckets";
        }

        private string SelectedDraftBucketLabels(int dimension)
        {
            bool[] ticks = dimension == 0
                ? selectedTimeTicks : selectedDepthTicks;
            int[] groups = dimension == 0
                ? timeRollupGroups : depthRollupGroups;
            S4DIndexBucketRequest[] buckets = DraftSourceBuckets(dimension);
            List<string> selected = new List<string>();
            int count = DraftBucketCount(dimension);
            for (int index = 0; index < count && index < ticks.Length; index++)
            {
                if (ticks[index])
                {
                    string label = buckets != null && index < buckets.Length
                        ? buckets[index].label : "bucket " + (index + 1);
                    selected.Add(draftOperation == DraftOperation.RollUp &&
                        groups[index] > 0
                            ? "G" + groups[index] + ":" + label
                            : label);
                }
            }
            return string.Join("+", selected.ToArray());
        }

        private bool IsAnalysisNodeTexture(Texture2D texture)
        {
            for (int index = 0; index < analysisNodes.Count; index++)
                if (analysisNodes[index].gridImage == texture)
                    return true;
            return false;
        }

        private void CancelS4DGridJob()
        {
            if (s4dClient != null)
                s4dClient.Cancel();
            SetStatus("Cancelling the S4D Grid job...");
        }

        private void RematerializeS4DGrid()
        {
            Array.Clear(rematerializedCellMask, 0,
                rematerializedCellMask.Length);
            for (int index = 0; index < facetCellStale.Length; index++)
                rematerializedCellMask[index] = facetCellStale[index];
            rematerializingStaleCells =
                s4dGridImage != null &&
                Array.Exists(rematerializedCellMask, value => value);
            gridStale = s4dGridImage != null;
            if (facetGridCanvas != null)
            {
                facetGridCanvas.gameObject.SetActive(true);
                BuildFacetGridPanel();
            }
            SetStatus(rematerializingStaleCells
                ? "Re-materializing a complete replacement Grid; the stale snapshot remains visible until commit..."
                : "Re-materializing the complete Facet Grid...");
            StartS4DGridJob();
        }

        private void SelectMatrixCell(int column, int row)
        {
            selectedTime = matrixTimes[Mathf.Clamp(column, 0,
                matrixTimes.Length - 1)];
            selectedZ = matrixDepths[Mathf.Clamp(row, 0,
                matrixDepths.Length - 1)];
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
            Vector2 center = region.center;
            float radius = Mathf.Min(region.width, region.height) * 0.5f;
            for (int index = 0; index < regionLines.Length; index++)
            {
                float angleA = Mathf.PI * 2.0f * index / regionLines.Length;
                float angleB = Mathf.PI * 2.0f * (index + 1) / regionLines.Length;
                Vector3 a = new Vector3(
                    (center.x + Mathf.Cos(angleA) * radius - 0.5f) * 1.08f,
                    0.0f,
                    (center.y + Mathf.Sin(angleA) * radius - 0.5f) * 1.08f);
                Vector3 b = new Vector3(
                    (center.x + Mathf.Cos(angleB) * radius - 0.5f) * 1.08f,
                    0.0f,
                    (center.y + Mathf.Sin(angleB) * radius - 0.5f) * 1.08f);
                SetLine(regionLines[index], a, b);
            }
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
            voiceReviewPending = false;
            voiceInputActive = true;
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                desktopEditingPrompt = true;
                SetStatus("Voice-input desktop fallback: type in the Game view. " +
                    "Enter or Esc moves the transcript to review.");
                if (intentCanvas != null && intentCanvas.gameObject.activeSelf)
                    BuildIntentPanel();
                return;
            }
#endif
            SetStatus("Listening through the Quest system keyboard microphone. " +
                "Finish dictation to review the transcript.");
            keyboard = TouchScreenKeyboard.Open(prompt, TouchScreenKeyboardType.Default, false, true, false, false,
                "Ask about the grounded slab");
            if (intentCanvas != null && intentCanvas.gameObject.activeSelf)
                BuildIntentPanel();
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
                if (intentPromptText != null)
                    intentPromptText.text = prompt;
                if (Input.GetKeyDown(KeyCode.Escape))
                    commit = true;
                if (!commit)
                    return;

                desktopEditingPrompt = false;
                voiceInputActive = false;
                voiceReviewPending = true;
                intentConfigured = false;
                intentResolutionError = string.Empty;
                SetStatus("Transcript ready. Confirm it or choose Re-record.");
                if (intentCanvas != null && intentCanvas.gameObject.activeSelf)
                    BuildIntentPanel();
                RefreshIntentSurfaces();
                BuildStage();
                return;
            }
#endif
            if (keyboard == null)
                return;
            prompt = keyboard.text;
            if (promptText != null)
                promptText.text = prompt;
            if (intentPromptText != null)
                intentPromptText.text = prompt;
            if (keyboard.status == TouchScreenKeyboard.Status.Visible)
                return;
            PlayerPrefs.SetString("VolumeSTCube.Quest.SpatialPrompt", prompt);
            PlayerPrefs.Save();
            keyboard = null;
            voiceInputActive = false;
            voiceReviewPending = true;
            intentConfigured = false;
            intentResolutionError = string.Empty;
            SetStatus("Quest voice transcript ready. Confirm it or choose Re-record.");
            if (intentCanvas != null && intentCanvas.gameObject.activeSelf)
                BuildIntentPanel();
            RefreshIntentSurfaces();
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
            Transform volumeRoot = currentView != null && currentView.rootObject != null
                ? currentView.rootObject.transform
                : null;
            if (volumeRoot == null)
            {
                VolumeControllerObject controller = FindObjectOfType<VolumeControllerObject>();
                volumeRoot = controller != null ? controller.transform : null;
            }
            if (volumeRoot == null || spatialRoot == null)
                return;

            volumeRoot.position = spatialRoot.transform.position;
            volumeRoot.rotation = spatialRoot.transform.rotation;
            volumeRoot.localScale = Vector3.one * 0.105f;

            Renderer[] renderers = volumeRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds combined = new Bounds(volumeRoot.position, Vector3.zero);
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null || !renderer.enabled)
                    continue;
                if (!hasBounds)
                {
                    combined = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderer.bounds);
                }
            }
            if (!hasBounds)
                return;

            Vector3 size = combined.size;
            float fit = Mathf.Min(
                (FieldHalfWidth * 1.64f) / Mathf.Max(0.0001f, size.x),
                Mathf.Min(
                    (FieldHalfHeight * 1.54f) / Mathf.Max(0.0001f, size.y),
                    (FieldHalfDepth * 1.64f) / Mathf.Max(0.0001f, size.z)));
            volumeRoot.localScale *= Mathf.Clamp(fit, 0.05f, 6.0f);

            hasBounds = false;
            for (int index = 0; index < renderers.Length; index++)
            {
                Renderer renderer = renderers[index];
                if (renderer == null || !renderer.enabled)
                    continue;
                if (!hasBounds)
                {
                    combined = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderer.bounds);
                }
            }
            if (hasBounds)
            {
                // The source ocean layers are physically very thin. Preserve X/Z fit,
                // but exaggerate the display height so depth cuts remain legible in VR.
                float targetHeight = FieldHalfHeight * 1.48f;
                float stretch = Mathf.Clamp(
                    targetHeight / Mathf.Max(0.0001f, combined.size.y),
                    1.0f, FieldVerticalExaggeration);
                Vector3 stretchedScale = volumeRoot.localScale;
                stretchedScale.y *= stretch;
                volumeRoot.localScale = stretchedScale;

                hasBounds = false;
                for (int index = 0; index < renderers.Length; index++)
                {
                    Renderer renderer = renderers[index];
                    if (renderer == null || !renderer.enabled)
                        continue;
                    if (!hasBounds)
                    {
                        combined = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderer.bounds);
                    }
                }
            }
            if (hasBounds)
            {
                volumeRoot.position += spatialRoot.transform.position - combined.center;
                hasBounds = false;
                for (int index = 0; index < renderers.Length; index++)
                {
                    Renderer renderer = renderers[index];
                    if (renderer == null || !renderer.enabled)
                        continue;
                    if (!hasBounds)
                    {
                        combined = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderer.bounds);
                    }
                }
                if (hasBounds)
                {
                    Vector3 localMinimum = spatialRoot.transform.InverseTransformPoint(
                        new Vector3(combined.center.x, combined.min.y, combined.center.z));
                    Vector3 localMaximum = spatialRoot.transform.InverseTransformPoint(
                        new Vector3(combined.center.x, combined.max.y, combined.center.z));
                    volumeLocalMinY = Mathf.Clamp(localMinimum.y,
                        -FieldHalfHeight * 0.94f, FieldHalfHeight * 0.80f);
                    volumeLocalMaxY = Mathf.Clamp(localMaximum.y,
                        volumeLocalMinY + 0.12f, FieldHalfHeight * 0.94f);
                    UpdateDepthBoundaryPlanes();
                }
            }
        }

        private System.Collections.IEnumerator RefitVolumeAfterFrameChange()
        {
            yield return null;
            yield return null;
            FrameVolume();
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
            image.sprite = RoundedUiSprite();
            image.type = Image.Type.Sliced;
            bool neutral = IsNeutralControlColor(color);
            Color buttonFill = ThemedButtonFill(color);
            image.color = buttonFill;
            Outline outline = obj.AddComponent<Outline>();
            outline.effectColor = new Color(
                Mathf.Min(1.0f, color.r * 1.18f + 0.08f),
                Mathf.Min(1.0f, color.g * 1.18f + 0.08f),
                Mathf.Min(1.0f, color.b * 1.18f + 0.08f),
                neutral ? 0.34f : 0.70f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            Shadow shadow = obj.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.52f);
            shadow.effectDistance = new Vector2(3.0f, -4.0f);
            Button button = obj.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.13f, 1.13f, 1.13f, 1.0f);
            colors.pressedColor = new Color(0.68f, 0.78f, 0.84f, 1.0f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.38f, 0.44f, 0.48f, 0.72f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            GameObject accentObject = new GameObject("Button accent", typeof(RectTransform));
            accentObject.transform.SetParent(rect, false);
            RectTransform accentRect = accentObject.GetComponent<RectTransform>();
            accentRect.anchorMin = new Vector2(0, 0);
            accentRect.anchorMax = new Vector2(1, 0);
            accentRect.pivot = new Vector2(0.5f, 0);
            accentRect.anchoredPosition = new Vector2(0, 1);
            accentRect.sizeDelta = new Vector2(-6, neutral ? 2 : 4);
            Image accentImage = accentObject.AddComponent<Image>();
            accentImage.color = neutral
                ? new Color(Muted.r, Muted.g, Muted.b, 0.34f)
                : new Color(color.r, color.g, color.b, 0.94f);
            accentImage.raycastTarget = false;

            Color labelColor = IdealButtonLabel(buttonFill);
            CreateText(rect, label, Mathf.RoundToInt(Mathf.Clamp(size.y * 0.37f, 15, 21)), FontStyle.Bold,
                new Vector2(0, 1), size - new Vector2(18, 10), TextAnchor.MiddleCenter,
                labelColor).raycastTarget = false;
            BoxCollider collider = obj.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(size.x, size.y, 12);
            VolumeSTCubeQuestClickTarget target = obj.AddComponent<VolumeSTCubeQuestClickTarget>();
            target.Clicked = action;
            return button;
        }

        private static bool IsNeutralControlColor(Color color)
        {
            return Mathf.Abs(color.r - Card.r) < 0.02f &&
                Mathf.Abs(color.g - Card.g) < 0.02f &&
                Mathf.Abs(color.b - Card.b) < 0.02f;
        }

        private static Color ThemedButtonFill(Color color)
        {
            Color fill = IsNeutralControlColor(color)
                ? Color.Lerp(Panel, Card, 0.86f)
                : Color.Lerp(Card, color, 0.76f);
            fill.a = 1.0f;
            return fill;
        }

        private static Color IdealButtonLabel(Color fill)
        {
            float luminance = fill.r * 0.2126f + fill.g * 0.7152f +
                fill.b * 0.0722f;
            return luminance > 0.52f
                ? new Color(0.012f, 0.027f, 0.042f, 1.0f)
                : Ink;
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
            Image cardBackground = cardObject.AddComponent<Image>();
            cardBackground.sprite = RoundedUiSprite();
            cardBackground.type = Image.Type.Sliced;
            cardBackground.color = Color.Lerp(Card, color, 0.45f);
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
            GameObject frameObject = new GameObject("Data image frame", typeof(RectTransform));
            frameObject.transform.SetParent(parent, false);
            RectTransform frame = frameObject.GetComponent<RectTransform>();
            frame.sizeDelta = size;
            frame.anchoredPosition = position;
            Image frameImage = frameObject.AddComponent<Image>();
            frameImage.sprite = RoundedUiSprite();
            frameImage.type = Image.Type.Sliced;
            frameImage.color = new Color(0.004f, 0.012f, 0.020f, 0.96f);
            frameImage.raycastTarget = false;
            Outline frameOutline = frameObject.AddComponent<Outline>();
            frameOutline.effectColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.28f);
            frameOutline.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject obj = new GameObject("Data image", typeof(RectTransform));
            obj.transform.SetParent(frame, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.sizeDelta = size - new Vector2(10, 10);
            rect.anchoredPosition = Vector2.zero;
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
            text.lineSpacing = 1.08f;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = fontSize >= 24
                ? VerticalWrapMode.Overflow
                : VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            if (fontSize >= 24)
            {
                Shadow titleShadow = obj.AddComponent<Shadow>();
                titleShadow.effectColor = new Color(0.0f, 0.0f, 0.0f, 0.72f);
                titleShadow.effectDistance = new Vector2(2.0f, -2.0f);
            }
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

        private void ClearS4DGrid()
        {
            DestroyGroundAggregateVolume();
            DestroyTextures(streamingCellTextures);
            if (s4dGridImage != null && !IsAnalysisNodeTexture(s4dGridImage))
                Destroy(s4dGridImage);
            s4dGridImage = null;
            s4dChartResultJson = string.Empty;
            s4dSnapshotId = string.Empty;
            s4dJobId = string.Empty;
            currentDigest = null;
            digestError = string.Empty;
            digestRunning = false;
            Array.Clear(facetCellSnapshotIds, 0,
                facetCellSnapshotIds.Length);
            activeTimeBuckets = null;
            activeDepthBuckets = null;
            activeGridColumns = 3;
            activeGridRows = 3;
            activeGridTransposed = false;
            pivotTransposed = false;
        }

        private void ClearAnalysisHistory()
        {
            DestroyGroundAggregateVolume();
            for (int index = 0; index < analysisNodes.Count; index++)
            {
                Texture2D texture = analysisNodes[index].gridImage;
                if (texture != null)
                    Destroy(texture);
            }
            analysisNodes.Clear();
            trailEvents.Clear();
            nextTrailEventSequence = 1;
            currentAnalysisNode = null;
            nextAnalysisNodeNumber = 1;
            s4dGridImage = null;
            s4dChartResultJson = string.Empty;
            s4dSnapshotId = string.Empty;
            s4dJobId = string.Empty;
            currentDigest = null;
            digestError = string.Empty;
            digestRunning = false;
            Array.Clear(facetCellSnapshotIds, 0,
                facetCellSnapshotIds.Length);
            activeTimeBuckets = null;
            activeDepthBuckets = null;
            activeGridColumns = 3;
            activeGridRows = 3;
            activeGridTransposed = false;
            pivotTransposed = false;
            draftSourceNodeId = string.Empty;
            draftOperation = DraftOperation.None;
        }

        private static void ClearChildren(RectTransform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name == "Persistent panel chrome")
                    continue;
                Destroy(child.gameObject);
            }
        }

        private static void DestroyTextures(Texture2D[] textures)
        {
            if (textures == null)
                return;
            for (int i = 0; i < textures.Length; i++)
            {
                if (textures[i] != null)
                    Destroy(textures[i]);
                textures[i] = null;
            }
        }

        private void BuildSharedColorScale(RectTransform parent)
        {
            if (sharedColorbarTexture == null)
            {
                sharedColorbarTexture = new Texture2D(
                    12, 128, TextureFormat.RGBA32, false);
                sharedColorbarTexture.name = "S4D Shared Viridis Scale";
                for (int y = 0; y < sharedColorbarTexture.height; y++)
                {
                    float t = y / (float)(sharedColorbarTexture.height - 1);
                    Color color = t < 0.5f
                        ? Color.Lerp(
                            new Color(0.267f, 0.005f, 0.329f),
                            new Color(0.128f, 0.567f, 0.551f), t * 2.0f)
                        : Color.Lerp(
                            new Color(0.128f, 0.567f, 0.551f),
                            new Color(0.993f, 0.906f, 0.144f),
                            (t - 0.5f) * 2.0f);
                    for (int x = 0; x < sharedColorbarTexture.width; x++)
                        sharedColorbarTexture.SetPixel(x, y, color);
                }
                sharedColorbarTexture.Apply(false, false);
            }
            CreateText(parent, "SHARED", 10, FontStyle.Bold,
                new Vector2(270, 230), new Vector2(100, 18),
                TextAnchor.MiddleCenter, Muted);
            CreateRawImage(parent, sharedColorbarTexture,
                new Vector2(250, 10), new Vector2(22, 390));
            CreateText(parent, s4dSharedMaximum.ToString("0.###"),
                10, FontStyle.Bold, new Vector2(310, 196),
                new Vector2(88, 20), TextAnchor.MiddleLeft, Ink);
            CreateText(parent, s4dSharedMinimum.ToString("0.###"),
                10, FontStyle.Bold, new Vector2(310, -176),
                new Vector2(88, 20), TextAnchor.MiddleLeft, Ink);
            CreateText(parent, string.IsNullOrWhiteSpace(s4dSharedUnit)
                    ? "value" : s4dSharedUnit,
                10, FontStyle.Normal, new Vector2(310, 10),
                new Vector2(88, 54), TextAnchor.MiddleLeft, Muted);
        }

        private void OnDestroy()
        {
            if (s4dClient != null)
                s4dClient.Cancel();
            if (slabTexture != null)
                Destroy(slabTexture);
            DestroyTextures(matrixTextures);
            DestroyTextures(streamingCellTextures);
            if (sharedColorbarTexture != null)
                Destroy(sharedColorbarTexture);
            if (matrixPreviewAtlas != null)
                Destroy(matrixPreviewAtlas);
            ClearAnalysisHistory();
            if (chartImage != null)
                Destroy(chartImage);
            if (currentView != null)
                VolumeSTCubeAPI.DestroyView(currentView.viewId);
        }
    }
}
