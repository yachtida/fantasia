namespace Fantasia;

// All inputs are copied values. No game objects or executable upstream files.
internal readonly record struct CactbotSignal(CactbotEventKind Event,uint Match,ulong Source,ulong Target,
    string SourceName,bool Hostile,bool TargetParty,float Remaining=0,uint Param=0);
internal readonly record struct CactbotContext(ulong Self,byte Role,uint Job)
{
    public bool IsSelf(ulong id)=>id!=0&&id==Self;
}
internal readonly record struct CactbotNotice(uint Action,string Type,string Text,int Priority,float? Remaining);
internal sealed class CactbotRuleEngine
{
    private readonly record struct Key(CactbotEventKind Event,uint Match,ulong Source,ulong Target);
    private sealed record Pending(CactbotHint Hint,CactbotSignal Signal,long When,long Ends,long CastEnds,string Text);
    private Dictionary<Key,CactbotSignal> _previous=[];
    private readonly Dictionary<string,long> _suppressed=[];
    private readonly List<Pending> _pending=[];
    private Dictionary<(CactbotEventKind,uint),CactbotHint[]> _rules=[];
    private uint _zone;
    private int _revision=-1;
    private bool _baseline;
    public void Clear()
    {
        _previous.Clear();_suppressed.Clear();_pending.Clear();_baseline=false;
    }
    public void SetRules(uint zone,int revision,IReadOnlyList<CactbotHint> hints)
    {
        if(_zone==zone&&_revision==revision)return;
        Clear();_zone=zone;_revision=revision;
        _rules=hints.Where(h=>h.Live&&h.Rule!=null).GroupBy(h=>(h.Rule!.Event,h.Rule.Match)).ToDictionary(g=>g.Key,g=>g.ToArray());
    }
    public bool Wants(CactbotEventKind e)=>_rules.Keys.Any(k=>k.Item1==e);
    private static Key Identity(CactbotSignal s)=>new(s.Event,s.Match,s.Source,s.Target);
    public IReadOnlyList<CactbotNotice> Update(long now,CactbotContext player,bool combat,IReadOnlyList<CactbotSignal> snapshots,IReadOnlyList<CactbotSignal> events)
    {
        // Refresh baselines even outside combat, so lingering buffs/actors don't
        // replay as fresh mechanic events on the next pull.
        var current=new Dictionary<Key,CactbotSignal>();
        foreach(var signal in snapshots)current[Identity(signal)]=signal;
        if(!combat)
        {
            _pending.Clear();_suppressed.Clear();_previous=current.Where(x=>x.Key.Event!=CactbotEventKind.Cast).ToDictionary(x=>x.Key,x=>x.Value);_baseline=true;return [];
        }
        foreach(var (key,signal) in current)
            if((!_previous.TryGetValue(key,out var last)||signal.Event==CactbotEventKind.Cast&&signal.Remaining>last.Remaining+0.5f)&&(_baseline||signal.Event==CactbotEventKind.Cast))
                Trigger(signal);
        if(_baseline)
            foreach(var (key,signal) in _previous)
                if(key.Event==CactbotEventKind.Gain&&!current.ContainsKey(key)&&current.ContainsKey(new(CactbotEventKind.Presence,1,key.Target,0)))
                    Trigger(signal with {Event=CactbotEventKind.Lose,Remaining=0});
        // Actual action effects are one-shot; multiple targets are separate events.
        foreach(var signal in events)Trigger(signal);
        _previous=current;_baseline=true;
        _pending.RemoveAll(p=>now>=p.Ends||
            p.Signal.Event==CactbotEventKind.Cast&&p.Hint.Rule!.Delay==0&&p.CastEnds>now&&!current.ContainsKey(Identity(p.Signal)));
        foreach(string k in _suppressed.Where(x=>x.Value<=now).Select(x=>x.Key).ToArray())_suppressed.Remove(k);
        var active=_pending.Where(p=>p.When<=now).Select(p=>new CactbotNotice(
            p.Signal.Event is CactbotEventKind.Cast or CactbotEventKind.Ability?p.Signal.Match:0,
            p.Hint.Type,p.Text,p.Hint.Rule!.Priority,
            p.Signal.Event==CactbotEventKind.Cast&&current.TryGetValue(Identity(p.Signal),out var activeCast)&&activeCast.Remaining>0?activeCast.Remaining:null));
        return active.DistinctBy(x=>(x.Action,x.Text)).OrderByDescending(x=>x.Priority).ThenBy(x=>x.Remaining??float.PositiveInfinity).Take(12).ToArray();

        void Trigger(CactbotSignal signal)
        {
            if(!_rules.TryGetValue((signal.Event,signal.Match),out var candidates))return;
            var matched=new List<(CactbotHint Hint,string Text)>();
            foreach(var hint in candidates)
            {
                var rule=hint.Rule!;
                if(hint.Source.Length>0&&!string.Equals(hint.Source,signal.SourceName,StringComparison.OrdinalIgnoreCase))continue;
                if(signal.Event is CactbotEventKind.Cast or CactbotEventKind.Ability)
                    if(!signal.Hostile&&hint.Source.Length==0&&rule.Condition!=CactbotCondition.SourceSelf)continue;
                bool self=rule.Capture&&player.IsSelf(signal.Target);
                bool known=rule.Capture&&(self||signal.TargetParty);
                bool condition=rule.Condition switch
                {
                    CactbotCondition.Any=>true,CactbotCondition.Self=>self,CactbotCondition.Other=>known&&!self,
                    CactbotCondition.SourceSelf=>rule.Capture&&player.IsSelf(signal.Source),
                    CactbotCondition.Tank=>player.Role==1,CactbotCondition.Healer=>player.Role==4,
                    CactbotCondition.Dps=>player.Role is 2 or 3,CactbotCondition.TankOrBlue=>player.Role==1||player.Job==36,
                    CactbotCondition.HealerOrBlue=>player.Role==4||player.Job==36,_=>false
                };
                if(!condition)continue;
                // With no actual target, use only a response whose upstream semantics
                // permit it. Do not trigger a personal task based on a guessed player.
                string text=hint.Text;
                if(text.StartsWith("対象の場合：",StringComparison.Ordinal))text=text["対象の場合：".Length..];
                if(rule.Response=="tankBuster")
                {
                    if(!known&&player.Role is not (1 or 4))continue;
                    text=self?"あなたにタンク強攻撃！軽減・回復を準備。":"タンクへの強攻撃。軽減・回復を準備。";
                }
                else if(rule.Response=="stackMarkerOn")
                    text=self?"あなたが頭割り対象！味方と集合。":known?"頭割り対象に集合。":"頭割りマーカーに集合。";
                else if(rule.Response=="meteorOnYou"&&known&&!self)continue;
                matched.Add((hint,text));
            }
            // Conflicting rules for this same signal are not guessed. Distinct
            // condition-specific outputs beat unconditional duplicates.
            if(matched.Any(h=>h.Hint.Rule!.Condition!=CactbotCondition.Any))
                matched.RemoveAll(h=>h.Hint.Rule!.Condition==CactbotCondition.Any);
            if(matched.Select(h=>h.Text).Distinct().Count()!=1)return;
            var selected=matched.OrderByDescending(h=>h.Hint.Rule!.Priority).First();
            var r=selected.Hint.Rule!;
            if(_suppressed.TryGetValue(r.Trigger,out long until)&&until>now)return;
            // No unbounded queue or processing beyond the imported rule subset.
            if(_pending.Count>=128)return;
            long when=now+(long)(r.Delay*1000);
            long castEnds=now+(long)(Math.Max(0,signal.Remaining)*1000);
            long ends=when+Math.Max(100,(long)(r.Duration*1000));
            if(r.Delay==0&&signal.Event==CactbotEventKind.Cast)ends=Math.Max(ends,castEnds);
            if(r.Suppress>0)_suppressed[r.Trigger]=now+(long)(r.Suppress*1000);
            _pending.RemoveAll(p=>p.Hint.Rule!.Trigger==r.Trigger&&p.Text==selected.Text);
            _pending.Add(new(selected.Hint,signal,when,ends,castEnds,selected.Text));
        }
    }

}
