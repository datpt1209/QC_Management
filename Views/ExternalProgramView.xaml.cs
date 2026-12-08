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
        private void OpenSchedule_Click(object sender, RoutedEventArgs e)
        {
            var window = new ExternalScheduleWindow();
            var owner = Window.GetWindow(this);
            if (owner != null) window.Owner = owner;
            window.ShowDialog();
        }

        public ExternalProgramView()
        {
            InitializeComponent();
        }
    }
}
