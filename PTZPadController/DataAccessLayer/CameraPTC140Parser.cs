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

        #region CompletionMessage and Gets
        private ECameraFocusMode? m_FocusMode;

        /// <summary>
        /// Focus mode of the camera: set when a focus mode command is sent, then confirmed (or corrected)
        /// by the answer to the focus mode inquiry. Null until known.
        /// </summary>
        public ECameraFocusMode? FocusMode
        {
            get => m_FocusMode;
            private set
            {
                if (m_FocusMode == value)
                    return;
                m_FocusMode = value;
                NotifyPropertyChanged(nameof(FocusMode));
            }
        }

        private int? m_ZoomPosition;

        /// <summary>Last zoom position answered by the camera (0 = wide), null until the first answer.</summary>
        public int? ZoomPosition
        {
            get => m_ZoomPosition;
            private set
            {
                if (m_ZoomPosition == value)
                    return;
                m_ZoomPosition = value;
                NotifyPropertyChanged(nameof(ZoomPosition));
            }
        }

        private int? m_FocusPosition;

        /// <summary>
        /// Focus position: set when a Focus Direct is sent, then replaced by the answer to the focus position inquiry.
        /// Null until known.
        /// </summary>
        public int? FocusPosition
        {
            get => m_FocusPosition;
            private set
            {
                if (m_FocusPosition == value)
                    return;
                m_FocusPosition = value;
                NotifyPropertyChanged(nameof(FocusPosition));
            }
        }

        /// <summary>The zoom and focus position inquiries have the same 4-nibble answer: the pending ones tell them apart.</summary>
        private enum PositionInquiry { Zoom, Focus }

        /// <summary>
        /// Position inquiries sent and not answered yet, oldest first. The camera answers in order on the socket.
        /// An inquiry not answered within <see cref="PositionInquiryTimeout"/> (refused, lost) is dropped, so that a
        /// missing answer does not shift all the next ones.
        /// </summary>
        private readonly Queue<(PositionInquiry Kind, DateTime SentUtc)> m_PendingPositionInquiries = new Queue<(PositionInquiry, DateTime)>();
        private readonly object m_InquiryLock = new object();

        public static TimeSpan PositionInquiryTimeout { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>Kind of the oldest pending position inquiry: a 4-nibble answer without pending inquiry is a zoom position.</summary>
        private PositionInquiry TakePendingPositionInquiry()
        {
            var now = DateTime.UtcNow;
            lock (m_InquiryLock)
            {
                while (m_PendingPositionInquiries.Count > 0)
                {
                    var pending = m_PendingPositionInquiries.Dequeue();
                    if (now - pending.SentUtc <= PositionInquiryTimeout)
                        return pending.Kind;
                }
            }
            return PositionInquiry.Zoom;
        }

        public void CompletionMessage(string message)
        {
            var kind = ClassifyReply(message);
            if (kind == CameraReplyKind.Other && TryParsePosition(message, out var position))
            {
                if (TakePendingPositionInquiry() == PositionInquiry.Focus)
                {
                    PTZLogger.Log.Info("CompletionMessage {0} focus position {1:X4}h", CameraName, position);
                    FocusPosition = position;
                }
                else
                {
                    // Inquiry answers can be frequent (zoom tracking): not worth an Info line each.
                    PTZLogger.Log.Debug("CompletionMessage {0} zoom position {1}", CameraName, position);
                    ZoomPosition = position;
                }
                return;
            }
            if (kind == CameraReplyKind.Other && TryParseFocusMode(message, out var focusMode))
            {
                PTZLogger.Log.Info("CompletionMessage {0} focus mode {1}", CameraName, focusMode);
                FocusMode = focusMode;
                return;
            }

            PTZLogger.Log.Info("CompletionMessage {0} Message received {1}", CameraName, message);
            switch (kind)
            {
                case CameraReplyKind.Ok:
                    PTZLogger.Log.Debug("CompletionMessage {0} Message ok", CameraName);
                    break;
                case CameraReplyKind.Other:
                    PTZLogger.Log.Debug("CompletionMessage {0} message not handled: {1}", CameraName, message);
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

        /// <summary>Parses the hex bytes "00-LL-90-50-..." of a reply received from the socket. Null if malformed.</summary>
        private static byte[] ParseReplyBytes(string message)
        {
            try
            {
                return message.Split('-').Select(h => Convert.ToByte(h, 16)).ToArray();
            }
            catch (Exception ex) when (ex is FormatException || ex is OverflowException || ex is ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Answer to a position inquiry: zoom (81 09 04 47 FF) or focus (81 09 04 48 FF), both 90 50 0p 0q 0r 0s FF,
        /// position pqrs. The pending inquiries tell which one it answers.
        /// </summary>
        public static bool TryParsePosition(string message, out int position)
        {
            position = 0;
            var bytes = ParseReplyBytes(message);
            if (bytes == null || bytes.Length != 9 || bytes[0] != 0x00 || bytes[1] != 0x09
                || bytes[2] != 0x90 || bytes[3] != 0x50 || bytes[8] != 0xFF)
                return false;

            for (int i = 4; i < 8; i++)
            {
                if (bytes[i] > 0x0F)
                    return false;
                position = (position << 4) | bytes[i];
            }
            return true;
        }

        /// <summary>
        /// Answer to the focus mode inquiry (81 09 04 38 FF): 90 50 mm FF, mm = 02 auto, 03 manual, 04 one push.
        /// Only the focus mode is inquired with a 1-byte answer.
        /// </summary>
        public static bool TryParseFocusMode(string message, out ECameraFocusMode mode)
        {
            mode = ECameraFocusMode.Auto;
            var bytes = ParseReplyBytes(message);
            if (bytes == null || bytes.Length != 6 || bytes[0] != 0x00 || bytes[2] != 0x90 || bytes[3] != 0x50 || bytes[5] != 0xFF)
                return false;

            switch (bytes[4])
            {
                case 0x02: mode = ECameraFocusMode.Auto; return true;
                case 0x03: mode = ECameraFocusMode.Manual; return true;
                case 0x04: mode = ECameraFocusMode.OnePush; return true;
                default: return false;
            }
        }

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
            lock (m_InquiryLock)
                m_PendingPositionInquiries.Clear();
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
        /// Nothing is sent when the camera is not connected (returns false). The socket logs the bytes at the Debug level.
        /// </summary>
        private bool Send(params byte[] command)
        {
            if (m_SocketClient == null || !m_SocketClient.Connected)
                return false;

            var frame = new byte[command.Length + 2];
            frame[0] = 0x00;
            frame[1] = (byte)frame.Length;
            command.CopyTo(frame, 2);
            // The pad thread, the UI thread and the zoom position tracking send to the same socket.
            lock (m_SendLock)
                m_SocketClient.SendData(frame);
            return true;
        }

        private readonly object m_SendLock = new object();

        /// <summary>Sends a position inquiry and remembers it, in the order of the socket, to read its answer.</summary>
        private void SendPositionInquiry(PositionInquiry kind, byte item)
        {
            lock (m_SendLock)
            {
                if (m_SocketClient == null || !m_SocketClient.Connected)
                    return;
                lock (m_InquiryLock)
                    m_PendingPositionInquiries.Enqueue((kind, DateTime.UtcNow));
                Send(0x81, 0x09, 0x04, item, 0xFF);
            }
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

        /// <summary>Asks the zoom position: the answer updates <see cref="ZoomPosition"/>.</summary>
        public void InquireZoomPosition() => SendPositionInquiry(PositionInquiry.Zoom, 0x47);
        #endregion

        #region Focus
        private const byte FocusAuto = 0x02, FocusManual = 0x03, FocusOnePush = 0x04;

        private void SetFocusMode(byte mode, ECameraFocusMode focusMode, [CallerMemberName] string command = "")
        {
            PTZLogger.Log.Info("{0}()", command);
            if (Send(0x81, 0x01, 0x04, 0x38, mode, 0xFF))
                FocusMode = focusMode;
        }

        public void FocusModeAuto() => SetFocusMode(FocusAuto, ECameraFocusMode.Auto);

        public void FocusModeManual() => SetFocusMode(FocusManual, ECameraFocusMode.Manual);

        public void FocusModeOnePush() => SetFocusMode(FocusOnePush, ECameraFocusMode.OnePush);

        public void FocusOnePushTrigger()
        {
            PTZLogger.Log.Info("FocusOnePushTrigger()");
            Send(0x81, 0x01, 0x04, 0x18, 0x01, 0xFF);
        }

        /// <summary>Asks the focus mode: the answer updates <see cref="FocusMode"/>.</summary>
        public void InquireFocusMode() => Send(0x81, 0x09, 0x04, 0x38, 0xFF);

        /// <summary>
        /// Focus Direct: 81 01 04 48 0p 0q 0r 0s FF, position pqrs (clamped to 0..FFFFh).
        /// The camera only applies it in manual focus.
        /// </summary>
        public void SetFocusPosition(int position)
        {
            int p = Math.Clamp(position, 0, FocusRange.MaxPosition);
            PTZLogger.Log.Info("SetFocusPosition({0:X4}h)", p);
            if (Send(0x81, 0x01, 0x04, 0x48, (byte)((p >> 12) & 0x0F), (byte)((p >> 8) & 0x0F), (byte)((p >> 4) & 0x0F), (byte)(p & 0x0F), 0xFF))
                FocusPosition = p;
        }

        /// <summary>Asks the focus position: the answer updates <see cref="FocusPosition"/>.</summary>
        public void InquireFocusPosition() => SendPositionInquiry(PositionInquiry.Focus, 0x48);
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
