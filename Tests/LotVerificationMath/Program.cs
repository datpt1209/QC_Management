using System;
using QC_Management.Services;

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static bool Close(double? x, double expected) => x.HasValue && Math.Abs(x.Value - expected) < 1e-10;
var date = new DateTime(2026, 12, 1);
var points = new[] {
    new LotObservation(date, 9),
    new LotObservation(date.AddDays(1), 10),
    new LotObservation(date.AddDays(1), 11),
    new LotObservation(date.AddDays(2), 999, Excluded: true, ExclusionReason: "Excluded test")
};
var s = LotVerificationMath.Calculate(points);
Require(s.Count == 3 && s.Days == 2, "Count/days exclude flagged points");
Require(Close(s.Mean, 10) && Close(s.Sd, 1) && Close(s.Cv, 10), "Mean, sample SD, CV");
Require(LotVerificationMath.MeetsCriteria(s, 3, 2, 10), "Boundary criterion");
Require(!LotVerificationMath.MeetsCriteria(s, 4, 2, 10), "Number criterion");
Require(!LotVerificationMath.MeetsCriteria(s, 3, 3, 10), "Days criterion");
Require(!LotVerificationMath.MeetsCriteria(s, 3, 2, 9.9), "CV criterion");
Require(LotVerificationMath.MeetsCriteria(s, 3, 2, null), "Optional CV criterion");
var empty = LotVerificationMath.Calculate(Array.Empty<LotObservation>());
Require(empty.Mean == null && empty.Sd == null && empty.Count == 0, "Empty data");
var one = LotVerificationMath.Calculate(new[] { new LotObservation(date, 1) });
Require(one.Sd == null && one.Cv == null, "One point cannot estimate SD");
var zeroSd = LotVerificationMath.Calculate(new[] { new LotObservation(date, 1), new LotObservation(date, 1) });
Require(!LotVerificationMath.MeetsCriteria(zeroSd, 2, 1, null), "Zero SD cannot be used");
var zeroMean = LotVerificationMath.Calculate(new[] { new LotObservation(date, -1), new LotObservation(date, 1) });
Require(zeroMean.Cv == null && !LotVerificationMath.MeetsCriteria(zeroMean, 2, 1, 10), "Zero Mean CV undefined");
Require(Close(LotVerificationMath.SdFromCv(120.87, 1.45), 1.752615), "Long-term CV");
try { LotVerificationMath.Calculate(new[] { new LotObservation(date, double.NaN) }); throw new Exception("Nonfinite accepted"); }
catch (ArgumentException) { }
try { LotVerificationMath.SdFromCv(120, 0); throw new Exception("Invalid CV accepted"); }
catch (ArgumentException) { }
var accepted=LotBatchPolicy.SelectedRangeIds(7,new[]{new LotBatchSelection(101,7,true,""),
    new LotBatchSelection(102,7,false,"Chưa đủ điểm"),new LotBatchSelection(103,7,true,"")},true);
Require(accepted.Length==2&&accepted[0]==101&&accepted[1]==103,"Grouped record applies only accepted rows");
void RejectBatch(LotBatchSelection[] rows,string message)
{try{LotBatchPolicy.SelectedRangeIds(7,rows,true);throw new Exception(message);}catch(ArgumentException){}}
RejectBatch(new[]{new LotBatchSelection(101,7,true,""),new LotBatchSelection(101,7,true,"")},"Duplicate range");
RejectBatch(new[]{new LotBatchSelection(101,7,true,""),new LotBatchSelection(104,8,true,"")},"Mixed device");
RejectBatch(new[]{new LotBatchSelection(101,7,false,"Not selected")},"No accepted rows");
RejectBatch(new[]{new LotBatchSelection(101,7,true,""),new LotBatchSelection(102,7,false,"")},"Unaccepted reason required");
Require(LotBatchPolicy.SelectedRangeIds(7,new[]{new LotBatchSelection(101,7,false,"")},false).Length==0,"Draft may be incomplete");
// Regression: a changed CV, method or empirical sample must not make a stale proposal eligible.
var simulatedStats = new LotStatistics(20, 10, 120, 1.2, 1);
Require(LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120, 1.8, historicalCv:1.5),
    "Initial CV-derived SD matches");
Require(!LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120, 1.8, historicalCv:1),
    "Stale 1.8 SD cannot pass after CV changes to 1%");
Require(LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120, 1.2, historicalCv:1),
    "Recalculated 1.2 SD matches");
Require(!LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 100, 1.2, historicalCv:1),
    "Changed Mean invalidates CV-derived SD");
Require(!LotVerificationMath.ProposalMatches("SD lịch sử", simulatedStats, 120, 1.8, historicalSd:1.2),
    "Changed historical SD invalidates old proposal");
Require(LotVerificationMath.ProposalMatches("SD lịch sử", simulatedStats, 120, 1.2, historicalSd:1.2),
    "Current historical SD matches");
Require(LotVerificationMath.ProposalMatches("Thực nghiệm LOT mới", simulatedStats, 120, 1.2),
    "Empirical Mean and SD match");
Require(!LotVerificationMath.ProposalMatches("Thực nghiệm LOT mới", simulatedStats, 120, 1.8),
    "Old method's SD does not match empirical statistics");
Require(!LotVerificationMath.ProposalMatches("Thực nghiệm LOT mới", simulatedStats with { Mean=121 }, 120, 1.2),
    "Changed empirical points invalidate old Mean");
Require(LotVerificationMath.ProposalMatches("Khác (giải trình)", simulatedStats, 120, 1.8),
    "Deliberate manual value allowed; rationale validated by service");
Require(!LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120, 1.8, historicalCv:0),
    "Invalid historical CV not accepted");
Require(!LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120, null, historicalCv:1),
    "Missing proposal not eligible");
Console.WriteLine("PASS: LOT statistics, grouped selection and stale-proposal guards");
