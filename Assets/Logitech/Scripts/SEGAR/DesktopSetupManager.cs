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

    // === 仅限制“移动桌面”（越界时出现的那块）的最大尺寸 ===
    [Header("Tracking Desk Size Controls")]
    // false=按原桌面比例但不超过上限；true=固定为 trackingDeskSize
    [SerializeField] private bool useFixedTrackingDeskSize = false;
    [SerializeField] private Vector2 trackingDeskSize = new Vector2(0.15f, 0.10f); // 固定尺寸(米)
    [SerializeField] private float trackingDeskMaxLength = 0.15f; // 上限(米)
    [SerializeField] private float trackingDeskMaxWidth = 0.10f; // 上限(米)
    [SerializeField] private float trackingDeskThickness = 0.001f; // 厚度(米)

    // === 三个偏移量 ===
    [Header("Offsets")]
    [Tooltip("+值=网格沿平面法线向上抬高（米），例如 0.001 = 1mm")]
    [SerializeField] private float gridHeightOffset = 0.008f;
    [Tooltip("+值=确认桌面沿平面法线向下压低（米），例如 0.001 = 1mm")]
    [SerializeField] private float virtualDeskDownOffset = 0.008f;
    [Tooltip("+值=越界移动桌面沿平面法线向下压低（米），例如 0.001 = 1mm")]
    [SerializeField] private float trackingDeskDownOffset = 0.008f;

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

    // 锁定 tracking desk 位置
    private Vector3 lockedTrackingDeskBase;
    private Vector3 lockedDeskPlaneOrigin;
    private Vector3 lockedPlaneXAxis;
    private Vector3 lockedPlaneYAxis;
    private Vector3 lockedPlaneNormal;
    private bool trackingDeskBaseInitialized = false;

    private float trackingDeskDeadZone = 0.02f;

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

        // 1) 拟合法线（单位化）
        planeNormal = Vector3.Cross(p1 - p0, p2 - p0).normalized;

        // 2) 平面上一点（用三点平均）
        planeOrigin = (p0 + p1 + p2) / 3f;

        // 3) 让 X 轴位于平面内并与法线正交，提升稳定性
        Vector3 rawX = (p1 - p0);
        Vector3 px = Vector3.ProjectOnPlane(rawX, planeNormal);
        planeXAxis = px.sqrMagnitude > 1e-10f ? px.normalized : Vector3.right;

        // 4) 严格正交的 Y 轴
        planeYAxis = Vector3.Cross(planeNormal, planeXAxis).normalized;
    }

    // 将世界坐标“压”到拟合平面（含二次矫正，确保残差≈0）
    private Vector3 SnapToPlane(Vector3 worldPos)
    {
        // 第一次正交投影
        float d = Vector3.Dot(worldPos - planeOrigin, planeNormal);
        Vector3 proj = worldPos - planeNormal * d;

        // 二次残差矫正（理论上很小，但强制归零更稳）
        float residual = Vector3.Dot(proj - planeOrigin, planeNormal);
        proj -= planeNormal * residual;

        return proj;
    }

    public void AddRectCorner(Vector3 pos)
    {
        if (!isSetting || rectCorners.Count >= 4) return;

        // 严格把点击点贴到三点拟合的平面上
        Vector3 proj = SnapToPlane(pos);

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


        float rawLen = Vector3.Distance(A, B);
        float rawWid = Vector3.Dot(D - A, dirW);


        float len = rawLen * lengthMultiplier;
        float wid = rawWid * widthMultiplier;


        Vector3 center = A + dirL * (len * 0.5f) + dirW * (wid * 0.5f);
        center = SnapToPlane(center);
        center -= planeNormal * virtualDeskDownOffset;


        deskCenter = center;
        deskRotation = Quaternion.LookRotation(dirW, planeNormal);
        deskLength = len;
        deskWidth = wid;


        var mfPrefab = confirmedDesktopPrefab.GetComponent<MeshFilter>();
        deskScale = (mfPrefab != null && mfPrefab.sharedMesh != null)
        ? new Vector3(len / mfPrefab.sharedMesh.bounds.size.x, 0.001f, wid / mfPrefab.sharedMesh.bounds.size.z)
        : new Vector3(len, 0.001f, wid);


        deskConfirmed = true;
        isSetting = false;
        ClearDebugPoints();


        GenerateGridPointPositions(gridSpacingHorizontal, gridSpacingVertical, gridMaxHeight, extensionDistance);
        InitializePointPool();


        // ✅ 锁定 Tracking Desk 高度 & 方向轴
        lockedTrackingDeskBase = deskCenter - planeNormal * trackingDeskDownOffset;
        lockedDeskPlaneOrigin = deskCenter;
        lockedPlaneXAxis = dirL;
        lockedPlaneYAxis = dirW;
        lockedPlaneNormal = planeNormal;
        trackingDeskBaseInitialized = true;


        Debug.Log($"[DeskInit] LockedTrackingDeskBase = {lockedTrackingDeskBase:F3}, Origin = {lockedDeskPlaneOrigin:F3}");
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

        Vector3 O = deskCenter + planeNormal * virtualDeskDownOffset;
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
            // ↑↑ 新增：网格沿本地 Y（=平面法线方向）整体上抬 gridHeightOffset
            float y = gridHeightOffset + iy * vS;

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

    // === 仅用于“移动桌面”的缩放，不影响已确认桌面 ===
    private Vector3 ComputeTrackingDeskScale()
    {
        var mfPrefab = confirmedDesktopPrefab != null ? confirmedDesktopPrefab.GetComponent<MeshFilter>() : null;
        Vector3 baseSz = (mfPrefab != null && mfPrefab.sharedMesh != null)
            ? mfPrefab.sharedMesh.bounds.size
            : new Vector3(1f, 0.001f, 1f); // 兜底避免除0

        float targetLen = useFixedTrackingDeskSize
            ? trackingDeskSize.x
            : Mathf.Min(deskLength, trackingDeskMaxLength);

        float targetWid = useFixedTrackingDeskSize
            ? trackingDeskSize.y
            : Mathf.Min(deskWidth, trackingDeskMaxWidth);

        float bx = Mathf.Max(baseSz.x, 1e-4f);
        float by = Mathf.Max(baseSz.y, 1e-4f);
        float bz = Mathf.Max(baseSz.z, 1e-4f);

        return new Vector3(targetLen / bx, trackingDeskThickness / by, targetWid / bz);
    }
    private void ManageTrackingDesk(Vector3 stylusPos)
    {
        if (!trackingDeskBaseInitialized)
        {
            Debug.LogWarning("[TrackingDesk] Tried to use tracking desk before base initialized!");
            return;
        }

        Debug.Log($"[TrackingDesk] LOCKED Y = {lockedTrackingDeskBase.y:F4} | DeskRotation = {deskRotation.eulerAngles:F3}");

        Vector3 offset = stylusPos - lockedDeskPlaneOrigin;
        float x = Vector3.Dot(offset, lockedPlaneXAxis);
        float z = Vector3.Dot(offset, lockedPlaneYAxis);
        Vector3 proj = lockedTrackingDeskBase + x * lockedPlaneXAxis + z * lockedPlaneYAxis;


        float stylusHeightOffset = Vector3.Dot(stylusPos - lockedTrackingDeskBase, lockedPlaneNormal);
        Debug.Log($"[TrackingDesk] StylusPos: {stylusPos:F3} → Proj: {proj:F3} | StylusHeightAboveDesk: {stylusHeightOffset:F4}");


        Vector3 local = Quaternion.Inverse(deskRotation) * (proj - deskCenter);
        float marginX = deskLength * 0.5f + trackingDeskDeadZone;
        float marginZ = deskWidth * 0.5f + trackingDeskDeadZone;
        bool outside = Mathf.Abs(local.x) > marginX || Mathf.Abs(local.z) > marginZ;


        Debug.Log($"[TrackingDesk] LocalOffset: X={local.x:F3} Z={local.z:F3} | DeskX={deskLength * 0.5f:F3} DeskZ={deskWidth * 0.5f} | Outside={outside}");


        if (outside)
        {
            if (trackingDesk == null)
            {
                trackingDesk = Instantiate(confirmedDesktopPrefab, proj, deskRotation);
                trackingDesk.transform.localScale = ComputeTrackingDeskScale();
                Debug.Log($"[TrackingDesk] Created new trackingDesk at: {proj:F3}");
            }
            else
            {
                trackingDesk.transform.position = proj;
                trackingDesk.transform.localScale = ComputeTrackingDeskScale();
                Debug.Log($"[TrackingDesk] Moved trackingDesk to: {proj:F3}");
            }
        }
        else if (trackingDesk != null)
        {
            Destroy(trackingDesk);
            trackingDesk = null;
            Debug.Log("[TrackingDesk] Stylus back in bounds → Destroyed trackingDesk");
        }
    }

}
