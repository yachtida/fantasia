using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace BossMod;

// Optional vnavmesh integration. Only a user click can start a request;
// path computation is separate from starting movement, so stale results cannot move the player.
internal sealed class FantasiaCurrentMove : IDisposable
{
    private readonly ICallGateSubscriber<bool> _ready = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
    private readonly ICallGateSubscriber<Vector3, Vector3, bool, float, Task<List<Vector3>>> _find =
        Service.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, float, Task<List<Vector3>>>("vnavmesh.Nav.PathfindWithTolerance");
    private readonly ICallGateSubscriber<List<Vector3>, bool, object> _move =
        Service.PluginInterface.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
    private readonly ICallGateSubscriber<object> _stop = Service.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
    private readonly ICallGateSubscriber<bool> _running = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
    private readonly ICallGateSubscriber<bool> _otherPending = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");

    private readonly ICallGateSubscriber<Vector3?> _flagPoint = Service.PluginInterface.GetIpcSubscriber<Vector3?>("vnavmesh.Query.Mesh.FlagToPoint");
    private Task<List<Vector3>>? _pending;
    private bool _waitingMount, _mountAttempted, _fly;
    private const uint MountRoulette = 9;
    public bool PreferFlight {get;set;}=true;
    public bool AutoMount {get;set;}=true;
    public event Action? Arrived;
    private bool _ownsPath;
    private long _started;
    private uint _territory;
    private ulong _player;
    private Vector3 _start, _destination;
    public string Status { get; private set; } = "風脈を選ぶとvnavmeshで移動します。交感は手動です。";
    public bool Busy => _waitingMount || _pending != null || _ownsPath;

    private static bool CanMove() => Service.PlayerState.IsLoaded && Service.ObjectTable.LocalPlayer != null &&
        !Service.ClientState.IsPvP && !Service.Condition[ConditionFlag.InCombat] &&
        !Service.Condition[ConditionFlag.BoundByDuty] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene] && !Service.Condition[ConditionFlag.WatchingCutscene78] &&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] && !Service.Condition[ConditionFlag.Diving];
    private bool SameContext() => CanMove() && _territory == Service.ClientState.TerritoryType &&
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
        _pending=_find.InvokeFunc(_start,_destination,fly,2.5f);
        Status=fly?"飛行経路を検索中…":"地上経路を検索中…";
    }
    private bool FallbackGround()
    {
        if(!_fly||InFlight)return false;
        BeginPath(false);
        Status="飛行経路が見つからないため、地上経路を検索中…";
        return true;
    }

    public unsafe void StartFlag()
    {
        if(!CanMove()){Status="今の状態では移動できません。";return;}
        var map=AgentMap.Instance();
        if(map==null||map->FlagMarkerCount==0){Status="地図に旗を立ててください。";return;}
        var flag=map->FlagMapMarkers[0];
        if(flag.TerritoryId!=Service.ClientState.TerritoryType||flag.MapId!=map->CurrentMapId)
        {Status="同じエリア・地図の旗のみ移動できます。";return;}
        try
        {
            if(!_ready.InvokeFunc()){Status="vnavmeshの地形データ準備中です。";return;}
            var point=_flagPoint.InvokeFunc();
            if(point==null||!Finite(point.Value)){Status="旗の地面座標を取得できません。";return;}
            Start(flag.TerritoryId,point.Value);
        }
        catch(Exception e){Status="vnavmeshの旗座標取得に接続できません。";Service.Logger.Debug(e,"Fantasia vnavmesh flag");}
    }

    public void Start(uint territory, Vector3 target)
    {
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
            if (Vector3.Distance(_start, target) <= 3f) { Status = "目的地の近くです。必要な操作は手動で行ってください。"; return; }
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

    // Ignore a cancelled path computation even if vnavmesh eventually completes it.
    private void ForgetPending()
    {
        var task = _pending;
        _pending = null;
        if (task != null)
            _ = task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }

    public bool Cancel(string reason = "移動を中止しました。")
    {
        ForgetPending();
        _waitingMount=false;
        if (_ownsPath)
        {
            _ownsPath = false;
            try { _stop.InvokeAction(); }
            catch (Exception e) { Status = "停止通知に失敗しました。vnavmesh側で停止してください。"; Service.Logger.Debug(e, "Fantasia vnavmesh stop"); return false; }
        }
        Status = reason;
        return true;
    }

    private void FinishArrival()
    {
        if(Cancel("目的地の近くに到着しました。必要な操作は手動で行ってください。"))Arrived?.Invoke();
    }

    public void Update()
    {
        if (!Busy) return;
        if (!SameContext()) { Cancel("エリア・キャラクター・戦闘状態の変化により中止しました。"); return; }
        try
        {
            var here = Service.ObjectTable.LocalPlayer!.Position;
            if (Vector3.Distance(here, _destination) <= 3f)
            { FinishArrival(); return; }
            if(_waitingMount)
            {
                if(Vector3.Distance(here,_start)>5f||_running.InvokeFunc()||_otherPending.InvokeFunc())
                {Cancel("別の移動が始まったため中止しました。");return;}
                if(Mounted){BeginPath(PreferFlight&&CanFlyHere());return;}
                if(!AutoMount){BeginPath(false);return;}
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
                _move.InvokeAction(path, _fly);
                _ownsPath = true;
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

    public void Dispose() => Cancel();
}
