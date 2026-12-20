using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Dual Swiss editorial evolution chart for the Qoder Memory & Dream tab:
    /// 1) UCLA-3 Day 7 M_base -> Day 14 Baseline vs Direction A CoW trajectory (Painter2D + axis ticks)
    /// 2) Senses Framework 6-dimension (1..5) horizontal bars with right-aligned numeric score pills.
    /// Zero horizontal overflow guaranteed via wrapped labels and responsive layout.
    /// </summary>
    public sealed class SensesEvolutionChartElement : VisualElement
    {
        private static readonly string[] DimensionLabels =
        {
            "安全感", "归属感", "连续性", "目的感", "成就感", "重要感"
        };

        private readonly VisualElement _uclaCanvas;
        private readonly Label _uclaHeaderLabel;
        private readonly VisualElement _sensesCanvas;
        private readonly Label[] _sensesScoreLabels = new Label[6];
        private readonly Label _sensesFooterLabel;
        private readonly float[] _cachedV7 = new float[6];
        private readonly float[] _cachedVBase = new float[6];
        private readonly float[] _cachedVDirA = new float[6];

        private AgentDreamBundle _bundle;

        public SensesEvolutionChartElement()
        {
            style.flexDirection = FlexDirection.Column;
            style.flexGrow = 1f;
            style.width = new Length(100f, LengthUnit.Percent);

            _uclaHeaderLabel = new Label("UCLA-3 孤独量表 (3–9 越低越好)：Day 7 → Day 14 分叉");
            _uclaHeaderLabel.AddToClassList("qh-label-micro");
            _uclaHeaderLabel.style.whiteSpace = WhiteSpace.Normal;
            _uclaHeaderLabel.style.marginBottom = 5f;
            Add(_uclaHeaderLabel);

            _uclaCanvas = new VisualElement();
            _uclaCanvas.style.height = 76f;
            _uclaCanvas.style.marginBottom = 10f;
            _uclaCanvas.style.backgroundColor = SwissPaperPalette.PaperCard;
            _uclaCanvas.style.borderTopWidth = 1f;
            _uclaCanvas.style.borderBottomWidth = 1f;
            _uclaCanvas.style.borderLeftWidth = 1f;
            _uclaCanvas.style.borderRightWidth = 1f;
            _uclaCanvas.style.borderTopColor = SwissPaperPalette.StrokeHairline;
            _uclaCanvas.style.borderBottomColor = SwissPaperPalette.StrokeHairline;
            _uclaCanvas.style.borderLeftColor = SwissPaperPalette.StrokeHairline;
            _uclaCanvas.style.borderRightColor = SwissPaperPalette.StrokeHairline;
            _uclaCanvas.style.borderTopLeftRadius = 7f;
            _uclaCanvas.style.borderTopRightRadius = 7f;
            _uclaCanvas.style.borderBottomLeftRadius = 7f;
            _uclaCanvas.style.borderBottomRightRadius = 7f;
            _uclaCanvas.generateVisualContent += OnGenerateUclaChart;

            AddAxisLabel(_uclaCanvas, "9", 4f, 5f);
            AddAxisLabel(_uclaCanvas, "6", 4f, 29f);
            AddAxisLabel(_uclaCanvas, "3", 4f, 52f);
            AddAxisLabel(_uclaCanvas, "D1", 20f, 60f);
            AddAxisLabel(_uclaCanvas, "D7 分叉", 118f, 60f);
            AddAxisLabel(_uclaCanvas, "D14", -1f, 60f, rightAlign: 8f);
            Add(_uclaCanvas);

            Label sensesTitle = new Label("Senses 六维体验 (1–5)：│ 基线   ● 对照组   ━ 方向 A");
            sensesTitle.AddToClassList("qh-label-micro");
            sensesTitle.style.whiteSpace = WhiteSpace.Normal;
            sensesTitle.style.marginBottom = 5f;
            Add(sensesTitle);

            _sensesCanvas = new VisualElement();
            _sensesCanvas.style.height = 126f;
            _sensesCanvas.generateVisualContent += OnGenerateSensesBars;
            for (int i = 0; i < 6; i++)
            {
                Label lbl = new Label(DimensionLabels[i]);
                lbl.AddToClassList("qh-label-micro");
                lbl.pickingMode = PickingMode.Ignore;
                lbl.style.position = Position.Absolute;
                lbl.style.left = 2f;
                lbl.style.top = 21f * i + 4f;
                lbl.style.width = 42f;
                lbl.style.color = SwissPaperPalette.InkPrimary;
                _sensesCanvas.Add(lbl);

                Label val = new Label("—");
                val.AddToClassList("qh-label-micro");
                val.pickingMode = PickingMode.Ignore;
                val.style.position = Position.Absolute;
                val.style.right = 2f;
                val.style.top = 21f * i + 4f;
                val.style.width = 26f;
                val.style.unityTextAlign = TextAnchor.MiddleRight;
                val.style.color = SwissPaperPalette.AccentSage;
                val.style.unityFontStyleAndWeight = FontStyle.Bold;
                _sensesScoreLabels[i] = val;
                _sensesCanvas.Add(val);
            }
            Add(_sensesCanvas);

            _sensesFooterLabel = new Label("六维均值：M_base 2.8 · Baseline 2.6 · 方向 A 4.2");
            _sensesFooterLabel.AddToClassList("qh-label-micro");
            _sensesFooterLabel.style.whiteSpace = WhiteSpace.Normal;
            _sensesFooterLabel.style.marginTop = 5f;
            Add(_sensesFooterLabel);
        }

        public void SetData(AgentDreamBundle bundle)
        {
            _bundle = bundle;
            if (bundle == null)
            {
                _uclaHeaderLabel.text = "当前角色非哨兵队列（点击哨兵住户 / 护工查看 Qoder Dream 演进）";
                _sensesFooterLabel.text = "—";
                for (int i = 0; i < 6; i++)
                {
                    if (_sensesScoreLabels[i] != null) _sensesScoreLabels[i].text = "—";
                }
                _uclaCanvas.MarkDirtyRepaint();
                _sensesCanvas.MarkDirtyRepaint();
                return;
            }

            if (bundle.HasUcla3)
            {
                float delta = bundle.Day14DirectionAUcla3 - bundle.Day14BaselineUcla3;
                _uclaHeaderLabel.text =
                    $"UCLA-3：D7 {bundle.Day7Ucla3:F1} → D14 Base {bundle.Day14BaselineUcla3:F1} / 方向 A {bundle.Day14DirectionAUcla3:F1} ({delta:+0.0;-0.0;0.0})";
            }
            else
            {
                _uclaHeaderLabel.text = "护工哨兵：聚焦 Senses 六维工作意义感与耗竭演进（无 UCLA-3）";
            }

            UnpackSensesInto(bundle.Day7Senses, _cachedV7);
            UnpackSensesInto(bundle.Day14BaselineSenses, _cachedVBase);
            UnpackSensesInto(bundle.Day14DirectionASenses, _cachedVDirA);
            for (int i = 0; i < 6; i++)
            {
                if (_sensesScoreLabels[i] != null)
                {
                    _sensesScoreLabels[i].text = _cachedVDirA[i] > 0.01f ? $"{_cachedVDirA[i]:F1}" : "—";
                }
            }

            float avg7 = MeanSenses(bundle.Day7Senses);
            float avgBase = MeanSenses(bundle.Day14BaselineSenses);
            float avgDirA = MeanSenses(bundle.Day14DirectionASenses);
            float diff = avgDirA - avgBase;
            _sensesFooterLabel.text =
                $"六维均值：D7 基线 {avg7:F2} · D14 Base {avgBase:F2} · D14 方向 A {avgDirA:F2} ({diff:+0.00;-0.00;0.00})";

            _uclaCanvas.MarkDirtyRepaint();
            _sensesCanvas.MarkDirtyRepaint();
        }

        private static void AddAxisLabel(VisualElement parent, string text, float left, float top, float rightAlign = -1f)
        {
            Label lbl = new Label(text);
            lbl.pickingMode = PickingMode.Ignore;
            lbl.style.position = Position.Absolute;
            lbl.style.top = top;
            lbl.style.fontSize = 8.5f;
            lbl.style.color = SwissPaperPalette.InkMuted;
            if (rightAlign >= 0f)
            {
                lbl.style.right = rightAlign;
            }
            else
            {
                lbl.style.left = left;
            }
            parent.Add(lbl);
        }

        private void OnGenerateUclaChart(MeshGenerationContext ctx)
        {
            Rect rect = _uclaCanvas.contentRect;
            if (rect.width < 32f || rect.height < 24f)
            {
                return;
            }

            Painter2D painter = ctx.painter2D;
            const float padL = 20f;
            const float padR = 16f;
            const float padT = 10f;
            const float padB = 18f;
            float w = rect.width - padL - padR;
            float h = rect.height - padT - padB;

            // Horizontal guide lines for UCLA-3 levels 3, 6, 9
            painter.strokeColor = SwissPaperPalette.StrokeHairline;
            painter.lineWidth = 1f;
            for (int i = 0; i <= 2; i++)
            {
                float gy = padT + h * (i / 2f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(padL, gy));
                painter.LineTo(new Vector2(padL + w, gy));
                painter.Stroke();
            }

            if (_bundle == null || !_bundle.HasUcla3)
            {
                return;
            }

            float xStart = padL;
            float xSplit = padL + w * 0.45f;
            float xEnd = padL + w;

            // Copy-on-Write vertical split guide at Day 7
            painter.strokeColor = new Color(0.278f, 0.369f, 0.471f, 0.38f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(xSplit, padT - 3f));
            painter.LineTo(new Vector2(xSplit, padT + h + 3f));
            painter.Stroke();

            float y7 = MapUclaY(_bundle.Day7Ucla3, padT, h);
            float yBase = MapUclaY(_bundle.Day14BaselineUcla3, padT, h);
            float yDirA = MapUclaY(_bundle.Day14DirectionAUcla3, padT, h);

            // Day 1..7 shared M_base line
            painter.strokeColor = SwissPaperPalette.AccentSlate;
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(xStart, y7));
            painter.LineTo(new Vector2(xSplit, y7));
            painter.Stroke();

            // Day 7..14 Baseline branch
            painter.strokeColor = SwissPaperPalette.AccentTerracotta;
            painter.lineWidth = 1.8f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(xSplit, y7));
            painter.LineTo(new Vector2(xEnd, yBase));
            painter.Stroke();

            // Day 7..14 Direction A branch
            painter.strokeColor = SwissPaperPalette.AccentSage;
            painter.lineWidth = 2.4f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(xSplit, y7));
            painter.LineTo(new Vector2(xEnd, yDirA));
            painter.Stroke();

            DrawHaloDot(painter, new Vector2(xSplit, y7), 3.3f, SwissPaperPalette.AccentSlate);
            DrawHaloDot(painter, new Vector2(xEnd, yBase), 3.1f, SwissPaperPalette.AccentTerracotta);
            DrawHaloDot(painter, new Vector2(xEnd, yDirA), 3.6f, SwissPaperPalette.AccentSage);
        }

        private void OnGenerateSensesBars(MeshGenerationContext ctx)
        {
            Rect rect = _sensesCanvas.contentRect;
            if (rect.width < 60f || rect.height < 40f || _bundle == null)
            {
                return;
            }

            Painter2D painter = ctx.painter2D;
            float rowH = rect.height / 6f;
            float trackLeft = 48f;
            float trackRight = rect.width - 34f;
            float trackW = Mathf.Max(24f, trackRight - trackLeft);

            // Subtle vertical midpoint hairline (score = 3.0)
            float midX = trackLeft + trackW * 0.5f;
            painter.strokeColor = new Color(0.886f, 0.863f, 0.816f, 0.8f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(midX, 2f));
            painter.LineTo(new Vector2(midX, rect.height - 2f));
            painter.Stroke();

            for (int i = 0; i < 6; i++)
            {
                float cy = rowH * i + rowH * 0.52f;

                // Subtle warm track
                painter.fillColor = SwissPaperPalette.PaperWell;
                DrawRect(painter, trackLeft, cy - 3.5f, trackW, 7f);

                // Direction A Sage fill bar
                float dirW = Mathf.Clamp01((_cachedVDirA[i] - 1f) / 4f) * trackW;
                painter.fillColor = SwissPaperPalette.AccentSage;
                DrawRect(painter, trackLeft, cy - 3.5f, dirW, 7f);

                // Day 7 M_base vertical tick
                float x7 = trackLeft + Mathf.Clamp01((_cachedV7[i] - 1f) / 4f) * trackW;
                painter.strokeColor = SwissPaperPalette.InkSecondary;
                painter.lineWidth = 1.5f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x7, cy - 6f));
                painter.LineTo(new Vector2(x7, cy + 6f));
                painter.Stroke();

                // Day 14 Baseline marker dot
                float xBase = trackLeft + Mathf.Clamp01((_cachedVBase[i] - 1f) / 4f) * trackW;
                DrawHaloDot(painter, new Vector2(xBase, cy), 3.0f, SwissPaperPalette.AccentSlate);
            }
        }

        private static float MapUclaY(float score, float padT, float h)
        {
            float t = Mathf.Clamp01((score - 3f) / 6f);
            return padT + (1f - t) * h;
        }

        private static void DrawRect(Painter2D painter, float x, float y, float w, float h)
        {
            if (w <= 0.5f) return;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + w, y));
            painter.LineTo(new Vector2(x + w, y + h));
            painter.LineTo(new Vector2(x, y + h));
            painter.ClosePath();
            painter.Fill();
        }

        private static void DrawHaloDot(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = SwissPaperPalette.PaperCardElevated;
            painter.BeginPath();
            painter.Arc(center, radius + 1.4f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();

            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            painter.ClosePath();
            painter.Fill();
        }

        private static void UnpackSensesInto(Senses6DData s, float[] dst)
        {
            dst[0] = s.Security;
            dst[1] = s.Belonging;
            dst[2] = s.Continuity;
            dst[3] = s.Purpose;
            dst[4] = s.Achievement;
            dst[5] = s.Significance;
        }

        private static float MeanSenses(Senses6DData s)
        {
            return (s.Security + s.Belonging + s.Continuity + s.Purpose + s.Achievement + s.Significance) / 6f;
        }
    }
}
