using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class LineDrawing : MonoBehaviour
{
    private List<GameObject> _lines = new List<GameObject>();
    private LineRenderer _currentLine;
    private List<float> _currentLineWidths = new();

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

    private void StartNewLine()
    {
        var go = new GameObject("line");
        LineRenderer lineRenderer = go.AddComponent<LineRenderer>();
        _currentLine = lineRenderer;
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
        _previousLinePoint = Vector3.zero;
        _currentLineWidths.Clear();
    }

    private void TriggerHaptics()
    {
        const float dampingFactor = 0.6f;
        const float duration = 0.01f;
        float middleButtonPressure = Stylus.CurrentState.cluster_middle_value * dampingFactor;
        Stylus.TriggerHapticPulse(middleButtonPressure, duration);
    }

    private void AddPoint(Vector3 position, float width)
    {
        if (Vector3.Distance(position, _previousLinePoint) > _minDistanceBetweenLinePoints)
        {
            TriggerHaptics();
            _previousLinePoint = position;
            _currentLine.positionCount++;
            _currentLineWidths.Add(Math.Max(width * _maxLineWidth, _minLineWidth));
            _currentLine.SetPosition(_currentLine.positionCount - 1, position);

            AnimationCurve curve = new AnimationCurve();
            if (_currentLineWidths.Count > 1)
            {
                for (int i = 0; i < _currentLineWidths.Count; i++)
                {
                    curve.AddKey(i / (float)(_currentLineWidths.Count - 1), _currentLineWidths[i]);
                }
            }
            else
            {
                curve.AddKey(0, _currentLineWidths[0]);
            }

            _currentLine.widthCurve = curve;
        }
    }

    private void RemoveLastLine()
    {
        if (_lines.Count == 0) return;
        GameObject lastLine = _lines[_lines.Count - 1];
        _lines.RemoveAt(_lines.Count - 1);
        Destroy(lastLine);
    }

    private void ClearAllLines()
    {
        foreach (var line in _lines)
        {
            Destroy(line);
        }
        _lines.Clear();
    }

    void Update()
    {
        if (!Stylus) return;

        // 新增：只有在设置完成后才允许绘图
        if (!PenCornerSetter.IsDrawingAreaSet)
        {
            if (_isDrawing)
            {
                _isDrawing = false;
            }
            // 不 return，让后续 UI / Undo / 反馈功能继续工作
            return;
        }

        float analogInput = Mathf.Max(Stylus.CurrentState.tip_value, Stylus.CurrentState.cluster_middle_value);

        if (analogInput > 0 && Stylus.CanDraw())
        {
            Vector3 tip = Stylus.CurrentState.inkingPose.position;

            if (!DrawingBoundaryChecker.IsInsideDrawingArea(tip))
            {
                // 禁止绘图（边界外）
                _isDrawing = false;
                return;
            }

            if (!_isDrawing)
            {
                StartNewLine();
                _isDrawing = true;
            }
            AddPoint(tip, _lineWidthIsFixed ? 1.0f : analogInput);
        }

        // Undo by cluster_back button or double tap
        if (Stylus.CurrentState.cluster_back_double_tap_value || Stylus.CurrentState.cluster_back_value)
        {
            if (_lines.Count > 0 && !_doubleTapDetected)
            {
                buttonPressedTimestamp = Time.time;
                RemoveLastLine();
            }
            _doubleTapDetected = true;

            if (_lines.Count > 0 && Time.time >= (buttonPressedTimestamp + longPressDuration))
            {
                ClearAllLines();
            }
        }
        else
        {
            _doubleTapDetected = false;
        }
    }
}