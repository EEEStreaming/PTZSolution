using System;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PTZPadController.DataAccessLayer
{
    public class CameraConnexionModel
    {
        public string CameraName { get; set; }
        public string CameraHost { get; set; }
        public int CameraPort { get; set; }

        public ECameraFocusMode FocusMode { get; set; }

        /// <summary>Focus position sent for the farthest focus (slider on Far). Missing: <see cref="FocusRange.DefaultFar"/>.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? FocusPositionFar { get; set; }

        /// <summary>Focus position sent for the nearest focus (slider on Near). Missing: <see cref="FocusRange.DefaultNear"/>.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? FocusPositionNear { get; set; }

        public List<PresetIconSettingModel> PresetIcons { get; set; }

        public CameraConnexionModel()
        {
            PresetIcons = new List<PresetIconSettingModel>();
        }
    }


    public enum ECameraFocusMode
    {
        //Unknown,
        Auto,
        Manual,
        OnePush
    }
}
