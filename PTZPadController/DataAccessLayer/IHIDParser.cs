// Licensed under the Apache License, Version 2.0 (the "License").
// See the LICENSE file in the project root for more information.

using PTZPadController.DataAccessLayer;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PTZPadController
{
    public interface IHIDParser
    {
        Task ExecuteAsync(CancellationToken token = default);
        void StopAsync();

        bool Connected { get; }

        /// <summary>A control of any pad (configured or not) changed. Raised on the HID thread.</summary>
        event EventHandler<GamePadControlEventArgs> ControlChanged;

        /// <summary>Names of the pads seen since the start (connected, or a control used).</summary>
        IReadOnlyList<string> KnownDevices { get; }

        /// <summary>While true the pads send no command (settings window open); <see cref="ControlChanged"/> still comes.</summary>
        bool CommandsSuspended { get; set; }

        /// <summary>Replaces the mapping of the pads, used from the next change of a control.</summary>
        void SetGamePads(List<HIDGamePadModel> gamePads);
    }

    public class GamePadControlEventArgs : EventArgs
    {
        public GamePadControlEventArgs(string deviceName, string controlName, HIDGamePadCommands? control, double value)
        {
            DeviceName = deviceName;
            ControlName = controlName;
            Control = control;
            Value = value;
        }

        public string DeviceName { get; }

        /// <summary>Name given by the HID library ("Button 3", "X", "Hat switch"...).</summary>
        public string ControlName { get; }

        /// <summary>The control, null when it cannot be mapped.</summary>
        public HIDGamePadCommands? Control { get; }

        /// <summary>0..1 (buttons: 1 pressed, 0 released). NaN for a released hat switch.</summary>
        public double Value { get; }
    }
}
