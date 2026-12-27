using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fantasia;

internal sealed record CactbotHint(uint Action,string Source,string Label,string Text,string Type,bool Live);
internal sealed class CactbotIndex(Dictionary<uint,CactbotHint[]> zones,int files,int skipped)
{
    public int ZoneCount=>zones.Count;
    public int FileCount=>files;
    public int Skipped=>skipped;
    public int HintCount=>zones.Values.Sum(x=>x.Length);
    public int LiveCount=>zones.Values.Sum(x=>x.Count(h=>h.Live));
    public IReadOnlyList<CactbotHint> ForZone(uint zone)=>zones.TryGetValue(zone,out var value)?value:Array.Empty<CactbotHint>();
}

// Intentionally a narrow, data-only reader of cactbot's formatted source.
// No TypeScript execution, regex execution from files, timeline clock, network
// log emulation, dynamic conditions, function calls or imported assemblies.
internal static class CactbotStaticImport
{
    private const int MaxFile=1024*1024;
    private const long MaxTotal=128L*1024*1024;
    private static readonly TimeSpan Budget=TimeSpan.FromMilliseconds(250);
    private const string Quoted="""(?:'(?:\\.|[^'\\\r\n])*'|"(?:\\.|[^"\\\r\n])*")""";
    private const string Hex="""(?:'[0-9A-Fa-f]{1,8}'|"[0-9A-Fa-f]{1,8}")""";
    private static readonly Dictionary<string,(string Type,string Text)> Responses=new(StringComparer.Ordinal)
    {
        ["aoe"]=("raidwide","全体攻撃。軽減・回復を準備。"),
        ["bigAoe"]=("raidwide","強い全体攻撃。軽減と回復を準備。"),
        ["bleedAoe"]=("raidwide","全体攻撃と継続ダメージ。回復を継続。"),
        ["hpTo1Aoe"]=("raidwide","HPが1になる攻撃。直後に回復。"),
        ["tankBuster"]=("tank","タンクへの強攻撃。軽減・回復を準備。"),
        ["miniBuster"]=("tank","タンクへの攻撃。"),
        ["tankBusterCleaves"]=("tank","タンク強攻撃の範囲に巻き込まれない。"),
        ["tankCleave"]=("tank","タンク方向の範囲攻撃。正面を避ける。"),
        ["tankBusters"]=("tank","複数のタンク強攻撃に備える。"),
        ["stackMarkerOn"]=("stack","頭割りマーカーの対象に集まる。"),
        ["stack"]=("stack","頭割り。集合する。"),
        ["spread"]=("spread","他のプレイヤーと重ならず散開。"),
        ["getOut"]=("special","敵から離れる。"),
        ["getIn"]=("special","敵に近づく。"),
        ["goLeft"]=("special","左へ移動。"),
        ["goRight"]=("special","右へ移動。"),
        ["goLeftThenRight"]=("special","左側、次に右側へ。"),
        ["goRightThenLeft"]=("special","右側、次に左側へ。"),
        ["knockback"]=("special","ノックバックに備える。"),
        ["lookAway"]=("gaze","敵に背を向ける。"),
        ["awayFrom"]=("special","対象から離れる。"),
        ["breakChains"]=("special","線がついた相手と離れる。"),
        ["meteorOnYou"]=("special","隕石対象。味方を巻き込まない位置へ。"),
        ["interrupt"]=("interrupt","詠唱中断を確認。"),
        ["stun"]=("interrupt","スタンによる中断を確認。"),
    };
    private static Match M(string input,string pattern,RegexOptions options=RegexOptions.None)=>
        Regex.Match(input,pattern,options,Budget);
    private static MatchCollection All(string input,string pattern,RegexOptions options=RegexOptions.None)=>
        Regex.Matches(input,pattern,options,Budget);
    private static string? Literal(string value)
    {
        if(value.Length<2)return null;
        try
        {
            string s=Regex.Unescape(value[1..^1]).Trim();
            return s.Length is >0 and <=300&&!s.Contains("$"+"{",StringComparison.Ordinal)&&!s.Any(char.IsControl)?s:null;
        }
        catch(ArgumentException){return null;}
    }
    private static string Read(ZipArchiveEntry entry,int limit)
    {
        if(entry.Length<0||entry.Length>limit)throw new InvalidDataException("source file too large");
        using var input=entry.Open();using var output=new MemoryStream((int)entry.Length);
        byte[] buf=new byte[16384];int count;
        while((count=input.Read(buf,0,buf.Length))>0)
        {if(output.Length+count>limit)throw new InvalidDataException("source file too large");output.Write(buf,0,count);}
        return new UTF8Encoding(false,true).GetString(output.ToArray());
    }
    public static CactbotIndex Parse(ZipArchive archive,CancellationToken token=default)
    {
        if(archive.Entries.Count>50000)throw new InvalidDataException("archive entry limit");
        var roots=archive.Entries.Where(e=>e.FullName.EndsWith("/resources/zone_id.ts",StringComparison.Ordinal)).ToArray();
        if(roots.Length!=1)throw new InvalidDataException("cactbot source zip required");
        string root=roots[0].FullName[..^"resources/zone_id.ts".Length];
        var license=archive.GetEntry(root+"LICENSE");
        if(license==null||!Read(license,65536).Contains("Apache License",StringComparison.Ordinal))
            throw new InvalidDataException("cactbot license not recognized");
        var ids=ParseZones(Read(roots[0],MaxFile));
        var map=new Dictionary<uint,List<CactbotHint>>();
        int files=0,skipped=0;long total=0;
        string prefix=root+"ui/raidboss/data/";
        foreach(var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            if(!entry.FullName.StartsWith(prefix,StringComparison.Ordinal)||!entry.Name.EndsWith(".ts",StringComparison.Ordinal))continue;
            var path=entry.FullName[prefix.Length..].Split('/');
            if(path.Length!=3||path[1] is not ("dungeon" or "trial" or "raid" or "alliance" or "ultimate"))continue;
            if(entry.Length>MaxFile){skipped++;continue;}
            total+=entry.Length;if(total>MaxTotal)throw new InvalidDataException("cactbot source size limit");
            try
            {
                var ts=Read(entry,MaxFile);
                var zone=M(ts,@"(?m)^  zoneId:\s*ZoneId\.(?<z>[A-Za-z0-9_]+)\s*,");
                if(!zone.Success||!ids.TryGetValue(zone.Groups["z"].Value,out uint id)){skipped++;continue;}
                var timelineName=M(ts,@"(?m)^  timelineFile:\s*'(?<f>[A-Za-z0-9_-]+\.txt)'\s*,");
                string timeline="";
                if(timelineName.Success)
                {
                    var txt=archive.GetEntry(entry.FullName[..(entry.FullName.LastIndexOf('/')+1)]+timelineName.Groups["f"].Value);
                    if(txt!=null&&txt.Length<=MaxFile){total+=txt.Length;if(total>MaxTotal)throw new InvalidDataException("cactbot source size limit");timeline=Read(txt,MaxFile);}
                }
                var hints=ParseZone(ts,timeline);
                if(hints.Count==0){skipped++;continue;}
                if(!map.TryGetValue(id,out var list))map[id]=list=[];
                list.AddRange(hints);files++;
            }
            catch(RegexMatchTimeoutException){skipped++;}
            catch(DecoderFallbackException){skipped++;}
        }
        var result=new CactbotIndex(map.ToDictionary(k=>k.Key,k=>k.Value.Distinct().ToArray()),files,skipped);
        if(result.HintCount==0)throw new InvalidDataException("no supported cactbot definitions");
        return result;
    }
    public static Dictionary<string,uint> ParseZones(string source)
    {
        var result=new Dictionary<string,uint>(StringComparer.Ordinal);
        foreach(Match match in All(source,@"(?m)^  '([A-Za-z0-9_]+)':\s*(\d+),"))
            if(uint.TryParse(match.Groups[2].Value,out uint id)&&id!=0)result[match.Groups[1].Value]=id;
        return result;
    }
    public static IReadOnlyList<CactbotHint> ParseZone(string ts,string timeline)
    {
        // Explicit obsolete-source notes are not current encounter guidance.
        var comment=M(ts,@"(?ms)^  comments:\s*\{(?<body>.*?)^  \},");
        if(comment.Success&&M(comment.Groups["body"].Value,@"(?i)(pre-\d+(?:\.\d+)?\s+rework|outdated|no longer accurate|out of date)").Success)return [];
        var timelineRows=new List<(string Label,uint Action,string Source)>();
        foreach(Match m in All(timeline,"""(?m)^\s*\d+(?:\.\d+)?\s+"(?<label>[^"\r\n]+)"\s+(?:Ability|StartsUsing)\s*\{(?<body>[^}\r\n]*)\}"""))
        {
            string label=m.Groups["label"].Value;
            if(label.StartsWith("--",StringComparison.Ordinal)||label=="Start")continue;
            foreach(var action in Ids(m.Groups["body"].Value))
                timelineRows.Add((label,action,Source(m.Groups["body"].Value)));
        }
        var result=new List<CactbotHint>();
        foreach(Match array in All(ts,@"(?ms)^  (?<kind>timelineTriggers|triggers):\s*\[\s*\r?\n(?<body>.*?)^  \],"))
            foreach(Match trigger in All(array.Groups["body"].Value,@"(?ms)^    \{\s*\r?\n(?<item>.*?)^    \},?\s*$"))
            {
                var b=trigger.Groups["item"].Value;
                if(M(b,@"(?m)^      (?:disabled|preRun|run|promise):").Success)continue;
                var cond=M(b,@"(?m)^      condition:\s*(?<v>[^\r\n]+)");
                bool targetOnly=cond.Success&&M(cond.Groups["v"].Value,@"^Conditions\.targetIsYou\(\),\s*$").Success;
                if(cond.Success&&!targetOnly)continue;
                bool delayed=M(b,@"(?m)^      delaySeconds:").Success;
                var warning=Advice(b);
                if(warning==null)continue;
                string type=warning.Value.Type,text=(targetOnly?"対象の場合：":"")+warning.Value.Text;
                if(array.Groups["kind"].Value=="timelineTriggers")
                {
                    var pattern=M(b,@"(?m)^      regex:\s*/(?<v>[A-Za-z0-9][A-Za-z0-9 '\-]+?)/,\s*$");
                    if(!pattern.Success)continue;
                    foreach(var row in timelineRows.Where(r=>r.Label==pattern.Groups["v"].Value))
                        result.Add(new(row.Action,row.Source,"タイムライン",text,type,false));
                    continue;
                }
                var eventType=M(b,@"(?m)^      type:\s*'(?<v>[A-Za-z]+)'");
                var net=M(b,@"(?ms)^      netRegex:\s*\{(?<v>.*?)\},");
                if(!eventType.Success||!net.Success)continue;
                string ev=eventType.Groups["v"].Value,body=net.Groups["v"].Value,source=Source(body);
                if(ev is "StartsUsing" or "StartsUsingExtra" or "Ability")
                {
                    var ids=Ids(body);
                    bool live=ev=="StartsUsing"&&!cond.Success&&!delayed&&SimpleNet(body,source)&&ids.Length>0;
                    foreach(uint action in ids)result.Add(new(action,source,"キャスト",text,type,live));
                }
                else
                {
                    string? label=ev switch{"HeadMarker"=>"頭上マーカー","Tether"=>"線","GainsEffect"=>"ステータス付与","AddedCombatant"=>"敵の出現",_=>null};
                    if(label!=null)result.Add(new(0,source,label,text,type,false));
                }
            }
        // Ambiguous same cast and source with different output is preview-only.
        var conflicts=result.Where(h=>h.Live).GroupBy(h=>(h.Action,h.Source)).Where(g=>g.Select(h=>h.Text).Distinct().Count()>1).Select(g=>g.Key).ToHashSet();
        return result.Select(h=>conflicts.Contains((h.Action,h.Source))?h with{Live=false}:h).Distinct().ToArray();
    }
    private static uint[] Ids(string body)
    {
        var m=M(body,@"(?:^|,)\s*id:\s*(?<v>"+Hex+@"|\[\s*"+Hex+@"(?:\s*,\s*"+Hex+@")*\s*,?\s*\])(?=\s*(?:,|$))");
        if(!m.Success)return [];
        return All(m.Groups["v"].Value,Hex).Cast<Match>().Select(x=>uint.Parse(x.Value[1..^1],NumberStyles.HexNumber,CultureInfo.InvariantCulture)).Where(x=>x!=0).Distinct().ToArray();
    }
    private static string Source(string body)
    {
        var m=M(body,@"(?:^|,)\s*source:\s*(?<q>"+Quoted+@")(?=\s*(?:,|$))");
        string v=m.Success?Literal(m.Groups["q"].Value)??"":"";
        return v.IndexOfAny(['[',']','(',')','*','+','?','^','$','|','\\'])>=0?"":v;
    }
    private static bool SimpleNet(string body,string source)
    {
        if(M(body,@"(?:^|,)\s*source:").Success&&source.Length==0)return false;
        return !All(body,@"(?:^|,)\s*(?<k>[A-Za-z]\w*)\s*:").Cast<Match>().Any(m=>m.Groups["k"].Value is not ("id" or "source" or "capture"));
    }
    private static (string Type,string Text)? Advice(string block)
    {
        var resp=M(block,@"(?m)^      response:\s*Responses\.(?<id>[A-Za-z]\w*)\((?:\s*'(?:info|alert|alarm)'\s*)?\),\s*$");
        if(resp.Success&&Responses.TryGetValue(resp.Groups["id"].Value,out var value))return value;
        // Accept only a direct, no-parameter output reference with a literal ja
        // value. Conditional branches/dynamic parameters are intentionally not read.
        var call=M(block,@"(?m)^      (?:infoText|alertText|alarmText):\s*\([^\r\n]*?\)\s*=>\s*output\.(?<key>[A-Za-z]\w*)!?\(\),\s*$");
        if(!call.Success)return null;
        var key=Regex.Escape(call.Groups["key"].Value);
        var literal=M(block,@"(?ms)^        ['""]?"+key+@"['""]?:\s*\{(?<value>.*?)^        \},");
        if(!literal.Success)return null;
        var ja=M(literal.Groups["value"].Value,@"(?m)^          ['""]?ja['""]?:\s*(?<q>"+Quoted+@")\s*,?\s*$");
        string? advice=ja.Success?Literal(ja.Groups["q"].Value):null;
        return advice==null?null:("special",advice);
    }
}
