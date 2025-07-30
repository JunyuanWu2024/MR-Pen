using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using XR = UnityEngine.XR;

public class MxInkHandler : StylusHandler
{
    [Header("Visuals")]
    public Color active_color = Color.gray;
    public Color default_color = Color.black;

    [SerializeField] private InputActionReference _tipActionRef;
    [SerializeField] private InputActionReference _grabActionRef;
    [SerializeField] private InputActionReference _optionActionRef;
    [SerializeField] private InputActionReference _middleActionRef;

    [SerializeField] private GameObject _tip;
    [SerializeField] private GameObject _cluster_front;
    [SerializeField] private GameObject _cluster_middle;
    [SerializeField] private GameObject _cluster_back;

    [Header("Desktop Setup")]
    [SerializeField] private DesktopSetupManager desktopManager;

    private enum SetupPhase { None, Calibrating, CornerPicking }
    private SetupPhase setupPhase = SetupPhase.None;

    private const float LONG_PRESS_DURATION = 3f;
    private float pressStartTime;
    private bool isPressingBoth;
    private int calibrationCount, cornerCount;
    private bool grabWasPressed, tipWasPressed;

    private const float REDO_LONG_PRESS = 3f;
    private float redoPressStartTime;
    private bool isRedoPressing;

    private float _hapticClickDuration = 0.011f;
    private float _hapticClickAmplitude = 1.0f;

    private bool _poseOverridden = false;

    private void Awake()
    {
        _tipActionRef.action.Enable();
        _grabActionRef.action.Enable();
        _optionActionRef.action.Enable();
        _middleActionRef.action.Enable();
        InputSystem.onDeviceChange += OnDeviceChange;
    }

