using NUnit.Framework;
using PTZPadController.BusinessLayer;
using System.Text.RegularExpressions;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class AppVersionUnitTest
    {
        [TestCase("2.2.18+970972a", "2.2.18", "970972a")]
        [TestCase("2.2.18+970972a-dirty", "2.2.18", "970972a-dirty")]
        [TestCase("0.0.0", "0.0.0", "")]
        public void SplitsTheNumberAndTheCommit(string informational, string number, string commit)
        {
            Assert.AreEqual((number, commit), AppVersion.Split(informational));
        }

        [Test]
        public void VersionComesFromGit()
        {
            // Built from the repository: git describe gives the last tag vX.Y and the commits since it.
            StringAssert.IsMatch(@"^\d+\.\d+\.\d+$", AppVersion.Number);
            Assert.AreNotEqual("0.0.0", AppVersion.Number, "git describe found no tag vX.Y");
            StringAssert.IsMatch(@"^[0-9a-f]{7,}(-dirty)?$", AppVersion.Commit);
        }

        [Test]
        public void AssemblyVersionFollowsTheNumber()
        {
            var version = typeof(AppVersion).Assembly.GetName().Version;
            Assert.AreEqual(AppVersion.Number + ".0", version.ToString());
        }
    }
}
