using System;
using UnityEngine;
using UnityEngine.EventSystems;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class UniversalScreenTouchLook : MonoBehaviour
{
    [System.Serializable]
    public class CameraLookConfig
    {
        [Tooltip("The camera to control.")]
        public Camera camera;

        [Range(0.1f, 5.0f)]
        [Tooltip("Custom sensitivity for this specific camera (1.0 = 1 full FOV per swipe).")]
        public float sensitivity = 1.0f;

        [Range(5f, 100f)]
        [Tooltip("Smoothing response speed.")]
        public float smoothSpeed = 35f;

        [Tooltip("Vertical look constraints for this camera.")]
        public float minPitch = -80f;
        public float maxPitch = 80f;
    }

    [Header("Camera Switcher Integration")]
    [Tooltip("Drag the GameObject with the CameraSwitcherMobile script here.")]
    [SerializeField] private CameraSwitcherMobile cameraSwitcher;

    [Tooltip("Auto-populates and configures cameras matching CameraSwitcherMobile.")]
    [SerializeField] private CameraLookConfig[] cameraConfigs;

    [Header("Dead Zones / Exclusion Areas")]
    [Tooltip("RectTransforms where touches/drags will be completely ignored.")]
    [SerializeField] private RectTransform[] exclusionZones;

    [Header("Axis Inversion")]
    [SerializeField] private bool invertX = false;
    [SerializeField] private bool invertY = false;

    [Header("Editor & Device Debug Visualization")]
    [SerializeField] private bool showGizmos = true;
    [SerializeField] private Color exclusionColor = new Color(1f, 0f, 0f, 0.45f);

    // Active state tracking
    private CameraLookConfig currentActiveConfig;
    private Camera activeCamera;
    private Transform activeCamTransform;

    private float targetRotX;
    private float targetRotY;
    private float currentRotX;
    private float currentRotY;

    private int activeFingerId = -999;

#if UNITY_EDITOR
    private bool isMouseActive = false;

    // Automatically syncs the array whenever you change cameras in the switcher or touch the Inspector
    private void OnValidate()
    {
        SyncConfigsWithSwitcher();
    }

    [ContextMenu("Sync Cameras With Switcher")]
    public void SyncConfigsWithSwitcher()
    {
        if (cameraSwitcher == null || cameraSwitcher.cameras == null) return;

        Camera[] switcherCams = cameraSwitcher.cameras;

        // Resize / transfer configs while preserving any existing custom settings
        CameraLookConfig[] newConfigs = new CameraLookConfig[switcherCams.Length];

        for (int i = 0; i < switcherCams.Length; i++)
        {
            Camera cam = switcherCams[i];
            CameraLookConfig existing = null;

            if (cameraConfigs != null)
            {
                existing = Array.Find(cameraConfigs, c => c != null && c.camera == cam);
            }

            if (existing != null)
            {
                newConfigs[i] = existing;
            }
            else
            {
                newConfigs[i] = new CameraLookConfig
                {
                    camera = cam,
                    sensitivity = 1.0f,
                    smoothSpeed = 35f,
                    minPitch = -80f,
                    maxPitch = 80f
                };
            }
        }

        cameraConfigs = newConfigs;
    }
#endif

    private void Awake()
    {
        UpdateActiveCamera();
    }

    private void Start()
    {
        SyncStartingAngles();
    }

    private void Update()
    {
        // Check if camera switcher toggled the camera hierarchy
        if (activeCamera == null || !activeCamera.gameObject.activeInHierarchy)
        {
            UpdateActiveCamera();
        }

        if (activeCamTransform == null || currentActiveConfig == null) return;

        ProcessTouchInput();

#if UNITY_EDITOR
        if (Input.touchCount == 0)
        {
            ProcessMouseEditorFallback();
        }
#endif

        // Frame-rate independent exponential smoothing using the current camera's speed
        float dt = Time.deltaTime;
        float blend = 1f - Mathf.Exp(-currentActiveConfig.smoothSpeed * dt);

        currentRotX = Mathf.Lerp(currentRotX, targetRotX, blend);
        currentRotY = Mathf.Lerp(currentRotY, targetRotY, blend);

        activeCamTransform.localRotation = Quaternion.Euler(currentRotX, currentRotY, 0f);
    }

    public void UpdateActiveCamera()
    {
        if (cameraConfigs == null || cameraConfigs.Length == 0) return;

        for (int i = 0; i < cameraConfigs.Length; i++)
        {
            CameraLookConfig cfg = cameraConfigs[i];
            if (cfg != null && cfg.camera != null && cfg.camera.gameObject.activeInHierarchy)
            {
                if (activeCamera != cfg.camera)
                {
                    currentActiveConfig = cfg;
                    activeCamera = cfg.camera;
                    activeCamTransform = cfg.camera.transform;
                    SyncStartingAngles();
                }
                return;
            }
        }
    }

    private void SyncStartingAngles()
    {
        if (activeCamTransform == null) return;

        Vector3 euler = activeCamTransform.localEulerAngles;
        targetRotX = NormalizeAngle(euler.x);
        targetRotY = NormalizeAngle(euler.y);

        currentRotX = targetRotX;
        currentRotY = targetRotY;
    }

    private void ProcessTouchInput()
    {
        int touchCount = Input.touchCount;
        if (touchCount == 0)
        {
            activeFingerId = -999;
            return;
        }

        for (int i = 0; i < touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);

            if (touch.phase == TouchPhase.Began)
            {
                if (activeFingerId != -999) continue;

                if (IsPositionInsideAnyExclusionZone(touch.position))
                    continue;

                activeFingerId = touch.fingerId;
            }

            if (touch.fingerId == activeFingerId)
            {
                if (touch.phase == TouchPhase.Moved)
                {
                    ApplyLookDelta(touch.deltaPosition.x, touch.deltaPosition.y);
                }
                else if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                {
                    activeFingerId = -999;
                }
                break;
            }
        }
    }

