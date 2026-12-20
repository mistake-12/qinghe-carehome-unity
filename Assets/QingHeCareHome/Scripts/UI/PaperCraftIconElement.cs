using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    public enum PaperCraftIconKind
    {
        QingHeSeal = 0,
        Play = 1,
        Pause = 2,
        TelemetryChart = 3,
        RoleplayDoor = 4,
        DreamLantern = 5,
        AtmosphereSunCloud = 6,
        PhotoLens = 7,
        CinemaTour = 8,
        SoundOn = 9,
        SoundOff = 10,
        WeatherSunny = 11,
        WeatherRain = 12,
        WeatherMist = 13,
        WeatherGinkgo = 14,
        CaregiverWalk = 15,
        VisitingFamily = 16,
        Wheelchair = 17,
        MemoryCard = 18,
        FollowEye = 19,
        FloorCutaway = 20,
        HalfWallDrop = 21,
        DawnRise = 22,
        DuskHorizon = 23,
        NightMoon = 24,
        CloseCross = 25,
        TiltShiftLens = 26,
        EmpathyBloom = 27,
        CityLandmark = 28
    }

    /// <summary>
    /// Handcrafted Swiss x Washi vector line-art icon rendered via Unity UI Toolkit Painter2D.
    /// Zero emoji glyphs, zero raster blur at 1080p/4K, crisp 1.4px rounded strokes.
    /// </summary>
    public sealed class PaperCraftIconElement : VisualElement
    {
        private PaperCraftIconKind _kind;
        private Color _strokeColor;
        private float _strokeWidth;

        public PaperCraftIconKind Kind
        {
            get => _kind;
            set
            {
                if (_kind != value)
                {
                    _kind = value;
                    MarkDirtyRepaint();
                }
            }
        }

        public Color StrokeColor
        {
            get => _strokeColor;
            set
            {
                if (_strokeColor != value)
                {
                    _strokeColor = value;
                    MarkDirtyRepaint();
                }
            }
        }

        public PaperCraftIconElement(
            PaperCraftIconKind kind,
            float sizePx = 15f,
            Color? strokeColor = null,
            float strokeWidth = 1.45f)
        {
            _kind = kind;
            _strokeColor = strokeColor ?? SwissPaperPalette.InkPrimary;
            _strokeWidth = strokeWidth;

            pickingMode = PickingMode.Ignore;
            style.width = sizePx;
            style.height = sizePx;
            style.flexShrink = 0f;
            generateVisualContent += OnGenerateVisualContent;
        }

        private void OnGenerateVisualContent(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            if (r.width < 4f || r.height < 4f)
            {
                return;
            }

            float s = Mathf.Min(r.width, r.height);
            float ox = (r.width - s) * 0.5f;
            float oy = (r.height - s) * 0.5f;
            Painter2D p = ctx.painter2D;
            p.strokeColor = _strokeColor;
            p.fillColor = _strokeColor;
            p.lineWidth = _strokeWidth;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            switch (_kind)
            {
                case PaperCraftIconKind.QingHeSeal:
                    DrawQingHeSeal(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.Play:
                    DrawPlay(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.Pause:
                    DrawPause(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.TelemetryChart:
                    DrawTelemetryChart(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.RoleplayDoor:
                    DrawRoleplayDoor(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.DreamLantern:
                    DrawDreamLantern(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.AtmosphereSunCloud:
                    DrawAtmosphereSunCloud(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.PhotoLens:
                    DrawPhotoLens(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.CinemaTour:
                    DrawCinemaTour(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.SoundOn:
                    DrawSound(p, ox, oy, s, false);
                    break;
                case PaperCraftIconKind.SoundOff:
                    DrawSound(p, ox, oy, s, true);
                    break;
                case PaperCraftIconKind.WeatherSunny:
                    DrawSun(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.WeatherRain:
                    DrawRain(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.WeatherMist:
                    DrawMist(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.WeatherGinkgo:
                    DrawGinkgo(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.CaregiverWalk:
                    DrawCaregiverWalk(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.VisitingFamily:
                    DrawVisitingFamily(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.Wheelchair:
                    DrawWheelchair(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.MemoryCard:
                    DrawMemoryCard(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.FollowEye:
                    DrawFollowEye(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.FloorCutaway:
                    DrawFloorCutaway(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.HalfWallDrop:
                    DrawHalfWallDrop(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.DawnRise:
                    DrawHorizonSun(p, ox, oy, s, true);
                    break;
                case PaperCraftIconKind.DuskHorizon:
                    DrawHorizonSun(p, ox, oy, s, false);
                    break;
                case PaperCraftIconKind.NightMoon:
                    DrawMoon(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.CloseCross:
                    DrawCloseCross(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.TiltShiftLens:
                    DrawTiltShiftLens(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.EmpathyBloom:
                    DrawEmpathyBloom(p, ox, oy, s);
                    break;
                case PaperCraftIconKind.CityLandmark:
                    DrawCityLandmark(p, ox, oy, s);
                    break;
            }
        }

        private static Vector2 Pt(float ox, float oy, float s, float nx, float ny)
        {
            return new Vector2(ox + nx * s, oy + ny * s);
        }

        private static void DrawQingHeSeal(Painter2D p, float ox, float oy, float s)
        {
            // Rounded square Oriental courtyard seal with celadon leaf-courtyard stroke + vermilion accent dot
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.16f, 0.12f));
            p.LineTo(Pt(ox, oy, s, 0.84f, 0.12f));
            p.LineTo(Pt(ox, oy, s, 0.88f, 0.16f));
            p.LineTo(Pt(ox, oy, s, 0.88f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.84f, 0.88f));
            p.LineTo(Pt(ox, oy, s, 0.16f, 0.88f));
            p.LineTo(Pt(ox, oy, s, 0.12f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.12f, 0.16f));
            p.ClosePath();
            p.Stroke();

            // U-shaped QingHe courtyard silhouette inside seal
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.30f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.30f, 0.70f));
            p.LineTo(Pt(ox, oy, s, 0.70f, 0.70f));
            p.LineTo(Pt(ox, oy, s, 0.70f, 0.32f));
            p.Stroke();

            // Vermilion inner hearth dot
            p.fillColor = SwissPaperPalette.AccentTerracotta;
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.44f), s * 0.105f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }

        private static void DrawPlay(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.30f, 0.20f));
            p.LineTo(Pt(ox, oy, s, 0.80f, 0.50f));
            p.LineTo(Pt(ox, oy, s, 0.30f, 0.80f));
            p.ClosePath();
            p.Fill();
        }

        private static void DrawPause(Painter2D p, float ox, float oy, float s)
        {
            p.lineWidth = Mathf.Max(2.0f, s * 0.15f);
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.34f, 0.24f));
            p.LineTo(Pt(ox, oy, s, 0.34f, 0.76f));
            p.MoveTo(Pt(ox, oy, s, 0.66f, 0.24f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.76f));
            p.Stroke();
        }

        private static void DrawTelemetryChart(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.16f, 0.80f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.80f));
            p.MoveTo(Pt(ox, oy, s, 0.22f, 0.66f));
            p.LineTo(Pt(ox, oy, s, 0.42f, 0.42f));
            p.LineTo(Pt(ox, oy, s, 0.60f, 0.54f));
            p.LineTo(Pt(ox, oy, s, 0.82f, 0.24f));
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.82f, 0.24f), s * 0.08f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }

        private static void DrawRoleplayDoor(Painter2D p, float ox, float oy, float s)
        {
            // Poetic arched courtyard doorway + warm threshold path
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.22f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.22f, 0.44f));
            p.Arc(Pt(ox, oy, s, 0.50f, 0.44f), s * 0.28f, Angle.Degrees(180f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.LineTo(Pt(ox, oy, s, 0.78f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.50f));
            p.Stroke();
        }

        private static void DrawDreamLantern(Painter2D p, float ox, float oy, float s)
        {
            // Paper lantern / 4-point night star
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.12f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.54f, 0.46f), Pt(ox, oy, s, 0.88f, 0.50f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.54f, 0.54f), Pt(ox, oy, s, 0.50f, 0.88f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.46f, 0.54f), Pt(ox, oy, s, 0.12f, 0.50f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.46f, 0.46f), Pt(ox, oy, s, 0.50f, 0.12f));
            p.ClosePath();
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.50f), s * 0.08f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }

        private static void DrawAtmosphereSunCloud(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.62f, 0.34f), s * 0.16f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.24f, 0.78f));
            p.LineTo(Pt(ox, oy, s, 0.72f, 0.78f));
            p.Arc(Pt(ox, oy, s, 0.70f, 0.64f), s * 0.14f, Angle.Degrees(90f), Angle.Degrees(-90f), ArcDirection.CounterClockwise);
            p.Arc(Pt(ox, oy, s, 0.46f, 0.56f), s * 0.18f, Angle.Degrees(-20f), Angle.Degrees(-170f), ArcDirection.CounterClockwise);
            p.Arc(Pt(ox, oy, s, 0.26f, 0.66f), s * 0.12f, Angle.Degrees(200f), Angle.Degrees(90f), ArcDirection.CounterClockwise);
            p.Stroke();
        }

        private static void DrawPhotoLens(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.34f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.40f, 0.22f));
            p.LineTo(Pt(ox, oy, s, 0.60f, 0.22f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.78f));
            p.LineTo(Pt(ox, oy, s, 0.14f, 0.78f));
            p.ClosePath();
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.55f), s * 0.15f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();
        }

        private static void DrawCinemaTour(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.30f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.30f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.74f));
            p.LineTo(Pt(ox, oy, s, 0.14f, 0.74f));
            p.ClosePath();
            p.MoveTo(Pt(ox, oy, s, 0.66f, 0.44f));
            p.LineTo(Pt(ox, oy, s, 0.88f, 0.32f));
            p.LineTo(Pt(ox, oy, s, 0.88f, 0.72f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.60f));
            p.Stroke();
        }

        private static void DrawSound(Painter2D p, float ox, float oy, float s, bool muted)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.16f, 0.40f));
            p.LineTo(Pt(ox, oy, s, 0.34f, 0.40f));
            p.LineTo(Pt(ox, oy, s, 0.54f, 0.22f));
            p.LineTo(Pt(ox, oy, s, 0.54f, 0.78f));
            p.LineTo(Pt(ox, oy, s, 0.34f, 0.60f));
            p.LineTo(Pt(ox, oy, s, 0.16f, 0.60f));
            p.ClosePath();
            p.Stroke();

            if (muted)
            {
                p.BeginPath();
                p.MoveTo(Pt(ox, oy, s, 0.66f, 0.36f));
                p.LineTo(Pt(ox, oy, s, 0.86f, 0.64f));
                p.MoveTo(Pt(ox, oy, s, 0.86f, 0.36f));
                p.LineTo(Pt(ox, oy, s, 0.66f, 0.64f));
                p.Stroke();
            }
            else
            {
                p.BeginPath();
                p.Arc(Pt(ox, oy, s, 0.56f, 0.50f), s * 0.17f, Angle.Degrees(-45f), Angle.Degrees(45f), ArcDirection.Clockwise);
                p.Stroke();
                p.BeginPath();
                p.Arc(Pt(ox, oy, s, 0.56f, 0.50f), s * 0.29f, Angle.Degrees(-45f), Angle.Degrees(45f), ArcDirection.Clockwise);
                p.Stroke();
            }
        }

        private static void DrawSun(Painter2D p, float ox, float oy, float s)
        {
            Vector2 c = Pt(ox, oy, s, 0.50f, 0.50f);
            p.BeginPath();
            p.Arc(c, s * 0.19f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            for (int i = 0; i < 8; i++)
            {
                float rad = i * Mathf.PI * 0.25f;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                p.BeginPath();
                p.MoveTo(c + dir * (s * 0.28f));
                p.LineTo(c + dir * (s * 0.38f));
                p.Stroke();
            }
        }

        private static void DrawRain(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.22f, 0.52f));
            p.LineTo(Pt(ox, oy, s, 0.78f, 0.52f));
            p.Arc(Pt(ox, oy, s, 0.66f, 0.38f), s * 0.14f, Angle.Degrees(60f), Angle.Degrees(-140f), ArcDirection.CounterClockwise);
            p.Arc(Pt(ox, oy, s, 0.38f, 0.38f), s * 0.16f, Angle.Degrees(-30f), Angle.Degrees(-190f), ArcDirection.CounterClockwise);
            p.Stroke();

            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.32f, 0.64f));
            p.LineTo(Pt(ox, oy, s, 0.26f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.52f, 0.64f));
            p.LineTo(Pt(ox, oy, s, 0.46f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.72f, 0.64f));
            p.LineTo(Pt(ox, oy, s, 0.66f, 0.84f));
            p.Stroke();
        }

        private static void DrawMist(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.16f, 0.32f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.36f, 0.22f), Pt(ox, oy, s, 0.54f, 0.32f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.70f, 0.40f), Pt(ox, oy, s, 0.84f, 0.30f));

            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.54f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.38f, 0.44f), Pt(ox, oy, s, 0.58f, 0.54f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.74f, 0.62f), Pt(ox, oy, s, 0.86f, 0.52f));

            p.MoveTo(Pt(ox, oy, s, 0.22f, 0.74f));
            p.LineTo(Pt(ox, oy, s, 0.78f, 0.74f));
            p.Stroke();
        }

        private static void DrawGinkgo(Painter2D p, float ox, float oy, float s)
        {
            // Delicate ginkgo fan leaf silhouette
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.88f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.60f));
            p.LineTo(Pt(ox, oy, s, 0.18f, 0.34f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.32f, 0.14f), Pt(ox, oy, s, 0.48f, 0.26f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.36f));
            p.LineTo(Pt(ox, oy, s, 0.52f, 0.26f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.68f, 0.14f), Pt(ox, oy, s, 0.82f, 0.34f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.60f));
            p.Stroke();
        }

        private static void DrawCaregiverWalk(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.24f), s * 0.11f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.37f));
            p.LineTo(Pt(ox, oy, s, 0.48f, 0.62f));
            p.LineTo(Pt(ox, oy, s, 0.32f, 0.86f));
            p.MoveTo(Pt(ox, oy, s, 0.48f, 0.62f));
            p.LineTo(Pt(ox, oy, s, 0.68f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.30f, 0.48f));
            p.LineTo(Pt(ox, oy, s, 0.70f, 0.48f));
            p.Stroke();
        }

        private static void DrawVisitingFamily(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.80f));
            p.BezierCurveTo(Pt(ox, oy, s, 0.14f, 0.58f), Pt(ox, oy, s, 0.16f, 0.22f), Pt(ox, oy, s, 0.36f, 0.24f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.46f, 0.26f), Pt(ox, oy, s, 0.50f, 0.36f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.54f, 0.26f), Pt(ox, oy, s, 0.64f, 0.24f));
            p.BezierCurveTo(Pt(ox, oy, s, 0.84f, 0.22f), Pt(ox, oy, s, 0.86f, 0.58f), Pt(ox, oy, s, 0.50f, 0.80f));
            p.ClosePath();
            p.Stroke();
        }

        private static void DrawWheelchair(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.44f, 0.22f), s * 0.09f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.44f, 0.34f));
            p.LineTo(Pt(ox, oy, s, 0.44f, 0.56f));
            p.LineTo(Pt(ox, oy, s, 0.70f, 0.56f));
            p.LineTo(Pt(ox, oy, s, 0.78f, 0.80f));
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.44f, 0.66f), s * 0.21f, Angle.Degrees(30f), Angle.Degrees(320f), ArcDirection.Clockwise);
            p.Stroke();
        }

        private static void DrawMemoryCard(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.20f, 0.18f));
            p.LineTo(Pt(ox, oy, s, 0.80f, 0.18f));
            p.LineTo(Pt(ox, oy, s, 0.80f, 0.82f));
            p.LineTo(Pt(ox, oy, s, 0.20f, 0.82f));
            p.ClosePath();
            p.MoveTo(Pt(ox, oy, s, 0.32f, 0.38f));
            p.LineTo(Pt(ox, oy, s, 0.68f, 0.38f));
            p.MoveTo(Pt(ox, oy, s, 0.32f, 0.54f));
            p.LineTo(Pt(ox, oy, s, 0.68f, 0.54f));
            p.MoveTo(Pt(ox, oy, s, 0.32f, 0.68f));
            p.LineTo(Pt(ox, oy, s, 0.54f, 0.68f));
            p.Stroke();
        }

        private static void DrawFollowEye(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.12f, 0.50f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.50f, 0.18f), Pt(ox, oy, s, 0.88f, 0.50f));
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.50f, 0.82f), Pt(ox, oy, s, 0.12f, 0.50f));
            p.ClosePath();
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.50f), s * 0.12f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }

        private static void DrawFloorCutaway(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.16f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.34f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.52f));
            p.LineTo(Pt(ox, oy, s, 0.14f, 0.34f));
            p.ClosePath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.54f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.72f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.54f));
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.72f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.90f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.72f));
            p.Stroke();
        }

        private static void DrawHalfWallDrop(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.16f, 0.78f));
            p.LineTo(Pt(ox, oy, s, 0.16f, 0.24f));
            p.LineTo(Pt(ox, oy, s, 0.52f, 0.24f));
            p.LineTo(Pt(ox, oy, s, 0.52f, 0.54f));
            p.LineTo(Pt(ox, oy, s, 0.84f, 0.54f));
            p.LineTo(Pt(ox, oy, s, 0.84f, 0.78f));
            p.ClosePath();
            p.Stroke();
        }

        private static void DrawHorizonSun(Painter2D p, float ox, float oy, float s, bool rising)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.72f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.72f));
            p.Stroke();

            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.72f), s * 0.22f, Angle.Degrees(180f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();

            p.BeginPath();
            if (rising)
            {
                p.MoveTo(Pt(ox, oy, s, 0.50f, 0.36f));
                p.LineTo(Pt(ox, oy, s, 0.50f, 0.16f));
                p.MoveTo(Pt(ox, oy, s, 0.38f, 0.26f));
                p.LineTo(Pt(ox, oy, s, 0.50f, 0.16f));
                p.LineTo(Pt(ox, oy, s, 0.62f, 0.26f));
            }
            else
            {
                p.MoveTo(Pt(ox, oy, s, 0.50f, 0.18f));
                p.LineTo(Pt(ox, oy, s, 0.50f, 0.38f));
                p.MoveTo(Pt(ox, oy, s, 0.38f, 0.28f));
                p.LineTo(Pt(ox, oy, s, 0.50f, 0.38f));
                p.LineTo(Pt(ox, oy, s, 0.62f, 0.28f));
            }
            p.Stroke();
        }

        private static void DrawMoon(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.52f, 0.50f), s * 0.30f, Angle.Degrees(45f), Angle.Degrees(290f), ArcDirection.Clockwise);
            p.QuadraticCurveTo(Pt(ox, oy, s, 0.44f, 0.50f), Pt(ox, oy, s, 0.73f, 0.71f));
            p.Stroke();
        }

        private static void DrawCloseCross(Painter2D p, float ox, float oy, float s)
        {
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.26f, 0.26f));
            p.LineTo(Pt(ox, oy, s, 0.74f, 0.74f));
            p.MoveTo(Pt(ox, oy, s, 0.74f, 0.26f));
            p.LineTo(Pt(ox, oy, s, 0.26f, 0.74f));
            p.Stroke();
        }

        private static void DrawTiltShiftLens(Painter2D p, float ox, float oy, float s)
        {
            // Minimalist miniature tilt-shift focus band + soft upper/lower focal plane lines
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.36f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.36f));
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.64f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.64f));
            p.Stroke();

            // Upper & lower bokeh dashed hints
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.26f, 0.20f));
            p.LineTo(Pt(ox, oy, s, 0.44f, 0.20f));
            p.MoveTo(Pt(ox, oy, s, 0.56f, 0.20f));
            p.LineTo(Pt(ox, oy, s, 0.74f, 0.20f));
            p.MoveTo(Pt(ox, oy, s, 0.26f, 0.80f));
            p.LineTo(Pt(ox, oy, s, 0.44f, 0.80f));
            p.MoveTo(Pt(ox, oy, s, 0.56f, 0.80f));
            p.LineTo(Pt(ox, oy, s, 0.74f, 0.80f));
            p.Stroke();

            // Crisp focal center diamond
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.50f, 0.42f));
            p.LineTo(Pt(ox, oy, s, 0.58f, 0.50f));
            p.LineTo(Pt(ox, oy, s, 0.50f, 0.58f));
            p.LineTo(Pt(ox, oy, s, 0.42f, 0.50f));
            p.ClosePath();
            p.Fill();
        }

        private static void DrawEmpathyBloom(Painter2D p, float ox, float oy, float s)
        {
            // Concentric watercolor ripple waves radiating from a warm hearth core
            Vector2 c = Pt(ox, oy, s, 0.50f, 0.50f);
            p.BeginPath();
            p.Arc(c, s * 0.11f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();

            p.BeginPath();
            p.Arc(c, s * 0.24f, Angle.Degrees(-35f), Angle.Degrees(220f), ArcDirection.Clockwise);
            p.Stroke();

            p.BeginPath();
            p.Arc(c, s * 0.37f, Angle.Degrees(15f), Angle.Degrees(285f), ArcDirection.Clockwise);
            p.Stroke();
        }

        private static void DrawCityLandmark(Painter2D p, float ox, float oy, float s)
        {
            // Architectural stepped landmark silhouette + warm beacon dot above
            p.BeginPath();
            p.MoveTo(Pt(ox, oy, s, 0.14f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.86f, 0.84f));
            p.MoveTo(Pt(ox, oy, s, 0.24f, 0.84f));
            p.LineTo(Pt(ox, oy, s, 0.24f, 0.52f));
            p.LineTo(Pt(ox, oy, s, 0.40f, 0.52f));
            p.LineTo(Pt(ox, oy, s, 0.40f, 0.34f));
            p.LineTo(Pt(ox, oy, s, 0.60f, 0.34f));
            p.LineTo(Pt(ox, oy, s, 0.60f, 0.56f));
            p.LineTo(Pt(ox, oy, s, 0.76f, 0.56f));
            p.LineTo(Pt(ox, oy, s, 0.76f, 0.84f));
            p.Stroke();

            // Glowing amber beacon point above spire
            p.BeginPath();
            p.Arc(Pt(ox, oy, s, 0.50f, 0.18f), s * 0.085f, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.ClosePath();
            p.Fill();
        }
    }
}
