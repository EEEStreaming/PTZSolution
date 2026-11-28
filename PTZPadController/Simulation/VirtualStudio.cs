using System;
using System.Collections.Generic;
using System.Linq;

namespace PTZPadController.Simulation
{
    /// <summary>A virtual camera with its network endpoint.</summary>
    public sealed class VirtualCameraRig
    {
        public VirtualCameraRig(VirtualPtzCamera camera, VirtualViscaServer server)
        {
            Camera = camera;
            Server = server;
        }

        public VirtualPtzCamera Camera { get; }
        public VirtualViscaServer Server { get; }
    }

    /// <summary>
    /// The virtual studio: cameras placed side by side at the same height (left, middle, right) in front
    /// of the stage, and a fake ATEM. Lives only in simulation mode.
    /// </summary>
    public sealed class VirtualStudio : IDisposable
    {
        /// <summary>Height of the camera lenses, in meters.</summary>
        public const double CameraHeight = 2.0;
        /// <summary>Distance between the cameras line and the front of the stage (z = 0), in meters.</summary>
        public const double CameraLineZ = 9.0;
        /// <summary>Distance between the left and the right camera, in meters.</summary>
        public const double CameraSpan = 9.0;
        /// <summary>Point of the stage the camera mounts are aimed at (pan 0 / tilt 0).</summary>
        public static readonly Vec3 StageTarget = new Vec3(0, CameraHeight, -2.0);
        public const double MountTilt = -4.0;

        private readonly List<VirtualCameraRig> m_Rigs;

        private VirtualStudio(List<VirtualCameraRig> rigs, SimulatedSwitcherParser switcher)
        {
            m_Rigs = rigs;
            Switcher = switcher;
        }

        public IReadOnlyList<VirtualCameraRig> Rigs => m_Rigs;

        public IEnumerable<VirtualPtzCamera> Cameras => m_Rigs.Select(r => r.Camera);

        public SimulatedSwitcherParser Switcher { get; }

        /// <summary>Creates the cameras in the configuration order (1 = left ... N = right) and starts their endpoints.</summary>
        public static VirtualStudio Start(IReadOnlyList<string> cameraNames, CameraPresetStore presetStore)
        {
            var rigs = new List<VirtualCameraRig>();
            for (int i = 0; i < cameraNames.Count; i++)
            {
                var camera = CreateCamera(cameraNames[i], i, cameraNames.Count);
                if (presetStore != null)
                {
                    camera.LoadPresets(presetStore.Get(camera.Name));
                    camera.PresetsChanged += (s, e) => presetStore.Save(camera.Name, camera.GetPresets());
                }
                var server = new VirtualViscaServer(camera);
                server.Plug();
                rigs.Add(new VirtualCameraRig(camera, server));
            }
            return new VirtualStudio(rigs, new SimulatedSwitcherParser(cameraNames));
        }

        public static VirtualPtzCamera CreateCamera(string name, int index, int count)
        {
            double x = count <= 1 ? 0 : -CameraSpan / 2 + CameraSpan * index / (count - 1);
            var position = new Vec3(x, CameraHeight, CameraLineZ);
            double mountYaw = Math.Atan2(StageTarget.X - x, CameraLineZ - StageTarget.Z) * 180.0 / Math.PI;
            return new VirtualPtzCamera(name, position, mountYaw, MountTilt);
        }

        /// <summary>Advances the simulation. Called on the UI thread by the simulation clock.</summary>
        public void Advance(double dt)
        {
            foreach (var rig in m_Rigs)
                rig.Camera.Update(dt);
            Switcher.Advance(dt);
        }

        public void Dispose()
        {
            foreach (var rig in m_Rigs)
                rig.Server.Dispose();
        }
    }
}
