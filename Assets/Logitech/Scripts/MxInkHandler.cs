// MxInkHandler.cs
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;    // 读取 tip/grab 等按键
using XR = UnityEngine.XR;        // 给 XR 命名空间起别名

public class MxInkHandler : StylusHandler
{
    [Header("Visuals & Actions")]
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

    private float _hapticClickDuration = 0.011f;
    private float _hapticClickAmplitude = 1.0f;

    private enum SetupPhase { None, Calibrating, CornerPicking }
    private SetupPhase setupPhase = SetupPhase.None;

    private const float LONG_PRESS_DURATION = 3f;
    private float pressStartTime;
    private bool isPressingBoth = false;
    private int calibrationCount = 0;
    private int cornerCount = 0;
    private bool grabWasPressed = false;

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
        // （可选）处理 Logitech 笔的断连/重连
    }

    void Update()
    {
        // —— 1. 同步 Stylus 状态 ——  
        _stylus.inkingPose.position = transform.position;
        _stylus.inkingPose.rotation = transform.rotation;
        _stylus.tip_value = _tipActionRef.action.ReadValue<float>();
        _stylus.cluster_middle_value = _middleActionRef.action.ReadValue<float>();
        _stylus.cluster_front_value = _grabActionRef.action.IsPressed();
        _stylus.cluster_back_value = _optionActionRef.action.IsPressed();

        // （可选）可视化按键反馈  
        if (_tip) _tip.GetComponent<MeshRenderer>().material.color = _stylus.tip_value > 0 ? active_color : default_color;
        if (_cluster_front) _cluster_front.GetComponent<MeshRenderer>().material.color = _stylus.cluster_front_value ? active_color : default_color;
        if (_cluster_middle) _cluster_middle.GetComponent<MeshRenderer>().material.color = _stylus.cluster_middle_value > 0 ? active_color : default_color;
        if (_cluster_back) _cluster_back.GetComponent<MeshRenderer>().material.color = _stylus.cluster_back_value ? active_color : default_color;

        // —— 2. Grab 短按进入“校准”阶段 ——  
        if (_stylus.cluster_front_value && !grabWasPressed && setupPhase == SetupPhase.None)
        {
            grabWasPressed = true;
            TriggerHapticClick();
            setupPhase = SetupPhase.Calibrating;
            calibrationCount = 0;
            desktopManager.EnterSetupMode();
        }
        if (!_stylus.cluster_front_value)
            grabWasPressed = false;

        // —— 3. Grab + Tip 长按检测 ——  
        bool bothPressed = _stylus.cluster_front_value && _stylus.tip_value > 0;
        if (bothPressed && !isPressingBoth)
        {
            isPressingBoth = true;
            pressStartTime = Time.time;
        }
        if (!bothPressed && isPressingBoth)
            isPressingBoth = false;

        if (bothPressed && isPressingBoth && Time.time - pressStartTime >= LONG_PRESS_DURATION)
        {
            isPressingBoth = false;

            if (setupPhase == SetupPhase.Calibrating)
            {
                desktopManager.AddCalibrationSample(_stylus.inkingPose.position);
                calibrationCount++;
                TriggerHapticClick();

                if (calibrationCount >= 3)
                {
                    setupPhase = SetupPhase.CornerPicking;
                    cornerCount = 0;
                    StartCoroutine(StrongVibrate(2f));
                }
            }
            else if (setupPhase == SetupPhase.CornerPicking)
            {
                desktopManager.AddCornerPoint(_stylus.inkingPose.position);
                cornerCount++;
                TriggerHapticClick();

                if (cornerCount >= 2)
                {
                    desktopManager.CreateDesktopFromCorners();
                    setupPhase = SetupPhase.None;
                }
            }
        }
    }

    /// <summary>轻微点击反馈</summary>
    public void TriggerHapticClick()
    {
        TriggerHapticPulse(_hapticClickAmplitude, _hapticClickDuration);
    }

    /// <summary>发送 XR 端的振动脉冲（显式用 XR.InputDevice）</summary>
    public void TriggerHapticPulse(float amplitude, float duration)
    {
        XR.XRNode xrNode = _stylus.isOnRightHand ? XR.XRNode.RightHand : XR.XRNode.LeftHand;
        XR.InputDevice xrDevice = XR.InputDevices.GetDeviceAtXRNode(xrNode);
        if (xrDevice.isValid)
            xrDevice.SendHapticImpulse(0, amplitude, duration);
    }

    /// <summary>强震：分 0.1s 脉冲，持续 totalDuration</summary>
    private IEnumerator StrongVibrate(float totalDuration)
    {
        float endTime = Time.time + totalDuration;
        while (Time.time < endTime)
        {
            TriggerHapticPulse(1.0f, 0.1f);
            yield return new WaitForSeconds(0.1f);
        }
    }

    public override bool CanDraw()
    {
        // 在任何设置阶段都禁用绘图
        return setupPhase == SetupPhase.None && base.CanDraw();
    }
}

