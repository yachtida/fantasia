namespace BossMod;

internal readonly record struct FantasiaFlag(uint Territory,uint Map,float X,float Z);
internal readonly record struct FantasiaCrystal(uint Id,byte SubIndex,uint Territory,uint Map,Vector3 Position,uint Gil,string Name);

internal interface IFantasiaTeleportService
{
    IReadOnlyList<FantasiaCrystal> Candidates(FantasiaFlag flag);
    bool TryTeleport(FantasiaCrystal crystal);
}

// Planning uses only known unlocked crystals on the exact map. Conservative horizontal
// time estimate: loading/cast cost plus a safety margin; never charge merely for a closer icon.
internal static class FantasiaTeleportPlanner
{
    public static float Distance(Vector2 a, Vector2 b)=>Vector2.Distance(a,b);
    public static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    public static bool Matches(FantasiaFlag a,FantasiaFlag b)=>a.Territory==b.Territory&&a.Map==b.Map&&
        MathF.Abs(a.X-b.X)<.05f&&MathF.Abs(a.Z-b.Z)<.05f;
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
            if(c.Id==0||c.SubIndex!=0||c.Territory!=flag.Territory||c.Map!=flag.Map||c.Gil>maxGil||!Finite(c.Position))continue;
            var targetDistance=Distance(new(c.Position.X,c.Position.Z),target);
            float estimate=18f+targetDistance/speed; // cast, loading and mounting estimate
            if(estimate<best || (chosen.HasValue&&MathF.Abs(estimate-best)<.01f&&c.Gil<chosen.Value.Gil))
            {best=estimate;chosen=c;}
        }
        return chosen;
    }
}
