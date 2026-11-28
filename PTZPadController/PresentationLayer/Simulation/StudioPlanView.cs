using PTZPadController.Simulation;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// Top view of the studio: stage, people, cameras with their field of view (colored with their tally lamp)
    /// and their focus distance.
    /// </summary>
    public sealed class StudioPlanView : FrameworkElement
    {
        private const double MinX = -StudioScene.RoomHalfWidth;
        private const double MaxX = StudioScene.RoomHalfWidth;
        private const double MinZ = StudioScene.RoomBackZ;
        private const double MaxZ = StudioScene.RoomFrontZ;
        private const double RefreshInterval = 1.0 / 20;

        private static readonly Brush RoomBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x22, 0x26, 0x2E)));
        private static readonly Brush StageBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6A, 0x46, 0x26)));
        private static readonly Brush PersonBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8)));
        private static readonly Brush ChairsBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x50, 0x20, 0x26)));
        private static readonly Brush ScreenBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0)));
        private static readonly Pen WallPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x60, 0x66, 0x70)), 1.5));
        private static readonly Pen FocusPen = Freeze(new Pen(Brushes.White, 1.5));

        private VirtualStudio m_Studio;
        private DateTime m_LastRender;

        public StudioPlanView()
        {
            Loaded += (s, e) => SimulationHost.FrameAdvanced += OnFrameAdvanced;
            Unloaded += (s, e) => SimulationHost.FrameAdvanced -= OnFrameAdvanced;
        }

        public VirtualStudio Studio
        {
            get => m_Studio;
            set
            {
                m_Studio = value;
                InvalidateVisual();
            }
        }

        private void OnFrameAdvanced(object sender, EventArgs e)
        {
            var now = DateTime.UtcNow;
            if (IsVisible && (now - m_LastRender).TotalSeconds >= RefreshInterval)
            {
                m_LastRender = now;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double scale = Math.Min(ActualWidth / (MaxX - MinX), ActualHeight / (MaxZ - MinZ));
            if (scale <= 0)
                return;
            double offsetX = (ActualWidth - (MaxX - MinX) * scale) / 2;
            double offsetY = (ActualHeight - (MaxZ - MinZ) * scale) / 2;
            Point P(double x, double z) => new Point(offsetX + (x - MinX) * scale, offsetY + (z - MinZ) * scale);

            dc.DrawRectangle(RoomBrush, WallPen, new Rect(P(MinX, MinZ), P(MaxX, MaxZ)));
            dc.DrawRectangle(StageBrush, null, new Rect(P(-StudioScene.StageHalfWidth, StudioScene.StageBackZ), P(StudioScene.StageHalfWidth, 0)));
            dc.DrawRectangle(ScreenBrush, null, new Rect(P(-3.2, MinZ), P(3.2, MinZ + 0.15)));
            dc.DrawRectangle(ChairsBrush, null, new Rect(P(-6.3, 2.2), P(-0.6, 6.3)));
            dc.DrawRectangle(ChairsBrush, null, new Rect(P(0.6, 2.2), P(6.3, 6.3)));
            foreach (var person in StudioScene.StagePeople)
                dc.DrawEllipse(PersonBrush, null, P(person.X, person.Y), 0.25 * scale, 0.25 * scale);

            if (m_Studio == null)
                return;

            int number = 1;
            foreach (var camera in m_Studio.Cameras)
            {
                var s = camera.GetState();
                var color = s.TallyRed ? Color.FromRgb(0xE5, 0x3E, 0x3E) : s.TallyGreen ? Color.FromRgb(0x3E, 0xC8, 0x5A) : Color.FromRgb(0x9A, 0xA4, 0xB0);
                var origin = P(s.Position.X, s.Position.Z);
                double yaw = s.Yaw * Math.PI / 180;
                double half = s.FieldOfView / 2 * Math.PI / 180;
                double reach = Math.Min(s.SubjectDistance, 14.0) + 1.0;

                Point Ray(double angle, double length) => P(s.Position.X + Math.Sin(angle) * length, s.Position.Z - Math.Cos(angle) * length);

                var cone = new StreamGeometry();
                using (var ctx = cone.Open())
                {
                    ctx.BeginFigure(origin, true, true);
                    ctx.LineTo(Ray(yaw - half, reach), true, false);
                    ctx.LineTo(Ray(yaw + half, reach), true, false);
                }
                cone.Freeze();
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x50, color.R, color.G, color.B)), new Pen(new SolidColorBrush(color), 1), cone);

                double focus = Math.Min(s.FocusDistance, reach);
                dc.DrawLine(FocusPen, Ray(yaw - half, focus), Ray(yaw + half, focus));

                dc.DrawEllipse(new SolidColorBrush(color), new Pen(Brushes.Black, 1), origin, 7, 7);
                var label = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 10, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(label, new Point(origin.X - label.Width / 2, origin.Y - label.Height / 2));
                number++;
            }
        }

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }
}
