using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using PTZPadController.PresentationLayer;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;

namespace PTZPadController.BusinessLayer
{
    public interface IPTZManager
    {
        public const short SPEED_MEDIUM = 6;

        public ICameraHandler CameraPreview { get; }

        public ICameraHandler CameraProgram { get; }

        public short CameraSensitivity { get; set; }

        /// <summary>The program camera is also in preview: the pad and the mouse drive the camera on air.</summary>
        public bool IsLiveTracking { get; }

        /// <summary>Puts the program camera in preview (true) or another camera (false). On the UI thread.</summary>
        void SetLiveTracking(bool enabled);

        void ToggleLiveTracking();

        public System.Collections.Generic.List<ICameraHandler> Cameras { get; }

        void StartUp();

        void CameraPanTiltUp(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltUpLeft(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltUpRight(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltDown(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltDownLeft(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltDownRight(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltLeft(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltRight(short moveSpeed = SPEED_MEDIUM);
        void CameraPanTiltStop();
        void CameraZoomStop();
        void CameraZoomWide(short zoomSpeed = SPEED_MEDIUM);
        void CameraZoomTele(short zoomSpeed = SPEED_MEDIUM);
        void CameraButtonPresetDown(int preset);
        void CameraButtonPresetUp(int preset);

        // Focus
        public void CameraFocusModeAuto();
        void SaveWindowPosition(Window window, WindowPositionModel winPos);

        WindowPositionModel LoadWindowPosition(Window window);
        public void CameraFocusModeManual();
        public void CameraFocusModeOnePush();
        public void CameraFocusOnePushTrigger();
        /// <summary>
        /// Manual focus slider: moves the focus of the preview camera named <paramref name="cameraName"/> to
        /// <paramref name="percent"/> (0 = Far, 100 = Near), only when it is in manual focus.
        /// </summary>
        void CameraFocusPosition(string cameraName, double percent);
        /// <summary>Focus positions of a camera for Far and Near (configuration, else the defaults).</summary>
        FocusRange GetCameraFocusRange(string name);


        void AddCameraHandler(ICameraHandler camHandler);

        void SetSwitcherHandler(ISwitcherHandler atemHandler);

        /// <param name="configurationFile">File where the configuration changes (preset icons, window positions) are saved.</param>
        void InitSeetings(ConfigurationModel cfg, string configurationFile = "Configuration.json");
        void SendSwitcherTransition(TransitionEnum transition);
        void SetSwitcherPreview(string cameraName);
        void NextSwitcherPreview();

        void UpdatePresetConfiguration(PresetEventArgs obj);
        List<PresetIconSettingModel> GetPresetSettingFromPreview();
        void AddGamePad(IGamePadHandler pad);
        void CameraFocusAutoOnePushSwitchMode();
        ECameraFocusMode GetCameraFocusMode(string name);

        /// <summary>Pads of the configuration (GamePads section).</summary>
        IReadOnlyList<HIDGamePadModel> GamePads { get; }

        /// <summary>Replaces the commands of a pad and saves the configuration. Returns the new list of the pads.</summary>
        List<HIDGamePadModel> SaveGamePadMapping(string deviceName, List<MappCommnadModel> commands);

        /// <summary>Speed settings in use (CamSpeed section).</summary>
        SpeedSettings Speeds { get; }

        /// <summary>Sets and saves the zoom speed of the program camera in live tracking (factor in percent of the sensitivity, lowest speed).</summary>
        /// <param name="inverseYAxis">Vertical axis of the joystick inverted in this profile; null leaves it as it is.</param>
        void SaveLiveZoomSpeed(short factorPercent, short min, bool? panTiltZoomCompensation = null, bool? inverseYAxis = null);

        /// <summary>True when the vertical axis of the joystick is inverted now.</summary>
        bool InverseYAxis { get; }

        /// <summary>Inverts the vertical axis of the joystick, or puts it back, until the next start or profile change.</summary>
        void ToggleInverseYAxis();

        /// <summary>Name of the profile in use ("Default" for the configuration file).</summary>
        string ActiveProfile { get; }

        /// <summary>"Default" first, then the profiles of the Profiles folder.</summary>
        IReadOnlyList<string> Profiles { get; }

        /// <summary>Why a name cannot be the name of a new profile, null when it can.</summary>
        string CheckNewProfileName(string name);

        /// <summary>Creates a profile with the settings in use (speeds and pad mapping) and switches to it.</summary>
        void CreateProfile(string name);

        /// <summary>Uses the speeds and the pad mapping of a profile at once.</summary>
        void SwitchProfile(string name);

    }
}