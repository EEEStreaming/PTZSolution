using GalaSoft.MvvmLight.Messaging;
using NUnit.Framework;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using PTZPadController.Simulation;
using System.Collections.Generic;

namespace UnitTestPTZPadController.Simulation
{
    public class SimulatedSwitcherParserUnitTest
    {
        private SimulatedSwitcherParser m_Switcher;
        private List<string> m_Messages;

        [SetUp]
        public void Setup()
        {
            m_Messages = new List<string>();
            Messenger.Default.Register<NotificationMessage<AtemSourceMessageArgs>>(this,
                m => m_Messages.Add(m.Notification + ":" + m.Content.PreviousInputName + "->" + m.Content.CurrentInputName));
            Messenger.Default.Register<NotificationMessage<ISwitcherParser>>(this, m => m_Messages.Add(m.Notification + ":" + m.Content.Connected));

            m_Switcher = new SimulatedSwitcherParser(new[] { "Camera 1", "Camera 2", "Camera 3" });
        }

        [TearDown]
        public void TearDown()
        {
            Messenger.Default.Unregister(this);
        }

        [Test]
        public void LooksLikeAnAtemMiniProWithFourInputs()
        {
            CollectionAssert.AreEqual(new[] { "Camera 1", "Camera 2", "Camera 3", "HDMI 4" }, m_Switcher.Inputs);
            Assert.IsTrue(m_Switcher.FindCameraName("Camera 3"));
            Assert.IsFalse(m_Switcher.FindCameraName("Camera 9"));
            Assert.AreEqual("Camera 2", m_Switcher.GetCameraProgramName());
            Assert.AreEqual("Camera 1", m_Switcher.GetCameraPreviewName());
        }

        [Test]
        public void ConnectNotifiesLikeTheRealParser()
        {
            Assert.IsFalse(m_Switcher.Connected);
            Assert.IsFalse(m_Switcher.IsConnecting);

            m_Switcher.Connect();

            Assert.IsTrue(m_Switcher.Connected);
            CollectionAssert.AreEqual(new[] { NotificationSource.SwictcherConnected + ":True" }, m_Messages);
        }

        [Test]
        public void CommandsAreIgnoredWhenNotConnected()
        {
            m_Switcher.SetPreviewSource("Camera 3");
            m_Switcher.StartTransition(TransitionEnum.Cut);

            Assert.IsEmpty(m_Messages);
            Assert.AreEqual("Camera 1", m_Switcher.GetCameraPreviewName());
        }

        [Test]
        public void SetPreviewSource()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.SetPreviewSource("Camera 3");

            Assert.AreEqual("Camera 3", m_Switcher.GetCameraPreviewName());
            CollectionAssert.AreEqual(new[] { NotificationSource.PreviewSourceChanged + ":Camera 1->Camera 3" }, m_Messages);
        }

        [Test]
        public void CutSwapsProgramAndPreview()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.StartTransition(TransitionEnum.Cut);

            Assert.AreEqual("Camera 1", m_Switcher.GetCameraProgramName());
            Assert.AreEqual("Camera 2", m_Switcher.GetCameraPreviewName());
            CollectionAssert.AreEqual(new[]
            {
                NotificationSource.ProgramSourceChanged + ":Camera 2->Camera 1",
                NotificationSource.PreviewSourceChanged + ":Camera 1->Camera 2"
            }, m_Messages);
        }

        [Test]
        public void MixSwapsAtTheEndOfTheTransition()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.StartTransition(TransitionEnum.Mix);
            m_Switcher.Advance(SimulatedSwitcherParser.MixDurationSeconds / 2);

            Assert.IsTrue(m_Switcher.InTransition);
            Assert.AreEqual(0.5, m_Switcher.TransitionPosition, 1e-9);
            Assert.AreEqual(0, m_Switcher.TransitionTargetIndex);
            Assert.AreEqual("Camera 2", m_Switcher.GetCameraProgramName(), "program unchanged during the mix");
            Assert.IsEmpty(m_Messages);

            m_Switcher.StartTransition(TransitionEnum.Cut);
            Assert.IsEmpty(m_Messages, "a cut is ignored during a mix");

            m_Switcher.Advance(SimulatedSwitcherParser.MixDurationSeconds / 2);

            Assert.IsFalse(m_Switcher.InTransition);
            Assert.AreEqual("Camera 1", m_Switcher.GetCameraProgramName());
            Assert.AreEqual("Camera 2", m_Switcher.GetCameraPreviewName());
            Assert.AreEqual(2, m_Messages.Count);
        }

        [Test]
        public void ProgramBusButtonGoesOnAirDirectly()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.PressProgram(2);

            Assert.AreEqual("Camera 3", m_Switcher.GetCameraProgramName());
            Assert.AreEqual("Camera 1", m_Switcher.GetCameraPreviewName());
            CollectionAssert.AreEqual(new[] { NotificationSource.ProgramSourceChanged + ":Camera 2->Camera 3" }, m_Messages);
        }

        [Test]
        public void NextPreviewTakesTheFreeCamera()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.NextSwitcherPreview(new List<string> { "Camera 1", "Camera 2", "Camera 3" });

            Assert.AreEqual("Camera 3", m_Switcher.GetCameraPreviewName());
        }

        [Test]
        public void DisconnectNotifies()
        {
            m_Switcher.Connect();
            m_Messages.Clear();

            m_Switcher.Disconnect();

            Assert.IsFalse(m_Switcher.Connected);
            CollectionAssert.AreEqual(new[] { NotificationSource.SwictcherConnected + ":False" }, m_Messages);
        }
    }
}
