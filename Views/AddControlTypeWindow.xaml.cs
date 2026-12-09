using System;
using System.Linq;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Views
{
    public partial class AddControlTypeWindow : Window
    {
        public int CreatedTypeId { get; private set; }
        public int CreatedCategoryId { get; private set; }

        public AddControlTypeWindow(int? categoryId)
        {
            InitializeComponent();
            try
            {
                using var db = new QcManagmentContext();
                CategoryBox.ItemsSource = db.Categories.AsNoTracking().OrderBy(c => c.Name).ToList();
                if (categoryId.HasValue) CategoryBox.SelectedValue = categoryId.Value;
                if (CategoryBox.SelectedIndex < 0 && CategoryBox.Items.Count > 0)
                    CategoryBox.SelectedIndex = 0;
                NameBox.Focus();
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Không tải được nhóm xét nghiệm: " + ex.Message;
                SaveButton.IsEnabled = false;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = string.Empty;
            var name = NameBox.Text.Trim();
            if (CategoryBox.SelectedValue is not int categoryId)
            {
                ErrorText.Text = "Vui lòng chọn loại xét nghiệm.";
                return;
            }
            if (string.IsNullOrWhiteSpace(name) || name.Length > 50)
            {
                ErrorText.Text = "Vui lòng nhập tên loại QC (tối đa 50 ký tự).";
                NameBox.Focus();
                return;
            }

            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                if (!db.Categories.Any(c => c.Id == categoryId))
                {
                    ErrorText.Text = "Loại xét nghiệm không còn tồn tại.";
                    return;
                }
                var normalized = name.ToUpperInvariant();
                if (db.ControlTypes.Any(c => c.IdCategory == categoryId && c.Name.Trim().ToUpper() == normalized))
                {
                    ErrorText.Text = "Tên loại QC đã tồn tại trong nhóm xét nghiệm này.";
                    return;
                }
                var item = new ControlType { Name = name, IdCategory = categoryId };
                db.ControlTypes.Add(item);
                db.SaveChanges();
                tx.Commit();
                CreatedTypeId = item.Id;
                CreatedCategoryId = categoryId;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Không thể lưu loại QC: " + ex.Message;
            }
        }
    }
}
