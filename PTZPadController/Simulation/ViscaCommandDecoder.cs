using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;

namespace PTZPadController.Simulation
{
    /// <summary>
    /// Decodes the VISCA packets sent by <see cref="CameraPTC140Parser"/> (framed as <c>00 len 81 ... FF</c>)
    /// and applies them to a <see cref="VirtualPtzCamera"/>. Returns the bytes a real camera would answer.
    /// </summary>
    public static class ViscaCommandDecoder
    {
        /// <summary>ACK + Completion, recognized as "Message ok" by <see cref="CameraPTC140Parser"/>.</summary>
        public static readonly byte[] AckCompletion = { 0x00, 0x08, 0x90, 0x41, 0xFF, 0x90, 0x51, 0xFF };
        public static readonly byte[] SyntaxError = { 0x00, 0x06, 0x90, 0x60, 0x02, 0xFF };
        public static readonly byte[] NotExecutable = { 0x00, 0x06, 0x90, 0x61, 0x41, 0xFF };

        /// <summary>Zoom position answered at full tele (0 at full wide), as the usual VISCA zoom blocks.</summary>
        public const int ZoomPositionMax = 0x4000;

        private const int MinPacketLength = 4;
        private const int MaxPacketLength = 64;

        /// <summary>
        /// Extracts the complete packets from the received bytes. Incomplete data stays in <paramref name="pending"/>,
        /// garbage before a packet start is dropped.
        /// </summary>
        public static List<byte[]> ExtractPackets(List<byte> pending)
        {
            var packets = new List<byte[]>();
            while (pending.Count >= 2)
            {
                int length = pending[1];
                if (pending[0] != 0x00 || length < MinPacketLength || length > MaxPacketLength)
                {
                    pending.RemoveAt(0);
                    continue;
                }
                if (pending.Count < length)
                    break;

                packets.Add(pending.GetRange(0, length).ToArray());
                pending.RemoveRange(0, length);
            }
            return packets;
        }

