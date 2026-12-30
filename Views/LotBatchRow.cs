using QC_Management.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QC_Management.Views
{
    public sealed class LotBatchRow : BaseViewModel
    {
        public LotVerificationScope Scope { get; }
        public string Test => Scope.Test;
        public string Lot => Scope.Lot == Scope.DetailLot || string.IsNullOrWhiteSpace(Scope.DetailLot)
            ? Scope.Lot : $"{Scope.Lot} / {Scope.DetailLot}";
        public string Level => Scope.Level;
        public string Unit => Scope.Unit;
        public string Manufacturer => $"{Fmt(Scope.ManufacturerMean)} / {Fmt(Scope.ManufacturerSd)}";
        public string Current => $"{Fmt(Scope.CurrentMean ?? Scope.LabMean)} / {Fmt(Scope.CurrentSd ?? Scope.LabSd)}";
        private string _method = "", _approach = "", _proposedMean = "", _proposedSd = "", _notApplied = "";
        private bool _accept;
        private List<LotObservation> _points = new();
        public string Method { get => _method; set { if(SetProperty(ref _method,value))Accept=false; } }
        public string Approach
        {
            get => _approach;
            set
            {
                if (SetProperty(ref _approach, value))
                {
                    // Changing methods must not carry a calculation made under the former method.
                    InvalidateProposal(clearMean: true);
                }
            }
        }
        public string ProposedMean
        {
            get => _proposedMean;
            set
            {
                if (SetProperty(ref _proposedMean, value))
                {
                    Accept=false;
                    if (Approach == "CV dài hạn") ProposedSd="";
                    OnPropertyChanged(nameof(ProposedRange));
                    OnPropertyChanged(nameof(ProposedMeanDisplay));
                }
            }
        }
        public string ProposedSd { get => _proposedSd; set { if (SetProperty(ref _proposedSd, value)) { Accept=false; OnPropertyChanged(nameof(ProposedRange)); OnPropertyChanged(nameof(ProposedSdDisplay)); } } }
        public bool Accept { get => _accept; set => SetProperty(ref _accept, value); }
        public string NotApplied { get => _notApplied; set => SetProperty(ref _notApplied, value); }
        public double? ManufacturerLow { get; set; }
        public double? ManufacturerHigh { get; set; }
        public string ManufacturerReference { get; set; } = "";
        private double? _historicalCv, _historicalSd;
        public double? HistoricalCv { get=>_historicalCv; set { if(SetProperty(ref _historicalCv,value)) { Accept=false; if (Approach=="CV dài hạn") InvalidateProposal(false); OnPropertyChanged(nameof(HistoricalCvText)); OnPropertyChanged(nameof(HistoricalCvDisplay)); } } }
        public double? HistoricalSd { get=>_historicalSd; set { if(SetProperty(ref _historicalSd,value)) { Accept=false; if (Approach=="SD lịch sử") InvalidateProposal(false); OnPropertyChanged(nameof(HistoricalSdText)); OnPropertyChanged(nameof(HistoricalSdDisplay)); } } }
        public string HistoricalCvText { get=>Edit(HistoricalCv); set=>HistoricalCv=Number(value,"CV dài hạn"); }
        public string HistoricalSdText { get=>Edit(HistoricalSd); set=>HistoricalSd=Number(value,"SD lịch sử"); }
        public int? MinimumCountOverride { get; set; }
        public int? MinimumDaysOverride { get; set; }
        public double? MaximumCvOverride { get; set; }
        public string Rationale { get; set; } = "";
        public List<LotObservation> Points
        {
            get => _points;
            set
            {
                // Validate the new data before replacing the existing observations.
                var calculated = LotVerificationMath.Calculate(value);
                bool changed = !_points.SequenceEqual(value);
                _points = value;
                Stats = calculated;
                NotifyStatistics();
                if (changed)
                {
                    Accept = false;
                    if (LotVerificationMath.IsDerivedApproach(Approach)) InvalidateProposal(clearMean: true);
                }
            }
        }

        private void InvalidateProposal(bool clearMean)
        {
            Accept=false;
            if (clearMean) ProposedMean="";
            ProposedSd="";
        }
        public LotStatistics Stats { get; private set; } = new(0,0,null,null,null);
        public string NDays => $"{Stats.Count} / {Stats.Days}";
        public string Mean => Fmt(Stats.Mean);
        public string Sd => Fmt(Stats.Sd);
        public string Cv => Fmt(Stats.Cv);
        public string EmpiricalRange => Range(Stats.Mean,Stats.Sd);
        public string ProposedMeanDisplay => Display(ProposedMean);
        public string ProposedSdDisplay => Display(ProposedSd);
        public string HistoricalCvDisplay => HistoricalCv.HasValue?Fmt(HistoricalCv):"";
        public string HistoricalSdDisplay => HistoricalSd.HasValue?Fmt(HistoricalSd):"";
        private static string Display(string value)
        {
            if(string.IsNullOrWhiteSpace(value))return "";
            try{return Fmt(Number(value,"Giá trị"));}catch(InvalidOperationException){return value;}
        }
        public string ProposedRange
        {
            get
            {
                try { return Range(Number(ProposedMean,"Mean"),Number(ProposedSd,"SD")); }
                catch { return "—"; }
            }
        }

        public LotBatchRow(LotVerificationScope scope, string method)
        { Scope=scope; Method=method; Approach="Thực nghiệm LOT mới"; }

        public LotBatchRow(LotBatchLine line) : this(line.Verification.Scope, line.Verification.Method)
        {
            var s=line.Verification;
            Approach=s.Approach;
            ManufacturerLow=s.ManufacturerLow; ManufacturerHigh=s.ManufacturerHigh; ManufacturerReference=s.ManufacturerReference;
            HistoricalCv=s.HistoricalCv; HistoricalSd=s.HistoricalSd; Rationale=s.RangeRationale;
            NotApplied=line.NotAppliedReason; Points=new List<LotObservation>(s.Observations);
            // Restoring a saved snapshot must preserve its exact values; set proposal after inputs.
            ProposedMean=Edit(s.ProposedMean); ProposedSd=Edit(s.ProposedSd); Accept=line.Accept;
        }

        public void RefreshStats()
        {
            Stats=LotVerificationMath.Calculate(_points);
            NotifyStatistics();
        }

        private void NotifyStatistics()
        {
            foreach (var name in new[] {nameof(NDays),nameof(Mean),nameof(Sd),nameof(Cv),nameof(EmpiricalRange)})
                OnPropertyChanged(name);
        }

        public void Propose()
        {
            double? mean=Stats.Mean, sd=null;
            if (Approach=="Thực nghiệm LOT mới") sd=Stats.Sd;
            else if (Approach=="CV dài hạn")
            {
                mean=Number(ProposedMean,"Mean đề xuất") ?? Stats.Mean;
                if (mean.HasValue && HistoricalCv.HasValue) sd=LotVerificationMath.SdFromCv(mean.Value,HistoricalCv.Value);
            }
            else if (Approach=="SD lịch sử")
            { mean=Number(ProposedMean,"Mean đề xuất") ?? Stats.Mean; sd=HistoricalSd; }
            else throw new InvalidOperationException("Nhập Mean/SD đề xuất và giải trình nguồn NSX/peer hoặc phương án khác.");
            if (!mean.HasValue || sd is not >0) throw new InvalidOperationException("Chưa đủ dữ liệu hoặc thiếu SD/CV phù hợp.");
            ProposedMean=Edit(mean); ProposedSd=Edit(sd);
        }

        public LotBatchLine Snapshot(string sop, int? minN, int? minDays, double? maxCv, string rationale,
            string nsxReference, string conclusion)
        {
            var v=new LotVerificationSnapshot(Scope,new List<LotObservation>(Points),MinimumCountOverride??minN,MinimumDaysOverride??minDays,MaximumCvOverride??maxCv,sop,conclusion,
                Method,ManufacturerLow,ManufacturerHigh,
                string.IsNullOrWhiteSpace(ManufacturerReference)?nsxReference:ManufacturerReference.Trim(),
                Number(ProposedMean,"Mean đề xuất"),Number(ProposedSd,"SD đề xuất"),
                string.IsNullOrWhiteSpace(Rationale)?rationale:Rationale.Trim(),Approach,HistoricalCv,HistoricalSd);
            return new LotBatchLine(v,Accept,NotApplied.Trim());
        }

        public bool NumericCandidate(int? n, int? days, double? cv)
        {
            try
            {
                return Scope.ExpirationDate>=DateTime.Today &&
                    LotVerificationMath.MeetsCriteria(Stats,MinimumCountOverride??n,MinimumDaysOverride??days,MaximumCvOverride??cv) &&
                    !string.IsNullOrWhiteSpace(Method) &&
                    LotVerificationMath.ProposalMatches(Approach, Stats, Number(ProposedMean,"Mean"),
                        Number(ProposedSd,"SD"), HistoricalCv, HistoricalSd);
            }
            catch { return false; }
        }

        public static string Edit(double? value) => value?.ToString("R",CultureInfo.InvariantCulture) ?? "";
        public static string Fmt(double? value) => LotBatchPresentation.Format(value,CultureInfo.CurrentCulture);
        public static string Range(double? mean,double? sd) => mean.HasValue && sd is >0
            ? $"{Fmt(mean-2*sd)} – {Fmt(mean+2*sd)}" : "—";
        public static double? Number(string text,string label)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!double.TryParse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out var d) ||
                !double.IsFinite(d)) throw new InvalidOperationException($"{label} không hợp lệ.");
            return d;
        }
        public static int? Integer(string text,string label)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!int.TryParse(text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int i))
                throw new InvalidOperationException($"{label} phải là số nguyên.");
            return i;
        }
    }
}
