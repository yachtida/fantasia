using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Ipc;

namespace Fantasia;

// Optional wrapper of actual Questionable IPC. No quest path, input, interaction, or combat
// implementation lives here. StartSingleQuest retains the provider's own compatibility checks.
internal sealed class FantasiaQuestionable(FantasiaCurrentMove currentMove) : IDisposable
{
    private readonly ICallGateSubscriber<bool> _running = Service.PluginInterface.GetIpcSubscriber<bool>("Questionable.IsRunning");
    private readonly ICallGateSubscriber<string?> _current = Service.PluginInterface.GetIpcSubscriber<string?>("Questionable.GetCurrentQuestId");
    private readonly ICallGateSubscriber<bool> _waiting = Service.PluginInterface.GetIpcSubscriber<bool>("Questionable.IsWaitingOnPlayer");
    private readonly ICallGateSubscriber<string> _task = Service.PluginInterface.GetIpcSubscriber<string>("Questionable.GetCurrentTask");
    private readonly ICallGateSubscriber<string> _reason = Service.PluginInterface.GetIpcSubscriber<string>("Questionable.GetStopReason");
    private readonly ICallGateSubscriber<string,bool> _known = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.HasQuestPath");
    private readonly ICallGateSubscriber<string,bool> _accepted = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.IsQuestAccepted");
    private readonly ICallGateSubscriber<string,bool> _ready = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.IsReadyToAcceptQuest");
    private readonly ICallGateSubscriber<string,bool> _start = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.StartSingleQuest");
    private readonly ICallGateSubscriber<string,bool> _stop = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.Stop");
    private readonly ICallGateSubscriber<string,string,bool> _setProfile = Service.PluginInterface.GetIpcSubscriber<string,string,bool>("Questionable.SetProfile");
    private readonly ICallGateSubscriber<string,bool> _removeProfile = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.RemoveProfile");
    private readonly ICallGateSubscriber<string> _activeProfile = Service.PluginInterface.GetIpcSubscriber<string>("Questionable.GetActiveProfile");
    private readonly ICallGateSubscriber<string,bool> _session = Service.PluginInterface.GetIpcSubscriber<string,bool>("Questionable.SetSessionProfile");
    private readonly ICallGateSubscriber<bool> _clearSession = Service.PluginInterface.GetIpcSubscriber<bool>("Questionable.ClearSessionProfile");

    private string? _ownedProfile;
    private string _previousProfile = "";
    private string? _requestedId;
    private long _startTime, _nextPoll;
    private ulong _ownerPlayer;
    private bool _stopping;
    private bool _profileActivated;

    public bool Connected {get;private set;}
    public bool Running {get;private set;}
    public bool Waiting {get;private set;}
    public string CurrentQuest {get;private set;} = "";
    public string Task {get;private set;} = "";
    public string Status {get;private set;} = "Questionableとの接続を確認中…";
    public bool Owned => _ownedProfile!=null;

