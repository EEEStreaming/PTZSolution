using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Simulation;
using PTZPadController.ViewModel;
using System;
using System.Linq;
using System.Threading;
using UnitTestPTZPadController.DataAccessLayer;

namespace UnitTestPTZPadController.BusinessLayer
{
    /// <summary>Manual focus slider: Focus Direct, focus position inquiry, focus range and throttling.</summary>
    public class FocusPositionUnitTest
    {
        [Test]
        public void DefaultRangeMapsTheSliderFromFarToNear()
        {
            var range = FocusRange.Default;
            Assert.AreEqual(FocusRange.DefaultFar, range.ToPosition(0));
            Assert.AreEqual(FocusRange.DefaultNear, range.ToPosition(100));
            Assert.AreEqual(0x8000, range.ToPosition(50));
            Assert.AreEqual(FocusRange.DefaultNear, range.ToPosition(150), "clamped");
            Assert.AreEqual(50.0, range.ToPercent(0x8000), 1e-9);
            Assert.AreEqual(0.0, range.ToPercent(0x0000), "below Far: clamped");
        }

        [Test]
        public void RangeWorksWithFarAboveNear()
        {
            var range = new FocusRange(0x0800, 0x0000);
            Assert.AreEqual(0x0800, range.ToPosition(0));
            Assert.AreEqual(0x0000, range.ToPosition(100));
            Assert.AreEqual(25.0, range.ToPercent(0x0600), 1e-9);
        }

        [Test]
        public void RangeComesFromTheCameraConfiguration()
        {
            var range = FocusRange.FromConfiguration(new CameraConnexionModel { FocusPositionFar = 0x0000, FocusPositionNear = 0x06EA });
            Assert.AreEqual(0x0000, range.Far);
            Assert.AreEqual(0x06EA, range.Near);

            var missing = FocusRange.FromConfiguration(new CameraConnexionModel { FocusPositionNear = 0x0FFF });
            Assert.AreEqual(FocusRange.DefaultFar, missing.Far);
            Assert.AreEqual(0x0FFF, missing.Near);

            Assert.AreEqual(FocusRange.Default.Near, FocusRange.FromConfiguration(null).Near);
        }

        [Test]
        public void SetFocusPositionSendsFocusDirect()
        {
            var socket = new RecordingSocketParser { Connected = true };
            var camera = new CameraPTC140Parser();
            camera.Initialize(socket);

            camera.SetFocusPosition(0x1A2B);

            CollectionAssert.AreEqual(new byte[] { 0x00, 0x0B, 0x81, 0x01, 0x04, 0x48, 0x01, 0x0A, 0x02, 0x0B, 0xFF }, socket.Sent.Last());
            Assert.AreEqual(0x1A2B, camera.FocusPosition);
        }

        [Test]
        public void FocusPositionInquiryIsSent()
        {
            var socket = new RecordingSocketParser { Connected = true };
            var camera = new CameraPTC140Parser();
            camera.Initialize(socket);

            camera.InquireFocusPosition();

            CollectionAssert.AreEqual(new byte[] { 0x00, 0x07, 0x81, 0x09, 0x04, 0x48, 0xFF }, socket.Sent.Last());
        }

        [Test]
        public void PositionAnswersGoToTheInquiryTheyAnswerInOrder()
        {
            var camera = new CameraPTC140Parser();
            camera.Initialize(new RecordingSocketParser { Connected = true });

            camera.InquireZoomPosition();
            camera.InquireFocusPosition();
            camera.InquireZoomPosition();
            camera.CompletionMessage("00-09-90-50-01-00-00-00-FF");
            camera.CompletionMessage("00-09-90-50-0C-03-00-00-FF");
            camera.CompletionMessage("00-09-90-50-02-00-00-00-FF");

            Assert.AreEqual(0x2000, camera.ZoomPosition);
            Assert.AreEqual(0xC300, camera.FocusPosition);
        }

        [Test]
        public void PositionAnswerWithoutPendingInquiryIsAZoomPosition()
        {
            var camera = new CameraPTC140Parser();
            camera.Initialize(new RecordingSocketParser { Connected = true });

            camera.CompletionMessage("00-09-90-50-01-00-00-00-FF");

            Assert.AreEqual(0x1000, camera.ZoomPosition);
            Assert.IsNull(camera.FocusPosition);
        }

        [Test]
        public void UnansweredInquiryIsDroppedAfterTheTimeout()
        {
            var timeout = CameraPTC140Parser.PositionInquiryTimeout;
            CameraPTC140Parser.PositionInquiryTimeout = TimeSpan.FromMilliseconds(30);
            try
            {
                var camera = new CameraPTC140Parser();
                camera.Initialize(new RecordingSocketParser { Connected = true });

                camera.InquireFocusPosition();   // never answered
                Thread.Sleep(80);
                camera.InquireZoomPosition();
                camera.CompletionMessage("00-09-90-50-03-00-00-00-FF");

                Assert.AreEqual(0x3000, camera.ZoomPosition);
                Assert.IsNull(camera.FocusPosition);
            }
            finally
            {
                CameraPTC140Parser.PositionInquiryTimeout = timeout;
            }
        }

