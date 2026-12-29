using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Ipc;

namespace Fantasia;

internal sealed class PartyFollowEngine:IPartyFollowEngine
{
    private readonly ICallGateSubscriber<bool> _ready=Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<bool> _running=Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<bool> _pending=Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
    private readonly ICallGateSubscriber<bool> _realmBusy=Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");
    private readonly ICallGateSubscriber<Vector3,Vector3,bool,CancellationToken,Task<List<Vector3>>> _find=Service.PluginInterface.GetIpcSubscriber<Vector3,Vector3,bool,CancellationToken,Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");
    private readonly ICallGateSubscriber<List<Vector3>,bool,object> _move=Service.PluginInterface.GetIpcSubscriber<List<Vector3>,bool,object>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<object> _stop=Service.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
    public bool Ready=>_ready.HasFunction&&_find.HasFunction&&_ready.InvokeFunc();
    public bool ExternalBusy=>_pending.InvokeFunc()||(_realmBusy.HasFunction&&_realmBusy.InvokeFunc());
    public bool Moving=>_running.InvokeFunc();
    public Task<List<Vector3>> Find(Vector3 start,Vector3 target,CancellationToken cancel)=>_find.InvokeFunc(start,target,false,cancel);
    public void Move(List<Vector3> path)=>_move.InvokeAction(path,false);
    public void Stop()=>_stop.InvokeAction();
}

internal sealed class FantasiaPartyFollow(Func<bool> conflict,Func<bool> manual):IDisposable
{
    private readonly PartyFollowSession _session=new(new PartyFollowEngine());
    public bool Active=>_session.Active;
    public string Status=>_session.Status;
    private static bool Allowed=>Service.PlayerState.IsLoaded&&!Service.ClientState.IsPvP&&
        !Service.Condition[ConditionFlag.InCombat]&&!Service.Condition[ConditionFlag.Unconscious]&&
        !Service.Condition[ConditionFlag.BetweenAreas]&&!Service.Condition[ConditionFlag.BetweenAreas51]&&
        !Service.Condition[ConditionFlag.WatchingCutscene]&&!Service.Condition[ConditionFlag.WatchingCutscene78]&&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]&&!Service.Condition[ConditionFlag.OccupiedInQuestEvent]&&!Service.Condition[ConditionFlag.OccupiedInEvent]&&
        !Service.Condition[ConditionFlag.InFlight]&&!Service.Condition[ConditionFlag.Diving];
    private FollowFrame Sample(ulong memberId,IGameObject? selected=null)
    {
        var local=Service.ObjectTable.LocalPlayer;
        if(local==null||!Allowed)return default;
        foreach(var member in Service.PartyList)
        {
            if(member==null||member.ContentId==0||member.ContentId==Service.PlayerState.ContentId||member.CurrentHP==0)continue;
            if(memberId!=0&&member.ContentId!=memberId)continue;
            if(member.GameObject is not IPlayerCharacter actor)continue;
            if(selected!=null&&actor.GameObjectId!=selected.GameObjectId)continue;
            return new(Service.PlayerState.ContentId,Service.ClientState.TerritoryType,member.ContentId,local.Position,actor.Position,true,manual(),conflict());
        }
        return default;
    }
    public void Toggle()
    {
        if(Active){Stop("追従を解除しました。");return;}
        var target=Service.TargetManager.SoftTarget??Service.TargetManager.Target;
        var sample=target==null?default:Sample(0,target);
        _session.Start(sample,Environment.TickCount64);
        Notify();
    }
    public void Update()
    {
        if(!Active)return;
        _session.Update(Sample(_session.Member),Environment.TickCount64);
        if(!Active)Notify();
    }
    public void Stop(string reason)
    {
        if(!Active)return;
        _session.Stop(reason);Notify();
    }
    private void Notify(){try{Service.ChatGui.Print("[Fantasia] "+Status);}catch(Exception e){Service.Logger.Debug(e,"Fantasia party follow message");}}
    public void Dispose()=>_session.Dispose();
}
