using NSubstitute;
using NUnit.Framework;
using PTZPadController;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class ProfileUnitTest
    {
        private const string Pad = "Thrustmaster T.16000M";

        private static Dictionary<string, short> Speeds() => new Dictionary<string, short>
        {
            ["PanSpeedLow"] = 2,
            ["PanSpeedMedium"] = 6,
            ["PanSpeedHigh"] = 10,
            [SpeedSettings.LiveZoomFactorPercentKey] = 200,
        };

        private static List<MappCommnadModel> Cut(HIDGamePadCommands button) => new List<MappCommnadModel>
        {
            new MappCommnadModel { PTZCommand = GamePadHandlerCommands.SwitcherCut, GamePadCommand = new[] { button } }
        };

        private static ProfileStore Store(PTZManagerFixture f) => new ProfileStore(f.ConfigurationFile);

        [Test]
        public void DefaultProfileIsTheConfigurationFile()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                Assert.AreEqual(ProfileStore.DefaultName, f.Manager.ActiveProfile);
                CollectionAssert.AreEqual(new[] { ProfileStore.DefaultName }, f.Manager.Profiles);

                f.Manager.SaveLiveZoomSpeed(120, 1);

                Assert.AreEqual(120, ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile).CamSpeed[SpeedSettings.LiveZoomFactorPercentKey]);
                Assert.IsFalse(Directory.Exists(Store(f).Folder), "no profile file for the default profile");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void NewProfileCopiesTheSettingsInUseAndIsUsedAtOnce()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                f.Manager.SaveGamePadMapping(Pad, Cut(HIDGamePadCommands.Button1));
                var pad = f.Pad;

                f.Manager.CreateProfile("Alice");

                Assert.AreEqual("Alice", f.Manager.ActiveProfile);
                CollectionAssert.AreEqual(new[] { ProfileStore.DefaultName, "Alice" }, f.Manager.Profiles);
                var saved = Store(f).Load("Alice");
                Assert.AreEqual(6, saved.CamSpeed["PanSpeedMedium"]);
                Assert.AreEqual(HIDGamePadCommands.Button1, saved.GamePads.Single().MappedCommands.Single().GamePadCommand.Single());
                Assert.AreEqual("Alice", File.ReadAllText(Path.Combine(Store(f).Folder, ProfileStore.ActiveFileName)));
                pad.Received(1).ApplyProfile(Arg.Is<Dictionary<string, short>>(d => d["PanSpeedHigh"] == 10), Arg.Is<List<HIDGamePadModel>>(l => l.Single().HidDeviceName == Pad));
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ChangesGoToTheActiveProfileOnly()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                f.Manager.SaveGamePadMapping(Pad, Cut(HIDGamePadCommands.Button1));
                f.Manager.CreateProfile("Alice");

                f.Manager.SaveGamePadMapping(Pad, Cut(HIDGamePadCommands.Button7));
                f.Manager.SaveLiveZoomSpeed(300, 4);

                var alice = Store(f).Load("Alice");
                Assert.AreEqual(HIDGamePadCommands.Button7, alice.GamePads.Single().MappedCommands.Single().GamePadCommand.Single());
                Assert.AreEqual(300, alice.CamSpeed[SpeedSettings.LiveZoomFactorPercentKey]);
                var config = ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile);
                Assert.AreEqual(HIDGamePadCommands.Button1, config.GamePads.Single().MappedCommands.Single().GamePadCommand.Single());
                Assert.AreEqual(200, config.CamSpeed[SpeedSettings.LiveZoomFactorPercentKey]);
                Assert.AreEqual(f.Configuration.Cameras.Count, config.Cameras.Count, "the cameras stay in the configuration file");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SwitchingBackUsesTheSettingsOfEachProfile()
        {
            var f = new PTZManagerFixture(previewIndex: 1, programIndex: 1, camSpeed: Speeds());
            try
            {
                f.Manager.CreateProfile("Bob");
                f.Manager.SaveLiveZoomSpeed(100, 0);
                f.Manager.CameraSensitivity = 3;

                f.Manager.CameraZoomTele(9);
                f.Cameras[1].Received(1).ZoomTele(3);   // Bob: 3 x 100 %

                f.Manager.SwitchProfile(ProfileStore.DefaultName);
                f.Cameras[1].ClearReceivedCalls();
                f.Manager.CameraZoomTele(9);
                f.Cameras[1].Received(1).ZoomTele(6);   // Default: 3 x 200 %

                Assert.AreEqual(ProfileStore.DefaultName, f.Manager.ActiveProfile);
                Assert.AreEqual(ProfileStore.DefaultName, Store(f).ReadActive());
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SwitchingStopsTheMovingCamera()
        {
            var f = new PTZManagerFixture(previewIndex: 0, programIndex: 1, camSpeed: Speeds());
            try
            {
                f.Manager.CreateProfile("Bob");
                f.Manager.CameraPanTiltLeft(5);
                f.Cameras[0].ClearReceivedCalls();

                f.Manager.SwitchProfile(ProfileStore.DefaultName);

                f.Cameras[0].Received().PanTiltStop();
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void AdaptiveZoomIsSetForEachProfile()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                ConfigurationFileParser.SaveConfiguration(f.Configuration, f.ConfigurationFile);
                Assert.IsFalse(f.Manager.Speeds.PanTiltZoomCompensation, "off when the key is missing");

                f.Manager.CreateProfile("Alice");
                f.Manager.SaveLiveZoomSpeed(200, 3, true);
                Assert.IsTrue(f.Manager.Speeds.PanTiltZoomCompensation, "used at once");

                f.Manager.SwitchProfile(ProfileStore.DefaultName);
                Assert.IsFalse(f.Manager.Speeds.PanTiltZoomCompensation, "the default profile keeps it off");

                f.Manager.SwitchProfile("Alice");
                Assert.IsTrue(f.Manager.Speeds.PanTiltZoomCompensation);

                f.Manager.SaveLiveZoomSpeed(200, 3);
                Assert.IsTrue(f.Manager.Speeds.PanTiltZoomCompensation, "null leaves it as it is");
                f.Manager.SaveLiveZoomSpeed(200, 3, false);
                Assert.IsFalse(f.Manager.Speeds.PanTiltZoomCompensation);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void ActiveProfileIsUsedAtTheNextStart()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                ConfigurationFileParser.SaveConfiguration(f.Configuration, f.ConfigurationFile);
                f.Manager.CreateProfile("Alice");
                f.Manager.SaveLiveZoomSpeed(150, 2);

                var next = new PTZManager();
                next.InitSeetings(ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile), f.ConfigurationFile);

                Assert.AreEqual("Alice", next.ActiveProfile);
                Assert.AreEqual(150, next.Speeds.LiveZoomFactorPercent);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void MissingSpeedsOfAProfileComeFromTheConfiguration()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                Store(f).Save("Old", new ProfileModel { CamSpeed = new Dictionary<string, short> { ["PanSpeedHigh"] = 8 }, GamePads = null });
                var pad = f.Pad;

                f.Manager.SwitchProfile("old");   // the case of the name does not matter

                Assert.AreEqual("Old", f.Manager.ActiveProfile);
                pad.Received(1).ApplyProfile(
                    Arg.Is<Dictionary<string, short>>(d => d["PanSpeedHigh"] == 8 && d["PanSpeedLow"] == 2),
                    Arg.Any<List<HIDGamePadModel>>());
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void UnreadableOrMissingActiveProfileFallsBackToDefault()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                ConfigurationFileParser.SaveConfiguration(f.Configuration, f.ConfigurationFile);
                var store = Store(f);
                store.WriteActive("Gone");
                Assert.AreEqual(ProfileStore.DefaultName, store.ReadActive());

                File.WriteAllText(store.PathOf("Broken"), "{ not json");
                store.WriteActive("Broken");
                var next = new PTZManager();
                next.InitSeetings(ConfigurationFileParser.LoadConfigurationFile(f.ConfigurationFile), f.ConfigurationFile);

                Assert.AreEqual(ProfileStore.DefaultName, next.ActiveProfile);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(" Alice")]
        [TestCase("Alice.")]
        [TestCase("A/B")]
        [TestCase("A:B")]
        [TestCase("Default")]
        [TestCase("default")]
        [TestCase("CON")]
        [TestCase("com1")]
        [TestCase("Alice")]   // exists
        public void InvalidNamesAreRefused(string name)
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                Store(f).Save("Alice", new ProfileModel());

                Assert.IsNotNull(f.Manager.CheckNewProfileName(name));
                Assert.Throws<ArgumentException>(() => f.Manager.CreateProfile(name));
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void TooLongNameIsRefused()
        {
            var store = new ProfileStore(Path.Combine(Path.GetTempPath(), "none", "Configuration.json"));

            Assert.IsNotNull(store.CheckNewName(new string('a', ProfileStore.MaxNameLength + 1)));
            Assert.IsNull(store.CheckNewName("Emanuel - Sunday service"));
        }

        [Test]
        public void ProfilesFolderIsNextToTheConfigurationFile()
        {
            var store = new ProfileStore(Path.Combine("C:\\PTZ", "Configuration.json"));

            Assert.AreEqual(Path.Combine("C:\\PTZ", "Profiles"), store.Folder);
            Assert.AreEqual(Path.Combine("C:\\PTZ", "Profiles", "Alice.json"), store.PathOf("Alice"));
        }

        [Test]
        public void PadHandlerUsesTheProfileSpeedsAndMapping()
        {
            var hid = Substitute.For<IHIDParser>();
            var manager = Substitute.For<IPTZManager>();
            var pad = new GamePadHandler();
            pad.Initialize(hid, manager, Speeds());
            var pads = new List<HIDGamePadModel> { new HIDGamePadModel { HidDeviceName = Pad } };

            pad.ApplyProfile(new Dictionary<string, short> { ["PanSpeedLow"] = 1, ["PanSpeedMedium"] = 4, ["PanSpeedHigh"] = 8 }, pads);
            pad.CameraNextSensitivity(ButtonCommand.Down);   // from the low speed of the profile to its medium speed

            hid.Received(1).SetGamePads(pads);
            Assert.AreEqual((short)2, manager.CameraSensitivity);   // half of 4
        }
    }
}
