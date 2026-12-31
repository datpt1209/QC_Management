using System.Linq;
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
var coverage=LotVerificationMath.Coverage(points);
Require(coverage.Count==3&&coverage.Days==2&&coverage.Meets(3,2),"Picker counts only included observations and distinct days");
Require(!coverage.Meets(4,2)&&!coverage.Meets(3,3),"Picker enforces both minimums separately");
var manySameDay=new LotObservation[20];
for(int i=0;i<manySameDay.Length;i++)manySameDay[i]=new LotObservation(date.AddMinutes(i),10);
Require(!LotVerificationMath.Coverage(manySameDay).Meets(20,20),"20 measurements on one day cannot meet 20-day requirement");
var enough=new LotObservation[20];
for(int i=0;i<enough.Length;i++)enough[i]=new LotObservation(date.AddDays(i),10);
Require(LotVerificationMath.Coverage(enough).Meets(20,20),"20 points on 20 days eligible for selection; SD/CV assessed later");
enough[0]=enough[0] with {Excluded=true};
Require(!LotVerificationMath.Coverage(enough).Meets(20,20),"Excluded IQC cannot supply missing count/day");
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
// All groups must not be confused with uncategorized tests; status remains independent.
var catalogRows=new (int? Category,bool Assigned)[138];
for(int i=0;i<catalogRows.Length;i++)catalogRows[i]=(i%5+1,i<37);
int visible=0,assignedVisible=0,unassignedVisible=0;
foreach(var r in catalogRows)
{
    if(DeviceAssignmentPolicy.MatchesGroup(r.Category,null,true))
    {
        visible++;
        if(DeviceAssignmentPolicy.MatchesStatus(r.Assigned,"Đã gán"))assignedVisible++;
        if(DeviceAssignmentPolicy.MatchesStatus(r.Assigned,"Chưa gán"))unassignedVisible++;
    }
}
Require(visible==138&&assignedVisible==37&&unassignedVisible==101,"All-group filters include all assigned and unassigned tests");
Require(!DeviceAssignmentPolicy.MatchesGroup(1,null,false)&&DeviceAssignmentPolicy.MatchesGroup(null,null,false),"Uncategorized distinct from All");
Require(DeviceAssignmentPolicy.MatchesGroup(2,2,false)&&!DeviceAssignmentPolicy.MatchesGroup(1,2,false),"Specific group still filters");
Require(DeviceAssignmentPolicy.MethodChanged("", "Đo quang")&&!DeviceAssignmentPolicy.MethodChanged("Đo quang"," Đo quang "),"Inline method edits tracked, whitespace ignored");
Require(DeviceAssignmentPolicy.MethodChanged("Đo quang",""),"Clearing an existing method is a change, not silent deletion");
// Reusing the catalog never rewrites a submitted/approved or historical method.
Require(LotBatchPolicy.ResolveAnalyticalMethod("","Đo quang",true)=="Đo quang","Fill a missing editable method");
Require(LotBatchPolicy.ResolveAnalyticalMethod("Enzym","Đo quang",true)=="Enzym","Do not silently replace a recorded draft method");
Require(LotBatchPolicy.ResolveAnalyticalMethod("Enzym","Đo quang",true,true)=="Đo quang","Explicit replacement in editable draft");
Require(LotBatchPolicy.ResolveAnalyticalMethod("Enzym","Đo quang",false,true)=="Enzym","Submitted method immutable");
Require(LotBatchPolicy.ResolveAnalyticalMethod("Enzym",null,true,true)=="Enzym","Missing catalog does not erase method");
// Drafts can be incomplete; sending must report every missing required field.
Require(LotBatchPolicy.SubmissionHeaderIssues("",20,20,"").Length==2,"Missing SOP and comment reported");
Require(LotBatchPolicy.SubmissionHeaderIssues("SOP-IQC",null,null,"Đạt").Length==2,"Missing counts reported");
Require(LotBatchPolicy.SubmissionHeaderIssues("SOP-IQC",1,0,"Đạt").Length==2,"Invalid counts reported");
Require(LotBatchPolicy.SubmissionHeaderIssues("SOP-IQC",30,15,"Đạt").Length==0,"Custom minimum counts accepted");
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
// Round only the visible text, never the numbers used for proposed limit validation.
var invariant=System.Globalization.CultureInfo.InvariantCulture;
Require(LotBatchPresentation.Format(1.752615, invariant)=="1.753", "Three decimal display");
Require(LotBatchPresentation.Format(12.5, invariant)=="12.5", "Trim insignificant zeros");
Require(LotBatchPresentation.Format(0.0001, invariant)=="<0.001", "Nonzero SD is not represented as zero");
Require(LotBatchPresentation.Format(-0.0001, invariant)==">−0.001", "Negative near-zero value is not zero");
Require(LotBatchPresentation.Format(1.752615, System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))=="1,753", "Respect culture");
var exactSd=LotVerificationMath.SdFromCv(120.87,1.45);
Require(LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120.87,exactSd,historicalCv:1.45), "Keep full precision");
Require(!LotVerificationMath.ProposalMatches("CV dài hạn", simulatedStats, 120.87,1.753,historicalCv:1.45), "Do not use rounded display values as calculation inputs");
var note=LotBatchPresentation.MergeNotes("Đạt","Căn cứ riêng","IFU 123");
Require(note.Contains("Đạt")&&note.Contains("Căn cứ riêng")&&note.Contains("IFU 123"),"Preserve legacy notes");
Require(LotBatchPresentation.MergeNotes(note,note,"IFU 123")==note,"Reload new combined note without duplication");
Require(LotBatchPresentation.MergeNotes("Đạt","Đạt",LotBatchPresentation.DefaultManufacturerReference)=="Đạt","One note, no default-source repetition");
Console.WriteLine("PASS: LOT statistics, grouped selection, stale-proposal guards, decimal display and notes");

