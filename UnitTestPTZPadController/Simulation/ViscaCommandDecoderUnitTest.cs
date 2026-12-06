using NUnit.Framework;
using PTZPadController.DataAccessLayer;
using PTZPadController.Simulation;
using System.Collections.Generic;

namespace UnitTestPTZPadController.Simulation
{
    /// <summary>
    /// The production parser (CameraPTC140Parser) drives a virtual camera through an in-memory socket:
    /// checks that every byte sequence it sends is understood as intended.
    /// </summary>
    public class ViscaCommandDecoderUnitTest
    {
        private VirtualPtzCamera m_Camera;
        private LoopbackSocket m_Socket;
        private CameraPTC140Parser m_Parser;

        [SetUp]
        public void Setup()
        {
            m_Camera = new VirtualPtzCamera("CAM 1", new Vec3(0, 2, 9), 0, 0);
            m_Parser = new CameraPTC140Parser();
            m_Socket = new LoopbackSocket(m_Camera);
            m_Socket.Initialize("CAM 1", "127.0.0.1", 5002, m_Parser);
            m_Parser.Initialize(m_Socket);
            m_Parser.Connect();
        }

        private void Run(double seconds)
        {
            for (double t = 0; t < seconds - 1e-9; t += 0.01)
                m_Camera.Update(0.01);
        }

        [Test]
        public void PanTiltRightUsesTheParserSpeed()
        {
            m_Parser.PanTiltRight(5);
            Run(1.0);
            m_Parser.PanTiltStop();
            Run(1.0);

            // ConvertMoveSpeed(5) = 12 (0x0C) => 30 °/s
            Assert.AreEqual(30.0, m_Camera.GetState().Pan, 0.01);
            Assert.AreEqual(0.0, m_Camera.GetState().Tilt, 0.01);
            Assert.That(m_Socket.Replies, Has.All.EqualTo(ViscaCommandDecoder.AckCompletion));
        }

        [Test]
        public void DiagonalsMoveBothAxesInTheRightDirection()
        {
            var cases = new (System.Action<short> command, int pan, int tilt)[]
            {
                (m_Parser.PanTiltUpLeft, -1, 1),
                (m_Parser.PanTiltUpRight, 1, 1),
                (m_Parser.PanTiltDownLeft, -1, -1),
                (m_Parser.PanTiltDownRight, 1, -1),
                (m_Parser.PanTiltUp, 0, 1),
                (m_Parser.PanTiltDown, 0, -1),
                (m_Parser.PanTiltLeft, -1, 0),
            };

            foreach (var c in cases)
            {
                m_Camera.SetPosition(0, 0, 0);
                c.command(10);
                Run(0.2);
                m_Parser.PanTiltStop();
                var s = m_Camera.GetState();
                Assert.AreEqual(c.pan, System.Math.Sign(System.Math.Round(s.Pan, 6)), "pan direction of " + c.command.Method.Name);
                Assert.AreEqual(c.tilt, System.Math.Sign(System.Math.Round(s.Tilt, 6)), "tilt direction of " + c.command.Method.Name);
            }
        }

        [Test]
        public void ZoomTeleAndWide()
        {
            m_Parser.ZoomTele(10);    // 0x2F
            Run(1.0);
            m_Parser.ZoomStop();
            double tele = m_Camera.GetState().Zoom;
            Assert.AreEqual(VirtualPtzCamera.ZoomRate(15), tele, 0.001);

            m_Parser.ZoomWide();      // standard speed
            Run(1.0);
            m_Parser.ZoomStop();
            Run(1.0);
            Assert.AreEqual(tele - VirtualPtzCamera.ZoomRate(VirtualPtzCamera.StandardZoomSpeed), m_Camera.GetState().Zoom, 0.001);
        }

        [Test]
        public void TallyLamps()
        {
            m_Parser.Tally(true, false);
            Assert.IsTrue(m_Camera.GetState().TallyRed);

            m_Parser.Tally(false, true);
            Assert.IsFalse(m_Camera.GetState().TallyRed);
            Assert.IsTrue(m_Camera.GetState().TallyGreen);

            m_Parser.Tally(false, false);
            Assert.IsFalse(m_Camera.GetState().TallyGreen);
        }

        [Test]
        public void MemorySetAndRecall()
        {
            m_Camera.SetPosition(12, 3, 0.25);
            m_Parser.CameraMemorySet(4);
            m_Camera.SetPosition(-40, -10, 0.8);

            m_Parser.CameraMemoryRecall(4);
            Run(4.0);

            var s = m_Camera.GetState();
            Assert.AreEqual(12, s.Pan, 1e-6);
            Assert.AreEqual(3, s.Tilt, 1e-6);
            Assert.AreEqual(0.25, s.Zoom, 1e-6);
        }

