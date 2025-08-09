using System.Collections.Generic;
using UnityEngine;

public class DesktopSetupManager : MonoBehaviour
{
    [Header("Prefabs")]
    [SerializeField] private GameObject debugPointPrefab;
    [SerializeField] private GameObject confirmedDesktopPrefab;
    [SerializeField] private GameObject grabPointPrefab;

    [Header("Virtual Desk Size Setting")]
    [Tooltip("对检测到的桌面长度应用的倍率")]
    [SerializeField] private float lengthMultiplier = 1f;
    [Tooltip("对检测到的桌面宽度应用的倍率")]
    [SerializeField] private float widthMultiplier = 1f;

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

    // Calibration & Debug
    private List<Vector3> calibrationSamples = new List<Vector3>();
    private List<Vector3> rectCorners = new List<Vector3>();
    private List<GameObject> debugPoints = new List<GameObject>();

    // Plane data
    private Vector3 planeOrigin, planeNormal, planeXAxis, planeYAxis;
    public Vector3 PlaneOrigin => planeOrigin;
    public Vector3 PlaneNormal => planeNormal;
    public Vector3 PlaneXAxis => planeXAxis;
    public Vector3 PlaneYAxis => planeYAxis;

    // “Confirmed” desk parameters
    private bool deskConfirmed = false;
    private Vector3 deskCenter;
    private Quaternion deskRotation;
    private Vector3 deskScale;
    private float deskLength, deskWidth;

    // Runtime tracking desk
    private GameObject trackingDesk;

    // Last active grid indices
    private List<int> lastActiveIndices = new List<int>();
    public IReadOnlyList<int> LastActiveIndices => lastActiveIndices;

    private bool isSetting = false;

