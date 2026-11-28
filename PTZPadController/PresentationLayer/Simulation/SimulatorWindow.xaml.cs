using GalaSoft.MvvmLight.Ioc;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Simulation;
using PTZPadController.ViewModel.Simulation;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reactive.Linq;
using System.Windows;

namespace PTZPadController.PresentationLayer.Simulation
{
    /// <summary>
    /// "Studio virtuel" window, shown only in simulation mode: what the virtual cameras film, the program and
    /// preview outputs of the fake ATEM, its panel, a plan of the studio and the camera settings.
    /// Closing it only hides it, it can be shown again from the main window banner.
    /// </summary>
    public partial class SimulatorWindow : Window
    {
        private readonly SimulatorViewModel m_ViewModel;
        private readonly Stopwatch m_Clock = Stopwatch.StartNew();
        private IDisposable m_MoveSubscription;
        private IDisposable m_ResizeSubscription;

        public SimulatorWindow(VirtualStudio studio)
        {
            InitializeComponent();
            m_ViewModel = new SimulatorViewModel(studio);
            DataContext = m_ViewModel;
            PlanView.Studio = studio;

            Loaded += OnLoaded;
            SimulationHost.FrameAdvanced += OnFrameAdvanced;
        }

        private void OnFrameAdvanced(object sender, EventArgs e)
        {
            double dt = m_Clock.Elapsed.TotalSeconds;
            m_Clock.Restart();
            m_ViewModel.OnFrame(dt);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var manager = SimpleIoc.Default.GetInstance<IPTZManager>();
            var position = manager.LoadWindowPosition(this);
            if (position != null)
            {
                Top = position.Top;
                Left = position.Left;
                Width = position.Width;
                Height = position.Height;
            }

            // Same behaviour as the main window: the position is saved 2 s after a move or a resize.
            m_MoveSubscription = Observable.FromEventPattern<EventHandler, EventArgs>(h => LocationChanged += h, h => LocationChanged -= h)
                .Throttle(TimeSpan.FromSeconds(2)).ObserveOnDispatcher().Subscribe(_ => SavePosition());
            m_ResizeSubscription = Observable.FromEventPattern<SizeChangedEventHandler, EventArgs>(h => SizeChanged += h, h => SizeChanged -= h)
                .Throttle(TimeSpan.FromSeconds(2)).ObserveOnDispatcher().Subscribe(_ => SavePosition());
        }

        private void SavePosition()
        {
            if (WindowState != WindowState.Normal)
                return;
            SimpleIoc.Default.GetInstance<IPTZManager>().SaveWindowPosition(this, new WindowPositionModel
            {
                Top = Top,
                Left = Left,
                Width = Width,
                Height = Height
            });
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!SimulationHost.IsShuttingDown)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            SimulationHost.FrameAdvanced -= OnFrameAdvanced;
            m_MoveSubscription?.Dispose();
            m_ResizeSubscription?.Dispose();
            base.OnClosed(e);
        }
    }
}
