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

        public const short DefaultLiveZoomFactorPercent = 200;
        public const short DefaultLiveZoomMin = 3;

        public const short MaxSpeed = 10;

        public short LiveZoomFactorPercent { get; set; } = DefaultLiveZoomFactorPercent;

        public short LiveZoomMin { get; set; } = DefaultLiveZoomMin;

        public static SpeedSettings FromConfiguration(IDictionary<string, short> camSpeed)
        {
            var settings = new SpeedSettings();
            if (camSpeed == null)
                return settings;

            if (camSpeed.TryGetValue(LiveZoomFactorPercentKey, out var factor))
                settings.LiveZoomFactorPercent = Math.Max((short)0, factor);
            if (camSpeed.TryGetValue(LiveZoomMinKey, out var min))
                settings.LiveZoomMin = Math.Clamp(min, (short)0, MaxSpeed);
            return settings;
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
