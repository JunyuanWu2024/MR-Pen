using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class LineDrawing : MonoBehaviour
{
    private List<GameObject> _lines = new List<GameObject>();
    private LineRenderer _currentLine;
    private List<float> _currentLineWidths = new List<float>();

    [SerializeField] float _maxLineWidth = 0.01f;
    [SerializeField] float _minLineWidth = 0.0005f;
    [SerializeField] Material _material;
    [SerializeField] private Color _currentColor;

    public Color CurrentColor
    {
        get { return _currentColor; }
        set { _currentColor = value; }
    }

    public float MaxLineWidth
    {
        get { return _maxLineWidth; }
        set { _maxLineWidth = value; }
    }

    private bool _lineWidthIsFixed = false;
    public bool LineWidthIsFixed
    {
        get { return _lineWidthIsFixed; }
        set { _lineWidthIsFixed = value; }
    }

    private bool _isDrawing = false;
    private bool _doubleTapDetected = false;

    [SerializeField] private float longPressDuration = 1.0f;
    private float buttonPressedTimestamp = 0;

    public MxInkHandler Stylus;

    private Vector3 _previousLinePoint;
    private const float _minDistanceBetweenLinePoints = 0.0005f;

    // —— 新增：存储原始点用于滑动平均 ——  
    private List<Vector3> rawPoints = new List<Vector3>();

    private void StartNewLine()
    {
        // 清空滤波缓存
        rawPoints.Clear();

        var go = new GameObject("line");
        var lr = go.AddComponent<LineRenderer>();
        _currentLine = lr;

        _currentLine.positionCount = 0;
        _currentLine.material = _material;
        _currentLine.material.color = _currentColor;
        _currentLine.loop = false;
        _currentLine.startWidth = _minLineWidth;
        _currentLine.endWidth = _minLineWidth;
        _currentLine.useWorldSpace = true;
        _currentLine.alignment = LineAlignment.View;
        _currentLine.widthCurve = new AnimationCurve();
        _currentLine.shadowCastingMode = ShadowCastingMode.Off;
        _currentLine.receiveShadows = false;

        _lines.Add(go);
        _currentLineWidths.Clear();
        _previousLinePoint = Vector3.zero;
    }

    private void TriggerHaptics()
    {
        const float dampingFactor = 0.6f;
        const float duration = 0.01f;
        float pressure = Stylus.CurrentState.cluster_middle_value * dampingFactor;
        Stylus.TriggerHapticPulse(pressure, duration);
    }

    /// <summary>
    /// 三点滑动平均：抑制高频抖动
    /// </summary>
    private Vector3 GetSmoothedPoint(Vector3 newPt)
    {
        rawPoints.Add(newPt);
        int c = rawPoints.Count;
        if (c < 3) return newPt;
        var p0 = rawPoints[c - 3];
        var p1 = rawPoints[c - 2];
        var p2 = rawPoints[c - 1];
        return (p0 + p1 + p2) / 3f;
    }

    private void AddPoint(Vector3 position, float width)
    {
        // 过滤噪声后再判断距离
        Vector3 smoothPos = GetSmoothedPoint(position);
        if (Vector3.Distance(smoothPos, _previousLinePoint) > _minDistanceBetweenLinePoints)
        {
            _previousLinePoint = smoothPos;
            _currentLine.positionCount++;
            _currentLine.SetPosition(_currentLine.positionCount - 1, smoothPos);

            float w = Math.Max(width * _maxLineWidth, _minLineWidth);
            _currentLineWidths.Add(w);

            // 即时触觉反馈
            TriggerHaptics();

            // 重建宽度曲线（可选：按需改为分批或结束后构建）
            var curve = new AnimationCurve();
            int n = _currentLineWidths.Count;
            for (int i = 0; i < n; i++)
                curve.AddKey(i / (float)(n - 1), _currentLineWidths[i]);
            _currentLine.widthCurve = curve;
        }
    }

    private void RemoveLastLine()
    {
        var last = _lines[_lines.Count - 1];
        _lines.RemoveAt(_lines.Count - 1);
        Destroy(last);
    }

    private void ClearAllLines()
    {
        foreach (var ln in _lines) Destroy(ln);
        _lines.Clear();
    }

    void Update()
    {
        if (!Stylus) return;

        float analogInput = Mathf.Max(Stylus.CurrentState.tip_value, Stylus.CurrentState.cluster_middle_value);

        // 开始或继续绘制
        if (analogInput > 0 && Stylus.CanDraw())
        {
            if (!_isDrawing)
            {
                StartNewLine();
                _isDrawing = true;
            }
            AddPoint(Stylus.CurrentState.inkingPose.position, _lineWidthIsFixed ? 1f : analogInput);
        }
        else
        {
            _isDrawing = false;
        }

        // 撤销（双击或长按 Back 键）
        if (Stylus.CurrentState.cluster_back_double_tap_value ||
            Stylus.CurrentState.cluster_back_value)
        {
            if (_lines.Count > 0 && !_doubleTapDetected)
            {
                buttonPressedTimestamp = Time.time;
                RemoveLastLine();
            }
            _doubleTapDetected = true;
            if (_lines.Count > 0 && Time.time >= buttonPressedTimestamp + longPressDuration)
                ClearAllLines();
        }
        else
        {
            _doubleTapDetected = false;
        }
    }
}
