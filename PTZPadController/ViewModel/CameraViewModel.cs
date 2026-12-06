using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.Command;
using GalaSoft.MvvmLight.Messaging;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using System;
using System.Dynamic;
using System.Threading.Tasks;
using System.Windows.Input;

namespace PTZPadController.ViewModel
{
    public class CameraViewModel : ViewModelBase
    {
        #region Variables
        private string _Name = "";
        private int _InputIndex = 0;
        private bool _Connected = false;
        private IPTZManager _Manager;
        private CameraStatusEnum _SourceStatus;
        #endregion

        #region Commands
        public ICommand AtemPreview { get; private set; }
        #endregion
        
        #region Properties
        public string Name
        {
            get { return _Name; }
            set
            {
                if (_Name == value) return;
                _Name = value;
                RaisePropertyChanged("Name");
            }
        }

        public int InputIndex
        {
            get { return _InputIndex; }
            set
            {
                if (_InputIndex == value) return;
                _InputIndex = value;
                RaisePropertyChanged("InputIndex");
            }
        }

        public bool Connected
        {
            get { return _Connected; }
            set
            {
                if (_Connected == value) return;
                _Connected = value;
                RaisePropertyChanged("Connected");
            }
        }

        public CameraStatusEnum SourceStatus {
            get { return _SourceStatus; }
            set
            {
                if (_SourceStatus == value) return;
                _SourceStatus = value;
                RaisePropertyChanged("SourceStatus");
            }
        }

        /// <summary>Focus mode of the camera, null when unknown (no answer from the camera yet).</summary>
        public ECameraFocusMode? FocusMode
        {
            get { return _FocusMode; }
            set
            {
                if (_FocusMode == value) return;
                _FocusMode = value;
                RaisePropertyChanged("FocusMode");
            }
        }
        private ECameraFocusMode? _FocusMode;

        /// <summary>
        /// Manual focus slider, 0 = Far .. 100 = Near. Set by the operator: moves the focus (preview camera in manual
        /// focus only). Follows the focus position answered by the camera.
        /// </summary>
        public double FocusPercent
        {
            get { return _FocusPercent; }
            set
            {
                double percent = Math.Clamp(value, 0.0, 100.0);
                if (_FocusPercent == percent) return;
                _FocusPercent = percent;
                RaisePropertyChanged("FocusPercent");
                _Manager.CameraFocusPosition(_Name, percent);
            }
        }
        private double _FocusPercent = 50.0;

        /// <summary>Focus position as sent to the camera (hex), "-" until known. Helps to set the focus range of a lens.</summary>
        public string FocusPositionText
        {
            get { return _FocusPosition.HasValue ? _FocusPosition.Value.ToString("X4") + "h" : "-"; }
        }
        private int? _FocusPosition;

        /// <summary>
        /// A focus position from the camera (or sent): moves the slider without sending it back. A position matching
        /// the slider within half a step is the echo of a drag: the slider is left where the operator holds it.
        /// </summary>
        private void UpdateFocusPosition(int? position)
        {
            _FocusPosition = position;
            RaisePropertyChanged("FocusPositionText");
            if (!position.HasValue)
                return;
            double percent = _Manager.GetCameraFocusRange(_Name).ToPercent(position.Value);
            if (Math.Abs(percent - _FocusPercent) < 0.5)
                return;
            _FocusPercent = percent;
            RaisePropertyChanged("FocusPercent");
        }

        #endregion

        #region Construction/Destruction/Initialization
        public CameraViewModel(IPTZManager manager, ICameraParserModel cam, int index)
        {
            _Manager = manager;
            _Name = cam.CameraName;
            _InputIndex = index;
            _SourceStatus = CameraStatusEnum.Off;
            Connected = cam.Connected;
            _FocusMode = cam.FocusMode;
            UpdateFocusPosition(cam.FocusPosition);
            // Raised on the socket thread: WPF marshals the change of a bound property to the UI thread.
            cam.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ICameraParserModel.FocusMode))
                    FocusMode = cam.FocusMode;
                else if (e.PropertyName == nameof(ICameraParserModel.FocusPosition))
                    UpdateFocusPosition(cam.FocusPosition);
            };
            AtemPreview = new RelayCommand(AtemSetPreviewExecute);
            MessengerInstance.Register<NotificationMessage<ISocketParser>>(this, SocketNotification);
            MessengerInstance.Register<NotificationMessage<CameraStatusMessageArgs>>(this, CameraNotification);
        }

        private void AtemSetPreviewExecute()
        {
            _Manager.SetSwitcherPreview(_Name);
        }

        private void CameraNotification(NotificationMessage<CameraStatusMessageArgs> obj)
        {
            if (obj.Notification == NotificationSource.CameraStatusChanged)
            {
                if (obj.Content.CameraName == _Name)
                {
                    SourceStatus = obj.Content.Status;
                }
            }
        }

        private void SocketNotification(NotificationMessage<ISocketParser> msg)
        {
            if (msg.Content.SocketName == _Name)
            {
                //It's my socket
                Connected = msg.Content.Connected;
            }
        }

        #endregion

        #region Methods

        #endregion

    }
}