using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.SceneManagement;

namespace UnityVolumeRendering
{
    /// <summary>Copies an OpenXR node pose onto a transform without XR Interaction Toolkit.</summary>
    public sealed class VolumeSTCubeXRTrackedNode : MonoBehaviour
    {
        public XRNode node = XRNode.Head;
        private InputDevice device;

        private void OnEnable()
        {
            Application.onBeforeRender += UpdatePose;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= UpdatePose;
        }

        private void Update()
        {
            UpdatePose();
        }

        private void UpdatePose()
        {
            if (!device.isValid)
                device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid)
                return;

            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
                transform.localPosition = position;
            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
                transform.localRotation = rotation;
        }
    }

    /// <summary>Physics-backed target used by the Quest controller laser.</summary>
    public sealed class VolumeSTCubeQuestClickTarget : MonoBehaviour
    {
        public Action Clicked;
        private Graphic graphic;
        private Color normalColor;

        private void Awake()
        {
            graphic = GetComponent<Graphic>();
            if (graphic != null)
                normalColor = graphic.color;
        }

        public void SetHovered(bool hovered)
        {
            if (graphic == null)
                return;
            graphic.color = hovered
                ? Color.Lerp(normalColor, new Color(0.18f, 0.82f, 1.0f, normalColor.a), 0.58f)
                : normalColor;
        }

        public void Invoke()
        {
            Clicked?.Invoke();
        }
    }

    /// <summary>Marks a complete world-space panel as grip-movable.</summary>
    public sealed class VolumeSTCubeQuestPanelHandle : MonoBehaviour
    {
        public Color accent = Color.cyan;
    }

    /// <summary>Right Touch controller laser and trigger click implementation.</summary>
    public sealed class VolumeSTCubeQuestRayInteractor : MonoBehaviour
    {
        public Action TogglePanelRequested;
        public float maxDistance = 12.0f;
        public Ray PointerRay { get; private set; }
        public bool TriggerHeld { get; private set; }
        public bool TriggerPressed { get; private set; }
        public bool TriggerReleased { get; private set; }
        public bool GripHeld { get; private set; }
        public bool GripPressed { get; private set; }
        public bool GripReleased { get; private set; }

        private InputDevice device;
        private LineRenderer laser;
        private VolumeSTCubeQuestClickTarget hovered;
        private bool previousTrigger;
        private bool previousGrip;
        private bool previousSecondary;

        private void Awake()
        {
            laser = gameObject.AddComponent<LineRenderer>();
            laser.positionCount = 2;
            laser.useWorldSpace = true;
            laser.startWidth = 0.006f;
            laser.endWidth = 0.002f;
            laser.startColor = new Color(0.1f, 0.86f, 1.0f, 0.95f);
            laser.endColor = new Color(0.1f, 0.58f, 1.0f, 0.12f);
            Material material = new Material(Shader.Find("Sprites/Default"));
            material.color = Color.white;
            laser.material = material;
        }

        private void Update()
        {
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                UpdateDesktopPointer();
                return;
            }
#endif
            if (!device.isValid)
                device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            Ray ray = new Ray(transform.position, transform.forward);
            UpdatePointer(ray, ReadButton(CommonUsages.triggerButton, CommonUsages.trigger));
            UpdateGrip(ReadButton(CommonUsages.gripButton, CommonUsages.grip));

            bool secondary = false;
            device.TryGetFeatureValue(CommonUsages.secondaryButton, out secondary);
            if (secondary && !previousSecondary)
                TogglePanelRequested?.Invoke();
            previousSecondary = secondary;
        }