#if UNITY_EDITOR
    private void ProcessMouseEditorFallback()
    {
        if (activeFingerId != -999) return;

        Vector2 mousePos = Input.mousePosition;

        if (Input.GetMouseButtonDown(0))
        {
            if (IsPositionInsideAnyExclusionZone(mousePos)) return;
            isMouseActive = true;
        }

        if (Input.GetMouseButton(0) && isMouseActive)
        {
            float dx = Input.GetAxis("Mouse X") * 15f;
            float dy = Input.GetAxis("Mouse Y") * 15f;
            ApplyLookDelta(dx, dy);
        }

        if (Input.GetMouseButtonUp(0))
        {
            isMouseActive = false;
        }
    }
#endif

    private void ApplyLookDelta(float dx, float dy)
    {
        if (currentActiveConfig == null || activeCamera == null) return;

        float screenW = activeCamera.pixelWidth;
        float screenH = activeCamera.pixelHeight;

        if (screenW <= 0f) screenW = Screen.width > 0 ? Screen.width : 1920f;
        if (screenH <= 0f) screenH = Screen.height > 0 ? Screen.height : 1080f;

        float vFov = 60f;
        float hFov = 60f;

        if (!activeCamera.orthographic)
        {
            vFov = Mathf.Clamp(activeCamera.fieldOfView, 1f, 160f);
            hFov = Camera.VerticalToHorizontalFieldOfView(vFov, activeCamera.aspect);
        }

        float normX = dx / screenW;
        float normY = dy / screenH;

        float signX = invertX ? -1f : 1f;
        float signY = invertY ? -1f : 1f;

        // Apply camera-specific sensitivity and pitch clamps
        targetRotY += normX * hFov * currentActiveConfig.sensitivity * signX;
        targetRotX -= normY * vFov * currentActiveConfig.sensitivity * signY;
        targetRotX = Mathf.Clamp(targetRotX, currentActiveConfig.minPitch, currentActiveConfig.maxPitch);
    }

    public bool IsPositionInsideAnyExclusionZone(Vector2 screenPoint)
    {
        if (exclusionZones == null || exclusionZones.Length == 0) return false;

        for (int i = 0; i < exclusionZones.Length; i++)
        {
            RectTransform zone = exclusionZones[i];
            if (zone == null || !zone.gameObject.activeInHierarchy) continue;

            Canvas canvas = zone.GetComponentInParent<Canvas>();
            Camera uiCamera = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? canvas.worldCamera
                : null;

            if (RectTransformUtility.RectangleContainsScreenPoint(zone, screenPoint, uiCamera))
            {
                return true;
            }
        }

        return false;
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!showGizmos || exclusionZones == null) return;

        Gizmos.color = exclusionColor;
        for (int i = 0; i < exclusionZones.Length; i++)
        {
            RectTransform zone = exclusionZones[i];
            if (zone == null) continue;

            Vector3[] corners = new Vector3[4];
            zone.GetWorldCorners(corners);

            Gizmos.DrawLine(corners[0], corners[1]);
            Gizmos.DrawLine(corners[1], corners[2]);
            Gizmos.DrawLine(corners[2], corners[3]);
            Gizmos.DrawLine(corners[3], corners[0]);

            Handles.color = exclusionColor;
            Handles.DrawSolidRectangleWithOutline(corners, exclusionColor, Color.red);
            Handles.Label(corners[1], $"Exclusion Zone: {zone.name}");
        }
    }
#endif
}