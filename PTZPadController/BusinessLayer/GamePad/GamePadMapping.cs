using PTZPadController.Common;
using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PTZPadController.BusinessLayer
{
    /// <summary>
    /// What a control of the pad does, as chosen in the settings window: nothing, a command of the software,
    /// or one of the two axes of <see cref="GamePadHandlerCommands.CameraPanTiltAxes"/> (pan first, tilt second).
    /// </summary>
    public sealed class GamePadMappingChoice
    {
        private GamePadMappingChoice(string label, GamePadHandlerCommands? command, int axis = -1)
        {
            Label = label;
            Command = command;
            Axis = axis;
        }

        public string Label { get; }

        /// <summary>The command, null for "nothing".</summary>
        public GamePadHandlerCommands? Command { get; }

        /// <summary>For the pan/tilt axes: 0 pan, 1 tilt (order of the controls in the configuration). -1 otherwise.</summary>
        public int Axis { get; }

        public override string ToString() => Label;

        public static readonly GamePadMappingChoice None = new GamePadMappingChoice("—", null);
        public static readonly GamePadMappingChoice Pan = new GamePadMappingChoice("Pan (axe horizontal)", GamePadHandlerCommands.CameraPanTiltAxes, 0);
        public static readonly GamePadMappingChoice Tilt = new GamePadMappingChoice("Tilt (axe vertical)", GamePadHandlerCommands.CameraPanTiltAxes, 1);

        private static readonly Dictionary<GamePadHandlerCommands, string> Labels = new Dictionary<GamePadHandlerCommands, string>
        {
            [GamePadHandlerCommands.CameraZoomAxe] = "Zoom (axe ou chapeau)",
            [GamePadHandlerCommands.CameraSetSensitivity] = "Vitesse (curseur)",
            [GamePadHandlerCommands.CameraNextSensitivity] = "Vitesse suivante",
            [GamePadHandlerCommands.CameraPreset1] = "Preset 1",
            [GamePadHandlerCommands.CameraPreset2] = "Preset 2",
            [GamePadHandlerCommands.CameraPreset3] = "Preset 3",
            [GamePadHandlerCommands.CameraPreset4] = "Preset 4",
            [GamePadHandlerCommands.CameraPreset5] = "Preset 5",
            [GamePadHandlerCommands.CameraPreset6] = "Preset 6",
            [GamePadHandlerCommands.CameraPreset7] = "Preset 7",
            [GamePadHandlerCommands.CameraPreset8] = "Preset 8",
            [GamePadHandlerCommands.CameraProgramSetPreview] = "Live tracking",
            [GamePadHandlerCommands.CameraNextPreview] = "Caméra suivante en preview",
            [GamePadHandlerCommands.Camera1SetPreview] = "Caméra 1 en preview",
            [GamePadHandlerCommands.Camera2SetPreview] = "Caméra 2 en preview",
            [GamePadHandlerCommands.Camera3SetPreview] = "Caméra 3 en preview",
            [GamePadHandlerCommands.Camera4SetPreview] = "Caméra 4 en preview",
            [GamePadHandlerCommands.SwitcherCut] = "Cut",
            [GamePadHandlerCommands.SwitcherMix] = "Mix",
            [GamePadHandlerCommands.CameraFocusAutoMode] = "Focus auto",
            [GamePadHandlerCommands.CameraFocusOnePushMode] = "Focus one push",
            [GamePadHandlerCommands.CameraFocusAutoOnePushSwitchMode] = "Focus auto / one push",
            [GamePadHandlerCommands.CameraFocusOnePushTriger] = "Déclencher le one push",
            [GamePadHandlerCommands.InverseYAxis] = "Inverser l'axe vertical",
        };

        /// <summary>All the choices, in the order of the list of the settings window.</summary>
        public static readonly IReadOnlyList<GamePadMappingChoice> All = BuildAll();

        private static IReadOnlyList<GamePadMappingChoice> BuildAll()
        {
            var all = new List<GamePadMappingChoice> { None, Pan, Tilt };
            all.AddRange(Labels.Select(l => new GamePadMappingChoice(l.Value, l.Key)));
            // A command added to the enum later is still offered, with its name.
            all.AddRange(Enum.GetValues(typeof(GamePadHandlerCommands)).Cast<GamePadHandlerCommands>()
                .Where(c => c != GamePadHandlerCommands.CameraPanTiltAxes && !Labels.ContainsKey(c))
                .Select(c => new GamePadMappingChoice(c.ToString(), c)));
            return all;
        }

        /// <summary>The choice of a command (not the pan/tilt axes).</summary>
        public static GamePadMappingChoice Of(GamePadHandlerCommands command) => All.First(c => c.Command == command && c.Axis < 0);
    }

    /// <summary>
    /// Converts the commands of a pad of the configuration (GamePads section of Configuration.json)
    /// into one choice per control of the pad, and back.
    /// </summary>
    public static class GamePadMapping
    {
        /// <summary>The choice of each control mapped in the configuration. Unmapped controls are missing.</summary>
        public static Dictionary<HIDGamePadCommands, GamePadMappingChoice> FromModel(IEnumerable<MappCommnadModel> commands)
        {
            var mapping = new Dictionary<HIDGamePadCommands, GamePadMappingChoice>();
            foreach (var cmd in commands ?? Enumerable.Empty<MappCommnadModel>())
            {
                var controls = cmd.GamePadCommand ?? Array.Empty<HIDGamePadCommands>();
                for (int i = 0; i < controls.Length; i++)
                {
                    // The pad uses the first command found for a control: keep that one.
                    if (mapping.ContainsKey(controls[i]))
                        continue;
                    if (cmd.PTZCommand == GamePadHandlerCommands.CameraPanTiltAxes)
                    {
                        if (i < 2)
                            mapping[controls[i]] = i == 0 ? GamePadMappingChoice.Pan : GamePadMappingChoice.Tilt;
                    }
                    else
                        mapping[controls[i]] = GamePadMappingChoice.Of(cmd.PTZCommand);
                }
            }
            return mapping;
        }

        /// <summary>
        /// Commands of the configuration for the choices: one entry per command with its controls (pan and tilt
        /// in one entry, pan first). Null with <paramref name="error"/> when the mapping cannot be used.
        /// </summary>
        public static List<MappCommnadModel> ToModel(IEnumerable<KeyValuePair<HIDGamePadCommands, GamePadMappingChoice>> mapping, out string error)
        {
            var chosen = mapping.Where(m => m.Value != null && m.Value.Command != null).OrderBy(m => m.Key).ToList();

            var pan = chosen.Where(m => m.Value == GamePadMappingChoice.Pan).Select(m => m.Key).ToList();
            var tilt = chosen.Where(m => m.Value == GamePadMappingChoice.Tilt).Select(m => m.Key).ToList();
            if (pan.Count > 1 || tilt.Count > 1)
            {
                error = "Un seul axe pour le pan et un seul pour le tilt.";
                return null;
            }
            if (pan.Count != tilt.Count)
            {
                error = "Le pan et le tilt vont ensemble : choisis un axe pour chacun, ou aucun.";
                return null;
            }

            var result = new List<MappCommnadModel>();
            if (pan.Count == 1)
                result.Add(new MappCommnadModel { PTZCommand = GamePadHandlerCommands.CameraPanTiltAxes, GamePadCommand = new[] { pan[0], tilt[0] } });

            foreach (var group in chosen.Where(m => m.Value.Axis < 0).GroupBy(m => m.Value.Command.Value).OrderBy(g => g.Key))
                result.Add(new MappCommnadModel { PTZCommand = group.Key, GamePadCommand = group.Select(m => m.Key).ToArray() });

            error = null;
            return result;
        }

        /// <summary>The control of the pad named <paramref name="controlName"/> by the HID library ("Button 3", "X"...).</summary>
        public static HIDGamePadCommands? ControlOf(string controlName)
        {
            foreach (HIDGamePadCommands control in Enum.GetValues(typeof(HIDGamePadCommands)))
            {
                if (control.GetDescription() == controlName)
                    return control;
            }
            return null;
        }
    }
}