        [Test]
        public void HandlerAsksTheFocusPositionWhenSwitchingToManual()
        {
            var parser = Substitute.For<ICameraParser>();
            var handler = new CameraHandler();
            handler.Initialize(parser);

            handler.FocusModeManual();

            Received.InOrder(() =>
            {
                parser.FocusModeManual();
                parser.InquireFocusMode();
                parser.InquireFocusPosition();
            });
        }

        [Test]
        public void HandlerSendsTheLastPositionWhileTheSliderIsDragged()
        {
            var interval = CameraHandler.FocusPositionInterval;
            CameraHandler.FocusPositionInterval = TimeSpan.FromMilliseconds(200);
            try
            {
                var parser = Substitute.For<ICameraParser>();
                var handler = new CameraHandler();
                handler.Initialize(parser);

                handler.SetFocusPosition(0x1000);
                Thread.Sleep(50);
                handler.SetFocusPosition(0x2000);
                handler.SetFocusPosition(0x3000);
                handler.SetFocusPosition(0x4000);
                Thread.Sleep(500);

                parser.Received(1).SetFocusPosition(0x1000);
                parser.DidNotReceive().SetFocusPosition(0x2000);
                parser.DidNotReceive().SetFocusPosition(0x3000);
                parser.Received(1).SetFocusPosition(0x4000);
            }
            finally
            {
                CameraHandler.FocusPositionInterval = interval;
            }
        }

        [TestCase(ECameraFocusMode.Manual, 1)]
        [TestCase(ECameraFocusMode.Auto, 0)]
        [TestCase(ECameraFocusMode.OnePush, 0)]
        public void SliderMovesTheFocusOnlyInManualMode(ECameraFocusMode mode, int expected)
        {
            var f = new PTZManagerFixture();
            try
            {
                f.Cameras[0].FocusMode.Returns(mode);

                f.Manager.CameraFocusPosition("CAM 1", 100);

                f.Cameras[0].Received(expected).SetFocusPosition(FocusRange.DefaultNear);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SliderUsesTheRangeOfTheCameraAndOnlyMovesThePreviewCamera()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1);
            try
            {
                f.Configuration.Cameras[0].FocusPositionFar = 0x0000;
                f.Configuration.Cameras[0].FocusPositionNear = 0x0800;
                f.Cameras[0].FocusMode.Returns(ECameraFocusMode.Manual);
                f.Cameras[1].FocusMode.Returns(ECameraFocusMode.Manual);

                f.Manager.CameraFocusPosition("CAM 1", 50);
                f.Manager.CameraFocusPosition("CAM 2", 50);

                f.Cameras[0].Received(1).SetFocusPosition(0x0400);
                f.Cameras[1].DidNotReceive().SetFocusPosition(Arg.Any<int>());
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void CameraViewModelFollowsTheCameraAndSendsTheSlider()
        {
            var manager = Substitute.For<IPTZManager>();
            manager.GetCameraFocusRange("CAM 1").Returns(FocusRange.Default);
            var parser = new CameraPTC140Parser();
            parser.Initialize(new RecordingSocketParser { Connected = true, SocketName = "CAM 1" });
            var vm = new CameraViewModel(manager, parser, 1);
            Assert.AreEqual("-", vm.FocusPositionText);

            parser.InquireFocusPosition();
            parser.CompletionMessage("00-09-90-50-0C-00-00-00-FF");   // C000h
            Assert.AreEqual((0xC000 - 0x1000) * 100.0 / (0xF000 - 0x1000), vm.FocusPercent, 0.01);
            Assert.AreEqual("C000h", vm.FocusPositionText);
            manager.DidNotReceive().CameraFocusPosition(Arg.Any<string>(), Arg.Any<double>());

            vm.FocusPercent = 25;
            manager.Received(1).CameraFocusPosition("CAM 1", 25);
        }

        [Test]
        public void VirtualCameraFollowsFocusDirectInManualOnly()
        {
            var camera = new VirtualPtzCamera("CAM 1", new Vec3(0, 2, 9), 0, 0);
            var near = new byte[] { 0x00, 0x0B, 0x81, 0x01, 0x04, 0x48, 0x0F, 0x00, 0x00, 0x00, 0xFF };

            ViscaCommandDecoder.Execute(camera, near);
            for (int i = 0; i < 500; i++)
                camera.Update(0.01);
            Assert.Greater(Math.Abs(camera.GetState().FocusDistance - 0.5), 0.01, "ignored in auto focus");

            camera.SetFocusMode(VirtualFocusMode.Manual);
            CollectionAssert.AreEqual(ViscaCommandDecoder.AckCompletion, ViscaCommandDecoder.Execute(camera, near));
            for (int i = 0; i < 500; i++)
                camera.Update(0.01);
            Assert.AreEqual(1.0 / VirtualPtzCamera.MaxFocusDiopters, camera.GetState().FocusDistance, 0.001);

            var answer = ViscaCommandDecoder.Execute(camera, new byte[] { 0x00, 0x07, 0x81, 0x09, 0x04, 0x48, 0xFF });
            CollectionAssert.AreEqual(new byte[] { 0x00, 0x09, 0x90, 0x50, 0x0F, 0x00, 0x00, 0x00, 0xFF }, answer);
        }
    }
}
