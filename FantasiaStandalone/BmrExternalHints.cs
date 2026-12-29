
using System.Text.Json;
namespace Fantasia;

internal readonly record struct EncounterCue(string Type,string Text,int Priority,float? Remaining=null);

internal interface IBmrHintReader
{
    bool Available {get;}
    (int,int) ApiVersion();
    string GetForDuty(uint cfc);
    bool HasActiveModule();
    string? ActiveModuleType();
    List<(string Text,bool IsRisk)> PlayerHints();
    List<string> GlobalHints();
    float RaidwideIn();
    float TankbusterIn();
}

// A full snapshot, not a stream of one-shot warnings. Never re-issue a vanished hazard.
// No calls from the draw path, and no BMR binary is copied or referenced.
internal sealed class BmrExternalHints(IBmrHintReader reader)
{
    public bool Active {get;private set;}
    public IReadOnlyList<EncounterCue> Cues {get;private set;}=[];
    public string Status {get;private set;}="戦闘待機中";
    private long next, probe;
    private uint zone, duty;
    private HashSet<string>? modules;
    private bool connected,wasFighting;
    public void Reset()
    {
        zone=duty=0; next=probe=0; modules=null;connected=wasFighting=false; Stop("戦闘待機中");
    }
    private void Stop(string why){Active=false; Cues=Array.Empty<EncounterCue>(); Status=why;}
    public void Refresh(long now,uint currentZone,uint cfc,bool inCombat,string playerName)
    {
        if(currentZone!=zone||cfc!=duty){Reset();zone=currentZone;duty=cfc;}
        if(wasFighting!=inCombat){next=0;wasFighting=inCombat;}
        if(!inCombat) {Active=false;Cues=[];}
        if(now<next)return;
        next=now+(inCombat?100:1000);
        if(now<probe && !connected)return;
        try
        {
            if(!reader.Available){Blocked(now,"BMR未接続・対応IPCなし：戦闘通知は利用できません");return;}
            if(!connected||now>=probe)
            {
                if(reader.ApiVersion().Item1!=1){Blocked(now,"BMRのAPIが非互換：戦闘通知は利用できません");return;}
                connected=true;modules=null;probe=now+10000;
            }
            if(duty==0||zone==0){Stop("BMR接続済み：コンテンツ内の戦闘を待機");return;}
            if(modules==null)
            {
                using var doc=JsonDocument.Parse(reader.GetForDuty(duty));
                HashSet<string> valid=new(StringComparer.Ordinal);
                foreach(var m in doc.RootElement.EnumerateArray())
                    if(m.GetProperty("GroupID").GetUInt32()==duty&&m.GetProperty("CanLoad").GetBoolean()&&
                       m.GetProperty("Type").GetString() is {Length:>0} type)valid.Add(type);
                modules=valid;
            }
            if(modules.Count==0){Stop("BMR：このコンテンツは未対応か無効です");return;}
            if(!inCombat){Stop("BMR接続済み：戦闘待機中");return;}
            if(!reader.HasActiveModule() || reader.ActiveModuleType() is not string module || !modules.Contains(module))
            {Stop("BMR：対象戦闘モジュールは非アクティブ");return;}
            Cues=Project(reader.PlayerHints(),reader.GlobalHints(),reader.RaidwideIn(),reader.TankbusterIn(),playerName);
            Active=true;Status="BMRの戦闘判定を使用中（読み取り専用）";
        }
        catch(Exception){Blocked(now,"BMRの応答が途切れました：戦闘通知なし");}
    }
    // Translation and formatting only. BMR owns all mechanic decisions.
    internal static IReadOnlyList<EncounterCue> Project(IEnumerable<(string Text,bool IsRisk)> playerHints,
        IEnumerable<string> globalHints,float raidwide,float tank,string playerName)
    {
        var collected=new Dictionary<string,EncounterCue>(StringComparer.Ordinal);
        void Add(string raw,bool risk,bool global,float? seconds=null)
        {
            if(string.IsNullOrWhiteSpace(raw))return;
            var text=raw.Trim();
            string ja=BmrHintLocalization.Translate(text);
            // Classify presentation of existing text. No gameplay-data inference.
            string category=text switch
            {
                "Pass the tether to a statue!"=>"tether",
                "Raidwide" or "Raidwide damage incoming!" or "Raidwide damage incoming"=>"raidwide",
                "Tankbuster"=>"tank",
                "Stack!"=>"stack", "Spread!" or "Spread out!" or "GTFO from spreads!"=>"spread",
                "GTFO from aoe!" or "Move out of the AoE!"=>"avoid",
                "About to be knocked into danger!"=>"knockback",
                _=> ja.StartsWith("全体攻撃",StringComparison.Ordinal)?"raidwide":
                    ja.StartsWith("タンク強攻撃",StringComparison.Ordinal)?"tank":
                    ja.StartsWith("頭割り",StringComparison.Ordinal)?"stack":
                    ja.StartsWith("散開",StringComparison.Ordinal)?"spread":"special"
            };
            // Global hints and scalar damage countdowns may describe the same event.
            // Canonicalize the common single-event text only; never conflate multiple
            // independent warnings just because they share a category.
            if(text is "Raidwide" or "Raidwide damage incoming!" or "Raidwide damage incoming")ja="全体攻撃が来る";
            if(text=="Tankbuster")ja="タンク強攻撃";
            const string bound="Destroy fetters on ";
            if(text.StartsWith(bound,StringComparison.Ordinal)&&text.EndsWith('!')&&text.Length>bound.Length+1)
            {
                string target=text[bound.Length..^1];
                category="kill";
                ja=target==playerName?"自分が拘束中：味方に解除してもらう！":target+" の拘束具を壊す！";
            }
            int priority=risk?90:global?60:10;
            var cue=new EncounterCue(category,ja,priority,seconds);
            if(!collected.TryGetValue(ja,out var prev))collected.Add(ja,cue);
            else collected[ja]=prev with { Priority=Math.Max(prev.Priority,priority),Remaining=prev.Remaining??seconds };
        }
        foreach(var (text,risk) in playerHints)Add(text,risk,false);
        foreach(var text in globalHints)Add(text,false,true);
        if(Visible(raidwide)&&(collected.ContainsKey("全体攻撃が来る")||!collected.Values.Any(c=>c.Type=="raidwide")))Add("Raidwide",false,true,raidwide);
        if(Visible(tank)&&(collected.ContainsKey("タンク強攻撃")||!collected.Values.Any(c=>c.Type=="tank")))Add("Tankbuster",false,true,tank);
        // Publish only after every call succeeded; a mid-frame unload never shows partial data.
        return collected.Values.OrderByDescending(c=>c.Priority).ToArray();
    }
    private static bool Visible(float seconds)=>float.IsFinite(seconds)&&seconds>=0&&seconds<=15;
    private void Blocked(long now,string why){modules=null;connected=false;probe=now+2000;Stop(why);}
    public IEnumerable<FantasiaHudLine> HudRows(bool showRaidwide,bool showMechanic)=>FormatRows(Cues,showRaidwide,showMechanic);
    internal static IEnumerable<FantasiaHudLine> FormatRows(IReadOnlyList<EncounterCue> cues,bool showRaidwide,bool showMechanic)
    {
        int displayed=0;
        foreach(var cue in cues)
        {
            bool raid=cue.Type=="raidwide";
            if(raid?!showRaidwide:!showMechanic)continue;
            string text=cue.Remaining is float t?$"残り{Math.Ceiling(t)}秒  {cue.Text}":cue.Text;
            string icon=cue.Type switch {"raidwide"=>"全体攻撃","tank"=>"強攻撃","stack"=>"集合","spread"=>"散開","knockback"=>"ノックバック","avoid"=>"回避","tether"=>"線処理","kill"=>"優先撃破",_=>"ギミック"};
            if(displayed++>=7)yield break;
            yield return new(text,cue.Priority==10?FantasiaHudTone.Normal:raid?FantasiaHudTone.Title:FantasiaHudTone.Warning,cue.Priority==10?"":icon);
        }
    }
}