#if UNITY_EDITOR
        private void UpdateDesktopPointer()
        {
            Camera camera = GetComponent<Camera>();
            if (camera == null)
                camera = Camera.main;
            Ray ray = camera != null
                ? camera.ScreenPointToRay(Input.mousePosition)
                : new Ray(transform.position, transform.forward);
            UpdatePointer(ray, Input.GetMouseButton(0));
            UpdateGrip(Input.GetKey(KeyCode.G) || Input.GetMouseButton(2));

            bool secondary = Input.GetKey(KeyCode.B);
            if (secondary && !previousSecondary)
                TogglePanelRequested?.Invoke();
            previousSecondary = secondary;
        }
#endif

        private void UpdateGrip(bool grip)
        {
            GripPressed = grip && !previousGrip;
            GripReleased = !grip && previousGrip;
            GripHeld = grip;
            previousGrip = grip;
        }

        private void UpdatePointer(Ray ray, bool trigger)
        {
            PointerRay = ray;
            float distance = maxDistance;
            VolumeSTCubeQuestClickTarget target = null;
            if (UnityEngine.Physics.Raycast(ray, out UnityEngine.RaycastHit hit, maxDistance, 1 << 5, QueryTriggerInteraction.Collide))
            {
                distance = hit.distance;
                target = hit.collider.GetComponent<VolumeSTCubeQuestClickTarget>();
            }

            if (target != hovered)
            {
                if (hovered != null)
                    hovered.SetHovered(false);
                hovered = target;
                if (hovered != null)
                    hovered.SetHovered(true);
            }

            laser.SetPosition(0, ray.origin);
            laser.SetPosition(1, ray.origin + ray.direction * distance);
            laser.startColor = hovered != null
                ? new Color(1.0f, 0.7f, 0.16f, 1.0f)
                : new Color(0.1f, 0.86f, 1.0f, 0.95f);

            TriggerPressed = trigger && !previousTrigger;
            TriggerReleased = !trigger && previousTrigger;
            TriggerHeld = trigger;
            if (trigger && !previousTrigger && hovered != null)
            {
                hovered.Invoke();
                if (device.TryGetHapticCapabilities(out HapticCapabilities capabilities) && capabilities.supportsImpulse)
                    device.SendHapticImpulse(0, 0.32f, 0.045f);
            }
            previousTrigger = trigger;
        }

        private bool ReadButton(InputFeatureUsage<bool> buttonUsage, InputFeatureUsage<float> axisUsage)
        {
            if (!device.isValid)
                return false;
            if (device.TryGetFeatureValue(buttonUsage, out bool pressed) && pressed)
                return true;
            return device.TryGetFeatureValue(axisUsage, out float value) && value > 0.72f;
        }
    }

    /// <summary>Comfort locomotion and volume rotation for the two Touch controllers.</summary>
    public sealed class VolumeSTCubeQuestLocomotion : MonoBehaviour
    {
        public Action ToggleSlabFrameRequested;
        public Transform head;
        public float moveSpeed = 2.2f;
        public float turnSpeed = 48.0f;

        private InputDevice left;
        private InputDevice right;
        private bool previousReset;
        private bool previousSlabToggle;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private Vector3 initialHeadEuler;

        private void Awake()
        {
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            initialHeadEuler = head != null ? head.localEulerAngles : Vector3.zero;
        }

        private void Update()
        {
#if UNITY_EDITOR
            if (VolumeSTCubeQuestBootstrap.IsDesktopPreviewEnabled)
            {
                UpdateDesktopLocomotion();
                return;
            }
#endif
            if (!left.isValid)
                left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!right.isValid)
                right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

            if (left.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 movement) && head != null)
            {
                Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                Vector3 rightDirection = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
                transform.position += (forward * movement.y + rightDirection * movement.x) * moveSpeed * Time.deltaTime;
            }

            if (right.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turn))
            {
                VolumeControllerObject controller = FindObjectOfType<VolumeControllerObject>();
                VolumeSTCubeQuestSpatialWorkbench spatialWorkbench =
                    FindObjectOfType<VolumeSTCubeQuestSpatialWorkbench>();
                if (controller != null)
                {
                    controller.transform.Rotate(Vector3.up, -turn.x * turnSpeed * Time.deltaTime, Space.World);
                    if (spatialWorkbench == null || !spatialWorkbench.IsBoundaryEditing)
                    {
                        float scale = Mathf.Clamp(controller.transform.localScale.x +
                            turn.y * Time.deltaTime * 0.35f, 0.22f, 0.9f);
                        controller.transform.localScale = Vector3.one * scale;
                    }
                }
            }

            bool reset = false;
            left.TryGetFeatureValue(CommonUsages.primaryButton, out reset);
            if (reset && !previousReset)
            {
                transform.SetPositionAndRotation(initialPosition, initialRotation);
                VolumeSTCubeQuestSpatialWorkbench spatialWorkbench = FindObjectOfType<VolumeSTCubeQuestSpatialWorkbench>();
                if (spatialWorkbench != null)
                    spatialWorkbench.ResetVolumeLayout();
                else
                {
                    VolumeControllerObject controller = FindObjectOfType<VolumeControllerObject>();
                    if (controller != null)
                    {
                        controller.transform.position = new Vector3(0.0f, 3.55f, 0.0f);
                        controller.transform.rotation = Quaternion.identity;
                        controller.transform.localScale = Vector3.one * 0.45f;
                    }
                }
            }
            previousReset = reset;

            bool slabToggle = false;
            left.TryGetFeatureValue(CommonUsages.secondaryButton, out slabToggle);
            if (slabToggle && !previousSlabToggle)
                ToggleSlabFrameRequested?.Invoke();
            previousSlabToggle = slabToggle;
        }

