using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class PanTiltZoomCompensationUnitTest
    {
        private static SpeedSettings Enabled(short telePercent = 20, short zoomMax = 0x4000) => SpeedSettings.FromConfiguration(new Dictionary<string, short>
        {
            [SpeedSettings.PanTiltZoomCompensationKey] = 1,
            [SpeedSettings.PanTiltAtFullTelePercentKey] = telePercent,
            [SpeedSettings.ZoomPositionMaxKey] = zoomMax
        });

        [Test]
        public void DisabledWhenTheKeyIsMissing()
        {
            var settings = SpeedSettings.FromConfiguration(new Dictionary<string, short>());

            Assert.IsFalse(settings.PanTiltZoomCompensation);
            Assert.AreEqual(10, settings.CompensatePanTiltSpeed(10, 0x4000));
        }

        [TestCase(0, 1.0)]
        [TestCase(0x2000, 0.4472)]   // sqrt(0.2): geometric interpolation
        [TestCase(0x4000, 0.2)]
        [TestCase(0x5000, 0.2)]      // beyond the configured max
        [TestCase(-5, 1.0)]
        public void FactorGoesFromFullSpeedAtWideToTheTelePercent(int position, double expected)
        {
            Assert.AreEqual(expected, Enabled().PanTiltZoomFactor(position), 0.0001);
        }

        [Test]
        public void UnknownZoomPositionKeepsTheSpeed()
        {
            Assert.AreEqual(1.0, Enabled().PanTiltZoomFactor(null));
            Assert.AreEqual(7, Enabled().CompensatePanTiltSpeed(7, null));
        }

        [TestCase((short)10, 0, (short)10)]
        [TestCase((short)10, 0x4000, (short)2)]
        [TestCase((short)10, 0x2000, (short)4)]
        [TestCase((short)5, 0x4000, (short)1)]
        [TestCase((short)2, 0x4000, (short)0)]   // the parser sends its lowest speed (0x01) for 0
        [TestCase((short)15, 0, (short)10)]
        public void SpeedIsCompensated(short speed, int position, short expected)
        {
            Assert.AreEqual(expected, Enabled().CompensatePanTiltSpeed(speed, position));
        }

        [Test]
        public void TelePercentIsClampedToAValidRange()
        {
            Assert.AreEqual(1, Enabled(telePercent: 0).PanTiltAtFullTelePercent);
            Assert.AreEqual(100, Enabled(telePercent: 300).PanTiltAtFullTelePercent);
        }

        [Test]
        public void ZoomedPreviewCameraPansSlower()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1, camSpeed: new Dictionary<string, short>
            {
                [SpeedSettings.PanTiltZoomCompensationKey] = 1,
                [SpeedSettings.PanTiltAtFullTelePercentKey] = 20,
                [SpeedSettings.ZoomPositionMaxKey] = 0x4000
            });
            try
            {
                f.Cameras[0].ZoomPosition.Returns(0x4000);
                f.Manager.CameraPanTiltRight(10);
                f.Cameras[0].Received(1).PanTiltRight(2);

                f.Cameras[0].ZoomPosition.Returns(0);
                f.Manager.CameraPanTiltLeft(10);
                f.Cameras[0].Received(1).PanTiltLeft(10);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ZoomedProgramCameraPansSlowerThanTheSensitivity()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1, camSpeed: new Dictionary<string, short>
            {
                [SpeedSettings.PanTiltZoomCompensationKey] = 1,
                [SpeedSettings.PanTiltAtFullTelePercentKey] = 50
            });
            try
            {
                f.Cameras[1].ZoomPosition.Returns(SpeedSettings.DefaultZoomPositionMax);
                f.Manager.CameraSensitivity = 4;
                f.Manager.CameraPanTiltUp(9);

                f.Cameras[1].Received(1).PanTiltUp(2);
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
