namespace Fantasia;

// Plain value snapshots, never hold game-object references across frames.
internal readonly record struct EncounterActor(ulong Id,uint Oid,uint NameId,float X,bool Hostile,bool InCombat,bool Dead,uint Cast,float Remaining,bool Interruptible,ulong CastTarget=0, float Z=0, float Radius=0, bool Targetable=true, bool Invincible=false, ulong Entity=0);
internal readonly record struct EncounterCue(uint Action,string Type,string Text,int Priority,bool Interruptible=false,float? Remaining=null,bool Contextual=false);
internal readonly record struct EncounterPlayer(ulong Id,ulong Entity,float X,float Z,bool Healer=false)
{
    public bool IsSelf(ulong id)=>id!=0&&(id==Id||id==Entity);
}
internal readonly record struct EncounterTether(uint Type,ulong Source,ulong Target);

internal sealed class DutyEncounterTracker(DutyGuideProgress progress)
{
    private ulong _observedId;
    private int _observedIndex=-1;
    public EncounterActor? Active {get;private set;}
    public EncounterActor? Trash {get;private set;}
    public DutyGuideStage? TrashStage {get;private set;}
    public IReadOnlyList<EncounterCue> Cues {get;private set;}=Array.Empty<EncounterCue>();

    public void Clear()
    {
        _observedId=0; _observedIndex=-1; Active=null; Trash=null; TrashStage=null; Cues=Array.Empty<EncounterCue>();
    }

    private static int MatchScore(DutyGuideStage stage,EncounterActor actor)
    {
        if(stage.Oid!=0 && actor.Oid!=0 && stage.Oid==actor.Oid)return 2;
        // Only use the canonical NPC-name row when no OID is known, or the exact ID is absent.
        // Synthetic encounters and different HP/phase incarnations can use a name fallback.
        if(stage.NameId!=0 && actor.NameId==stage.NameId)return stage.Oid==0||actor.Oid==0?1:0;
        return 0;
    }
    private static int Variant(EncounterActor actor)=>actor.X>-10f?1:actor.X is >-25f and <-15f?2:3;
    public static int FindStage(IReadOnlyList<DutyGuideStage> rows,EncounterActor actor,int after)
    {
        int found=-1,score=0;
        for(int i=Math.Max(0,after);i<rows.Count;i++)
        {
            var s=rows[i];
            if(s.Cfc==2&&s.Variant>0&&s.Variant!=Variant(actor))continue;
            int match=MatchScore(s,actor);
            if(match>score){found=i;score=match;}
        }
        return found;
    }

