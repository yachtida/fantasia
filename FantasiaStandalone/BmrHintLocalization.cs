// A Japanese display-only adapter for BMR's read-only IPC. Do not classify or alter mechanic logic here.
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Fantasia;

internal static class BmrHintLocalization
{
    private sealed record Source(Dictionary<string, string> Fixed, Template[] Dynamic);
    private sealed record Template(string Pattern, string Text);
    private sealed record Hole(string Id, string Type);
    private sealed class Rule(string[] literals,Hole[] holes,string text)
    {
        public string Prefix=>literals[0];
        public string Suffix=>literals[^1];
        public string? Render(string raw)
        {
            // Match exact literals; split at their delimiters. Validate each small slot separately.
            // No giant regex or arbitrary regex backtracking: long multi-line statements are bounded too.
            var captured=new string[holes.Length]; string[]? match=null; int attempts=0,matches=0;
            Walk(0,Prefix.Length);
            if(matches!=1 || attempts>64 || match==null)return null;
            var known=match;
            return ReplacementSlot.Replace(text,p=>Token(known[Array.FindIndex(holes,h=>h.Id==p.Groups[1].Value)],p.Groups[2].Value));
            void Walk(int i,int start)
            {
                if(matches>1||attempts>64)return;
                var next=literals[i+1];
                if(i==holes.Length-1)
                {
                    int end=raw.Length-next.Length;
                    if(end<start||!raw.AsSpan(end).SequenceEqual(next))return;
                    TryValue(end,true);
                }
                else
                {
                    int end=raw.IndexOf(next,start,StringComparison.Ordinal);
                    while(end>=0&&matches<2&&attempts<=64){TryValue(end,false);if(end>=raw.Length)break;end=raw.IndexOf(next,end+1,StringComparison.Ordinal);}
                }
                void TryValue(int end,bool last)
                {
                    attempts++;
                    if(end<=start)return;
                    var value=raw[start..end];
                    if(!Valid(holes[i].Type,value))return;
                    captured[i]=value;
                    if(last){match=[..captured];matches++;}else Walk(i+1,end+next.Length);
                }
            }
        }
    }
    private static readonly ConcurrentDictionary<string,Regex> Validators=new(StringComparer.Ordinal);
    private static bool Valid(string type,string value)
    {
        if(value.Length>4096 || value.Contains('\n') || value.Contains('\r'))return false;
        if(type=="s")return value.Length>0;
        if(type=="name")return value.Length>0&&!value.Contains('!');
        var re=Validators.GetOrAdd(type,t=>new Regex(@"\A(?:"+Kind(t)+@")\z",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(25)));
        return re.IsMatch(value);
    }
    private static readonly Regex Slot = new(@"\{(\d+):(n|s|name|cw|dir|side|accept|role|spot|action|loc)\}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex ReplacementSlot = new(@"\{(\d+)(?::(cw|dir|side|accept|role|spot|action|loc))?\}",RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Lazy<(Dictionary<string,string>,Rule[])> Data = new(Load);
    private static readonly ConcurrentDictionary<string,string> Cache = new(StringComparer.Ordinal);
    // Decimal punctuation and sign must survive; no rounding or parsing actor names.
    private const string Num = @"[-+]?[0-9]+(?:[.,][0-9]+)?";
    private static string Kind(string kind)=>kind switch
    {
        "n"=>Num,
        "name"=>@"[^\r\n!]+",
        "s"=>@"[^\r\n]+",
        "loc"=>@"(?:N|NE|E|SE|S|SW|W|NW) \([A-D1-4]\)|center|\?",
        "cw"=>@"CW|CCW|clockwise|counterclockwise",
        "dir"=>@"N|NE|E|SE|S|SW|W|NW|NNE|ENE|ESE|SSE|SSW|WSW|WNW|NNW|north|east|south|west|northeast|southeast|southwest|northwest",
        "side"=>@"left|right|Left|Right|L|R|left \(light\)|right \(dark\)|N|E|S|W|NE|SE|SW|NW|North|East|South|West|north|east|south|west",
        "accept"=>@"into|out of",
        "role"=>@"DD|Tanks/Healers|T/H|tank|healer|DPS",
        "spot"=>@"in|out|inside|outside|front|back|middle|left|right|Left|Right|north|south|east|west|N|S|E|W",
        "action"=>@"stack|spread|Stack|Spread|partner stack|light party stack|pair up|Partner stack|Spread|Light party|Role",
        _=>throw new InvalidDataException(kind)
    };
    private static string Token(string text,string type)=>type switch {
        "loc"=>text=="center"?"中央":text.Contains(' ')?Token(text[..text.IndexOf(' ')],"dir")+text[text.IndexOf(' ')..]:text,
        "cw"=>text switch{"CW" or "clockwise"=>"時計回り","CCW" or "counterclockwise"=>"反時計回り",_=>text},
        "dir"=>text switch{"N" or "north"=>"北","E" or "east"=>"東","S" or "south"=>"南","W" or "west"=>"西","NE" or "northeast"=>"北東","SE" or "southeast"=>"南東","SW" or "southwest"=>"南西","NW" or "northwest"=>"北西","NNE"=>"北北東","ENE"=>"東北東","ESE"=>"東南東","SSE"=>"南南東","SSW"=>"南南西","WSW"=>"西南西","WNW"=>"西北西","NNW"=>"北北西",_=>text},
        "side"=>text switch{"L" or "left" or "Left"=>"左","R" or "right" or "Right"=>"右","left (light)"=>"左（光）","right (dark)"=>"右（闇）","North"=>"北","South"=>"南","East"=>"東","West"=>"西",_=>Token(text,"dir")},
        "accept"=>text switch{"into"=>"中に入る","out of"=>"外に出る",_=>text},
        "role"=>text switch{"DD" or "DPS"=>"DPS","T/H" or "Tanks/Healers"=>"タンク・ヒーラー","tank"=>"タンク","healer"=>"ヒーラー",_=>text},
        "spot"=>text switch{"in" or "inside"=>"中","out" or "outside"=>"外","front"=>"前","back"=>"後ろ","middle"=>"中央","left" or "Left"=>"左","right" or "Right"=>"右","N" or "north"=>"北","E" or "east"=>"東","S" or "south"=>"南","W" or "west"=>"西",_=>text},
        "action"=>text switch{"stack" or "Stack"=>"頭割り","spread" or "Spread"=>"散開","partner stack" or "Partner stack" or "pair up"=>"ペア頭割り","light party stack"=>"4人組頭割り","Light party"=>"4人組","Role"=>"ロール別",_=>text},
        _=>text
    };
    private static (Dictionary<string,string>,Rule[]) Load()
    {
        // Missing / damaged resource must not break the HUD or inhibit BMR.
        try
        {
            using var st=typeof(BmrHintLocalization).Assembly.GetManifestResourceStream("Fantasia.BmrHintsJa")??throw new InvalidDataException("BmrHintsJa");
            var data=JsonSerializer.Deserialize<Source>(st,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("BmrHintsJa");
            return (data.Fixed,data.Dynamic.OrderByDescending(t=>Slot.Replace(t.Pattern,"").Length).Select(Build).ToArray());
        }
        catch (Exception ex) when(ex is IOException or JsonException or ArgumentException or InvalidOperationException)
        { return (new(StringComparer.Ordinal),[]); }
    }
    private static Rule Build(Template t)
    {
        var slots=Slot.Matches(t.Pattern);
        // Literal instructions and bounded typed slots only. Validate substitution integrity once.
        int pos=0;var assigned=new HashSet<string>();var literals=new List<string>();var holes=new List<Hole>();
        foreach(Match m in slots)
        {
            literals.Add(t.Pattern[pos..m.Index]);
            var id=m.Groups[1].Value;
            if(!assigned.Add(id))throw new InvalidDataException("Duplicate slot "+t.Pattern);
            holes.Add(new(id,m.Groups[2].Value));
            pos=m.Index+m.Length;
        }
        literals.Add(t.Pattern[pos..]);
        if(holes.Count is <1 or >8 || literals.Skip(1).SkipLast(1).Any(string.IsNullOrEmpty))throw new InvalidDataException("Unsupported delimiters "+t.Pattern);
        foreach(Match m in ReplacementSlot.Matches(t.Text))if(!assigned.Contains(m.Groups[1].Value))throw new InvalidDataException("Unknown slot "+t.Pattern);
        // No value may be silently discarded, even where the same name occurs twice in the source.
        foreach(string id in assigned)if(!ReplacementSlot.Matches(t.Text).Any(x=>x.Groups[1].Value==id))throw new InvalidDataException("Dropped slot "+t.Pattern);
        return new Rule([..literals],[..holes],t.Text);
    }
    public static string Translate(string text)
    {
        if(string.IsNullOrEmpty(text)||text.Length>4096)return text;
        if(Cache.TryGetValue(text,out var cached))return cached;
        var result=TranslateUncached(text);
        if(Cache.Count>=512)Cache.Clear();
        if(result!=text)Cache.TryAdd(text,result);
        return result;
    }
    private static string TranslateUncached(string text)
    {
        var (fixedText,rules)=Data.Value;
        if(fixedText.TryGetValue(text,out var ja))return ja;
        foreach(var r in rules)
        {
            if(!text.StartsWith(r.Prefix,StringComparison.Ordinal)||!text.EndsWith(r.Suffix,StringComparison.Ordinal))continue;
            try
            {
                if(r.Render(text) is { } localized)return localized;
            }
            catch(Exception e) when(e is RegexMatchTimeoutException or ArgumentException or NotSupportedException){return text;}
        }
        // BMR CastHint occasionally appends a live timer to an otherwise known fixed instruction.
        try { var left=Regex.Match(text,@"\A(?<base>[^\r\n]+) (?<seconds>"+Num+@")s left\z",RegexOptions.CultureInvariant|RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(25));
        if(left.Success&&fixedText.TryGetValue(left.Groups["base"].Value,out var stem))return stem+"（残り"+left.Groups["seconds"].Value+"秒）"; } catch(RegexMatchTimeoutException) { }
        return text;
    }
}
