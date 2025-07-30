using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

public class LogitechPenProvider : MonoBehaviour
{
    [Tooltip("拖你的 MxInkHandler 对象进来")]
    public MxInkHandler stylus;

    InputDevice logiDevice;

    void Start()
    {
        // 首次找出那个 Logitech 笔设备
        var devices = new List<InputDevice>();
        InputDevices.GetDevices(devices);
        foreach (var d in devices)
        {
            if (d.name.ToLower().Contains("logitech"))
            {
                logiDevice = d;
                Debug.Log("[PenProvider] 找到 Logitech 设备: " + d.name);
                break;
            }
        }
    }

    void Update()
    {
        if (!logiDevice.isValid) return;

        // 从笔设备上读 Position & Rotation
        if (logiDevice.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos)
         && logiDevice.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
        {
            // 调用 MxInkHandler 的覆盖接口
            stylus.OverridePenPose(pos, rot);
        }
    }
}
