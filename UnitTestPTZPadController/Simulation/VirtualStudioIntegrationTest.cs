using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using PTZPadController.Simulation;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace UnitTestPTZPadController.Simulation
{
    /// <summary>
    /// The production chain (PTZManager, CameraHandler, CameraPTC140Parser, SocketAutoConnectParser over TCP)
    /// against the virtual studio, as wired by ViewModelLocator in simulation mode.
    /// </summary>
    public class VirtualStudioIntegrationTest
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        private VirtualStudio m_Studio;
        private PTZManager m_Manager;
        private List<SocketAutoConnectParser> m_Sockets;

        [SetUp]
        public void Setup()
        {
            var names = new List<string> { "SIM 1", "SIM 2", "SIM 3" };
            var cfg = new ConfigurationModel
            {
                UseTallyGreen = true,
                Cameras = names.Select(n => new CameraConnexionModel { CameraName = n, CameraHost = "192.0.2.1", CameraPort = 5002 }).ToList()
            };

            m_Studio = VirtualStudio.Start(names, null);
            m_Manager = new PTZManager();
            m_Manager.InitSeetings(cfg);
            m_Manager.SetSwitcherHandler(new SwitcherHandlerAdapter(m_Studio.Switcher));

            m_Sockets = new List<SocketAutoConnectParser>();
            for (int i = 0; i < names.Count; i++)
            {
                var rig = m_Studio.Rigs[i];
                var cam = new CameraHandler();
                var parser = new CameraPTC140Parser();
                var socket = new SocketAutoConnectParser();
                socket.Initialize(names[i], rig.Server.Host, rig.Server.Port, parser);
                parser.Initialize(socket);
                cam.Initialize(parser);
                m_Manager.AddCameraHandler(cam);
                m_Sockets.Add(socket);
            }
            m_Manager.AddGamePad(Substitute.For<IGamePadHandler>());
        }

        [TearDown]
        public void TearDown()
        {
            m_Manager.ShutDown();
            foreach (var socket in m_Sockets)
                socket.Disconnect();
            m_Studio.Dispose();
        }

        [Test]
        public void StartUpConnectsAndSetsTheTallyOfTheVirtualCameras()
        {
            m_Manager.StartUp();

            Assert.AreEqual("SIM 2", m_Manager.CameraProgram?.CameraName);
            Assert.AreEqual("SIM 1", m_Manager.CameraPreview?.CameraName);
            WaitFor(() => Camera(1).TallyRed, "program camera red");
            WaitFor(() => Camera(0).TallyGreen, "preview camera green");
            WaitFor(() => !Camera(2).TallyRed && !Camera(2).TallyGreen, "third camera off");
        }

        [Test]
        public void ManagerCommandsMoveThePreviewCamera()
        {
            m_Manager.StartUp();

            m_Manager.CameraPanTiltRight(5);
            WaitFor(() => Camera(0).IsMoving, "preview camera receives the pan command");
            m_Studio.Advance(0.5);
            m_Manager.CameraPanTiltStop();
            WaitFor(() => !Camera(0).IsMoving, "preview camera receives the stop command");

            Assert.Greater(Camera(0).Pan, 0);
            Assert.AreEqual(0, Camera(1).Pan, "the program camera did not move");
        }

        [Test]
        public void CutOnTheVirtualAtemUpdatesManagerAndTally()
        {
            m_Manager.StartUp();
            WaitFor(() => Camera(1).TallyRed, "initial program tally");

            m_Manager.SendSwitcherTransition(TransitionEnum.Cut);

            Assert.AreEqual("SIM 1", m_Manager.CameraProgram.CameraName);
            Assert.AreEqual("SIM 2", m_Manager.CameraPreview.CameraName);
            WaitFor(() => Camera(0).TallyRed, "new program camera red");
            WaitFor(() => Camera(1).TallyGreen, "new preview camera green");
        }

        [TestCase(TransitionEnum.Cut)]
        [TestCase(TransitionEnum.Mix)]
        public void TransitionWhileMovingStopsThePreviousPreviewCamera(TransitionEnum transition)
        {
            m_Manager.StartUp();
            WaitFor(() => Camera(1).TallyRed, "initial program tally");

            m_Manager.CameraPanTiltRight(5);
            m_Manager.CameraZoomTele(5);
            WaitFor(() => Camera(0).IsMoving, "preview camera moves");

            m_Manager.SendSwitcherTransition(transition);
            if (transition == TransitionEnum.Mix)
                m_Studio.Advance(SimulatedSwitcherParser.MixDurationSeconds + 0.1);

            Assert.AreEqual("SIM 1", m_Manager.CameraProgram.CameraName);
            WaitFor(() => Camera(0).TallyRed, "new program camera red");
            Thread.Sleep(300);
            Assert.IsFalse(Camera(0).IsMoving, "the camera that went on air must stop");
        }

        /// <summary>
        /// The pad sends its commands on the HID thread while the ATEM changes are handled on another thread.
        /// A move sent to the old preview camera right after the switch stopped it used to leave it moving on air.
        /// </summary>
        [Test]
        public void JoystickCommandsDuringCutDoNotLeaveTheOnAirCameraMoving()
        {
            const int iterations = 10;
            m_Manager.StartUp();
            int failures = 0;
            for (int i = 0; i < iterations; i++)
            {
                var before = m_Manager.CameraPreview;
                int idx = m_Manager.Cameras.IndexOf(before);
                m_Manager.CameraPanTiltRight(5);
                WaitFor(() => Camera(idx).IsMoving, "moving");
                bool run = true;
                var t = new Thread(() =>
                {
                    short s = 0;
                    while (Volatile.Read(ref run))
                    {
                        // joystick noise: sensitivity + small zone changes, like the HID thread
                        m_Manager.CameraSensitivity = (short)(s++ % 5);
                        m_Manager.CameraPanTiltRight((short)(3 + s % 2));
                    }
                });
                t.Start();
                Thread.Sleep(5);
                m_Manager.SendSwitcherTransition(TransitionEnum.Cut);
                Volatile.Write(ref run, false);
                t.Join();
                Thread.Sleep(200);
                // operator releases the joystick: the stop goes to the new preview
                m_Manager.CameraPanTiltStop();
                Thread.Sleep(200);
                if (Camera(idx).IsMoving)
                {
                    failures++;
                    TestContext.Out.WriteLine($"iteration {i}: {before.CameraName} still moving after the cut");
                    m_Manager.Cameras[idx].PanTiltStop();
                    Thread.Sleep(100);
                }
            }
            Assert.AreEqual(0, failures, $"{failures}/{iterations} cuts left the on-air camera moving");
        }

        [Test]
        public void UnpluggedCameraReconnectsByItself()
        {
            m_Manager.StartUp();
            var rig = m_Studio.Rigs[2];
            WaitFor(() => rig.Server.ConnectedClients == 1, "connected at startup");

            rig.Server.Unplug();
            WaitFor(() => !m_Sockets[2].Connected, "the application sees the connection lost");
            Thread.Sleep(700); // at least one failed reconnection attempt (every 500 ms)
            Assert.IsFalse(m_Sockets[2].Connected, "still unplugged");

            rig.Server.Plug();
            WaitFor(() => rig.Server.ConnectedClients == 1 && m_Sockets[2].Connected, "SocketAutoConnectParser reconnects");
        }

        private VirtualCameraState Camera(int index) => m_Studio.Rigs[index].Camera.GetState();

        private static void WaitFor(Func<bool> condition, string what)
        {
            var watch = Stopwatch.StartNew();
            while (!condition())
            {
                if (watch.Elapsed > Timeout)
                    Assert.Fail("Timeout waiting for: " + what);
                Thread.Sleep(20);
            }
        }

        /// <summary>Same role as AtemSwitcherHandler (internal to the application).</summary>
        private sealed class SwitcherHandlerAdapter : ISwitcherHandler
        {
            private readonly ISwitcherParser m_Parser;

            public SwitcherHandlerAdapter(ISwitcherParser parser)
            {
                m_Parser = parser;
            }

            public void ConnectTo() => m_Parser.Connect();
            public bool WaitForConnection() => m_Parser.Connected;
            public void Disconnect() => m_Parser.Disconnect();
            public void SetPreviewSource(string cameraName) => m_Parser.SetPreviewSource(cameraName);
            public void StartTransition(TransitionEnum transition) => m_Parser.StartTransition(transition);
            public string GetCameraProgramName() => m_Parser.GetCameraProgramName();
            public string GetCameraPreviewName() => m_Parser.GetCameraPreviewName();
            public bool FindCameraName(string cameraName) => m_Parser.FindCameraName(cameraName);
            public void NextSwitcherPreview(List<string> cameraNames) => m_Parser.NextSwitcherPreview(cameraNames);
        }
    }
}
