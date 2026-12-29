using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Network;
using System.Collections.Concurrent;
using System.Threading;

namespace Fantasia;

internal readonly record struct ObservedMarker(uint Id,uint Target,long Time);

// Exact raw target-icon IDs only. Dynamic offset-normalized trigger files are
// rejected by the importer. Original packet handling is forwarded unchanged.
internal sealed unsafe class CactbotMarkerObserver:IDisposable
{
    private delegate void ActorControl(uint actorID,uint category,uint p1,uint p2,uint p3,uint p4,uint p5,uint p6,uint p7,uint p8,ulong targetID,byte replaying);
    private Hook<ActorControl>? _hook;
    private readonly ConcurrentQueue<ObservedMarker> _markers=new();
    private int _enabled;
    private bool _failed;
    public void Observe(bool enabled)
    {
        if(!enabled||_failed){Volatile.Write(ref _enabled,0);_markers.Clear();return;}
        try
        {
            if(_hook==null)
            {
                var address=PacketDispatcher.Addresses.HandleActorControlPacket.Value;
                if(address==0)throw new InvalidOperationException("ActorControl unavailable");
                _hook=Service.Interop.HookFromAddress<ActorControl>(address,Receive);_hook.Enable();
            }
            Volatile.Write(ref _enabled,1);
        }
        catch(Exception e){_failed=true;Volatile.Write(ref _enabled,0);Service.Logger.Debug(e,"Fantasia target marker observation unavailable");}
    }
    private void Receive(uint actorID,uint category,uint p1,uint p2,uint p3,uint p4,uint p5,uint p6,uint p7,uint p8,ulong targetID,byte replaying)
    {
        try
        {
            if(Volatile.Read(ref _enabled)!=0&&category==34&&p1!=0&&actorID!=0&&_markers.Count<256)
                _markers.Enqueue(new(p1,actorID,Environment.TickCount64));
        }
        catch(Exception){Volatile.Write(ref _enabled,0);}
        finally{_hook!.Original(actorID,category,p1,p2,p3,p4,p5,p6,p7,p8,targetID,replaying);}
    }
    public IReadOnlyList<ObservedMarker> Take()
    {
        List<ObservedMarker> result=[];
        while(result.Count<256&&_markers.TryDequeue(out var marker))result.Add(marker);
        return result;
    }
    public void Dispose(){Observe(false);_hook?.Dispose();_hook=null;}
}
