using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace Fantasia;

// IPC contract (property names and types) documented by MappingTheRealm 2.0.
// Separate DTO; Dalamud marshals cross-plugin arguments by JSON. No MTR source
// or assembly is linked. Only explicit navigation requests reach this client.
internal sealed class FantasiaRealmMove : IFantasiaRealm
{
    public sealed class RouteOptions
    {
        public bool ReplaceOwnRoute {get;init;}
        public bool QueueIfBusy {get;init;}
        public bool PreferFastest {get;init;}
        public bool PreferCheapest {get;init;}
        public bool UseMount {get;init;}
        public bool UseFlight {get;init;}
        public bool UseSprint {get;init;}
        public uint MinRunDistance {get;init;}
        public bool LandAndDismount {get;init;}
        public bool UseAetherytes {get;init;}
        public bool UseChocoboPorter {get;init;}
        public int MinimumGilReserve {get;init;}
    }
    private readonly ICallGateSubscriber<int> version=Service.PluginInterface.GetIpcSubscriber<int>("MappingTheRealm.ApiVersion");
    private readonly ICallGateSubscriber<bool> busy=Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");
    private readonly ICallGateSubscriber<bool> moving=Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsMoving");
    private readonly ICallGateSubscriber<string> navigationStatus=Service.PluginInterface.GetIpcSubscriber<string>("MappingTheRealm.GetNavigationStatus");
    private readonly ICallGateSubscriber<bool> owned=Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathingForCaller");
    private readonly ICallGateSubscriber<Vector3?> floor=Service.PluginInterface.GetIpcSubscriber<Vector3?>("MappingTheRealm.GetMapFlagPosition");
    private readonly ICallGateSubscriber<uint,Vector3,RouteOptions,Task> pointRoute=Service.PluginInterface.GetIpcSubscriber<uint,Vector3,RouteOptions,Task>("MappingTheRealm.PathTo");
    private readonly ICallGateSubscriber<uint,Vector3,float,bool,RouteOptions,Task> areaRoute=Service.PluginInterface.GetIpcSubscriber<uint,Vector3,float,bool,RouteOptions,Task>("MappingTheRealm.PathToArea");
    private readonly ICallGateSubscriber<uint,Vector3,uint,float,RouteOptions,Task> npcRoute=Service.PluginInterface.GetIpcSubscriber<uint,Vector3,uint,float,RouteOptions,Task>("MappingTheRealm.PathToInteractable");
    private readonly ICallGateSubscriber<object> stop=Service.PluginInterface.GetIpcSubscriber<object>("MappingTheRealm.Stop");

    public bool Available {get{try{return version.HasFunction&&version.InvokeFunc()>=1;}catch{return false;}}}
    public bool Busy=>busy.InvokeFunc();
    public bool Owned=>owned.InvokeFunc();
    public bool Moving=>moving.InvokeFunc();
    public string? NavigationStatus=>navigationStatus.HasFunction?navigationStatus.InvokeFunc():null;
    public Vector3? FlagFloor()=>floor.InvokeFunc();

    // MTR treats reserve as an all-route gil budget, including multiple paid steps.
    // Preserve at least opening money minus our maximum, never loosen the cap.
    public static int Reserve(uint balance,int cap,bool paid)=>
        (int)Math.Min(int.MaxValue,Math.Max(0L,(long)balance-(paid?Math.Max(0,cap):0)));

    public unsafe Task Start(uint territory,Vector3 point,bool precise,uint npc,RealmMovePolicy policy)
    {
        if(!Available)throw new InvalidOperationException("MappingTheRealm 2 is not available");
        var inv=InventoryManager.Instance();
        if(inv==null)throw new InvalidOperationException("Gil balance unavailable");
        var balance=inv->GetGil();
        var options=new RouteOptions{ReplaceOwnRoute=false,QueueIfBusy=false,PreferFastest=true,PreferCheapest=false,
            UseMount=policy.Mount,UseFlight=policy.Mount&&policy.Flight,LandAndDismount=policy.Dismount,
            UseSprint=policy.Sprint,MinRunDistance=0,
            UseAetherytes=policy.Paid&&policy.MaxGil>0,UseChocoboPorter=policy.Paid&&policy.MaxGil>0,
            MinimumGilReserve=Reserve(balance,policy.MaxGil,policy.Paid)};
        if(npc!=0&&precise)return npcRoute.InvokeFunc(territory,point,npc,policy.InteractionRange,options);
        if(precise)return pointRoute.InvokeFunc(territory,point,options);
        return areaRoute.InvokeFunc(territory,point,policy.AreaRadius,false,options);
    }
    public void Stop()=>stop.InvokeAction();
}
