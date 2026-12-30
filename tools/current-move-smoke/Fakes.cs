using System.Numerics;
namespace Dalamud.Game.ClientState.Conditions
{
    public enum ConditionFlag { InCombat, BoundByDuty, BetweenAreas, BetweenAreas51, UsingChocoboTaxi, WatchingCutscene, WatchingCutscene78, OccupiedInCutSceneEvent, OccupiedInQuestEvent, Jumping, Jumping61, MountOrOrnamentTransition, Casting, Casting87, Mounted, InFlight, Diving, Unconscious }
}
namespace Dalamud.Plugin.Ipc
{
    public interface ICallGateSubscriber<R>{ R InvokeFunc(); void InvokeAction(); }
    public interface ICallGateSubscriber<A,B,R>{ void InvokeAction(A a,B b); }
    public interface ICallGateSubscriber<A,B,C,D,R>{ R InvokeFunc(A a,B b,C c,D d); }
}
namespace Fantasia
{
    using Dalamud.Game.ClientState.Conditions;
    using Dalamud.Plugin.Ipc;
    internal static class Service
    {
        public static FakePI PluginInterface = new();
        public static FakePlayerState PlayerState = new();
        public static FakeObjectTable ObjectTable = new();
        public static FakeClientState ClientState = new();
        public static Dictionary<ConditionFlag,bool> Condition = Enum.GetValues<ConditionFlag>().ToDictionary(c=>c,c=>false);
        public static FakeLogger Logger = new();
    }
    internal class FakePlayerState { public bool IsLoaded=true; public ulong ContentId=123; }
    internal class FakeObjectTable {public FakePlayer? LocalPlayer = new();}
    internal class FakePlayer {public Vector3 Position;}
    internal class FakeClientState {public bool IsPvP;public uint TerritoryType=10,MapId=50;}
    internal class FakeLogger { public void Debug(Exception _,string __){} }
    internal class FakePI
    {
        public bool Ready=true, Running, OtherPending, LastFindFly, LastMoveFly;
        public Vector3? Flag;
        public Vector3 LastFindTarget;
        public CancellationToken LastPlanToken;
        public int Moves, Stops, Requests;
        public TaskCompletionSource<List<Vector3>> Next=new();
        private sealed class Gate<R>(Func<R> f,Action? action=null) : ICallGateSubscriber<R>
        { public R InvokeFunc()=>f(); public void InvokeAction()=>action!(); }
        private sealed class Move<A,B,R>(Action<A,B> a):ICallGateSubscriber<A,B,R>{public void InvokeAction(A x,B y)=>a(x,y);}
        private sealed class Find<A,B,C,D,R>(Func<A,B,C,D,R> f):ICallGateSubscriber<A,B,C,D,R>{public R InvokeFunc(A a,B b,C c,D d)=>f(a,b,c,d);}
        public ICallGateSubscriber<R> GetIpcSubscriber<R>(string n)=>new Gate<R>(
            ()=> n.Contains("FlagToPoint") ? (R)(object?)Flag! : (R)(object)(n.Contains("IsReady") ? Ready : n.Contains("IsRunning") ? Running : OtherPending),
            ()=>{Stops++;Running=false;});
        public ICallGateSubscriber<A,B,R> GetIpcSubscriber<A,B,R>(string n)=>new Move<A,B,R>((a,b)=>{Moves++;LastMoveFly=(bool)(object)b!;Running=true;});
        public ICallGateSubscriber<A,B,C,D,R> GetIpcSubscriber<A,B,C,D,R>(string n)=>new Find<A,B,C,D,R>((a,b,c,d)=>{Requests++;LastFindTarget=(Vector3)(object)b!;LastFindFly=(bool)(object)c!;if(d is CancellationToken token)LastPlanToken=token;Next=new();return (R)(object)Next.Task;});
    }
}

namespace FFXIVClientStructs.FFXIV.Client.Game.UI
{
    public unsafe struct PlayerState
    {
        public bool CanFly;
        public ushort NumOwnedMounts;
        private static PlayerState* _instance=(PlayerState*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(PlayerState));
        public static PlayerState* Instance()=>_instance;
    }
}
namespace FFXIVClientStructs.FFXIV.Client.Game
{
    public enum ActionType { GeneralAction }
    public unsafe struct ActionManager
    {
        private static ActionManager* _instance=(ActionManager*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(ActionManager));
        public static ActionManager* Instance()=>_instance;
        public static int MountRequests,DismountRequests,SprintRequests;
        public static bool SprintAvailable=true;
        public static bool MountAvailable=true;
        public uint GetActionStatus(ActionType t,uint id)=>id==4?(SprintAvailable?0u:1u):(MountAvailable?0u:1u);
        public bool UseAction(ActionType t,uint id){if(id==4){if(!SprintAvailable)return false;SprintRequests++;SprintAvailable=false;return true;}if(id==23){DismountRequests++;return MountAvailable;}MountRequests++;return MountAvailable&&id==9;}
    }
}
namespace FFXIVClientStructs.FFXIV.Client.UI.Agent
{
    public struct FlagMarker {public uint TerritoryId,MapId; public float XFloat,YFloat;}
    public unsafe struct AgentMap
    {
        public uint FlagMarkerCount,CurrentMapId;
        public static FlagMarker[] Markers=new FlagMarker[1];
        public FlagMarker[] FlagMapMarkers=>Markers;
        private static AgentMap* _instance=(AgentMap*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(AgentMap));
        public static AgentMap* Instance()=>_instance;
        public void OpenMap(uint map,uint territory){}
    }
}