    // —— Setup Mode —— 
    public bool EnterSetupMode()
    {
        if (deskConfirmed) return false;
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

    public void AddRectCorner(Vector3 rawPos)
    {
        if (!isSetting || rectCorners.Count >= 4) return;

        // 用最初拟合好的 planeOrigin / planeNormal
        float d = Vector3.Dot(rawPos - planeOrigin, planeNormal);
        Vector3 proj = rawPos - planeNormal * d;    // ← 纯粹投影到拟合平面
        rectCorners.Add(proj);
        debugPoints.Add(Instantiate(debugPointPrefab, proj, Quaternion.identity));
    }

    public void CreateRectangleFromCorners()
    {
        if (!isSetting || rectCorners.Count < 4) return;

        // 1. 计算矩形参数
        Vector3 A = rectCorners[0];
        Vector3 B = rectCorners[1];
        Vector3 D = rectCorners[3];
        Vector3 dirL = (B - A).normalized;
        Vector3 dirW = Vector3.Cross(planeNormal, dirL).normalized;

        float rawLen = Vector3.Distance(A, B);
        float rawWid = Vector3.Dot(D - A, dirW);

        float len = rawLen * lengthMultiplier;
        float wid = rawWid * widthMultiplier;

        // 2. 计算中心、朝向和缩放
        Vector3 center = A + dirL * (len * 0.5f) + dirW * (wid * 0.5f);
        center.y = planeOrigin.y;
        Quaternion rot = Quaternion.LookRotation(dirW, planeNormal);

        deskCenter = center;
        deskRotation = rot;
        deskLength = len;
        deskWidth = wid;

        // 3. 根据 Prefab Mesh 计算 scale
        var mfPrefab = confirmedDesktopPrefab.GetComponent<MeshFilter>();
        if (mfPrefab != null && mfPrefab.sharedMesh != null)
        {
            var baseSz = mfPrefab.sharedMesh.bounds.size;
            deskScale = new Vector3(len / baseSz.x, 0.001f, wid / baseSz.z);
        }
        else
        {
            deskScale = new Vector3(len, 0.001f, wid);
        }

        // 4. 标记完成、清理 debug 点
        deskConfirmed = true;
        isSetting = false;
        ClearDebugPoints();

        // 5. 生成网格点并初始化对象池
        GenerateGridPointPositions(gridSpacingHorizontal, gridSpacingVertical, gridMaxHeight, extensionDistance);
        InitializePointPool();

        // —— 方案 B：生成完后一次性把所有 gridPoints 上移 0.0005 米 ——  
        for (int i = 0; i < gridPoints.Length; i++)
        {
            gridPoints[i] += planeNormal * 0.01f;  // 0.0005m = 0.5mm
        }
    }


    public void RedoSetup()
    {
        deskConfirmed = false;
        deskCenter = Vector3.zero;
        deskRotation = Quaternion.identity;
        deskScale = Vector3.one;
        deskLength = deskWidth = 0f;

        if (trackingDesk != null) Destroy(trackingDesk);
        trackingDesk = null;

        if (grabPointPool != null)
            foreach (var gp in grabPointPool)
                gp.SetActive(false);

        lastActiveIndices.Clear();
    }

    private void ClearDebugPoints()
    {
        foreach (var go in debugPoints)
            if (go) Destroy(go);
        debugPoints.Clear();
    }

    // —— 1. 计算格点位置 —— 
    private void GenerateGridPointPositions(float hS, float vS, float maxH, float extDist)
    {
        if (!deskConfirmed)
        {
            gridPoints = new Vector3[0];
            GridCountX = GridCountY = GridCountZ = 0;
            return;
        }

        Vector3 O = deskCenter;
        Quaternion R = deskRotation;
        var mfPrefab = confirmedDesktopPrefab.GetComponent<MeshFilter>();
        Vector3 baseSz = (mfPrefab != null && mfPrefab.sharedMesh != null)
            ? mfPrefab.sharedMesh.bounds.size
            : new Vector3(1f, 0f, 1f);
        Vector3 scale = deskScale;

        float w = baseSz.x * scale.x;
        float l = baseSz.z * scale.z;
        float halfW = w * 0.5f;
        float halfL = l * 0.5f;
        float extHW = halfW + extDist;
        float extHL = halfL + extDist;

        int cx = Mathf.FloorToInt((extHW * 2f) / hS) + 1;
        int cz = Mathf.FloorToInt((extHL * 2f) / hS) + 1;
        int cy = Mathf.FloorToInt(maxH / vS) + 1;

        GridCountX = cx;
        GridCountY = cy;
        GridCountZ = cz;

        var pts = new List<Vector3>(cx * cz * cy);
        for (int iy = 0; iy < cy; iy++)
        {
            float y = iy * vS;
            for (int ix = 0; ix < cx; ix++)
            {
                float x = -extHW + ix * hS;
                for (int iz = 0; iz < cz; iz++)
                {
                    float z = -extHL + iz * hS;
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

    // —— 3. 刷新 & 延展桌面逻辑 —— 
    public void RefreshPoolAroundStylus(Vector3 stylusPos, float radius)
    {
        if (!deskConfirmed)
        {
            for (int i = 0; i < grabPointPool.Length; i++)
                grabPointPool[i].SetActive(false);
            lastActiveIndices.Clear();
            return;
        }

        float r2 = radius * radius;
        int poolN = grabPointPool.Length;
        int pointN = gridPoints.Length;

        // 隐藏所有点
        for (int i = 0; i < poolN; i++)
            grabPointPool[i].SetActive(false);
        lastActiveIndices.Clear();

        // 计算距离并排序
        var distArr = new (float dist2, int idx)[pointN];
        for (int i = 0; i < pointN; i++)
            distArr[i] = ((gridPoints[i] - stylusPos).sqrMagnitude, i);
        System.Array.Sort(distArr, (a, b) => a.dist2.CompareTo(b.dist2));

        // 激活并渐变透明
        int shown = 0;
        for (int i = 0; i < pointN && shown < poolN; i++)
        {
            var (d2, idx) = distArr[i];
            if (d2 > r2) break;

            var gp = grabPointPool[shown];
            gp.transform.position = gridPoints[idx];

            float alpha = 1f - (d2 / r2);
            var mr = gp.GetComponent<MeshRenderer>();
            if (mr)
            {
                var c = mr.material.color;
                mr.material.color = new Color(c.r, c.g, c.b, alpha);
            }

            gp.SetActive(true);
            lastActiveIndices.Add(idx);
            shown++;
        }

        ManageTrackingDesk(stylusPos);
    }

    // —— 延展桌面管理 —— 
    private void ManageTrackingDesk(Vector3 stylusPos)
    {
        float d = Vector3.Dot(stylusPos - planeOrigin, planeNormal);
        Vector3 proj = stylusPos - planeNormal * d;

        Vector3 local = Quaternion.Inverse(deskRotation) * (proj - deskCenter);
        bool outside = Mathf.Abs(local.x) > deskLength * 0.5f
                       || Mathf.Abs(local.z) > deskWidth * 0.5f;

        if (outside)
        {
            if (trackingDesk == null)
            {
                trackingDesk = Instantiate(confirmedDesktopPrefab, proj, deskRotation);
                trackingDesk.transform.localScale = deskScale;
            }
            else
            {
                trackingDesk.transform.position = proj;
            }
        }
        else if (trackingDesk != null)
        {
            Destroy(trackingDesk);
            trackingDesk = null;
        }
    }
}
