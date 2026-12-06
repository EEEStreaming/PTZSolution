using NSubstitute;
using NUnit.Framework;
using PTZPadController;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.ViewModel;
using System.Collections.Generic;
using System.Linq;

namespace UnitTestPTZPadController.BusinessLayer
{
    public class GamePadSettingsUnitTest
    {
        private const string Pad = "Thrustmaster T.16000M";
        private IPTZManager m_Manager;
        private IHIDParser m_Hid;

        [SetUp]
        public void Setup()
        {
            m_Manager = Substitute.For<IPTZManager>();
            m_Manager.GamePads.Returns(new List<HIDGamePadModel>
            {
                new HIDGamePadModel
                {
                    HidDeviceName = Pad,
                    MappedCommands = new List<MappCommnadModel>
                    {
                        new MappCommnadModel { PTZCommand = GamePadHandlerCommands.CameraPanTiltAxes, GamePadCommand = new[] { HIDGamePadCommands.GenericDesktopX, HIDGamePadCommands.GenericDesktopY } },
                        new MappCommnadModel { PTZCommand = GamePadHandlerCommands.SwitcherCut, GamePadCommand = new[] { HIDGamePadCommands.Button1 } },
                    }
                }
            });
            m_Hid = Substitute.For<IHIDParser>();
            m_Hid.KnownDevices.Returns(new List<string> { Pad });
        }

        private GamePadSettingsViewModel Open() => new GamePadSettingsViewModel(m_Manager, m_Hid, a => a());

        private GamePadControlRow Row(GamePadSettingsViewModel vm, HIDGamePadCommands control) => vm.Rows.Single(r => r.Control == control);

        private static GamePadControlEventArgs Control(string device, string name, double value) =>
            new GamePadControlEventArgs(device, name, GamePadMapping.ControlOf(name), value);

        [Test]
        public void ShowsTheMappingOfTheConnectedPad()
        {
            var vm = Open();

            Assert.AreEqual(Pad, vm.SelectedDevice);
            Assert.AreEqual(System.Enum.GetValues(typeof(HIDGamePadCommands)).Length, vm.Rows.Count);
            Assert.AreSame(GamePadMappingChoice.Pan, Row(vm, HIDGamePadCommands.GenericDesktopX).Choice);
            Assert.AreSame(GamePadMappingChoice.Tilt, Row(vm, HIDGamePadCommands.GenericDesktopY).Choice);
            Assert.AreEqual(GamePadHandlerCommands.SwitcherCut, Row(vm, HIDGamePadCommands.Button1).Choice.Command);
            Assert.AreSame(GamePadMappingChoice.None, Row(vm, HIDGamePadCommands.Button2).Choice);
        }

        [Test]
        public void PadSendsNoCommandWhileTheWindowIsOpen()
        {
            var vm = Open();

            Assert.IsTrue(m_Hid.CommandsSuspended);
            m_Manager.Received(1).CameraPanTiltStop();
            m_Manager.Received(1).CameraZoomStop();

            vm.Dispose();

            Assert.IsFalse(m_Hid.CommandsSuspended);
            m_Hid.Received(1).ControlChanged -= Arg.Any<System.EventHandler<GamePadControlEventArgs>>();
        }

        [Test]
        public void PressedButtonIsHighlighted()
        {
            var vm = Open();

            m_Hid.ControlChanged += Raise.EventWith(m_Hid, Control(Pad, "Button 5", 1.0));

            Assert.AreSame(Row(vm, HIDGamePadCommands.Button5), vm.LastUsed);
            Assert.IsTrue(vm.LastUsed.IsLastUsed);

            vm.ApplyControlChange(Control(Pad, "Button 5", 0.0));   // released: stays highlighted
            vm.ApplyControlChange(Control(Pad, "Button 2", 1.0));

            Assert.AreSame(Row(vm, HIDGamePadCommands.Button2), vm.LastUsed);
            Assert.IsFalse(Row(vm, HIDGamePadCommands.Button5).IsLastUsed);
        }

        [Test]
        public void AxisIsHighlightedWhenMovedFromItsRest()
        {
            var vm = Open();

            vm.ApplyControlChange(Control(Pad, "Z", 0.5));
            vm.ApplyControlChange(Control(Pad, "Z", 0.6));
            Assert.IsNull(vm.LastUsed, "Small move (noise)");

            vm.ApplyControlChange(Control(Pad, "Z", 0.9));
            Assert.AreSame(Row(vm, HIDGamePadCommands.GenericDesktopZ), vm.LastUsed);
            Assert.AreEqual(0.9, vm.LastUsed.Value);
        }