// Retrospective range correction is limited to the explicitly selected source LOT and exact scope.
var sourceRange=new HistoricalRange(101,7,42,1,"AU5800","Na","Level 1","LOT-OLD","L1-OLD",
    date.AddDays(-60),date.AddDays(30),120,2,date.AddDays(-1));
var actualRange=sourceRange with {Id=102,Lot="LOT-NEW",DetailLot="L1-NEW",Production=date,Expiration=date.AddDays(60),Mean=125,Sd=1.5};
var point=new HistoricalQcPoint(500,7,42,1,101,date.AddDays(2).AddHours(12),2,128,120,2,4,date.AddDays(2),false,true,false,"1_3s",1);
var begin=date;var until=date.AddDays(5);var current=date.AddDays(10);
var retro=RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point,begin,until,current);
Require(retro.CanApply && Close(retro.NewZ,2),"Correct LOT target recomputes Z-score");
Require(retro.Before==point&&retro.Before.DetailId==101&&retro.Before.Value==128&&retro.Before.ErrorCount==1,"Original data and CAPA evidence retained");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point with {DetailId=103},begin,until,current).CanApply,"Different source LOT rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {LevelId=2},point,begin,until,current).CanApply,"Different target level rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point with {TestId=43},begin,until,current).CanApply,"Different test rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point with {RunAt=until},begin,until,current).CanApply,"Exclusive end correct");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {Production=date.AddDays(3)},point,begin,until,current).CanApply,"Pre-production LOT rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {Sd=0},point,begin,until,current).CanApply,"Zero SD rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point with {Value=null},begin,until,current).CanApply,"Missing QC value rejected");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange,point with {Type=1},begin,until,current).CanApply,"Qualitative result rejected");
Require(RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {Expiration=date.AddDays(1)},point,begin,until,current) is {CanApply:true,Expired:true},"Expired-at-run warning requires explicit confirmation");
Require(RetrospectiveRangePolicy.Evaluate(sourceRange,sourceRange,point,begin,until,current).CanApply,"Same LOT recalculation allowed");
// The persisted range-update timestamp is UTC (SQL returns DateTimeKind.Unspecified);
// IQC run date is local. Same-day updates after the run require a warning.
var localRun = DateTime.SpecifyKind(point.RunAt,DateTimeKind.Local);
var laterUtc=DateTime.SpecifyKind(localRun.AddMinutes(30).ToUniversalTime(),DateTimeKind.Unspecified);
var earlierUtc=DateTime.SpecifyKind(localRun.AddMinutes(-30).ToUniversalTime(),DateTimeKind.Unspecified);
var atRunUtc=DateTime.SpecifyKind(localRun.ToUniversalTime(),DateTimeKind.Unspecified);
var changedRange=actualRange with {UpdatedAt=laterUtc,Mean=126};
var changedPreview=RetrospectiveRangePolicy.Evaluate(sourceRange,changedRange,point,begin,until,current);
Require(changedPreview.CanApply && changedPreview.RangeUpdatedAfterRun && Close(changedPreview.NewZ,1.3333),
    "Later current range warns without changing the calculation or blocking intentional use");
