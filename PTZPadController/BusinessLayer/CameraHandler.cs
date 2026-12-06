using GalaSoft.MvvmLight.Messaging;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PTZPadController.BusinessLayer
{
    public class CameraHandler : ICameraHandler
    {
        private ICameraParser m_CamParser;

        public string CameraName { get { return m_CamParser.CameraName; } }

        public bool PanTileWorking { get; private set; }

        public bool ZoomWorking { get; private set; }

        public ICameraParserModel Parser { get { return m_CamParser; } }

        public int? ZoomPosition { get { return m_CamParser?.ZoomPosition; } }

        public ECameraFocusMode? FocusMode { get { return m_CamParser?.FocusMode; } }

        public int? FocusPosition { get { return m_CamParser?.FocusPosition; } }

        /// <summary>Interval of the zoom position inquiries while the zoom moves.</summary>
        public static TimeSpan ZoomInquiryInterval { get; set; } = TimeSpan.FromMilliseconds(250);
        /// <summary>The zoom keeps moving a little after the stop command.</summary>
        public static TimeSpan ZoomSettleTime { get; set; } = TimeSpan.FromMilliseconds(500);
        /// <summary>Time a preset recall may take to reach its zoom position.</summary>
        public static TimeSpan RecallSettleTime { get; set; } = TimeSpan.FromSeconds(6);

        private readonly object m_ZoomTrackingLock = new object();
        private DateTime m_ZoomTrackingUntil;
        private bool m_ZoomTrackingRunning;

        #region Constructor/Initialisation/Connection
        public CameraHandler()
        {
        }

        public void Initialize(ICameraParser camParser)
        {
            m_CamParser = camParser;
        }

        public Task ConnectTo()
        {
            Task t = Task.Run(() => { m_CamParser.Connect(); });
            return t;
        }
        public bool WaitForConnection()
        {
            while (!m_CamParser.Connected)
            {
                PTZLogger.Log.Info("Camera Handler {0} Sleeping for connexion", m_CamParser.CameraName);
                Thread.Sleep(800);
            }
            // Several inquiries: a camera busy right after the connection (tally, first commands) may refuse or
            // miss one. Answers coming in the same network read are all handled now (ViscaFrameReader).
            TrackZoomPosition(ConnectionInquiryTime);
            _ = InquireFocusModeUntilKnownAsync();
            return m_CamParser.Connected;
        }

        /// <summary>Time during which the zoom position is asked after the connection.</summary>
        public static TimeSpan ConnectionInquiryTime { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>Asks the focus mode after the connection, a few times until the camera answered.</summary>
        private async Task InquireFocusModeUntilKnownAsync()
        {
            try
            {
                for (int i = 0; i < 4 && m_CamParser.FocusMode == null; i++)
                {
                    // Not at the same time as the zoom position inquiry.
                    await Task.Delay(ZoomInquiryInterval + ZoomInquiryInterval / 2).ConfigureAwait(false);
                    m_CamParser.InquireFocusMode();
                }
                // A camera already in manual focus: the slider shows its focus position.
                await Task.Delay(ZoomInquiryInterval).ConfigureAwait(false);
                if (m_CamParser.FocusMode == ECameraFocusMode.Manual)
                    m_CamParser.InquireFocusPosition();
            }
            catch (Exception ex)
            {
                PTZLogger.Log.Error(ex, "Camera Handler {0} focus mode inquiry failed", CameraName);
            }
        }
        #endregion

        #region Zoom position tracking
        /// <summary>
        /// Asks the zoom position to the camera every <see cref="ZoomInquiryInterval"/> while the zoom moves,
        /// and during <paramref name="settle"/> after this call, then once more. Calls extend the running tracking:
        /// only one loop runs per camera. The position is used to slow down the pan/tilt when zoomed in.
        /// </summary>
        private void TrackZoomPosition(TimeSpan settle)
        {
            if (m_CamParser == null)
                return;

            lock (m_ZoomTrackingLock)
            {
                var until = DateTime.UtcNow + settle;
                if (until > m_ZoomTrackingUntil)
                    m_ZoomTrackingUntil = until;
                if (m_ZoomTrackingRunning)
                    return;
                m_ZoomTrackingRunning = true;
            }
            _ = Task.Run(ZoomTrackingLoopAsync);
        }

        private async Task ZoomTrackingLoopAsync()
        {
            try
            {
                while (true)
                {
                    m_CamParser.InquireZoomPosition();
                    lock (m_ZoomTrackingLock)
                    {
                        if (!ZoomWorking && DateTime.UtcNow >= m_ZoomTrackingUntil)
                        {
                            m_ZoomTrackingRunning = false;
                            return;
                        }
                    }
                    await Task.Delay(ZoomInquiryInterval).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                PTZLogger.Log.Error(ex, "Camera Handler {0} zoom position tracking failed", CameraName);
                lock (m_ZoomTrackingLock)
                    m_ZoomTrackingRunning = false;
            }
        }
        #endregion

        #region Commands
        /// <summary>Starts a pan/tilt move and remembers it, so that a camera switch knows it must be stopped.</summary>
        private void StartPanTilt(Action<ICameraParser> move)
        {
            if (m_CamParser != null)
            {
                PanTileWorking = true;
                move(m_CamParser);
            }
        }

        /// <summary>Same as <see cref="StartPanTilt"/> for the zoom.</summary>
        private void StartZoom(Action<ICameraParser> zoom)
        {
            if (m_CamParser != null)
            {
                ZoomWorking = true;
                zoom(m_CamParser);
                TrackZoomPosition(ZoomSettleTime);
            }
        }

        public void PanTiltUp(short moveSpeed) => StartPanTilt(p => p.PanTiltUp(moveSpeed));

        public void PanTiltDown(short moveSpeed) => StartPanTilt(p => p.PanTiltDown(moveSpeed));

        public void PanTiltLeft(short moveSpeed) => StartPanTilt(p => p.PanTiltLeft(moveSpeed));

        public void PanTiltRight(short moveSpeed) => StartPanTilt(p => p.PanTiltRight(moveSpeed));

        public void PanTiltUpLeft(short moveSpeed) => StartPanTilt(p => p.PanTiltUpLeft(moveSpeed));

        public void PanTiltUpRight(short moveSpeed) => StartPanTilt(p => p.PanTiltUpRight(moveSpeed));

        public void PanTiltDownLeft(short moveSpeed) => StartPanTilt(p => p.PanTiltDownLeft(moveSpeed));

        public void PanTiltDownRight(short moveSpeed) => StartPanTilt(p => p.PanTiltDownRight(moveSpeed));

        public void PanTiltStop()
        {
            if (m_CamParser != null)
            {
                m_CamParser.PanTiltStop();
            }
            PanTileWorking = false;
        }
        public void PanTiltHome()
        {
            //TODO, gerer PanTiltWorking (comment s'arrête ?)
            //throw new NotImplementedException();
            //m_CamParser.PanTiltHome();
            //PanTileWorking = true;
        }

        public void ZoomStop()
        {
            if (m_CamParser != null)
            {
                m_CamParser.ZoomStop();
            }
            ZoomWorking = false;
            TrackZoomPosition(ZoomSettleTime);
        }

        public void ZoomTele() => StartZoom(p => p.ZoomTele());

        public void ZoomWide() => StartZoom(p => p.ZoomWide());

        public void ZoomTele(short zoomSpeed) => StartZoom(p => p.ZoomTele(zoomSpeed));

        public void ZoomWide(short zoomSpeed) => StartZoom(p => p.ZoomWide(zoomSpeed));

        public void CameraMemoryReset(short memory)
        {
            //TODO, gerer recall et Set
            throw new NotImplementedException();
            //m_CamParser.CameraMemoryReset(memory);
        }

        public void CameraMemorySet(short memory)
        {
            //TODO, gerer reset et recall
            if (m_CamParser != null)
                m_CamParser.CameraMemorySet(memory);
        }

        public void CameraMemoryRecall(short memory)
        {
            //TODO, gerer PanTiltWorking (comment s'arrête ?)
            if (m_CamParser != null)
            {
                m_CamParser.CameraMemoryRecall(memory);
                TrackZoomPosition(RecallSettleTime);
            }
            //PanTileWorking = true;
        }

        public void Tally(bool ledRed, bool ledGreen)
        {
            if (m_CamParser != null)
                m_CamParser.Tally(ledRed, ledGreen);
        }

        public void FocusModeAuto()
        {
            if (m_CamParser != null)
            {
                m_CamParser.FocusModeAuto();
                // Confirms the mode (or corrects it when the camera refused the command).
                m_CamParser.InquireFocusMode();
            }
        }

        public void FocusModeManual()
        {
            if (m_CamParser != null)
            { 
                m_CamParser.FocusModeManual();
                // Confirms the mode (or corrects it when the camera refused the command).
                m_CamParser.InquireFocusMode();
                // The focus stays where the auto focus left it: the slider starts from there.
                m_CamParser.InquireFocusPosition();
            }
        }

        public void FocusModeOnePush()
        {
            if (m_CamParser != null)
            {
                m_CamParser.FocusModeOnePush();
                m_CamParser.InquireFocusMode();
            }
        }

        public void FocusOnePushTrigger()
        {
            if (m_CamParser != null)
            {
                m_CamParser.FocusOnePushTrigger();
            }
        }

        /// <summary>Shortest time between two Focus Direct commands while the slider is dragged.</summary>
        public static TimeSpan FocusPositionInterval { get; set; } = TimeSpan.FromMilliseconds(80);

        private readonly object m_FocusPositionLock = new object();
        private int? m_PendingFocusPosition;
        private bool m_FocusPositionSending;

        /// <summary>
        /// Moves the focus to a position. Dragging the slider gives many positions: one is sent at most every
        /// <see cref="FocusPositionInterval"/>, always the last one, so the camera is not flooded and ends on the
        /// position where the slider was released.
        /// </summary>
        public void SetFocusPosition(int position)
        {
            if (m_CamParser == null)
                return;
            lock (m_FocusPositionLock)
            {
                m_PendingFocusPosition = position;
                if (m_FocusPositionSending)
                    return;
                m_FocusPositionSending = true;
            }
            _ = Task.Run(FocusPositionLoopAsync);
        }

        private async Task FocusPositionLoopAsync()
        {
            try
            {
                while (true)
                {
                    int position;
                    lock (m_FocusPositionLock)
                    {
                        if (m_PendingFocusPosition == null)
                        {
                            m_FocusPositionSending = false;
                            return;
                        }
                        position = m_PendingFocusPosition.Value;
                        m_PendingFocusPosition = null;
                    }
                    m_CamParser.SetFocusPosition(position);
                    await Task.Delay(FocusPositionInterval).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                PTZLogger.Log.Error(ex, "Camera Handler {0} focus position failed", CameraName);
                lock (m_FocusPositionLock)
                    m_FocusPositionSending = false;
            }
        }


        #endregion

        #region Methods
        public void CompletionMessage()
        {
            //TODO ????
            PTZLogger.Log.Debug("message OK");
        }

        #endregion

    }
}
