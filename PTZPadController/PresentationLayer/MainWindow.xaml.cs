using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using GalaSoft.MvvmLight.Ioc;
using Microsoft.Xaml.Behaviors;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.PresentationLayer;
using PTZPadController.PresentationLayer.Simulation;
using PTZPadController.Simulation;

namespace PTZPadController
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        //private List<PresentationLayer.PresetIcon> _IconList;
        PresetsToolBox _winPresetsToolBox;
        private IDisposable winMoveSub;
        private IDisposable winResizeSub;

        public MainWindow()
        {
            InitializeComponent();
            App.Win = this;
            Title += " v" + AppVersion.Number;

            if (StartupOptions.Current.IsSimulation)
            {
                Title += " - SIMULATION";
                SimulationBanner.Visibility = Visibility.Visible;
            }
        }

        #region Mouse control (center button of the pad)
        private Point m_MouseControlOrigin;

        private IMouseHandler MouseControl => (DataContext as ViewModel.PTZMainViewModel)?.MouseControl;

        private void MouseControl_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var mouse = MouseControl;
            if (mouse == null)
                return;

            // The capture keeps the moves and the release coming even when the cursor leaves the button.
            m_MouseControlOrigin = e.GetPosition(MouseControlButton);
            mouse.Start();
            if (!MouseControlButton.CaptureMouse())
                mouse.Stop();
            e.Handled = true;
        }

        private void MouseControl_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            var mouse = MouseControl;
            if (mouse == null || !mouse.IsActive)
                return;

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                // The release happened where we could not see it.
                MouseControlButton.ReleaseMouseCapture();
                mouse.Stop();
                return;
            }

            var offset = e.GetPosition(MouseControlButton) - m_MouseControlOrigin;
            bool lockAxis = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
            bool fine = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
            mouse.Move(offset.X, offset.Y, lockAxis, fine);
            e.Handled = true;
        }

        private void MouseControl_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            MouseControlButton.ReleaseMouseCapture();
            MouseControl?.Stop();
        }

        private void MouseControl_LostMouseCapture(object sender, MouseEventArgs e)
        {
            // Another window took the mouse (Alt+Tab, message box...): the camera must not keep moving.
            MouseControl?.Stop();
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (MouseControl?.IsActive == true)
            {
                MouseControlButton.ReleaseMouseCapture();
                MouseControl.Stop();
            }
        }
        #endregion

        private void GamePadSettings_Click(object sender, RoutedEventArgs e)
        {
            if (!SimpleIoc.Default.IsRegistered<IHIDParser>())
                return;
            var viewModel = new ViewModel.GamePadSettingsViewModel(SimpleIoc.Default.GetInstance<IPTZManager>(), SimpleIoc.Default.GetInstance<IHIDParser>());
            new GamePadSettingsWindow(viewModel) { Owner = this }.ShowDialog();
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            string commit = string.IsNullOrEmpty(AppVersion.Commit) ? "" : $"\nBuild : {AppVersion.Commit}";
            MessageBox.Show(this, $"PTZ Pad Controller\nVersion {AppVersion.Number}{commit}", "À propos",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ShowSimulator_Click(object sender, RoutedEventArgs e)
        {
            SimulationHost.ShowWindow();
        }

        private void SaveWindowsPosition()
        {
            var ptzManager = SimpleIoc.Default.GetInstance<IPTZManager>();
            WindowPositionModel winPos = new WindowPositionModel
            {
                Height = this.Height,
                Left = this.Left,
                Top = this.Top,
                Width = this.Width
            };
            ptzManager.SaveWindowPosition(this, winPos);
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            winMoveSub.Dispose();
            winMoveSub = null;
            winResizeSub.Dispose();
            winResizeSub = null;
            App.Current.Shutdown();
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            if (_winPresetsToolBox == null)
               _winPresetsToolBox = new PresetsToolBox();

            if (_winPresetsToolBox.IsVisible)
                _winPresetsToolBox.Hide();
            else
                _winPresetsToolBox.Show();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            //load windows Position
            var ptzManager = SimpleIoc.Default.GetInstance<IPTZManager>();
            var winPos = ptzManager.LoadWindowPosition(this);
            if (winPos != null)
            {
                Top = winPos.Top;
                Left = winPos.Left;
                Height = winPos.Height;
                Width = winPos.Width;
            }

            //We save the position when we have finished to move or to resize the window after 2 sec.
            var obsWinMove = Observable.FromEventPattern<EventHandler, EventArgs>(h => LocationChanged += h, h => LocationChanged -= h);
            winMoveSub = obsWinMove.Throttle(TimeSpan.FromSeconds(2)).ObserveOnDispatcher().Subscribe(e => SaveWindowsPosition());

            var obsWinResize = Observable.FromEventPattern<SizeChangedEventHandler, EventArgs>(h => SizeChanged += h, h => SizeChanged -= h);
            winResizeSub = obsWinResize.Throttle(TimeSpan.FromSeconds(2)).ObserveOnDispatcher().Subscribe(e => SaveWindowsPosition());

        }
    }
}
