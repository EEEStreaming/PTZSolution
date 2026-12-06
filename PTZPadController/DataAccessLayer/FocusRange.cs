using System;

namespace PTZPadController.DataAccessLayer
{
    /// <summary>
    /// Focus positions of a camera for the farthest and the nearest focus (VISCA Focus Direct 81 01 04 48 0p 0q 0r 0s FF),
    /// and the conversion from/to the 0..100 value of the manual focus slider (0 = Far, 100 = Near).
    /// The range depends on the lens: it can be set for each camera (FocusPositionFar, FocusPositionNear in Configuration.json).
    /// </summary>
    public readonly struct FocusRange
    {
        /// <summary>Usual VISCA focus position at infinity (Sony blocks: 1000h far .. F000h near).</summary>
        public const int DefaultFar = 0x1000;
        /// <summary>Usual VISCA focus position at the nearest focus.</summary>
        public const int DefaultNear = 0xF000;
        /// <summary>A position is sent as 4 nibbles.</summary>
        public const int MaxPosition = 0xFFFF;

        public int Far { get; }
        public int Near { get; }

        public FocusRange(int far, int near)
        {
            Far = Math.Clamp(far, 0, MaxPosition);
            Near = Math.Clamp(near, 0, MaxPosition);
        }

        public static FocusRange Default => new FocusRange(DefaultFar, DefaultNear);

        /// <summary>Range of a camera of the configuration: a missing value takes the default.</summary>
        public static FocusRange FromConfiguration(CameraConnexionModel camera)
            => new FocusRange(camera?.FocusPositionFar ?? DefaultFar, camera?.FocusPositionNear ?? DefaultNear);

        /// <summary>Focus position for a slider value (0 = Far, 100 = Near). Works with Far above or below Near.</summary>
        public int ToPosition(double percent)
        {
            double ratio = Math.Clamp(percent, 0.0, 100.0) / 100.0;
            return (int)Math.Round(Far + (Near - Far) * ratio, MidpointRounding.AwayFromZero);
        }

        /// <summary>Slider value (0 = Far, 100 = Near) for a focus position; positions out of the range are clamped.</summary>
        public double ToPercent(int position)
        {
            if (Near == Far)
                return 0.0;
            return Math.Clamp((position - Far) * 100.0 / (Near - Far), 0.0, 100.0);
        }

        public override string ToString() => $"{Far:X4}h..{Near:X4}h";
    }
}
