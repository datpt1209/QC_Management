using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace QC_Management.Models;

public class ExternalError : INotifyPropertyChanged
{
    public int Id { get; set; }
    public int ExternalResultId { get; set; }
    public virtual ExternalResult ExternalResult { get; set; } = null!;
    public DateTime DetectedAt { get; set; } = DateTime.Now;
    public string? DetectedBy { get; set; }
    public string? ErrorType { get; set; }
    public string? Description { get; set; }
    private string _status = "Chờ xử lý";
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public virtual ICollection<ExternalCorrectiveAction> CorrectiveActions { get; set; } = new List<ExternalCorrectiveAction>();
}