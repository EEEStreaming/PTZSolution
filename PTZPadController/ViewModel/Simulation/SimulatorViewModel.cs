using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.Command;
using PTZPadController.Simulation;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace PTZPadController.ViewModel.Simulation
{
    public enum TallyLamp
    {
        Off,
        Green,
        Red
    }

    /// <summary>State of the "Studio virtuel" window: multiview, virtual ATEM panel and virtual cameras.</summary>
    public sealed class SimulatorViewModel : ViewModelBase
    {
        private const double InfoRefreshInterval = 0.1;

        private readonly VirtualStudio m_Studio;
        private readonly SimulatedSwitcherParser m_Switcher;
        private double m_InfoTimer;
        private VirtualPtzCamera _PreviewCamera;
        private VirtualPtzCamera _ProgramCamera;
        private VirtualPtzCamera _TransitionCamera;
        private string _PreviewLabel;
        private string _ProgramLabel;
        private string _TransitionLabel;
        private bool _InTransition;
        private double _TransitionPosition;
        private bool _SwitcherConnected;

        public SimulatorViewModel(VirtualStudio studio)
        {
            m_Studio = studio;
            m_Switcher = studio.Switcher;

            Inputs = new ObservableCollection<SimulatorInputViewModel>(
                m_Switcher.Inputs.Select((name, index) => new SimulatorInputViewModel(m_Switcher, index, name)));
            Cameras = new ObservableCollection<SimulatorCameraViewModel>(
                studio.Rigs.Select((rig, index) => new SimulatorCameraViewModel(rig, index + 1)));

            CutCommand = new RelayCommand(() => m_Switcher.PressCut());
            AutoCommand = new RelayCommand(() => m_Switcher.PressAuto());

            m_Switcher.StateChanged += (s, e) => RefreshSwitcher();
            RefreshSwitcher();
            RefreshCameras();
        }

        public ObservableCollection<SimulatorInputViewModel> Inputs { get; }
        public ObservableCollection<SimulatorCameraViewModel> Cameras { get; }
        public ICommand CutCommand { get; }
        public ICommand AutoCommand { get; }

        public VirtualPtzCamera PreviewCamera { get => _PreviewCamera; private set => Set(ref _PreviewCamera, value); }
        public VirtualPtzCamera ProgramCamera { get => _ProgramCamera; private set => Set(ref _ProgramCamera, value); }
        public VirtualPtzCamera TransitionCamera { get => _TransitionCamera; private set => Set(ref _TransitionCamera, value); }
        public string PreviewLabel { get => _PreviewLabel; private set => Set(ref _PreviewLabel, value); }
        public string ProgramLabel { get => _ProgramLabel; private set => Set(ref _ProgramLabel, value); }
        public string TransitionLabel { get => _TransitionLabel; private set => Set(ref _TransitionLabel, value); }
        public bool InTransition { get => _InTransition; private set => Set(ref _InTransition, value); }
        public double TransitionPosition { get => _TransitionPosition; private set => Set(ref _TransitionPosition, value); }
        public bool SwitcherConnected { get => _SwitcherConnected; private set => Set(ref _SwitcherConnected, value); }

        /// <summary>Called at every frame by the window.</summary>
        public void OnFrame(double dt)
        {
            m_InfoTimer += dt;
            if (m_InfoTimer >= InfoRefreshInterval)
            {
                m_InfoTimer = 0;
                RefreshCameras();
            }
        }

        private void RefreshSwitcher()
        {
            SwitcherConnected = m_Switcher.Connected;
            int program = m_Switcher.ProgramIndex;
            int preview = m_Switcher.PreviewIndex;
            int target = m_Switcher.TransitionTargetIndex;

            ProgramCamera = CameraOfInput(program);
            ProgramLabel = m_Switcher.Inputs[program];
            PreviewCamera = CameraOfInput(preview);
            PreviewLabel = m_Switcher.Inputs[preview];

            InTransition = target >= 0;
            TransitionPosition = m_Switcher.TransitionPosition;
            if (target >= 0)
            {
                TransitionCamera = CameraOfInput(target);
                TransitionLabel = m_Switcher.Inputs[target];
            }

            foreach (var input in Inputs)
            {
                input.IsProgram = input.Index == program;
                input.IsPreview = input.Index == preview;
            }
        }

        private VirtualPtzCamera CameraOfInput(int index)
        {
            return index >= 0 && index < m_Studio.Rigs.Count ? m_Studio.Rigs[index].Camera : null;
        }

        private void RefreshCameras()
        {
            foreach (var camera in Cameras)
                camera.Refresh();
        }
    }

    /// <summary>One input of the virtual ATEM, with its program and preview buttons.</summary>
    public sealed class SimulatorInputViewModel : ViewModelBase
    {
        private bool _IsProgram;
        private bool _IsPreview;

        public SimulatorInputViewModel(SimulatedSwitcherParser switcher, int index, string name)
        {
            Index = index;
            Name = name;
            Number = (index + 1).ToString(CultureInfo.InvariantCulture);
            ProgramCommand = new RelayCommand(() => switcher.PressProgram(index));
            PreviewCommand = new RelayCommand(() => switcher.PressPreview(index));
        }

        public int Index { get; }
        public string Number { get; }
        public string Name { get; }
        public ICommand ProgramCommand { get; }
        public ICommand PreviewCommand { get; }
        public bool IsProgram { get => _IsProgram; set => Set(ref _IsProgram, value); }
        public bool IsPreview { get => _IsPreview; set => Set(ref _IsPreview, value); }
    }

    /// <summary>A virtual camera as shown in the simulator: image, tally lamp, position and "web interface" settings.</summary>
    public sealed class SimulatorCameraViewModel : ViewModelBase
    {
        private const double FocusStep = 0.01;

        private readonly VirtualCameraRig m_Rig;
        private TallyLamp _Tally;
        private string _Position;
        private string _Focus;
        private VirtualFocusMode _FocusMode;
        private bool _ClientConnected;
        private bool _IsMoving;

        public SimulatorCameraViewModel(VirtualCameraRig rig, int number)
        {
            m_Rig = rig;
            Number = number;
            FocusAutoCommand = new RelayCommand(() => Camera.SetFocusMode(VirtualFocusMode.Auto));
            FocusManualCommand = new RelayCommand(() => Camera.SetFocusMode(VirtualFocusMode.Manual));
            FocusOnePushCommand = new RelayCommand(() => Camera.SetFocusMode(VirtualFocusMode.OnePush));
            FocusTriggerCommand = new RelayCommand(() => Camera.TriggerOnePushFocus());
            FocusNearCommand = new RelayCommand(() => Camera.NudgeFocus(FocusStep));
            FocusFarCommand = new RelayCommand(() => Camera.NudgeFocus(-FocusStep));
        }

        public VirtualPtzCamera Camera => m_Rig.Camera;
        public int Number { get; }
        public string Name => m_Rig.Camera.Name;
        public string Endpoint => m_Rig.Server.Host + ":" + m_Rig.Server.Port.ToString(CultureInfo.InvariantCulture);

        public ICommand FocusAutoCommand { get; }
        public ICommand FocusManualCommand { get; }
        public ICommand FocusOnePushCommand { get; }
        public ICommand FocusTriggerCommand { get; }
        public ICommand FocusNearCommand { get; }
        public ICommand FocusFarCommand { get; }

        /// <summary>Network cable of the camera. Unplugging it lets the application handle a lost camera.</summary>
        public bool CablePlugged
        {
            get => m_Rig.Server.IsPlugged;
            set
            {
                if (value == m_Rig.Server.IsPlugged)
                    return;
                if (value)
                    m_Rig.Server.Plug();
                else
                    m_Rig.Server.Unplug();
                RaisePropertyChanged(nameof(CablePlugged));
            }
        }

        public TallyLamp Tally { get => _Tally; private set => Set(ref _Tally, value); }
        public string Position { get => _Position; private set => Set(ref _Position, value); }
        public string Focus { get => _Focus; private set => Set(ref _Focus, value); }
        public VirtualFocusMode FocusMode { get => _FocusMode; private set => Set(ref _FocusMode, value); }
        public bool ClientConnected { get => _ClientConnected; private set => Set(ref _ClientConnected, value); }
        public bool IsMoving { get => _IsMoving; private set => Set(ref _IsMoving, value); }

        public void Refresh()
        {
            var s = Camera.GetState();
            Tally = s.TallyRed ? TallyLamp.Red : s.TallyGreen ? TallyLamp.Green : TallyLamp.Off;
            Position = string.Format(CultureInfo.InvariantCulture, "P {0,6:0.0}°  T {1,5:0.0}°  Z {2,4:0.0}x", s.Pan, s.Tilt, s.Magnification);
            string mode = s.FocusMode switch { VirtualFocusMode.Auto => "AF", VirtualFocusMode.Manual => "MF", _ => "1-push" };
            Focus = string.Format(CultureInfo.InvariantCulture, "{0}  focus {1:0.0} m  sujet {2:0.0} m", mode, s.FocusDistance, s.SubjectDistance);
            FocusMode = s.FocusMode;
            IsMoving = s.IsMoving;
            ClientConnected = m_Rig.Server.ConnectedClients > 0;
        }
    }
}
