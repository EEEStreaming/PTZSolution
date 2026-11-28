using PTZPadController.DataAccessLayer;
using PTZPadController.Simulation;
using System;
using System.Windows;
using System.Windows.Media;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// Runs the virtual studio in the WPF application: advances the physics at every rendered frame,
    /// measures what each camera is looking at (auto focus), and manages the "Studio virtuel" window.
    /// Only started in simulation mode.
    /// </summary>
    public static class SimulationHost
    {
        private const double MaxStep = 0.1;
        private const double FocusProbeInterval = 0.1;

        private static TimeSpan s_LastRenderingTime;
        private static double s_FocusProbeTimer;
        private static bool s_ErrorLogged;
        private static SimulatorWindow s_Window;

        /// <summary>Raised on the UI thread after the simulation advanced, to refresh the views.</summary>
        public static event EventHandler FrameAdvanced;

        public static VirtualStudio Studio { get; private set; }

        public static bool IsRunning => Studio != null;

        /// <summary>Set when the main window closes: the simulator window then really closes instead of hiding.</summary>
        internal static bool IsShuttingDown { get; private set; }

        public static void Start(VirtualStudio studio)
        {
            if (Studio != null)
                return;
            Studio = studio;
            CompositionTarget.Rendering += OnRendering;
        }

        public static void Stop()
        {
            if (Studio == null)
                return;
            CompositionTarget.Rendering -= OnRendering;
            Studio.Dispose();
            Studio = null;
        }

        public static void ShowWindow()
        {
            if (Studio == null)
                return;

            if (s_Window == null)
            {
                s_Window = new SimulatorWindow(Studio);
                var main = Application.Current?.MainWindow;
                if (main != null && main != s_Window)
                    main.Closing += (s, e) => IsShuttingDown = true;
            }

            s_Window.Show();
            if (s_Window.WindowState == WindowState.Minimized)
                s_Window.WindowState = WindowState.Normal;
            s_Window.Activate();
        }

        private static void OnRendering(object sender, EventArgs e)
        {
            var renderingTime = e is RenderingEventArgs args ? args.RenderingTime : TimeSpan.Zero;
            if (s_LastRenderingTime == TimeSpan.Zero)
            {
                s_LastRenderingTime = renderingTime;
                return;
            }
            double dt = (renderingTime - s_LastRenderingTime).TotalSeconds;
            if (dt <= 0)
                return; // Rendering can be raised several times for the same frame
            s_LastRenderingTime = renderingTime;
            dt = Math.Min(dt, MaxStep);

            try
            {
                Studio.Advance(dt);

                s_FocusProbeTimer += dt;
                if (s_FocusProbeTimer >= FocusProbeInterval)
                {
                    s_FocusProbeTimer = 0;
                    ProbeSubjectDistances();
                }

                FrameAdvanced?.Invoke(null, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                if (!s_ErrorLogged)
                {
                    s_ErrorLogged = true;
                    PTZLogger.Log.Error(ex, "Virtual studio frame failed");
                }
            }
        }

        private static void ProbeSubjectDistances()
        {
            var scene = StudioScene.Shared;
            foreach (var camera in Studio.Cameras)
            {
                var state = camera.GetState();
                camera.ReportSubjectDistance(scene.CastRay(state.Position, state.LookDirection));
            }
        }
    }
}
