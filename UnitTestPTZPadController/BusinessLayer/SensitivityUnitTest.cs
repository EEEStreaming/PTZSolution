using GalaSoft.MvvmLight.Messaging;
using NSubstitute;
using NUnit.Framework;
using PTZPadController;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class SensitivityUnitTest
    {
        private readonly List<short> m_Notified = new List<short>();
        private readonly object m_Receiver = new object();

        [SetUp]
        public void Setup()
        {
            m_Notified.Clear();
            Messenger.Default.Register<NotificationMessage<short>>(m_Receiver, msg =>
            {
                if (msg.Notification == NotificationSource.CameraSensitivityChanged)
                    m_Notified.Add(msg.Content);
            });
        }

        [TearDown]
        public void TearDown()
        {
            Messenger.Default.Unregister(m_Receiver);
        }

        [Test]
        public void EachChangeIsNotifiedOnce()
        {
            var manager = new PTZManager();

            manager.CameraSensitivity = 3;
            manager.CameraSensitivity = 3;
            manager.CameraSensitivity = 5;
            manager.CameraSensitivity = 0;

            CollectionAssert.AreEqual(new short[] { 3, 5, 0 }, m_Notified);
            Assert.AreEqual(0, manager.CameraSensitivity);
        }

        [TestCase((short)42, (short)10)]
        [TestCase((short)-4, (short)0)]
        public void SensitivityIsClamped(short value, short expected)
        {
            var manager = new PTZManager { CameraSensitivity = 5 };

            manager.CameraSensitivity = value;

            Assert.AreEqual(expected, manager.CameraSensitivity);
        }

        [Test]
        public void TheSliderOfThePadSetsTheSensitivity()
        {
            var manager = new PTZManager();
            var pad = new GamePadHandler();
            pad.Initialize(Substitute.For<IHIDParser>(), manager, new Dictionary<string, short>
            {
                ["PanSpeedLow"] = 2, ["PanSpeedMedium"] = 5, ["PanSpeedHigh"] = 10
            });

            pad.CameraSetSensitivity(0.0);   // slider at max
            pad.CameraSetSensitivity(0.1);   // 4.5 -> 4
            pad.CameraSetSensitivity(0.15);  // small move: still 4, no notification
            pad.CameraSetSensitivity(0.6);

            CollectionAssert.AreEqual(new short[] { 5, 4, 2 }, m_Notified);
        }

        [Test]
        public void ANewSensitivityResendsTheLiveMoveOnlyWhenItChanged()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1);
            try
            {
                f.Manager.CameraSensitivity = 2;
                f.Manager.CameraPanTiltRight(9);
                f.Cameras[1].PanTileWorking.Returns(true);

                f.Manager.CameraSensitivity = 2;
                f.Manager.CameraSensitivity = 4;

                f.Cameras[1].Received(1).PanTiltRight(2);
                f.Cameras[1].Received(1).PanTiltRight(4);
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
