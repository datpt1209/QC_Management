using System;

namespace QC_Management.Models;

public class ExternalReportSnapshot
{
    public int Id { get; set; }
    public string ReportType { get; set; } = null!;
    public string? ProgramName { get; set; }
    public string? RoundName { get; set; }
    public string? DeviceName { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public int RowCount { get; set; }
    public string DataJson { get; set; } = null!;
}
