namespace Fantasia;

internal readonly record struct FantasiaFlag(uint Territory,uint Map,float X,float Z);
internal readonly record struct FantasiaCrystal(uint Id,byte SubIndex,uint Territory,uint Map,Vector3 Position,uint Gil,string Name);

internal interface IFantasiaTeleportService
{
    IReadOnlyList<FantasiaCrystal> Candidates(FantasiaFlag flag);
    bool TryTeleport(FantasiaCrystal crystal);
    string LastFailure => "";
}

// Planning uses only known unlocked crystals on the exact map. Conservative horizontal
// time estimate: loading/cast cost plus a safety margin; never charge merely for a closer icon.
internal static class FantasiaTeleportPlanner
{
    public static float Distance(Vector2 a, Vector2 b)=>Vector2.Distance(a,b);
    public static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    public static bool Matches(FantasiaFlag a,FantasiaFlag b)=>a.Territory==b.Territory&&a.Map==b.Map&&
        MathF.Abs(a.X-b.X)<.05f&&MathF.Abs(a.Z-b.Z)<.05f;
    // MapMarker positions are 0..2048 pixel coordinates. Invert the same map
    // conversion used for native world-to-map positions.
    public static Vector3? MarkerWorld(float x,float z,uint sizeFactor,short offsetX,short offsetY)
    {
        if(sizeFactor==0||!float.IsFinite(x)||!float.IsFinite(z)||x<0||x>2048||z<0||z>2048)return null;
        float scale=sizeFactor/100f;
        return new((x-1024)/scale-offsetX,0,(z-1024)/scale-offsetY);
    }
    public static bool Eligible(FantasiaFlag flag,FantasiaCrystal c,uint maxGil)=>
        c.Id!=0&&c.SubIndex==0&&c.Territory==flag.Territory&&c.Map==flag.Map&&c.Gil<=maxGil&&Finite(c.Position);
    public static float? RouteLength(Vector3 start,Vector3 target,IReadOnlyList<Vector3> path)
    {
        if(!Finite(start)||!Finite(target)||path.Count==0||Vector3.Distance(path[^1],target)>4f)return null;
        float length=0;var prev=start;
        foreach(var point in path)
        {
            if(!Finite(point))return null;
            length+=Vector3.Distance(prev,point);prev=point;
        }
        return float.IsFinite(length)?length:null;
    }
    // A short time-budget fallback uses horizontal estimates only for candidates
    // whose query never resolved. Known failed paths are excluded by the caller.
    public static FantasiaCrystal? ChooseBudgetFallback(FantasiaFlag flag, Vector3 origin, float? directDistance,
        bool fly, IReadOnlyList<(FantasiaCrystal Crystal,float Distance)> measured, IReadOnlyList<FantasiaCrystal> unmeasured)
    {
        float speed=fly?20:10;
        var target=new Vector2(flag.X,flag.Z);
        var direct=directDistance??Distance(new(origin.X,origin.Z),target);
        List<(FantasiaCrystal Crystal,float Distance)> choices=new(measured);
        foreach(var c in unmeasured)
        {
            float distance=Distance(new(c.Position.X,c.Position.Z),target);
            // If direct is proven unreachable do not spend gil on an unverified far-away portal.
            if(float.IsPositiveInfinity(direct)&&distance>200)continue;
            choices.Add((c,distance+speed*6)); // uncertainty margin, in addition to 8s saving threshold
        }
        return ChooseMeasured(direct,fly,choices);
    }
    public static FantasiaCrystal? ChooseMeasured(float directDistance,bool fly,IReadOnlyList<(FantasiaCrystal Crystal,float Distance)> candidates)
    {
        float speed=fly?20:10;
        float best=directDistance/speed-8;
        FantasiaCrystal? chosen=null;
        foreach(var (crystal,distance) in candidates)
        {
            if(!float.IsFinite(distance)||distance<0)continue;
            float eta=18+distance/speed;
            if(eta<best || chosen.HasValue&&MathF.Abs(eta-best)<.01f&&crystal.Gil<chosen.Value.Gil)
            {best=eta;chosen=crystal;}
        }
        return chosen;
    }
    public static FantasiaCrystal? Choose(FantasiaFlag flag,Vector3 current,bool sameMap,bool fly,uint maxGil,IReadOnlyList<FantasiaCrystal> candidates)
    {
        if(flag.Territory==0||flag.Map==0||!float.IsFinite(flag.X)||!float.IsFinite(flag.Z)||!Finite(current))return null;
        float speed=fly?20:10;
        var target=new Vector2(flag.X,flag.Z);
        var direct=sameMap?Distance(new(current.X,current.Z),target)/speed:float.PositiveInfinity;
        float best=direct-8f; // request a meaningful saving rather than break even
        FantasiaCrystal? chosen=null;
        foreach(var c in candidates)
        {
            if(!Eligible(flag,c,maxGil))continue;
            var targetDistance=Distance(new(c.Position.X,c.Position.Z),target);
            float estimate=18f+targetDistance/speed; // cast, loading and mounting estimate
            if(estimate<best || (chosen.HasValue&&MathF.Abs(estimate-best)<.01f&&c.Gil<chosen.Value.Gil))
            {best=estimate;chosen=c;}
        }
        return chosen;
    }
}

