using PTZPadController.ViewModel;
using System;
using System.ComponentModel;
using System.Windows;

namespace PTZPadController.PresentationLayer
{
    /// <summary>Settings > Gamepads and speeds: the command of each control of a pad and the live zoom speed.</summary>
    public partial class GamePadSettingsWindow : Window
    {
        private readonly GamePadSettingsViewModel m_ViewModel;

        public GamePadSettingsWindow(GamePadSettingsViewModel viewModel)
        {
            InitializeComponent();
            m_ViewModel = viewModel;
            DataContext = viewModel;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Shows the row of the control used on the pad.
            if (e.PropertyName == nameof(GamePadSettingsViewModel.LastUsed) && m_ViewModel.LastUsed != null)
                ControlGrid.ScrollIntoView(m_ViewModel.LastUsed);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            // Ends an edit in progress in the grid before reading the choices.
            ControlGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
            if (m_ViewModel.Save())
                DialogResult = true;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            m_ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            m_ViewModel.Dispose();
        }
    }
}
