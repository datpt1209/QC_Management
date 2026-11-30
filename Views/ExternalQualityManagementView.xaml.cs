using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QC_Management.Views
{
    public partial class ExternalQualityManagementView : UserControl
    {
        public ExternalQualityManagementView()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is not null &&
                DataContext.GetType().GetProperty("LoadedCommand")?.GetValue(DataContext) is ICommand command &&
                command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }
}
