using GalaSoft.MvvmLight;
using PTZPadController.BusinessLayer;
using PTZPadController.Common;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace PTZPadController.ViewModel
{
    /// <summary>A control of the pad (axis, hat switch, button) and the command it sends.</summary>
    public class GamePadControlRow : ObservableObject
    {
        public GamePadControlRow(HIDGamePadCommands control, GamePadMappingChoice choice)
        {
            Control = control;
            _Choice = choice ?? GamePadMappingChoice.None;
        }

        public HIDGamePadCommands Control { get; }

        public string Name => Control.GetDescription();

        private GamePadMappingChoice _Choice;
        public GamePadMappingChoice Choice
        {
            get => _Choice;
            set => Set(ref _Choice, value ?? GamePadMappingChoice.None);
        }

        private double _Value;
        /// <summary>Last value of the control (0..1), shown while the pad is used.</summary>
        public double Value
        {
            get => _Value;
            set => Set(ref _Value, value);
        }

        private bool _IsLastUsed;
        /// <summary>The last control used on the pad: the row is highlighted.</summary>
        public bool IsLastUsed
        {
            get => _IsLastUsed;
            set => Set(ref _IsLastUsed, value);
        }

        /// <summary>First value received: the rest position of an axis.</summary>
        internal double? RestValue { get; set; }
    }

    /// <summary>
    /// Settings window: the command of each control of a pad (GamePads section) and the zoom speed in live
    /// tracking (CamSpeed section), saved and used at once. The control used on the pad is highlighted, so it is easy to find;
    /// the pads send no command while the window is open.
    /// </summary>
    public class GamePadSettingsViewModel : ViewModelBase, IDisposable
    {
        /// <summary>Move of an axis from its rest position that marks it as used.</summary>
        public const double AxisUsedThreshold = 0.25;

        private readonly IPTZManager m_Manager;
        private readonly IHIDParser m_HidParser;
        private readonly Action<Action> m_Dispatch;
        private bool m_Disposed;

        /// <param name="dispatch">Runs an action on the UI thread; by default the dispatcher of the application.</param>
        public GamePadSettingsViewModel(IPTZManager manager, IHIDParser hidParser, Action<Action> dispatch = null)
        {
            m_Manager = manager;
            m_HidParser = hidParser;
            m_Dispatch = dispatch ?? DispatchToUi;

            Devices = new ObservableCollection<string>(manager.GamePads.Select(p => p.HidDeviceName)
                .Concat(hidParser.KnownDevices).Where(n => !string.IsNullOrEmpty(n)).Distinct());

            // No command while the controls are tried: a held axis would keep the camera moving, so stop it first.
            hidParser.CommandsSuspended = true;
            manager.CameraPanTiltStop();
            manager.CameraZoomStop();
            hidParser.ControlChanged += OnControlChanged;

            SelectedDevice = hidParser.KnownDevices.FirstOrDefault(d => Devices.Contains(d)) ?? Devices.FirstOrDefault();

            var speeds = manager.Speeds ?? new SpeedSettings();
            _LiveZoomFactorPercent = speeds.LiveZoomFactorPercent;
            _LiveZoomMin = speeds.LiveZoomMin;
            _PanTiltZoomCompensation = speeds.PanTiltZoomCompensation;
            _InverseYAxis = speeds.InverseYAxis;
        }

        /// <summary>Highest live zoom factor offered, in percent of the sensitivity.</summary>
        public const short MaxLiveZoomFactorPercent = 500;

        private short _LiveZoomFactorPercent;
        /// <summary>Zoom speed of the program camera in live tracking, in percent of the sensitivity (200: twice as fast).</summary>
        public short LiveZoomFactorPercent
        {
            get => _LiveZoomFactorPercent;
            set => Set(ref _LiveZoomFactorPercent, Math.Clamp(value, (short)0, MaxLiveZoomFactorPercent));
        }

        private short _LiveZoomMin;
        /// <summary>Lowest zoom speed (0..10) of the program camera in live tracking.</summary>
        public short LiveZoomMin
        {
            get => _LiveZoomMin;
            set => Set(ref _LiveZoomMin, Math.Clamp(value, (short)0, SpeedSettings.MaxSpeed));
        }

        private bool _InverseYAxis;
        /// <summary>Vertical axis of the joystick inverted in the profile (CamSpeed InverseYAxis).</summary>
        public bool InverseYAxis
        {
            get => _InverseYAxis;
            set => Set(ref _InverseYAxis, value);
        }

        private bool _PanTiltZoomCompensation;
        /// <summary>Adaptive zoom: the pan/tilt slows down when the camera is zoomed in (CamSpeed PanTiltZoomCompensation).</summary>
        public bool PanTiltZoomCompensation
        {
            get => _PanTiltZoomCompensation;
            set => Set(ref _PanTiltZoomCompensation, value);
        }

        private static void DispatchToUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
                action();
            else
                dispatcher.BeginInvoke(action);
        }

        public ObservableCollection<string> Devices { get; }

        public IReadOnlyList<GamePadMappingChoice> Choices => GamePadMappingChoice.All;

        public ObservableCollection<GamePadControlRow> Rows { get; } = new ObservableCollection<GamePadControlRow>();

        private string _SelectedDevice;
        public string SelectedDevice
        {
            get => _SelectedDevice;
            set
            {
                if (_SelectedDevice == value)
                    return;
                _SelectedDevice = value;
                RaisePropertyChanged(nameof(SelectedDevice));
                LoadRows();
            }
        }

        private GamePadControlRow _LastUsed;
        /// <summary>Row of the last control used on the selected pad.</summary>
        public GamePadControlRow LastUsed
        {
            get => _LastUsed;
            private set
            {
                if (_LastUsed == value)
                    return;
                if (_LastUsed != null)
                    _LastUsed.IsLastUsed = false;
                _LastUsed = value;
                if (_LastUsed != null)
                    _LastUsed.IsLastUsed = true;
                RaisePropertyChanged(nameof(LastUsed));
            }
        }

        private string _Error;
        /// <summary>Why the mapping cannot be saved, null when it can.</summary>
        public string Error
        {
            get => _Error;
            private set => Set(ref _Error, value);
        }

        private void LoadRows()
        {
            LastUsed = null;
            Rows.Clear();
            var pad = m_Manager.GamePads.FirstOrDefault(p => p.HidDeviceName == SelectedDevice);
            var mapping = GamePadMapping.FromModel(pad?.MappedCommands);
            foreach (HIDGamePadCommands control in Enum.GetValues(typeof(HIDGamePadCommands)))
                Rows.Add(new GamePadControlRow(control, mapping.TryGetValue(control, out var choice) ? choice : null));
            Error = null;
        }

        private void OnControlChanged(object sender, GamePadControlEventArgs e)
        {
            m_Dispatch(() => ApplyControlChange(e));
        }

        /// <summary>A control of a pad changed (on the UI thread).</summary>
        public void ApplyControlChange(GamePadControlEventArgs e)
        {
            if (m_Disposed || string.IsNullOrEmpty(e.DeviceName))
                return;
            if (!Devices.Contains(e.DeviceName))
            {
                // A pad not configured yet: offered as soon as one of its controls is used.
                Devices.Add(e.DeviceName);
                if (SelectedDevice == null)
                    SelectedDevice = e.DeviceName;
            }
            if (e.DeviceName != SelectedDevice || e.Control == null)
                return;

            var row = Rows.FirstOrDefault(r => r.Control == e.Control.Value);
            if (row == null)
                return;
            row.Value = double.IsNaN(e.Value) ? 0 : e.Value;
            if (IsUsed(row, e.Value))
                LastUsed = row;
        }

        private static bool IsUsed(GamePadControlRow row, double value)
        {
            if (row.Name.StartsWith("Button"))
                return value == 1.0;
            if (row.Control == HIDGamePadCommands.GenericDesktopHatSwitch)
                return !double.IsNaN(value);
            if (double.IsNaN(value))
                return false;
            // Axis: its first value is its rest position (the axes report themselves when the pad connects).
            if (row.RestValue == null)
            {
                row.RestValue = value;
                return false;
            }
            return Math.Abs(value - row.RestValue.Value) > AxisUsedThreshold;
        }

        /// <summary>
        /// Saves the live zoom speed and the mapping of the selected pad, and uses them at once.
        /// False with <see cref="Error"/> when the mapping cannot be used: nothing is saved then.
        /// Without a pad, only the speeds are saved.
        /// </summary>
        public bool Save()
        {
            if (string.IsNullOrEmpty(SelectedDevice))
            {
                Error = null;
                m_Manager.SaveLiveZoomSpeed(LiveZoomFactorPercent, LiveZoomMin, PanTiltZoomCompensation, InverseYAxis);
                return true;
            }
            var commands = GamePadMapping.ToModel(Rows.Select(r => new KeyValuePair<HIDGamePadCommands, GamePadMappingChoice>(r.Control, r.Choice)), out string error);
            if (commands == null)
            {
                Error = error;
                return false;
            }
            Error = null;
            m_Manager.SaveLiveZoomSpeed(LiveZoomFactorPercent, LiveZoomMin, PanTiltZoomCompensation, InverseYAxis);
            m_HidParser.SetGamePads(m_Manager.SaveGamePadMapping(SelectedDevice, commands));
            return true;
        }

        /// <summary>Window closed: the pads send their commands again.</summary>
        public void Dispose()
        {
            if (m_Disposed)
                return;
            m_Disposed = true;
            m_HidParser.ControlChanged -= OnControlChanged;
            m_HidParser.CommandsSuspended = false;
        }
    }
}
