using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PTZPadController.Simulation
{
    /// <summary>Small immutable 3D vector, kept free of WPF types so that the simulation core is easy to test.</summary>
    public readonly struct Vec3
    {
        public Vec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", X, Y, Z);
    }

    public enum VirtualFocusMode
    {
        Auto,
        Manual,
        OnePush
    }

    /// <summary>Position stored in a camera memory (preset).</summary>
    public sealed class VirtualCameraPreset
    {
        public double Pan { get; set; }
        public double Tilt { get; set; }
        public double Zoom { get; set; }
        public double FocusDiopters { get; set; }
    }

    /// <summary>Snapshot of a virtual camera, safe to read from the UI thread.</summary>
    public sealed class VirtualCameraState
    {
        public string Name { get; init; }
        /// <summary>Pan in degrees relative to the mount, positive to the right.</summary>
        public double Pan { get; init; }
        /// <summary>Tilt in degrees relative to the mount, positive up.</summary>
        public double Tilt { get; init; }
        /// <summary>Zoom position between 0 (wide) and 1 (tele).</summary>
        public double Zoom { get; init; }
        public double Magnification { get; init; }
        /// <summary>Horizontal field of view in degrees.</summary>
        public double FieldOfView { get; init; }
        public double FocusDistance { get; init; }
        public double SubjectDistance { get; init; }
        /// <summary>Focus error scaled by the magnification. 0 means sharp.</summary>
        public double Defocus { get; init; }
        public VirtualFocusMode FocusMode { get; init; }
        public bool TallyRed { get; init; }
        public bool TallyGreen { get; init; }
        public bool IsMoving { get; init; }
        public bool IsRecallingPreset { get; init; }
        public Vec3 Position { get; init; }
        public Vec3 LookDirection { get; init; }
        public Vec3 UpDirection { get; init; }
        /// <summary>Absolute yaw in degrees (mount + pan), 0 = looking at the stage (-Z), positive to the right.</summary>
        public double Yaw { get; init; }
    }

    /// <summary>
    /// Physical model of a PTZ camera (inspired by the Datavideo PTC-140): pan, tilt, 20x zoom, focus,
    /// memories and tally lamps. Commands can arrive from any thread; <see cref="Update"/> integrates the motion.
    /// </summary>
    public sealed class VirtualPtzCamera
    {
        public const double PanMin = -170.0;
        public const double PanMax = 170.0;
        public const double TiltMin = -30.0;
        public const double TiltMax = 90.0;
        public const double WideFieldOfView = 60.0;
        public const double MaxMagnification = 20.0;
        public const int MaxPanSpeed = 0x18;
        public const int MaxTiltSpeed = 0x14;
        /// <summary>VISCA pan speed 0x01-0x18 gives 2.5-60 °/s.</summary>
        public const double PanDegreesPerSpeedStep = 2.5;
        /// <summary>VISCA tilt speed 0x01-0x14 gives 2.5-50 °/s.</summary>
        public const double TiltDegreesPerSpeedStep = 2.5;
        public const int MaxZoomSpeed = 0x0F;
        public const int StandardZoomSpeed = 4;
        public const int MaxFocusSpeed = 0x07;
        public const double MinFocusDiopters = 0.01;  // 100 m
        public const double MaxFocusDiopters = 2.0;   // 0.5 m
        public const double AutoFocusTimeConstant = 0.15;

        private const double RecallPanSpeed = 60.0;
        private const double RecallTiltSpeed = 50.0;
        private const double RecallZoomSpeed = 0.5;
        private const double RecallFocusSpeed = 2.0;
        private const double DefaultSubjectDistance = 10.0;

        private readonly object m_Sync = new object();
        private readonly Dictionary<int, VirtualCameraPreset> m_Presets = new Dictionary<int, VirtualCameraPreset>();

        private double m_Pan;
        private double m_Tilt;
        private double m_Zoom;
        private double m_FocusDiopters = 1.0 / DefaultSubjectDistance;
        private double m_PanVelocity;
        private double m_TiltVelocity;
        private double m_ZoomVelocity;
        private double m_FocusVelocity;
        private double m_SubjectDistance = DefaultSubjectDistance;
        // Targets of a running preset recall (or Home), per axis: a manual command only cancels its own axis.
        private double? m_TargetPan;
        private double? m_TargetTilt;
        private double? m_TargetZoom;
        private double? m_TargetFocus;
        private VirtualFocusMode m_FocusMode = VirtualFocusMode.Auto;
        private bool m_OnePushRunning;
        private bool m_TallyRed;
        private bool m_TallyGreen;

        public VirtualPtzCamera(string name, Vec3 mountPosition, double mountYaw, double mountTilt)
        {
            Name = name;
            MountPosition = mountPosition;
            MountYaw = mountYaw;
            MountTilt = mountTilt;
        }

        public string Name { get; }
        public Vec3 MountPosition { get; }
        /// <summary>Direction of the mount (pan 0) in degrees, positive to the right.</summary>
        public double MountYaw { get; }
        public double MountTilt { get; }

        /// <summary>Raised (on the calling thread, outside of the internal lock) when a memory is set or reset.</summary>
        public event EventHandler PresetsChanged;

        #region Commands

        /// <summary>Continuous pan/tilt drive. Directions are -1, 0 or +1 (pan +1 = right, tilt +1 = up).</summary>
        public void DrivePanTilt(int panDirection, int tiltDirection, int panSpeed, int tiltSpeed)
        {
            lock (m_Sync)
            {
                m_TargetPan = m_TargetTilt = null;
                m_PanVelocity = Math.Sign(panDirection) * Math.Clamp(panSpeed, 1, MaxPanSpeed) * PanDegreesPerSpeedStep;
                m_TiltVelocity = Math.Sign(tiltDirection) * Math.Clamp(tiltSpeed, 1, MaxTiltSpeed) * TiltDegreesPerSpeedStep;
            }
        }

        public void StopPanTilt()
        {
            lock (m_Sync)
            {
                m_PanVelocity = 0;
                m_TiltVelocity = 0;
            }
        }

        /// <summary>Moves back to pan 0 / tilt 0, like the VISCA Home command.</summary>
        public void Home()
        {
            lock (m_Sync)
            {
                m_TargetPan = 0;
                m_TargetTilt = 0;
                m_PanVelocity = m_TiltVelocity = 0;
            }
        }

        /// <summary>Continuous zoom. Direction +1 = tele, -1 = wide, 0 = stop. Speed 0 (slow) to 15 (fast).</summary>
        public void DriveZoom(int direction, int speed)
        {
            lock (m_Sync)
            {
                if (direction != 0)
                    m_TargetZoom = null;
                m_ZoomVelocity = Math.Sign(direction) * ZoomRate(speed);
            }
        }

        /// <summary>Continuous focus drive. Direction +1 = far, -1 = near, 0 = stop. Ignored in auto focus.</summary>
        public void DriveFocus(int direction, int speed)
        {
            lock (m_Sync)
            {
                if (direction != 0)
                    m_TargetFocus = null;
                double rate = 0.05 + Math.Clamp(speed, 0, MaxFocusSpeed) * 0.1;
                // far means a longer distance, so fewer diopters
                m_FocusVelocity = -Math.Sign(direction) * rate;
            }
        }

        /// <summary>Manual focus step in diopters (positive = nearer). Switches the camera to manual focus, like a camera menu.</summary>
        public void NudgeFocus(double diopters)
        {
            lock (m_Sync)
            {
                m_FocusMode = VirtualFocusMode.Manual;
                m_OnePushRunning = false;
                m_TargetFocus = null;
                m_FocusDiopters = Math.Clamp(m_FocusDiopters + diopters, MinFocusDiopters, MaxFocusDiopters);
            }
        }

        /// <summary>Focus Direct: moves the focus to a value in diopters, like a preset recall. Ignored unless in manual focus.</summary>
        public void SetFocusTarget(double diopters)
        {
            lock (m_Sync)
            {
                if (m_FocusMode != VirtualFocusMode.Manual)
                    return;
                m_FocusVelocity = 0;
                m_TargetFocus = Math.Clamp(diopters, MinFocusDiopters, MaxFocusDiopters);
            }
        }

        public void SetFocusMode(VirtualFocusMode mode)
        {
            lock (m_Sync)
            {
                m_FocusMode = mode;
                m_OnePushRunning = false;
                m_FocusVelocity = 0;
            }
        }

        public void ToggleAutoManualFocus()
        {
            lock (m_Sync)
            {
                m_FocusMode = m_FocusMode == VirtualFocusMode.Auto ? VirtualFocusMode.Manual : VirtualFocusMode.Auto;
                m_OnePushRunning = false;
            }
        }

        /// <summary>One push auto focus: focuses once on the subject, then keeps that focus.</summary>
        public void TriggerOnePushFocus()
        {
            lock (m_Sync)
            {
                if (m_FocusMode != VirtualFocusMode.Auto)
                    m_OnePushRunning = true;
            }
        }

        public void SetTally(bool red, bool green)
        {
            lock (m_Sync)
            {
                m_TallyRed = red;
                m_TallyGreen = green && !red;
            }
        }

        public void SetPreset(int memory)
        {
            lock (m_Sync)
            {
                m_Presets[memory] = new VirtualCameraPreset { Pan = m_Pan, Tilt = m_Tilt, Zoom = m_Zoom, FocusDiopters = m_FocusDiopters };
            }
            PresetsChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ResetPreset(int memory)
        {
            bool removed;
            lock (m_Sync)
            {
                removed = m_Presets.Remove(memory);
            }
            if (removed)
                PresetsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Moves smoothly to a stored memory. Returns false if the memory was never set.</summary>
        public bool RecallPreset(int memory)
        {
            lock (m_Sync)
            {
                if (!m_Presets.TryGetValue(memory, out var preset))
                    return false;
                m_TargetPan = preset.Pan;
                m_TargetTilt = preset.Tilt;
                m_TargetZoom = preset.Zoom;
                m_TargetFocus = preset.FocusDiopters;
                m_PanVelocity = m_TiltVelocity = m_ZoomVelocity = m_FocusVelocity = 0;
                return true;
            }
        }

        public IDictionary<int, VirtualCameraPreset> GetPresets()
        {
            lock (m_Sync)
            {
                return m_Presets.ToDictionary(p => p.Key, p => new VirtualCameraPreset
                {
                    Pan = p.Value.Pan,
                    Tilt = p.Value.Tilt,
                    Zoom = p.Value.Zoom,
                    FocusDiopters = p.Value.FocusDiopters
                });
            }
        }

        public void LoadPresets(IDictionary<int, VirtualCameraPreset> presets)
        {
            if (presets == null)
                return;
            lock (m_Sync)
            {
                m_Presets.Clear();
                foreach (var p in presets)
                    m_Presets[p.Key] = p.Value;
            }
        }

        /// <summary>Immediately places the camera (used for the initial framing and by tests).</summary>
        public void SetPosition(double pan, double tilt, double zoom)
        {
            lock (m_Sync)
            {
                m_Pan = Math.Clamp(pan, PanMin, PanMax);
                m_Tilt = Math.Clamp(tilt, TiltMin, TiltMax);
                m_Zoom = Math.Clamp(zoom, 0, 1);
            }
        }

        /// <summary>Distance to what is in the center of the image, measured by the renderer. Drives the auto focus.</summary>
        public void ReportSubjectDistance(double meters)
        {
            if (double.IsNaN(meters) || meters <= 0)
                return;
            lock (m_Sync)
            {
                m_SubjectDistance = meters;
            }
        }

        #endregion

        /// <summary>Integrates the motion over <paramref name="dt"/> seconds.</summary>
        public void Update(double dt)
        {
            if (dt <= 0)
                return;

            lock (m_Sync)
            {
                m_Pan = m_TargetPan.HasValue ? Approach(m_Pan, m_TargetPan.Value, RecallPanSpeed, dt) : Math.Clamp(m_Pan + m_PanVelocity * dt, PanMin, PanMax);
                m_Tilt = m_TargetTilt.HasValue ? Approach(m_Tilt, m_TargetTilt.Value, RecallTiltSpeed, dt) : Math.Clamp(m_Tilt + m_TiltVelocity * dt, TiltMin, TiltMax);
                m_Zoom = m_TargetZoom.HasValue ? Approach(m_Zoom, m_TargetZoom.Value, RecallZoomSpeed, dt) : Math.Clamp(m_Zoom + m_ZoomVelocity * dt, 0, 1);
                if (m_TargetPan == m_Pan) m_TargetPan = null;
                if (m_TargetTilt == m_Tilt) m_TargetTilt = null;
                if (m_TargetZoom == m_Zoom) m_TargetZoom = null;

                double target = Math.Clamp(1.0 / m_SubjectDistance, MinFocusDiopters, MaxFocusDiopters);
                if (m_FocusMode == VirtualFocusMode.Auto || m_OnePushRunning)
                {
                    // the auto focus wins over the focus stored in the memory
                    m_TargetFocus = null;
                    m_FocusDiopters += (target - m_FocusDiopters) * (1 - Math.Exp(-dt / AutoFocusTimeConstant));
                    if (m_OnePushRunning && Math.Abs(target - m_FocusDiopters) < 0.0005)
                        m_OnePushRunning = false;
                }
                else if (m_TargetFocus.HasValue)
                {
                    m_FocusDiopters = Approach(m_FocusDiopters, m_TargetFocus.Value, RecallFocusSpeed, dt);
                    if (m_TargetFocus == m_FocusDiopters) m_TargetFocus = null;
                }
                else if (m_FocusVelocity != 0)
                {
                    m_FocusDiopters = Math.Clamp(m_FocusDiopters + m_FocusVelocity * dt, MinFocusDiopters, MaxFocusDiopters);
                }
            }
        }

        public VirtualCameraState GetState()
        {
            lock (m_Sync)
            {
                double magnification = Math.Pow(MaxMagnification, m_Zoom);
                double fov = 2 * RadToDeg(Math.Atan(Math.Tan(DegToRad(WideFieldOfView / 2)) / magnification));
                double yaw = DegToRad(MountYaw + m_Pan);
                double pitch = DegToRad(MountTilt + m_Tilt);
                double subjectDiopters = Math.Clamp(1.0 / m_SubjectDistance, MinFocusDiopters, MaxFocusDiopters);

                return new VirtualCameraState
                {
                    Name = Name,
                    Pan = m_Pan,
                    Tilt = m_Tilt,
                    Zoom = m_Zoom,
                    Magnification = magnification,
                    FieldOfView = fov,
                    FocusDistance = 1.0 / m_FocusDiopters,
                    SubjectDistance = m_SubjectDistance,
                    Defocus = Math.Abs(m_FocusDiopters - subjectDiopters) * magnification,
                    FocusMode = m_FocusMode,
                    TallyRed = m_TallyRed,
                    TallyGreen = m_TallyGreen,
                    IsMoving = IsRecalling || m_PanVelocity != 0 || m_TiltVelocity != 0 || m_ZoomVelocity != 0,
                    IsRecallingPreset = IsRecalling,
                    Position = MountPosition,
                    Yaw = MountYaw + m_Pan,
                    LookDirection = new Vec3(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch)),
                    UpDirection = new Vec3(-Math.Sin(yaw) * Math.Sin(pitch), Math.Cos(pitch), Math.Cos(yaw) * Math.Sin(pitch)),
                };
            }
        }

        private bool IsRecalling => m_TargetPan.HasValue || m_TargetTilt.HasValue || m_TargetZoom.HasValue;

        /// <summary>Zoom speed in zoom units (0..1) per second. 0 → ~25 s for the full range, 15 → ~2 s.</summary>
        public static double ZoomRate(int speed) => 0.04 + Math.Clamp(speed, 0, MaxZoomSpeed) * 0.03;

        private static double Approach(double current, double target, double maxSpeed, double dt)
        {
            double delta = target - current;
            if (delta == 0)
                return target;
            // full speed far from the target, then slows down to arrive smoothly
            double speed = Math.Min(maxSpeed, Math.Abs(delta) * 4 + maxSpeed * 0.02);
            double step = speed * dt;
            return Math.Abs(delta) <= step ? target : current + Math.Sign(delta) * step;
        }

        private static double DegToRad(double deg) => deg * Math.PI / 180.0;
        private static double RadToDeg(double rad) => rad * 180.0 / Math.PI;
    }
}
