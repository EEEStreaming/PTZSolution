using System;
using System.IO;

namespace UnitTestPTZPadController
{
    /// <summary>
    /// Configuration file of a test, in the temp folder: PTZManager saves the configuration there (focus mode,
    /// presets, window positions) instead of rewriting the Configuration.json of the test folder.
    /// </summary>
    public static class TestConfigurationFile
    {
        public static string NewPath() => Path.Combine(Path.GetTempPath(), "PTZPadTest-" + Guid.NewGuid().ToString("N") + ".json");

        public static void Delete(string path)
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                File.Delete(path);
        }
    }
}
