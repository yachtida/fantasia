namespace Fantasia;

internal readonly record struct QuestGuidePoint(uint Territory, uint Map, Vector3 Position, uint NpcBaseId=0, bool PreciseElevation=true,float Radius=0,uint EventObjectBaseId=0,bool AutoInteractBlocked=false)
{
    public uint InteractionId=>NpcBaseId!=0?NpcBaseId:EventObjectBaseId;
    public bool IsArea=>!PreciseElevation&&float.IsFinite(Radius)&&Radius>0;
    public bool Valid => Territory != 0 && Map != 0 && float.IsFinite(Position.X) &&
        float.IsFinite(Position.Y) && float.IsFinite(Position.Z);
}

internal readonly record struct QuestGuideCandidate(uint Sequence, bool Checked, QuestGuidePoint Point);

internal readonly record struct QuestNpcCandidate(uint BaseId,Vector3 Position);
internal readonly record struct QuestGatewayCandidate(QuestGuidePoint Point,bool CurrentMap,float Distance,uint Gil);

internal static class FantasiaQuestGuideLogic
{
    // Quest.ToDoCompleteSeq denotes the step of this objective, including 255 for turn-in.
    // Never advance to a later step just because the current one has no marker.
    public static List<QuestGuidePoint> Select(uint sequence, IEnumerable<QuestGuideCandidate> candidates)
    {
        var results = new List<QuestGuidePoint>();
        foreach (var c in candidates)
            if (c.Sequence == sequence && !c.Checked && c.Point.Valid && !results.Contains(c.Point))
                results.Add(c.Point);
        return results;
    }

    // Match the exact event NPC base ID and a nearby location, never an unrelated NPC.
    public static QuestGuidePoint ResolveNpc(QuestGuidePoint point,IEnumerable<QuestNpcCandidate> candidates)
    {
        if(point.InteractionId==0||!point.Valid)return point;
        float best=float.PositiveInfinity;QuestGuidePoint result=point;
        foreach(var npc in candidates)
        {
            if(npc.BaseId!=point.InteractionId||!float.IsFinite(npc.Position.X)||!float.IsFinite(npc.Position.Y)||!float.IsFinite(npc.Position.Z))continue;
            var d=Vector2.DistanceSquared(new(point.Position.X,point.Position.Z),new(npc.Position.X,npc.Position.Z));
            if(d>=32f*32f)continue;
            // If exact height is known, prefer the same floor for duplicate base IDs.
            float dy=npc.Position.Y-point.Position.Y;
            if(point.PreciseElevation&&MathF.Abs(dy)>32f)continue;
            float score=point.PreciseElevation?d+dy*dy:d;
            if(score<best){best=score;result=point with {Position=npc.Position,PreciseElevation=true};}
        }
        return result;
    }

    // The live macro is evaluated on the newest stage at every user press.
    // Same-map/current-territory objectives take priority, then closest actual point.
    public static QuestGuidePoint? PickDestination(IReadOnlyList<QuestGuidePoint> points,uint territory,uint map,Vector3? here)
    {
        QuestGuidePoint? chosen=null;
        int bestScope=-1;float bestDistance=float.PositiveInfinity;
        foreach(var point in points)
        {
            if(!point.Valid)continue;
            int scope=point.Territory!=territory?0:point.Map==map?2:1;
            float distance=scope>0&&here.HasValue?Vector3.DistanceSquared(here.Value,point.Position):0;
            if(scope>bestScope||scope==bestScope&&distance<bestDistance)
            {chosen=point;bestScope=scope;bestDistance=distance;}
        }
        return chosen;
    }

    // Rank only verified map-to-map transition markers; prefer the current map,
    // otherwise a map with an unlocked crystal and a shorter approach.
    public static QuestGatewayCandidate? PickGateway(IEnumerable<QuestGatewayCandidate> options)
    {
        var candidates=options.Where(x=>x.Point.Valid&&float.IsFinite(x.Distance)&&x.Distance>=0)
            .OrderByDescending(x=>x.CurrentMap).ThenBy(x=>x.Distance).ThenBy(x=>x.Gil).ToArray();
        return candidates.Length==0?null:candidates[0];
    }

    public static bool MatchesFlag(QuestGuidePoint point,uint territory,uint map,float x,float z) =>
        point.Valid&&territory==point.Territory&&map==point.Map&&float.IsFinite(x)&&float.IsFinite(z)&&
        MathF.Abs(x-point.Position.X)<.1f&&MathF.Abs(z-point.Position.Z)<.1f;

    // Movement must never use a stale flag if the native write is rejected.
    public static bool MarkAndMove(QuestGuidePoint point,Func<bool> mark,Action start)
    {
        if(!point.Valid||!mark())return false;
        start();
        return true;
    }

    public static uint? NextSequence(uint current,IEnumerable<uint> sequences)
    {
        uint? next=null;
        foreach(var seq in sequences)
            if(seq>current&&seq<=255&&(!next.HasValue||seq<next.Value))next=seq;
        return next;
    }

    // The game uses script file IDs, e.g. HeaVnz401_01819, in the corresponding quest/018 sheet.
    public static string? QuestTextSheet(uint id,string script)
    {
        if(id<65536||id>=131072||string.IsNullOrWhiteSpace(script))return null;
        foreach(var c in script)if(!char.IsAsciiLetterOrDigit(c)&&c!='_')return null;
        uint number=id&0xffff;
        if(!script.EndsWith("_"+number.ToString("D5",System.Globalization.CultureInfo.InvariantCulture),StringComparison.Ordinal))return null;
        return $"quest/{number/100:D3}/{script}";
    }

    // A dynamic text payload may be stripped from a future objective. Do not invent its target.
    public static string PreviewText(string text)
    {
        text=text.Trim();
        if(text.Length==0)return "";
        if(text.StartsWith("を")||text.StartsWith("に")||text.StartsWith("と")||text.StartsWith("の"))
            return "対象"+text+"（詳細は進行時に確定）";
        return text;
    }

    // Confirmed corrections for raw AetherCurrent rows that reference the wrong quest.
    // Apply only if the game's original mapping still matches the known erroneous pair.
    public static uint CurrentQuest(uint current, uint quest) => (current, quest) switch
    {
        (2818065,67328) => 67326,
        (2818066,67334) => 67333,
        (2818096,67365) => 67364,
        (2818110,67437) => 67410,
        (2818328,70030) => 69793,
        _ => quest
    };
}


// Detect newly accepted quests from the complete live quest list. The first
// readable sample for each character is a baseline, never an acceptance event.
// A manually cleared selection stays cleared until a genuinely new quest arrives.
internal sealed class QuestAutoTracker
{
    private ulong _owner;
    private HashSet<uint>? _previous;
    public void Reset(){_owner=0;_previous=null;}
    public uint Observe(ulong owner,IEnumerable<uint> accepted,uint preferred=0)
    {
        if(owner==0){Reset();return 0;}
        var current=accepted.Where(id=>id>=0x10000&&id<0x20000).ToHashSet();
        if(owner!=_owner||_previous==null){_owner=owner;_previous=current;return 0;}
        var added=current.Where(x=>!_previous.Contains(x)).ToArray();
        _previous=current;
        if(preferred!=0&&added.Contains(preferred))return preferred;
        return added.Length==1?added[0]:0;
    }
}
