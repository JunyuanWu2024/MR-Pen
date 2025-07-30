// GridVisualizer.cs
using System.Collections.Generic;
using UnityEngine;

public class GridVisualizer : MonoBehaviour
{
    [Header("References")]
    public DesktopSetupManager desktopManager;
    public StylusHandler stylus;

    [Header("Visualization Settings")]
    [Tooltip("可见半径（米）")]
    public float showRadius = 0.2f;
    [Tooltip("网格间距（与 DesktopSetupManager 保持一致）")]
    public float gridSpacing = 0.05f;
    [Tooltip("绘制网格线的材质（Transparent）")]
    public Material lineMaterial;

    void Update()
    {
        if (desktopManager == null || stylus == null) return;
        desktopManager.RefreshPoolAroundStylus(
            stylus.CurrentState.inkingPose.position,
            showRadius
        );
    }

    void OnRenderObject()
    {
        if (desktopManager == null
            || stylus == null
            || lineMaterial == null
            || desktopManager.LastActiveIndices.Count == 0)
            return;

        var activeSet = new HashSet<int>(desktopManager.LastActiveIndices);

        lineMaterial.SetPass(0);
        GL.PushMatrix();
        GL.MultMatrix(Matrix4x4.identity);
        GL.Begin(GL.LINES);

        int cx = desktopManager.GridCountX;
        int cz = desktopManager.GridCountZ;
        int cy = desktopManager.GridCountY;
        int layerSize = cx * cz;

        foreach (int idx in activeSet)
        {
            int iy = idx / layerSize;
            int rem = idx % layerSize;
            int ix = rem / cz;
            int iz = rem % cz;

            Vector3 p = desktopManager.gridPoints[idx];

            // 同层行方向（Z+1）
            if (iz + 1 < cz && activeSet.Contains(idx + 1))
            {
                GL.Vertex(p);
                GL.Vertex(desktopManager.gridPoints[idx + 1]);
            }
            // 同层列方向（+cz）
            if (ix + 1 < cx && activeSet.Contains(idx + cz))
            {
                GL.Vertex(p);
                GL.Vertex(desktopManager.gridPoints[idx + cz]);
            }
            // 垂直层方向（+layerSize）
            if (iy + 1 < cy && activeSet.Contains(idx + layerSize))
            {
                GL.Vertex(p);
                GL.Vertex(desktopManager.gridPoints[idx + layerSize]);
            }
        }

        GL.End();
        GL.PopMatrix();
    }
}
