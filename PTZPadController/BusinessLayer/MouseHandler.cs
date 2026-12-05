using System;

namespace PTZPadController.BusinessLayer
{
    /// <summary>
    /// Mouse control of the preview camera (or of the program camera in live tracking, as the pad):
    /// the commands go through <see cref="IPTZManager"/>, whose PanTilt methods are protected against the camera switches.
    /// </summary>
    public class MouseHandler : IMouseHandler
    {
        /// <summary>Offset (pixels) under which the camera does not move.</summary>
        public const double DeadZone = 8;
        /// <summary>Pixels beyond the dead zone for each speed step (1..10).</summary>
        public const double PixelsPerSpeedStep = 15;
        /// <summary>Ctrl: the offset counts for this fraction only.</summary>
        public const double FineFactor = 0.25;
        public const short MaxSpeed = 10;

        private enum LockedAxis { None, X, Y }

        private readonly IPTZManager m_Manager;
        private readonly object m_Sync = new object();
        private LockedAxis m_LockedAxis;
        private PanTiltCommand m_LastCommand;
        private short m_LastSpeed;

        public MouseHandler(IPTZManager manager)
        {
            m_Manager = manager;
        }

        public bool IsActive { get; private set; }

        public void Start()
        {
            lock (m_Sync)
            {
                IsActive = true;
                m_LockedAxis = LockedAxis.None;
                m_LastCommand = PanTiltCommand.PanTitleStop;
                m_LastSpeed = 0;
            }
        }

        public void Move(double offsetX, double offsetY, bool lockAxis, bool fine)
        {
            lock (m_Sync)
            {
                if (!IsActive)
                    return;

                if (lockAxis)
                {
                    if (m_LockedAxis == LockedAxis.None && Math.Max(Math.Abs(offsetX), Math.Abs(offsetY)) > DeadZone)
                        m_LockedAxis = Math.Abs(offsetX) >= Math.Abs(offsetY) ? LockedAxis.X : LockedAxis.Y;
                }
                else
                {
                    m_LockedAxis = LockedAxis.None;
                }

                if (m_LockedAxis == LockedAxis.X)
                    offsetY = 0;
                else if (m_LockedAxis == LockedAxis.Y)
                    offsetX = 0;

                var (command, speed) = Convert(offsetX, offsetY, fine);
                if (command == m_LastCommand && speed == m_LastSpeed)
                    return;

                m_LastCommand = command;
                m_LastSpeed = speed;
                Send(command, speed);
            }
        }

        public void Stop()
        {
            lock (m_Sync)
            {
                if (!IsActive)
                    return;
                IsActive = false;
                m_LastCommand = PanTiltCommand.PanTitleStop;
                m_LastSpeed = 0;
                m_Manager.CameraPanTiltStop();
            }
        }

        /// <summary>
        /// Direction (8 sectors of 45°, as the joystick) and speed (1..10) for an offset in screen pixels (Y down).
        /// In the dead zone: <see cref="PanTiltCommand.PanTitleStop"/> and 0.
        /// </summary>
        public static (PanTiltCommand command, short speed) Convert(double offsetX, double offsetY, bool fine)
        {
            double factor = fine ? FineFactor : 1.0;
            double distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY) * factor;
            if (distance <= DeadZone)
                return (PanTiltCommand.PanTitleStop, 0);

            short speed = (short)Math.Clamp(Math.Ceiling((distance - DeadZone) / PixelsPerSpeedStep), 1, MaxSpeed);

            // Angle from the right, counterclockwise on screen (up is positive).
            double angle = Math.Atan2(-offsetY, offsetX) * 180.0 / Math.PI;
            int sector = (int)Math.Round(angle / 45.0);
            var command = sector switch
            {
                0 => PanTiltCommand.PanTiltRight,
                1 => PanTiltCommand.PanTiltUpRight,
                2 => PanTiltCommand.PanTiltUp,
                3 => PanTiltCommand.PanTiltUpLeft,
                4 or -4 => PanTiltCommand.PanTiltLeft,
                -3 => PanTiltCommand.PanTiltDownLeft,
                -2 => PanTiltCommand.PanTiltDown,
                _ => PanTiltCommand.PanTiltDownRight, // -1
            };
            return (command, speed);
        }

        private void Send(PanTiltCommand command, short speed)
        {
            switch (command)
            {
                case PanTiltCommand.PanTiltUp: m_Manager.CameraPanTiltUp(speed); break;
                case PanTiltCommand.PanTiltDown: m_Manager.CameraPanTiltDown(speed); break;
                case PanTiltCommand.PanTiltLeft: m_Manager.CameraPanTiltLeft(speed); break;
                case PanTiltCommand.PanTiltRight: m_Manager.CameraPanTiltRight(speed); break;
                case PanTiltCommand.PanTiltUpLeft: m_Manager.CameraPanTiltUpLeft(speed); break;
                case PanTiltCommand.PanTiltUpRight: m_Manager.CameraPanTiltUpRight(speed); break;
                case PanTiltCommand.PanTiltDownLeft: m_Manager.CameraPanTiltDownLeft(speed); break;
                case PanTiltCommand.PanTiltDownRight: m_Manager.CameraPanTiltDownRight(speed); break;
                default: m_Manager.CameraPanTiltStop(); break;
            }
        }
    }
}
