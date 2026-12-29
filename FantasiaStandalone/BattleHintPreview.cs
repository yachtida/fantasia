using System.Text.Json;
using System.IO.Compression;

namespace Fantasia;

internal enum PreviewOrigin { Settings, Finder }
internal enum PreviewEvidence { BmrReplay, BmrSource, GuideExample }
internal readonly record struct PreviewStageKey(uint Duty,string Module,int Variant);
internal sealed record PreviewSample(string Label,PreviewEvidence Evidence,IReadOnlyList<EncounterCue> Cues)
{
    public string EvidenceLabel=>Evidence switch
    {
        PreviewEvidence.BmrReplay=>"BMR合成検証",
        PreviewEvidence.BmrSource=>"BMRソース文例",
        _=>"攻略メモ表示例"
    };
}
internal sealed record PreviewClip(PreviewStageKey Key,string Title,IReadOnlyList<PreviewSample> Samples)
{
    public static PreviewStageKey KeyFor(DutyGuideStage stage)=>new(stage.Cfc,stage.Module,stage.Variant);
}
internal sealed record SourceHint(string Text,bool Global,bool Risk,uint Action=0);

// No game objects, combat events, IPC or predictive logic are consulted by the
// preview. It plays an explicit set of independent display examples from offline
// evidence. The same production BMR text projection is used for BMR evidence.
internal sealed class BattleHintPreviewCatalog
{
    private readonly IReadOnlyDictionary<string,SourceHint[]> sources;
    private readonly Dictionary<string,List<PreviewSample>> replayByModule=[];
    public BattleHintPreviewCatalog(TextReader? replay,IReadOnlyDictionary<string,SourceHint[]>? source=null)
    {
        sources=source??new Dictionary<string,SourceHint[]>();
        if(replay==null)return;
        string? line;
        while((line=replay.ReadLine())!=null)
        {
            using var doc=JsonDocument.Parse(line);
            if(!doc.RootElement.TryGetProperty("label",out var lab))continue;
            string label=lab.GetString()??"";
            if(!ReplayLabels.TryGetValue(label,out var ja))continue;
            var state=doc.RootElement.GetProperty("r");
            string mod=state.GetProperty("Module").GetString()??"";
            var player=state.GetProperty("Raid").EnumerateArray().Select(v=>{
                string raw=v.GetString()??"";int pos=raw.LastIndexOf('|');
                return (pos<0?raw:raw[..pos],pos>=0&&raw[(pos+1)..]=="risk");
            });
            var global=state.GetProperty("Global").EnumerateArray().Select(v=>v.GetString()??"");
            var cues=BmrExternalHints.Project(player,global,float.MaxValue,float.MaxValue,label.EndsWith("viewAsTarget",StringComparison.Ordinal)?"Bob":"Alice");
            if(!replayByModule.TryGetValue(mod,out var rows))replayByModule[mod]=rows=[];
            rows.Add(new(ja,PreviewEvidence.BmrReplay,cues));
        }
    }
    public static BattleHintPreviewCatalog Load()
    {
        // Failure of optional preview resources must not disable normal combat HUD.
        try
        {
            var asm=typeof(BattleHintPreviewCatalog).Assembly;
            using var raw=asm.GetManifestResourceStream("Fantasia.HintPreview.Aery");
            using var replay=raw!=null?new StreamReader(raw):null;
            using var source=asm.GetManifestResourceStream("Fantasia.HintPreview.Source");
            using var unpacked=source!=null?new GZipStream(source,CompressionMode.Decompress):null;
            var examples=unpacked!=null?JsonSerializer.Deserialize<SourceDocument>(unpacked):null;
            return new(replay,examples?.Modules);
        }
        catch(Exception){return new(null);}
    }
    private sealed record SourceDocument(string Revision,Dictionary<string,SourceHint[]> Modules);
    public PreviewClip Build(DutyGuideStage stage,string title,Func<uint,string> actionName)
    {
        List<PreviewSample> samples=[];
        HashSet<string> seen=new(StringComparer.Ordinal);
        bool AddUnique(PreviewSample sample)
        {
            // Only exact equal visible payloads are collapsed. Verified empty
            // snapshots and different situations in the real replay stay distinct.
            string key=sample.Evidence+":"+sample.Label+""+string.Join("\u001F",sample.Cues.Select(c=>c.Type+"\u001E"+c.Text));
            if(sample.Evidence!=PreviewEvidence.BmrReplay&&!seen.Add(key))return false;
            seen.Add(key);samples.Add(sample);return true;
        }
        string shortName=stage.Module.Split('.').Last();
        if(stage.Cfc==39&&replayByModule.TryGetValue(shortName,out var replay))
            foreach(var frame in replay)AddUnique(frame);
        if(sources.TryGetValue(stage.Module,out var source))
            foreach(var hint in source)
            {
                var cues=BmrExternalHints.Project(hint.Global?[]:[(hint.Text,hint.Risk)],hint.Global?[hint.Text]:[],
                    float.MaxValue,float.MaxValue,"");
                if(cues.Count>0)
                {
                    string name=hint.Action!=0?actionName(hint.Action):"";
                    string category=hint.Global?"上流の全体通知文":hint.Risk?"上流の危険時通知文例":"上流の通常通知文例";
                    AddUnique(new(name.Length>0?name+"："+category:category,PreviewEvidence.BmrSource,cues));
                }
            }
        // The BMR-derived catalog is evidence about potential actions, not the
        // upstream notification engine's exact text, trigger state or timeline.
        foreach(var card in stage.Cards)
        {
            if(string.IsNullOrWhiteSpace(card.Text))continue;
            string name=card.Action!=0?actionName(card.Action):"";
            string text=name.Length>0?name+"： "+card.Text:card.Text;
            var type=card.Type switch {"circle" or "cone" or "donut" or "rect"=>"avoid",_=>card.Type};
            AddUnique(new(name.Length>0?name:"技・対処の例",PreviewEvidence.GuideExample,[new(type,text,card.Type=="raidwide"?60:90)]));
        }
        foreach(var warning in stage.Critical)
            if(!string.IsNullOrWhiteSpace(warning))
                AddUnique(new("重要メモの例",PreviewEvidence.GuideExample,[new("special",warning,90)]));
        foreach(var note in stage.Notes)
            if(!string.IsNullOrWhiteSpace(note))
                AddUnique(new("攻略メモの例",PreviewEvidence.GuideExample,[new("special",note,10)]));
        return new(PreviewClip.KeyFor(stage),title,samples);
    }
    private static readonly Dictionary<string,string> ReplayLabels=new(StringComparer.Ordinal)
    {
        ["rangda.self"]="自分に雷の線が付く",
        ["rangda.other"]="味方に雷の線が付く",
        ["rangda.other.local2"]="線の対象者側から見る",
        ["rangda.clear"]="雷の線が消える",
        ["rangda.donut.outside"]="雷放射：危険位置",
        ["rangda.donut.inside"]="雷放射：安全位置",
        ["rangda.castend"]="雷放射：詠唱終了",
        ["gyascutus.gas"]="可燃性ガス：危険な外周",
        ["gyascutus.gas.castend"]="詠唱終了後も外周の危険が残る",
        ["gyascutus.floor.unsupported"]="床変化イベント未受信時",
        ["gyascutus.floor.extended"]="床変化イベントを受信",
        ["gyascutus.nowshrunk"]="床変化後",
        ["gyascutus.bellow"]="竜の咆哮：全体攻撃",
        ["gyascutus.slam.unsafe"]="ボディスラム：危険な着地点",
        ["gyascutus.slam.safe"]="ボディスラム：安全な着地点",
        ["gyascutus.castend"]="ボディスラム：詠唱終了",
        ["nidhogg.30203"]="拘束の予告動作",
        ["nidhogg.status.only"]="状態変化のみ観測",
        ["nidhogg.cast.only"]="詠唱のみ観測",
        ["nidhogg.fetters.other"]="味方の拘束",
        ["nidhogg.fetters.other.viewAsTarget"]="拘束された本人の視点",
        ["nidhogg.fetters.clear"]="味方の拘束解除",
        ["nidhogg.fetters.self"]="自分の拘束",
        ["nidhogg.fetters.clear2"]="自分の拘束解除",
        ["nidhogg.stack"]="頭割り：集合が必要",
        ["nidhogg.stack.target"]="頭割り対象者側から見る",
        ["nidhogg.spread.self"]="自分が散開対象",
        ["nidhogg.spread.other"]="味方の散開範囲内",
        ["nidhogg.spread.other.safe"]="味方の散開範囲外",
        ["nidhogg.castend"]="範囲詠唱終了"
    };
}

