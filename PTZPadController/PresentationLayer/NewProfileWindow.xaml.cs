using System;
using System.Windows;
using System.Windows.Controls;

namespace PTZPadController.PresentationLayer
{
    /// <summary>Settings > Profile > New profile: the name of a profile created from the settings in use.</summary>
    public partial class NewProfileWindow : Window
    {
        private readonly Func<string, string> m_CheckName;

        /// <param name="currentProfile">Profile whose settings are copied.</param>
        /// <param name="checkName">Why a name cannot be used, null when it can.</param>
        public NewProfileWindow(string currentProfile, Func<string, string> checkName)
        {
            InitializeComponent();
            m_CheckName = checkName;
            Explanation.Text = $"The new profile starts with the speeds and the gamepad mapping of the profile \"{currentProfile}\", and is used at once. The cameras and the ATEM are common to all the profiles.";
            CreateButton.IsEnabled = false;
            Loaded += (s, e) => NameBox.Focus();
        }

        /// <summary>Name entered, once the window is closed with Create.</summary>
        public string ProfileName => NameBox.Text;

        private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Empty: no message yet, only a disabled button.
            string error = string.IsNullOrEmpty(NameBox.Text) ? "" : m_CheckName(NameBox.Text);
            ErrorText.Text = error ?? "";
            CreateButton.IsEnabled = error == null;
        }

        private void Create_Click(object sender, RoutedEventArgs e)
        {
            string error = m_CheckName(NameBox.Text);
            if (error != null)
            {
                ErrorText.Text = error;
                return;
            }
            DialogResult = true;
        }
    }
}
