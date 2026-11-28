using Newtonsoft.Json;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PTZPadController.Simulation
{
    /// <summary>
    /// Keeps the memories of the virtual cameras between two runs, like real cameras do.
    /// Stored in its own file, never in the studio configuration.
    /// </summary>
    public sealed class CameraPresetStore
    {
        private readonly string m_FileName;
        private readonly object m_Sync = new object();
        private readonly Dictionary<string, Dictionary<int, VirtualCameraPreset>> m_Data;

        public CameraPresetStore(string fileName)
        {
            m_FileName = fileName;
            m_Data = Load(fileName);
        }

        public IDictionary<int, VirtualCameraPreset> Get(string cameraName)
        {
            lock (m_Sync)
            {
                return m_Data.TryGetValue(cameraName, out var presets)
                    ? new Dictionary<int, VirtualCameraPreset>(presets)
                    : new Dictionary<int, VirtualCameraPreset>();
            }
        }

        public void Save(string cameraName, IDictionary<int, VirtualCameraPreset> presets)
        {
            lock (m_Sync)
            {
                m_Data[cameraName] = presets.ToDictionary(p => p.Key, p => p.Value);
                if (m_FileName == null)
                    return;
                try
                {
                    File.WriteAllText(m_FileName, JsonConvert.SerializeObject(m_Data, Formatting.Indented));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    PTZLogger.Log.Warn(ex, "Unable to save the virtual camera presets in {0}", m_FileName);
                }
            }
        }

        private static Dictionary<string, Dictionary<int, VirtualCameraPreset>> Load(string fileName)
        {
            try
            {
                if (fileName != null && File.Exists(fileName))
                {
                    var data = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<int, VirtualCameraPreset>>>(File.ReadAllText(fileName));
                    if (data != null)
                        return data;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                PTZLogger.Log.Warn(ex, "Unable to read the virtual camera presets from {0}, starting without presets", fileName);
            }
            return new Dictionary<string, Dictionary<int, VirtualCameraPreset>>();
        }
    }
}
