using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace QC_Management.Views
{
    public partial class TeaCatalogWindow : Window
    {
        public sealed class Draft : INotifyPropertyChanged
        {
            public string Reference { get; set; } = "";
            public string Value { get; set; } = "";
            private bool _default;
            public bool Default
            {
                get => _default;
                set { _default = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Default))); }
            }
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private readonly ObservableCollection<Draft> _rows = new();
        public List<TeaOption> Options { get; private set; } = new();

        public TeaCatalogWindow(Models.Test test, IEnumerable<TeaOption> options)
        {
            InitializeComponent();
            Heading.Text = $"Nguồn TEa · {test.Name}";
            Current.Text = $"Đang áp dụng tại Test   {test.TeaDisplay}   ·   {test.TeaReferenceLabel}";
            foreach (var option in options)
                _rows.Add(new Draft { Reference = option.Reference, Value = option.PercentText,
                    Default = option.IsDefault && option.Percent == test.TEaPercent });
            if (_rows.Count == 0)
                _rows.Add(new Draft { Value = test.TEaPercent?.ToString("G") ?? "", Default = true });
            Sources.ItemsSource = _rows;
        }

        private void AddRow(object sender, RoutedEventArgs e)
        {
            var row = new Draft { Default = _rows.Count == 0 };
            _rows.Add(row);
            Sources.ScrollIntoView(row);
        }

        private void RemoveRow(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Draft row) _rows.Remove(row);
        }

        private void Choose(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Draft row && row.Default)
                foreach (var other in _rows.Where(x => x != row)) other.Default = false;
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            var result = new List<TeaOption>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in _rows)
            {
                var name = row.Reference.Trim();
                if (name.Length == 0 || name.Length > 120 || !names.Add(name))
                {
                    Sources.ScrollIntoView(row);
                    MessageBox.Show(this, $"Dòng {result.Count + 1} cần tên nguồn riêng, dài từ 1 đến 120 ký tự.");
                    return;
                }
                try { result.Add(new TeaOption { Reference = name, PercentText = row.Value, IsDefault = row.Default }); }
                catch (FormatException ex) { Sources.ScrollIntoView(row); MessageBox.Show(this, $"{name} · {ex.Message}"); return; }
            }
            if (!result.Any(x => x.IsDefault) && MessageBox.Show(this,
                "Chưa chọn nguồn mặc định. Giữ giá trị TEa hiện tại và bỏ liên kết nguồn của xét nghiệm?",
                "Nguồn TEa", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Options = result;
            DialogResult = true;
        }
    }
}
