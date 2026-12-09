using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace QC_Management.Models;

public partial class ControlInfo
{
    public int Id { get; set; }

    public string Lot { get; set; } = null!;

    public DateTime ProductionDate { get; set; }

    public DateTime ExpirationDate { get; set; }

    [NotMapped]
    public int DaysUntilExpiration => (ExpirationDate.Date - DateTime.Today).Days;

    [NotMapped]
    public string ExpirationState => DaysUntilExpiration < 0 ? "Hết hạn"
        : DaysUntilExpiration <= 7 ? "Khẩn"
        : DaysUntilExpiration <= 30 ? "Sắp hết hạn" : "Còn hạn";

    [NotMapped]
    public string ExpirationDisplay => DaysUntilExpiration < 0 ? "Hết hạn"
        : DaysUntilExpiration == 0 ? "Hôm nay"
        : $"{DaysUntilExpiration} ngày";

    public bool Status { get; set; }

    public int? IdControlType { get; set; }

    public virtual ICollection<ControlInfoDetail> ControlInfoDetails { get; set; } = new List<ControlInfoDetail>();

    public virtual ControlType? IdControlTypeNavigation { get; set; }
    public override string ToString()
    {
        return $"{Lot}";
    }
}
