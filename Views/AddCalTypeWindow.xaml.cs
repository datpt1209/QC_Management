using System;
using System.Linq;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Views
{
    public partial class AddCalTypeWindow : Window
    {
        public int CreatedTypeId { get; private set; }
        public AddCalTypeWindow()
        {
            InitializeComponent();
            NameBox.Focus();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = string.Empty;
            var name = NameBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            {
                ErrorText.Text = "Vui lòng nhập tên loại Calib (tối đa 100 ký tự).";
                return;
            }
            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var normalized = name.ToUpperInvariant();
                if (db.CalTypes.Any(c => c.CalTypeName.Trim().ToUpper() == normalized))
                {
                    ErrorText.Text = "Tên loại Calib đã tồn tại.";
                    return;
                }
                var item = new CalType { CalTypeName = name };
                db.CalTypes.Add(item);
                db.SaveChanges();
                tx.Commit();
                CreatedTypeId = item.Id;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ErrorText.Text = "Không thể lưu loại Calib: " + ex.Message;
            }
        }
    }
}
