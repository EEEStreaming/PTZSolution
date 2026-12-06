using System.ComponentModel;

namespace PTZPadController.DataAccessLayer
{


    public interface ICameraParser : ICameraParserModel
    {
        void Connect();
        void Disconnect();
        void Tally(bool ledRed, bool ledGreen);

        public void PanTiltUp(short moveSpeed);
        public void PanTiltDown(short moveSpeed);
        public void PanTiltLeft(short moveSpeed);
        public void PanTiltRight(short moveSpeed);
        public void PanTiltUpLeft(short moveSpeed);
        public void PanTiltUpRight(short moveSpeed);
        public void PanTiltDownLeft(short moveSpeed);
        public void PanTiltDownRight(short moveSpeed);
        public void PanTiltStop();
        public void PanTiltHome();
        public void ZoomStop();
        public void ZoomTele();
        public void ZoomWide();
        public void ZoomTele(short zoomSpeed);
        public void ZoomWide(short zoomSpeed);
        public void InquireZoomPosition();
        public void CameraMemoryReset(short memory);
        public void CameraMemorySet(short memory);
        public void CameraMemoryRecall(short memory);

        // Focus
        public void FocusModeAuto();
        public void FocusModeManual();
        public void FocusModeOnePush();
        public void FocusOnePushTrigger();
        public void InquireFocusMode();
        /// <summary>Focus Direct: moves the focus to a position (manual focus only).</summary>
        public void SetFocusPosition(int position);
        public void InquireFocusPosition();
    }

    public interface ICameraParserModel : INotifyPropertyChanged
    {
        public string CameraName { get; }
        public bool Connected { get; }
        /// <summary>Last zoom position answered by the camera (0 = wide), null when unknown.</summary>
        public int? ZoomPosition { get; }
        /// <summary>Focus mode of the camera, null when unknown.</summary>
        public ECameraFocusMode? FocusMode { get; }
        /// <summary>Last focus position sent to or answered by the camera, null when unknown.</summary>
        public int? FocusPosition { get; }
    }
}