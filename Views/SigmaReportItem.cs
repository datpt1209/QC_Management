namespace QC_Management.Views
{
    public sealed class SigmaReportItem
    {
        public int? DeviceId { get; set; }
        public int? TestId { get; set; }
        public int? LevelId { get; set; }
        public double? TeaValue { get; set; }
        public string Seq { get; set; } = string.Empty;
        public string DeviceName { get; set; } = string.Empty;
        public string TestName { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public string Tea { get; set; } = string.Empty;
        public string SelectedReference { get; set; } = "";
        public string[] References { get; set; } = System.Array.Empty<string>();
        public string Exclusions { get; set; } = "";
        public string Source { get; set; } = string.Empty;
        [System.Text.Json.Serialization.JsonIgnore]
        public string ReportSource { get; set; } = string.Empty;
        public string Iqc { get; set; } = string.Empty;
        public string Cv { get; set; } = string.Empty;
        public string Eqa { get; set; } = string.Empty;
        public string Bias { get; set; } = string.Empty;
        public string Sigma { get; set; } = string.Empty;
        public string Qgi { get; set; } = string.Empty;
        public string Grade { get; set; } = string.Empty;
        public string QcRules { get; set; } = string.Empty;
        public double? Score { get; set; }
        public string ReviewHint { get; set; } = string.Empty;
        public string Band { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string Trace { get; set; } = string.Empty;
        public string Coverage { get; set; } = string.Empty;
        public string Excellent { get; set; } = string.Empty;
        public string VeryGood { get; set; } = string.Empty;
        public string Good { get; set; } = string.Empty;
        public string Fair { get; set; } = string.Empty;
        public string Low { get; set; } = string.Empty;
    }
}
