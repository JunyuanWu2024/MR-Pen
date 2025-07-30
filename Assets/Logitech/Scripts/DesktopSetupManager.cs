// DesktopSetupManager.cs
using System.Collections.Generic;
using UnityEngine;

public class DesktopSetupManager : MonoBehaviour
{
    [Header("Prefabs")]
    [SerializeField] private GameObject debugPointPrefab;
    [SerializeField] private GameObject confirmedDesktopPrefab;
    [SerializeField] private GameObject grabPointPrefab;

    [Header("Pool Settings")]
    [SerializeField] private int poolSize = 200;
    private GameObject[] grabPointPool;

    [Header("Grid Settings")]
    [SerializeField] private float gridSpacingHorizontal = 0.05f;
    [SerializeField] private float gridSpacingVertical = 0.05f;
    [SerializeField] private float gridMaxHeight = 1.0f;

    [Header("Extension Settings")]
    [Tooltip("在原始桌面边界外，按相同间距再扩展出多少米")]
    [SerializeField] private float extensionDistance = 0.0f;

    [HideInInspector] public Vector3[] gridPoints;
    public int GridCountX { get; private set; }
    public int GridCountY { get; private set; }
    public int GridCountZ { get; private set; }

    // 校准 & 调试
    private List<Vector3> calibrationSamples = new List<Vector3>();
    private List<Vector3> rectCorners = new List<Vector3>();
    private List<GameObject> debugPoints = new List<GameObject>();

    // 平面信息
    private Vector3 planeOrigin, planeNormal, planeXAxis, planeYAxis;
    private bool isSetting = false;
    private GameObject currentDesk;

    public Vector3 PlaneOrigin => planeOrigin;
    public Vector3 PlaneNormal => planeNormal;
    public Vector3 PlaneXAxis => planeXAxis;
    public Vector3 PlaneYAxis => planeYAxis;
    public Transform DeskTransform => currentDesk?.transform;

    // 上次激活的格点索引
    private List<int> lastActiveIndices = new List<int>();
    public IReadOnlyList<int> LastActiveIndices => lastActiveIndices;

    // —— 校准流程 —— 
    public bool EnterSetupMode()
    {
        if (currentDesk != null) return false;
        calibrationSamples.Clear();
        rectCorners.Clear();
        isSetting = true;
        ClearDebugPoints();
        return true;
    }

    public void AddCalibrationSample(Vector3 pos)
    {
        if (!isSetting || calibrationSamples.Count >= 3) return;
        calibrationSamples.Add(pos);
        debugPoints.Add(Instantiate(debugPointPrefab, pos, Quaternion.identity));
    }

    public void FitPlane()
    {
        if (!isSetting || calibrationSamples.Count < 3) return;
        var p0 = calibrationSamples[0];
        var p1 = calibrationSamples[1];
        var p2 = calibrationSamples[2];
        planeNormal = Vector3.Cross(p1 - p0, p2 - p0).normalized;
        planeOrigin = (p0 + p1 + p2) / 3f;
        planeXAxis = (p1 - p0).normalized;
        planeYAxis = Vector3.Cross(planeNormal, planeXAxis).normalized;
    }

    public void AddRectCorner(Vector3 pos)
    {
        if (!isSetting || rectCorners.Count >= 4) return;
        float d = Vector3.Dot(pos - planeOrigin, planeNormal);
        Vector3 proj = pos - planeNormal * d;
        rectCorners.Add(proj);
        debugPoints.Add(Instantiate(debugPointPrefab, proj, Quaternion.identity));
    }

    public void CreateRectangleFromCorners()
    {
        if (!isSetting || rectCorners.Count < 4) return;

        Vector3 A = rectCorners[0];
        Vector3 B = rectCorners[1];
        Vector3 D = rectCorners[3];
        Vector3 dirL = (B - A).normalized;
        Vector3 dirW = Vector3.Cross(planeNormal, dirL).normalized;
        float len = Vector3.Distance(A, B);
        float wid = Vector3.Dot(D - A, dirW);

        Vector3 center = A + dirL * (len * 0.5f) + dirW * (wid * 0.5f);
        center.y = planeOrigin.y;
        Quaternion rot = Quaternion.LookRotation(dirW, planeNormal);

        // 实例化桌面并立即脱离任何父级
        currentDesk = Instantiate(confirmedDesktopPrefab, center, rot);
        currentDesk.transform.SetParent(null, true);

        var mf = currentDesk.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            var sz = mf.sharedMesh.bounds.size;
            currentDesk.transform.localScale = new Vector3(len / sz.x, 0.001f, wid / sz.z);
        }
        else
        {
            currentDesk.transform.localScale = new Vector3(len, 0.001f, wid);
        }

