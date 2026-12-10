using System;
using System.Linq;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Views
{
    public partial class DeviceDetailsWindow : Window
    {
        private readonly int _deviceId;
        private Device? _original;
        private static bool Allowed => UserManager.Instance.CurrentUser is { Id: > 0 } user && user.Role != 2;

        public DeviceDetailsWindow(int deviceId)
        {
            _deviceId = deviceId;
            InitializeComponent();
            try
            {
                if (!Allowed) throw new UnauthorizedAccessException("Không có quyền quản lý thiết bị.");
                using var db = new QcManagmentContext();
                _original = db.Devices.AsNoTracking().FirstOrDefault(d => d.Id == _deviceId)
                    ?? throw new InvalidOperationException("Thiết bị không còn tồn tại.");
                DeviceSummary.Text = $"{_original.Name} · Mã: {_original.DeviceCode} · ID tích hợp: {_original.Id}";
                ManufacturerBox.Text = _original.Manufacturer ?? "";
                ModelNameBox.Text = _original.ModelName ?? "";
                SerialNumberBox.Text = _original.SerialNumber ?? "";
                CountryOfOriginBox.Text = _original.CountryOfOrigin ?? "";
                AssetNumberBox.Text = _original.AssetNumber ?? "";
                LocationBox.Text = _original.Location ?? "";
                SupplierBox.Text = _original.Supplier ?? "";
                ServiceContactBox.Text = _original.ServiceContact ?? "";
                IpAddressBox.Text = _original.IpAddress ?? "";
                DeviceNotesBox.Text = _original.DeviceNotes ?? "";
                ManufactureYearBox.Text = _original.ManufactureYear?.ToString() ?? "";
                InstallationDateBox.SelectedDate = _original.InstallationDate;
                WarrantyEndDateBox.SelectedDate = _original.WarrantyEndDate;
            }
            catch (Exception ex)
            {
                ErrorText.Text = ex.Message;
                SaveButton.IsEnabled = false;
            }
        }

        private static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = "";
            if (!Allowed || _original == null) return;
            int? year = null;
            if (!string.IsNullOrWhiteSpace(ManufactureYearBox.Text))
            {
                if (!int.TryParse(ManufactureYearBox.Text.Trim(), out var y) || y < 1900 || y > DateTime.Today.Year)
                {
                    ErrorText.Text = "Năm sản xuất không hợp lệ.";
                    return;
                }
                year = y;
            }
            try
            {
                using var db = new QcManagmentContext();
                using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                var target = db.Devices.FirstOrDefault(d => d.Id == _deviceId)
                    ?? throw new InvalidOperationException("Thiết bị không còn tồn tại.");
                // Compare original fields before saving to avoid overriding another user's edits.
                if (target.Manufacturer != _original.Manufacturer ||
                    target.ModelName != _original.ModelName ||
                    target.SerialNumber != _original.SerialNumber ||
                    target.CountryOfOrigin != _original.CountryOfOrigin ||
                    target.AssetNumber != _original.AssetNumber ||
                    target.Location != _original.Location ||
                    target.Supplier != _original.Supplier ||
                    target.ServiceContact != _original.ServiceContact ||
                    target.IpAddress != _original.IpAddress ||
                    target.DeviceNotes != _original.DeviceNotes ||
                    target.ManufactureYear != _original.ManufactureYear ||
                    target.InstallationDate != _original.InstallationDate ||
                    target.WarrantyEndDate != _original.WarrantyEndDate)
                    throw new InvalidOperationException("Hồ sơ đã được cập nhật từ máy khác. Đóng và mở lại trước khi sửa.");
                target.Manufacturer = Optional(ManufacturerBox.Text);
                target.ModelName = Optional(ModelNameBox.Text);
                target.SerialNumber = Optional(SerialNumberBox.Text);
                target.CountryOfOrigin = Optional(CountryOfOriginBox.Text);
                target.AssetNumber = Optional(AssetNumberBox.Text);
                target.Location = Optional(LocationBox.Text);
                target.Supplier = Optional(SupplierBox.Text);
                target.ServiceContact = Optional(ServiceContactBox.Text);
                target.IpAddress = Optional(IpAddressBox.Text);
                target.DeviceNotes = Optional(DeviceNotesBox.Text);
                target.ManufactureYear = year;
                target.InstallationDate = InstallationDateBox.SelectedDate?.Date;
                target.WarrantyEndDate = WarrantyEndDateBox.SelectedDate?.Date;
                if (!Allowed) return;
                db.SaveChanges();
                tx.Commit();
                MessageBox.Show("Đã lưu thông tin chi tiết thiết bị.", "Thông báo");
                DialogResult = true;
            }
            catch (Exception ex) { ErrorText.Text = "Không thể lưu: " + ex.Message; }
        }
    }
}
