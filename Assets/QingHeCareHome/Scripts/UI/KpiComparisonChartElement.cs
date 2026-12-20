using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Museum-grade Swiss editorial vector comparison line chart using UI Toolkit Painter2D:
    /// Y-axis numeric ticks, subtle gridlines, dashed Slate Indigo Baseline vs solid Sage Green
    /// Active Arm with soft area wash and haloed live endpoint marker.
    /// </summary>
    public sealed class KpiComparisonChartElement : VisualElement
    {
        private readonly List<KpiSeriesPoint> _points = new List<KpiSeriesPoint>(128);
        private readonly VisualElement _canvas;
        private readonly Label _legendLabel;
        private readonly Label _latestValueLabel;
        private readonly Label _tickMaxLabel;
        private readonly Label _tickMidLabel;
        private readonly Label _tickMinLabel;

        private string _unitSuffix = "m";
        private string _activeArmLabel = "方向 A 优化";

        public KpiComparisonChartElement()
        {
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1f;

            VisualElement metaRow = new VisualElement();
            metaRow.style.flexDirection = FlexDirection.Row;
            metaRow.style.justifyContent = Justify.SpaceBetween;
            metaRow.style.alignItems = Align.Center;
            metaRow.style.marginBottom = 4f;

            _legendLabel = new Label("┄ Baseline   ━ 方向 A 优化");
            _legendLabel.AddToClassList("qh-label-micro");

            _latestValueLabel = new Label("当前 —");
            _latestValueLabel.AddToClassList("qh-label-micro");
            _latestValueLabel.style.color = SwissPaperPalette.AccentSage;
            _latestValueLabel.style.unityFontStyleAndWeight = FontStyle.Bold;

            metaRow.Add(_legendLabel);
            metaRow.Add(_latestValueLabel);
            Add(metaRow);

            _canvas = new VisualElement();
            _canvas.style.flexGrow = 1f;
            _canvas.style.minHeight = 112f;
            _canvas.style.backgroundColor = SwissPaperPalette.PaperCardElevated;
            _canvas.style.borderTopWidth = 1f;
            _canvas.style.borderBottomWidth = 1f;
            _canvas.style.borderLeftWidth = 1f;
            _canvas.style.borderRightWidth = 1f;
            _canvas.style.borderTopColor = SwissPaperPalette.StrokeHairline;
            _canvas.style.borderBottomColor = SwissPaperPalette.StrokeHairline;
            _canvas.style.borderLeftColor = SwissPaperPalette.StrokeHairline;
            _canvas.style.borderRightColor = SwissPaperPalette.StrokeHairline;
            _canvas.style.borderTopLeftRadius = 7f;
            _canvas.style.borderTopRightRadius = 7f;
            _canvas.style.borderBottomLeftRadius = 7f;
            _canvas.style.borderBottomRightRadius = 7f;
            _canvas.generateVisualContent += OnGenerateChart;

            // Flex-column Y-axis rail aligns Max / Mid / Min ticks pixel-perfect with the 3 gridlines on first paint
            VisualElement yAxisRail = new VisualElement();
            yAxisRail.pickingMode = PickingMode.Ignore;
            yAxisRail.style.position = Position.Absolute;
            yAxisRail.style.left = 4f;
            yAxisRail.style.top = 4f;
            yAxisRail.style.bottom = 4f;
            yAxisRail.style.width = 36f;
            yAxisRail.style.flexDirection = FlexDirection.Column;
            yAxisRail.style.justifyContent = Justify.SpaceBetween;
            yAxisRail.style.alignItems = Align.FlexEnd;

            _tickMaxLabel = CreateTickLabel();
            _tickMidLabel = CreateTickLabel();
            _tickMinLabel = CreateTickLabel();
            yAxisRail.Add(_tickMaxLabel);
            yAxisRail.Add(_tickMidLabel);
            yAxisRail.Add(_tickMinLabel);
            _canvas.Add(yAxisRail);

            Add(_canvas);
        }

        public void SetSeries(IReadOnlyList<KpiSeriesPoint> series, string activeArmLabel, string unitSuffix)
        {
            _points.Clear();
            if (series != null)
            {
                for (int i = 0; i < series.Count; i++)
                {
                    _points.Add(series[i]);
                }
            }

            _activeArmLabel = string.IsNullOrEmpty(activeArmLabel) ? "当前组" : activeArmLabel;
            _unitSuffix = unitSuffix ?? string.Empty;
            _legendLabel.text = $"┄ Baseline   ━ {_activeArmLabel}";

            ComputeMinMax(out float minVal, out float maxVal);
            float midVal = (minVal + maxVal) * 0.5f;
            bool compactDecimals = maxVal >= 50f;
            _tickMaxLabel.text = compactDecimals ? $"{maxVal:F0}" : $"{maxVal:F1}";
            _tickMidLabel.text = compactDecimals ? $"{midVal:F0}" : $"{midVal:F1}";
            _tickMinLabel.text = compactDecimals ? $"{minVal:F0}" : $"{minVal:F1}";

            if (_points.Count > 0)
            {
                float latest = _points[_points.Count - 1].ActiveValue;
                string formatted = compactDecimals ? $"{latest:F0}" : $"{latest:F2}";
                _latestValueLabel.text = $"当前 {formatted} {_unitSuffix}";
            }
            else
            {
                _latestValueLabel.text = $"— {_unitSuffix}";
            }

            _canvas.MarkDirtyRepaint();
        }

        private static Label CreateTickLabel()
        {
            Label lbl = new Label("0");
            lbl.pickingMode = PickingMode.Ignore;
            lbl.style.fontSize = 8.5f;
            lbl.style.color = SwissPaperPalette.InkMuted;
            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
            return lbl;
        }

        private void ComputeMinMax(out float minVal, out float maxVal)
        {
            if (_points.Count == 0)
            {
                minVal = 0f;
                maxVal = 1f;
                return;
            }

            minVal = float.MaxValue;
            maxVal = float.MinValue;
            for (int i = 0; i < _points.Count; i++)
            {
                KpiSeriesPoint p = _points[i];
                if (p.BaselineValue < minVal) minVal = p.BaselineValue;
                if (p.ActiveValue < minVal) minVal = p.ActiveValue;
                if (p.BaselineValue > maxVal) maxVal = p.BaselineValue;
                if (p.ActiveValue > maxVal) maxVal = p.ActiveValue;
            }

            float span = maxVal - minVal;
            if (span < 0.001f)
            {
                float pad = Mathf.Max(0.5f, Mathf.Abs(maxVal) * 0.15f);
                minVal = Mathf.Max(0f, minVal - pad);
                maxVal += pad;
            }
            else
            {
                minVal = Mathf.Max(0f, minVal - span * 0.12f);
                maxVal += span * 0.12f;
            }
        }

        private void OnGenerateChart(MeshGenerationContext ctx)
        {
            Rect rect = _canvas.contentRect;
            if (rect.width < 48f || rect.height < 24f)
            {
                return;
            }

            const float padL = 44f;
            const float padR = 12f;
            const float padT = 10f;
            const float padB = 10f;

            float plotW = rect.width - padL - padR;
            float plotH = rect.height - padT - padB;

            Painter2D painter = ctx.painter2D;

            // Subtle vertical quarter gridlines
            painter.strokeColor = new Color(0.886f, 0.863f, 0.816f, 0.45f);
            painter.lineWidth = 1f;
            for (int v = 1; v <= 3; v++)
            {
                float gx = padL + plotW * (v / 4f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(gx, padT));
                painter.LineTo(new Vector2(gx, padT + plotH));
                painter.Stroke();
            }

            // Hairline horizontal reference grid
            painter.strokeColor = SwissPaperPalette.StrokeHairline;
            painter.lineWidth = 1f;
            for (int g = 0; g <= 2; g++)
            {
                float gy = padT + plotH * (g / 2f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(padL, gy));
                painter.LineTo(new Vector2(padL + plotW, gy));
                painter.Stroke();
            }

            if (_points.Count < 2)
            {
                return;
            }

            ComputeMinMax(out float minVal, out float maxVal);
            float invSpan = 1f / Mathf.Max(0.0001f, maxVal - minVal);
            float denomX = Mathf.Max(1, _points.Count - 1);

            // Soft Sage area fill under active arm curve
            painter.fillColor = SwissPaperPalette.AccentSageFill;
            painter.BeginPath();
            for (int i = 0; i < _points.Count; i++)
            {
                float px = padL + (i / denomX) * plotW;
                float py = padT + (1f - (_points[i].ActiveValue - minVal) * invSpan) * plotH;
                if (i == 0)
                {
                    painter.MoveTo(new Vector2(px, padT + plotH));
                    painter.LineTo(new Vector2(px, py));
                }
                else
                {
                    painter.LineTo(new Vector2(px, py));
                }
            }
            painter.LineTo(new Vector2(padL + plotW, padT + plotH));
            painter.ClosePath();
            painter.Fill();

            // Dashed Muted Slate Indigo Baseline curve
            painter.strokeColor = SwissPaperPalette.AccentSlate;
            painter.lineWidth = 1.6f;
            painter.lineCap = LineCap.Round;
            DrawDashedSeries(painter, padL, padT, plotW, plotH, minVal, invSpan, denomX);

            // Solid Sage Green Active Arm curve
            painter.strokeColor = SwissPaperPalette.AccentSage;
            painter.lineWidth = 2.2f;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            Vector2 lastPt = Vector2.zero;
            for (int i = 0; i < _points.Count; i++)
            {
                float px = padL + (i / denomX) * plotW;
                float py = padT + (1f - (_points[i].ActiveValue - minVal) * invSpan) * plotH;
                lastPt = new Vector2(px, py);
                if (i == 0) painter.MoveTo(lastPt);
                else painter.LineTo(lastPt);
            }
            painter.Stroke();

            // Haloed endpoint dot
            painter.fillColor = SwissPaperPalette.PaperCardElevated;
            painter.BeginPath();
            painter.Arc(lastPt, 4.6f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();

            painter.fillColor = SwissPaperPalette.AccentSage;
            painter.BeginPath();
            painter.Arc(lastPt, 3.0f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();
        }

        private void DrawDashedSeries(
            Painter2D painter,
            float padL,
            float padT,
            float plotW,
            float plotH,
            float minVal,
            float invSpan,
            float denomX)
        {
            const float dashLen = 5f;
            const float gapLen = 4f;
            float carry = 0f;
            bool drawing = true;

            for (int i = 1; i < _points.Count; i++)
            {
                Vector2 a = new Vector2(
                    padL + ((i - 1) / denomX) * plotW,
                    padT + (1f - (_points[i - 1].BaselineValue - minVal) * invSpan) * plotH);
                Vector2 b = new Vector2(
                    padL + (i / denomX) * plotW,
                    padT + (1f - (_points[i].BaselineValue - minVal) * invSpan) * plotH);

                float segLen = Vector2.Distance(a, b);
                if (segLen < 0.01f)
                {
                    continue;
                }

                Vector2 dir = (b - a) / segLen;
                float dist = 0f;
                while (dist < segLen)
                {
                    float target = (drawing ? dashLen : gapLen) - carry;
                    float step = Mathf.Min(target, segLen - dist);
                    if (drawing && step > 0.2f)
                    {
                        painter.BeginPath();
                        painter.MoveTo(a + dir * dist);
                        painter.LineTo(a + dir * (dist + step));
                        painter.Stroke();
                    }

                    dist += step;
                    carry += step;
                    if (carry >= (drawing ? dashLen : gapLen) - 0.01f)
                    {
                        carry = 0f;
                        drawing = !drawing;
                    }
                }
            }
        }
    }
}
