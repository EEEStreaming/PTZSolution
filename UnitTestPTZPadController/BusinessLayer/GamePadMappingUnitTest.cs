using Newtonsoft.Json;
using NUnit.Framework;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class GamePadMappingUnitTest
    {
        private static KeyValuePair<HIDGamePadCommands, GamePadMappingChoice> Map(HIDGamePadCommands control, GamePadMappingChoice choice) =>
            new KeyValuePair<HIDGamePadCommands, GamePadMappingChoice>(control, choice);

        private static string Json(IEnumerable<MappCommnadModel> commands) =>
            JsonConvert.SerializeObject(commands.OrderBy(c => c.PTZCommand).ThenBy(c => c.GamePadCommand[0]), new Newtonsoft.Json.Converters.StringEnumConverter());

        [Test]
        public void PadsOfTheConfigurationAreKeptAsTheyAre()
        {
            // Opening the settings window and saving without change gives the same commands (grouped per command).
            // The Configuration.json of the project: the copy of the test folder is rewritten by other tests.
            string file = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "PTZPadController", "Configuration.json"));
            var cfg = ConfigurationFileParser.LoadConfigurationFile(file);
            Assert.That(cfg.GamePads, Is.Not.Empty);
            foreach (var pad in cfg.GamePads)
            {
                var commands = GamePadMapping.ToModel(GamePadMapping.FromModel(pad.MappedCommands), out string error);
                Assert.IsNull(error, pad.HidDeviceName);

                var expected = pad.MappedCommands
                    .GroupBy(c => c.PTZCommand)
                    .Select(g => new MappCommnadModel
                    {
                        PTZCommand = g.Key,
                        GamePadCommand = g.Key == GamePadHandlerCommands.CameraPanTiltAxes
                            ? g.First().GamePadCommand
                            : g.SelectMany(c => c.GamePadCommand).Distinct().OrderBy(c => c).ToArray()
                    });
                Assert.AreEqual(Json(expected), Json(commands), pad.HidDeviceName);
            }
        }

        [Test]
        public void PanAndTiltGoInOneEntryPanFirst()
        {
            var commands = GamePadMapping.ToModel(new[]
            {
                Map(HIDGamePadCommands.GenericDesktopRx, GamePadMappingChoice.Tilt),
                Map(HIDGamePadCommands.GenericDesktopZ, GamePadMappingChoice.Pan),
            }, out string error);

            Assert.IsNull(error);
            Assert.AreEqual(1, commands.Count);
            Assert.AreEqual(GamePadHandlerCommands.CameraPanTiltAxes, commands[0].PTZCommand);
            CollectionAssert.AreEqual(new[] { HIDGamePadCommands.GenericDesktopZ, HIDGamePadCommands.GenericDesktopRx }, commands[0].GamePadCommand);
        }

        [Test]
        public void PanWithoutTiltIsRefused()
        {
            var commands = GamePadMapping.ToModel(new[] { Map(HIDGamePadCommands.GenericDesktopX, GamePadMappingChoice.Pan) }, out string error);

            Assert.IsNull(commands);
            Assert.IsNotNull(error);
        }

        [Test]
        public void TwoPanAxesAreRefused()
        {
            var commands = GamePadMapping.ToModel(new[]
            {
                Map(HIDGamePadCommands.GenericDesktopX, GamePadMappingChoice.Pan),
                Map(HIDGamePadCommands.GenericDesktopZ, GamePadMappingChoice.Pan),
                Map(HIDGamePadCommands.GenericDesktopY, GamePadMappingChoice.Tilt),
            }, out string error);

            Assert.IsNull(commands);
            Assert.IsNotNull(error);
        }

        [Test]
        public void ControlsOfTheSameCommandAreGroupedAndNothingIsLeftOut()
        {
            var commands = GamePadMapping.ToModel(new[]
            {
                Map(HIDGamePadCommands.Button7, GamePadMappingChoice.Of(GamePadHandlerCommands.SwitcherCut)),
                Map(HIDGamePadCommands.Button2, GamePadMappingChoice.Of(GamePadHandlerCommands.SwitcherCut)),
                Map(HIDGamePadCommands.Button3, GamePadMappingChoice.None),
                Map(HIDGamePadCommands.Button4, null),
            }, out string error);

            Assert.IsNull(error);
            Assert.AreEqual(1, commands.Count);
            Assert.AreEqual(GamePadHandlerCommands.SwitcherCut, commands[0].PTZCommand);
            CollectionAssert.AreEqual(new[] { HIDGamePadCommands.Button2, HIDGamePadCommands.Button7 }, commands[0].GamePadCommand);
        }

        [Test]
        public void FirstCommandOfAControlWins()
        {
            // The pad sends the first command found for a control: the settings window shows that one.
            var mapping = GamePadMapping.FromModel(new List<MappCommnadModel>
            {
                new MappCommnadModel { PTZCommand = GamePadHandlerCommands.SwitcherCut, GamePadCommand = new[] { HIDGamePadCommands.Button1 } },
                new MappCommnadModel { PTZCommand = GamePadHandlerCommands.SwitcherMix, GamePadCommand = new[] { HIDGamePadCommands.Button1 } },
            });

            Assert.AreEqual(GamePadHandlerCommands.SwitcherCut, mapping[HIDGamePadCommands.Button1].Command);
        }

        [Test]
        public void EveryCommandCanBeChosen()
        {
            foreach (GamePadHandlerCommands command in System.Enum.GetValues(typeof(GamePadHandlerCommands)))
                Assert.That(GamePadMappingChoice.All.Any(c => c.Command == command), command.ToString());
            Assert.AreEqual(GamePadMappingChoice.All.Count, GamePadMappingChoice.All.Select(c => c.Label).Distinct().Count(), "Labels must differ");
        }

        [TestCase("Button 3", HIDGamePadCommands.Button3)]
        [TestCase("X", HIDGamePadCommands.GenericDesktopX)]
        [TestCase("Hat switch", HIDGamePadCommands.GenericDesktopHatSwitch)]
        [TestCase("Slider", HIDGamePadCommands.GenericDesktopSlider)]
        public void ControlsAreFoundByTheirHidName(string name, HIDGamePadCommands control)
        {
            Assert.AreEqual(control, GamePadMapping.ControlOf(name));
        }

        [Test]
        public void UnknownControlIsNull()
        {
            Assert.IsNull(GamePadMapping.ControlOf("Button 42"));
        }

        [Test]
        public void SavedMappingReplacesThePadInTheConfigurationFile()
        {
            var f = new PTZManagerFixture();
            try
            {
                f.Configuration.GamePads = new List<HIDGamePadModel>
                {
                    new HIDGamePadModel { HidDeviceName = "Pad A", MappedCommands = new List<MappCommnadModel>() },
                };
                var before = f.Configuration.GamePads;
                var cut = new List<MappCommnadModel> { new MappCommnadModel { PTZCommand = GamePadHandlerCommands.SwitcherCut, GamePadCommand = new[] { HIDGamePadCommands.Button1 } } };

                var pads = f.Manager.SaveGamePadMapping("Pad A", cut);
                pads = f.Manager.SaveGamePadMapping("Pad B", cut);

                Assert.AreNotSame(before, pads, "A new list: the HID thread may read the old one");
                Assert.AreEqual(0, before[0].MappedCommands.Count, "The old pad is not changed");
                var saved = ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile);
                CollectionAssert.AreEqual(new[] { "Pad A", "Pad B" }, saved.GamePads.Select(p => p.HidDeviceName));
                Assert.That(saved.GamePads.All(p => p.MappedCommands.Single().PTZCommand == GamePadHandlerCommands.SwitcherCut));
                Assert.AreSame(pads, f.Manager.GamePads);
            }
            finally
            {
                f.ShutDown();
            }
        }
    }
}
