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
            if (MessageBox.Show("Lịch sử dụng dữ liệu đã lưu. Nếu đang thêm/sửa chương trình hoặc đợt, hãy lưu trước. Mở lịch sẽ tải lại danh mục khi đóng cửa sổ. Tiếp tục?", "Kế hoạch ngoại kiểm", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var window = new ExternalScheduleWindow();
            var owner = Window.GetWindow(this);
            if (owner != null) window.Owner = owner;
            window.ShowDialog();
            if (DataContext is QC_Management.ViewModels.ExternalProgramViewModel vm) await vm.ReloadForScheduleAsync();
        }

        public ExternalProgramView()
        {
            InitializeComponent();
        }
    }
}
