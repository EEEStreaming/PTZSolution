using System;
using System.Collections.Generic;

namespace PTZPadController.DataAccessLayer
{
    /// <summary>Camera put in preview by the "next camera" command (ATEM and simulated switcher).</summary>
    public static class NextPreviewSelector
    {
        /// <summary>
        /// The first camera after the preview one (in the order of the list, going round) that is neither on air
        /// nor in preview, and not the camera that was in preview before when there is another choice.
        /// Null when no camera is free.
        /// </summary>
        public static string Select(IList<string> cameraNames, string program, string preview, string lastPreview)
        {
            if (cameraNames == null || cameraNames.Count == 0)
                return null;
            int start = cameraNames.IndexOf(preview) + 1;   // 0 when the preview is not a camera
            string fallback = null;
            for (int i = 0; i < cameraNames.Count; i++)
            {
                string name = cameraNames[(start + i) % cameraNames.Count];
                if (name == program || name == preview)
                    continue;
                if (!string.IsNullOrEmpty(lastPreview) && name == lastPreview)
                {
                    fallback ??= name;
                    continue;
                }
                return name;
            }
            return fallback;
        }
    }
}
