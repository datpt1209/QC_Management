using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text.Json;

namespace QC_Management
{
    public partial class QcManagmentContext
    {
        public DbSet<TestTeaCatalog> TeaCatalogs => Set<TestTeaCatalog>();
    }

    public sealed class TeaOption
    {
        public string Reference { get; set; } = "";
        public double Percent { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string PercentText
        {
            get => Percent.ToString("G", System.Globalization.CultureInfo.CurrentCulture);
            set
            {
                if (!double.TryParse(value?.Trim().Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number <= 0)
                    throw new FormatException("TEa phải là số dương, không dùng dấu phân cách hàng nghìn.");
                Percent = number;
            }
        }
        public bool IsDefault { get; set; }
        public override string ToString() => $"{Reference}  ·  {Percent:G}%";
    }

    [Table("TestTeaCatalog", Schema = "dbo")]
    public sealed class TestTeaCatalog
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int TestId { get; set; }
        public string Sources { get; set; } = "[]";
        [Timestamp] public byte[] Revision { get; set; } = null!;
        public List<TeaOption> Read() => JsonSerializer.Deserialize<List<TeaOption>>(Sources) ?? new();

        public static Dictionary<int,List<TeaOption>> Load(QcManagmentContext db)
        {
            try { return db.TeaCatalogs.AsNoTracking().ToList().ToDictionary(x => x.TestId, x => x.Read()); }
            // Older installations still calculate using the existing numeric settings.
            catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 208) { return new(); }
        }
    }
}
