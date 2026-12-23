using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum XRTurnMode { Off, Snap, Smooth }

/// <summary>Runtime handedness and seated tracking-origin settings for the local XR player.</summary>
public sealed class XRPlayerModeSettings : MonoBehaviour
{
    [SerializeField] private XROrigin xrOrigin;
    [SerializeField] private SimulatedHand leftHand;
    [SerializeField] private SimulatedHand rightHand;
    [SerializeField, Min(0.8f)] private float simulatorEyeHeight = 1.6f;
    [SerializeField, Min(0.8f)] private float seatedEyeHeight = 1.2f;
    [SerializeField] private bool leftHandedMode;
    [SerializeField] private bool seatedMode;
    [SerializeField] private XRTurnMode turnMode = XRTurnMode.Snap;
    [SerializeField] private bool comfortVignette = true;
    [SerializeField, Range(15f, 60f)] private float snapAngle = 30f;
    [SerializeField, Min(30f)] private float smoothTurnSpeed = 90f;

    private InputAction turnAction;
    private bool snapAxisHeld;
    private Volume comfortVolume;
    private VolumeProfile runtimeVolumeProfile;
    private Vignette vignette;
    private float vignetteAmount;

    public bool LeftHandedMode => leftHandedMode;
    public bool SeatedMode => seatedMode;
    public XRTurnMode TurnMode => turnMode;
    public bool ComfortVignette => comfortVignette;

    private void Awake()
    {
        RangeSaveStore.RangeSaveData save = RangeSaveStore.Load();
        leftHandedMode = save.leftHandedMode;
        seatedMode = save.seatedMode;
        turnMode = (XRTurnMode)Mathf.Clamp(save.turnMode, 0, 2);
        comfortVignette = save.comfortVignette;
        InputActionAsset actions = leftHand != null ? leftHand.ControllerInputActions : null;
        if (actions != null)
        {
            turnAction = actions.FindAction("XRI Left Locomotion/Turn", false);
            turnAction?.Enable();
        }
        ApplySettings();
        SetupComfortVignette();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f1Key.wasPressedThisFrame)
        {
            SetLeftHandedMode(!leftHandedMode);
        }

        if (keyboard != null && keyboard.f2Key.wasPressedThisFrame)
        {
            SetSeatedMode(!seatedMode);
        }

        float turn = turnAction != null && turnAction.enabled
            ? turnAction.ReadValue<Vector2>().x
            : 0f;
        if (keyboard != null)
            turn = Mathf.Clamp(turn + (keyboard.eKey.isPressed ? 1f : 0f) -
                (keyboard.qKey.isPressed ? 1f : 0f), -1f, 1f);

        bool turning = Mathf.Abs(turn) > 0.2f;
        if (turnMode == XRTurnMode.Snap)
        {
            if (Mathf.Abs(turn) >= 0.7f && !snapAxisHeld)
                RotateOrigin(Mathf.Sign(turn) * snapAngle);
            snapAxisHeld = Mathf.Abs(turn) >= 0.7f;
        }
        else if (turnMode == XRTurnMode.Smooth)
        {
            snapAxisHeld = false;
            if (turning)
                RotateOrigin(turn * smoothTurnSpeed * Time.unscaledDeltaTime);
        }
        else
        {
            snapAxisHeld = false;
        }

        float targetVignette = comfortVignette && turning && turnMode != XRTurnMode.Off ? 0.42f : 0f;
        vignetteAmount = Mathf.MoveTowards(vignetteAmount, targetVignette, Time.unscaledDeltaTime * 2.5f);
        if (vignette != null)
            vignette.intensity.value = vignetteAmount;
    }

    public void SetLeftHandedMode(bool enabled)
    {
        leftHandedMode = enabled;
        ApplySettings();
        SaveSettings();
    }

    public void SetSeatedMode(bool enabled)
    {
        seatedMode = enabled;
        ApplySettings();
        SaveSettings();
    }

    public void SetTurnMode(XRTurnMode mode)
    {
        turnMode = mode;
        snapAxisHeld = false;
        SaveSettings();
    }

    public void SetComfortVignette(bool enabled)
    {
        comfortVignette = enabled;
        SaveSettings();
    }

    private void SaveSettings()
    {
        RangeSaveStore.RangeSaveData save = RangeSaveStore.Load();
        save.leftHandedMode = leftHandedMode;
        save.seatedMode = seatedMode;
        save.turnMode = (int)turnMode;
        save.comfortVignette = comfortVignette;
        RangeSaveStore.Save();
    }

    private void RotateOrigin(float angle)
    {
        if (xrOrigin != null)
            xrOrigin.RotateAroundCameraUsingOriginUp(angle);
    }

    private void SetupComfortVignette()
    {
        if (xrOrigin == null || xrOrigin.Camera == null)
            return;
        comfortVolume = GetComponent<Volume>();
        if (comfortVolume == null)
            comfortVolume = gameObject.AddComponent<Volume>();
        runtimeVolumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        runtimeVolumeProfile.name = "Runtime Comfort Vignette";
        vignette = runtimeVolumeProfile.Add<Vignette>(true);
        vignette.active = true;
        vignette.intensity.Override(0f);
        vignette.smoothness.Override(0.72f);
        comfortVolume.isGlobal = true;
        comfortVolume.priority = 100f;
        comfortVolume.profile = runtimeVolumeProfile;

        UniversalAdditionalCameraData cameraData = xrOrigin.Camera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData != null)
            cameraData.renderPostProcessing = true;
    }

    private void OnDestroy()
    {
        if (turnAction != null)
            turnAction.Disable();
        if (runtimeVolumeProfile != null)
            Destroy(runtimeVolumeProfile);
    }

    private void ApplySettings()
    {
        if (leftHand != null)
            leftHand.SetDominantHand(leftHandedMode);
        if (rightHand != null)
            rightHand.SetDominantHand(!leftHandedMode);

        if (xrOrigin == null)
            return;

        bool editorSimulatorNeedsHeight = Application.isEditor && !XRSettings.isDeviceActive;
        float cameraOffset = seatedMode
            ? seatedEyeHeight
            : (editorSimulatorNeedsHeight ? simulatorEyeHeight : 0f);

        xrOrigin.CameraYOffset = cameraOffset;
        xrOrigin.RequestedTrackingOriginMode = seatedMode
            ? XROrigin.TrackingOriginMode.Device
            : XROrigin.TrackingOriginMode.Floor;

        if (xrOrigin.CameraFloorOffsetObject != null)
        {
            Transform offset = xrOrigin.CameraFloorOffsetObject.transform;
            Vector3 localPosition = offset.localPosition;
            localPosition.y = cameraOffset;
            offset.localPosition = localPosition;
        }
    }
}
