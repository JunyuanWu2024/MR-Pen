using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

public class DeviceHandler : MonoBehaviour
{
    public GameObject LeftHand;
    public GameObject RightHand;

    private void Awake()
    {
        InputDevices.deviceConnected += DeviceConnected;
        InputDevices.deviceDisconnected += DeviceDisconnected;
        var devices = new List<InputDevice>();
        InputDevices.GetDevices(devices);
        foreach (var d in devices)
            DeviceConnected(d);
    }

    private void OnDestroy()
    {
        InputDevices.deviceConnected -= DeviceConnected;
    }

    private void DeviceDisconnected(InputDevice device)
    {
        Debug.Log($"Device disconnected: {device.name}");
        if (device.name.ToLower().Contains("logitech"))
        {
            LeftHand.SetActive(false);
            RightHand.SetActive(false);
        }
    }

    private void DeviceConnected(InputDevice device)
    {
        Debug.Log($"Device connected: {device.name}");
        if (device.name.ToLower().Contains("logitech"))
        {
            bool right = (device.characteristics & InputDeviceCharacteristics.Right) != 0;
            LeftHand.SetActive(!right);
            RightHand.SetActive(right);

            var stylus = FindFirstObjectByType<MxInkHandler>();
            if (stylus)
            {
                stylus.SetHandedness(right);
                var drawer = FindFirstObjectByType<LineDrawing>();
                if (drawer) drawer.Stylus = stylus;
            }
        }
    }
}

