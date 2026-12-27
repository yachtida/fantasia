using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Ipc;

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

    private Task<List<Vector3>>? _pending;
    private bool _ownsPath;
    private long _started;
    private uint _territory;
    private ulong _player;
    private Vector3 _start, _destination;
    public string Status { get; private set; } = "風脈を選ぶとvnavmeshで移動します。交感は手動です。";
    public bool Busy => _pending != null || _ownsPath;

    private static bool CanMove() => Service.PlayerState.IsLoaded && Service.ObjectTable.LocalPlayer != null &&
        !Service.ClientState.IsPvP && !Service.Condition[ConditionFlag.InCombat] &&
        !Service.Condition[ConditionFlag.BoundByDuty] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene] && !Service.Condition[ConditionFlag.WatchingCutscene78] &&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent];
    private bool SameContext() => CanMove() && _territory == Service.ClientState.TerritoryType &&
        _player == Service.PlayerState.ContentId;
    private static bool Finite(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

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
            if (Vector3.Distance(_start, target) <= 3f) { Status = "風脈の近くです。手動で交感してください。"; return; }
            _pending = _find.InvokeFunc(_start, target, false, 2.5f);
            Status = "風脈までの経路を検索中…";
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

    public void Cancel(string reason = "移動を中止しました。")
    {
        ForgetPending();
        if (_ownsPath)
        {
            _ownsPath = false;
            try { _stop.InvokeAction(); }
            catch (Exception e) { Status = "停止通知に失敗しました。vnavmesh側で停止してください。"; Service.Logger.Debug(e, "Fantasia vnavmesh stop"); return; }
        }
        Status = reason;
    }

    public void Update()
    {
        if (!Busy) return;
        if (!SameContext()) { Cancel("エリア・キャラクター・戦闘状態の変化により中止しました。"); return; }
        try
        {
            var here = Service.ObjectTable.LocalPlayer!.Position;
            if (Vector3.Distance(here, _destination) <= 3f)
            { Cancel("風脈の近くに到着しました。手動で交感してください。"); return; }
            if (_pending is { } task)
            {
                if (Environment.TickCount64 - _started > 45000 || Vector3.Distance(here, _start) > 5f)
                { Cancel("経路検索を中止しました。"); return; }
                if (!task.IsCompleted) return;
                _pending = null;
                if (!task.IsCompletedSuccessfully) { _ = task.Exception; Status = "経路検索に失敗しました。"; return; }
                var path = task.Result;
                bool validPath = path.Count > 0;
                foreach (var point in path) if (!Finite(point)) { validPath = false; break; }
                if (!validPath || Vector3.Distance(path[^1], _destination) > 4f)
                { Status = "風脈へ到達できる経路が見つかりません。"; return; }
                if (_running.InvokeFunc() || _otherPending.InvokeFunc())
                { Status = "別の移動が始まったため中止しました。"; return; }
                _move.InvokeAction(path, false);
                _ownsPath = true;
                _started = Environment.TickCount64;
                Status = "風脈へ移動中…";
            }
            else if (_ownsPath && !_running.InvokeFunc())
                Cancel("移動が終了しました。風脈の場所を確認してください。");
            else if (Environment.TickCount64 - _started > 180000)
                Cancel("移動が3分を超えたため中止しました。");
        }
        catch (Exception e) { Cancel("vnavmeshとの通信が途切れました。"); Service.Logger.Debug(e, "Fantasia vnavmesh update"); }
    }

    public void Dispose() => Cancel();
}
