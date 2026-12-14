using QC_Management.Models;
using QC_Management.ViewModels;
using System;
using System.Windows;
using System.Windows.Input;

namespace QC_Management
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            if (DataContext is not MainViewModel)
                DataContext = new MainViewModel();

            LV.SelectedItem = QualityDashboardNav;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (DataContext is MainViewModel main && main.CurrentView is DeviceViewModel device && !device.CanLeave())
            {
                e.Cancel = true;
                return;
            }

            MessageBoxResult result = MessageBox.Show("Do you really want to close the application?", "Confirmation", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (result != MessageBoxResult.OK)
            {
                e.Cancel = true;
            }
        }

    }
}
