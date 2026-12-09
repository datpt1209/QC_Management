using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using QC_Management.Models;

namespace QC_Management;

public partial class CalInfor
{
    public int Id { get; set; }

    public string CalLot { get; set; } = null!;

    public DateTime ExpirationDate { get; set; }

    [NotMapped] public int DaysUntilExpiration => (ExpirationDate.Date - DateTime.Today).Days;
    [NotMapped] public string ExpirationState => DaysUntilExpiration < 0 ? "Hết hạn" : DaysUntilExpiration <= 7 ? "Khẩn" : DaysUntilExpiration <= 30 ? "Sắp hết hạn" : "Còn hạn";
    [NotMapped] public string ExpirationDisplay => DaysUntilExpiration < 0 ? "Hết hạn" : DaysUntilExpiration == 0 ? "Hôm nay" : $"{DaysUntilExpiration} ngày";

    public int IdCalType { get; set; }

    // New status flag for CalInfor. When changed it should propagate to related CalDetails.
    public bool Status { get; set; } = true;

    public virtual ICollection<CalDetail> CalDetails { get; set; } = new List<CalDetail>();

    public virtual CalType IdCalTypeNavigation { get; set; } = null!;
}
