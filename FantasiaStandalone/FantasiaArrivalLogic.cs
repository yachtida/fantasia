namespace Fantasia;

internal enum ArrivalInteractionOutcome { Wait, Sent, Stop }
internal readonly record struct ArrivalInteractionResult(ArrivalInteractionOutcome Outcome,string Message);

// A single interaction is armed by an explicit quest/wind move, never by a map
// flag. A completed route and a live validated target are both required.
internal sealed class FantasiaArrivalInteraction
{
    private Func<ArrivalInteractionResult>? _attempt;
    private long? _arrived;
    private long _nextAttempt;
    public bool Armed=>_attempt!=null;
    public bool Pending=>Armed&&_arrived.HasValue;
    public void Arm(Func<ArrivalInteractionResult>? attempt){Cancel();_attempt=attempt;}
    public void Arrived(long now){if(Armed)_arrived??=now;}
    public void Cancel(){_attempt=null;_arrived=null;_nextAttempt=0;}
    public ArrivalInteractionResult? Tick(long now)
    {
        if(_attempt==null||_arrived is not {} arrived)return null;
        if(now-arrived>=10000){Cancel();return new(ArrivalInteractionOutcome.Stop,"対象を確認できませんでした。手動で調べてください。");}
        if(now-arrived<200||now<_nextAttempt)return null; // allow path stop and movement state to settle
        _nextAttempt=now+100;
        var result=_attempt();
        if(result.Outcome!=ArrivalInteractionOutcome.Wait)Cancel(); // one attempt; no dialogue automation
        return result;
    }
}

internal readonly record struct ArrivalObject(uint Id,bool CorrectKind,bool Targetable,Vector3 Position);
internal static class FantasiaArrivalTarget
{
    // Require one exact, visible object near the expected XYZ and within interaction
    // distance. Identical base IDs on adjacent floors/instances never pick arbitrarily.
    public static int Pick(uint id,Vector3 target,Vector3 player,IReadOnlyList<ArrivalObject> objects)
    {
        if(id==0||!Finite(target)||!Finite(player))return -1;
        int match=-1;
        for(int i=0;i<objects.Count;i++)
        {
            var obj=objects[i];
            if(obj.Id!=id||!obj.CorrectKind||!obj.Targetable||!Finite(obj.Position)||
                MathF.Abs(obj.Position.Y-target.Y)>3f||Vector3.DistanceSquared(obj.Position,target)>8f*8f)continue;
            if(match>=0)return -2; // ambiguous even if one duplicate is slightly closer
            match=i;
        }
        if(match<0)return -1;
        var position=objects[match].Position;
        return MathF.Abs(position.Y-player.Y)<=2.5f&&Vector3.DistanceSquared(position,player)<=4.5f*4.5f?match:-1;
    }
    private static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
}
