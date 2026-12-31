using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QC_Management.Services
{
    public sealed record DxHControlLot(int Level,string Lot,DateTime Expiration);
    public sealed record DxHControlValue(DxHControlLot Lot,decimal Mean,decimal Limit,bool UpperOnly)
    {
        // Laboratory's confirmed convention: manufacturer's +/- half-width / 2.
        public decimal Sd => Limit/2m;
    }
    public sealed record DxHControlParameter(int Position,string Code,string Unit,bool Verified,
        string[] Aliases,IReadOnlyList<DxHControlValue> Values)
    {
        // C07297 supplementary sheet D12143-AA explicitly marks PCT/PDW RUO.
        public bool ResearchOnly => Code is "PCT" or "PDW";
    }
    public sealed record DxHImportValue(int Level,decimal Mean,decimal Sd);
    public sealed record DxHControlPayload(string Format,string Version,string Raw,
        IReadOnlyList<DxHControlLot> Lots,IReadOnlyList<DxHControlParameter> Parameters,IReadOnlyList<string> Footer);
    public sealed record DxHTestChoice(int Id,string Name,string MapString,string Unit)
    {
        public string Label=>$"{Name} · {Unit}"+(string.IsNullOrWhiteSpace(MapString)?"":$" · {MapString}");
    }

    public static class DxHControlParser
    {
        private sealed record Field(string Code,string Unit,bool Verified,params string[] Aliases);

        // Position is significant. Verified against the supplied C07297 6C Plus
        // Table of Expected Results (UniCel DxH reagents) and the 44944/1.0 payload.
        // PCT and PDW are verified against the supplementary RUO sheet D12143-AA.
        private static readonly Field[] Fields={
            new("WBC","10^3/µL",true),
            new("RBC","10^6/µL",true),
            new("HGB","g/dL",true,"HB"),
            new("HCT","%",true),
            new("MCV","fL",true),
            new("MCH","pg",true),
            new("MCHC","g/dL",true),
            new("RDW","%",true,"RDW-CV","RDWCV"),
            new("RDW-SD","fL",true,"RDWSD"),
            new("PLT","10^3/µL",true),
            new("MPV","fL",true),
            new("PCT","%",true,"PLATELETCRIT","THROMBOCRIT"),
            new("PDW","fL",true),
            new("LY","%",true,"LY%","LYM%","LYMPH%","LYM"),
            new("MO","%",true,"MO%","MON%","MONO%","MONO"),
            new("EO","%",true,"EO%","EOS%","EOS"),
            new("BA","%",true,"BA%","BAS%","BASO%","BASO"),
            new("NE","%",true,"NE%","NEU%","NEUT%","NEU","NEUT"),
            new("NRBC","/100 WBC",true,"NRBC%"),
            new("LY#","10^3/µL",true,"LYM#","LYMPH#","LY ABS","LYM ABS"),
            new("MO#","10^3/µL",true,"MON#","MONO#","MO ABS","MONO ABS"),
            new("EO#","10^3/µL",true,"EOS#","EO ABS","EOS ABS"),
            new("BA#","10^3/µL",true,"BAS#","BASO#","BA ABS","BASO ABS"),
            new("NE#","10^3/µL",true,"NEU#","NEUT#","NE ABS","NEU ABS"),
            new("NRBC#","10^3/µL",true,"NRBC ABS"),
            new("MDW","",true),
            new("LDW","",true)
        };

        public static DxHControlPayload Parse(string raw)
        {
            if(string.IsNullOrWhiteSpace(raw)||raw.Length>20000)
                throw new FormatException("Dán đúng một mã QC DxH hoặc mở file TXT.");
            string data=raw.Trim().TrimStart('\uFEFF').Trim();
            var fields=data.Split(';').Select(s=>s.Trim()).ToList();
            if(fields.Count>0&&fields[^1].Length==0)fields.RemoveAt(fields.Count-1);
            const int header=8,footer=4;
            int expected=header+Fields.Length*6+footer;
            if(fields.Count!=expected||fields.Any(string.IsNullOrEmpty))
                throw new FormatException($"Không đúng cấu trúc barcode DxH: cần {expected} trường, nhận {fields.Count}. Không tự dịch vị trí thông số.");
            if(fields[0]!="44944"||fields[1]!="1.0")
                throw new FormatException("Chưa hỗ trợ mã định dạng/phiên bản DxH này. Cần đối chiếu tờ Expected Results.");
            var lots=new List<DxHControlLot>();
            for(int level=1;level<=3;level++)
            {
                var lot=fields[2+(level-1)*2];var exp=fields[3+(level-1)*2];
                if(lot.Length!=9||lot.Any(c=>c<'0'||c>'9')||
                    !DateTime.TryParseExact(exp,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))
                    throw new FormatException($"LOT/HSD Level {level} không hợp lệ.");
                lots.Add(new(level,lot,date.Date));
            }
            if(lots.Select(l=>l.Lot).Distinct().Count()!=3)
                throw new FormatException("Ba LOT phải khác nhau.");
            decimal Number(string token,int position,int level,string kind)
            {
                if(!decimal.TryParse(token,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)||n<0||
                    (kind=="±"&&n<=0))
                    throw new FormatException($"Vị trí {position}, Level {level}: {kind} không hợp lệ ({token}).");
                return n;
            }
            var parameters=new List<DxHControlParameter>();
            for(int i=0;i<Fields.Length;i++)
            {
                var field=Fields[i];var values=new List<DxHControlValue>();
                for(int level=0;level<3;level++)
                {
                    int index=header+i*6+2*level;
                    var mean=Number(fields[index],i+1,level+1,"Mean");
                    var limit=Number(fields[index+1],i+1,level+1,"±");
                    // The supplied sheet prints upper limits for zero-target NRBC
                    // and NRBC#. Do not silently present them as two-sided ranges.
                    bool upperOnly=(field.Code=="NRBC"||field.Code=="NRBC#")&&mean==0;
                    values.Add(new(lots[level],mean,limit,upperOnly));
                }
                parameters.Add(new(i+1,field.Code,field.Unit,field.Verified,field.Aliases,values));
            }
            var tail=fields.Skip(header+Fields.Length*6).ToArray();
            if(tail.Any(x=>x.Length!=3||x.Any(c=>c<'0'||c>'9')))
                throw new FormatException("Phần cuối barcode khác định dạng mẫu đã xác minh.");
            return new(fields[0],fields[1],data,lots,parameters,tail);
        }

        // The editable preview uses decimal text (comma or dot, no grouping).
        // Never round the displayed source or silently substitute an invalid edit.
        public static bool TryReadImportValue(int level,string meanText,string sdText,out DxHImportValue value)
        {
            value=new(level,0,0);
            if(!decimal.TryParse(meanText.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var mean)||
                !decimal.TryParse(sdText.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var sd)||
                mean<0||sd<=0)return false;
            value=new(level,mean,sd);return true;
        }

        public static DxHImportValue CheckedImportValue(DxHControlValue source,decimal factor,DxHImportValue value)
        {
            if(factor<=0||value.Level!=source.Lot.Level||value.Mean<0||value.Sd<=0)
                throw new InvalidOperationException("Mean phải không âm, SD phải lớn hơn 0 và đúng Level.");
            return value;
        }

        // Match the catalogue's actual Level names (not the database Id or
        // the position in a sorted list). Numeric names take precedence over
        // descriptive Low/Normal/High aliases; ambiguity must remain manual.
        public static int? DefaultLevelId(int level,IEnumerable<(int Id,string Name)> choices)
        {
            if(level<1||level>3)return null;
            string Key(string? name)=>new string((name??"").Normalize(System.Text.NormalizationForm.FormD)
                .ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            string roman=level switch{1=>"I",2=>"II",_=>"III"};
            var numbers=new[]{level.ToString(CultureInfo.InvariantCulture),"0"+level,roman};
            var prefixes=new[]{"","L","LV","LVL","LEVEL","QC","QCL","QCLV","QCLEVEL","MUC","CAP","MUCQC"};
            var labels=prefixes.SelectMany(prefix=>numbers.Select(n=>prefix+n)).ToHashSet(StringComparer.Ordinal);
            string[] descriptors=level switch
            {
                1=>new[]{"LOW","THAP"},
                2=>new[]{"NORMAL","NORM","MID","MEDIUM","TRUNGBINH","BINHTHUONG"},
                _=>new[]{"HIGH","CAO"}
            };
            var labelled=labels.SelectMany(n=>descriptors.SelectMany(d=>new[]{n+d,d+n})).ToHashSet(StringComparer.Ordinal);
            var catalogue=choices.Select(c=>(c.Id,Key:Key(c.Name))).ToList();
            var numeric=catalogue.Where(c=>labels.Contains(c.Key)).ToList();
            if(numeric.Count!=0)return numeric.Count==1?numeric[0].Id:null;
            var combined=catalogue.Where(c=>labelled.Contains(c.Key)).ToList();
            if(combined.Count!=0)return combined.Count==1?combined[0].Id:null;
            var described=catalogue.Where(c=>descriptors.Any(d=>c.Key==d||c.Key=="QC"+d||c.Key=="LEVEL"+d)).ToList();
            return described.Count==1?described[0].Id:null;
        }

        private static string NameKey(string? s)=>new string((s??"").Trim().ToUpperInvariant()
            .Where(c=>!char.IsWhiteSpace(c)&&c!='-'&&c!='_').ToArray());

        public static DxHTestChoice? Suggest(DxHControlParameter parameter,IEnumerable<DxHTestChoice> choices)
        {
            if(!parameter.Verified)return null;
            var keys=parameter.Aliases.Append(parameter.Code).Select(NameKey).ToHashSet(StringComparer.Ordinal);
            var list=choices.ToList();
            var byCode=list.Where(t=>!string.IsNullOrWhiteSpace(t.MapString)&&keys.Contains(NameKey(t.MapString))).ToList();
            if(byCode.Count!=0)return byCode.Count==1?byCode[0]:null;
            var byName=list.Where(t=>keys.Contains(NameKey(t.Name))).ToList();
            return byName.Count==1?byName[0]:null;
        }

        private static string UnitKey(string? unit)=>(unit??"").Trim().ToLowerInvariant()
            .Replace("µ","u").Replace("μ","u").Replace("×","x").Replace("³","^3")
            .Replace("⁶","^6").Replace("⁹","^9").Replace("¹²","^12")
            .Replace("cells","").Replace("cell","").Replace(" ","").Replace("x10","10")
            .Replace("10*","10^").Replace("10e","10^");

        // Only explicit equivalent units/conversions are automatic. Unknown and
        // incompatible dimensions are not guessed or converted by analyte name.
        public static decimal? UnitFactor(string source,string target,bool confirmUnprintedUnit=false)
        {
            var from=UnitKey(source);var to=UnitKey(target);
            if(from.Length==0)
                return (to.Length==0||to is "-" or "—"||confirmUnprintedUnit)?1m:null;
            if(from==to)return 1m;
            switch(from)
            {
                case "10^3/ul":
                    return to is "10^9/l" or "g/l" or "k/ul" or "10^3/ul" ? 1m :
                        to=="/ul"?1000m:null;
                case "10^6/ul":
                    return to is "10^12/l" or "t/l" or "m/ul" or "10^6/ul" ? 1m :
                        to=="/ul"?1000000m:null;
                case "g/dl": return to=="g/l"?10m:null;
                case "%": return to=="l/l"?0.01m:null;
                case "/100wbc": return to is "%" or "nrbc/100wbc" or "nrbc/100" or "/100wbc"?1m:null;
                default:return null;
            }
        }
    }
}
