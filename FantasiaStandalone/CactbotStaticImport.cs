using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fantasia;

internal enum CactbotEventKind { Cast, Ability, Gain, Lose, Tether, AddedBase, AddedName, AddedNameText, HeadMarker, Presence }
internal enum CactbotCondition { Any, Self, Other, SourceSelf, Tank, Healer, Dps, TankOrBlue, HealerOrBlue }
internal sealed record CactbotRule(string Trigger,CactbotEventKind Event,uint Match,CactbotCondition Condition,
    float Delay,float Duration,float Suppress,string Response,int Priority,bool Capture);
internal sealed record CactbotHint(uint Action,string Source,string Label,string Text,string Type,bool Live,CactbotRule? Rule=null);
internal sealed class CactbotIndex(Dictionary<uint,CactbotHint[]> zones,int files,int skipped)
{
    public int ZoneCount=>zones.Count;
    public int FileCount=>files;
    public int Skipped=>skipped;
    public int HintCount=>zones.Values.Sum(x=>x.Length);
    public int LiveCount=>zones.Values.Sum(x=>x.Count(h=>h.Live));
    public IReadOnlyList<CactbotHint> ForZone(uint zone)=>zones.TryGetValue(zone,out var value)?value:Array.Empty<CactbotHint>();
}

// Compile a verified, declarative subset of upstream triggers to local event rules.
 // Unrecognized expressions remain preview-only or are rejected; no TypeScript or
 // arbitrary imported regex/function execution, CLR access or external code.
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
        ["getBehind"]=("special","敵の背後へ。"),
        ["getUnder"]=("special","敵の足元へ。"),
        ["goSides"]=("special","左右の側面へ。"),
        ["goMiddle"]=("special","中央へ。"),
        ["stackMarker"]=("stack","頭割り。集合する。"),
        ["getTogether"]=("stack","集合する。"),
        ["stackInTower"]=("special","塔に入る。"),
        ["awayFromFront"]=("special","敵の正面から離れる。"),
        ["moveAway"]=("special","離れる。"),
        ["killAdds"]=("kill","追加の敵を優先して倒す。"),
        ["stackMiddle"]=("stack","中央に集合する。"),
        ["spreadThenStack"]=("special","散開してから集合。"),
        ["stackThenSpread"]=("special","集合してから散開。"),
        ["getOutThenIn"]=("special","離れてから近づく。"),
        ["getInThenOut"]=("special","近づいてから離れる。"),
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
                var predicate=Condition(cond);
                // Unsupported code is not promoted to live or given a guessed meaning.
                if(predicate==null)continue;
                var warning=Advice(b);
                if(warning==null)continue;
                string type=warning.Value.Type,text=(predicate==CactbotCondition.Self?"対象の場合：":"")+warning.Value.Text;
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
                CactbotEventKind? kind=ev switch
                {
                    "StartsUsing"=>CactbotEventKind.Cast,"Ability"=>CactbotEventKind.Ability,
                    "GainsEffect"=>CactbotEventKind.Gain,"LosesEffect"=>CactbotEventKind.Lose,
                    "Tether"=>CactbotEventKind.Tether,"HeadMarker"=>CactbotEventKind.HeadMarker,
                    "AddedCombatant"=>M(body,@"(?:^|,)\s*npcBaseId:").Success?CactbotEventKind.AddedBase:M(body,@"(?:^|,)\s*npcNameId:").Success?CactbotEventKind.AddedName:CactbotEventKind.AddedNameText,
                    _=>null
                };
                string key=kind switch {CactbotEventKind.Gain or CactbotEventKind.Lose=>"effectId",CactbotEventKind.AddedBase=>"npcBaseId",CactbotEventKind.AddedName=>"npcNameId",CactbotEventKind.AddedNameText=>"name",_=>"id"};
                bool decimalId=kind is CactbotEventKind.AddedBase or CactbotEventKind.AddedName;
                var ids=Ids(body,key,decimalId);
                if(kind==CactbotEventKind.AddedNameText)
                {
                    source=Source(body,"name");
                    ids=source.Length>0?[1u]:[];
                }
                bool capture=!M(body,@"(?:^|,)\s*capture:\s*false\b").Success;
                var delay=Constant(b,"delaySeconds",0,120);
                var duration=Constant(b,"durationSeconds",3,120);
                var suppress=Constant(b,"suppressSeconds",0,120);
                var triggerId=M(b,@"(?m)^      id:\s*(?<q>"+Quoted+@"),\s*$");
                string? triggerName=triggerId.Success?Literal(triggerId.Groups["q"].Value):null;
                string response=M(b,@"(?m)^      response:\s*Responses\.(?<id>[A-Za-z]\w*)").Groups["id"].Value;
                int priority=M(b,@"(?m)^      alarmText:|Responses\.\w+\(\s*'alarm'").Success?60:
                    M(b,@"(?m)^      alertText:|Responses\.\w+\(\s*'alert'").Success?50:35;
                bool compatible=kind!=null&&(kind!=CactbotEventKind.HeadMarker||!M(ts,@"(?i)(getHeadmarkerId|decOffset|headmarkerOffset)").Success)&&SimpleNet(body,source,key)&&ids.Length>0&&
                    delay!=null&&duration!=null&&suppress!=null&&triggerName!=null&&
                    (predicate is not (CactbotCondition.Self or CactbotCondition.Other or CactbotCondition.SourceSelf)||capture)&&
                    (kind is not (CactbotEventKind.AddedBase or CactbotEventKind.AddedName or CactbotEventKind.AddedNameText)||predicate is not (CactbotCondition.Self or CactbotCondition.Other));
                string? label=ev switch {"StartsUsing" or "StartsUsingExtra" or "Ability"=>"キャスト","HeadMarker"=>"頭上マーカー","Tether"=>"線","GainsEffect"=>"ステータス付与","LosesEffect"=>"ステータス解除","AddedCombatant"=>"敵の出現",_=>null};
                if(label==null)continue;
                bool actionEvent=ev is "StartsUsing" or "StartsUsingExtra" or "Ability";
                if(ids.Length==0&&!actionEvent)result.Add(new(0,source,label,text,type,false));
                foreach(uint id in ids)
                {
                    CactbotRule? rule=compatible?new(triggerName!,kind!.Value,id,predicate.Value,delay!.Value,duration!.Value,suppress!.Value,response,priority,capture):null;
                    result.Add(new(actionEvent?id:0,source,label,text,type,rule!=null,rule));
                }
            }
        return result.Distinct().ToArray();
    }
    private static CactbotCondition? Condition(Match cond)
    {
        if(!cond.Success)return CactbotCondition.Any;
        string value=cond.Groups["v"].Value.Trim().TrimEnd(',');
        value=Regex.Replace(value,@"\s+","");
        return value switch
        {
            "Conditions.targetIsYou()" or "(data,matches)=>data.me===matches.target" or "(data,matches)=>matches.target===data.me"=>CactbotCondition.Self,
            "Conditions.targetIsNotYou()" or "(data,matches)=>data.me!==matches.target"=>CactbotCondition.Other,
            "(data,matches)=>data.me===matches.source"=>CactbotCondition.SourceSelf,
            "(data)=>data.role==='tank'"=>CactbotCondition.Tank,
            "(data)=>data.role==='healer'"=>CactbotCondition.Healer,
            "(data)=>data.role==='dps'"=>CactbotCondition.Dps,
            "(data)=>data.role==='tank'||data.job==='BLU'"=>CactbotCondition.TankOrBlue,
            "(data)=>data.role==='healer'||data.job==='BLU'"=>CactbotCondition.HealerOrBlue,
            _=>null
        };
    }
    private static float? Constant(string block,string field,float fallback,float limit)
    {
        var m=M(block,@"(?m)^      "+field+@":\s*(?<v>[^\r\n]+)");
        if(!m.Success)return fallback;
        var raw=m.Groups["v"].Value.Trim().TrimEnd(',');
        return float.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out float v)&&float.IsFinite(v)&&v>=0&&v<=limit?v:null;
    }
    private static uint[] Ids(string body,string key="id",bool decimalId=false)
    {
        var m=M(body,@"(?:^|,)\s*"+key+@":\s*(?<v>"+Hex+@"|\[\s*"+Hex+@"(?:\s*,\s*"+Hex+@")*\s*,?\s*\])(?=\s*(?:,|$))");
        if(!m.Success)return [];
        return All(m.Groups["v"].Value,Hex).Cast<Match>().Select(x=>uint.TryParse(x.Value[1..^1],decimalId?NumberStyles.None:NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var v)?v:0).Where(x=>x!=0).Distinct().ToArray();
    }
    private static string Source(string body,string key="source")
    {
        var m=M(body,@"(?:^|,)\s*"+key+@":\s*(?<q>"+Quoted+@")(?=\s*(?:,|$))");
        string v=m.Success?Literal(m.Groups["q"].Value)??"":"";
        return v.IndexOfAny(['[',']','(',')','*','+','?','^','$','|','\\'])>=0?"":v;
    }
    private static bool SimpleNet(string body,string source,string key="id")
    {
        if(M(body,@"(?:^|,)\s*source:").Success&&(source.Length==0||key=="name"))return false;
        if(M(body,@"(?:^|,)\s*capture:").Success&&!M(body,@"(?:^|,)\s*capture:\s*(?:true|false)(?=\s*(?:,|$))").Success)return false;
        return !All(body,@"(?:^|,)\s*(?<k>[A-Za-z]\w*)\s*:").Cast<Match>().Any(m=>m.Groups["k"].Value !=key&&m.Groups["k"].Value is not ("source" or "capture"));
    }
    private static (string Type,string Text)? Advice(string block)
    {
        var resp=M(block,@"(?m)^      response:\s*Responses\.(?<id>[A-Za-z]\w*)\((?:\s*'(?:info|alert|alarm)'\s*(?:,\s*'(?:info|alert|alarm)'\s*)?)?\),\s*$");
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
