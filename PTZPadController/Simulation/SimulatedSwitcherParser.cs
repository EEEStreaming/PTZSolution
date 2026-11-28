using GalaSoft.MvvmLight.Messaging;
using PTZPadController.DataAccessLayer;
using PTZPadController.Messages;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace PTZPadController.Simulation
{
    /// <summary>
    /// Fake ATEM Mini Pro. Replaces <see cref="AtemSwitcherParser"/> (Blackmagic COM SDK) and sends the same
    /// notifications, so <c>PTZManager</c> and the UI behave exactly as with the real switcher.
    /// The simulator window can also press the switcher buttons directly, like an operator on the hardware panel.
    /// </summary>
    public sealed class SimulatedSwitcherParser : ISwitcherParser
    {
        /// <summary>Duration of the AUTO (mix) transition, ATEM default rate 1:00.</summary>
        public const double MixDurationSeconds = 1.0;
        public const int MinimumInputs = 4;

        private readonly object m_Sync = new object();
        private readonly List<string> m_Inputs;
        private int m_Program;
        private int m_Preview;
        private bool m_Connected;
        private int m_MixTarget = -1;
        private double m_MixPosition;
        private string m_LastCameraName = string.Empty;

        public SimulatedSwitcherParser(IEnumerable<string> cameraNames)
        {
            m_Inputs = cameraNames.ToList();
            // An ATEM Mini Pro always has 4 HDMI inputs, even if fewer cameras are configured.
            for (int i = m_Inputs.Count; i < MinimumInputs; i++)
                m_Inputs.Add("HDMI " + (i + 1));

            m_Preview = 0;
            m_Program = m_Inputs.Count > 1 ? 1 : 0;
        }

        /// <summary>Raised when program, preview, transition or connection changes.</summary>
        public event EventHandler StateChanged;

        public IReadOnlyList<string> Inputs => m_Inputs;

        public int ProgramIndex { get { lock (m_Sync) return m_Program; } }
        public int PreviewIndex { get { lock (m_Sync) return m_Preview; } }
        public bool InTransition { get { lock (m_Sync) return m_MixTarget >= 0; } }
        public double TransitionPosition { get { lock (m_Sync) return m_MixTarget >= 0 ? m_MixPosition : 0; } }
        public int TransitionTargetIndex { get { lock (m_Sync) return m_MixTarget; } }

        #region ISwitcherParser

        public bool Connected { get { lock (m_Sync) return m_Connected; } }

        public bool IsConnecting => false;

        public void Connect()
        {
            lock (m_Sync)
            {
                if (m_Connected)
                    return;
                m_Connected = true;
            }
            PTZLogger.Log.Info("Simulated ATEM connected (Program: {0}, Preview: {1})", GetCameraProgramName(), GetCameraPreviewName());
            Notify(new NotificationMessage<ISwitcherParser>(this, NotificationSource.SwictcherConnected));
        }

        public void Disconnect()
        {
            lock (m_Sync)
            {
                if (!m_Connected)
                    return;
                m_Connected = false;
                m_MixTarget = -1;
            }
            Notify(new NotificationMessage<ISwitcherParser>(this, NotificationSource.SwictcherConnected));
        }

        public void SetPreviewSource(string cameraName)
        {
            int index = m_Inputs.IndexOf(cameraName);
            if (index >= 0)
                PressPreview(index);
        }

        public void StartTransition(TransitionEnum transition)
        {
            if (transition == TransitionEnum.Cut)
                PressCut();
            else if (transition == TransitionEnum.Mix)
                PressAuto();
        }

        public string GetCameraProgramName()
        {
            lock (m_Sync) return m_Inputs[m_Program];
        }

        public string GetCameraPreviewName()
        {
            lock (m_Sync) return m_Inputs[m_Preview];
        }

        public bool FindCameraName(string cameraName) => m_Inputs.Contains(cameraName);

        /// <summary>Same algorithm as <see cref="AtemSwitcherParser.NextSwitcherPreview"/>.</summary>
        public void NextSwitcherPreview(List<string> cameraNames)
        {
            if (!Connected)
                return;

            if (cameraNames.Count < 4)
                m_LastCameraName = string.Empty;

            // The real parser compares with names read before the loop (the ATEM callbacks arrive later).
            string program = GetCameraProgramName();
            string preview = GetCameraPreviewName();
            string last = m_LastCameraName;
            foreach (var name in cameraNames)
            {
                if (name != program && name != preview && name != last)
                    SetPreviewSource(name);
            }
        }

        #endregion

        #region Switcher panel

        /// <summary>Preview bus button.</summary>
        public void PressPreview(int index)
        {
            var messages = new List<object>();
            lock (m_Sync)
            {
                if (!m_Connected || m_MixTarget >= 0 || index < 0 || index >= m_Inputs.Count || index == m_Preview)
                    return;
                messages.Add(ChangePreview(index));
            }
            Notify(messages);
        }

        /// <summary>Program bus button: the source goes on air immediately.</summary>
        public void PressProgram(int index)
        {
            var messages = new List<object>();
            lock (m_Sync)
            {
                if (!m_Connected || m_MixTarget >= 0 || index < 0 || index >= m_Inputs.Count || index == m_Program)
                    return;
                messages.Add(ChangeProgram(index));
            }
            Notify(messages);
        }

        public void PressCut()
        {
            var messages = new List<object>();
            lock (m_Sync)
            {
                if (!m_Connected || m_MixTarget >= 0)
                    return;
                SwapProgramPreview(messages);
            }
            Notify(messages);
        }

        public void PressAuto()
        {
            lock (m_Sync)
            {
                if (!m_Connected || m_MixTarget >= 0)
                    return;
                m_MixTarget = m_Preview;
                m_MixPosition = 0;
            }
            RaiseStateChanged();
        }

        #endregion

        /// <summary>Advances the running mix transition. Called by the simulation clock.</summary>
        public void Advance(double dt)
        {
            var messages = new List<object>();
            lock (m_Sync)
            {
                if (m_MixTarget < 0 || dt <= 0)
                    return;

                m_MixPosition += dt / MixDurationSeconds;
                if (m_MixPosition >= 1.0)
                {
                    m_MixTarget = -1;
                    m_MixPosition = 0;
                    // Like the ATEM, program and preview are swapped when the transition ends.
                    SwapProgramPreview(messages);
                }
            }
            if (messages.Count > 0)
                Notify(messages);
            else
                RaiseStateChanged();
        }

        private void SwapProgramPreview(List<object> messages)
        {
            int newProgram = m_Preview;
            int newPreview = m_Program;
            if (newProgram != m_Program)
                messages.Add(ChangeProgram(newProgram));
            if (newPreview != m_Preview)
                messages.Add(ChangePreview(newPreview));
        }

        private object ChangeProgram(int index)
        {
            var args = new AtemSourceMessageArgs { PreviousInputName = m_Inputs[m_Program], CurrentInputName = m_Inputs[index] };
            m_Program = index;
            return new NotificationMessage<AtemSourceMessageArgs>(args, NotificationSource.ProgramSourceChanged);
        }

        private object ChangePreview(int index)
        {
            m_LastCameraName = m_Inputs[m_Preview];
            var args = new AtemSourceMessageArgs { PreviousInputName = m_Inputs[m_Preview], CurrentInputName = m_Inputs[index] };
            m_Preview = index;
            return new NotificationMessage<AtemSourceMessageArgs>(args, NotificationSource.PreviewSourceChanged);
        }

        private void Notify(object message) => Notify(new List<object> { message });

        /// <summary>Sends the notifications on the UI thread, like the real parser does.</summary>
        private void Notify(List<object> messages)
        {
            void Send()
            {
                foreach (var message in messages)
                {
                    switch (message)
                    {
                        case NotificationMessage<AtemSourceMessageArgs> source:
                            Messenger.Default.Send(source);
                            break;
                        case NotificationMessage<ISwitcherParser> connection:
                            Messenger.Default.Send(connection);
                            break;
                    }
                }
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
                Send();
            else
                dispatcher.Invoke(Send);
        }

        private void RaiseStateChanged() => Notify(new List<object>());
    }
}
