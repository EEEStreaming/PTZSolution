using GalaSoft.MvvmLight.Messaging;
using NSubstitute;
using NUnit.Framework;
using PTZPadController;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using PTZPadController.ViewModel;
using System.Collections.Generic;

namespace UnitTestPTZPadController.BusinessLayer
{
    /// <summary>Vertical axis of the joystick: saved in each profile, inverted with the pad button or the pad icon.</summary>
    public class InverseYAxisUnitTest
    {
        private static Dictionary<string, short> Speeds(short? inverse = null)
        {
            var speeds = new Dictionary<string, short> { ["PanSpeedLow"] = 2, ["PanSpeedMedium"] = 6, ["PanSpeedHigh"] = 10 };
            if (inverse.HasValue)
                speeds[SpeedSettings.InverseYAxisKey] = inverse.Value;
            return speeds;
        }

        private static GamePadHandler Handler(Dictionary<string, short> speeds)
        {
            var pad = new GamePadHandler();
            pad.Initialize(Substitute.For<IHIDParser>(), Substitute.For<IPTZManager>(), speeds);
            return pad;
        }

        [Test]
        public void SettingIsOffWhenTheKeyIsMissing()
        {
            Assert.IsFalse(SpeedSettings.FromConfiguration(Speeds()).InverseYAxis);
            Assert.IsTrue(SpeedSettings.FromConfiguration(Speeds(1)).InverseYAxis);
            Assert.IsFalse(Handler(Speeds()).InverseY);
            Assert.IsTrue(Handler(Speeds(1)).InverseY, "the pad starts with the setting of the profile");
        }

        [Test]
        public void PadButtonAndInterfaceInvertTheAxisAndTellTheInterface()
        {
            var pad = Handler(Speeds());
            var received = new List<bool>();
            var recipient = new object();
            Messenger.Default.Register<NotificationMessage<IGamePadHandler>>(recipient, m =>
            {
                if (m.Notification == NotificationSource.InverseYAxis)
                    received.Add(m.Content.InverseY);
            });
            try
            {
                pad.InverseYAxis(ButtonCommand.Down);
                pad.InverseYAxis(ButtonCommand.Up);   // release: nothing
                Assert.IsTrue(pad.InverseY);
                pad.ToggleInverseY();
                Assert.IsFalse(pad.InverseY);
                CollectionAssert.AreEqual(new[] { true, false }, received);
            }
            finally
            {
                Messenger.Default.Unregister(recipient);
            }
        }

        [Test]
        public void ProfileSetsTheDirectionOfTheAxis()
        {
            var pad = Handler(Speeds());
            pad.ToggleInverseY();

            pad.ApplyProfile(Speeds(0), null);
            Assert.IsFalse(pad.InverseY);
            pad.ApplyProfile(Speeds(1), null);
            Assert.IsTrue(pad.InverseY);
        }

        [Test]
        public void PadIconInvertsTheAxis()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                f.Manager.ToggleInverseYAxis();
                f.Pad.Received(1).ToggleInverseY();

                f.Pad.InverseY.Returns(true);
                Assert.IsTrue(f.Manager.InverseYAxis);
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SettingIsSavedInTheProfileAndUsedWhenItChanges()
        {
            var f = new PTZManagerFixture(camSpeed: Speeds());
            try
            {
                f.Manager.CreateProfile("Alice");
                f.Pad.ClearReceivedCalls();

                f.Manager.SaveLiveZoomSpeed(200, 3, null, true);
                Assert.AreEqual(1, new ProfileStore(f.ConfigurationFile).Load("Alice").CamSpeed[SpeedSettings.InverseYAxisKey]);
                Assert.IsTrue(f.Manager.Speeds.InverseYAxis);
                f.Pad.Received(1).SetInverseY(true);

                f.Pad.ClearReceivedCalls();
                f.Manager.SaveLiveZoomSpeed(200, 3, null, true);
                f.Manager.SaveLiveZoomSpeed(200, 3);
                f.Pad.DidNotReceive().SetInverseY(Arg.Any<bool>());   // unchanged: the direction chosen with the button stays
                Assert.IsTrue(f.Manager.Speeds.InverseYAxis, "null leaves it as it is");

                f.Manager.SwitchProfile(ProfileStore.DefaultName);
                Assert.IsFalse(f.Manager.Speeds.InverseYAxis, "the default profile keeps it off");
            }
            finally
            {
                f.ShutDown();
            }
        }

        [Test]
        public void SettingsWindowShowsAndSavesTheSetting()
        {
            var manager = Substitute.For<IPTZManager>();
            manager.GamePads.Returns(new List<HIDGamePadModel>());
            manager.Speeds.Returns(SpeedSettings.FromConfiguration(Speeds(1)));
            var hid = Substitute.For<IHIDParser>();
            hid.KnownDevices.Returns(new List<string>());
            var vm = new GamePadSettingsViewModel(manager, hid, a => a());
            Assert.IsTrue(vm.InverseYAxis);

            vm.InverseYAxis = false;
            Assert.IsTrue(vm.Save());

            manager.Received(1).SaveLiveZoomSpeed(Arg.Any<short>(), Arg.Any<short>(), Arg.Any<bool?>(), false);
        }
    }
}
