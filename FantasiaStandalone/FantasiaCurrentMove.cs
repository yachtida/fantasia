using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace Fantasia;

// Independently defined IPC request data; no engine binaries or external quest data are bundled.
internal sealed record RealmMovePolicy(bool Mount,bool Flight,bool Dismount,bool Paid,int MaxGil,bool Sprint,float AreaRadius=3f,float InteractionRange=0f);
internal interface IFantasiaRealm
{
    bool Available { get; }
    bool Busy { get; }
    bool Owned { get; }
    bool Moving { get; }
    string? NavigationStatus { get; }
    Vector3? FlagFloor();
    Task Start(uint territory,Vector3 point,bool precise,uint npc,RealmMovePolicy policy);
    void Stop();
}

// Optional vnavmesh integration. Only a user click can start a request;
// path computation is separate from starting movement, so stale results cannot move the player.
internal sealed class FantasiaCurrentMove : IDisposable
{
    private readonly ICallGateSubscriber<bool> _ready = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, float, Task<List<Vector3>>> _find =
        Service.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, float, Task<List<Vector3>>>("vnavmesh.Nav.PathfindWithTolerance");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> _planFind =
        Service.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");
    private readonly ICallGateSubscriber<List<Vector3>, bool, object> _move =
        Service.PluginInterface.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<object> _stop = Service.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
    private readonly ICallGateSubscriber<bool> _running = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<bool> _otherPending = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");

    private readonly ICallGateSubscriber<Vector3?> _flagPoint = Service.PluginInterface.GetIpcSubscriber<Vector3?>("vnavmesh.Query.Mesh.FlagToPoint");
    private readonly IFantasiaTeleportService? _teleportService;
    private readonly IFantasiaRealm? _realm;
    private Task? _realmTask;
    // Cancellation fences outlive the movie: discard completed/cancelled route
    // continuations and keep stopping only our caller's delayed MTR requests.
    private Task? _storyCancelledRoute;
    private bool _storyRealmStop,_storyPathStop,_realmStarting,_storySeen;
    private uint _storyGeneration;
    private uint _realmTerritory;
    private (uint Map,Vector3 Center,float Radius)? _realmAreaArrival;
    private (uint Map,Vector3 Point,bool Positional)? _realmExactGoal;
    private FantasiaFlag? _realmFailureFlag,_realmInitialFlag;
    internal Func<FantasiaFlag,string?>? RealmFailureFallback;
    internal Action? StopOtherMovement;
    private ulong _realmPlayer;
    public bool PreferRealm {get;set;}=true;
    public bool UsingRealm => PreferRealm && _realm?.Available==true;
    public bool RealmActive => _realmTask!=null;
    public string EngineLabel => UsingRealm?"MappingTheRealm 2.0":PreferRealm?"vnavmesh（MTR未導入・代替）":"vnavmesh";
    private Func<FantasiaFlag,Vector3?>? _questTarget;
    private FantasiaCrystal? _teleport;
    private FantasiaFlag _teleportFlag;
    private Vector3 _teleportLast;
    private uint _originTerritory;
    private ulong _teleportPlayer;
    private long _teleportStarted, _arrivalObserved;
    private bool _sawTransition;
    public bool AutoTeleport {get;set;}
    public int TeleportMaxGil {get;set;}=2000;
    public bool WaitingTeleport => _teleport.HasValue;
    private Task<List<Vector3>>? _planTask;
    private CancellationTokenSource? _planCancellation;
    internal const int ComparisonBudgetMs=5000;
    private readonly Func<long> _planClock;
    private readonly Func<StoryEventEvidence>? _readStoryEvent;
    private StoryEventKind _confirmedTransport;
    private FantasiaFlag _planFlag;
    private Vector3 _planOrigin,_planTarget;
    private bool _planFly,_planExplicit;
    private long _planStarted;
    private ulong _planPlayer;
    private int _planIndex;
    private float? _planDirect;
    private List<Vector3>? _planDirectPath;
    private readonly List<FantasiaCrystal> _planCandidates=[];
    private readonly List<(FantasiaCrystal Crystal,float Distance)> _planMeasured=[];
    public string TeleportDecision {get;private set;}="";
    public bool PlanningTeleport=>_planTask!=null;
    public FantasiaCurrentMove(IFantasiaTeleportService? teleportService=null,Func<long>? planClock=null,IFantasiaRealm? realm=null,Func<StoryEventEvidence>? readStoryEvent=null)
    {_teleportService=teleportService;_planClock=planClock??(()=>Environment.TickCount64);_realm=realm;_readStoryEvent=readStoryEvent;}
    private Task<List<Vector3>>? _pending;
    private bool _waitingMount, _mountAttempted, _fly;
    private const uint MountRoulette = 9, DismountAction = 23;
    private long _dismountUntil,_dismountGraceUntil;
    private bool _realmDismount;
    public bool AutoDismount {get;set;}
    public bool AutoInteract {get;set;}=true;
    private readonly FantasiaArrivalInteraction _interaction=new();
    private bool _questMoveEntry;
    private bool WantsDismount=>AutoDismount||AutoInteract&&_interaction.Armed;
    // MTR range=0 is its normal interaction range, which can place an NPC
    // more than 5y away. A verified auto-interaction request asks it to move
    // closer. Positive range is MTR's explicit nonnegative XYZ distance;
    // the subsequent native range and line-of-sight checks remain mandatory.
    internal const float AutoInteractionApproachRange=3.0f;
    // Scope the arrival action to this particular explicit navigation request.
    public void QuestMove(Func<ArrivalInteractionResult>? interact,Action start)
    {
        if(RefuseStoryStart())return;
        _interaction.Cancel();
        if(Busy)return;
        _interaction.Arm(AutoInteract&&interact!=null?()=>
        {
            bool external=false;
            if(_realm?.Available==true)external=_realm.Busy||_realm.Moving;
            try{external|=_running.InvokeFunc()||_otherPending.InvokeFunc();}catch { } // optional backend
            return external?new(ArrivalInteractionOutcome.Stop,"別の移動中のため自動インタラクトを中止しました。"):interact();
        }:null);
        _questMoveEntry=true;
        try {start();}
        catch { _interaction.Cancel();throw; }
        finally {_questMoveEntry=false;if(!MovementBusy&&!_interaction.Pending)_interaction.Cancel();}
    }
    private void NewMove(){if(!_questMoveEntry)_interaction.Cancel();}
    private void ReportArrival(){_interaction.Arrived(Environment.TickCount64);Arrived?.Invoke();}
    public bool PreferFlight {get;set;}=true;
    public bool AutoMount {get;set;}=true;
    public bool AutoSprint {get;set;}=true;
    private const uint SprintAction=4;
    private long _nextSprintSample;
    private Vector3? _sprintLast;
    private uint _sprintTerritory;
    public bool ContinueInCombat {get;set;}=true;
    public event Action? Arrived;
    private bool _ownsPath;
    private long _started;
    private uint _territory;
    private ulong _player;
    private Vector3 _start, _destination;
    public string Status { get; private set; } = "風脈・クエストを選んで探索エンジンで移動します。";
    private bool MovementBusy => RealmActive || _dismountUntil!=0 || PlanningTeleport || WaitingTeleport || _waitingMount || _pending != null || _ownsPath;
    public bool Busy => MovementBusy||_interaction.Pending||_storyRealmStop||_storyPathStop;

