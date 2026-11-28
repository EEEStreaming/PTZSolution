using NUnit.Framework;
using PTZPadController.Simulation;

namespace UnitTestPTZPadController.Simulation
{
    public class StartupOptionsUnitTest
    {
        [Test]
        public void NoArgumentIsStudioMode()
        {
            var options = StartupOptions.Parse(new string[0], null);

            Assert.IsFalse(options.IsSimulation);
            Assert.AreEqual("Configuration.json", options.ConfigurationFile);
        }

        [TestCase("--simulation")]
        [TestCase("--sim")]
        [TestCase("--dev")]
        [TestCase("/simulation")]
        [TestCase("-SIMULATION")]
        public void SimulationSwitchEnablesSimulation(string argument)
        {
            var options = StartupOptions.Parse(new[] { argument }, null);

            Assert.IsTrue(options.IsSimulation);
            Assert.AreEqual("Configuration.Simulation.json", System.IO.Path.GetFileName(options.ConfigurationFile));
            Assert.AreNotEqual("Configuration.json", System.IO.Path.GetFileName(options.ConfigurationFile));
        }

        [TestCase("1", true)]
        [TestCase("true", true)]
        [TestCase("YES", true)]
        [TestCase("0", false)]
        [TestCase("", false)]
        [TestCase("no", false)]
        public void EnvironmentVariableEnablesSimulation(string value, bool expected)
        {
            Assert.AreEqual(expected, StartupOptions.Parse(new string[0], value).IsSimulation);
        }

        [Test]
        public void StudioSwitchWinsOverEverything()
        {
            var options = StartupOptions.Parse(new[] { "--simulation", "--studio" }, "1");

            Assert.IsFalse(options.IsSimulation);
        }

        [Test]
        public void UnknownArgumentsAreIgnored()
        {
            Assert.IsFalse(StartupOptions.Parse(new[] { "--verbose", "foo" }, null).IsSimulation);
        }
    }
}
