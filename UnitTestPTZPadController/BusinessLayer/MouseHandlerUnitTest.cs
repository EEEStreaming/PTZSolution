using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using System.Linq;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class MouseHandlerUnitTest
    {
        private IPTZManager m_Manager;
        private MouseHandler m_Mouse;

        [SetUp]
        public void Setup()
        {
            m_Manager = Substitute.For<IPTZManager>();
            m_Mouse = new MouseHandler(m_Manager);
        }

        [TestCase(30, 0, PanTiltCommand.PanTiltRight)]
        [TestCase(-30, 0, PanTiltCommand.PanTiltLeft)]
        [TestCase(0, -30, PanTiltCommand.PanTiltUp)]       // screen Y goes down: up is negative
        [TestCase(0, 30, PanTiltCommand.PanTiltDown)]
        [TestCase(30, -30, PanTiltCommand.PanTiltUpRight)]
        [TestCase(-30, -30, PanTiltCommand.PanTiltUpLeft)]
        [TestCase(30, 30, PanTiltCommand.PanTiltDownRight)]
        [TestCase(-30, 30, PanTiltCommand.PanTiltDownLeft)]
        [TestCase(30, -10, PanTiltCommand.PanTiltRight)]   // 18°: still right
        [TestCase(30, -15, PanTiltCommand.PanTiltUpRight)] // 27°: up-right
        [TestCase(-30, 1, PanTiltCommand.PanTiltLeft)]
        public void OffsetGivesTheDirection(double x, double y, PanTiltCommand expected)
        {
            Assert.AreEqual(expected, MouseHandler.Convert(x, y, false).command);
        }

        [TestCase(0, 0, (short)0)]
        [TestCase(8, 0, (short)0)]      // dead zone
        [TestCase(9, 0, (short)1)]
        [TestCase(23, 0, (short)1)]
        [TestCase(24, 0, (short)2)]
        [TestCase(83, 0, (short)5)]
        [TestCase(158, 0, (short)10)]
        [TestCase(1000, 0, (short)10)]
        public void DistanceGivesTheSpeed(double x, double y, short expected)
        {
            Assert.AreEqual(expected, MouseHandler.Convert(x, y, false).speed);
        }

        [Test]
        public void DeadZoneIsAStop()
        {
            Assert.AreEqual(PanTiltCommand.PanTitleStop, MouseHandler.Convert(5, -5, false).command);
        }

        [Test]
        public void FineMoveIsSlower()
        {
            Assert.AreEqual(10, MouseHandler.Convert(200, 0, false).speed);
            Assert.AreEqual(3, MouseHandler.Convert(200, 0, true).speed);
            Assert.AreEqual(PanTiltCommand.PanTitleStop, MouseHandler.Convert(30, 0, true).command, "30 px x 0.25 is in the dead zone");
        }

        [Test]
        public void CommandsAreSentOnlyWhenDirectionOrSpeedChanges()
        {
            m_Mouse.Start();
            m_Mouse.Move(20, 0, false, false);
            m_Mouse.Move(21, 1, false, false);
            m_Mouse.Move(22, -1, false, false);
            m_Mouse.Move(40, 0, false, false);
            m_Mouse.Move(40, -40, false, false);

            m_Manager.Received(1).CameraPanTiltRight(1);
            m_Manager.Received(1).CameraPanTiltRight(3);
            m_Manager.Received(1).CameraPanTiltUpRight(4);
            Assert.AreEqual(3, m_Manager.ReceivedCalls().Count());
        }

        [Test]
        public void BackInTheDeadZoneStopsTheCamera()
        {
            m_Mouse.Start();
            m_Mouse.Move(50, 0, false, false);
            m_Mouse.Move(2, 0, false, false);
            m_Mouse.Move(3, 0, false, false);

            m_Manager.Received(1).CameraPanTiltStop();
            Assert.IsTrue(m_Mouse.IsActive);
        }

        [Test]
        public void ReleaseStopsTheCamera()
        {
            m_Mouse.Start();
            m_Mouse.Move(50, 50, false, false);
            m_Mouse.Stop();

            Received.InOrder(() =>
            {
                m_Manager.CameraPanTiltDownRight(Arg.Any<short>());
                m_Manager.CameraPanTiltStop();
            });
            Assert.IsFalse(m_Mouse.IsActive);
        }

        [Test]
        public void ReleaseWithoutMoveStillSendsAStop()
        {
            m_Mouse.Start();
            m_Mouse.Stop();

            m_Manager.Received(1).CameraPanTiltStop();
        }

        [Test]
        public void NothingIsSentWhenNotPressed()
        {
            m_Mouse.Move(80, 0, false, false);
            m_Mouse.Stop();

            Assert.IsEmpty(m_Manager.ReceivedCalls());
        }

        [Test]
        public void SecondStopIsIgnored()
        {
            // Release then lost capture (both come when the button is released).
            m_Mouse.Start();
            m_Mouse.Stop();
            m_Mouse.Stop();

            m_Manager.Received(1).CameraPanTiltStop();
        }

        [Test]
        public void ShiftLocksTheFirstAxisUsed()
        {
            m_Mouse.Start();
            m_Mouse.Move(30, 5, true, false);    // mostly horizontal: X axis locked
            m_Mouse.Move(30, -60, true, false);  // would be up-right: stays right
            m_Mouse.Move(30, -60, false, false); // Shift released: up-right

            m_Manager.Received(1).CameraPanTiltRight(2);
            m_Manager.DidNotReceive().CameraPanTiltUp(Arg.Any<short>());
            m_Manager.Received(1).CameraPanTiltUpRight(Arg.Any<short>());
        }

        [Test]
        public void ShiftLocksTheVerticalAxis()
        {
            m_Mouse.Start();
            m_Mouse.Move(2, 40, true, false);
            m_Mouse.Move(60, 40, true, false);

            m_Manager.Received(1).CameraPanTiltDown(3);
            m_Manager.DidNotReceive().CameraPanTiltDownRight(Arg.Any<short>());
        }

        [Test]
        public void ANewPressForgetsTheLockedAxis()
        {
            m_Mouse.Start();
            m_Mouse.Move(30, 0, true, false);
            m_Mouse.Stop();
            m_Mouse.Start();
            m_Mouse.Move(0, -30, true, false);

            m_Manager.Received(1).CameraPanTiltUp(Arg.Any<short>());
        }

        [Test]
        public void MouseMovesTheProgramCameraAtTheSensitivitySpeedInLiveTracking()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1);
            try
            {
                var mouse = new MouseHandler(f.Manager);
                f.Manager.CameraSensitivity = 3;
                mouse.Start();
                mouse.Move(150, 0, false, false);
                mouse.Stop();

                f.Cameras[1].Received(1).PanTiltRight(3);
                f.Cameras[1].Received(1).PanTiltStop();
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
