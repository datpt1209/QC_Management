using System;
using System.Collections.Generic;

namespace QC_Management.Models;

public partial class Device:BaseViewModel
{
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public int AssignedTestCount => DeviceTests.Count;

    public const string Active = "Active";
    public const string Maintenance = "Maintenance";
    public const string Inactive = "Inactive";

    public string? Manufacturer { get; set; }
    public string? ModelName { get; set; }
    public string? SerialNumber { get; set; }
    public string? CountryOfOrigin { get; set; }
    public string? AssetNumber { get; set; }
    public string? Location { get; set; }
    public string? Supplier { get; set; }
    public string? ServiceContact { get; set; }
    public string? IpAddress { get; set; }
    public string? DeviceNotes { get; set; }
    public int? ManufactureYear { get; set; }
    public DateTime? InstallationDate { get; set; }
    public DateTime? WarrantyEndDate { get; set; }

    public string? DeviceCode { get; set; }
    public string DeviceStatus { get; set; } = Active;

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string StatusLabel => DeviceStatus switch
    {
        Maintenance => "Bảo trì",
        Inactive => "Ngừng sử dụng",
        Active => "Hoạt động",
        _ => "Không xác định"
    };

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string ChartLabel => DeviceStatus == Active ? Name : $"{Name} · {StatusLabel}";

    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public int? IdCategory { get; set; }

    public virtual ICollection<CalDetail> CalDetails { get; set; } = new List<CalDetail>();

    public virtual ICollection<CalResult> CalResults { get; set; } = new List<CalResult>();

    public virtual ICollection<ControlInfoDetail> ControlInfoDetails { get; set; } = new List<ControlInfoDetail>();

    public virtual ICollection<DeviceTest> DeviceTests { get; set; } = new List<DeviceTest>();

    public virtual Category? IdCategoryNavigation { get; set; }

    public virtual ICollection<ReCalResult> ReCalResults { get; set; } = new List<ReCalResult>();

    public virtual ICollection<ReResult> ReResults { get; set; } = new List<ReResult>();

    public virtual ICollection<Result> Results { get; set; } = new List<Result>();
}
