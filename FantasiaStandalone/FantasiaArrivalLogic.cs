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
    private string? _lastWait;
    public bool Armed=>_attempt!=null;
    public bool Pending=>Armed&&_arrived.HasValue;
    public void Arm(Func<ArrivalInteractionResult>? attempt){Cancel();_attempt=attempt;}
    public void Arrived(long now){if(Armed)_arrived??=now;}
    public void Cancel(){_attempt=null;_arrived=null;_nextAttempt=0;_lastWait=null;}
    public ArrivalInteractionResult? Tick(long now)
    {
        if(_attempt==null||_arrived is not {} arrived)return null;
        if(now-arrived>=10000){string detail=_lastWait??"対象の確認待ち";Cancel();return new(ArrivalInteractionOutcome.Stop,$"自動インタラクトの待機時間を超過しました（{detail}）。手動で調べてください。");}
        if(now-arrived<200||now<_nextAttempt)return null; // allow path stop and movement state to settle
        _nextAttempt=now+100;
        var result=_attempt();
        if(result.Outcome!=ArrivalInteractionOutcome.Wait)Cancel();
        else _lastWait=result.Message; // one attempt; no dialogue automation
        return result;
    }
}

// After MTR's landing or Fantasia's dismount, a transient grounded frame
// can precede the client jumping condition. Require sustained observations
// before the one interaction, not a blind sleep followed by a send.
internal sealed class ArrivalGroundStability
{
    internal const int StableMs=300;
    private long? _since;
    public bool Ready(long now,bool grounded)
    {
        if(!grounded){_since=null;return false;}
        if(_since==null||now<_since.Value)_since=now;
        return now-_since.Value>=StableMs;
    }
}

internal readonly record struct ArrivalObject(uint Id,bool CorrectKind,bool Targetable,Vector3 Position);
internal static class FantasiaArrivalTarget
{
    // Require one exact, visible object near the expected XYZ and within interaction
    // distance. Identical base IDs on adjacent floors/instances never pick arbitrarily.
    // Use the game's own interact-range check: MTR normal arrival is not defined by a
    // fixed distance to the object center. Keep a separate conservative floor guard.
    public static int Pick(uint id,Vector3 target,Vector3 player,IReadOnlyList<ArrivalObject> objects,Func<int,bool> inGameRange)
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
        return MathF.Abs(position.Y-player.Y)<=2.5f&&inGameRange(match)?match:-3; // selected but outside interaction range
    }
    // A map/quest marker with a verified ID, but unknown elevation can be
    // promoted only by an unambiguous live observation at the selected XZ.
    // The actual arriving target will still pass Pick and the native range check.
    public static bool ConfirmsResolvedPoint(uint id,Vector3 marker,Vector3 resolved,IReadOnlyList<ArrivalObject> objects)
    {
        if(id==0||!Finite(marker)||!Finite(resolved))return false;
        int match=-1;
        for(int i=0;i<objects.Count;i++)
        {
            var obj=objects[i];
            if(obj.Id!=id||!obj.CorrectKind||!Finite(obj.Position))continue;
            float x=obj.Position.X-marker.X,z=obj.Position.Z-marker.Z;
            if(x*x+z*z>8f*8f)continue;
            if(match>=0)return false; // including untargetable duplicates on another floor
            match=i;
        }
        return match>=0&&objects[match].Targetable&&Vector3.DistanceSquared(objects[match].Position,resolved)<=.01f;
    }
    private static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
}
