using System.Windows.Controls;

namespace QC_Management.Views
{
    public partial class ExternalQualityManagementView : UserControl
    {
        public ExternalQualityManagementView()
        {
            InitializeComponent();
        }

        private void ActionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // The selected action is handled by the ViewModel binding.
        }
    }
}
