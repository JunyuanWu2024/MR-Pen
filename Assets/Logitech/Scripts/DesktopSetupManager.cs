// DesktopSetupManager.cs
using System.Collections.Generic;
using UnityEngine;

public class DesktopSetupManager : MonoBehaviour
{
    [SerializeField] private GameObject debugPointPrefab;
    [SerializeField] private GameObject confirmedDesktopPrefab;

    private List<Vector3> calibrationSamples = new List<Vector3>();
    private List<Vector3> cornerPoints = new List<Vector3>();

    private Vector3 planeOrigin;
    private Vector3 planeNormal;
    private Vector3 planeXAxis;
    private Vector3 planeYAxis;

    private bool isSetting = false;

    public void EnterSetupMode()
    {
        calibrationSamples.Clear();
        cornerPoints.Clear();
        isSetting = true;
    }

    public bool IsSetting() => isSetting;

    /// <summary>收集三个校准样本，拟合平面</summary>
    public void AddCalibrationSample(Vector3 pos)
    {
        if (calibrationSamples.Count >= 3) return;
        calibrationSamples.Add(pos);
        Instantiate(debugPointPrefab, pos, Quaternion.identity);

        if (calibrationSamples.Count == 3)
        {
            var p0 = calibrationSamples[0];
            var p1 = calibrationSamples[1];
            var p2 = calibrationSamples[2];
            planeNormal = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            planeOrigin = (p0 + p1 + p2) / 3f;
            planeXAxis = (p1 - p0).normalized;
            planeYAxis = Vector3.Cross(planeNormal, planeXAxis).normalized;
        }
    }

    /// <summary>投影并记录对角点 A、D</summary>
    public void AddCornerPoint(Vector3 pos)
    {
        if (cornerPoints.Count >= 2) return;
        Vector3 toPoint = pos - planeOrigin;
        float distNormal = Vector3.Dot(toPoint, planeNormal);
        Vector3 projected = pos - planeNormal * distNormal;
        cornerPoints.Add(projected);
        Instantiate(debugPointPrefab, projected, Quaternion.identity);
    }

    /// <summary>由 A、D 两对角，推算 B、C 并生成最终桌面</summary>
    // DesktopSetupManager.cs（仅列出已修改的方法）
    public void CreateDesktopFromCorners()
    {
        if (cornerPoints.Count < 2) return;

        // 取 A、D 对角点
        Vector3 A = cornerPoints[0];
        Vector3 D = cornerPoints[1];

        // 中心 M
        Vector3 M = (A + D) * 0.5f;

        // 半对角向量 d
        Vector3 halfDiag = (D - A) * 0.5f;

        // 另一条半对角 p = planeNormal × halfDiag
        Vector3 p = Vector3.Cross(planeNormal, halfDiag);

        // 计算正方形的两条边向量 v1=(halfDiag+p) , v2=(halfDiag–p)
        Vector3 v1 = halfDiag + p;
        Vector3 v2 = halfDiag - p;

        // 边长（两向量模长相同）
        float sideLen = v2.magnitude;

        // 旋转：让本地 Z 轴对齐 v2，Y 轴对齐 planeNormal
        Quaternion rot = Quaternion.LookRotation(v2.normalized, planeNormal);

        // 实例化平面并按 sideLen×sideLen 缩放
        var desktop = Instantiate(confirmedDesktopPrefab, M, rot);
        desktop.transform.localScale = new Vector3(sideLen, 0.001f, sideLen);

        isSetting = false;
    }




}
