using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PTZPadController.Simulation
{
    /// <summary>
    /// Options chosen when the application starts.
    /// Without any argument the application runs in studio mode, exactly as before:
    /// real ATEM, real cameras, Configuration.json.
    /// The simulation mode is enabled only with the command line switch <c>--simulation</c>
    /// (aliases <c>--sim</c>, <c>--dev</c>) or the environment variable <c>PTZPAD_SIMULATION=1</c>.
    /// <c>--studio</c> always wins and forces the studio mode.
    /// </summary>
    public sealed class StartupOptions
    {
        public const string StudioConfigurationFile = "Configuration.json";
        public const string SimulationConfigurationFile = "Configuration.Simulation.json";
        public const string SimulationPresetsFile = "Simulation.CameraPresets.json";
        public const string EnvironmentVariable = "PTZPAD_SIMULATION";

        private static readonly string[] SimulationSwitches = { "simulation", "sim", "dev" };
        private static readonly string[] StudioSwitches = { "studio" };
        private static readonly string[] TruthyValues = { "1", "true", "yes", "on" };

        public StartupOptions(bool isSimulation)
        {
            IsSimulation = isSimulation;
        }

        /// <summary>Options of the running application. Studio mode until <see cref="Current"/> is set at startup.</summary>
        public static StartupOptions Current { get; set; } = new StartupOptions(false);

        /// <summary>True when the application runs with the virtual studio (fake ATEM + virtual cameras).</summary>
        public bool IsSimulation { get; }

        /// <summary>
        /// Configuration file used by the application. The simulation uses its own file so that
        /// presets icons and window positions saved while developing never touch the studio configuration.
        /// Studio mode keeps the historical relative path; the simulation files live next to the executable,
        /// so the simulation also works when started from another directory (dotnet run).
        /// </summary>
        public string ConfigurationFile => IsSimulation ? InApplicationDirectory(SimulationConfigurationFile) : StudioConfigurationFile;

        /// <summary>File keeping the memories of the virtual cameras.</summary>
        public string SimulationPresetsPath => InApplicationDirectory(SimulationPresetsFile);

        public static StartupOptions Parse(IEnumerable<string> args, string environmentValue)
        {
            var switches = (args ?? Enumerable.Empty<string>())
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a.Trim().TrimStart('-', '/').ToLowerInvariant())
                .ToList();

            if (switches.Any(s => StudioSwitches.Contains(s)))
                return new StartupOptions(false);

            bool simulation = switches.Any(s => SimulationSwitches.Contains(s))
                || (environmentValue != null && TruthyValues.Contains(environmentValue.Trim().ToLowerInvariant()));

            return new StartupOptions(simulation);
        }

        /// <summary>
        /// In simulation mode, creates the simulation configuration from the studio configuration the first time.
        /// Does nothing in studio mode.
        /// </summary>
        public void EnsureConfigurationFile()
        {
            if (!IsSimulation)
                return;
            string studio = InApplicationDirectory(StudioConfigurationFile);
            if (!File.Exists(ConfigurationFile) && File.Exists(studio))
                File.Copy(studio, ConfigurationFile);
        }

        private static string InApplicationDirectory(string fileName) => Path.Combine(AppContext.BaseDirectory, fileName);
    }
}
