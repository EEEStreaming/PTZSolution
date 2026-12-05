using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using System.Collections.Generic;
using UnitTestPTZPadController.DataAccessLayer;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class FocusUnitTest
    {
        [TestCase("00-06-90-50-02-FF", ECameraFocusMode.Auto)]
        [TestCase("00-06-90-50-03-FF", ECameraFocusMode.Manual)]
        [TestCase("00-06-90-50-04-FF", ECameraFocusMode.OnePush)]
        public void FocusModeAnswerIsParsed(string message, ECameraFocusMode expected)
        {
            Assert.IsTrue(CameraPTC140Parser.TryParseFocusMode(message, out var mode));
            Assert.AreEqual(expected, mode);
        }

        [TestCase("00-06-90-50-07-FF")]
        [TestCase("00-06-90-60-02-FF")]           // syntax error
        [TestCase("00-09-90-50-00-00-00-00-FF")]  // zoom position
        [TestCase("00-05-90-51-FF")]
        public void OtherRepliesAreNotAFocusMode(string message)
        {
            Assert.IsFalse(CameraPTC140Parser.TryParseFocusMode(message, out _));
        }

        [Test]
        public void FocusModeIsSetWhenSentThenCorrectedByTheCameraAnswer()
        {
            var socket = new RecordingSocketParser { Connected = true };
            var camera = new CameraPTC140Parser();
            camera.Initialize(socket);
            Assert.IsNull(camera.FocusMode, "unknown at the start");

            camera.FocusModeOnePush();
            Assert.AreEqual(ECameraFocusMode.OnePush, camera.FocusMode);

            // The camera refused the command and is still in auto.
            camera.CompletionMessage("00-06-90-50-02-FF");
            Assert.AreEqual(ECameraFocusMode.Auto, camera.FocusMode);
        }

        [Test]
        public void FocusModeIsNotChangedWhenNothingIsSent()
        {
            var camera = new CameraPTC140Parser();
            camera.Initialize(new RecordingSocketParser { Connected = false });

            camera.FocusModeManual();

            Assert.IsNull(camera.FocusMode);
        }

        [Test]
        public void HandlerConfirmsEachFocusModeWithAnInquiry()
        {
            var parser = Substitute.For<ICameraParser>();
            var handler = new CameraHandler();
            handler.Initialize(parser);

            handler.FocusModeManual();

            Received.InOrder(() =>
            {
                parser.FocusModeManual();
                parser.InquireFocusMode();
            });
        }

        [Test]
        public void SwitchModeGoesFromTheModeAnsweredByTheCamera()
        {
            var f = new PTZManagerFixture();
            try
            {
                // The configuration says auto (default), the camera says manual: the switch goes to auto.
                f.Cameras[0].FocusMode.Returns(ECameraFocusMode.Manual);
                f.Manager.CameraFocusAutoOnePushSwitchMode();
                f.Cameras[0].Received(1).FocusModeAuto();

                f.Cameras[0].FocusMode.Returns(ECameraFocusMode.Auto);
                f.Manager.CameraFocusAutoOnePushSwitchMode();
                f.Cameras[0].Received(1).FocusModeOnePush();
                Assert.AreEqual(ECameraFocusMode.OnePush, f.Configuration.Cameras[0].FocusMode, "saved in the configuration");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SwitchModeUsesTheConfigurationWhenTheCameraDidNotAnswer()
        {
            var f = new PTZManagerFixture();
            try
            {
                f.Cameras[0].FocusMode.Returns((ECameraFocusMode?)null);
                f.Configuration.Cameras[0].FocusMode = ECameraFocusMode.Auto;

                f.Manager.CameraFocusAutoOnePushSwitchMode();

                f.Cameras[0].Received(1).FocusModeOnePush();
            }
            finally
            {
                f.ShutDown();
            }
        }

        [TestCase(ECameraFocusMode.OnePush, 1)]
        [TestCase(ECameraFocusMode.Auto, 0)]
        [TestCase(ECameraFocusMode.Manual, 0)]
        public void OnePushTriggerOnlyInOnePushMode(ECameraFocusMode mode, int expectedTriggers)
        {
            var f = new PTZManagerFixture();
            try
            {
                f.Cameras[0].FocusMode.Returns(mode);

                f.Manager.CameraFocusOnePushTrigger();

                f.Cameras[0].Received(expectedTriggers).FocusOnePushTrigger();
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void FocusCommandsGoToThePreviewCamera()
        {
            var f = new PTZManagerFixture(previewIndex: 2, programIndex: 1);
            try
            {
                f.Manager.CameraFocusModeManual();

                f.Cameras[2].Received(1).FocusModeManual();
                f.Cameras[1].DidNotReceive().FocusModeManual();
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
