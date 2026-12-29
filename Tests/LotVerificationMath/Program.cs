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
Console.WriteLine("PASS: Lot verification statistical checks");
