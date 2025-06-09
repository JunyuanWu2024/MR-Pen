using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TMPro;

public class PenCornerSetter : MonoBehaviour
{
    public MxInkHandler stylus;
    public TextMeshProUGUI statusText;
    public int requiredPoints = 4;

    private List<Vector3> corners = new();
    private float lastClickTime = 0f;
    private float clickCooldown = 0.5f;

    public static Vector3[] DrawingCorners = new Vector3[4];
    public static float DrawingPlaneHeight;
    public static bool IsDrawingAreaSet = false;

    void Update()
    {
        if (IsDrawingAreaSet || stylus == null) return;

        if (Time.time - lastClickTime < clickCooldown) return;

        if (stylus.CurrentState.tip_value > 0.9f)
        {
            Vector3 point = stylus.CurrentState.inkingPose.position;

            if (corners.Count == 0 || Vector3.Distance(corners.Last(), point) > 0.02f)
            {
                corners.Add(point);
                lastClickTime = Time.time;

                Debug.Log($"第 {corners.Count} 个角点: {point}");
                if (statusText) statusText.text = $"请继续点击第 {corners.Count + 1}/{requiredPoints} 个角";

                if (corners.Count == requiredPoints)
                {
                    for (int i = 0; i < 4; i++)
                        DrawingCorners[i] = corners[i];

                    DrawingPlaneHeight = corners.Average(p => p.y);
                    IsDrawingAreaSet = true;

                    if (statusText) statusText.text = "绘图区域已设置，开始绘图吧！";
                    Debug.Log("绘图区域设置完成");
                }
            }
        }
    }

    public static void ResetDrawingArea()
    {
        IsDrawingAreaSet = false;
        DrawingCorners = new Vector3[4];
        DrawingPlaneHeight = 0f;
    }
}