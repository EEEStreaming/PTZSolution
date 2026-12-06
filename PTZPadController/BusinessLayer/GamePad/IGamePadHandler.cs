
using System.Collections.Generic;

namespace PTZPadController.BusinessLayer
{
    public interface IGamePadHandler
    {
        void Initialize(IHIDParser hidParser, IPTZManager manager, Dictionary<string, short> speedConfig);
        /// <summary>Speeds (CamSpeed section) and pad mapping of the user profile in use.</summary>
        void ApplyProfile(Dictionary<string, short> camSpeed, List<DataAccessLayer.HIDGamePadModel> gamePads);

        void ConnectTo();
        void Disconnect();

        void CameraPanTiltAxes(double x, double y);
      
        void CameraZoomAxe(double x);

        void CameraPreset1(ButtonCommand button);
        void CameraPreset2(ButtonCommand button);
        void CameraPreset3(ButtonCommand button);
        void CameraPreset4(ButtonCommand button);
        void CameraPreset5(ButtonCommand button);
        void CameraPreset6(ButtonCommand button);
        void CameraPreset7(ButtonCommand button);
        void CameraPreset8(ButtonCommand button);
        void CameraFocusAutoMode(ButtonCommand button);
        void CameraFocusOnePushMode(ButtonCommand button);
        void CameraFocusOnePushTriger(ButtonCommand button);
        void CameraFocusAutoOnePushSwitchMode(ButtonCommand button);
        void Camera1SetPreview(ButtonCommand button);
        void Camera2SetPreview(ButtonCommand button);
        void Camera3SetPreview(ButtonCommand button);
        void Camera4SetPreview(ButtonCommand button);
        void CameraNextPreview(ButtonCommand button);
        void CameraNextSensitivity(ButtonCommand button);
        void CameraSetSensitivity(double x);
        void InverseYAxis(ButtonCommand button);
        /// <summary>Inverts the vertical axis of the joystick, or puts it back (button of the interface).</summary>
        void ToggleInverseY();
        /// <summary>Sets the vertical axis of the joystick inverted or not.</summary>
        void SetInverseY(bool inverse);
        public void CameraProgramSetPreview(ButtonCommand button);

        void SwitcherCut(ButtonCommand button);
        void SwitcherMix(ButtonCommand button);
        bool InverseY { get; }
    }

    public enum ButtonCommand
    {
        Up,
        Down,
        NA
    }
}