#if UNITY_EDITOR
        private void UpdateDesktopLocomotion()
        {
            if (head == null)
                return;

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 rightDirection = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
            Vector2 movement = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            float speed = Input.GetKey(KeyCode.LeftShift) ? moveSpeed * 2.2f : moveSpeed;
            transform.position += (forward * movement.y + rightDirection * movement.x) * speed * Time.deltaTime;

            if (Input.GetMouseButton(1))
            {
                Vector3 euler = head.localEulerAngles;
                float pitch = euler.x > 180.0f ? euler.x - 360.0f : euler.x;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 2.2f, -80.0f, 80.0f);
                float yaw = euler.y + Input.GetAxis("Mouse X") * 2.6f;
                head.localRotation = Quaternion.Euler(pitch, yaw, 0.0f);
            }

            // Desktop mouse-wheel scaling made the data volume drift away from the
            // Field and its authored boundary planes. Field fitting is controlled by
            // VolumeSTCubeQuestSpatialWorkbench.FrameVolume instead.

            if (Input.GetKeyDown(KeyCode.X))
            {
                transform.SetPositionAndRotation(initialPosition, initialRotation);
                head.localEulerAngles = initialHeadEuler;
                VolumeSTCubeQuestSpatialWorkbench spatialWorkbench = FindObjectOfType<VolumeSTCubeQuestSpatialWorkbench>();
                if (spatialWorkbench != null)
                    spatialWorkbench.ResetVolumeLayout();
            }

            if (Input.GetKeyDown(KeyCode.Y))
                ToggleSlabFrameRequested?.Invoke();
        }
