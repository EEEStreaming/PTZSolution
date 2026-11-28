using NUnit.Framework;
using PTZPadController.Simulation;
using System;

namespace UnitTestPTZPadController.Simulation
{
    public class VirtualPtzCameraUnitTest
    {
        private VirtualPtzCamera m_Camera;

        [SetUp]
        public void Setup()
        {
            m_Camera = new VirtualPtzCamera("CAM", new Vec3(0, 2, 9), 0, 0);
        }

        private void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.01)
                m_Camera.Update(0.01);
        }

        [Test]
        public void PanTiltDriveFollowsViscaSpeed()
        {
            m_Camera.DrivePanTilt(1, -1, 0x0C, 0x04);
            Run(1.0);
            m_Camera.StopPanTilt();
            Run(1.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(0x0C * VirtualPtzCamera.PanDegreesPerSpeedStep, s.Pan, 0.01);
            Assert.AreEqual(-0x04 * VirtualPtzCamera.TiltDegreesPerSpeedStep, s.Tilt, 0.01);
            Assert.IsFalse(s.IsMoving);
        }

        [Test]
        public void PanTiltStopsAtMechanicalLimits()
        {
            m_Camera.DrivePanTilt(1, 1, VirtualPtzCamera.MaxPanSpeed, VirtualPtzCamera.MaxTiltSpeed);
            Run(10.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(VirtualPtzCamera.PanMax, s.Pan);
            Assert.AreEqual(VirtualPtzCamera.TiltMax, s.Tilt);
        }

        [Test]
        public void ZoomChangesFieldOfViewFromWideToTele()
        {
            Assert.AreEqual(VirtualPtzCamera.WideFieldOfView, m_Camera.GetState().FieldOfView, 1e-6);

            m_Camera.DriveZoom(1, VirtualPtzCamera.MaxZoomSpeed);
            Run(5.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(1.0, s.Zoom, 1e-9);
            Assert.AreEqual(VirtualPtzCamera.MaxMagnification, s.Magnification, 1e-6);
            Assert.AreEqual(3.31, s.FieldOfView, 0.01);
        }

        [Test]
        public void PresetRecallMovesBackToTheStoredPosition()
        {
            m_Camera.SetPosition(25, -5, 0.4);
            m_Camera.SetPreset(3);
            m_Camera.SetPosition(-60, 20, 0.1);

            Assert.IsTrue(m_Camera.RecallPreset(3));
            Assert.IsTrue(m_Camera.GetState().IsRecallingPreset);
            Run(5.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(25, s.Pan, 1e-6);
            Assert.AreEqual(-5, s.Tilt, 1e-6);
            Assert.AreEqual(0.4, s.Zoom, 1e-6);
            Assert.IsFalse(s.IsRecallingPreset);
        }

        [Test]
        public void RecallOfAnUnknownPresetDoesNothing()
        {
            m_Camera.SetPosition(10, 0, 0);

            Assert.IsFalse(m_Camera.RecallPreset(7));
            Run(1.0);
            Assert.AreEqual(10, m_Camera.GetState().Pan, 1e-9);
        }

        [Test]
        public void ZoomCommandDuringHomeOnlyCancelsTheZoomAxis()
        {
            m_Camera.SetPosition(40, 10, 0.5);
            m_Camera.Home();
            m_Camera.DriveZoom(-1, VirtualPtzCamera.MaxZoomSpeed);
            Run(3.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(0, s.Pan, 1e-6, "pan must still reach home");
            Assert.AreEqual(0, s.Tilt, 1e-6, "tilt must still reach home");
            Assert.AreEqual(0, s.Zoom, 1e-9, "zoom is driven to wide");
        }

        [Test]
        public void PresetsChangedIsRaisedOnSetAndReset()
        {
            int raised = 0;
            m_Camera.PresetsChanged += (s, e) => raised++;

            m_Camera.SetPreset(1);
            m_Camera.ResetPreset(1);
            m_Camera.ResetPreset(1);

            Assert.AreEqual(2, raised);
            Assert.IsEmpty(m_Camera.GetPresets());
        }

        [Test]
        public void AutoFocusFollowsTheSubject()
        {
            m_Camera.ReportSubjectDistance(4.0);
            Run(2.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(4.0, s.FocusDistance, 0.01);
            Assert.Less(s.Defocus, 0.001);
        }

        [Test]
        public void ManualFocusStaysAndBlursWhenTheSubjectChanges()
        {
            m_Camera.ReportSubjectDistance(4.0);
            Run(2.0);
            m_Camera.SetFocusMode(VirtualFocusMode.Manual);
            m_Camera.ReportSubjectDistance(12.0);
            Run(2.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(4.0, s.FocusDistance, 0.01);
            Assert.Greater(s.Defocus, 0.1);
        }

        [Test]
        public void OnePushFocusesOnceThenKeepsTheFocus()
        {
            m_Camera.SetFocusMode(VirtualFocusMode.OnePush);
            m_Camera.ReportSubjectDistance(5.0);
            Run(1.0);
            Assert.AreNotEqual(5.0, m_Camera.GetState().FocusDistance, "no focus without trigger");

            m_Camera.TriggerOnePushFocus();
            Run(2.0);
            Assert.AreEqual(5.0, m_Camera.GetState().FocusDistance, 0.05);

            m_Camera.ReportSubjectDistance(20.0);
            Run(2.0);
            Assert.AreEqual(5.0, m_Camera.GetState().FocusDistance, 0.05, "focus kept after the one push");
        }

        [Test]
        public void NudgeFocusSwitchesToManual()
        {
            m_Camera.NudgeFocus(0.5);

            Assert.AreEqual(VirtualFocusMode.Manual, m_Camera.GetState().FocusMode);
        }

        [Test]
        public void TallyRedWinsOverGreen()
        {
            m_Camera.SetTally(true, true);

            var s = m_Camera.GetState();
            Assert.IsTrue(s.TallyRed);
            Assert.IsFalse(s.TallyGreen);
        }

        [Test]
        public void LookDirectionFollowsMountAndPan()
        {
            var camera = new VirtualPtzCamera("LEFT", new Vec3(-4.5, 2, 9), 20, -4);
            camera.SetPosition(10, 4, 0);

            var s = camera.GetState();
            Assert.AreEqual(30, s.Yaw, 1e-9);
            Assert.AreEqual(Math.Sin(30 * Math.PI / 180), s.LookDirection.X, 1e-9);
            Assert.AreEqual(0, s.LookDirection.Y, 1e-9, "mount tilt -4 + tilt 4 = horizontal");
            Assert.Less(s.LookDirection.Z, 0, "looking at the stage");
        }

        [Test]
        public void CamerasAreSideBySideAtTheSameHeight()
        {
            var left = VirtualStudio.CreateCamera("1", 0, 3);
            var middle = VirtualStudio.CreateCamera("2", 1, 3);
            var right = VirtualStudio.CreateCamera("3", 2, 3);

            Assert.Less(left.MountPosition.X, middle.MountPosition.X);
            Assert.Less(middle.MountPosition.X, right.MountPosition.X);
            Assert.AreEqual(left.MountPosition.Y, middle.MountPosition.Y);
            Assert.AreEqual(middle.MountPosition.Y, right.MountPosition.Y);
            Assert.AreEqual(0, middle.MountYaw, 1e-9);
            Assert.AreEqual(-left.MountYaw, right.MountYaw, 1e-9);
            Assert.Greater(left.MountYaw, 0, "the left camera is turned towards the center of the stage");
        }
    }
}