Require(changedRange.UpdatedAtLocal==localRun.AddMinutes(30),"Unspecified SQL date is interpreted as UTC and shown in local time");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {UpdatedAt=earlierUtc},point,begin,until,current).RangeUpdatedAfterRun,
    "Range updated before run does not warn");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {UpdatedAt=atRunUtc},point,begin,until,current).RangeUpdatedAfterRun,
    "Range updated at exact run time does not warn");
Require(!RetrospectiveRangePolicy.Evaluate(sourceRange,actualRange with {UpdatedAt=null},point,begin,until,current).RangeUpdatedAfterRun,
    "Unknown timestamp must not make a claim about history");
Console.WriteLine("PASS: retrospective source LOT, target scope, time bounds, range, Z-score and UTC/local range-update warning checks");


// Synthetic DxH 44944/1.0 payload: every position and level has distinct values.
var dxhTokens=new System.Collections.Generic.List<string>{"44944","1.0","100000001","2027-01-05","100000002","2027-01-06","100000003","2027-01-07"};
for(int position=1;position<=27;position++)
    for(int level=1;level<=3;level++)
    {
        decimal mean=position*10+level;
        if((position==19||position==25)&&level==1)mean=0;
        dxhTokens.Add(mean.ToString(invariant));dxhTokens.Add(".6");
    }
dxhTokens.AddRange(new[]{"032","713","723","733"});
var barcode=string.Join(";",dxhTokens)+";";
var dxh=DxHControlParser.Parse(barcode);
Require(dxh.Lots.Count==3&&dxh.Lots[2].Lot=="100000003"&&dxh.Lots[2].Expiration==new DateTime(2027,1,7),"Exact independent lot/expiry per level");
Require(dxh.Parameters.Count==27&&dxh.Parameters[0].Values[0].Mean==11m&&dxh.Parameters[0].Values[2].Mean==13m,"DxH triples decoded without offset error");
Require(dxh.Parameters[0].Values[0].Sd==.3m,"DxH confirmed NSX SD = limit / 2");
Require(dxh.Parameters[11].Verified&&dxh.Parameters[11].Code=="PCT"&&dxh.Parameters[11].Unit=="%"&&dxh.Parameters[11].ResearchOnly&&
    dxh.Parameters[12].Verified&&dxh.Parameters[12].Code=="PDW"&&dxh.Parameters[12].Unit=="fL"&&dxh.Parameters[12].ResearchOnly,
    "Supplemental RUO source confirms exact PCT and PDW positions and units");
Require(dxh.Parameters.Count(p=>p.ResearchOnly)==2,"Only supplementary PCT/PDW are flagged RUO");
Require(DxHControlParser.Suggest(dxh.Parameters[11],new[]{new DxHTestChoice(3,"PCT","PCT","%")})?.Id==3,"PCT exact mapping");
Require(DxHControlParser.TryReadImportValue(1,"0,069","0.015",out var edited)&&edited.Mean==.069m&&edited.Sd==.015m,"Editable decimal text accepts comma and dot");
Require(DxHControlParser.TryReadImportValue(3,"0.000000123","0.000000010",out var precise)&&precise.Sd==.000000010m,"Editable precision preserved");
Require(!DxHControlParser.TryReadImportValue(1,"-1","0.1",out _)&&!DxHControlParser.TryReadImportValue(1,"1","0",out _)&&
    !DxHControlParser.TryReadImportValue(1,"1,000.1","0.1",out _)&&!DxHControlParser.TryReadImportValue(1,"1","NaN",out _),"Invalid edited values rejected");
Require(DxHControlParser.CheckedImportValue(dxh.Parameters[11].Values[0],1m,edited)==edited,"Service preserves explicitly edited values");

