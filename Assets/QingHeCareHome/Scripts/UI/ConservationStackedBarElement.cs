using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Renders the 480-min 4-bucket time conservation horizontal stacked bar
    /// (walk / care / dedicated_comm / idle) plus the parallel concurrent_comm diagonal hatch
    /// and strict < 1e-9 min editorial conservation verification readout using Painter2D.
    /// </summary>
    public sealed class ConservationStackedBarElement : VisualElement
    {
        private readonly VisualElement _barCanvas;
        private readonly Label _compactSummaryLabel;
        private readonly VisualElement _legendContainer;
        private readonly Label _walkValueLabel;
        private readonly Label _careValueLabel;
        private readonly Label _commValueLabel;
        private readonly Label _idleValueLabel;
        private readonly Label _concurrentNoteLabel;
        private readonly bool _compactMode;

        private ConservationSnapshot _snapshot;

        public ConservationStackedBarElement(bool compactMode)
        {
            _compactMode = compactMode;
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1f;

            _barCanvas = new VisualElement();
            _barCanvas.style.height = compactMode ? 8f : 20f;
            _barCanvas.style.borderTopLeftRadius = compactMode ? 4f : 5f;
            _barCanvas.style.borderTopRightRadius = compactMode ? 4f : 5f;
            _barCanvas.style.borderBottomLeftRadius = compactMode ? 4f : 5f;
            _barCanvas.style.borderBottomRightRadius = compactMode ? 4f : 5f;
            _barCanvas.style.backgroundColor = SwissPaperPalette.PaperWell;
            _barCanvas.style.borderTopWidth = 1f;
            _barCanvas.style.borderBottomWidth = 1f;
            _barCanvas.style.borderLeftWidth = 1f;
            _barCanvas.style.borderRightWidth = 1f;
            _barCanvas.style.borderTopColor = SwissPaperPalette.StrokeHairline;
            _barCanvas.style.borderBottomColor = SwissPaperPalette.StrokeHairline;
            _barCanvas.style.borderLeftColor = SwissPaperPalette.StrokeHairline;
            _barCanvas.style.borderRightColor = SwissPaperPalette.StrokeHairline;
            _barCanvas.generateVisualContent += OnGenerateBarVisualContent;
            Add(_barCanvas);

            if (compactMode)
            {
                _compactSummaryLabel = new Label("守恒 480.0/480m · ✓ ε < 1e-9");
                _compactSummaryLabel.AddToClassList("qh-label-micro");
                _compactSummaryLabel.style.marginTop = 2f;
                Add(_compactSummaryLabel);
                return;
            }

            _legendContainer = new VisualElement();
            _legendContainer.style.flexDirection = FlexDirection.Column;
            _legendContainer.style.marginTop = 9f;
            _legendContainer.style.borderTopWidth = 1f;
            _legendContainer.style.borderTopColor = SwissPaperPalette.StrokeHairline;
            _legendContainer.style.paddingTop = 6f;
            Add(_legendContainer);

            _walkValueLabel = AddLegendRow("移动空跑 (walk)", SwissPaperPalette.AccentTerracotta);
            _careValueLabel = AddLegendRow("基础照护 (care)", SwissPaperPalette.AccentSlate);
            _commValueLabel = AddLegendRow("专注沟通 (dedicated)", SwissPaperPalette.AccentSage);
            _idleValueLabel = AddLegendRow("待命恢复 (idle)", SwissPaperPalette.NeutralStone);

            _concurrentNoteLabel = new Label("并发照护沟通（斜纹叠加，不计入 480m 守恒）：0.0 min");
            _concurrentNoteLabel.AddToClassList("qh-label-micro");
            _concurrentNoteLabel.style.marginTop = 6f;
            _concurrentNoteLabel.style.color = SwissPaperPalette.AccentSage;
            _concurrentNoteLabel.style.whiteSpace = WhiteSpace.Normal;
            _legendContainer.Add(_concurrentNoteLabel);
        }

        public void SetData(ConservationSnapshot snapshot)
        {
            _snapshot = snapshot;
            _barCanvas.MarkDirtyRepaint();

            double sum = snapshot.WalkMin + snapshot.CareMin + snapshot.DedicatedCommMin + snapshot.IdleMin;
            double denom = sum > 1e-6 ? sum : (snapshot.ShiftTargetMin > 1e-6 ? snapshot.ShiftTargetMin : 480.0);
            double target = snapshot.ShiftElapsedMin > 1e-6 ? snapshot.ShiftElapsedMin : snapshot.ShiftTargetMin;
            bool ok = System.Math.Abs(snapshot.ConservationErrorMin) < 1e-9;

            if (_compactMode)
            {
                string errTag = ok ? "✓ ε < 1e-9" : $"ε={snapshot.ConservationErrorMin:E1}";
                _compactSummaryLabel.text =
                    $"守恒 {sum:F1}/{target:F0}m · 空跑 {snapshot.WalkMin:F0}m · 照护 {snapshot.CareMin:F0}m · 沟通 {snapshot.DedicatedCommMin:F0}m · {errTag}";
                return;
            }

            _walkValueLabel.text = FormatBucket(snapshot.WalkMin, denom);
            _careValueLabel.text = FormatBucket(snapshot.CareMin, denom);
            _commValueLabel.text = FormatBucket(snapshot.DedicatedCommMin, denom);
            _idleValueLabel.text = FormatBucket(snapshot.IdleMin, denom);
            _concurrentNoteLabel.text =
                $"并发照护沟通（斜纹内嵌）：{snapshot.ConcurrentCommMin:F1} min · 四桶合计 {sum:F1} / {target:F0} min";
        }

        private Label AddLegendRow(string labelText, Color swatchColor)
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.marginBottom = 4f;

            VisualElement left = new VisualElement();
            left.style.flexDirection = FlexDirection.Row;
            left.style.alignItems = Align.Center;

            VisualElement swatch = new VisualElement();
            swatch.style.width = 8f;
            swatch.style.height = 8f;
            swatch.style.borderTopLeftRadius = 2f;
            swatch.style.borderTopRightRadius = 2f;
            swatch.style.borderBottomLeftRadius = 2f;
            swatch.style.borderBottomRightRadius = 2f;
            swatch.style.marginRight = 6f;
            swatch.style.backgroundColor = swatchColor;

            Label title = new Label(labelText);
            title.AddToClassList("qh-label-muted");
            left.Add(swatch);
            left.Add(title);

            Label valueLabel = new Label("0.0 min (0.0%)");
            valueLabel.AddToClassList("qh-label-muted");
            valueLabel.style.color = SwissPaperPalette.InkPrimary;
            valueLabel.style.unityFontStyleAndWeight = FontStyle.Bold;

            row.Add(left);
            row.Add(valueLabel);
            _legendContainer.Add(row);
            return valueLabel;
        }

        private static string FormatBucket(double minutes, double total)
        {
            double pct = total > 1e-6 ? (minutes / total) * 100.0 : 0.0;
            return $"{minutes:F1} min ({pct:F1}%)";
        }

        private void OnGenerateBarVisualContent(MeshGenerationContext ctx)
        {
            Rect rect = _barCanvas.contentRect;
            if (rect.width <= 2f || rect.height <= 2f)
            {
                return;
            }

            double sum = _snapshot.WalkMin + _snapshot.CareMin + _snapshot.DedicatedCommMin + _snapshot.IdleMin;
            if (sum <= 1e-6)
            {
                return;
            }

            Painter2D painter = ctx.painter2D;
            float w = rect.width;
            float h = rect.height;

            float x0 = 0f;
            float wWalk = (float)(_snapshot.WalkMin / sum) * w;
            float wCare = (float)(_snapshot.CareMin / sum) * w;
            float wComm = (float)(_snapshot.DedicatedCommMin / sum) * w;
            float wIdle = Mathf.Max(0f, w - wWalk - wCare - wComm);

            DrawSegment(painter, x0, wWalk, h, SwissPaperPalette.AccentTerracotta);
            DrawSegment(painter, x0 + wWalk, wCare, h, SwissPaperPalette.AccentSlate);
            DrawSegment(painter, x0 + wWalk + wCare, wComm, h, SwissPaperPalette.AccentSage);
            DrawSegment(painter, x0 + wWalk + wCare + wComm, wIdle, h, SwissPaperPalette.NeutralStone);

            // Overlay parallel concurrent_comm strictly inside the care_min span
            if (_snapshot.ConcurrentCommMin > 0.01 && _snapshot.CareMin > 0.01 && wCare > 2f)
            {
                float ratio = Mathf.Clamp01((float)(_snapshot.ConcurrentCommMin / _snapshot.CareMin));
                float concWidth = wCare * ratio;
                DrawConcurrentHatch(painter, x0 + wWalk, concWidth, h);
            }

            // Crisp warm-paper 1px segment separators in expanded mode
            if (!_compactMode)
            {
                painter.strokeColor = SwissPaperPalette.PaperCardElevated;
                painter.lineWidth = 1.2f;
                DrawDividerIfVisible(painter, x0 + wWalk, w, h);
                DrawDividerIfVisible(painter, x0 + wWalk + wCare, w, h);
                DrawDividerIfVisible(painter, x0 + wWalk + wCare + wComm, w, h);
            }
        }

        private static void DrawDividerIfVisible(Painter2D painter, float x, float totalW, float h)
        {
            if (x > 2f && x < totalW - 2f)
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, 0f));
                painter.LineTo(new Vector2(x, h));
                painter.Stroke();
            }
        }

        private static void DrawSegment(Painter2D painter, float x, float width, float height, Color color)
        {
            if (width <= 0.5f)
            {
                return;
            }

            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, 0f));
            painter.LineTo(new Vector2(x + width, 0f));
            painter.LineTo(new Vector2(x + width, height));
            painter.LineTo(new Vector2(x, height));
            painter.ClosePath();
            painter.Fill();
        }

        private static void DrawConcurrentHatch(Painter2D painter, float startX, float width, float height)
        {
            painter.strokeColor = new Color(0.992f, 0.988f, 0.973f, 0.78f);
            painter.lineWidth = 1.4f;
            float step = 5.5f;
            float endX = startX + width;

            for (float x = startX - height; x < endX; x += step)
            {
                float x1 = Mathf.Clamp(x, startX, endX);
                float y1 = height - Mathf.Clamp(x1 - x, 0f, height);
                float x2 = Mathf.Clamp(x + height, startX, endX);
                float y2 = height - Mathf.Clamp(x2 - x, 0f, height);

                if (Mathf.Abs(x2 - x1) > 0.5f || Mathf.Abs(y2 - y1) > 0.5f)
                {
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x1, y1));
                    painter.LineTo(new Vector2(x2, y2));
                    painter.Stroke();
                }
            }
        }
    }
}
