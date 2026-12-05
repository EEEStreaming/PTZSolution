using PTZPadController.Simulation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// The 3D studio filmed by the virtual cameras: a stage with a speaker, a band and a projection screen,
    /// an audience, closed by walls and a ceiling. Coordinates in meters: X to the right, Y up,
    /// Z towards the cameras. The front edge of the stage is at z = 0, the cameras at z = 9.
    /// The model is built once and frozen, then shared by every viewport.
    /// </summary>
    public sealed class StudioScene
    {
        public const double RoomHalfWidth = 10.0;
        public const double RoomBackZ = -6.5;
        public const double RoomFrontZ = 12.0;
        public const double RoomHeight = 6.5;
        public const double StageHalfWidth = 7.0;
        public const double StageBackZ = -6.0;
        public const double StageHeight = 0.4;
        /// <summary>Distance used for the focus when the camera looks at nothing.</summary>
        public const double FarDistance = 50.0;

        private static StudioScene s_Shared;

        private readonly Dictionary<Color, MeshBuilder> m_Builders = new Dictionary<Color, MeshBuilder>();
        private readonly Model3DGroup m_Group = new Model3DGroup();
        private readonly ModelVisual3D m_HitTestVisual;

        /// <summary>Positions (x, z) of the people standing on the stage, used by the plan view.</summary>
        public static readonly IReadOnlyList<Point> StagePeople = new[]
        {
            new Point(0, -2.1), new Point(-2.0, -2.7), new Point(2.0, -2.7),
            new Point(-4.3, -3.4), new Point(4.4, -3.6), new Point(0, -5.2)
        };

        private StudioScene()
        {
            Build();
            m_Group.Freeze();
            Model = m_Group;
            m_HitTestVisual = new ModelVisual3D { Content = Model };
        }

        /// <summary>The scene, built on first use (UI thread).</summary>
        public static StudioScene Shared => s_Shared ??= new StudioScene();

        public Model3D Model { get; }

        /// <summary>Brush shown when the source is not a camera (unused ATEM input).</summary>
        public static Brush CreateColorBarsBrush(string label) => CreateTestPatternBrush(label);

        /// <summary>Distance to the first surface along a ray, or <see cref="FarDistance"/>.</summary>
        public double CastRay(Vec3 origin, Vec3 direction)
        {
            double best = double.MaxValue;
            var parameters = new RayHitTestParameters(new Point3D(origin.X, origin.Y, origin.Z), new Vector3D(direction.X, direction.Y, direction.Z));
            VisualTreeHelper.HitTest(m_HitTestVisual, null, result =>
            {
                if (result is RayHitTestResult ray && ray.DistanceToRayOrigin > 0.05 && ray.DistanceToRayOrigin < best)
                    best = ray.DistanceToRayOrigin;
                return HitTestResultBehavior.Continue;
            }, parameters);
            return best == double.MaxValue ? FarDistance : Math.Min(best, FarDistance);
        }

        #region Scene construction

        private void Build()
        {
            m_Group.Children.Add(new AmbientLight(Color.FromRgb(0x48, 0x48, 0x50)));
            m_Group.Children.Add(new DirectionalLight(Color.FromRgb(0xB8, 0xB0, 0xA0), new Vector3D(-0.3, -1.0, -0.6)));
            m_Group.Children.Add(new DirectionalLight(Color.FromRgb(0x80, 0x80, 0x88), new Vector3D(0.25, -0.45, -1.0)));
            m_Group.Children.Add(new DirectionalLight(Color.FromRgb(0x30, 0x30, 0x40), new Vector3D(0.1, -0.2, 1.0)));

            BuildRoom();
            BuildStage();
            BuildBand();
            BuildAudience();
            BuildRigging();

            foreach (var pair in m_Builders)
            {
                if (pair.Value.IsEmpty)
                    continue;
                var model = new GeometryModel3D(pair.Value.ToMesh(), Diffuse(pair.Key));
                m_Group.Children.Add(model);
            }
        }

        private MeshBuilder B(Color color)
        {
            if (!m_Builders.TryGetValue(color, out var builder))
            {
                builder = new MeshBuilder();
                m_Builders.Add(color, builder);
            }
            return builder;
        }

        private static Material Diffuse(Color color)
        {
            var material = new DiffuseMaterial(new SolidColorBrush(color));
            material.Freeze();
            return material;
        }

        private void AddTexturedQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3, Brush brush, bool emissive)
        {
            var mb = new MeshBuilder();
            mb.AddQuad(p0, p1, p2, p3);
            Material material;
            if (emissive)
            {
                var group = new MaterialGroup();
                group.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20))));
                group.Children.Add(new EmissiveMaterial(brush));
                material = group;
            }
            else
            {
                material = new DiffuseMaterial(brush);
            }
            material.Freeze();
            m_Group.Children.Add(new GeometryModel3D(mb.ToMesh(), material));
        }

        private void BuildRoom()
        {
            double w = RoomHalfWidth, h = RoomHeight, zb = RoomBackZ, zf = RoomFrontZ;

            // floor with a checker pattern, to feel the movements
            AddTexturedQuad(new Point3D(-w, 0, zf), new Point3D(w, 0, zf), new Point3D(w, 0, zb), new Point3D(-w, 0, zb), CreateCheckerBrush(), false);
            // ceiling (seen from below)
            B(Color.FromRgb(0x1C, 0x1E, 0x24)).AddQuad(new Point3D(-w, h, zb), new Point3D(w, h, zb), new Point3D(w, h, zf), new Point3D(-w, h, zf));
            // back wall
            B(Color.FromRgb(0x1F, 0x2B, 0x3D)).AddQuad(new Point3D(-w, 0, zb), new Point3D(w, 0, zb), new Point3D(w, h, zb), new Point3D(-w, h, zb));
            // side walls, facing the inside
            var side = B(Color.FromRgb(0x30, 0x34, 0x3C));
            side.AddQuad(new Point3D(-w, 0, zf), new Point3D(-w, 0, zb), new Point3D(-w, h, zb), new Point3D(-w, h, zf));
            side.AddQuad(new Point3D(w, 0, zb), new Point3D(w, 0, zf), new Point3D(w, h, zf), new Point3D(w, h, zb));
            // rear wall behind the cameras
            B(Color.FromRgb(0x26, 0x29, 0x30)).AddQuad(new Point3D(w, 0, zf), new Point3D(-w, 0, zf), new Point3D(-w, h, zf), new Point3D(w, h, zf));

            // vertical acoustic panels on the side walls, useful references when panning
            var panel = B(Color.FromRgb(0x4A, 0x3A, 0x5A));
            for (double z = -4; z <= 10; z += 3.5)
            {
                panel.AddBox(new Point3D(-w + 0.05, 1.0, z), 0.1, 3.5, 1.2);
                panel.AddBox(new Point3D(w - 0.05, 1.0, z), 0.1, 3.5, 1.2);
            }

            // projection screen with a test pattern
            AddTexturedQuad(new Point3D(-3.2, 2.2, zb + 0.05), new Point3D(3.2, 2.2, zb + 0.05), new Point3D(3.2, 5.8, zb + 0.05), new Point3D(-3.2, 5.8, zb + 0.05),
                CreateTestPatternBrush("VIRTUAL STUDIO"), true);
            // frame behind the screen, its front face stays behind the screen surface (no z-fighting)
            B(Color.FromRgb(0x10, 0x10, 0x10)).AddBox(new Point3D(0, 2.1, zb + 0.015), 6.6, 3.8, 0.03);

            // numbered markers above the screen and on the side of the stage, to check framings and presets
            for (int i = 0; i < 9; i++)
            {
                double x = -8 + 2 * i;
                if (Math.Abs(x) < 3.5)
                    AddTexturedQuad(new Point3D(x - 0.25, 6.0, zb + 0.05), new Point3D(x + 0.25, 6.0, zb + 0.05), new Point3D(x + 0.25, 6.4, zb + 0.05), new Point3D(x - 0.25, 6.4, zb + 0.05),
                        CreateLabelBrush((i + 1).ToString(CultureInfo.InvariantCulture), Color.FromRgb(0xF0, 0xC0, 0x30), Colors.Black), false);
                else
                    AddTexturedQuad(new Point3D(x - 0.35, 2.6, zb + 0.05), new Point3D(x + 0.35, 2.6, zb + 0.05), new Point3D(x + 0.35, 3.3, zb + 0.05), new Point3D(x - 0.35, 3.3, zb + 0.05),
                        CreateLabelBrush((i + 1).ToString(CultureInfo.InvariantCulture), Color.FromRgb(0xF0, 0xC0, 0x30), Colors.Black), false);
            }
        }

        private void BuildStage()
        {
            double sh = StageHeight;
            var wood = B(Color.FromRgb(0x8A, 0x5A, 0x30));
            wood.AddBox(new Point3D(0, 0, StageBackZ / 2), StageHalfWidth * 2, sh, -StageBackZ);
            // stage front edge marks every meter
            var tape = B(Color.FromRgb(0xE8, 0xE8, 0xE8));
            for (int x = -6; x <= 6; x++)
                tape.AddBox(new Point3D(x, sh, -0.06), x == 0 ? 0.3 : 0.12, 0.004, 0.12);

            // lectern and speaker
            B(Color.FromRgb(0x5A, 0x3A, 0x22)).AddBox(new Point3D(0, sh, -1.6), 0.7, 1.1, 0.5);
            B(Color.FromRgb(0x2A, 0x2A, 0x2A)).AddTube(new Point3D(0.15, sh + 1.1, -1.75), new Point3D(0.05, sh + 1.4, -1.95), 0.01, 0.01, 8);
            AddPerson(new Point3D(0, sh, -2.1), Color.FromRgb(0x2E, 0x5C, 0xB8));

            // stage monitors (wedges)
            var black = B(Color.FromRgb(0x18, 0x18, 0x18));
            black.AddBox(new Point3D(-3.0, sh, -0.45), 0.6, 0.35, 0.45);
            black.AddBox(new Point3D(3.0, sh, -0.45), 0.6, 0.35, 0.45);

            // plants in the back corners
            foreach (var x in new[] { -6.4, 6.4 })
            {
                B(Color.FromRgb(0x7A, 0x4A, 0x2A)).AddTube(new Point3D(x, sh, -5.6), new Point3D(x, sh + 0.45, -5.6), 0.2, 0.26);
                B(Color.FromRgb(0x2F, 0x7A, 0x3A)).AddSphere(new Point3D(x, sh + 1.0, -5.6), 0.55);
                B(Color.FromRgb(0x3C, 0x8F, 0x45)).AddSphere(new Point3D(x + 0.15, sh + 1.5, -5.5), 0.35);
            }
        }

        private void BuildBand()
        {
            double sh = StageHeight;
            var metal = B(Color.FromRgb(0x55, 0x58, 0x5E));

            // singers with microphone stands
            AddPerson(new Point3D(-2.0, sh, -2.7), Color.FromRgb(0x8E, 0x3C, 0xB0));
            AddPerson(new Point3D(2.0, sh, -2.7), Color.FromRgb(0xE0, 0x7A, 0x1E));
            foreach (var x in new[] { -2.0, 2.0 })
            {
                metal.AddTube(new Point3D(x, sh, -2.2), new Point3D(x, sh + 1.5, -2.2), 0.012, 0.012, 8);
                B(Color.FromRgb(0x20, 0x20, 0x20)).AddSphere(new Point3D(x, sh + 1.53, -2.25), 0.035, 10, 6);
            }

            // guitarist
            AddPerson(new Point3D(-4.3, sh, -3.4), Color.FromRgb(0xC0, 0x30, 0x30));
            B(Color.FromRgb(0xA0, 0x60, 0x20)).AddBox(new Point3D(-4.3, sh + 0.85, -3.15), 0.38, 0.3, 0.08);
            B(Color.FromRgb(0x30, 0x30, 0x30)).AddBox(new Point3D(-5.2, sh, -3.8), 0.6, 0.55, 0.35); // amplifier

            // keyboard player
            AddPerson(new Point3D(4.4, sh, -3.6), Color.FromRgb(0x2E, 0x9A, 0x55));
            B(Color.FromRgb(0x15, 0x15, 0x15)).AddBox(new Point3D(4.4, sh + 0.82, -3.05), 1.3, 0.1, 0.38);
            B(Color.FromRgb(0xF2, 0xF2, 0xF2)).AddBox(new Point3D(4.4, sh + 0.92, -2.95), 1.2, 0.015, 0.15);
            metal.AddTube(new Point3D(3.9, sh, -3.05), new Point3D(3.9, sh + 0.82, -3.05), 0.02, 0.02, 8);
            metal.AddTube(new Point3D(4.9, sh, -3.05), new Point3D(4.9, sh + 0.82, -3.05), 0.02, 0.02, 8);

            // drummer and drum kit
            AddPerson(new Point3D(0, sh, -5.2), Color.FromRgb(0xE8, 0xC8, 0x20));
            var drum = B(Color.FromRgb(0xB0, 0x20, 0x30));
            drum.AddTube(new Point3D(-0.3, sh + 0.3, -4.5), new Point3D(0.3, sh + 0.3, -4.5), 0.3, 0.3, 24); // bass drum, lying
            drum.AddTube(new Point3D(0.65, sh, -4.7), new Point3D(0.65, sh + 0.55, -4.7), 0.22, 0.22);      // floor tom
            drum.AddTube(new Point3D(-0.5, sh + 0.6, -4.75), new Point3D(-0.5, sh + 0.75, -4.75), 0.18, 0.18); // snare
            var cymbal = B(Color.FromRgb(0xD4, 0xA8, 0x30));
            foreach (var p in new[] { new Point3D(-0.85, sh, -4.4), new Point3D(0.95, sh, -4.3) })
            {
                metal.AddTube(p, new Point3D(p.X, sh + 1.3, p.Z), 0.012, 0.012, 8);
                cymbal.AddTube(new Point3D(p.X, sh + 1.3, p.Z), new Point3D(p.X, sh + 1.31, p.Z), 0.25, 0.25, 24);
            }
        }

        private void BuildAudience()
        {
            var seat = B(Color.FromRgb(0x7A, 0x1E, 0x28));
            var frame = B(Color.FromRgb(0x22, 0x22, 0x26));
            var rng = new Random(42);
            Color[] shirts =
            {
                Color.FromRgb(0x3A, 0x6E, 0xA5), Color.FromRgb(0xA5, 0x3A, 0x3A), Color.FromRgb(0x5E, 0x5E, 0x5E),
                Color.FromRgb(0x3A, 0xA5, 0x7A), Color.FromRgb(0xD0, 0xD0, 0xC0), Color.FromRgb(0x6A, 0x4A, 0x8A)
            };

            for (int row = 0; row < 4; row++)
            {
                double z = 2.5 + row * 1.1;
                for (int i = 1; i <= 6; i++)
                {
                    foreach (var side in new[] { -1, 1 })
                    {
                        double x = side * (0.3 + i * 0.95);
                        frame.AddBox(new Point3D(x, 0, z), 0.42, 0.42, 0.42);
                        seat.AddBox(new Point3D(x, 0.42, z), 0.46, 0.07, 0.46);
                        seat.AddBox(new Point3D(x, 0.49, z + 0.21), 0.46, 0.5, 0.06);
                        if (rng.NextDouble() < 0.3)
                            AddSeatedPerson(new Point3D(x, 0.49, z - 0.02), shirts[rng.Next(shirts.Length)]);
                    }
                }
            }
        }

        private void BuildRigging()
        {
            var truss = B(Color.FromRgb(0x40, 0x42, 0x48));
            truss.AddBox(new Point3D(0, 6.0, -1.0), 16, 0.12, 0.12);
            truss.AddBox(new Point3D(0, 6.0, -4.0), 16, 0.12, 0.12);
            var can = B(Color.FromRgb(0x14, 0x14, 0x16));
            for (int i = -3; i <= 3; i++)
            {
                can.AddTube(new Point3D(i * 2.2, 5.95, -1.0), new Point3D(i * 2.2, 5.65, -1.25), 0.12, 0.14, 12);
                can.AddTube(new Point3D(i * 2.2, 5.95, -4.0), new Point3D(i * 2.2, 5.65, -3.8), 0.12, 0.14, 12);
            }
        }

        private void AddPerson(Point3D feet, Color shirt)
        {
            var pants = B(Color.FromRgb(0x24, 0x28, 0x34));
            var skin = B(Color.FromRgb(0xE0, 0xAC, 0x8A));
            var top = B(shirt);

            pants.AddTube(new Point3D(feet.X - 0.09, feet.Y, feet.Z), new Point3D(feet.X - 0.09, feet.Y + 0.85, feet.Z), 0.08, 0.1, 10);
            pants.AddTube(new Point3D(feet.X + 0.09, feet.Y, feet.Z), new Point3D(feet.X + 0.09, feet.Y + 0.85, feet.Z), 0.08, 0.1, 10);
            top.AddTube(new Point3D(feet.X, feet.Y + 0.82, feet.Z), new Point3D(feet.X, feet.Y + 1.45, feet.Z), 0.19, 0.23, 14);
            top.AddTube(new Point3D(feet.X - 0.27, feet.Y + 1.4, feet.Z), new Point3D(feet.X - 0.3, feet.Y + 0.9, feet.Z + 0.05), 0.055, 0.045, 8);
            top.AddTube(new Point3D(feet.X + 0.27, feet.Y + 1.4, feet.Z), new Point3D(feet.X + 0.3, feet.Y + 0.9, feet.Z + 0.05), 0.055, 0.045, 8);
            skin.AddTube(new Point3D(feet.X, feet.Y + 1.45, feet.Z), new Point3D(feet.X, feet.Y + 1.52, feet.Z), 0.05, 0.05, 8);
            skin.AddSphere(new Point3D(feet.X, feet.Y + 1.62, feet.Z), 0.12);
        }

        private void AddSeatedPerson(Point3D seat, Color shirt)
        {
            B(shirt).AddTube(seat, new Point3D(seat.X, seat.Y + 0.6, seat.Z + 0.05), 0.18, 0.21, 12);
            B(Color.FromRgb(0xC8, 0x96, 0x78)).AddSphere(new Point3D(seat.X, seat.Y + 0.75, seat.Z + 0.05), 0.11, 12, 8);
        }

        #endregion

        #region Textures

        private static Brush CreateCheckerBrush()
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x2C, 0x30, 0x38)), null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x36, 0x3B, 0x44)), null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x36, 0x3B, 0x44)), null, new RectangleGeometry(new Rect(1, 1, 1, 1))));
            // floor of 20 x 18.5 m with 1 m tiles: a 2x2 pattern repeated 10 x 9.25 times
            var brush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 0.1, 2.0 / 18.5),
                ViewportUnits = BrushMappingMode.RelativeToBoundingBox
            };
            brush.Freeze();
            return brush;
        }

        private static Brush CreateLabelBrush(string text, Color background, Color foreground)
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(background), null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 72, Brushes.Black, 1.0);
            var geometry = formatted.BuildGeometry(new Point((100 - formatted.Width) / 2, (100 - formatted.Height) / 2));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(foreground), null, geometry));
            var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        private static Brush CreateTestPatternBrush(string label)
        {
            const double width = 160, height = 90;
            var group = new DrawingGroup();
            Color[] bars =
            {
                Color.FromRgb(0xC0, 0xC0, 0xC0), Color.FromRgb(0xC0, 0xC0, 0x00), Color.FromRgb(0x00, 0xC0, 0xC0),
                Color.FromRgb(0x00, 0xC0, 0x00), Color.FromRgb(0xC0, 0x00, 0xC0), Color.FromRgb(0xC0, 0x00, 0x00),
                Color.FromRgb(0x00, 0x00, 0xC0)
            };
            double barWidth = width / bars.Length;
            for (int i = 0; i < bars.Length; i++)
                group.Children.Add(new GeometryDrawing(new SolidColorBrush(bars[i]), null, new RectangleGeometry(new Rect(i * barWidth, 0, barWidth + 0.2, height * 0.68))));
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x18)), null, new RectangleGeometry(new Rect(0, height * 0.68, width, height * 0.32))));
            group.Children.Add(new GeometryDrawing(null, new Pen(Brushes.White, 1.2), new EllipseGeometry(new Point(width / 2, height * 0.4), 26, 26)));
            group.Children.Add(new GeometryDrawing(null, new Pen(Brushes.White, 0.8), new LineGeometry(new Point(width / 2 - 30, height * 0.4), new Point(width / 2 + 30, height * 0.4))));
            group.Children.Add(new GeometryDrawing(null, new Pen(Brushes.White, 0.8), new LineGeometry(new Point(width / 2, height * 0.4 - 30), new Point(width / 2, height * 0.4 + 30))));

            var formatted = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 14, Brushes.White, 1.0);
            if (formatted.Width > width * 0.9)
                formatted.SetFontSize(14 * width * 0.9 / formatted.Width);
            var text = formatted.BuildGeometry(new Point((width - formatted.Width) / 2, height * 0.84 - formatted.Height / 2));
            group.Children.Add(new GeometryDrawing(Brushes.White, null, text));

            var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        #endregion
    }
}
