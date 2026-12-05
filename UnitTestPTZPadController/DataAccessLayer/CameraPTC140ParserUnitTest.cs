using NSubstitute;
using NUnit.Framework;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnitTestPTZPadController.DataAccessLayer
{
    public class CameraPTC140ParserUnitTest
    {
        [SetUp]
        public void Setup()
        {
        }

        [Test]
        public void TestTally()
        {
            ISocketParser socket = new MockISocketParser(); //Substitute.For<ISocketParser>();

            CameraPTC140Parser camera = new CameraPTC140Parser();
            camera.Initialize(socket);

            camera.Connect();

            (socket as MockISocketParser).SetTestValue(0x02, 0x03);
            camera.Tally(true, false);

            (socket as MockISocketParser).SetTestValue(0x03, 0x02);
            camera.Tally(false, true);

            (socket as MockISocketParser).SetTestValue(0x03, 0x03);
            camera.Tally(false, false);

            (socket as MockISocketParser).SetTestValue(0x02, 0x03);
            camera.Tally(true, true);
        }

        [Test]
        public void TestConvertSpeed()
        {
            //Assert. ConvertSpeed(0, 0);

        }

        [Test]
        public void testConvertZoom()
        {
            CameraPTC140Parser camera = new CameraPTC140Parser();
            byte t1 = camera.ConvertZoom(0, 0x20);
            Assert.AreEqual(t1, 0x20);
            byte t2 = camera.ConvertZoom(10, 0x20);
            Assert.AreEqual(t2, 0x2F);
            byte t3 = camera.ConvertZoom(7, 0x20);
            Assert.AreEqual(t3, 0x2A);
            byte t4 = camera.ConvertZoom(1, 0x20);
            Assert.AreEqual(t4, 0x21);
            byte t11 = camera.ConvertZoom(0, 0x30);
            Assert.AreEqual(t11, 0x30);
            byte t12 = camera.ConvertZoom(10, 0x30);
            Assert.AreEqual(t12, 0x3F);
            byte t13 = camera.ConvertZoom(3, 0x30);
            Assert.AreEqual(t13, 0x34);

        }

        [TestCase((short)11, 0x20, 0x2F)]
        [TestCase((short)50, 0x20, 0x2F)]
        [TestCase((short)11, 0x30, 0x3F)]
        [TestCase((short)-1, 0x20, 0x20)]
        [TestCase((short)-1, 0x30, 0x30)]
        public void ConvertZoomClampsTheSpeedAndKeepsTheDirection(short zoomSpeed, int add, int expected)
        {
            // An unclamped speed overflowed the low nibble: Tele at speed 11 became 0x30, a Wide command.
            Assert.AreEqual(expected, new CameraPTC140Parser().ConvertZoom(zoomSpeed, (short)add));
        }

        [TestCase((short)-3, 0x01, 0x01)]
        [TestCase((short)0, 0x01, 0x01)]
        [TestCase((short)1, 0x02, 0x02)]
        [TestCase((short)5, 0x0C, 0x0A)]
        [TestCase((short)10, 0x18, 0x14)]
        [TestCase((short)42, 0x18, 0x14)]
        public void ConvertMoveSpeedStaysInTheViscaRange(short moveSpeed, int expectedPan, int expectedTilt)
        {
            // PTC-140: pan 0x01-0x18, tilt 0x01-0x14. A speed of 0x00 is refused by the camera.
            var camera = new CameraPTC140Parser();
            Assert.AreEqual(expectedPan, camera.ConvertMoveSpeed(moveSpeed, true));
            Assert.AreEqual(expectedTilt, camera.ConvertMoveSpeed(moveSpeed, false));
        }

        private static IEnumerable<TestCaseData> Frames()
        {
            TestCaseData Case(string name, Action<CameraPTC140Parser> command, params int[] frame)
                => new TestCaseData(command, frame.Select(b => (byte)b).ToArray()).SetName("Frame_" + name);

            yield return Case("Tally_red", c => c.Tally(true, false), 0x00, 0x0B, 0x81, 0x01, 0x7E, 0x01, 0x0A, 0x00, 0x02, 0x03, 0xFF);
            yield return Case("Tally_green", c => c.Tally(false, true), 0x00, 0x0B, 0x81, 0x01, 0x7E, 0x01, 0x0A, 0x00, 0x03, 0x02, 0xFF);
            yield return Case("Tally_both", c => c.Tally(true, true), 0x00, 0x0B, 0x81, 0x01, 0x7E, 0x01, 0x0A, 0x00, 0x02, 0x03, 0xFF);
            yield return Case("Tally_off", c => c.Tally(false, false), 0x00, 0x0B, 0x81, 0x01, 0x7E, 0x01, 0x0A, 0x00, 0x03, 0x03, 0xFF);
            yield return Case("Up", c => c.PanTiltUp(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x03, 0x01, 0xFF);
            yield return Case("Down", c => c.PanTiltDown(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x03, 0x02, 0xFF);
            yield return Case("Left", c => c.PanTiltLeft(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x01, 0x03, 0xFF);
            yield return Case("Right", c => c.PanTiltRight(10), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x18, 0x14, 0x02, 0x03, 0xFF);
            yield return Case("UpLeft", c => c.PanTiltUpLeft(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x01, 0x01, 0xFF);
            yield return Case("UpRight", c => c.PanTiltUpRight(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x02, 0x01, 0xFF);
            yield return Case("DownLeft", c => c.PanTiltDownLeft(5), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x0C, 0x0A, 0x01, 0x02, 0xFF);
            yield return Case("DownRight", c => c.PanTiltDownRight(15), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x18, 0x14, 0x02, 0x02, 0xFF);
            yield return Case("Right_speed0", c => c.PanTiltRight(0), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x01, 0x01, 0x02, 0x03, 0xFF);
            yield return Case("PanTiltStop", c => c.PanTiltStop(), 0x00, 0x0B, 0x81, 0x01, 0x06, 0x01, 0x01, 0x01, 0x03, 0x03, 0xFF);
            yield return Case("Home", c => c.PanTiltHome(), 0x00, 0x07, 0x81, 0x01, 0x06, 0x04, 0xFF);
            yield return Case("ZoomStop", c => c.ZoomStop(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x00, 0xFF);
            yield return Case("ZoomTele", c => c.ZoomTele(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x02, 0xFF);
            yield return Case("ZoomWide", c => c.ZoomWide(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x03, 0xFF);
            yield return Case("ZoomTeleSpeed", c => c.ZoomTele(7), 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x2A, 0xFF);
            yield return Case("ZoomWideSpeed", c => c.ZoomWide(3), 0x00, 0x08, 0x81, 0x01, 0x04, 0x07, 0x34, 0xFF);
            yield return Case("ZoomPositionInquiry", c => c.InquireZoomPosition(), 0x00, 0x07, 0x81, 0x09, 0x04, 0x47, 0xFF);
            yield return Case("FocusModeAuto", c => c.FocusModeAuto(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x38, 0x02, 0xFF);
            yield return Case("FocusModeManual", c => c.FocusModeManual(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x38, 0x03, 0xFF);
            yield return Case("FocusModeOnePush", c => c.FocusModeOnePush(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x38, 0x04, 0xFF);
            yield return Case("FocusOnePushTrigger", c => c.FocusOnePushTrigger(), 0x00, 0x08, 0x81, 0x01, 0x04, 0x18, 0x01, 0xFF);
            yield return Case("FocusModeInquiry", c => c.InquireFocusMode(), 0x00, 0x07, 0x81, 0x09, 0x04, 0x38, 0xFF);
            yield return Case("MemoryReset", c => c.CameraMemoryReset(3), 0x00, 0x09, 0x81, 0x01, 0x04, 0x3F, 0x00, 0x03, 0xFF);
            yield return Case("MemorySet", c => c.CameraMemorySet(20), 0x00, 0x09, 0x81, 0x01, 0x04, 0x3F, 0x01, 0x0F, 0xFF);
            yield return Case("MemoryRecall", c => c.CameraMemoryRecall(-2), 0x00, 0x09, 0x81, 0x01, 0x04, 0x3F, 0x02, 0x00, 0xFF);
        }

        [TestCaseSource(nameof(Frames))]
        public void CommandSendsTheExpectedViscaFrame(Action<CameraPTC140Parser> command, byte[] expected)
        {
            var socket = new RecordingSocketParser { Connected = true };
            var camera = new CameraPTC140Parser();
            camera.Initialize(socket);

            command(camera);

            Assert.AreEqual(1, socket.Sent.Count, "one frame sent");
            CollectionAssert.AreEqual(expected, socket.Sent[0]);
        }

        [Test]
        public void NothingIsSentWhenDisconnected()
        {
            var socket = new RecordingSocketParser { Connected = false };
            var camera = new CameraPTC140Parser();
            camera.Initialize(socket);

            camera.PanTiltUp(5);
            camera.ZoomTele(5);
            camera.Tally(true, false);
            camera.CameraMemoryRecall(1);

            Assert.IsEmpty(socket.Sent);
        }

        [TestCase("00-08-90-41-FF-90-51-FF", CameraReplyKind.Ok)]
        [TestCase("00-05-90-41-FF", CameraReplyKind.Ok)]
        [TestCase("00-05-90-52-FF", CameraReplyKind.Ok)]
        [TestCase("00-06-90-60-02-FF", CameraReplyKind.SyntaxError)]
        [TestCase("00-06-90-60-03-FF", CameraReplyKind.BufferFull)]
        [TestCase("00-06-90-61-41-FF", CameraReplyKind.NotExecutable)]
        [TestCase("00-06-90-62-41-FF", CameraReplyKind.NotExecutable)]
        [TestCase("00-06-90-61-04-FF", CameraReplyKind.Canceled)]
        [TestCase("00-06-90-50-02-FF", CameraReplyKind.Other)]
        [TestCase("garbage", CameraReplyKind.Other)]
        public void ClassifyReplyRecognizesTheViscaErrors(string message, CameraReplyKind expected)
        {
            // The error checks compared with "00-08-..." while an error reply is 6 bytes long ("00-06-..."), so they never matched.
            Assert.AreEqual(expected, CameraPTC140Parser.ClassifyReply(message));
        }
    }

    public class CameraPTC140ParserZoomPositionUnitTest
    {
        [TestCase("00-09-90-50-00-00-00-00-FF", 0)]
        [TestCase("00-09-90-50-04-00-00-00-FF", 0x4000)]
        [TestCase("00-09-90-50-01-02-03-04-FF", 0x1234)]
        public void ZoomPositionAnswerIsParsed(string message, int expected)
        {
            Assert.IsTrue(CameraPTC140Parser.TryParseZoomPosition(message, out var position));
            Assert.AreEqual(expected, position);
        }

        [TestCase("00-06-90-50-02-FF")]          // focus mode answer
        [TestCase("00-08-90-41-FF-90-51-FF")]    // ACK + completion
        [TestCase("00-09-90-50-10-00-00-00-FF")] // not a nibble
        [TestCase("00-09-90-60-00-00-00-00-FF")]
        [TestCase("garbage")]
        public void OtherRepliesAreNotAZoomPosition(string message)
        {
            Assert.IsFalse(CameraPTC140Parser.TryParseZoomPosition(message, out _));
        }

        [Test]
        public void CompletionMessageUpdatesTheZoomPositionAndNotifies()
        {
            var camera = new CameraPTC140Parser();
            var changed = new List<string>();
            camera.PropertyChanged += (s, e) => changed.Add(e.PropertyName);
            Assert.IsNull(camera.ZoomPosition, "unknown before the first answer");

            camera.CompletionMessage("00-09-90-50-02-00-00-00-FF");
            camera.CompletionMessage("00-08-90-41-FF-90-51-FF");

            Assert.AreEqual(0x2000, camera.ZoomPosition);
            CollectionAssert.AreEqual(new[] { nameof(CameraPTC140Parser.ZoomPosition) }, changed);
        }
    }

    public class RecordingSocketParser : ISocketParser
    {
        public List<byte[]> Sent { get; } = new List<byte[]>();
        public bool Connected { get; set; }
        public string SocketName { get; set; } = "TEST";
        public void Connect() => Connected = true;
        public void Disconnect() => Connected = false;
        public void Initialize(string name, string host, int port, IClientCallback callback) { }
        public void SendData(byte[] msg) => Sent.Add(msg);
    }

    public class MockISocketParser : ISocketParser
    {
        public bool Connected { get; set; }

        public string SocketName { get; set; }

        private byte ledRed;
        private byte ledGreen;


        public void Connect()
        {
            Connected = true;
        }

        public void Disconnect()
        {
            Connected = false;
        }

        public void Initialize(string name, string host, int port, IClientCallback callback)
        {

        }

        public void SetTestValue(byte ledRed, byte ledGreen)
        {
            this.ledRed = ledRed;
            this.ledGreen = ledGreen;
        }

        public void SendData(byte[] msg)
        {
            Assert.IsTrue(msg[8] == ledRed);
            Assert.IsTrue(msg[9] == ledGreen);
        }
    }
}