        [Test]
        public void NewPadIsOfferedWhenOneOfItsButtonsIsUsed()
        {
            var vm = Open();

            vm.ApplyControlChange(Control("New pad", "Button 1", 1.0));

            CollectionAssert.Contains(vm.Devices, "New pad");
            Assert.AreEqual(Pad, vm.SelectedDevice, "The pad shown stays");
            Assert.IsNull(vm.LastUsed, "A control of another pad is not highlighted");

            vm.SelectedDevice = "New pad";
            Assert.That(vm.Rows.All(r => r.Choice == GamePadMappingChoice.None));
        }

        [Test]
        public void SaveUsesTheMappingAtOnce()
        {
            var newPads = new List<HIDGamePadModel>();
            m_Manager.SaveGamePadMapping(Pad, Arg.Any<List<MappCommnadModel>>()).Returns(newPads);
            var vm = Open();
            Row(vm, HIDGamePadCommands.Button3).Choice = GamePadMappingChoice.Of(GamePadHandlerCommands.CameraProgramSetPreview);

            Assert.IsTrue(vm.Save());

            m_Manager.Received(1).SaveGamePadMapping(Pad, Arg.Is<List<MappCommnadModel>>(l =>
                l.Count == 3 && l.Any(c => c.PTZCommand == GamePadHandlerCommands.CameraProgramSetPreview && c.GamePadCommand.Single() == HIDGamePadCommands.Button3)));
            m_Hid.Received(1).SetGamePads(newPads);
            Assert.IsNull(vm.Error);
        }

        [Test]
        public void InvalidMappingIsNotSaved()
        {
            var vm = Open();
            Row(vm, HIDGamePadCommands.GenericDesktopY).Choice = GamePadMappingChoice.None;   // pan without tilt

            Assert.IsFalse(vm.Save());

            Assert.IsNotNull(vm.Error);
            m_Manager.DidNotReceive().SaveGamePadMapping(Arg.Any<string>(), Arg.Any<List<MappCommnadModel>>());
            m_Hid.DidNotReceive().SetGamePads(Arg.Any<List<HIDGamePadModel>>());
        }

        [Test]
        [Apartment(System.Threading.ApartmentState.STA)]
        public void WindowLoadsAndGivesThePadBackWhenClosed()
        {
            var window = new PTZPadController.PresentationLayer.GamePadSettingsWindow(Open());
            window.Close();

            Assert.IsFalse(m_Hid.CommandsSuspended);
        }

        [Test]
        public void NoPadSavesOnlyTheSpeeds()
        {
            m_Manager.GamePads.Returns(new List<HIDGamePadModel>());
            m_Hid.KnownDevices.Returns(new List<string>());
            var vm = Open();
            vm.LiveZoomFactorPercent = 150;

            Assert.IsNull(vm.SelectedDevice);
            Assert.IsTrue(vm.Save());
            Assert.IsNull(vm.Error);
            m_Manager.Received(1).SaveLiveZoomSpeed(150, SpeedSettings.DefaultLiveZoomMin, false, false);
            m_Manager.DidNotReceive().SaveGamePadMapping(Arg.Any<string>(), Arg.Any<List<MappCommnadModel>>());
        }

        [Test]
        public void ShowsAndSavesTheLiveZoomSpeed()
        {
            m_Manager.Speeds.Returns(SpeedSettings.FromConfiguration(new Dictionary<string, short>
            {
                [SpeedSettings.LiveZoomFactorPercentKey] = 250,
                [SpeedSettings.LiveZoomMinKey] = 2,
            }));
            var vm = Open();

            Assert.AreEqual(250, vm.LiveZoomFactorPercent);
            Assert.AreEqual(2, vm.LiveZoomMin);

            vm.LiveZoomFactorPercent = 9999;   // out of the slider
            vm.LiveZoomMin = 4;
            Assert.IsTrue(vm.Save());

            m_Manager.Received(1).SaveLiveZoomSpeed(GamePadSettingsViewModel.MaxLiveZoomFactorPercent, 4, false, false);
        }

        [Test]
        public void ShowsAndSavesTheAdaptiveZoom()
        {
            m_Manager.Speeds.Returns(SpeedSettings.FromConfiguration(new Dictionary<string, short>
            {
                [SpeedSettings.PanTiltZoomCompensationKey] = 1,
            }));
            var vm = Open();
            Assert.IsTrue(vm.PanTiltZoomCompensation);

            vm.PanTiltZoomCompensation = false;
            Assert.IsTrue(vm.Save());

            m_Manager.Received(1).SaveLiveZoomSpeed(Arg.Any<short>(), Arg.Any<short>(), false, Arg.Any<bool?>());
        }

        [Test]
        public void InvalidMappingSavesNoSpeed()
        {
            var vm = Open();
            Row(vm, HIDGamePadCommands.GenericDesktopY).Choice = GamePadMappingChoice.None;

            Assert.IsFalse(vm.Save());

            m_Manager.DidNotReceive().SaveLiveZoomSpeed(Arg.Any<short>(), Arg.Any<short>(), Arg.Any<bool?>(), Arg.Any<bool?>());
        }
    }
}
