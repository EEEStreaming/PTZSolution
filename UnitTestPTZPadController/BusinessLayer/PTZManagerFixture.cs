using NSubstitute;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace UnitTestPTZPadController.BusinessLayer
{
    /// <summary>
    /// A started <see cref="PTZManager"/> with substitute cameras "CAM 1".."CAM 3" and a substitute switcher.
    /// The ATEM reports <paramref name="programIndex"/> on air and <paramref name="previewIndex"/> in preview.
    /// </summary>
    internal sealed class PTZManagerFixture
    {
        public PTZManager Manager { get; }
        public List<ICameraHandler> Cameras { get; }
        public ISwitcherHandler Switcher { get; }
        public IGamePadHandler Pad { get; }
        public ConfigurationModel Configuration { get; }
        public string ConfigurationFile { get; }

        /// <summary>Temporary folder of the configuration file, deleted by <see cref="ShutDown"/>.</summary>
        public string Folder { get; }

        public PTZManagerFixture(int previewIndex = 0, int programIndex = 1, Dictionary<string, short> camSpeed = null)
        {
            var names = new[] { "CAM 1", "CAM 2", "CAM 3" };
            Configuration = new ConfigurationModel
            {
                Cameras = names.Select(n => new CameraConnexionModel { CameraName = n, CameraHost = "192.0.2.1", CameraPort = 5002 }).ToList(),
                CamSpeed = camSpeed ?? new Dictionary<string, short>()
            };

            // Focus mode changes save the configuration: not in the Configuration.json of the test folder.
            // A folder of its own: the profiles are saved next to the configuration file.
            Folder = Path.Combine(Path.GetTempPath(), "PTZManagerFixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
            ConfigurationFile = Path.Combine(Folder, "Configuration.json");
            Manager = new PTZManager();
            Manager.InitSeetings(Configuration, ConfigurationFile);

            Cameras = new List<ICameraHandler>();
            foreach (var name in names)
            {
                var cam = Substitute.For<ICameraHandler>();
                cam.CameraName.Returns(name);
                cam.ConnectTo().Returns(Task.CompletedTask);
                Cameras.Add(cam);
                Manager.AddCameraHandler(cam);
            }

            Switcher = Substitute.For<ISwitcherHandler>();
            Switcher.WaitForConnection().Returns(true);
            Switcher.FindCameraName(Arg.Any<string>()).Returns(true);
            Switcher.GetCameraPreviewName().Returns(names[previewIndex]);
            Switcher.GetCameraProgramName().Returns(names[programIndex]);
            Manager.SetSwitcherHandler(Switcher);
            Pad = Substitute.For<IGamePadHandler>();
            Manager.AddGamePad(Pad);

            Manager.StartUp();
            foreach (var cam in Cameras)
                cam.ClearReceivedCalls();
            Pad.ClearReceivedCalls();
        }

        public void ShutDown()
        {
            Manager.ShutDown();
            if (Directory.Exists(Folder))
                Directory.Delete(Folder, true);
        }
    }
}