#endif
    }

    public static class VolumeSTCubeQuestBootstrap
    {
        private const string DesktopPreviewEditorPref = "VolumeSTCube.SlabLabDesktopPreview";

        public static bool IsDesktopPreviewEnabled
        {
            get
            {
#if UNITY_EDITOR
                // Desktop Play Mode mirrors the Quest workbench by default. The
                // menu toggle remains available when the legacy desktop UI is needed.
                return UnityEditor.EditorPrefs.GetBool(DesktopPreviewEditorPref, true);
#else
                return false;
#endif
            }
        }

        private static bool ShouldInstall
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return true;
#elif UNITY_EDITOR
                return IsDesktopPreviewEnabled;
#else
                return false;
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterCompatibilitySweep()
        {
            if (!ShouldInstall)
                return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (ShouldInstall)
                VolumeSTCubeQuestCompatibilityGuard.SuppressDesktopOnlyBehaviours();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!ShouldInstall)
                return;
            if (UnityEngine.Object.FindObjectOfType<VolumeSTCubeQuestSpatialWorkbench>() != null)
                return;

            foreach (Canvas existingCanvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
                existingCanvas.gameObject.SetActive(false);

            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Quest Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }

            CameraController legacyController = camera.GetComponent<CameraController>();
            if (legacyController != null)
                legacyController.enabled = false;
            camera.orthographic = false;
            camera.nearClipPlane = 0.035f;
            camera.farClipPlane = 250.0f;
#if UNITY_EDITOR
            // Keep the normal Game view usable while Quest Link/OpenXR is connected.
            // The Android player still renders to both headset eyes below.
            camera.stereoTargetEye = StereoTargetEyeMask.None;
#else
            camera.stereoTargetEye = StereoTargetEyeMask.Both;
#endif
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f, 1.0f);

            GameObject rig = new GameObject("VolumeSTCube Quest XR Rig");
#if UNITY_EDITOR
            rig.name = "VolumeSTCube Slab Lab Desktop Preview";
            rig.transform.position = Vector3.zero;
#else
            rig.transform.position = new Vector3(0.0f, -0.35f, -8.5f);
#endif
            camera.transform.SetParent(rig.transform, false);
#if UNITY_EDITOR
            camera.transform.localPosition = new Vector3(0.0f, 1.6f, 0.0f);
#else
            camera.transform.localPosition = Vector3.zero;
#endif
            camera.transform.localRotation = Quaternion.identity;

#if UNITY_EDITOR
            VolumeSTCubeQuestRayInteractor ray = camera.gameObject.GetComponent<VolumeSTCubeQuestRayInteractor>();
            if (ray == null)
                ray = camera.gameObject.AddComponent<VolumeSTCubeQuestRayInteractor>();
#else
            VolumeSTCubeXRTrackedNode headTracker = camera.gameObject.GetComponent<VolumeSTCubeXRTrackedNode>();
            if (headTracker == null)
                headTracker = camera.gameObject.AddComponent<VolumeSTCubeXRTrackedNode>();
            headTracker.node = XRNode.Head;

            GameObject leftHand = new GameObject("Quest Left Controller");
            leftHand.transform.SetParent(rig.transform, false);
            leftHand.AddComponent<VolumeSTCubeXRTrackedNode>().node = XRNode.LeftHand;

            GameObject rightHand = new GameObject("Quest Right Controller");
            rightHand.transform.SetParent(rig.transform, false);
            rightHand.AddComponent<VolumeSTCubeXRTrackedNode>().node = XRNode.RightHand;
            VolumeSTCubeQuestRayInteractor ray = rightHand.AddComponent<VolumeSTCubeQuestRayInteractor>();
#endif

            Transform leftControllerTransform = null;
#if !UNITY_EDITOR
            leftControllerTransform = leftHand.transform;
#endif

            VolumeSTCubeQuestLocomotion locomotion = rig.AddComponent<VolumeSTCubeQuestLocomotion>();
            locomotion.head = camera.transform;
            rig.AddComponent<VolumeSTCubeQuestCompatibilityGuard>();

            VolumeSTCubeQuestSpatialWorkbench workbench = rig.AddComponent<VolumeSTCubeQuestSpatialWorkbench>();
            workbench.Initialize(camera, ray, leftControllerTransform);
            ray.TogglePanelRequested = workbench.TogglePanel;
            locomotion.ToggleSlabFrameRequested = workbench.ToggleSlabFrame;

#if !UNITY_EDITOR
            rig.AddComponent<VolumeSTCubeQuestTrackingOrigin>();
