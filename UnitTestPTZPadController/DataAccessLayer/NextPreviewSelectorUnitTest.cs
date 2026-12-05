using NUnit.Framework;
using PTZPadController.DataAccessLayer;
using System.Collections.Generic;

namespace UnitTestPTZPadController.DataAccessLayer
{
    public class NextPreviewSelectorUnitTest
    {
        private static readonly List<string> Three = new List<string> { "CAM 1", "CAM 2", "CAM 3" };
        private static readonly List<string> Four = new List<string> { "CAM 1", "CAM 2", "CAM 3", "CAM 4" };

        [Test]
        public void ThreeCamerasTakeTheFreeOne()
        {
            Assert.AreEqual("CAM 3", NextPreviewSelector.Select(Three, "CAM 1", "CAM 2", null));
            Assert.AreEqual("CAM 2", NextPreviewSelector.Select(Three, "CAM 1", "CAM 3", null));
        }

        [Test]
        public void FourCamerasGiveOneCameraEvenWithTwoFree()
        {
            // Without a previous preview two cameras are free: only the next one after the preview is chosen.
            Assert.AreEqual("CAM 3", NextPreviewSelector.Select(Four, "CAM 1", "CAM 2", null));
            Assert.AreEqual("CAM 1", NextPreviewSelector.Select(Four, "CAM 2", "CAM 4", null));
        }

        [Test]
        public void FourCamerasSkipThePreviousPreview()
        {
            Assert.AreEqual("CAM 4", NextPreviewSelector.Select(Four, "CAM 1", "CAM 2", "CAM 3"));
        }

        [Test]
        public void PreviousPreviewIsTakenWhenItIsTheOnlyFreeCamera()
        {
            Assert.AreEqual("CAM 3", NextPreviewSelector.Select(Three, "CAM 1", "CAM 2", "CAM 3"));
        }

        [Test]
        public void NoFreeCamera()
        {
            Assert.IsNull(NextPreviewSelector.Select(new List<string> { "CAM 1", "CAM 2" }, "CAM 1", "CAM 2", null));
            Assert.IsNull(NextPreviewSelector.Select(new List<string>(), "CAM 1", "CAM 2", null));
        }

        [Test]
        public void PreviewNotACamera()
        {
            // Preview on another source (graphics, media player): the first free camera.
            Assert.AreEqual("CAM 2", NextPreviewSelector.Select(Three, "CAM 1", "MP1", null));
        }
    }
}