Require(dxh.Parameters[13].Code=="LY"&&dxh.Parameters[17].Code=="NE"&&dxh.Parameters[23].Code=="NE#","Barcode differential order verified independently from print order");
Require(dxh.Parameters[18].Values[0].UpperOnly&&dxh.Parameters[24].Values[0].UpperOnly,"NRBC zero-target one-sided warning");
Require(dxh.Parameters[25].Code=="MDW"&&dxh.Parameters[26].Code=="LDW","MDW/LDW final positions unaffected");
var testChoices=new[]{new DxHTestChoice(1,"NEU%","NE","%"),new DxHTestChoice(2,"NEU#","NE#","10^9/L")};
Require(DxHControlParser.Suggest(dxh.Parameters[17],testChoices)?.Id==1&&DxHControlParser.Suggest(dxh.Parameters[23],testChoices)?.Id==2,"Percent and absolute counts never cross-map");
Require(DxHControlParser.Suggest(dxh.Parameters[17],new[]{testChoices[0],testChoices[0] with {Id=3}})==null,"Ambiguous mapping not guessed");
Require(DxHControlParser.UnitFactor("g/dL","g/L")==10m&&DxHControlParser.UnitFactor("10^3/µL","10^9/L")==1m&&DxHControlParser.UnitFactor("10^6/µL","T/L")==1m,"Verified unit scaling");
Require(DxHControlParser.UnitFactor("10^3/µL","%")==null&&DxHControlParser.UnitFactor("","fL")==null&&DxHControlParser.UnitFactor("","fL",true)==1m,"Incompatible and unprinted units need review");
void RejectDxH(string bad){try{DxHControlParser.Parse(bad);throw new Exception("Malformed scan accepted");}catch(FormatException){}}
RejectDxH(barcode.Replace("44944","44945"));RejectDxH(barcode.Replace("2027-01-05","2027-02-30"));
RejectDxH(barcode.Replace("100000002","100000001"));RejectDxH(barcode.Replace("11;.6;","11;"));
var catalogue=new[]{(19,"Level 3 (High)"),(42,"QC Level 01"),(25,"Mức 2"),(56,"Level 4")};
Require(DxHControlParser.DefaultLevelId(1,catalogue)==42&&DxHControlParser.DefaultLevelId(2,catalogue)==25&&
    DxHControlParser.DefaultLevelId(3,catalogue)==19,"Level defaults use names, never sorted position or database ID");
Require(DxHControlParser.DefaultLevelId(1,new[]{(1,"Unknown"),(2,"Level 10")})==null,"Never default to unknown or Level 10");
Require(DxHControlParser.DefaultLevelId(2,new[]{(1,"QC 2"),(2,"LV2")})==null,"Ambiguous numeric names require manual selection");
Require(DxHControlParser.DefaultLevelId(2,new[]{(22,"Level 2"),(33,"Normal")})==22,"Explicit Level number wins over descriptor");
Require(DxHControlParser.DefaultLevelId(3,new[]{(90,"Cao")})==90,"Descriptor supported");
Console.WriteLine("PASS: DxH barcode format, positions, lot/date, SD, unit conversion and matching checks");
if(args.Length==1)
{
    var supplied=DxHControlParser.Parse(System.IO.File.ReadAllText(args[0]));
    if(supplied.Lots[0].Lot=="923176710"&&supplied.Lots[1].Lot=="933186710"&&supplied.Lots[2].Lot=="943196710")
    {
        var pct=supplied.Parameters[11];var pdw=supplied.Parameters[12];
        Require(new[]{.069m,.442m,.220m}.SequenceEqual(pct.Values.Select(v=>v.Mean))&&
            new[]{.015m,.030m,.020m}.SequenceEqual(pct.Values.Select(v=>v.Sd)),"Actual PCT matches D12143-AA");
        Require(pdw.Values.All(v=>v.Mean==13m&&v.Sd==1m),"Actual PDW matches D12143-AA");
    }
    foreach(var p in supplied.Parameters)
        Console.WriteLine(p.Code+"|"+string.Join("|",System.Linq.Enumerable.Select(p.Values,v=>$"{v.Mean.ToString(invariant)},{v.Limit.ToString(invariant)},{v.Sd.ToString(invariant)}")));
}
