using System;
using System.Collections.Generic;

namespace PTZPadController.BusinessLayer
{
    /// <summary>
    /// Speed settings of the "CamSpeed" section of Configuration.json used by <see cref="PTZManager"/>.
    /// A missing key takes its default value, so an older configuration file keeps working.
    /// </summary>
    public class SpeedSettings
    {
        /// <summary>Zoom speed in live tracking = sensitivity x this factor / 100 (200 = twice the pan/tilt speed).</summary>
        public const string LiveZoomFactorPercentKey = "LiveZoomFactorPercent";
        /// <summary>Lowest zoom speed (0..10) in live tracking, whatever the sensitivity.</summary>
        public const string LiveZoomMinKey = "LiveZoomMin";

        /// <summary>1: the pan/tilt slows down when the camera is zoomed in, 0: same speed whatever the zoom.</summary>
        public const string PanTiltZoomCompensationKey = "PanTiltZoomCompensation";
        /// <summary>Pan/tilt speed at full tele, in percent of the requested speed (100 at full wide).</summary>
        public const string PanTiltAtFullTelePercentKey = "PanTiltAtFullTelePercent";
        /// <summary>Zoom position answered by the camera at full tele (0 is full wide).</summary>
        public const string ZoomPositionMaxKey = "ZoomPositionMax";
        /// <summary>1: the vertical axis of the joystick is inverted at the start and when the profile is chosen, 0: normal.</summary>
        public const string InverseYAxisKey = "InverseYAxis";

        public const short DefaultLiveZoomFactorPercent = 200;
        public const short DefaultLiveZoomMin = 3;
        public const short DefaultPanTiltAtFullTelePercent = 20;
        /// <summary>Usual full tele position of the VISCA zoom blocks (0x4000).</summary>
        public const short DefaultZoomPositionMax = 0x4000;

        public const short MaxSpeed = 10;

        public short LiveZoomFactorPercent { get; set; } = DefaultLiveZoomFactorPercent;

        public short LiveZoomMin { get; set; } = DefaultLiveZoomMin;

        /// <summary>Off when the key is missing: an existing configuration keeps the same behavior.</summary>
        public bool PanTiltZoomCompensation { get; set; }

        public short PanTiltAtFullTelePercent { get; set; } = DefaultPanTiltAtFullTelePercent;

        public short ZoomPositionMax { get; set; } = DefaultZoomPositionMax;

        /// <summary>Vertical axis of the joystick inverted at the start. Off when the key is missing.</summary>
        public bool InverseYAxis { get; set; }

        public static SpeedSettings FromConfiguration(IDictionary<string, short> camSpeed)
        {
            var settings = new SpeedSettings();
            if (camSpeed == null)
                return settings;

            if (camSpeed.TryGetValue(LiveZoomFactorPercentKey, out var factor))
                settings.LiveZoomFactorPercent = Math.Max((short)0, factor);
            if (camSpeed.TryGetValue(LiveZoomMinKey, out var min))
                settings.LiveZoomMin = Math.Clamp(min, (short)0, MaxSpeed);
            if (camSpeed.TryGetValue(PanTiltZoomCompensationKey, out var compensation))
                settings.PanTiltZoomCompensation = compensation != 0;
            if (camSpeed.TryGetValue(PanTiltAtFullTelePercentKey, out var tele))
                settings.PanTiltAtFullTelePercent = Math.Clamp(tele, (short)1, (short)100);
            if (camSpeed.TryGetValue(ZoomPositionMaxKey, out var zoomMax) && zoomMax > 0)
                settings.ZoomPositionMax = zoomMax;
            if (camSpeed.TryGetValue(InverseYAxisKey, out var inverse))
                settings.InverseYAxis = inverse != 0;
            return settings;
        }

        /// <summary>
        /// Pan/tilt speed factor (0..1] for a zoom position: 1 at full wide, PanTiltAtFullTelePercent at full tele.
        /// The magnification of a zoom lens grows roughly exponentially with the zoom position, so the factor is
        /// interpolated geometrically: the apparent speed in the picture stays about the same.
        /// An unknown position (no answer from the camera yet) or a disabled compensation gives 1.
        /// </summary>
        public double PanTiltZoomFactor(int? zoomPosition)
        {
            if (!PanTiltZoomCompensation || !zoomPosition.HasValue)
                return 1.0;

            double ratio = Math.Clamp((double)zoomPosition.Value / ZoomPositionMax, 0.0, 1.0);
            return Math.Pow(PanTiltAtFullTelePercent / 100.0, ratio);
        }

        /// <summary>Pan/tilt speed (0..10) once compensated for the zoom position.</summary>
        public short CompensatePanTiltSpeed(short speed, int? zoomPosition)
        {
            double compensated = Math.Clamp((int)speed, 0, MaxSpeed) * PanTiltZoomFactor(zoomPosition);
            return (short)Math.Round(compensated, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Zoom speed (0..10) sent to the program camera in live tracking, from the sensitivity (0..10).
        /// The zoom motor is slow compared to the pan/tilt: the same sensitivity gives a zoom that feels too slow,
        /// hence a separate factor and a floor.
        /// </summary>
        public short LiveZoomSpeed(short sensitivity)
        {
            double speed = Math.Clamp((int)sensitivity, 0, MaxSpeed) * LiveZoomFactorPercent / 100.0;
            speed = Math.Max(LiveZoomMin, Math.Round(speed, MidpointRounding.AwayFromZero));
            return (short)Math.Clamp(speed, 0, MaxSpeed);
        }
    }
}
