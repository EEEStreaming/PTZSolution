using GalaSoft.MvvmLight.Messaging;
using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.Messages;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class LiveTrackingUnitTest
    {
        private readonly List<bool> m_Notified = new List<bool>();
        private readonly object m_Receiver = new object();

        [SetUp]
        public void Setup()
        {
            m_Notified.Clear();
            Messenger.Default.Register<NotificationMessage<bool>>(m_Receiver, msg =>
            {
                if (msg.Notification == NotificationSource.LiveTrackingChanged)
                    m_Notified.Add(msg.Content);
            });
        }

        [TearDown]
        public void TearDown()
        {
            Messenger.Default.Unregister(m_Receiver);
        }

        private static void AtemPreview(string previous, string current)
        {
            Messenger.Default.Send(new NotificationMessage<AtemSourceMessageArgs>(
                new AtemSourceMessageArgs { PreviousInputName = previous, CurrentInputName = current }, NotificationSource.PreviewSourceChanged));
        }

        [Test]
        public void LiveTrackingAtStartUpIsNotified()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1);
            try
            {
                Assert.IsTrue(f.Manager.IsLiveTracking);
                CollectionAssert.AreEqual(new[] { true }, m_Notified);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ProgramCameraPutInPreviewStartsLiveTracking()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1);
            try
            {
                Assert.IsFalse(f.Manager.IsLiveTracking);
                CollectionAssert.IsEmpty(m_Notified);

                AtemPreview("CAM 1", "CAM 2");   // the program camera in preview, from the ATEM panel
                Assert.IsTrue(f.Manager.IsLiveTracking);

                AtemPreview("CAM 2", "CAM 3");
                Assert.IsFalse(f.Manager.IsLiveTracking);

                CollectionAssert.AreEqual(new[] { true, false }, m_Notified);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ButtonPutsTheProgramCameraInPreview()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1);
            try
            {
                f.Manager.ToggleLiveTracking();

                f.Switcher.Received(1).SetPreviewSource("CAM 2");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ButtonLeavesLiveTrackingWithTheNextCamera()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1);
            try
            {
                f.Manager.ToggleLiveTracking();

                f.Switcher.Received(1).NextSwitcherPreview(Arg.Is<List<string>>(l => l.Count == 3));
                f.Switcher.DidNotReceive().SetPreviewSource(Arg.Any<string>());
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SetLiveTrackingDoesNothingWhenAlreadyInThatMode()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1);
            try
            {
                f.Manager.SetLiveTracking(true);

                f.Switcher.DidNotReceive().SetPreviewSource(Arg.Any<string>());
                f.Switcher.DidNotReceive().NextSwitcherPreview(Arg.Any<List<string>>());
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
