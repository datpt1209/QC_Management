using Microsoft.EntityFrameworkCore;
using Microsoft.Reporting.WinForms;
using QC_Management.Models;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace QC_Management.Views
{
    public partial class ExternalReportArchiveWindow : Window
    {
        public ExternalReportArchiveWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => LoadSnapshots();
        }

        private void LoadSnapshots()
        {
            try
            {
                using var db = new QcManagmentContext();
                var snapshots = db.ExternalReportSnapshots
                    .AsNoTracking()
                    .OrderByDescending(item => item.CreatedAt)
                    .Take(300)
                    .ToList();

                SnapshotGrid.ItemsSource = snapshots;
                StatusText.Text = $"Hiển thị {snapshots.Count} bản báo cáo gần nhất.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Không thể tải lịch sử báo cáo.";
                MessageBox.Show($"Lỗi tải lịch sử báo cáo: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadSnapshots();

        private void OpenSelected_Click(object sender, RoutedEventArgs e)
        {
            if (SnapshotGrid.SelectedItem is not ExternalReportSnapshot snapshot)
            {
                MessageBox.Show("Vui lòng chọn một báo cáo.",
                    "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var rows = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(snapshot.DataJson)
                    ?? new List<Dictionary<string, string>>();
                var table = new DataTable("ExternalResultDataSet");

                if (rows.Count > 0)
                {
                    foreach (var column in rows[0].Keys)
                        table.Columns.Add(column, typeof(string));

                    foreach (var item in rows)
                    {
                        var row = table.NewRow();
                        foreach (DataColumn column in table.Columns)
                            row[column.ColumnName] = item.TryGetValue(column.ColumnName, out var value)
                                ? value ?? string.Empty
                                : string.Empty;
                        table.Rows.Add(row);
                    }
                }

                var reportWindow = new ExternalResultReportWindow
                {
                    Owner = this,
                    Title = $"{snapshot.ReportType} – Mã lưu: {snapshot.Id}"
                };
                reportWindow.LoadReport(table);
                reportWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể mở bản báo cáo đã lưu: {ex.Message}",
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}