        [Test]
        public void HomeCommand()
        {
            m_Camera.SetPosition(50, 20, 0);
            m_Parser.PanTiltHome();
            Run(3.0);

            Assert.AreEqual(0, m_Camera.GetState().Pan, 1e-6);
            Assert.AreEqual(0, m_Camera.GetState().Tilt, 1e-6);
        }

        [Test]
        public void FocusCommandsOfTheViscaStandard()
        {
            Execute(0x81, 0x01, 0x04, 0x38, 0x03, 0xFF);
            Assert.AreEqual(VirtualFocusMode.Manual, m_Camera.GetState().FocusMode);

            Execute(0x81, 0x01, 0x04, 0x38, 0x04, 0xFF);
            Assert.AreEqual(VirtualFocusMode.OnePush, m_Camera.GetState().FocusMode);

            CollectionAssert.AreEqual(new byte[] { 0x00, 0x06, 0x90, 0x50, 0x04, 0xFF }, Execute(0x81, 0x09, 0x04, 0x38, 0xFF));

            Execute(0x81, 0x01, 0x04, 0x38, 0x02, 0xFF);
            Assert.AreEqual(VirtualFocusMode.Auto, m_Camera.GetState().FocusMode);
        }

        [Test]
        public void ZoomPositionInquiryAnswersTheVirtualZoom()
        {
            m_Camera.SetPosition(0, 0, 0.5);
            CollectionAssert.AreEqual(new byte[] { 0x00, 0x09, 0x90, 0x50, 0x02, 0x00, 0x00, 0x00, 0xFF }, Execute(0x81, 0x09, 0x04, 0x47, 0xFF));

            m_Camera.SetPosition(0, 0, 1.0);
            m_Parser.InquireZoomPosition();
            m_Parser.CompletionMessage(System.BitConverter.ToString(m_Socket.Replies[m_Socket.Replies.Count - 1]));
            Assert.AreEqual(ViscaCommandDecoder.ZoomPositionMax, m_Parser.ZoomPosition);
        }

        [Test]
        public void UnknownCommandAnswersSyntaxError()
        {
            CollectionAssert.AreEqual(ViscaCommandDecoder.SyntaxError, Execute(0x81, 0x01, 0x7F, 0xFF));
            CollectionAssert.AreEqual(ViscaCommandDecoder.SyntaxError, ViscaCommandDecoder.Execute(m_Camera, new byte[] { 0x00, 0x05, 0x82, 0x01, 0xFF }));
        }

        [Test]
        public void ExtractPacketsHandlesFragmentsAndGarbage()
        {
            var pending = new List<byte> { 0x42, 0x00, 0x07, 0x81, 0x01, 0x06 };
            Assert.IsEmpty(ViscaCommandDecoder.ExtractPackets(pending), "incomplete packet");

            pending.AddRange(new byte[] { 0x04, 0xFF, 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x00, 0xFF, 0x00 });
            var packets = ViscaCommandDecoder.ExtractPackets(pending);

            Assert.AreEqual(2, packets.Count);
            CollectionAssert.AreEqual(new byte[] { 0x00, 0x07, 0x81, 0x01, 0x06, 0x04, 0xFF }, packets[0]);
            CollectionAssert.AreEqual(new byte[] { 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x00, 0xFF }, packets[1]);
            CollectionAssert.AreEqual(new byte[] { 0x00 }, pending, "the start of the next packet is kept");
        }

        private byte[] Execute(params byte[] command)
        {
            var packet = new byte[command.Length + 2];
            packet[1] = (byte)packet.Length;
            command.CopyTo(packet, 2);
            return ViscaCommandDecoder.Execute(m_Camera, packet);
        }

        /// <summary>Socket that hands the bytes directly to the virtual camera.</summary>
        private sealed class LoopbackSocket : ISocketParser
        {
            private readonly VirtualPtzCamera m_Camera;

            public LoopbackSocket(VirtualPtzCamera camera)
            {
                m_Camera = camera;
            }

            public List<byte[]> Replies { get; } = new List<byte[]>();
            public string SocketName { get; private set; }
            public bool Connected { get; private set; }

            public void Initialize(string name, string host, int port, IClientCallback callback) => SocketName = name;
            public void Connect() => Connected = true;
            public void Disconnect() => Connected = false;

            public void SendData(byte[] msg)
            {
                foreach (var packet in ViscaCommandDecoder.ExtractPackets(new List<byte>(msg)))
                    Replies.Add(ViscaCommandDecoder.Execute(m_Camera, packet));
            }
        }
    }
}
