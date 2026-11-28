using PTZPadController.Simulation;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// Image produced by a virtual camera: the studio scene seen through its lens (position, pan, tilt, zoom)
    /// with a blur depending on the focus. Shows a test pattern when no camera is attached (unused input).
    /// Intended to be laid out at 640x360 inside a Viewbox: the blur radius is expressed for that size.
    /// </summary>
    public sealed class VirtualCameraView : Grid
    {
        public static readonly DependencyProperty CameraProperty = DependencyProperty.Register(
            nameof(Camera), typeof(VirtualPtzCamera), typeof(VirtualCameraView),
            new PropertyMetadata(null, (d, e) => ((VirtualCameraView)d).RenderFrame()));

        public static readonly DependencyProperty NoSignalTextProperty = DependencyProperty.Register(
            nameof(NoSignalText), typeof(string), typeof(VirtualCameraView),
            new PropertyMetadata(string.Empty, (d, e) => ((VirtualCameraView)d).m_NoSignalPattern = null));

        private const double BlurPerDefocus = 9.0;
        private const double MaxBlur = 18.0;

        private readonly Viewport3D m_Viewport;
        private readonly PerspectiveCamera m_Lens;
        private readonly BlurEffect m_Blur;
        private readonly Border m_NoSignal;
        private Brush m_NoSignalPattern;
        private bool m_Subscribed;

        public VirtualCameraView()
        {
            ClipToBounds = true;
            Background = Brushes.Black;
            SnapsToDevicePixels = true;

            m_Lens = new PerspectiveCamera { NearPlaneDistance = 0.05, FarPlaneDistance = 200 };
            m_Viewport = new Viewport3D { Camera = m_Lens, ClipToBounds = true, IsHitTestVisible = false };
            m_Viewport.Children.Add(new ModelVisual3D { Content = StudioScene.Shared.Model });
            m_Blur = new BlurEffect { Radius = 0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            Children.Add(m_Viewport);

            m_NoSignal = new Border { Visibility = Visibility.Collapsed };
            Children.Add(m_NoSignal);

            Loaded += (s, e) => Subscribe(true);
            Unloaded += (s, e) => Subscribe(false);
        }

        public VirtualPtzCamera Camera
        {
            get => (VirtualPtzCamera)GetValue(CameraProperty);
            set => SetValue(CameraProperty, value);
        }

        public string NoSignalText
        {
            get => (string)GetValue(NoSignalTextProperty);
            set => SetValue(NoSignalTextProperty, value);
        }

        private void Subscribe(bool subscribe)
        {
            if (subscribe == m_Subscribed)
                return;
            m_Subscribed = subscribe;
            if (subscribe)
            {
                SimulationHost.FrameAdvanced += OnFrameAdvanced;
                RenderFrame();
            }
            else
            {
                SimulationHost.FrameAdvanced -= OnFrameAdvanced;
            }
        }

        private void OnFrameAdvanced(object sender, EventArgs e)
        {
            if (IsVisible)
                RenderFrame();
        }

        private void RenderFrame()
        {
            var camera = Camera;
            if (camera == null)
            {
                m_Viewport.Visibility = Visibility.Collapsed;
                m_NoSignal.Background = m_NoSignalPattern ??= StudioScene.CreateColorBarsBrush(NoSignalText ?? string.Empty);
                m_NoSignal.Visibility = Visibility.Visible;
                return;
            }

            m_NoSignal.Visibility = Visibility.Collapsed;
            m_Viewport.Visibility = Visibility.Visible;

            var state = camera.GetState();
            m_Lens.Position = new Point3D(state.Position.X, state.Position.Y, state.Position.Z);
            m_Lens.LookDirection = new Vector3D(state.LookDirection.X, state.LookDirection.Y, state.LookDirection.Z);
            m_Lens.UpDirection = new Vector3D(state.UpDirection.X, state.UpDirection.Y, state.UpDirection.Z);
            m_Lens.FieldOfView = state.FieldOfView;

            double radius = Math.Min(MaxBlur, state.Defocus * BlurPerDefocus);
            if (radius < 0.5)
            {
                if (m_Viewport.Effect != null)
                    m_Viewport.Effect = null;
            }
            else
            {
                if (Math.Abs(m_Blur.Radius - radius) > 0.1)
                    m_Blur.Radius = radius;
                if (m_Viewport.Effect == null)
                    m_Viewport.Effect = m_Blur;
            }
        }
    }
}