    public void Update(IReadOnlyList<DutyGuideStage> bosses,IReadOnlyList<DutyGuideStage> trash,IReadOnlyList<EncounterActor> actors,EncounterPlayer player=default,IReadOnlyList<EncounterTether>? tethers=null)
    {
        Active=null;Trash=null;TrashStage=null;Cues=Array.Empty<EncounterCue>();
        if(progress.Ended)return;
        if(_observedId!=0)
        {
            foreach(var a in actors)
            {
                if(a.Id!=_observedId)continue;
                // No advancement on despawn, phase transition, target loss, or wipe.
                bool surrendered=_observedIndex>=0&&_observedIndex<bosses.Count&&bosses[_observedIndex].Cfc==4&&
                    bosses[_observedIndex].Module.Contains("CaptainMadison",StringComparison.Ordinal)&&!a.Hostile&&!a.InCombat;
                if(a.Dead||surrendered)
                {
                    progress.Defeated(_observedIndex,true);_observedId=0;_observedIndex=-1;
                }
                else if(a.Hostile&&(a.InCombat||a.Cast!=0))Active=a;
                break;
            }
        }
        if(progress.Ended)return;
        if(Active==null)
        {
            int selected=-1;
            foreach(var a in actors)
            {
                if(a.Dead||!a.Hostile||(!a.InCombat&&a.Cast==0))continue;
                int i=FindStage(bosses,a,progress.Completed+1);
                // Prefer the expected stage, not a distant later boss, if multiple are active.
                if(i>=0&&(selected<0||i<selected)){selected=i;Active=a;}
            }
            if(selected>=0&&Active is {} current)
            {
                progress.Observe(selected);_observedId=current.Id;_observedIndex=selected;
            }
        }
        foreach(var a in actors)
        {
            if(a.Dead||!a.Hostile||(!a.InCombat&&a.Cast==0))continue;
            int i=FindStage(trash,a,0);
            if(i>=0){Trash=a;TrashStage=trash[i];break;}
        }
        DutyGuideStage? activeStage=Active!=null&&progress.Active>=0&&progress.Active<bosses.Count?bosses[progress.Active]:null;
        List<EncounterCue> cues=[];
        HashSet<uint> seen=[];
        if(activeStage!=null&&Active is {} boss)
            AddContextualCues(activeStage,boss,actors,player,tethers??Array.Empty<EncounterTether>(),cues,seen);
        if(activeStage!=null)
            foreach(var rule in activeStage.LiveRules)
            {
                // The contextual Byblos rules replace the old undifferentiated spawn notices.
                if(activeStage.Cfc==31&&activeStage.Oid==0xE83&&rule.Oids.Any(o=>o is 0x10B7 or 0x10C4))continue;
                if(rule.Cast!=0&&seen.Contains(rule.Cast))continue;
                EncounterActor? matched=null;
                foreach(var a in actors)
                {
                    if(a.Dead)continue;
                    if(rule.Cast!=0 && a.Cast==rule.Cast || Array.IndexOf(rule.Oids,a.Oid)>=0)
                    {matched=a;break;}
                }
                if(matched is {} source)
                {
                    cues.Add(new(rule.Cast,rule.Type,rule.Text,rule.Priority,Remaining:rule.Cast!=0&&source.Cast==rule.Cast?source.Remaining:null));
                    if(rule.Cast!=0)seen.Add(rule.Cast);
                }
            }
        foreach(var a in actors.OrderByDescending(a=>player.IsSelf(a.CastTarget)).ThenBy(a=>a.Remaining))
        {
            if(a.Dead||a.Cast==0||!seen.Add(a.Cast))continue;
            DutyGuideCard? card=null;
            // Helpers can carry a boss's cast; only a recognized cast ID in a confirmed
            // active encounter is eligible. Never infer an attack from an ability name.
            if(activeStage!=null)card=FindCard(activeStage,a.Cast);
            if(card==null&&TrashStage!=null&&a.Hostile)card=FindCard(TrashStage,a.Cast);
            if(card!=null)
            {
                string text=card.Text;
                if(card.Targeted&&player.Id!=0&&a.CastTarget!=0&&a.CastTarget!=0xE0000000&&a.CastTarget!=a.Id&&a.CastTarget!=a.Entity)
                {
                    bool self=player.IsSelf(a.CastTarget);
                    if(card.Type=="spread")text=self?"あなたが散開対象！味方から離れる。":"散開対象者から離れる。";
                    if(card.Type=="stack")text=self?"あなたが頭割り対象！味方と集合。":"頭割り対象者に集合。";
                }
                cues.Add(new(card.Action,card.Type,text,card.Priority,a.Interruptible,a.Remaining));
            }
            else if(a.Hostile&&a.Interruptible&&a.InCombat)
                cues.Add(new(a.Cast,"interrupt","詠唱中断可能。中断が必要か確認。",9,true,a.Remaining));
        }
        cues.Sort((a,b)=>{int priority=b.Priority.CompareTo(a.Priority);return priority!=0?priority:(a.Remaining??float.PositiveInfinity).CompareTo(b.Remaining??float.PositiveInfinity);});
        Cues=cues;
    }

