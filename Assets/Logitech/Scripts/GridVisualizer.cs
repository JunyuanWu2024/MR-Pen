using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(GridVisualizer))]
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
    [Tooltip("绘制网格线的材质（应设置为 Transparent 渲染模式）")]
    public Material lineMaterial;

    void Awake()
    {
        if (lineMaterial != null)
        {
            // 配置材质为透明队列
            lineMaterial.renderQueue = (int)RenderQueue.Transparent;
            // 设置混合模式：SrcAlpha * src + (1 - SrcAlpha) * dst
            lineMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            // 关闭深度写入
            lineMaterial.SetInt("_ZWrite", 0);
            // 开关关键词进入 Alpha Blending
            lineMaterial.DisableKeyword("_ALPHATEST_ON");
            lineMaterial.EnableKeyword("_ALPHABLEND_ON");
            lineMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }
    }

    void Update()
    {
        if (desktopManager == null || stylus == null) return;
        // 刷新对象池中的抓取点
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

        // 绑定材质并开始绘制
        lineMaterial.SetPass(0);
        GL.PushMatrix();
        GL.MultMatrix(Matrix4x4.identity);
        GL.Begin(GL.LINES);

        int cx = desktopManager.GridCountX;
        int cz = desktopManager.GridCountZ;
        int cy = desktopManager.GridCountY;
        int layerSize = cx * cz;

        var activeSet = new HashSet<int>(desktopManager.LastActiveIndices);

        Vector3 stylusPos = stylus.CurrentState.inkingPose.position;
        float radius = showRadius;

        foreach (int idx in activeSet)
        {
            int iy = idx / layerSize;
            int rem = idx % layerSize;
            int ix = rem / cz;
            int iz = rem % cz;

            Vector3 p = desktopManager.gridPoints[idx];

            // Z 方向连接
            if (iz + 1 < cz && activeSet.Contains(idx + 1))
            {
                Vector3 q = desktopManager.gridPoints[idx + 1];
                DrawLineWithDistanceFade(p, q, stylusPos, radius);
            }
            // X 方向连接
            if (ix + 1 < cx && activeSet.Contains(idx + cz))
            {
                Vector3 q = desktopManager.gridPoints[idx + cz];
                DrawLineWithDistanceFade(p, q, stylusPos, radius);
            }
            // Y 方向连接
            if (iy + 1 < cy && activeSet.Contains(idx + layerSize))
            {
                Vector3 q = desktopManager.gridPoints[idx + layerSize];
                DrawLineWithDistanceFade(p, q, stylusPos, radius);
            }
        }

        GL.End();
        GL.PopMatrix();
    }

    /// <summary>
    /// 根据两端点与笔尖的平均距离，计算透明度并绘制线段。
    /// </summary>
    private void DrawLineWithDistanceFade(Vector3 p, Vector3 q, Vector3 stylusPos, float radius)
    {
        float d1 = Vector3.Distance(p, stylusPos);
        float d2 = Vector3.Distance(q, stylusPos);
        float avg = (d1 + d2) * 0.5f;
        float alpha = 1f - Mathf.Clamp01(avg / radius);
        GL.Color(new Color(1f, 1f, 1f, alpha));
        GL.Vertex(p);
        GL.Vertex(q);
    }
}