#endif
        }
    }

    [DefaultExecutionOrder(-9000)]
    public sealed class VolumeSTCubeQuestCompatibilityGuard : MonoBehaviour
    {
        private int nextSweepFrame;

        private void Awake()
        {
            SuppressDesktopOnlyBehaviours();
        }

        private void Start()
        {
            // RuntimeInitializeOnLoad callbacks can create the legacy integration
            // after this guard's Awake. Start still runs before any first Update.
            SuppressDesktopOnlyBehaviours();
        }

        private void LateUpdate()
        {
            if (Time.frameCount < nextSweepFrame)
                return;
            nextSweepFrame = Time.frameCount + 30;
            SuppressDesktopOnlyBehaviours();
        }

        internal static void SuppressDesktopOnlyBehaviours()
        {
            VolumeSTCubeMatPlotWorkbench[] desktopWorkbenches = FindObjectsOfType<VolumeSTCubeMatPlotWorkbench>();
            for (int index = 0; index < desktopWorkbenches.Length; index++)
                desktopWorkbenches[index].gameObject.SetActive(false);

            VolumeSTCubeSceneIntegration[] integrations = FindObjectsOfType<VolumeSTCubeSceneIntegration>();
            for (int index = 0; index < integrations.Length; index++)
                integrations[index].enabled = false;

            MonoBehaviour[] behaviours = FindObjectsOfType<MonoBehaviour>();
            for (int index = 0; index < behaviours.Length; index++)
            {
                MonoBehaviour behaviour = behaviours[index];
                if (behaviour == null)
                    continue;

                string typeName = behaviour.GetType().Name;
                if (typeName == "TClipper" || typeName == "MapMouseTrigger")
                    behaviour.enabled = false;
                else if (typeName == "AxisContainer" || typeName == "Map" || typeName == "UpperPlane")
                    behaviour.gameObject.SetActive(false);
            }

            Canvas[] canvases = FindObjectsOfType<Canvas>();
            for (int index = 0; index < canvases.Length; index++)
            {
                Canvas current = canvases[index];
                if (current.GetComponentInParent<VolumeSTCubeQuestWorkbench>() == null &&
                    current.GetComponentInParent<VolumeSTCubeQuestSpatialWorkbench>() == null)
                    current.gameObject.SetActive(false);
            }

            TextMesh[] labels = FindObjectsOfType<TextMesh>();
            for (int index = 0; index < labels.Length; index++)
            {
                TextMesh label = labels[index];
                if (label.GetComponentInParent<VolumeSTCubeQuestSpatialWorkbench>() == null)
                    label.gameObject.SetActive(false);
            }

            TMPro.TMP_Text[] legacyTmpLabels = FindObjectsOfType<TMPro.TMP_Text>();
            for (int index = 0; index < legacyTmpLabels.Length; index++)
            {
                TMPro.TMP_Text label = legacyTmpLabels[index];
                if (label.GetComponentInParent<VolumeSTCubeQuestSpatialWorkbench>() == null)
                    label.gameObject.SetActive(false);
            }

            string[] legacyObjectNames = { "Map", "Map Text", "Upper Cliper", "AxisContainer", "TimeRangeText" };
            for (int index = 0; index < legacyObjectNames.Length; index++)
            {
                GameObject legacy = GameObject.Find(legacyObjectNames[index]);
                if (legacy != null)
                    legacy.SetActive(false);
            }
        }
    }

    public sealed class VolumeSTCubeQuestTrackingOrigin : MonoBehaviour
    {
        private IEnumerator Start()
        {
            yield return null;
            List<XRInputSubsystem> inputSubsystems = new List<XRInputSubsystem>();
            SubsystemManager.GetInstances(inputSubsystems);
            for (int i = 0; i < inputSubsystems.Count; i++)
            {
                XRInputSubsystem subsystem = inputSubsystems[i];
                if (subsystem != null && subsystem.running)
                    subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            }
        }
    }
}