    // Hand-reviewed mechanics, scoped by duty and exact boss OID. Never
    // assume an arbitrary cast target means the player is the mechanic target.
    private static void AddContextualCues(DutyGuideStage stage,EncounterActor boss,IReadOnlyList<EncounterActor> actors,
        EncounterPlayer player,IReadOnlyList<EncounterTether> tethers,List<EncounterCue> cues,HashSet<uint> seen)
    {
        bool knownPlayer=player.Id!=0||player.Entity!=0;
        EncounterActor? Find(uint oid)=>actors.Where(a=>a.Oid==oid&&!a.Dead).OrderByDescending(a=>a.Targetable).Select(a=>(EncounterActor?)a).FirstOrDefault();
        EncounterActor? Cast(uint id)=>actors.Where(a=>!a.Dead&&a.Cast==id).OrderByDescending(a=>player.IsSelf(a.CastTarget)).ThenBy(a=>a.Remaining).Select(a=>(EncounterActor?)a).FirstOrDefault();
        void Hint(uint id,string type,string text,int priority,float? remaining=null)
        {
            cues.Add(new(id,type,text,priority,Remaining:remaining,Contextual:true));
            if(id!=0)seen.Add(id);
        }
        void TargetHint(uint action,string type,string self,string other,string unknown)
        {
            if(Cast(action) is {} c)
                Hint(action,type,player.IsSelf(c.CastTarget)?self:knownPlayer&&c.CastTarget!=0&&c.CastTarget!=0xE0000000&&c.CastTarget!=c.Id&&c.CastTarget!=c.Entity?other:unknown,38,c.Remaining);
        }
        switch(stage.Cfc,stage.Oid)
        {
            case (37,0xE91): // Myath: prevent Last Song, not merely heal through it.
                if(Find(0xE92) is {} chyme)
                    Hint(4995,"kill",chyme.Targetable?"緑の大きなスライムを最優先で倒す！":"緑の大きなスライムが出現。攻撃可能になったら最優先で倒す。",60,chyme.Cast==4995?chyme.Remaining:null);
                TargetHint(3808,"spread","あなたが散開対象！味方から離れる。","青い散開対象から離れる。","青いマーカー対象は味方から離れる。");
                TargetHint(3809,"stack","あなたが頭割り対象！味方と集まる。","赤い頭割り対象に集合。","赤いマーカーの頭割り対象に集合。");
                break;
            case (36,0xE8D): // Opinicus: different line-of-sight origins.
                if(Find(0x10A3) is {} tornado)
                    Hint(3695,"shelter",Shelter(tornado,"中央の竜巻"),55,Cast(3695)?.Remaining);
                else if(Cast(3695) is {} gaol)
                    Hint(3695,"shelter","中央の竜巻との間に瓦礫を挟む！",55,gaol.Remaining);
                if(Cast(3696) is {} winter)
                    Hint(3696,"shelter",Shelter(winter,"ボス"),58,winter.Remaining);
                TargetHint(3693,"spread","あなたが対象！味方と瓦礫から離れる。","フリーフォール対象者から離れる。瓦礫を守る。","フリーフォール対象は味方と瓦礫から離れる。");
                break;
            case (34,0x1056): // Charibert: chains are a persistent tether, not a cast.
                if(tethers.Any(t=>t.Type==9&&(player.IsSelf(t.Source)||player.IsSelf(t.Target))))
                    Hint(4147,"tether","あなたに聖なる鎖！つながれた相手から離れて切る。",62);
                else if(Cast(4147) is {} chain)
                    Hint(4147,"tether","聖なる鎖が来る。線が付いたら相手から離れる。",45,chain.Remaining);
                if(Find(0x1059) is {} flame)
                    Hint(4156,"kill",flame.Targetable?"聖火をすべて破壊！次の大ダメージを防ぐ。":"聖火が出現。攻撃可能になったら破壊。",60);
                break;
            case (31,0xE83): // Byblos: distinguish orb target from bystanders.
                if(Find(0x10B7) is {})
                    Hint(0,"kill","64ページを優先して倒す。",60);
                if(Find(0x10C4) is {})
                {
                    var orbs=actors.Where(a=>a.Oid==0x10C4&&!a.Dead).ToArray();
                    var lines=tethers.Where(t=>t.Type==3&&orbs.Any(o=>o.Id==t.Source||o.Entity!=0&&o.Entity==t.Source)).ToArray();
                    if(lines.Any(t=>player.IsSelf(t.Target)))
                        Hint(0,"tether","あなたの光球をビブロスへ！ボスの向こう側へ誘導。かまいたちを避ける。",65);
                    else if(lines.Length>0&&knownPlayer)
                        Hint(0,"special",player.Healer?"味方が光球を誘導中。風を避けて全体HPを維持。":"味方が光球を誘導中。光球の進路とかまいたちを避ける。",45);
                    else
                        Hint(0,"special","光球が出現。線でつながれた人はボスへ誘導する。",45);
                }
                if(boss.Invincible&&player.Healer)
                    Hint(0,"raidwide","ボス無敵中：ボーンシェイカーの連続全体攻撃に備え、HPを維持。",42);
                TargetHint(4163,"spread","あなたに突進！味方を巻き込まない位置へ。","突進対象者とボスの直線から離れる。","突進対象者は味方を巻き込まない位置へ。");
                break;
        }

        string Shelter(EncounterActor origin,string label)
        {
            // A conservative geometric hint: only say to stay when a live rubble
            // disk intersects the segment from the attack origin to the player.
            // Otherwise give the normal instruction, never claim safety.
            if(knownPlayer)
            {
                float dx=player.X-origin.X,dz=player.Z-origin.Z;
                float length2=dx*dx+dz*dz;
                if(length2>0.01f)
                    foreach(var rubble in actors)
                    {
                        if(rubble.Dead||rubble.Radius<=0.35f||rubble.Oid is not (0xE8E or 0x12EE or 0x13A7 or 0x13A8 or 0x13A9 or 0x12EF))continue;
                        float rx=rubble.X-origin.X,rz=rubble.Z-origin.Z;
                        float t=(rx*dx+rz*dz)/length2;
                        float gapX=rx-t*dx,gapZ=rz-t*dz;
                        float r=rubble.Radius-0.35f;
                        if(t>0&&t<1&&gapX*gapX+gapZ*gapZ<r*r&&
                           (player.X-rubble.X)*(player.X-rubble.X)+(player.Z-rubble.Z)*(player.Z-rubble.Z)>rubble.Radius*rubble.Radius)
                            return label+"との間に瓦礫あり。ギミックが終わるまで隠れ続ける。";
                    }
            }
            return label+"との間に瓦礫を挟む！";
        }
    }

    private static DutyGuideCard? FindCard(DutyGuideStage stage,uint action)
    {
        foreach(var card in stage.Cards)if(card.Action==action)return card;
        return null;
    }
}