        // 1. 计算所有格点位置（包含外扩）
        GenerateGridPointPositions(
            gridSpacingHorizontal,
            gridSpacingVertical,
            gridMaxHeight,
            extensionDistance
        );
        // 2. 初始化对象池
        InitializePointPool();

        isSetting = false;
        ClearDebugPoints();
    }

    public void RedoSetup()
    {
        if (currentDesk != null)
        {
            Destroy(currentDesk);
            currentDesk = null;
        }
        if (grabPointPool != null)
        {
            foreach (var gp in grabPointPool)
                gp.SetActive(false);
        }
        lastActiveIndices.Clear();
    }

    private void ClearDebugPoints()
    {
        foreach (var go in debugPoints)
            if (go) Destroy(go);
        debugPoints.Clear();
    }

    // —— 1. 计算格点位置（扩展边界） —— 
    private void GenerateGridPointPositions(
        float hS, float vS, float maxH, float extDist
    )
    {
        var tf = currentDesk.transform;
        var mf = tf.GetComponent<MeshFilter>();
        Vector3 baseSz = (mf != null && mf.sharedMesh != null)
            ? mf.sharedMesh.bounds.size
            : new Vector3(1f, 0f, 1f);

        float w = baseSz.x * tf.localScale.x;
        float l = baseSz.z * tf.localScale.z;
        float halfW = w * 0.5f;
        float halfL = l * 0.5f;
        float extHalfW = halfW + extDist;
        float extHalfL = halfL + extDist;

        int cx = Mathf.FloorToInt((extHalfW * 2f) / hS) + 1;
        int cz = Mathf.FloorToInt((extHalfL * 2f) / hS) + 1;
        int cy = Mathf.FloorToInt(maxH / vS) + 1;

        GridCountX = cx;
        GridCountY = cy;
        GridCountZ = cz;

        var pts = new List<Vector3>(cx * cz * cy);
        Quaternion R = tf.rotation;
        Vector3 O = tf.position;

        for (int iy = 0; iy < cy; iy++)
        {
            float y = iy * vS;
            for (int ix = 0; ix < cx; ix++)
            {
                float x = -extHalfW + ix * hS;
                for (int iz = 0; iz < cz; iz++)
                {
                    float z = -extHalfL + iz * hS;
                    pts.Add(O + R * new Vector3(x, y, z));
                }
            }
        }

        gridPoints = pts.ToArray();
    }

    // —— 2. 初始化对象池 —— 
    private void InitializePointPool()
    {
        if (grabPointPool != null) return;
        grabPointPool = new GameObject[poolSize];
        for (int i = 0; i < poolSize; i++)
        {
            var gp = Instantiate(grabPointPrefab, Vector3.zero, Quaternion.identity, transform);
            gp.SetActive(false);
            grabPointPool[i] = gp;
        }
    }

    // —— 3. 刷新：激活半径内点 + 记录索引 + 渐变透明 —— 
    public void RefreshPoolAroundStylus(Vector3 stylusPos, float radius)
    {
        if (currentDesk == null)
        {
            if (grabPointPool != null)
                foreach (var gp in grabPointPool)
                    gp.SetActive(false);
            lastActiveIndices.Clear();
            return;
        }

        float r2 = radius * radius;
        var list = new List<(float dist2, int idx)>();

        for (int i = 0; i < gridPoints.Length; i++)
        {
            float d2 = (gridPoints[i] - stylusPos).sqrMagnitude;
            if (d2 <= r2) list.Add((d2, i));
        }

        list.Sort((a, b) => a.dist2.CompareTo(b.dist2));

        lastActiveIndices.Clear();
        int n = Mathf.Min(list.Count, grabPointPool.Length);
        for (int i = 0; i < n; i++)
            lastActiveIndices.Add(list[i].idx);

        foreach (var gp in grabPointPool)
            gp.SetActive(false);

        for (int i = 0; i < n; i++)
        {
            var gp = grabPointPool[i];
            var idx = list[i].idx;
            var pos = gridPoints[idx];
            gp.transform.position = pos;

            float dist = Mathf.Sqrt(list[i].dist2);
            float alpha = 1f - Mathf.Clamp01(dist / radius);
            var mr = gp.GetComponent<MeshRenderer>();
            if (mr)
            {
                var c = mr.material.color;
                c.a = alpha;
                mr.material.color = c;
            }

            gp.SetActive(true);
        }
    }

    // —— 4. 锁定桌面高度 —— 
    private void LateUpdate()
    {
        if (currentDesk != null)
        {
            Vector3 p = currentDesk.transform.position;
            p.y = planeOrigin.y;
            currentDesk.transform.position = p;
        }
    }
}