        /// <summary>Applies one framed packet to the camera and returns the reply.</summary>
        public static byte[] Execute(VirtualPtzCamera camera, byte[] packet)
        {
            if (packet == null || packet.Length < MinPacketLength || packet[0] != 0x00 || packet[1] != packet.Length)
                return SyntaxError;

            var c = new ReadOnlySpan<byte>(packet, 2, packet.Length - 2);
            if (c[0] != 0x81 || c[c.Length - 1] != 0xFF)
                return SyntaxError;

            // Pan-tilt drive: 81 01 06 01 VV WW XX YY FF
            if (c.Length == 9 && c[1] == 0x01 && c[2] == 0x06 && c[3] == 0x01)
            {
                int pan = c[6] switch { 0x01 => -1, 0x02 => 1, 0x03 => 0, _ => int.MinValue };
                int tilt = c[7] switch { 0x01 => 1, 0x02 => -1, 0x03 => 0, _ => int.MinValue };
                if (pan == int.MinValue || tilt == int.MinValue)
                    return SyntaxError;

                if (pan == 0 && tilt == 0)
                {
                    camera.StopPanTilt();
                }
                else
                {
                    if (c[4] < 0x01 || c[4] > VirtualPtzCamera.MaxPanSpeed || c[5] < 0x01 || c[5] > VirtualPtzCamera.MaxTiltSpeed)
                        PTZLogger.Log.Debug("Virtual camera {0}: pan/tilt speed {1:X2}/{2:X2} outside of the VISCA range, clamped", camera.Name, c[4], c[5]);
                    camera.DrivePanTilt(pan, tilt, c[4], c[5]);
                }
                return AckCompletion;
            }

            // Home: 81 01 06 04 FF
            if (c.Length == 5 && c[1] == 0x01 && c[2] == 0x06 && c[3] == 0x04)
            {
                camera.Home();
                return AckCompletion;
            }

            // Zoom: 81 01 04 07 pp FF
            if (c.Length == 6 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x07)
            {
                byte p = c[4];
                if (p == 0x00) camera.DriveZoom(0, 0);
                else if (p == 0x02) camera.DriveZoom(1, VirtualPtzCamera.StandardZoomSpeed);
                else if (p == 0x03) camera.DriveZoom(-1, VirtualPtzCamera.StandardZoomSpeed);
                else if ((p & 0xF0) == 0x20) camera.DriveZoom(1, p & 0x0F);
                else if ((p & 0xF0) == 0x30) camera.DriveZoom(-1, p & 0x0F);
                else return SyntaxError;
                return AckCompletion;
            }

            // Focus drive: 81 01 04 08 pp FF
            if (c.Length == 6 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x08)
            {
                byte p = c[4];
                if (p == 0x00) camera.DriveFocus(0, 0);
                else if (p == 0x02) camera.DriveFocus(1, 2);
                else if (p == 0x03) camera.DriveFocus(-1, 2);
                else if ((p & 0xF0) == 0x20) camera.DriveFocus(1, p & 0x0F);
                else if ((p & 0xF0) == 0x30) camera.DriveFocus(-1, p & 0x0F);
                else return SyntaxError;
                return AckCompletion;
            }

            // Focus mode: 81 01 04 38 mm FF (02 auto, 03 manual, 04 one push as sent by CameraPTC140Parser, 10 toggle)
            if (c.Length == 6 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x38)
            {
                switch (c[4])
                {
                    case 0x02: camera.SetFocusMode(VirtualFocusMode.Auto); break;
                    case 0x03: camera.SetFocusMode(VirtualFocusMode.Manual); break;
                    case 0x04: camera.SetFocusMode(VirtualFocusMode.OnePush); break;
                    case 0x10: camera.ToggleAutoManualFocus(); break;
                    default: return SyntaxError;
                }
                return AckCompletion;
            }

            // Focus Direct: 81 01 04 48 0p 0q 0r 0s FF, mapped on the default focus range (Far .. Near)
            if (c.Length == 9 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x48)
            {
                if (c[4] > 0x0F || c[5] > 0x0F || c[6] > 0x0F || c[7] > 0x0F)
                    return SyntaxError;
                int position = (c[4] << 12) | (c[5] << 8) | (c[6] << 4) | c[7];
                camera.SetFocusTarget(FocusPositionToDiopters(position));
                return AckCompletion;
            }

            // One push trigger: 81 01 04 18 01 FF
            if (c.Length == 6 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x18 && c[4] == 0x01)
            {
                camera.TriggerOnePushFocus();
                return AckCompletion;
            }

            // Memory: 81 01 04 3F 0p mm FF (00 reset, 01 set, 02 recall)
            if (c.Length == 7 && c[1] == 0x01 && c[2] == 0x04 && c[3] == 0x3F)
            {
                int memory = c[5];
                switch (c[4])
                {
                    case 0x00:
                        camera.ResetPreset(memory);
                        return AckCompletion;
                    case 0x01:
                        camera.SetPreset(memory);
                        return AckCompletion;
                    case 0x02:
                        if (!camera.RecallPreset(memory))
                            PTZLogger.Log.Info("Virtual camera {0}: memory {1} recalled but never set", camera.Name, memory);
                        return AckCompletion;
                    default:
                        return SyntaxError;
                }
            }

            // Tally (Datavideo): 81 01 7E 01 0A 00 rr gg FF (02 = on, 03 = off)
            if (c.Length == 9 && c[1] == 0x01 && c[2] == 0x7E && c[3] == 0x01 && c[4] == 0x0A && c[5] == 0x00)
            {
                camera.SetTally(c[6] == 0x02, c[7] == 0x02);
                return AckCompletion;
            }

            // Focus mode inquiry: 81 09 04 38 FF -> 90 50 mm FF
            if (c.Length == 5 && c[1] == 0x09 && c[2] == 0x04 && c[3] == 0x38)
            {
                byte mode = camera.GetState().FocusMode switch
                {
                    VirtualFocusMode.Auto => 0x02,
                    VirtualFocusMode.Manual => 0x03,
                    _ => 0x04
                };
                return new byte[] { 0x00, 0x06, 0x90, 0x50, mode, 0xFF };
            }

            // Zoom position inquiry: 81 09 04 47 FF -> 90 50 0p 0q 0r 0s FF
            if (c.Length == 5 && c[1] == 0x09 && c[2] == 0x04 && c[3] == 0x47)
            {
                int position = (int)Math.Round(camera.GetState().Zoom * ZoomPositionMax);
                return new byte[]
                {
                    0x00, 0x09, 0x90, 0x50,
                    (byte)((position >> 12) & 0x0F), (byte)((position >> 8) & 0x0F), (byte)((position >> 4) & 0x0F), (byte)(position & 0x0F),
                    0xFF
                };
            }

            // Focus position inquiry: 81 09 04 48 FF -> 90 50 0p 0q 0r 0s FF
            if (c.Length == 5 && c[1] == 0x09 && c[2] == 0x04 && c[3] == 0x48)
                return PositionAnswer(DioptersToFocusPosition(1.0 / camera.GetState().FocusDistance));

            PTZLogger.Log.Warn("Virtual camera {0}: unknown VISCA command {1}", camera.Name, BitConverter.ToString(packet));
            return SyntaxError;
        }

        private static byte[] PositionAnswer(int position) => new byte[]
        {
            0x00, 0x09, 0x90, 0x50,
            (byte)((position >> 12) & 0x0F), (byte)((position >> 8) & 0x0F), (byte)((position >> 4) & 0x0F), (byte)(position & 0x0F),
            0xFF
        };

        /// <summary>Focus position (default range: Far = 100 m, Near = 0.5 m) to diopters, linear in diopters.</summary>
        public static double FocusPositionToDiopters(int position)
        {
            double ratio = FocusRange.Default.ToPercent(position) / 100.0;
            return VirtualPtzCamera.MinFocusDiopters + ratio * (VirtualPtzCamera.MaxFocusDiopters - VirtualPtzCamera.MinFocusDiopters);
        }

        public static int DioptersToFocusPosition(double diopters)
        {
            double ratio = (diopters - VirtualPtzCamera.MinFocusDiopters) / (VirtualPtzCamera.MaxFocusDiopters - VirtualPtzCamera.MinFocusDiopters);
            return FocusRange.Default.ToPosition(ratio * 100.0);
        }
    }
}
