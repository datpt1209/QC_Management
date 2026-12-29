using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace QC_Management.Views
{
    /// <summary>
    /// Interaction logic for ExternalProgramView.xaml
    /// </summary>
    public partial class ExternalProgramView : UserControl
    {
        private async void OpenSchedule_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not QC_Management.ViewModels.ExternalProgramViewModel vm || !vm.CanOpenSchedule) return;
            if (vm.HasPendingScheduleChanges)
            {
                MessageBox.Show("Vui lòng lưu chương trình và các đợt trước khi mở kế hoạch.");
                return;
            }
            await vm.WaitForRoundsAsync();
            var round = vm.ScheduleTarget;
            int year = round?.PlanYear ?? round?.SubmissionDeadline?.Year ?? vm.SelectedProgram?.Year ?? vm.NewYear;
            int month = round?.PlanMonth ?? round?.SubmissionDeadline?.Month ?? DateTime.Today.Month;
            var window = new ExternalScheduleWindow(year, month, round?.Id);
            var owner = Window.GetWindow(this);
            if (owner != null) window.Owner = owner;
            window.ShowDialog();
            if (window.Changed) await vm.ReloadForScheduleAsync();
        }

        public ExternalProgramView()
        {
            InitializeComponent();
        }
    }
}
