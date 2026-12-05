using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class LiveZoomSpeedUnitTest
    {
        [TestCase((short)0, (short)3)]
        [TestCase((short)1, (short)3)]
        [TestCase((short)2, (short)4)]
        [TestCase((short)3, (short)6)]
        [TestCase((short)5, (short)10)]
        [TestCase((short)8, (short)10)]
        [TestCase((short)-1, (short)3)]
        [TestCase((short)42, (short)10)]
        public void DefaultSettingsDoubleTheSensitivityWithAFloor(short sensitivity, short expected)
        {
            Assert.AreEqual(expected, new SpeedSettings().LiveZoomSpeed(sensitivity));
        }

        [TestCase((short)100, (short)0, (short)4, (short)4)]
        [TestCase((short)150, (short)0, (short)3, (short)5)]
        [TestCase((short)300, (short)2, (short)0, (short)2)]
        [TestCase((short)300, (short)2, (short)4, (short)10)]
        public void FactorAndMinimumComeFromTheConfiguration(short factor, short min, short sensitivity, short expected)
        {
            var settings = SpeedSettings.FromConfiguration(new Dictionary<string, short>
            {
                [SpeedSettings.LiveZoomFactorPercentKey] = factor,
                [SpeedSettings.LiveZoomMinKey] = min
            });

            Assert.AreEqual(expected, settings.LiveZoomSpeed(sensitivity));
        }

        [Test]
        public void MissingKeysKeepTheDefaults()
        {
            var settings = SpeedSettings.FromConfiguration(new Dictionary<string, short> { ["PanSpeedLow"] = 2 });

            Assert.AreEqual(SpeedSettings.DefaultLiveZoomFactorPercent, settings.LiveZoomFactorPercent);
            Assert.AreEqual(SpeedSettings.DefaultLiveZoomMin, settings.LiveZoomMin);
        }

        [Test]
        public void OutOfRangeMinimumIsClamped()
        {
            var settings = SpeedSettings.FromConfiguration(new Dictionary<string, short> { [SpeedSettings.LiveZoomMinKey] = 25 });

            Assert.AreEqual(10, settings.LiveZoomMin);
        }

        [Test]
        public void TheProgramCameraZoomsAtTheLiveZoomSpeed()
        {
            // Preview = program: live tracking.
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1, camSpeed: new Dictionary<string, short>
            {
                [SpeedSettings.LiveZoomFactorPercentKey] = 200,
                [SpeedSettings.LiveZoomMinKey] = 3
            });
            try
            {
                f.Manager.CameraSensitivity = 2;
                f.Manager.CameraZoomTele(9);
                f.Manager.CameraZoomWide(9);

                f.Cameras[1].Received(1).ZoomTele(4);
                f.Cameras[1].Received(1).ZoomWide(4);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SavedLiveZoomSpeedIsUsedAtOnceAndWritten()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1, camSpeed: new Dictionary<string, short> { ["PanSpeedLow"] = 2 });
            try
            {
                f.Manager.SaveLiveZoomSpeed(100, 1);
                f.Manager.CameraSensitivity = 3;
                f.Manager.CameraZoomTele(9);

                f.Cameras[1].Received(1).ZoomTele(3);
                var saved = PTZPadController.DataAccessLayer.ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile);
                Assert.AreEqual(100, saved.CamSpeed[SpeedSettings.LiveZoomFactorPercentKey]);
                Assert.AreEqual(1, saved.CamSpeed[SpeedSettings.LiveZoomMinKey]);
                Assert.AreEqual(2, saved.CamSpeed["PanSpeedLow"], "the other speeds are kept");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ThePreviewCameraKeepsTheRequestedZoomSpeed()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1);
            try
            {
                f.Manager.CameraSensitivity = 2;
                f.Manager.CameraZoomTele(9);

                f.Cameras[0].Received(1).ZoomTele(9);
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