// Timings are deliberately independent of game time; every entry is a sample
// card, not a chronological claim about an encounter. Own this session exactly
// once, cancel on navigation, unsafe UI or actual combat, and keep real notices
// on the existing BMR path.
internal sealed class BattleHintPreviewPlayer
{
    public PreviewClip? Clip{get;private set;}
    public PreviewOrigin Origin{get;private set;}
    public int Index{get;private set;}
    public bool Playing{get;private set;}
    public bool Finished{get;private set;}
    private long last,elapsed;
    private int interval=2400;
    public int IntervalMs=>interval;
    public PreviewSample? Current=>Clip!=null?Clip.Samples[Index]:null;
    public bool Start(PreviewClip clip,PreviewOrigin origin,long now,bool permitted)
    {
        Stop();
        if(!permitted||clip.Samples.Count==0)return false;
        Clip=clip;Origin=origin;Playing=true;last=now;return true;
    }
    public void Stop(){Clip=null;Index=0;Playing=false;Finished=false;last=elapsed=0;}
    public void Stop(PreviewOrigin origin){if(Clip!=null&&Origin==origin)Stop();}
    public bool Owns(PreviewOrigin origin,PreviewStageKey key)=>Clip!=null&&Origin==origin&&Clip.Key==key;
    public void Toggle(long now)
    {
        if(Clip==null)return;
        if(Playing){Tick(now,true);Playing=false;return;}
        if(Finished){Index=0;elapsed=0;Finished=false;}
        Playing=true;last=now;
    }
    public void Seek(int index,long now)
    {
        if(Clip==null)return;
        Index=Math.Clamp(index,0,Clip.Samples.Count-1);Playing=false;Finished=false;elapsed=0;last=now;
    }
    public void Step(int delta,long now)=>Seek(Index+Math.Sign(delta),now);
    public void Reset(long now)=>Seek(0,now);
    public void SetInterval(int ms,long now)
    {
        interval=Math.Clamp(ms,1000,6000);
        elapsed=0;last=now; // explicit UI setting starts the current sample again
    }
    public void Tick(long now,bool permitted)
    {
        if(!permitted){Stop();return;}
        if(Clip==null||!Playing)return;
        // No catch-up storm after suspension, and no timer arithmetic on a
        // negative clock delta from the caller's monotonic clock.
        elapsed+=Math.Clamp(now-last,0,interval);last=now;
        if(elapsed<interval)return;
        elapsed=0;
        if(Index+1<Clip.Samples.Count)Index++;
        else{Playing=false;Finished=true;}
    }
    public IReadOnlyList<FantasiaHudLine> Rows(bool showRaidwide,bool showMechanic)
    {
        if(Current is not {} sample||Clip==null)return [];
        // Persistent badge prevents a demonstration from looking like a
        // real battle notification, including during deliberate empty snapshots.
        return [new($"プレビュー • {sample.EvidenceLabel} • {Index+1}/{Clip.Samples.Count}",FantasiaHudTone.Safe),
            ..BmrExternalHints.FormatRows(sample.Cues,showRaidwide,showMechanic)];
    }
}
