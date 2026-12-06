using GalaSoft.MvvmLight.Ioc;
using GalaSoft.MvvmLight.Messaging;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using PTZPadController.PresentationLayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace PTZPadController.BusinessLayer
{
    public enum PresetStatusEnum
    {
        Idle,
        WaitingForSetPreset,
        SetPreset,
        CallPreset,
        PresetSaved
    }

    public class PTZManager : IPTZManager
    {
       
        private List<ICameraHandler> m_CameraList;
        private List<string> m_CameraNameList;
        private ISwitcherHandler m_AtemHandler;
        private bool m_UseTallyGreen;
        private bool m_Initialized;
        private ConfigurationModel m_Configuration;
        private string m_ConfigurationFile = "Configuration.json";
        private bool m_IsStarted;
        private IGamePadHandler m_PadHandler;

        // User profiles: speeds and pad mapping. "Default" is the configuration file.
        private ProfileStore m_Profiles;
        private string m_ProfileName = ProfileStore.DefaultName;
        // Replaced as a whole when saved or switched while the HID thread reads it.
        private volatile ProfileModel m_Profile = new ProfileModel();

        private Object _PresetState;
        private PresetStatusEnum _PresetStatus;
        private CancellationTokenSource _PresetCancellationToken;
        private Task _currentWaitingTask;
        private PanTiltCommand m_LastPanTilte;
        private ZoomCommand m_LastZoom;

        private short m_CameraSensitivity;
        // Replaced as a whole from the settings window while the HID thread reads it.
        private volatile SpeedSettings m_SpeedSettings = new SpeedSettings();

        // Serializes the pad commands (HID thread) and the ATEM source changes (UI thread):
        // CameraPreview/CameraProgram and the moving state of the cameras must not change in the middle of a command.
        private readonly object m_CameraLock = new object();


        public ICameraHandler CameraPreview { get; private set; }

        public ICameraHandler CameraProgram { get; private set; }

        public List<ICameraHandler> Cameras { get { return m_CameraList; } }

        /// <summary>
        /// Speed (0..10) of the program camera in live tracking, set by the pad or by the slider of the window.
        /// A change is notified with <see cref="NotificationSource.CameraSensitivityChanged"/>; the same value is ignored
        /// (the pad sends it again for each small move of its slider).
        /// </summary>
        public short CameraSensitivity
        {
            get => m_CameraSensitivity; set
            {
                short clamped = Math.Clamp(value, (short)0, SpeedSettings.MaxSpeed);
                bool changed;
                lock (m_CameraLock)
                {
                    changed = clamped != m_CameraSensitivity;
                    if (changed)
                        SetCameraSensitivity(clamped);
                }
                // Outside of the lock: the receivers run synchronously.
                if (changed)
                    Messenger.Default.Send(new NotificationMessage<short>(clamped, NotificationSource.CameraSensitivityChanged));
            }
        }

        private void SetCameraSensitivity(short value)
        {
            // While the program camera is controlled, a new sensitivity re-sends the running move at the new speed.
            {
                m_CameraSensitivity = value;

                if (CameraProgram != null && CameraPreview == CameraProgram)
                {
                    if (CameraProgram.PanTileWorking)
                    {
                        switch (m_LastPanTilte)
                        {
                            case PanTiltCommand.PanTitleStop:
                                break;
                            case PanTiltCommand.PanTiltUp:
                                CameraPanTiltUp();
                                break;
                            case PanTiltCommand.PanTiltDown:
                                CameraPanTiltDown();
                                break;
                            case PanTiltCommand.PanTiltLeft:
                                CameraPanTiltLeft();
                                break;
                            case PanTiltCommand.PanTiltRight:
                                CameraPanTiltRight();
                                break;
                            case PanTiltCommand.PanTiltUpLeft:
                                CameraPanTiltUpLeft();
                                break;
                            case PanTiltCommand.PanTiltUpRight:
                                CameraPanTiltUpRight();
                                break;
                            case PanTiltCommand.PanTiltDownLeft:
                                CameraPanTiltDownLeft();
                                break;
                            case PanTiltCommand.PanTiltDownRight:
                                CameraPanTiltDownRight();
                                break;
                            default:
                                break;
                        }
                    } 

                    if (CameraProgram.ZoomWorking)
                    {
                        switch (m_LastZoom)
                        {
                            case ZoomCommand.ZoomStop:
                                break;
                            case ZoomCommand.ZoomWide:
                                CameraZoomWide();
                                break;
                            case ZoomCommand.ZoomTele:
                                CameraZoomTele();
                                break;
                            default:
                                break;
                        }
                    }
                }
            }

        }

        #region Constructor
        /// <summary>
        /// Initializes a new instance of the PTZManager class.
        /// </summary>
        public PTZManager()
        {
            m_CameraList = new List<ICameraHandler>();
            m_UseTallyGreen = false;
            m_Initialized = false;
            m_IsStarted = false;
            _PresetState = new Object();
            m_CameraSensitivity = 0;
        }
        #endregion

        #region Methods for the Initialization

        public void InitSeetings(ConfigurationModel cfg, string configurationFile = "Configuration.json")
        {
            if (!m_IsStarted)
            {
                m_UseTallyGreen = cfg.UseTallyGreen;
                m_Initialized = true;
                m_Configuration = cfg;
                m_ConfigurationFile = configurationFile;
                m_Profiles = new ProfileStore(configurationFile);
                LoadProfile(m_Profiles.ReadActive());
                PTZLogger.Log.Info("Profile {0} in use", m_ProfileName);

                m_CameraNameList = new List<string>();

                foreach (var camera in m_Configuration.Cameras)
                {
                    m_CameraNameList.Add(camera.CameraName);
                }
            }
        }

        public void AddCameraHandler(ICameraHandler camHandler)
        {
            if (!m_IsStarted)
                m_CameraList.Add(camHandler);
        }

        public void SetSwitcherHandler(ISwitcherHandler atemHandler)
        {
            if (!m_IsStarted && m_AtemHandler == null)
            {
                m_AtemHandler = atemHandler;
                Messenger.Default.Register<NotificationMessage<AtemSourceMessageArgs>>(this, AtemSourceChange);
            }
        }

        public void AddGamePad(IGamePadHandler pad)
        {
            if (!m_IsStarted)
            {
                m_PadHandler = pad;
                // The pad starts with the speeds and the mapping of the active profile.
                if (m_Initialized)
                    pad?.ApplyProfile(m_Profile.CamSpeed, m_Profile.GamePads);
            }
        }

        public void ShutDown()
        {
            if (!m_IsStarted)
                return;

            if (m_AtemHandler != null)
            {
                Messenger.Default.Unregister<NotificationMessage<AtemSourceMessageArgs>>(this);

                m_AtemHandler.Disconnect();

                m_AtemHandler = null;
            }

            m_PadHandler.Disconnect();

            foreach (var cam in m_CameraList)
            {
                //cam.Disconnect();
            }
            m_CameraList.Clear();
            m_UseTallyGreen = false;
            m_Initialized = false;
            m_IsStarted = false;
        }
        #endregion



        public void SendSwitcherTransition(TransitionEnum transition)
        {
            if (m_IsStarted && m_AtemHandler != null)
                m_AtemHandler.StartTransition(transition);
        }

        public void SetSwitcherPreview(string cameraName)
        {
            if (m_IsStarted && m_AtemHandler != null)
                m_AtemHandler.SetPreviewSource(cameraName);
        }

        public void NextSwitcherPreview()
        {
            if (m_IsStarted && m_AtemHandler != null && m_CameraNameList.Count >= 3)
            {
                //this feature make sens only if we have a least 3 cameras.
                m_AtemHandler.NextSwitcherPreview(m_CameraNameList);
            }
        }


        private void AtemSourceChange(NotificationMessage<AtemSourceMessageArgs> msg)
        {
            if (m_Initialized && m_AtemHandler != null)
            {
                lock (m_CameraLock)
                {
                    if (msg.Notification == NotificationSource.ProgramSourceChanged)
                        AtemProgramSourceChange(msg.Sender, msg.Content);
                    else if (msg.Notification == NotificationSource.PreviewSourceChanged)
                        AtemPreviewSourceChange(msg.Sender, msg.Content);
                }
                NotifyLiveTracking();
            }
        }

        #region Live tracking
        private bool m_LastLiveTracking;

        /// <summary>Live tracking: the program camera is also in preview, so the pad and the mouse drive the camera on air.</summary>
        public bool IsLiveTracking
        {
            get
            {
                lock (m_CameraLock)
                    return CameraProgram != null && CameraPreview == CameraProgram;
            }
        }

        /// <summary>
        /// Enters live tracking by putting the program camera in preview, or leaves it by putting another camera in preview.
        /// Talks to the ATEM: call it on the UI thread.
        /// </summary>
        public void SetLiveTracking(bool enabled)
        {
            if (!m_IsStarted || m_AtemHandler == null)
                return;

            ICameraHandler program;
            bool live;
            lock (m_CameraLock)
            {
                program = CameraProgram;
                live = program != null && CameraPreview == program;
            }
            if (program == null || live == enabled)
                return;

            if (enabled)
                m_AtemHandler.SetPreviewSource(program.CameraName);
            else if (m_CameraNameList.Count >= 3)
                m_AtemHandler.NextSwitcherPreview(m_CameraNameList);
            else
            {
                var other = m_CameraList.FirstOrDefault(c => c != program);
                if (other != null)
                    m_AtemHandler.SetPreviewSource(other.CameraName);
            }
        }

        public void ToggleLiveTracking() => SetLiveTracking(!IsLiveTracking);

        /// <summary>Sends <see cref="NotificationSource.LiveTrackingChanged"/> when live tracking starts or stops.</summary>
        private void NotifyLiveTracking()
        {
            bool live = IsLiveTracking;
            if (live == m_LastLiveTracking)
                return;
            m_LastLiveTracking = live;
            Messenger.Default.Send(new NotificationMessage<bool>(live, NotificationSource.LiveTrackingChanged));
        }
        #endregion

        #region Configuration settings
        public void UpdatePresetConfiguration(PresetEventArgs obj)
        {
            //CameraPreview = m_CameraList[0];//to test
            if (m_IsStarted && CameraPreview != null)
            {
                var camcfg = m_Configuration.Cameras.FirstOrDefault(x => x.CameraName == CameraPreview.CameraName);
                if (camcfg != null)
                {
                    var prestcfg = camcfg.PresetIcons.FirstOrDefault(x => x.PresetId == obj.PresetId);
                    if (prestcfg != null)
                    {
                        prestcfg.IconKey = obj.PresetIcon.Key;
                        ConfigurationFileParser.SaveConfiguration(m_Configuration, m_ConfigurationFile);
                    }
                }
            }
        }

        public void UpdateCameraPreviewFocusModeConfiguration(ECameraFocusMode focusMode)
        {
            if (m_IsStarted)
            {
                var camcfg = m_Configuration.Cameras.FirstOrDefault(x => x.CameraName == CameraPreview.CameraName);
                if (camcfg != null)
                {
                    camcfg.FocusMode = focusMode;
                    ConfigurationFileParser.SaveConfiguration(m_Configuration, m_ConfigurationFile);
                }
            }
        }

        public List<PresetIconSettingModel> GetPresetSettingFromPreview()
        {
            if (!m_IsStarted)
                return null;

            //CameraPreview = m_CameraList[0];//to test
            if (CameraPreview != null)
            {
                var camcfg = m_Configuration.Cameras.FirstOrDefault(x => x.CameraName == CameraPreview.CameraName);
                if (camcfg != null)
                {
                    return camcfg.PresetIcons;
                }
            }
            return null;
        }

        public void SaveWindowPosition(Window window, WindowPositionModel winPos)
        {
            string winClassName = window.GetType().Name;
            if (m_Configuration.WindowsPosition.ContainsKey(winClassName))
            {
                m_Configuration.WindowsPosition[winClassName] = winPos;
            }
            else
            {
                m_Configuration.WindowsPosition.Add(winClassName, winPos);
            }
            ConfigurationFileParser.SaveConfiguration(m_Configuration, m_ConfigurationFile);
        }

        public WindowPositionModel LoadWindowPosition(Window window)
        {
            string winClassName = window.GetType().Name;
            if (m_Configuration.WindowsPosition.ContainsKey(winClassName))
            {
                return m_Configuration.WindowsPosition[winClassName];
            }
            return null;
        }

        /// <summary>Pads of the active profile (GamePads section).</summary>
        public IReadOnlyList<HIDGamePadModel> GamePads => m_Profile.GamePads;

        /// <summary>
        /// Replaces the commands of the pad <paramref name="deviceName"/> (added when it is not configured yet)
        /// and saves the active profile. Returns the new list of the pads, for the HID parser.
        /// </summary>
        public List<HIDGamePadModel> SaveGamePadMapping(string deviceName, List<MappCommnadModel> commands)
        {
            if (string.IsNullOrEmpty(deviceName))
                throw new ArgumentException("No pad name", nameof(deviceName));

            // A new list and a new pad: the HID thread may read the old ones at the same time.
            var pads = new List<HIDGamePadModel>(m_Profile.GamePads);
            var pad = new HIDGamePadModel { HidDeviceName = deviceName, MappedCommands = commands ?? new List<MappCommnadModel>() };
            int index = pads.FindIndex(p => p.HidDeviceName == deviceName);
            if (index >= 0)
                pads[index] = pad;
            else
                pads.Add(pad);
            m_Profile = new ProfileModel { CamSpeed = m_Profile.CamSpeed, GamePads = pads };
            SaveProfile();
            PTZLogger.Log.Info("Pad mapping of '{0}' saved in the profile {1}: {2} commands", deviceName, m_ProfileName, pad.MappedCommands.Count);
            return pads;
        }

        /// <summary>Speed settings in use (CamSpeed section of the active profile).</summary>
        public SpeedSettings Speeds => m_SpeedSettings;

        /// <summary>
        /// Zoom speed of the program camera in live tracking: sensitivity x <paramref name="factorPercent"/> / 100,
        /// at least <paramref name="min"/>. Used at once and saved in the active profile.
        /// </summary>
        /// <param name="panTiltZoomCompensation">Adaptive zoom on or off; null leaves it as it is.</param>
        /// <param name="inverseYAxis">
        /// Vertical axis of the joystick inverted in this profile; null leaves it as it is. Used at once when it
        /// changes; otherwise a direction chosen with the pad button or the pad icon stays.
        /// </param>
        public void SaveLiveZoomSpeed(short factorPercent, short min, bool? panTiltZoomCompensation = null, bool? inverseYAxis = null)
        {
            bool inverseChanged = inverseYAxis.HasValue && inverseYAxis.Value != (m_SpeedSettings?.InverseYAxis ?? false);
            var camSpeed = new Dictionary<string, short>(m_Profile.CamSpeed);
            camSpeed[SpeedSettings.LiveZoomFactorPercentKey] = Math.Max((short)0, factorPercent);
            camSpeed[SpeedSettings.LiveZoomMinKey] = Math.Clamp(min, (short)0, SpeedSettings.MaxSpeed);
            if (panTiltZoomCompensation.HasValue)
                camSpeed[SpeedSettings.PanTiltZoomCompensationKey] = (short)(panTiltZoomCompensation.Value ? 1 : 0);
            if (inverseYAxis.HasValue)
                camSpeed[SpeedSettings.InverseYAxisKey] = (short)(inverseYAxis.Value ? 1 : 0);
            m_Profile = new ProfileModel { CamSpeed = camSpeed, GamePads = m_Profile.GamePads };
            m_SpeedSettings = SpeedSettings.FromConfiguration(camSpeed);
            SaveProfile();
            if (inverseChanged)
                m_PadHandler?.SetInverseY(inverseYAxis.Value);
            PTZLogger.Log.Info("Live zoom speed saved in the profile {0}: factor {1}%, min {2}, adaptive zoom {3}, vertical axis inverted {4}", m_ProfileName, m_SpeedSettings.LiveZoomFactorPercent, m_SpeedSettings.LiveZoomMin, m_SpeedSettings.PanTiltZoomCompensation, m_SpeedSettings.InverseYAxis);
        }

        /// <summary>True when the vertical axis of the joystick is inverted now.</summary>
        public bool InverseYAxis => m_PadHandler?.InverseY ?? m_SpeedSettings?.InverseYAxis ?? false;

        /// <summary>Inverts the vertical axis of the joystick, or puts it back, until the next start or profile change.</summary>
        public void ToggleInverseYAxis()
        {
            if (m_PadHandler == null)
                return;
            m_PadHandler.ToggleInverseY();
            PTZLogger.Log.Info("Vertical axis of the joystick inverted from the interface: {0}", m_PadHandler.InverseY);
        }
        #endregion

        #region User profiles
        /// <summary>Name of the profile in use ("Default" for the configuration file).</summary>
        public string ActiveProfile => m_ProfileName;

        /// <summary>"Default" first, then the profiles of the Profiles folder.</summary>
        public IReadOnlyList<string> Profiles => m_Profiles?.Names ?? new List<string> { ProfileStore.DefaultName };

        /// <summary>Why <paramref name="name"/> cannot be the name of a new profile, null when it can.</summary>
        public string CheckNewProfileName(string name) => m_Profiles == null ? "No configuration loaded." : m_Profiles.CheckNewName(name);

        /// <summary>Creates a profile with the settings in use (speeds and pad mapping) and switches to it.</summary>
        public void CreateProfile(string name)
        {
            string error = CheckNewProfileName(name);
            if (error != null)
                throw new ArgumentException(error, nameof(name));
            m_Profiles.Save(name, new ProfileModel
            {
                CamSpeed = new Dictionary<string, short>(m_Profile.CamSpeed),
                GamePads = new List<HIDGamePadModel>(m_Profile.GamePads)
            });
            PTZLogger.Log.Info("Profile {0} created from the profile {1}", name, m_ProfileName);
            SwitchProfile(name);
        }

        /// <summary>
        /// Uses the speeds and the pad mapping of the profile <paramref name="name"/> at once, and remembers it for
        /// the next start. The cameras are stopped first: the pad controls may send other commands now.
        /// </summary>
        public void SwitchProfile(string name)
        {
            if (m_Profiles == null || !m_Profiles.Exists(name))
                throw new ArgumentException($"No profile \"{name}\"", nameof(name));
            name = m_Profiles.Names.First(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

            CameraPanTiltStop();
            CameraZoomStop();
            LoadProfile(name);
            m_Profiles.WriteActive(name);
            m_PadHandler?.ApplyProfile(m_Profile.CamSpeed, m_Profile.GamePads);
            PTZLogger.Log.Info("Profile {0} in use", name);
            Messenger.Default.Send(new NotificationMessage<IPTZManager>(this, NotificationSource.ProfileChanged));
        }

        /// <summary>
        /// Reads the settings of a profile. A key missing from a profile takes its value in the configuration
        /// file: the pad handler needs every speed of the CamSpeed section.
        /// </summary>
        private void LoadProfile(string name)
        {
            var camSpeed = new Dictionary<string, short>(m_Configuration.CamSpeed ?? new Dictionary<string, short>());
            var pads = m_Configuration.GamePads ?? new List<HIDGamePadModel>();
            if (!ProfileStore.IsDefault(name))
            {
                try
                {
                    var profile = m_Profiles.Load(name);
                    foreach (var speed in profile.CamSpeed ?? new Dictionary<string, short>())
                        camSpeed[speed.Key] = speed.Value;
                    if (profile.GamePads != null)
                        pads = profile.GamePads;
                }
                catch (Exception ex)
                {
                    PTZLogger.Log.Error(ex, "Unable to read the profile {0}: the default settings are used", name);
                    name = ProfileStore.DefaultName;
                }
            }
            m_ProfileName = name;
            m_Profile = new ProfileModel { CamSpeed = camSpeed, GamePads = new List<HIDGamePadModel>(pads) };
            m_SpeedSettings = SpeedSettings.FromConfiguration(camSpeed);
        }

        /// <summary>Saves the active profile: in the configuration file for "Default", else in its own file.</summary>
        private void SaveProfile()
        {
            if (ProfileStore.IsDefault(m_ProfileName))
            {
                m_Configuration.CamSpeed = m_Profile.CamSpeed;
                m_Configuration.GamePads = m_Profile.GamePads;
                ConfigurationFileParser.SaveConfiguration(m_Configuration, m_ConfigurationFile);
            }
            else
                m_Profiles.Save(m_ProfileName, m_Profile);
        }
        #endregion

        public ECameraFocusMode GetCameraFocusMode(string name)
        {
            var camcfg = m_Configuration.Cameras.FirstOrDefault(x => x.CameraName == name);
            if (camcfg != null)
            {
                return camcfg.FocusMode;
            }
            return ECameraFocusMode.Auto;
        }

        private void AtemPreviewSourceChange(object sender, AtemSourceMessageArgs e)
        {
            if (!m_Initialized)
                return;

            CameraStatusMessageArgs args;
           
            if (CameraPreview != null)
            {
                if (CameraPreview.PanTileWorking)
                    CameraPreview.PanTiltStop();

                if (CameraPreview.ZoomWorking)
                    CameraPreview.ZoomStop();

                var lRed = CameraPreview == CameraProgram;

                CameraPreview.Tally(lRed, false);

                args = new CameraStatusMessageArgs { CameraName = CameraPreview.CameraName };
                if (lRed)
                    args.Status = CameraStatusEnum.Program;
                else
                    args.Status = CameraStatusEnum.Off;

                Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));
            }
            CameraPreview = null;
            foreach (var cam in m_CameraList)
            {
                if (cam.CameraName == e.CurrentInputName)
                {

                    CameraPreview = cam;
                    if (CameraProgram==null || cam.CameraName != CameraProgram.CameraName)
                        CameraPreview.Tally(false, m_UseTallyGreen);

                    args = new CameraStatusMessageArgs { CameraName = CameraPreview.CameraName, Status = CameraStatusEnum.Preview };
                    Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));

                }

            }

        }

        private void AtemProgramSourceChange(object sender, AtemSourceMessageArgs e)
        {
            if (!m_Initialized)
                return;

            CameraStatusMessageArgs args;
            if (CameraProgram != null)
            {
                var lGreen = CameraPreview == CameraProgram;
                CameraProgram.Tally(false, m_UseTallyGreen ? lGreen : false);
                args = new CameraStatusMessageArgs { CameraName = CameraProgram.CameraName };
                if (lGreen)
                    args.Status = CameraStatusEnum.Preview;
                else
                    args.Status = CameraStatusEnum.Off;

                Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));

            }
            CameraProgram = null;

            foreach (var cam in m_CameraList)
            {
                if (cam.CameraName == e.CurrentInputName)
                {

                    CameraProgram = cam;
                    CameraProgram.Tally(true, false);

                    if (CameraProgram.PanTileWorking)
                        CameraProgram.PanTiltStop();

                    if (CameraProgram.ZoomWorking)
                        CameraProgram.ZoomStop();

                    args = new CameraStatusMessageArgs { CameraName = CameraProgram.CameraName, Status = CameraStatusEnum.Program };
                    Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));

                }

            }

        }

        public void StartUp()
        {
            if (m_IsStarted)
                return;

            List<Task> tasks = new List<Task>();
            Task t;
            // A camera may finish connecting before or after the ATEM reports Program/Preview.
            // The lock and flag make sure a late camera gets the LED of its role instead of
            // switching off a tally the ATEM block has already set.
            var tallyLock = new object();
            bool atemTallySet = false;
            //Connect cameras
            foreach (var cam in m_CameraList)
            {
                t = cam.ConnectTo().ContinueWith((t) =>
                {
                    if (cam.WaitForConnection())
                    {
                        lock (tallyLock)
                        {
                            if (atemTallySet && cam == CameraProgram)
                                cam.Tally(true, false);
                            else if (atemTallySet && cam == CameraPreview)
                                cam.Tally(false, m_UseTallyGreen);
                            else
                                cam.Tally(false, false);
                        }
                    }
                });
                tasks.Add(t);
            }

            //set camera 0 to preview to initialize UI.
            CameraPreview = m_CameraList[0];
            CameraStatusMessageArgs args = new CameraStatusMessageArgs
            {
                CameraName = m_CameraList[0].CameraName,
                Status = CameraStatusEnum.Preview
            };
            Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));

            //then Connect ATEM
            m_AtemHandler.ConnectTo();


            if (m_AtemHandler.WaitForConnection())
            {
                var programName = m_AtemHandler.GetCameraProgramName();
                var previewName = m_AtemHandler.GetCameraPreviewName();
                lock (tallyLock)
                {
                    CameraProgram = m_CameraList.FirstOrDefault(x => x.CameraName == programName);
                    CameraProgram?.Tally(true, false);
                    CameraPreview = m_CameraList.FirstOrDefault(x => x.CameraName == previewName);
                    CameraPreview?.Tally(false, m_UseTallyGreen);
                    atemTallySet = true;
                }

                if (CameraProgram != null)
                {
                    args = new CameraStatusMessageArgs
                    {
                        CameraName = programName,
                        Status = CameraStatusEnum.Program
                    };
                    Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));
                }
                if (CameraPreview != null)
                {
                    args = new CameraStatusMessageArgs
                    {
                        CameraName = previewName,
                        Status = CameraStatusEnum.Preview
                    };
                    Messenger.Default.Send(new NotificationMessage<CameraStatusMessageArgs>(args, NotificationSource.CameraStatusChanged));
                }
                NotifyLiveTracking();
            }


            //Connect PAD
            m_PadHandler.ConnectTo();

            if (Task.WaitAll(tasks.ToArray(), 2000))//increase delay for unit test in GitHUB CI machine. 1 sec is to short.
            {
                PTZLogger.Log.Info("System started, ready to use");
                CheckAtemAndCameraSetting();
            }
            else
                PTZLogger.Log.Info("System started, But some devices are not connected.");
            m_IsStarted = true;
        }

        private void CheckAtemAndCameraSetting()
        {
            //verify that every camera names, match with Atem camera names
            bool error = false;
            StringBuilder errorMsg = new StringBuilder("Configruation doesn't match with ATEM settings.\n");
            foreach (var camcfg in m_CameraList)
            {
                if (!m_AtemHandler.FindCameraName(camcfg.CameraName))
                {
                    error = true;
                    errorMsg.Append("Camera '").Append(camcfg.CameraName).AppendLine("', not found.");
                }
            }
            if (error)
            {
                errorMsg.Append("Please change your settings!");
                PTZLogger.Log.Error(errorMsg);
                SimpleIoc.Default.GetInstance<IDisplayMessage>().Show(errorMsg.ToString(),"PTZPad Controller - Error",System.Windows.MessageBoxButton.OK,System.Windows.MessageBoxImage.Error);
            }
        }



        public void CameraPanTiltUp(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltUp(speed), moveSpeed, PanTiltCommand.PanTiltUp);

        public void CameraPanTiltUpLeft(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltUpLeft(speed), moveSpeed, PanTiltCommand.PanTiltUpLeft);

        public void CameraPanTiltUpRight(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltUpRight(speed), moveSpeed, PanTiltCommand.PanTiltUpRight);

        public void CameraPanTiltDown(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltDown(speed), moveSpeed, PanTiltCommand.PanTiltDown);

        public void CameraPanTiltDownLeft(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltDownLeft(speed), moveSpeed, PanTiltCommand.PanTiltDownLeft);

        public void CameraPanTiltDownRight(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltDownRight(speed), moveSpeed, PanTiltCommand.PanTiltDownRight);

        public void CameraPanTiltLeft(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltLeft(speed), moveSpeed, PanTiltCommand.PanTiltLeft);

        public void CameraPanTiltRight(short moveSpeed = IPTZManager.SPEED_MEDIUM)
            => PanTiltPreview((cam, speed) => cam.PanTiltRight(speed), moveSpeed, PanTiltCommand.PanTiltRight);

        public void CameraPanTiltStop()
        {
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null)
                {
                    preview.PanTiltStop();
                    m_LastPanTilte = PanTiltCommand.PanTitleStop;
                }
            }
        }

        public void CameraZoomStop()
        {
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null)
                {
                    preview.ZoomStop();
                    m_LastZoom = ZoomCommand.ZoomStop;
                }
            }
        }

        public void CameraZoomWide(short zoomSpeed = IPTZManager.SPEED_MEDIUM)
            => ZoomPreview((cam, speed) => cam.ZoomWide(speed), zoomSpeed, ZoomCommand.ZoomWide);

        public void CameraZoomTele(short zoomSpeed = IPTZManager.SPEED_MEDIUM)
            => ZoomPreview((cam, speed) => cam.ZoomTele(speed), zoomSpeed, ZoomCommand.ZoomTele);

        /// <summary>
        /// Sends a pan/tilt move to the preview camera (at the sensitivity speed when it is also on air),
        /// slowed down when the camera is zoomed in (<see cref="SpeedSettings.CompensatePanTiltSpeed"/>).
        /// Runs under <see cref="m_CameraLock"/>: the pad thread must not send a move to a camera that an ATEM
        /// switch, handled on the UI thread, has just stopped. Otherwise that camera keeps moving on air.
        /// </summary>
        private void PanTiltPreview(Action<ICameraHandler, short> move, short moveSpeed, PanTiltCommand command)
        {
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null)
                {
                    short speed = preview == CameraProgram ? m_CameraSensitivity : moveSpeed;
                    move(preview, m_SpeedSettings.CompensatePanTiltSpeed(speed, preview.ZoomPosition));
                    m_LastPanTilte = command;
                }
            }
        }

        /// <summary>
        /// Same as <see cref="PanTiltPreview"/> for the zoom. On air, the speed comes from the sensitivity
        /// through the live zoom settings (<see cref="SpeedSettings.LiveZoomSpeed"/>).
        /// </summary>
        private void ZoomPreview(Action<ICameraHandler, short> zoom, short zoomSpeed, ZoomCommand command)
        {
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null)
                {
                    zoom(preview, preview == CameraProgram ? m_SpeedSettings.LiveZoomSpeed(m_CameraSensitivity) : zoomSpeed);
                    m_LastZoom = command;
                }
            }
        }

        /// <summary>A preset button held this long saves the preset; released before, it recalls it.</summary>
        public static readonly TimeSpan PresetSaveDelay = TimeSpan.FromSeconds(2);

        public void CameraButtonPresetUp(int preset)
        {
            bool recall = false;
            lock (_PresetState)
            {
                if (_PresetStatus == PresetStatusEnum.WaitingForSetPreset)
                {
                    _PresetStatus = PresetStatusEnum.CallPreset;
                    Messenger.Default.Send<PresetStatusEnum>(_PresetStatus);
                    CancelPendingPresetSave();
                    recall = true;
                }
            }

            if (recall)
            {
                CameraCallPreset(preset);
                PTZLogger.Log.Debug("Preset {0} called", preset);
            }

            lock (_PresetState)
            {
                _PresetStatus = PresetStatusEnum.Idle;
                Messenger.Default.Send<PresetStatusEnum>(_PresetStatus);
            }
        }

        public void CameraButtonPresetDown(int preset)
        {
            lock (_PresetState)
            {
                if (_PresetStatus != PresetStatusEnum.Idle)
                {
                    PTZLogger.Log.Warn("Something was wrong, Preset status {0} mode. Reset the state machine", _PresetStatus);
                    _PresetStatus = PresetStatusEnum.Idle;
                    // TODO Notify ViewModel
                    CancelPendingPresetSave();
                    return;
                }

                _PresetStatus = PresetStatusEnum.WaitingForSetPreset;
                Messenger.Default.Send<PresetStatusEnum>(_PresetStatus);
                _PresetCancellationToken = new CancellationTokenSource();
                _currentWaitingTask = SavePresetAfterLongPressAsync(preset, _PresetCancellationToken);
            }
            PTZLogger.Log.Debug("Preset {0} button down", preset);
        }

        /// <summary>Under <see cref="_PresetState"/>: the button was released (or the state reset) before the save.</summary>
        private void CancelPendingPresetSave()
        {
            _PresetCancellationToken?.Cancel();
            _PresetCancellationToken = null;
        }

        /// <summary>
        /// Saves the preset when the button is still held after <see cref="PresetSaveDelay"/>.
        /// A short press cancels the delay: that is the normal case, not an error, so it must not throw
        /// (it used to throw an OperationCanceledException from a background task on every recall).
        /// Each press gets its own token: a late task never touches the token of the next press.
        /// </summary>
        private async Task SavePresetAfterLongPressAsync(int preset, CancellationTokenSource press)
        {
            try
            {
                await Task.Delay(PresetSaveDelay, press.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                PTZLogger.Log.Debug("Save Preset {0} was canceled", preset);
                return;
            }

            lock (_PresetState)
            {
                if (_PresetCancellationToken != press || _PresetStatus != PresetStatusEnum.WaitingForSetPreset)
                    return;
                _PresetCancellationToken = null;
                _PresetStatus = PresetStatusEnum.SetPreset;
                Messenger.Default.Send<PresetStatusEnum>(_PresetStatus);
            }

            try
            {
                CameraSetPreset(preset);
                PTZLogger.Log.Debug("Preset {0} saved", preset);
            }
            catch (Exception ex)
            {
                PTZLogger.Log.Error(ex, "Save Preset {0} failed", preset);
            }

            lock (_PresetState)
            {
                // Released while the preset was being saved: the button up has already gone back to Idle.
                if (_PresetStatus == PresetStatusEnum.SetPreset)
                {
                    _PresetStatus = PresetStatusEnum.PresetSaved;
                    Messenger.Default.Send<PresetStatusEnum>(_PresetStatus);
                }
            }
        }

        private void CameraCallPreset(int preset)
        {
            if (m_IsStarted && CameraPreview != null && CameraPreview != CameraProgram)
            {
                CameraPreview.CameraMemoryRecall((short)preset);
            }
        }

        private void CameraSetPreset(int preset)
        {
            if (m_IsStarted && CameraPreview != null && CameraPreview != CameraProgram)
                CameraPreview.CameraMemorySet((short)preset);
        }

        #region Focus
        public void CameraFocusModeAuto() => SetPreviewFocusMode(_ => ECameraFocusMode.Auto);

        public void CameraFocusModeManual() => SetPreviewFocusMode(_ => ECameraFocusMode.Manual);

        public void CameraFocusModeOnePush() => SetPreviewFocusMode(_ => ECameraFocusMode.OnePush);

        /// <summary>Auto -> one push, anything else -> auto.</summary>
        public void CameraFocusAutoOnePushSwitchMode()
            => SetPreviewFocusMode(current => current == ECameraFocusMode.Auto ? ECameraFocusMode.OnePush : ECameraFocusMode.Auto);

        /// <summary>Triggers the one push focus of the preview camera, only when it is in one push mode.</summary>
        public void CameraFocusOnePushTrigger()
        {
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null && CurrentFocusMode(preview) == ECameraFocusMode.OnePush)
                    preview.FocusOnePushTrigger();
            }
        }

        public void CameraFocusPosition(string cameraName, double percent)
        {
            var range = GetCameraFocusRange(cameraName);
            lock (m_CameraLock)
            {
                var preview = CameraPreview;
                if (m_IsStarted && preview != null && preview.CameraName == cameraName
                    && CurrentFocusMode(preview) == ECameraFocusMode.Manual)
                    preview.SetFocusPosition(range.ToPosition(percent));
            }
        }

        public FocusRange GetCameraFocusRange(string name)
            => FocusRange.FromConfiguration(m_Configuration?.Cameras.FirstOrDefault(x => x.CameraName == name));

        /// <summary>
        /// Focus mode of a camera: as answered by the camera when known, else the last mode saved in the configuration.
        /// </summary>
        public ECameraFocusMode CurrentFocusMode(ICameraHandler camera)
            => camera.FocusMode ?? GetCameraFocusMode(camera.CameraName);

        /// <summary>
        /// Sends the focus mode chosen from the current one to the preview camera, saves it in the configuration
        /// and notifies the view. The file is written outside of <see cref="m_CameraLock"/>, not to delay the pad.
        /// </summary>
        private void SetPreviewFocusMode(Func<ECameraFocusMode, ECameraFocusMode> choose)
        {
            ICameraHandler preview;
            ECameraFocusMode newFocusMode;
            lock (m_CameraLock)
            {
                preview = CameraPreview;
                if (!m_IsStarted || preview == null)
                    return;

                newFocusMode = choose(CurrentFocusMode(preview));
                switch (newFocusMode)
                {
                    case ECameraFocusMode.Auto: preview.FocusModeAuto(); break;
                    case ECameraFocusMode.Manual: preview.FocusModeManual(); break;
                    case ECameraFocusMode.OnePush: preview.FocusModeOnePush(); break;
                }
            }

            var camcfg = m_Configuration.Cameras.FirstOrDefault(x => x.CameraName == preview.CameraName);
            if (camcfg != null)
            {
                camcfg.FocusMode = newFocusMode;
                ConfigurationFileParser.SaveConfiguration(m_Configuration, m_ConfigurationFile);
            }

            var args = new CameraFocusModeMessageArgs { Focus = newFocusMode, CameraName = preview.CameraName };
            Messenger.Default.Send(new NotificationMessage<CameraFocusModeMessageArgs>(args, NotificationSource.CameraFocusModeChanged));
        }
        #endregion

    }
}