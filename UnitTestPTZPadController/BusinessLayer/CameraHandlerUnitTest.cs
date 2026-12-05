using NSubstitute;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class CameraHandlerUnitTest
    {
        private static IEnumerable<TestCaseData> PanTiltMoves()
        {
            TestCaseData Case(string name, Action<CameraHandler> move, Action<ICameraParser> expected)
                => new TestCaseData(move, expected).SetName("PanTilt_" + name);

            yield return Case("Up", h => h.PanTiltUp(4), p => p.PanTiltUp(4));
            yield return Case("Down", h => h.PanTiltDown(4), p => p.PanTiltDown(4));
            yield return Case("Left", h => h.PanTiltLeft(4), p => p.PanTiltLeft(4));
            yield return Case("Right", h => h.PanTiltRight(4), p => p.PanTiltRight(4));
            yield return Case("UpLeft", h => h.PanTiltUpLeft(4), p => p.PanTiltUpLeft(4));
            yield return Case("UpRight", h => h.PanTiltUpRight(4), p => p.PanTiltUpRight(4));
            yield return Case("DownLeft", h => h.PanTiltDownLeft(4), p => p.PanTiltDownLeft(4));
            yield return Case("DownRight", h => h.PanTiltDownRight(4), p => p.PanTiltDownRight(4));
        }

        private static IEnumerable<TestCaseData> ZoomMoves()
        {
            TestCaseData Case(string name, Action<CameraHandler> zoom, Action<ICameraParser> expected)
                => new TestCaseData(zoom, expected).SetName("Zoom_" + name);

            yield return Case("Tele", h => h.ZoomTele(), p => p.ZoomTele());
            yield return Case("Wide", h => h.ZoomWide(), p => p.ZoomWide());
            yield return Case("TeleSpeed", h => h.ZoomTele(3), p => p.ZoomTele(3));
            yield return Case("WideSpeed", h => h.ZoomWide(3), p => p.ZoomWide(3));
        }

        [TestCaseSource(nameof(PanTiltMoves))]
        public void PanTiltMoveIsSentAndRememberedUntilStop(Action<CameraHandler> move, Action<ICameraParser> expected)
        {
            var parser = Substitute.For<ICameraParser>();
            var handler = new CameraHandler();
            handler.Initialize(parser);

            move(handler);
            expected(parser.Received(1));
            Assert.IsTrue(handler.PanTileWorking);
            Assert.IsFalse(handler.ZoomWorking);

            handler.PanTiltStop();
            parser.Received(1).PanTiltStop();
            Assert.IsFalse(handler.PanTileWorking);
        }

        [TestCaseSource(nameof(ZoomMoves))]
        public void ZoomIsSentAndRememberedUntilStop(Action<CameraHandler> zoom, Action<ICameraParser> expected)
        {
            var parser = Substitute.For<ICameraParser>();
            var handler = new CameraHandler();
            handler.Initialize(parser);

            zoom(handler);
            expected(parser.Received(1));
            Assert.IsTrue(handler.ZoomWorking);
            Assert.IsFalse(handler.PanTileWorking);

            handler.ZoomStop();
            parser.Received(1).ZoomStop();
            Assert.IsFalse(handler.ZoomWorking);
        }

        [Test]
        public void WithoutParserNothingIsMarkedAsMoving()
        {
            var handler = new CameraHandler();

            handler.PanTiltUp(4);
            handler.ZoomTele(4);

            Assert.IsFalse(handler.PanTileWorking);
            Assert.IsFalse(handler.ZoomWorking);
        }
    }
}