    // BetweenAreas alone is normal for both backends. Only an ambiguous
    // OccupiedInQuestEvent with independently verified MTR transport evidence
    // may be exempted. A true movie/cutscene always wins.
    internal static bool StoryCondition(ConditionFlag flag)=>flag is
        ConditionFlag.WatchingCutscene or ConditionFlag.WatchingCutscene78 or
        ConditionFlag.OccupiedInCutSceneEvent or ConditionFlag.OccupiedInQuestEvent;
    private static bool RawStoryBlocked()=>Service.Condition[ConditionFlag.WatchingCutscene]||
        Service.Condition[ConditionFlag.WatchingCutscene78]||
        Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||
        Service.Condition[ConditionFlag.OccupiedInQuestEvent];

    private bool StoryBlocked()=>StoryDecision(null,out _);

    private bool StoryDecision(ConditionFlag? rising,out string reason)
    {
        bool Set(ConditionFlag flag)=>rising==flag||Service.Condition[flag];
        ConditionFlag? hard=Set(ConditionFlag.WatchingCutscene)?ConditionFlag.WatchingCutscene:
            Set(ConditionFlag.WatchingCutscene78)?ConditionFlag.WatchingCutscene78:
            Set(ConditionFlag.OccupiedInCutSceneEvent)?ConditionFlag.OccupiedInCutSceneEvent:null;
        if(hard.HasValue){_confirmedTransport=StoryEventKind.Unknown;reason=hard.Value.ToString();return true;}
        if(!Set(ConditionFlag.OccupiedInQuestEvent))
        {_confirmedTransport=StoryEventKind.Unknown;reason="";return false;}
        string? phase=null;StoryEventEvidence evidence=default;
        try
        {
            bool owns=(_realmTask!=null||_realmStarting)&&_realm?.Available==true&&_realm.Owned;
            if(owns)
            {
                phase=_realm!.NavigationStatus;
                evidence=_readStoryEvent?.Invoke()??default;
                if(FantasiaTravelStoryPolicy.TryTransport(true,phase,evidence,
                    Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.BetweenAreas51],
                    Service.Condition[ConditionFlag.UsingChocoboTaxi],_confirmedTransport,out var transport))
                {_confirmedTransport=transport;reason=phase??"";return false;}
            }
        }
        catch(Exception e){Service.Logger.Debug(e,"Fantasia transport event evidence unavailable");}
        _confirmedTransport=StoryEventKind.Unknown;
        reason=$"OccupiedInQuestEvent / MTR:{phase??"未確認"} / {evidence.Describe}";
        return true;
    }

    // Called at the actual condition edge (including a transient that may
    // disappear before the next frame). Do not force-stop a verified menu.
    internal void OnStoryConditionChanged(ConditionFlag flag,bool value)
    {
        if(!value)
        {if(flag==ConditionFlag.OccupiedInQuestEvent)_confirmedTransport=StoryEventKind.Unknown;return;}
        if(!StoryCondition(flag))return;
        if(StoryDecision(flag,out var reason))ProtectStory(true,reason);
        else if(flag==ConditionFlag.OccupiedInQuestEvent)
            Status=$"MTRの通常交通イベントを確認。移動を継続しています（{reason}）。";
    }

    internal bool StoryProtected=>_storySeen||_storyRealmStop||_storyPathStop||StoryBlocked();

    private bool RefuseStoryStart()
    {
        if(!ProtectStory())return false;
        Status="ムービー・クエストイベント中、または停止確認中です。終了後にもう一度移動を指定してください。";
        return true;
    }

    // Called from ConditionChange at the rising edge AND before every navigation
    // update. All local continuations are invalidated before asking any backend
    // to stop, so a stop failure or late successful task cannot resume a route.
    internal bool ProtectStory(bool immediate=false,string? immediateReason=null)
    {
        bool blocking=StoryDecision(null,out var reason)||immediate;
        if(immediateReason!=null)reason=immediateReason;
        bool wasPending=_storyRealmStop||_storyPathStop;
        if(blocking)
        {
            _confirmedTransport=StoryEventKind.Unknown;
            if(!_storySeen){_storySeen=true;_storyGeneration++;}
            bool affected=MovementBusy||_interaction.Armed||_realmStarting||wasPending;
            if(_realmTask is {} route)
            {
                _storyCancelledRoute=route;_storyRealmStop=true;_realmTask=null;
                _=route.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                affected=true;
            }
            if(_realmStarting)_storyRealmStop=true;
            // A caller-owned route can briefly outlive a local task. Never
            // decide ownership based on IsPathing/IsMoving (global to MTR).
            try{if(_realm?.Available==true&&_realm.Owned){_storyRealmStop=true;affected=true;}}
            catch(Exception e){Service.Logger.Debug(e,"Fantasia story route ownership");}
            if(_ownsPath){_storyPathStop=true;_ownsPath=false;}
            _interaction.Cancel();ClearSprint();
            _realmFailureFlag=null;_realmInitialFlag=null;_realmAreaArrival=null;_realmExactGoal=null;_questTarget=null;
            _dismountUntil=0;_dismountGraceUntil=0;_realmDismount=false;_teleport=null;
            ForgetPlan();ForgetPending();_waitingMount=false;
            try{StopOtherMovement?.Invoke();}catch(Exception e){Service.Logger.Debug(e,"Fantasia story follow stop");}
            if(affected)Status="ムービー・クエストイベントを検出したため、移動と自動インタラクトを中止しました。"+(reason.Length>0?$"（{reason}）":"");
        }
        else _storySeen=false;

        if(_storyRealmStop)
        {
            // MappingTheRealm.Stop is caller-scoped, including queued requests.
            // A delayed enqueue or cancellation failure keeps the fence armed.
            // No direct global stop is used for routes owned by other callers.
            try
            {
                if(_realm?.Available!=true)throw new InvalidOperationException("MTR stop unavailable");
                bool owned=_realm.Owned;
                bool unfinished=_realmStarting||_storyCancelledRoute is {IsCompleted:false};
                if(blocking||owned||unfinished)_realm.Stop();
                if(!unfinished&&!_realm.Owned){_storyRealmStop=false;_storyCancelledRoute=null;}
            }
            catch(Exception e){Status="ムービー保護：MTRの停止を確認できていません。MTR側でも停止してください。";Service.Logger.Debug(e,"Fantasia story MTR stop");}
        }
        if(_storyPathStop)
        {
            try{_stop.InvokeAction();_storyPathStop=false;}
            catch(Exception e){Status="ムービー保護：vnavmeshの停止を確認できていません。vnavmesh側でも停止してください。";Service.Logger.Debug(e,"Fantasia story vnavmesh stop");}
        }
        return blocking||wasPending||_storyRealmStop||_storyPathStop;
    }

    private static bool CanMove(bool continueCombat=false) => Service.PlayerState.IsLoaded && Service.ObjectTable.LocalPlayer != null &&
        !Service.ClientState.IsPvP && !Service.Condition[ConditionFlag.Unconscious] && (continueCombat || !Service.Condition[ConditionFlag.InCombat]) &&
        !Service.Condition[ConditionFlag.BoundByDuty] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !RawStoryBlocked() && !Service.Condition[ConditionFlag.Diving];
    private bool SameContext() => CanMove(ContinueInCombat) && _territory == Service.ClientState.TerritoryType &&
        _player == Service.PlayerState.ContentId;
    private static bool Finite(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    private static bool Mounted => Service.Condition[ConditionFlag.Mounted];
    private static bool InFlight => Service.Condition[ConditionFlag.InFlight];
    private static unsafe bool CanFlyHere()
    {
        var player=PlayerState.Instance();
        return player!=null&&player->CanFly;
    }
    private static unsafe bool TryMountOnce()
    {
        var state=PlayerState.Instance();
        var manager=ActionManager.Instance();
        return state!=null&&state->NumOwnedMounts>0&&manager!=null&&
            manager->GetActionStatus(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction,MountRoulette)==0&&
            manager->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction,MountRoulette);
    }
    private void BeginPath(bool fly)
    {
        _waitingMount=false;_fly=fly;
        _start=Service.ObjectTable.LocalPlayer!.Position;
        _started=Environment.TickCount64;
        uint generation=_storyGeneration;
        _pending=_find.InvokeFunc(_start,_destination,fly,2.5f);
        if(generation!=_storyGeneration||StoryBlocked()){ProtectStory(true);return;}
        Status=fly?"飛行経路を検索中…":"地上経路を検索中…";
    }
    private bool FallbackGround()
    {
        if(!_fly||InFlight)return false;
        BeginPath(false);
        Status="飛行経路が見つからないため、地上経路を検索中…";
        return true;
    }

    private static unsafe FantasiaFlag? GetFlag()
    {
        var map=AgentMap.Instance();
        if(map==null||map->FlagMarkerCount==0)return null;
        var flag=map->FlagMapMarkers[0];
        return new(flag.TerritoryId,flag.MapId,flag.XFloat,flag.YFloat);
    }
    private static unsafe bool IsCurrentMap(FantasiaFlag flag)
    {
        var map=AgentMap.Instance();
        return map!=null&&flag.Territory==Service.ClientState.TerritoryType&&flag.Map==map->CurrentMapId;
    }
    public unsafe void StartFlag(bool forceTeleport=false,Func<FantasiaFlag,Vector3?>? questTarget=null,float areaRadius=0)
    {
        if(RefuseStoryStart())return;
        NewMove();
        StopOtherMovement?.Invoke();
        if(!CanMove()){Status="今の状態では移動できません。";return;}
        if(WaitingTeleport||PlanningTeleport){Status="テレポ・経路の判定中です。連続実行しません。";return;}
        var maybeFlag=GetFlag();
        if(maybeFlag is not {} flag){Status="地図に旗を立ててください。";return;}
        bool same=IsCurrentMap(flag);
        if(UsingRealm){StartRealmFlag(flag,forceTeleport,questTarget,areaRadius:areaRadius);return;}
        _questTarget=questTarget;
        TeleportDecision="";
        try
        {
            if((AutoTeleport||forceTeleport)&&_teleportService!=null&&!InFlight&&!Busy&&!_running.InvokeFunc()&&!_otherPending.InvokeFunc())
            {
                try
                {
                    var here=Service.ObjectTable.LocalPlayer!.Position;
                    bool fly=PreferFlight&&(Mounted||AutoMount)&&(!same||CanFlyHere());
                    uint cap=(uint)Math.Clamp(TeleportMaxGil,0,99999);
                    var candidates=_teleportService.Candidates(flag);
                    if(same)
                    {
                        _planCandidates.Clear();
                        foreach(var c in candidates)if(FantasiaTeleportPlanner.Eligible(flag,c,cap))_planCandidates.Add(c);
                        _planCandidates.Sort((a,b)=>Vector2.DistanceSquared(new(a.Position.X,a.Position.Z),new(flag.X,flag.Z)).CompareTo(Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),new(flag.X,flag.Z))));
                        if(_planCandidates.Count>4)_planCandidates.RemoveRange(4,_planCandidates.Count-4);
                        if(_planCandidates.Count>0&&_ready.InvokeFunc()&&TargetPoint(flag) is {} target&&Finite(target)&&Vector3.Distance(here,target)>3f)
                        {
                            _planFlag=flag;_planOrigin=here;_planTarget=target;_planFly=fly;_planExplicit=forceTeleport;
                            _planPlayer=Service.PlayerState.ContentId;_planStarted=_planClock();_planIndex=-1;
                            _planMeasured.Clear();_planDirect=null;_planDirectPath=null;
                            if(BeginPlanQuery(here))
                            {Status="直接経路を比較中（最大5秒）…";return;}
                            CompletePlan(flag,true);return;
                        }
                        TeleportDecision=_planCandidates.Count==0?"上限内・同一地図の解放済みエーテライト候補なし。直接移動。":"近距離または地形準備未完了。直接移動。";
                    }
                    else
                    {
                        var choice=FantasiaTeleportPlanner.Choose(flag,here,false,fly,cap,candidates);
                        if(choice is {} crystal&&BeginTeleport(flag,crystal,here)){TeleportDecision="別エリアの旗へ移動：テレポートを選択。";return;}
                        TeleportDecision="別エリアへのテレポート候補なし、またはゲーム側が拒否。"+_teleportService.LastFailure;
                    }
                }
                catch(Exception e){Service.Logger.Debug(e,"Fantasia teleport candidate");TeleportDecision="時短経路の判定に失敗。直接移動のみ。";}
            }
            else TeleportDecision="テレポ設定OFF、飛行中、または別の移動中。";
            if(!same){Status="別エリアへテレポできません。目的地の地図を開きました。";OpenFlagMap(flag);return;}
            StartFlagOnCurrentMap(flag);
        }
        catch(Exception e){Status="旗の経路取得に失敗しました。";Service.Logger.Debug(e,"Fantasia smart flag");}
    }
    // Explicit user action: no time-comparison threshold, still respect unlock, map, gil,
    // no combat, no flight, and the game's own availability rules.
    public void StartFlagNearest()
    {
        if(RefuseStoryStart())return;
        NewMove();
        StopOtherMovement?.Invoke();
        if(!CanMove()||Busy||InFlight||_teleportService==null)
        {Status="現在の状態ではテレポートできません。";return;}
        if(GetFlag() is not {} flag){Status="地図に旗を立ててください。";return;}
        _questTarget=null;
        try
        {
            if(UsingRealm?_realm!.Busy:(_running.InvokeFunc()||_otherPending.InvokeFunc())){Status="別の移動中です。先に停止してください。";return;}
            var chosen=FantasiaTeleportPlanner.Choose(flag,Service.ObjectTable.LocalPlayer!.Position,false,false,(uint)Math.Clamp(TeleportMaxGil,0,99999),_teleportService.Candidates(flag));
            if(chosen is {} crystal&&BeginTeleport(flag,crystal,Service.ObjectTable.LocalPlayer!.Position))
            {TeleportDecision=$"手動で最寄りの {crystal.Name} を選択。";return;}
            TeleportDecision=chosen.HasValue?_teleportService.LastFailure:"同一地図・料金上限内の解放済みエーテライトなし。";
            Status="テレポートを開始できません。";if(!IsCurrentMap(flag))OpenFlagMap(flag);
        }
        catch(Exception e){Status="テレポート候補の取得に失敗しました。";Service.Logger.Debug(e,"Fantasia nearest teleport");}
    }
    private bool BeginTeleport(FantasiaFlag flag,FantasiaCrystal crystal,Vector3 here)
    {
        if(RefuseStoryStart()||!CanMove()||_teleportService==null)return false;
        uint generation=_storyGeneration;
        if(!_teleportService.TryTeleport(crystal))return false;
        if(generation!=_storyGeneration||StoryBlocked()){ProtectStory(true);return true;} // teleport accepted, continuation suppressed
        _teleport=crystal;_teleportFlag=flag;_teleportLast=here;
        _originTerritory=Service.ClientState.TerritoryType;
        _teleportPlayer=Service.PlayerState.ContentId;
        _teleportStarted=Environment.TickCount64;_arrivalObserved=0;_sawTransition=false;
        Status=$"{crystal.Name}へテレポート中（表示料金 {crystal.Gil}ギル）。到着後に旗へ移動します。";
        return true;
    }
    private void EndPlanQuery()
    {
        var task=_planTask;_planTask=null;
        var cts=_planCancellation;_planCancellation=null;
        if(cts!=null)
        {
            try{if(task!=null&&!task.IsCompleted)cts.Cancel();}
            catch(Exception e){Service.Logger.Debug(e,"Fantasia comparison cancellation");}
        }
        if(task!=null)
            _=task.ContinueWith(t=>{_=t.Exception;cts?.Dispose();},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        else cts?.Dispose();
    }
    private bool BeginPlanQuery(Vector3 origin)
    {
        EndPlanQuery();
        _planCancellation=new();
        uint generation=_storyGeneration;
        try
        {
            _planTask=_planFind.InvokeFunc(origin,_planTarget,_planFly,_planCancellation.Token);
            if(generation!=_storyGeneration||StoryBlocked())ProtectStory(true);
            return true; // never start fallback after a story cancellation
        }
        catch(Exception e){Service.Logger.Debug(e,"Fantasia cancellable path query");EndPlanQuery();return false;}
    }
    private void ForgetPlan()
    {
        EndPlanQuery();
        _planCandidates.Clear();_planMeasured.Clear();_planDirectPath=null;
    }
    private void UpdatePlan()
    {
        if(_planTask is not {} task)return;
        // Context changes are real cancellation conditions, unlike a slow comparison.
        if(!AutoTeleport&&!_planExplicit){Cancel("時短テレポ設定がOFFになりました。");return;}
        if(!CanMove()){Cancel("戦闘・ロードなどで移動できない状態になりました。");return;}
        if(!IsCurrentMap(_planFlag)||GetFlag() is not {} flag||!FantasiaTeleportPlanner.Matches(flag,_planFlag))
        {Cancel("旗またはエリアが変更されました。");return;}
        if(Service.PlayerState.ContentId!=_planPlayer||Vector3.Distance(Service.ObjectTable.LocalPlayer!.Position,_planOrigin)>5f)
        {Cancel("比較中にキャラクターが移動しました。");return;}
        if(_running.InvokeFunc()||_otherPending.InvokeFunc())
        {Cancel("別の移動が開始されました。");return;}
        long elapsed=_planClock()-_planStarted;
        if(!task.IsCompleted)
        {
            if(elapsed>=ComparisonBudgetMs){CompletePlan(flag,true);return;}
            var stage=_planIndex<0?"直接経路":_planCandidates[_planIndex].Name;
            Status=$"時短比較：{stage}（{elapsed/1000f:0.0}/5秒）";
            return;
        }
        if(_planIndex==-1)
        {
            if(task.IsCompletedSuccessfully)
            {
                var len=FantasiaTeleportPlanner.RouteLength(_planOrigin,_planTarget,task.Result);
                _planDirect=len??float.PositiveInfinity;
                if(len.HasValue)_planDirectPath=task.Result;
            }
            else if(task.IsFaulted)_=task.Exception;
        }
        else if(task.IsCompletedSuccessfully && FantasiaTeleportPlanner.RouteLength(_planCandidates[_planIndex].Position,_planTarget,task.Result) is {} length)
            _planMeasured.Add((_planCandidates[_planIndex],length));
        else if(task.IsFaulted)_=task.Exception;
        ++_planIndex;
        if(_planIndex<_planCandidates.Count)
        {
            if(elapsed>=ComparisonBudgetMs||!BeginPlanQuery(_planCandidates[_planIndex].Position))
            {CompletePlan(flag,true);return;}
            Status=$"時短比較：{_planCandidates[_planIndex].Name}（{elapsed/1000f:0.0}/5秒）";
            return;
        }
        CompletePlan(flag,_planDirect==null);
    }
    private void CompletePlan(FantasiaFlag flag,bool budgetFallback)
    {
        List<FantasiaCrystal> remaining=[];
        if(budgetFallback)
            for(int i=Math.Max(0,_planIndex);i<_planCandidates.Count;i++)remaining.Add(_planCandidates[i]);
        var choice=budgetFallback?
            FantasiaTeleportPlanner.ChooseBudgetFallback(flag,_planOrigin,_planDirect,_planFly,_planMeasured,remaining):
            FantasiaTeleportPlanner.ChooseMeasured(_planDirect??float.PositiveInfinity,_planFly,_planMeasured);
        string direct=_planDirect is {} measuredDirect?float.IsFinite(measuredDirect)?$"{measuredDirect:0}y":"到達不可":"未計測";
        float? crystalDistance=null;
        if(choice.HasValue)foreach(var row in _planMeasured)if(row.Crystal==choice.Value){crystalDistance=row.Distance;break;}
        int measured=_planMeasured.Count;
        var directPath=_planDirectPath;var target=_planTarget;bool directFly=_planFly;
        string prefix=budgetFallback?"比較上限5秒・推定併用。":"";
        ForgetPlan();
        if(choice is {} crystal&&FantasiaTeleportPlanner.Eligible(flag,crystal,(uint)Math.Clamp(TeleportMaxGil,0,99999))&&BeginTeleport(flag,crystal,Service.ObjectTable.LocalPlayer!.Position))
        {TeleportDecision=prefix+$"直接 {direct} / {crystal.Name}から {(crystalDistance.HasValue?$"{crystalDistance:0}y":"推定経路")}＋テレポ時間。テレポート選択。";return;}
        TeleportDecision=prefix+(choice.HasValue?$"候補 {choice.Value.Name} を使用できません。{_teleportService?.LastFailure} 直接移動。":
            $"直接 {direct} / 計測済みテレポ候補 {measured}件。時短条件に合わず直接移動。");
        // Reuse a verified direct route if mounting state and movement mode already match.
        // Otherwise fall back to the normal mounting and tolerance-aware path calculation.
        if(directPath!=null&& (Mounted||!AutoMount)&&directFly==(Mounted&&PreferFlight&&CanFlyHere())&&
            !_running.InvokeFunc()&&!_otherPending.InvokeFunc())
        {
            var here=Service.ObjectTable.LocalPlayer!.Position;
            _start=here;_destination=target;_territory=Service.ClientState.TerritoryType;_player=Service.PlayerState.ContentId;
            _fly=directFly;_move.InvokeAction(directPath,directFly);_ownsPath=true;_started=Environment.TickCount64;
            Status=directFly?"目的地へ飛行中…":Mounted?"目的地へ騎乗移動中…":"目的地へ徒歩移動中…";
            return;
        }
        StartFlagOnCurrentMap(flag);
    }
    private static unsafe void OpenFlagMap(FantasiaFlag flag)
    {
        var map=AgentMap.Instance();
        if(map!=null&&flag.Map!=0&&flag.Territory!=0)map->OpenMap(flag.Map,flag.Territory);
    }
    private Vector3? TargetPoint(FantasiaFlag flag)
    {
        if(_questTarget!=null)
        {
            try
            {
                if(_questTarget(flag) is {} p&&Finite(p)&&
                    Vector2.DistanceSquared(new(p.X,p.Z),new(flag.X,flag.Z))<=32f*32f)
                    return p;
            }
            catch(Exception e){Service.Logger.Debug(e,"Fantasia quest precise point");}
        }
        return _flagPoint.InvokeFunc();
    }
    private void StartFlagOnCurrentMap(FantasiaFlag flag)
    {
        if(!IsCurrentMap(flag)){Status="旗のエリアと地図が一致しません。";return;}
        if(!_ready.InvokeFunc()){Status="vnavmeshの地形データ準備中です。";return;}
        var point=TargetPoint(flag);
        if(point==null||!Finite(point.Value)){Status="旗の地面座標を取得できません。";return;}
        StartCore(flag.Territory,point.Value);
    }
    private void UpdateTeleport()
    {
        if(_teleport is not {} crystal)return;
        var now=Environment.TickCount64;
        if(now-_teleportStarted>90000||(!_sawTransition&&now-_teleportStarted>30000)){Cancel("テレポ・地形準備の待機時間を超えました。再試行は手動で行ってください。");return;}
        if(Service.Condition[ConditionFlag.BetweenAreas]||!Service.PlayerState.IsLoaded||Service.ObjectTable.LocalPlayer==null)
        {_sawTransition=true;return;}
        if(Service.PlayerState.ContentId!=_teleportPlayer||Service.ClientState.IsPvP||Service.Condition[ConditionFlag.InCombat]||
            Service.Condition[ConditionFlag.BoundByDuty])
        {Cancel("テレポ待機を中止しました。");return;}
        var here=Service.ObjectTable.LocalPlayer.Position;
        if(Vector3.Distance(here,_teleportLast)>60f)_sawTransition=true;
        _teleportLast=here;
        var territory=Service.ClientState.TerritoryType;
        if(territory!=_originTerritory&&territory!=crystal.Territory){Cancel("予定外のエリアへの移動を検知しました。");return;}
        if(!IsCurrentMap(_teleportFlag)||!CanMove())return;
        // Same-area teleports must show a loading transition or discontinuous position change;
        // do not misinterpret the player walking near the crystal as a completed teleport.
        if(!_sawTransition||FantasiaTeleportPlanner.Distance(new(here.X,here.Z),new(crystal.Position.X,crystal.Position.Z))>65f)return;
        if(_arrivalObserved==0){_arrivalObserved=now;return;}
        if(now-_arrivalObserved<500)return;
        var current=GetFlag();
        if(current is not {} original||!FantasiaTeleportPlanner.Matches(original,_teleportFlag))
        {Cancel("テレポ後に旗が変更・消去されたため中止しました。");return;}
        if(!UsingRealm&&!_ready.InvokeFunc()){Status="テレポート完了。地形データの準備を待っています…";return;}
        var flag=_teleportFlag;
        _teleport=null;
        if(UsingRealm)StartRealmFlag(flag,false,null,false); else StartFlagOnCurrentMap(flag); // exactly one teleport per request
    }

    public void Start(uint territory, Vector3 target)
    {
        if(RefuseStoryStart())return;
        NewMove();StartCore(territory,target);
    }
    private void StartCore(uint territory,Vector3 target)
    {
        if(RefuseStoryStart())return;
        StopOtherMovement?.Invoke();
        if(UsingRealm){StartRealm(territory,target,true,0,false);return;}
        if(WaitingTeleport||PlanningTeleport){Status="テレポート・経路判定待機中です。";return;}
        if (!CanMove() || territory != Service.ClientState.TerritoryType || !Finite(target))
        { Status = "今の場所・状態では移動できません。"; return; }
        if (Busy) Cancel("移動先を変更しました。");
        try
        {
            if (!_ready.InvokeFunc()) { Status = "vnavmeshの地形データ準備中です。"; return; }
            if (_running.InvokeFunc() || _otherPending.InvokeFunc())
            { Status = "vnavmeshが別の移動を処理中です。先に停止してください。"; return; }
            _start = Service.ObjectTable.LocalPlayer!.Position;
            _destination = target;
            _territory = territory;
            _player = Service.PlayerState.ContentId;
            _started = Environment.TickCount64;
            if (Vector3.Distance(_start, target) <= 3f) { if(WantsDismount&&Mounted||_interaction.Armed)FinishArrival(); else Status = "目的地の近くです。必要な操作は手動で行ってください。"; return; }
            if(InFlight)
            {
                if(!CanFlyHere()){Status="現在の飛行状態を確認できません。着地後に試してください。";return;}
                BeginPath(true);return;
            }
            if(Mounted)BeginPath(PreferFlight&&CanFlyHere());
            else if(AutoMount)
            {
                _waitingMount=true;_mountAttempted=false;
                Status="移動のためマウントに乗ります…";
            }
            else BeginPath(false);
        }
        catch (Exception e) { Status = "vnavmeshに接続できません。導入・有効化・対応版を確認してください。"; Service.Logger.Debug(e, "Fantasia vnavmesh start"); }
    }


    // The quest entry point does not write or read a map flag.
    public bool TryStartQuest(uint territory,Vector3 point,bool precise,uint npc,uint map=0,bool verifyExactGoal=false)
    {
        if(RefuseStoryStart())return true; // handled: do not start a fallback backend
        NewMove();
        StopOtherMovement?.Invoke();
        if(!UsingRealm)return false;
        StartRealm(territory,point,precise,npc,false,failureFlag:map==0?null:new(territory,map,point.X,point.Z),verifyExactGoal:verifyExactGoal);
        return true; // A failed MTR request must not silently start a second backend.
    }

    private void StartRealmFlag(FantasiaFlag flag,bool force,Func<FantasiaFlag,Vector3?>? exact,bool allowPaid=true,float areaRadius=0)
    {
        try
        {
            var target=exact?.Invoke(flag);
            if(target is {} known&&Finite(known))
                {StartRealm(flag.Territory,known,true,0,force,allowPaid,failureFlag:flag);return;}
            // A manual map flag only has X/Z. Let the engine choose a reachable
            // floor; do not invent a fixed elevation for a cross-zone flag.
            bool isArea=float.IsFinite(areaRadius)&&areaRadius>0;
            Vector3? resolved=null;
            try{if(IsCurrentMap(flag))resolved=_realm!.FlagFloor();}
            catch(Exception e){Service.Logger.Debug(e,"Fantasia MTR flag floor unavailable");}
            // A snapped mesh floor can shift XZ by up to 0.75y. For a true
            // horizontal area preserve the authored circle center exactly.
            var point=isArea?new Vector3(flag.X,resolved?.Y??0,flag.Z):resolved??new Vector3(flag.X,0,flag.Z);
            StartRealm(flag.Territory,point,!isArea&&resolved.HasValue,0,force,allowPaid,isArea?areaRadius:3f,flag,verifyArea:isArea);
        }
        catch(Exception e){Status="MTRの旗座標を取得できません。";Service.Logger.Debug(e,"Fantasia MTR flag");}
    }

    private void StartRealm(uint territory,Vector3 point,bool precise,uint npc,bool force,bool allowPaid=true,float areaRadius=3f,FantasiaFlag? failureFlag=null,bool verifyArea=false,bool verifyExactGoal=false)
    {
        if(RefuseStoryStart())return;
        if(!CanMove()||territory==0||!Finite(point)){Status="今の場所・状態では移動できません。";return;}
        if(Busy){Status="別の移動処理中です。先に停止してください。";return;}
        try
        {
            if(_realm!.Busy){Status="MTRが別の移動を処理中です。先に停止してください。";return;}
            // If both engines are installed, refuse to begin while legacy navigation is running.
            bool legacyBusy=false;
            try {legacyBusy=_running.InvokeFunc()||_otherPending.InvokeFunc();}catch { }
            if(legacyBusy){Status="別の移動中です。先に停止してください。";return;}
            float interactionRange=precise&&npc!=0&&AutoInteract&&_interaction.Armed?AutoInteractionApproachRange:0f;
            var policy=new RealmMovePolicy(AutoMount||Mounted,PreferFlight,WantsDismount,allowPaid&&(AutoTeleport||force),Math.Clamp(TeleportMaxGil,0,99999),AutoSprint,float.IsFinite(areaRadius)&&areaRadius>0?areaRadius:3f,interactionRange);
            _realmPlayer=Service.PlayerState.ContentId;
            _realmTerritory=territory;
            _realmAreaArrival=verifyArea&&failureFlag is {} areaFlag?(areaFlag.Map,point,areaRadius):null;
            _realmExactGoal=verifyExactGoal&&precise&&failureFlag is {} goalFlag?(goalFlag.Map,point,npc==0):null;
            _realmFailureFlag=failureFlag;
            _realmInitialFlag=GetFlag();
            uint generation=_storyGeneration;
            _realmStarting=true;
            try{_realmTask=_realm.Start(territory,point,precise,npc,policy);}
            finally{_realmStarting=false;}
            if(generation!=_storyGeneration||StoryBlocked()){ProtectStory(true);return;}
            TeleportDecision="MTRの統合経路を使用（別エリア、徒歩、騎乗、飛行、許可されたテレポ）。";
            Status=npc!=0?"MTRでNPCへ移動中…":"MTRで目的地へ移動中…";
        }
        catch(Exception e)
        {
            _realmTask=null;_realmStarting=false;_realmAreaArrival=null;_realmExactGoal=null;
            if(StoryBlocked()||_storyRealmStop){ProtectStory(true);return;}
            Status="MTRで移動を開始できません。MTR 2.0の有効化・状態を確認してください。";ApplyRealmFallback();_realmFailureFlag=null;Service.Logger.Debug(e,"Fantasia MTR start");
        }
    }

    private void UpdateRealm()
    {
        var route=_realmTask!;
        // Loading between territories is normal for a world route. Recheck identity
        // once loaded. Never continue after switching to an unrelated character.
        if(Service.PlayerState.IsLoaded && (Service.PlayerState.ContentId!=_realmPlayer||
            Service.ClientState.IsPvP||Service.Condition[ConditionFlag.BoundByDuty]||
            Service.Condition[ConditionFlag.Unconscious]||(!ContinueInCombat&&Service.Condition[ConditionFlag.InCombat])))
        {Cancel("移動できない状態またはキャラクター変更のため中止しました。");return;}
        if(!route.IsCompleted)return;
        _realmTask=null;
        var area=_realmAreaArrival;var exactGoal=_realmExactGoal;_realmAreaArrival=null;_realmExactGoal=null;
        if(!route.IsCompletedSuccessfully)
        {
            var error=route.Exception?.GetBaseException();
            if(error!=null)Service.Logger.Debug(error,"Fantasia MTR route");
            Status=route.IsCanceled?"MTRから経路キャンセルが返りました（Fantasiaのムービー保護による中止ではありません）。MTR側の経路詳細を確認してください。":"MTRで到達できませんでした。MTR側の経路詳細を確認してください。";
            if(!route.IsCanceled)ApplyRealmFallback();
            _realmFailureFlag=null;_interaction.Cancel();
            return;
        }
        if(!Service.PlayerState.IsLoaded||Service.PlayerState.ContentId!=_realmPlayer||Service.ClientState.TerritoryType!=_realmTerritory)
        {Status="移動終了。目的地を確認してください。";ApplyRealmFallback();_realmFailureFlag=null;_interaction.Cancel();return;}
        _realmFailureFlag=null;
        if(area is {} request)
        {
            var here=Service.ObjectTable.LocalPlayer?.Position;
            float distance=here.HasValue&&Finite(here.Value)?
                Vector2.Distance(new(here.Value.X,here.Value.Z),new(request.Center.X,request.Center.Z)):float.PositiveInfinity;
            if(Service.ClientState.MapId!=request.Map||Service.Condition[ConditionFlag.BetweenAreas]||
                !float.IsFinite(distance)||distance>request.Radius)
            {
                Status="MTRが移動終了しましたが、指定の地図・赤範囲内の到着を確認できません。手動で範囲を確認してください。";
                _interaction.Cancel();return;
            }
            Status=$"赤範囲内に到着しました（中心まで{distance:0.0}y / 半径{request.Radius:0.0}y）。範囲内を手動で探索してください。";
        }
        else if(exactGoal is {} goal)
        {
            // MTR object routes already validate native interaction range;
            // do not impose a second center-radius on large hitboxes. A
            // point-trigger route, however, has an exact 3D endpoint.
            var here=Service.ObjectTable.LocalPlayer?.Position;
            if(Service.ClientState.MapId!=goal.Map||Service.Condition[ConditionFlag.BetweenAreas]||
                !here.HasValue||!Finite(here.Value)||goal.Positional&&Vector3.Distance(here.Value,goal.Point)>4f)
            {
                Status="MTRが移動終了しましたが、指定の地図・目的地点への到着を確認できません。手動で確認してください。";
                _interaction.Cancel();return;
            }
            Status="指定地点に到着しました。必要な操作は手動で行ってください。";
        }
        else Status="目的地に到着しました。必要な操作は手動で行ってください。";
        ReportArrival();
        if(ProtectStory())return;
        if(WantsDismount&&Mounted&&Service.ObjectTable.LocalPlayer is {} player)
        {
            _realmDismount=true;_destination=player.Position;_territory=_realmTerritory;_player=_realmPlayer;
            // MTR may have just issued LandAndDismount while the mounted flag
            // is still lagging. Do not double-toggle during its transition.
            _dismountGraceUntil=Environment.TickCount64+ArrivalGroundStability.StableMs;
            _dismountUntil=Environment.TickCount64+8000;UpdateDismount();
        }
    }

    private void ApplyRealmFallback()
    {
        if(_realmFailureFlag is not {} flag||!Service.PlayerState.IsLoaded||Service.PlayerState.ContentId!=_realmPlayer||
            flag.Territory==Service.ClientState.TerritoryType||!CanMove())return;
        var current=GetFlag();
        if(current.HasValue!=_realmInitialFlag.HasValue||current.HasValue&&!FantasiaTeleportPlanner.Matches(current.Value,_realmInitialFlag!.Value))return;
        try{if(RealmFailureFallback?.Invoke(flag) is {} advice)Status+=" "+advice;}
        catch(Exception e){Service.Logger.Debug(e,"Fantasia MTR destination fallback");}
    }

    // Ignore a cancelled path computation even if vnavmesh eventually completes it.
    private void ForgetPending()
    {
        var task = _pending;
        _pending = null;
        if (task != null)
            _ = task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }

    public bool Cancel(string reason = "移動を中止しました。") => CancelCore(reason,false);
    private bool CancelCore(string reason,bool arrived)
    {
        if(!arrived)_interaction.Cancel();
        StopOtherMovement?.Invoke();
        ClearSprint();
        _realmFailureFlag=null;_realmAreaArrival=null;_realmExactGoal=null;_confirmedTransport=StoryEventKind.Unknown;
        if(_realmTask is {} route)
        {
            // MTR Stop is scoped to the IPC caller.
            try {if(!route.IsCompleted)_realm!.Stop();}
            catch(Exception e){Status="MTRの停止通知に失敗しました。MTR側で停止してください。";Service.Logger.Debug(e,"Fantasia MTR stop");return false;}
            _realmTask=null;
            _=route.ContinueWith(t=>{_=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        }
        bool wasTeleport=WaitingTeleport;
        _dismountUntil=0;_dismountGraceUntil=0;_realmDismount=false;
        _questTarget=null;
        ForgetPlan();
        _teleport=null;
        ForgetPending();
        _waitingMount=false;
        if (_ownsPath)
        {
            _ownsPath = false;
            try { _stop.InvokeAction(); }
            catch (Exception e) { Status = "停止通知に失敗しました。vnavmesh側で停止してください。"; Service.Logger.Debug(e, "Fantasia vnavmesh stop"); return false; }
        }
        Status = wasTeleport?reason+" 開始済みのテレポ詠唱はゲーム側で取り消してください。":reason;
        return true;
    }

    private void FinishArrival()
    {
        if(!CancelCore("目的地の近くに到着しました。必要な操作は手動で行ってください。",true)){_interaction.Cancel();return;}
        ReportArrival();
        if(ProtectStory())return;
        if(WantsDismount&&Mounted)
        {
            _dismountGraceUntil=0;_dismountUntil=Environment.TickCount64+8000;
            UpdateDismount();
        }
    }

    private unsafe void UpdateDismount()
    {
        if(_dismountUntil==0)return;
        if(!WantsDismount||!SameContext()||Service.Condition[ConditionFlag.InCombat]||
            Vector3.Distance(Service.ObjectTable.LocalPlayer!.Position,_destination)>5f)
        { _dismountUntil=0;Status="到着しました。降機は手動で行ってください。";return; }
        if(!Mounted){_dismountUntil=0;Status="目的地に到着しました。";return;}
        if(Environment.TickCount64>=_dismountUntil)
        { _dismountUntil=0;Status="降機可能な状態にならなかったため、手動で降りてください。";return; }
        try
        {
            if(_realmDismount?(_realm?.Busy??true):(_running.InvokeFunc()||_otherPending.InvokeFunc()))
            { _dismountUntil=0;Status="別の移動中のため降機を中止しました。";return; }
            if(Environment.TickCount64<_dismountGraceUntil||InFlight||
                Service.Condition[ConditionFlag.Jumping]||Service.Condition[ConditionFlag.Jumping61]||
                Service.Condition[ConditionFlag.MountOrOrnamentTransition]||
                Service.Condition[ConditionFlag.Casting]||Service.Condition[ConditionFlag.Casting87])
            {Status="到着しました。着地・降機状態の安定を待っています…";return;}
            var manager=ActionManager.Instance();
            if(manager==null||manager->GetActionStatus(ActionType.GeneralAction,DismountAction)!=0)
            {Status="到着しました。降機可能になるのを待っています…";return;}
            // Issue at most once; never toggle a mount back on.
            _dismountUntil=0;
            Status=manager->UseAction(ActionType.GeneralAction,DismountAction)?"目的地に到着しました。降機しました。":"降機できませんでした。手動で降りてください。";
        }
        catch(Exception e){_dismountUntil=0;Status="降機できませんでした。手動で降りてください。";Service.Logger.Debug(e,"Fantasia arrival dismount");}
    }

    public void Update()
    {
        if(ProtectStory())return;
        if(!AutoInteract)_interaction.Cancel();
        if(RealmActive)
        {
            UpdateRealm();
            try {UpdateSprint(RealmActive&&_realm!.Owned&&_realm.Moving);}
            catch(Exception e){ClearSprint();Service.Logger.Debug(e,"Fantasia MTR sprint state");}
            return;
        }
        if(_dismountUntil!=0){UpdateDismount();return;}
        if(!MovementBusy)
        {
            ClearSprint();
            if(!_interaction.Pending){_interaction.Cancel();return;}
            // The callback is game-state guarded and may wait briefly for a
            // target to load or a requested dismount to finish.
            try
            {
                uint generation=_storyGeneration;
                if(_interaction.Tick(Environment.TickCount64) is {} result&&generation==_storyGeneration)Status=result.Message;
            }
            catch(Exception e){_interaction.Cancel();Status="自動インタラクトに失敗しました。手動で操作してください。";Service.Logger.Debug(e,"Fantasia arrival interact");}
            return;
        }
        if(PlanningTeleport)
        {
            try{UpdatePlan();}catch(Exception e){Cancel("時短経路比較に失敗しました。");Service.Logger.Debug(e,"Fantasia measured teleport");}
            return;
        }
        if(WaitingTeleport)
        {
            try{UpdateTeleport();}catch(Exception e){Cancel("テレポ後の移動に失敗しました。");Service.Logger.Debug(e,"Fantasia teleport continuation");}
            return;
        }
        if (!SameContext()) { Cancel("移動できない状態またはエリア・キャラクターの変化により中止しました。"); return; }
        try
        {
            var here = Service.ObjectTable.LocalPlayer!.Position;
            if (Vector3.Distance(here, _destination) <= 3f)
            { FinishArrival(); return; }
            UpdateSprint(_ownsPath&&!_fly&&_running.InvokeFunc()&&Vector3.Distance(here,_destination)>4f);
            if(_waitingMount)
            {
                if(Vector3.Distance(here,_start)>5f||_running.InvokeFunc()||_otherPending.InvokeFunc())
                {Cancel("別の移動が始まったため中止しました。");return;}
                if(Mounted){BeginPath(PreferFlight&&CanFlyHere());return;}
                if(!AutoMount||Service.Condition[ConditionFlag.InCombat]){BeginPath(false);return;}
                if(!_mountAttempted)
                {
                    _mountAttempted=true;
                    if(!TryMountOnce()){BeginPath(false);Status="マウントに乗れないため徒歩経路を検索中…";}
                }
                else if(Environment.TickCount64-_started>6000)
                {BeginPath(false);Status="マウントに乗れなかったため徒歩経路を検索中…";}
                return;
            }
            if(_fly&&(!CanFlyHere()||!Mounted))
            {Cancel("飛行状態が変わったため中止しました。");return;}
            if(!_fly&&InFlight)
            {Cancel("地上移動中に飛行したため中止しました。");return;}
            if (_pending is { } task)
            {
                if (Environment.TickCount64 - _started > 45000 || Vector3.Distance(here, _start) > 5f)
                { Cancel("経路検索を中止しました。"); return; }
                if (!task.IsCompleted) return;
                _pending = null;
                if (!task.IsCompletedSuccessfully) { _ = task.Exception; if(!FallbackGround())Status = "経路検索に失敗しました。"; return; }
                var path = task.Result;
                bool validPath = path.Count > 0;
                foreach (var point in path) if (!Finite(point)) { validPath = false; break; }
                if (!validPath || Vector3.Distance(path[^1], _destination) > 4f)
                { if(!FallbackGround())Status = "目的地へ到達できる経路が見つかりません。"; return; }
                if (_running.InvokeFunc() || _otherPending.InvokeFunc())
                { Status = "別の移動が始まったため中止しました。"; return; }
                uint generation=_storyGeneration;
                _ownsPath=true;
                _move.InvokeAction(path, _fly);
                if(generation!=_storyGeneration||StoryBlocked())
                {
                    _storyPathStop=true;ProtectStory(true);return;
                }
                _started = Environment.TickCount64;
                Status = _fly?"目的地へ飛行中…":Mounted?"目的地へ騎乗移動中…":"目的地へ徒歩移動中…";
            }
            else if (_ownsPath && !_running.InvokeFunc())
            {
                if(Vector3.Distance(here,_destination)<=4f)FinishArrival();
                else Cancel("移動が終了しました。目的地を確認してください。");
            }
            else if (Environment.TickCount64 - _started > 180000)
                Cancel("移動が3分を超えたため中止しました。");
        }
        catch (Exception e) { Cancel("vnavmeshとの通信が途切れました。"); Service.Logger.Debug(e, "Fantasia vnavmesh update"); }
    }


    private void ClearSprint(){_sprintLast=null;_nextSprintSample=0;}

    // Only while our route is actually moving on foot. No idle use, no mount
    // animation, loading, flight, duty or cutscene. Actual game cooldown is
    // authoritative; sample motion and rate-limit failed/rejected requests.
    private unsafe void UpdateSprint(bool moving)
    {
        if(!AutoSprint||!moving||Mounted||InFlight||!CanMove(ContinueInCombat))
        {ClearSprint();return;}
        var here=Service.ObjectTable.LocalPlayer!.Position;
        if(!Finite(here)){ClearSprint();return;}
        var now=_planClock();
        var territory=Service.ClientState.TerritoryType;
        if(_sprintLast is not {} prior||_sprintTerritory!=territory)
        {
            _sprintLast=here;_sprintTerritory=territory;_nextSprintSample=now+500;return;
        }
        if(now<_nextSprintSample)return;
        _sprintLast=here;_nextSprintSample=now+500;
        var horizontal=Vector2.DistanceSquared(new(prior.X,prior.Z),new(here.X,here.Z));
        if(horizontal<.25f||horizontal>100f||MathF.Abs(here.Y-prior.Y)>1.5f)return;
        try
        {
            var manager=ActionManager.Instance();
            if(manager!=null&&manager->GetActionStatus(ActionType.GeneralAction,SprintAction)==0)
            {
                manager->UseAction(ActionType.GeneralAction,SprintAction);
                _nextSprintSample=now+1000;
            }
        }
        catch(Exception ex){Service.Logger.Debug(ex,"Fantasia sprint");}
    }

    public void Dispose() => Cancel();
}

