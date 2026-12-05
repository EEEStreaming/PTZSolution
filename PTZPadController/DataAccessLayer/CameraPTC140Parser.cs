using GalaSoft.MvvmLight.Messaging;
using PTZPadController.Messages;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace PTZPadController.DataAccessLayer
{
    public enum CameraReplyKind
    {
        /// <summary>ACK and/or completion.</summary>
        Ok,
        SyntaxError,
        BufferFull,
        Canceled,
        NoSocket,
        NotExecutable,
        /// <summary>Another VISCA error code.</summary>
        Error,
        /// <summary>Not a recognized ACK, completion or error (inquiry answer, garbage...).</summary>
        Other
    }

    public class CameraPTC140Parser : ICameraParser, IClientCallback
    {
        private ISocketParser m_SocketClient;

        public event PropertyChangedEventHandler PropertyChanged;

        public bool Connected { get { return (m_SocketClient != null) && (m_SocketClient.Connected); } }

        public string CameraName { get { return m_SocketClient?.SocketName; } }

        protected ECameraFocusMode eFocusMode { get; private set; }


        #region CompletionMessage and Gets
        public void CompletionMessage(string message)
        {
            PTZLogger.Log.Info("CompletionMessage {0} Message reçu {1}", CameraName, message);
            var kind = ClassifyReply(message);
            switch (kind)
            {
                case CameraReplyKind.Ok:
                    PTZLogger.Log.Debug("CompletionMessage {0} Message ok", CameraName);
                    break;
                case CameraReplyKind.Other:
                    PTZLogger.Log.Debug("CompletionMessage {0} message non traité: {1}", CameraName, message);
                    break;
                default:
                    // The camera refused the command (it was not executed): worth seeing in the log.
                    PTZLogger.Log.Warn("CompletionMessage {0} {1}: {2}", CameraName, kind, message);
                    break;
            }
        }

        /// <summary>
        /// Classifies a reply as received from <see cref="SocketAutoConnectParser"/>: "00-LL-90-..." in hex,
        /// LL being the length of the whole message. VISCA replies: 90 4y FF (ACK), 90 5y FF (completion),
        /// 90 6y ee FF (error ee: 02 syntax, 03 buffer full, 04 canceled, 05 no socket, 41 not executable).
        /// </summary>
        public static CameraReplyKind ClassifyReply(string message)
        {
            byte[] bytes;
            try
            {
                bytes = message.Split('-').Select(h => Convert.ToByte(h, 16)).ToArray();
            }
            catch (FormatException)
            {
                return CameraReplyKind.Other;
            }

            if (bytes.Length < 5 || bytes[0] != 0x00 || bytes[2] != 0x90)
                return CameraReplyKind.Other;

            switch (bytes[3] & 0xF0)
            {
                case 0x40:
                case 0x50:
                    return bytes[4] == 0xFF ? CameraReplyKind.Ok : CameraReplyKind.Other;
                case 0x60:
                    if (bytes.Length < 6)
                        return CameraReplyKind.Other;
                    return bytes[4] switch
                    {
                        0x02 => CameraReplyKind.SyntaxError,
                        0x03 => CameraReplyKind.BufferFull,
                        0x04 => CameraReplyKind.Canceled,
                        0x05 => CameraReplyKind.NoSocket,
                        0x41 => CameraReplyKind.NotExecutable,
                        _ => CameraReplyKind.Error,
                    };
                default:
                    return CameraReplyKind.Other;
            }
        }

        //public void FocusMode()
        //{
        //    PTZLogger.Log.Info("FocusMode()");
        //    if (m_SocketClient != null && m_SocketClient.Connected)
        //    {
        //        eFocusMode = ECameraFocusMode.Unknown;
        //        byte[] data = new byte[] { 0x00, 0x08, 0x81, 0x09, 0x04, 0x38, 0xFF };
        //        //PTZLogger.Log.Debug("data:{0}", BitConverter.ToString(data));
        //        m_SocketClient.SendData(data);

        //        PTZLogger.Log.Info("FocusMode() {0} FocusMode:{1}", CameraName, eFocusMode);
        //    }
        //}

        #endregion

        #region Init
        public void Initialize(ISocketParser socket)
        {
            if (m_SocketClient == null || !m_SocketClient.Connected)
            {
                m_SocketClient = socket;
            }
        }

        public void Connect()
        {
            m_SocketClient.Connect();
        }

        public void Disconnect()
        {
            m_SocketClient.Disconnect();
        }
        #endregion

        #region Send
        /// <summary>
        /// Sends a VISCA command (from 0x81 to 0xFF) behind the 2-byte header of the camera: 0x00 and the frame length.
        /// Nothing is sent when the camera is not connected. The socket logs the bytes at the Debug level.
        /// </summary>
        private void Send(params byte[] command)
        {
            if (m_SocketClient == null || !m_SocketClient.Connected)
                return;

            var frame = new byte[command.Length + 2];
            frame[0] = 0x00;
            frame[1] = (byte)frame.Length;
            command.CopyTo(frame, 2);
            m_SocketClient.SendData(frame);
        }
        #endregion

        /// <summary>
        /// Led control
        /// </summary>
        /// <param name="ledRed"></param>
        /// <param name="ledGreen"></param>
        public void Tally(bool ledRed, bool ledGreen)
        {
            //If both true, turn on ledRed
            byte red = (byte) (ledRed ? 0x02 : 0x03);
            byte green = (byte)(ledGreen && !ledRed ? 0x02 : 0x03);

            Send(0x81, 0x01, 0x7E, 0x01, 0x0A, 0x00, red, green, 0xFF);
        }

        #region position
        // VISCA Pan-tiltDrive directions (pan byte, tilt byte).
        private const byte PanLeft = 0x01, PanRight = 0x02, PanStop = 0x03;
        private const byte TiltUp = 0x01, TiltDown = 0x02, TiltStop = 0x03;

        /// <summary>
        /// Pan speed 0x01-0x18, tilt speed 0x01-0x14 (PTC-140 VISCA commands), from a speed of 0..10.
        /// 0x00 is out of range: the camera refuses the move, so the lowest speed is 0x01. Speed 0 happens
        /// when the program camera is moved with the sensitivity axis at its minimum.
        /// </summary>
        public byte ConvertMoveSpeed(short moveSpeed, bool pan)
        {
            double doubleSpeed = moveSpeed > 10 ? 10 : moveSpeed < 0 ? 0 : moveSpeed;
            short max = pan ? (short)0x18 : (short)0x14;

            byte byteSpeed = (byte) (doubleSpeed * max/10.0);
            return Math.Max((byte)0x01, byteSpeed);
        }

        private void PanTiltDrive(short moveSpeed, byte panDirection, byte tiltDirection, [CallerMemberName] string command = "")
        {
            PTZLogger.Log.Info("{0}({1})", command, moveSpeed);
            Send(0x81, 0x01, 0x06, 0x01, ConvertMoveSpeed(moveSpeed, true), ConvertMoveSpeed(moveSpeed, false), panDirection, tiltDirection, 0xFF);
        }

        public void PanTiltUp(short moveSpeed) => PanTiltDrive(moveSpeed, PanStop, TiltUp);

        public void PanTiltDown(short moveSpeed) => PanTiltDrive(moveSpeed, PanStop, TiltDown);

        public void PanTiltLeft(short moveSpeed) => PanTiltDrive(moveSpeed, PanLeft, TiltStop);

        public void PanTiltRight(short moveSpeed) => PanTiltDrive(moveSpeed, PanRight, TiltStop);

        public void PanTiltUpLeft(short moveSpeed) => PanTiltDrive(moveSpeed, PanLeft, TiltUp);

        public void PanTiltUpRight(short moveSpeed) => PanTiltDrive(moveSpeed, PanRight, TiltUp);

        public void PanTiltDownLeft(short moveSpeed) => PanTiltDrive(moveSpeed, PanLeft, TiltDown);

        public void PanTiltDownRight(short moveSpeed) => PanTiltDrive(moveSpeed, PanRight, TiltDown);

        public void PanTiltStop()
        {
            PTZLogger.Log.Info("PanTiltStop()");
            Send(0x81, 0x01, 0x06, 0x01, 0x01, 0x01, PanStop, TiltStop, 0xFF);
        }

        public void PanTiltHome()
        {
            PTZLogger.Log.Info("PanTiltHome()");
            Send(0x81, 0x01, 0x06, 0x04, 0xFF);
        }
        #endregion

        #region Zoom
        private const byte ZoomTeleVariable = 0x20, ZoomWideVariable = 0x30;

        private void Zoom(byte zoom) => Send(0x81, 0x01, 0x04, 0x07, zoom, 0xFF);

        public void ZoomStop()
        {
            PTZLogger.Log.Info("ZoomStop()");
            Zoom(0x00);
        }

        public void ZoomTele()
        {
            PTZLogger.Log.Info("ZoomTele()");
            Zoom(0x02);
        }

        public void ZoomWide()
        {
            PTZLogger.Log.Info("ZoomWide()");
            Zoom(0x03);
        }

        /// <summary>
        /// Variable zoom byte: direction (0x20 tele, 0x30 wide) + speed 0..15 (0x0..0xF), from a speed of 0..10.
        /// The speed is clamped: above 10 it would overflow into the direction nibble (Tele 11 => 0x30, a Wide).
        /// </summary>
        public byte ConvertZoom(short zoomSpeed, short add)
        {
            short clampedSpeed = zoomSpeed > 10 ? (short)10 : zoomSpeed < 0 ? (short)0 : zoomSpeed;

            byte speed = (byte)(clampedSpeed * 15 / 10.0);
            return (byte)(add + speed);
        }

        public void ZoomTele(short zoomSpeed)
        {
            byte speed = ConvertZoom(zoomSpeed, ZoomTeleVariable);
            PTZLogger.Log.Info("ZoomTele({0}) -> {1}", zoomSpeed, speed);
            Zoom(speed);
        }

        public void ZoomWide(short zoomSpeed)
        {
            byte speed = ConvertZoom(zoomSpeed, ZoomWideVariable);
            PTZLogger.Log.Info("ZoomWide({0}) -> {1}", zoomSpeed, speed);
            Zoom(speed);
        }
        #endregion

        #region Focus
        // Disabled: the focus commands are not sent to the camera.
        // FocusModeAuto: 81 01 04 38 02 FF, FocusModeManual: 81 01 04 38 03 FF,
        // FocusModeOnePush: 81 01 04 38 04 FF, FocusOnePushTrigger: 81 01 04 18 01 FF.
        public void FocusModeAuto()
        {
        }

        public void FocusModeManual()
        {
        }

        public void FocusModeOnePush()
        {
        }

        public void FocusOnePushTrigger()
        {
        }
        #endregion

        #region Memory
        private const byte MemoryReset = 0x00, MemorySet = 0x01, MemoryRecall = 0x02;

        private void Memory(byte operation, short memory, [CallerMemberName] string command = "")
        {
            byte byteMemory = (byte)(memory > 15 ? 15 : memory < 0 ? 0 : memory);
            PTZLogger.Log.Info("{0}()", command);
            Send(0x81, 0x01, 0x04, 0x3F, operation, byteMemory, 0xFF);
        }

        public void CameraMemoryReset(short memory) => Memory(MemoryReset, memory);

        public void CameraMemorySet(short memory) => Memory(MemorySet, memory);

        public void CameraMemoryRecall(short memory) => Memory(MemoryRecall, memory);
        #endregion

        protected void NotifyPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
