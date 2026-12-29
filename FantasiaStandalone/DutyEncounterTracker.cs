namespace Fantasia;

// Plain value snapshots, never hold game-object references across frames.
internal readonly record struct EncounterActor(ulong Id,uint Oid,uint NameId,float X,bool Hostile,bool InCombat,bool Dead);

// Static guide chapter selection only. No mechanic inference or notification output.
internal sealed class DutyEncounterTracker(DutyGuideProgress progress)
{
    private ulong _observedId;
    private int _observedIndex=-1;
    public EncounterActor? Active {get;private set;}
    public EncounterActor? Trash {get;private set;}
    public DutyGuideStage? TrashStage {get;private set;}

    public void Clear()
    {
        _observedId=0; _observedIndex=-1; Active=null; Trash=null; TrashStage=null;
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

    public void Update(IReadOnlyList<DutyGuideStage> bosses,IReadOnlyList<DutyGuideStage> trash,IReadOnlyList<EncounterActor> actors)
    {
        Active=null;Trash=null;TrashStage=null;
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
                else if(a.Hostile&&a.InCombat)Active=a;
                break;
            }
        }
        if(progress.Ended)return;
        if(Active==null)
        {
            int selected=-1;
            foreach(var a in actors)
            {
                if(a.Dead||!a.Hostile||!a.InCombat)continue;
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
            if(a.Dead||!a.Hostile||!a.InCombat)continue;
            int i=FindStage(trash,a,0);
            if(i>=0){Trash=a;TrashStage=trash[i];break;}
        }
    }
}