    private static bool RebornLoaded()
    {
        foreach(var p in Service.PluginInterface.InstalledPlugins)
            if(p.IsLoaded && p.InternalName=="BossModReborn")return true;
        return false;
    }
    private static bool CanStart() => Service.PlayerState.IsLoaded && Service.ObjectTable.LocalPlayer!=null &&
        !Service.ClientState.IsPvP && !Service.Condition[ConditionFlag.InCombat] &&
        !Service.Condition[ConditionFlag.BoundByDuty] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene] && !Service.Condition[ConditionFlag.WatchingCutscene78];

    public void Start(uint excelQuestId)
    {
        var id=FantasiaQuestionableProfile.QuestId(excelQuestId);
        if(id==null||!CanStart()) { Status="現在の状態では開始できません。";return; }
        if(RebornLoaded()) { Status="BossMod Reborn本体が有効です。Questionableの互換性上、同時起動できません。";return; }
        if(Owned) { Status="現在のクエストを停止してから開始してください。";return; }
        try
        {
            if(_running.InvokeFunc()) { Status="Questionableが別のクエストを進行中です。";return; }
            if(!_known.InvokeFunc(id)) { Status="Questionableの経路データに未対応のクエストです。";return; }
            if(!_accepted.InvokeFunc(id)&&!_ready.InvokeFunc(id))
            { Status="未解放または受注条件を満たしていないクエストです。";return; }

            // Create a unique profile so existing character profiles/configurations are not overwritten.
            _previousProfile=_activeProfile.InvokeFunc();
            var profile="Fantasia Manual "+Guid.NewGuid().ToString("N")[..12];
            if(!_setProfile.InvokeFunc(profile,FantasiaQuestionableProfile.Patch))
            { Status="手動戦闘プロファイルの設定に失敗しました。開始しません。";return; }
            _ownedProfile=profile;
            if(!_session.InvokeFunc(profile)||_activeProfile.InvokeFunc()!=profile)
            { Cleanup();Status="手動戦闘プロファイルを適用できません。開始しません。";return; }
            _profileActivated=true;
            currentMove.StopOtherMovement?.Invoke();
            if(currentMove.Busy)currentMove.Cancel("Questionableへ引き継ぎます。");
            _requestedId=id;_ownerPlayer=Service.PlayerState.ContentId;
            _startTime=Environment.TickCount64;_stopping=false;
            if(!_start.InvokeFunc(id))
            { Cleanup();Status="Questionableが開始を拒否しました。依存プラグイン・互換性を確認してください。";return; }
            Running=true;
            Status="選択したクエストをQuestionableで進行中（戦闘・IDは手動）。";
        }
        catch(Exception e)
        {
            Service.Logger.Debug(e,"Fantasia Questionable start");
            if(Owned)
            {
                // If invoking Start threw after starting a run, do not restore a combat-enabled
                // profile until the provider confirms its run is stopped.
                try { if(_running.InvokeFunc()) { _stopping=true;_stop.InvokeFunc("Fantasia start failed"); } if(!_running.InvokeFunc())Cleanup(); }
                catch(Exception ex){Service.Logger.Debug(ex,"Fantasia Questionable start cleanup");}
            }
            Status="Questionableに接続できないか、対応するIPCがありません。更新・設定を確認してください。";
        }
    }

    public void Stop()
    {
        try
        {
            if(_running.InvokeFunc()) { _stopping=true;_stop.InvokeFunc("Fantasia user stop"); }
            if(!_running.InvokeFunc()) { Running=false;Cleanup();Status="停止しました。"; }
            else Status="Questionableの停止を待っています。";
        }
        catch(Exception e){Status="停止通知に失敗しました。Questionableの画面で停止してください。";Service.Logger.Debug(e,"Fantasia Questionable stop");}
    }

    // Only remove our own profile, restore the prior effective profile if the user has not changed it,
    // and never overwrite any other active profile.
    private void Cleanup()
    {
        if(_ownedProfile==null)return;
        if(_running.InvokeFunc())return;
        if(_activeProfile.InvokeFunc()==_ownedProfile)
        {
            _clearSession.InvokeFunc();
            if(_previousProfile.Length>0&&_activeProfile.InvokeFunc()!=_previousProfile)
                _session.InvokeFunc(_previousProfile);
        }
        _removeProfile.InvokeFunc(_ownedProfile);
        _ownedProfile=null;_requestedId=null;_profileActivated=false;_stopping=false;_previousProfile="";
    }

    public void Update()
    {
        if(Environment.TickCount64<_nextPoll)return;
        _nextPoll=Environment.TickCount64+(Owned?250:1000);
        try
        {
            Running=_running.InvokeFunc();Connected=true;
            CurrentQuest=_current.InvokeFunc()??"";
            Waiting=_waiting.InvokeFunc();
            if(Owned)
            {
                if(Running && (!_profileActivated||Service.PlayerState.ContentId!=_ownerPlayer||_activeProfile.InvokeFunc()!=_ownedProfile||RebornLoaded()||(Environment.TickCount64-_startTime>5000&&CurrentQuest.Length>0&&CurrentQuest!=_requestedId)))
                {
                    if(!_stopping){_stopping=true;_stop.InvokeFunc("Fantasia manual profile changed");}
                    Status="安全設定が変わったため停止します。";
                }
                else if(!Running && (Environment.TickCount64-_startTime>2500||_stopping))
                {
                    Cleanup();
                    Status="Questionableの進行が終了しました。";
                    try {var reason=_reason.InvokeFunc();if(reason.Length>0)Status+=" "+reason;} catch { }
                }
            }
            else if(Status=="Questionableとの接続を確認中…"||Status=="Questionableに未接続です。")
                Status="Questionableに接続済み。クエストを選択できます。";
            try {Task=_task.InvokeFunc();}catch{Task="";}
        }
        catch
        {
            Connected=false;Running=false;Waiting=false;CurrentQuest="";Task="";
            if(Owned)Status="Questionableとの接続が失われました。外部の進行状態を確認してください。";
            else Status="Questionableに未接続です。";
        }
    }

    public void Draw()
    {
        ImGui.TextColored(new Vector4(.5f,.85f,.95f,1),"Questionable 連携");
        ImGui.TextWrapped(Status);
        if(Running)
        {
            ImGui.TextColored(new Vector4(.45f,.85f,.62f,1),Waiting?"プレイヤーの手動操作を待機":"クエスト進行中");
            if(CurrentQuest.Length>0)ImGui.TextDisabled("Quest #"+CurrentQuest);
            if(Task.Length>0)ImGui.TextWrapped(Task);
        }
        if(Connected)
        {
            if(ImGui.Button("Questionableを開く"))Service.CommandManager.ProcessCommand("/qst");
            ImGui.SameLine();if(ImGui.Button("設定"))Service.CommandManager.ProcessCommand("/qst config");
            ImGui.SameLine();if(ImGui.Button("対応クエスト"))Service.CommandManager.ProcessCommand("/qst journal");
            if(Running||Owned){if(ImGui.Button("クエスト進行を停止"))Stop();}
        }
        ImGui.TextWrapped("風脈・進行中クエストの「このクエストを進める」から選択した1クエストを開始します。戦闘・ID・ソロ戦闘は手動、ムービーはスキップしない設定を一時適用します。");
        ImGui.TextWrapped("別途Questionableと対応する依存プラグインが必要です。互換性チェックを回避しません。");
    }

    public void DrawStartButton(uint questId)
    {
        if(!Connected)return;
        if(ImGui.SmallButton("Questionableでこのクエストを進める"))Start(questId);
    }

    public void Dispose()
    {
        if(Owned)Stop();
    }
}