    private void OnDestroy()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
    }

    private void OnDeviceChange(UnityEngine.InputSystem.InputDevice device, InputDeviceChange change)
    {
        // 可选：设备断连/重连处理
    }

    /// <summary>
    /// 外部调用，用来覆盖当前笔尖的世界位姿，并投影到校准平面
    /// </summary>
    public void OverridePenPose(Vector3 worldPos, Quaternion worldRot)
    {
        // 1. 先把未投影的顶点保存在 local 变量里
        Vector3 rawPos = worldPos;

        // 2. 计算投影所需的 plane origin/normal
        Vector3 origin = desktopManager.PlaneOrigin;
        Vector3 normal = desktopManager.PlaneNormal;

        // 3. 计算原始点到平面的距离
        float dist = Vector3.Dot(rawPos - origin, normal);

        // 4. 计算投影后的位置
        Vector3 projected = rawPos - normal * dist;

        // 5. 打日志，确认数值
        // Debug.Log($"[MxInkHandler] OVERRIDE called: raw={rawPos:F3}, distToPlane={dist:F3}, proj={projected:F3}");

        // 6. 用投影后的位置来覆盖
        worldPos = projected;
        transform.SetPositionAndRotation(worldPos, worldRot);
        _stylus.inkingPose = new Pose(worldPos, worldRot);
        _poseOverridden = true;
    }

    void Update()
    {
        // 先处理覆盖的位姿
        if (!_poseOverridden)
        {
            _stylus.inkingPose.position = transform.position;
            _stylus.inkingPose.rotation = transform.rotation;
        }
        else
        {
            _poseOverridden = false;
        }

        // 更新输入状态
        _stylus.tip_value = _tipActionRef.action.ReadValue<float>();
        _stylus.cluster_middle_value = _middleActionRef.action.ReadValue<float>();
        _stylus.cluster_front_value = _grabActionRef.action.IsPressed();
        _stylus.cluster_back_value = _optionActionRef.action.IsPressed();

        // 更新指示器颜色
        if (_tip) _tip.GetComponent<MeshRenderer>().material.color = _stylus.tip_value > 0 ? active_color : default_color;
        if (_cluster_front) _cluster_front.GetComponent<MeshRenderer>().material.color = _stylus.cluster_front_value ? active_color : default_color;
        if (_cluster_middle) _cluster_middle.GetComponent<MeshRenderer>().material.color = _stylus.cluster_middle_value > 0 ? active_color : default_color;
        if (_cluster_back) _cluster_back.GetComponent<MeshRenderer>().material.color = _stylus.cluster_back_value ? active_color : default_color;

        // Redo 长按（Option 键）
        if (_stylus.cluster_back_value && !isRedoPressing)
        {
            isRedoPressing = true;
            redoPressStartTime = Time.time;
        }
        if (!_stylus.cluster_back_value) isRedoPressing = false;
        if (_stylus.cluster_back_value && isRedoPressing && Time.time - redoPressStartTime >= REDO_LONG_PRESS)
        {
            isRedoPressing = false;
            desktopManager.RedoSetup();
        }


            // 进入校准模式（短按 Grip）
            if (_stylus.cluster_front_value && !grabWasPressed && setupPhase == SetupPhase.None)
            {
                grabWasPressed = true;
                if (desktopManager.EnterSetupMode())
                {
                    TriggerHapticClick();
                    setupPhase = SetupPhase.Calibrating;
                    calibrationCount = cornerCount = 0;
                    Debug.Log($"[MxInkHandler] → Calibrating (0/3)");
                }
            }
            if (!_stylus.cluster_front_value) grabWasPressed = false;

            // Calibrating: 长按 Grip+Tip 三秒取点
            bool both = _stylus.cluster_front_value && _stylus.tip_value > 0;
            if (both && !isPressingBoth) { isPressingBoth = true; pressStartTime = Time.time; }
            if (!both && isPressingBoth) isPressingBoth = false;
            if (both && isPressingBoth && Time.time - pressStartTime >= LONG_PRESS_DURATION)
            {
                isPressingBoth = false;
                if (setupPhase == SetupPhase.Calibrating && calibrationCount < 3)
                {
                    desktopManager.AddCalibrationSample(_stylus.inkingPose.position);
                    calibrationCount++;
                    TriggerHapticClick();
                    Debug.Log($"[MxInkHandler] Calibrated point {calibrationCount}/3");
                    if (calibrationCount == 3)
                    {
                        desktopManager.FitPlane();
                        setupPhase = SetupPhase.CornerPicking;
                        tipWasPressed = true;
                        StartCoroutine(StrongVibrate(2f));
                        Debug.Log("[MxInkHandler] → CornerPicking");
                    }
                }
            }

            // CornerPicking: 点按 Tip 选取角点
            if (_stylus.tip_value > 0 && !tipWasPressed && setupPhase == SetupPhase.CornerPicking)
            {
                tipWasPressed = true;
                if (cornerCount < 4)
                {
                    desktopManager.AddRectCorner(_stylus.inkingPose.position);
                    cornerCount++;
                    TriggerHapticClick();
                    Debug.Log($"[MxInkHandler] Corner point {cornerCount}/4");
                    if (cornerCount == 4)
                    {
                        desktopManager.CreateRectangleFromCorners();
                        setupPhase = SetupPhase.None;
                        Debug.Log("[MxInkHandler] → Setup complete");
                    }
                }
            }
            if (_stylus.tip_value <= 0) tipWasPressed = false;
        }

    public override bool CanDraw() => setupPhase == SetupPhase.None && base.CanDraw();

    public void TriggerHapticClick() => TriggerHapticPulse(_hapticClickAmplitude, _hapticClickDuration);

    public void TriggerHapticPulse(float amp, float dur)
    {
        XR.XRNode xrNode = _stylus.isOnRightHand ? XR.XRNode.RightHand : XR.XRNode.LeftHand;
        var xrDevice = InputDevices.GetDeviceAtXRNode(xrNode);
        if (xrDevice.isValid) xrDevice.SendHapticImpulse(0, amp, dur);
    }

    private IEnumerator StrongVibrate(float totalDuration)
    {
        float end = Time.time + totalDuration;
        while (Time.time < end)
        {
            TriggerHapticPulse(1f, 0.1f);
            yield return new WaitForSeconds(0.1f);
        }
    }
}
