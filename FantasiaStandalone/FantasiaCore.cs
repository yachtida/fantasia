using System.Diagnostics;
using System.IO;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ContentFinderCondition= Lumina.Excel.Sheets.ContentFinderCondition;

namespace Fantasia;

internal sealed class FantasiaSuite : IDisposable
{
    private readonly IDalamudPluginInterface _pi;
    private readonly string _path;
    private readonly FantasiaOptions _config;
    private readonly FantasiaGuide _guide;
    private readonly FantasiaQuestCoordinates _coordinates;
    private readonly FantasiaCurrentMove _currentMove;
    private readonly FantasiaPartyFollow _partyFollow;
    private readonly FantasiaNavPatch _navPatch;
    private readonly FantasiaNativeRuntime _nativeRuntime;
    private readonly FantasiaNativeQuests _nativeQuests;
    private readonly FantasiaNativeFinder _nativeFinder;
    private readonly FantasiaQuestionable _questionable;
    private readonly FantasiaDutyGuide _dutyGuide;
    private readonly BmrSetup _bmrSetup;
    private readonly FantasiaStoryRecap _storyRecap;
    private readonly FantasiaCombatLog _combatLog;
    private bool _open;
    private string _settingsWarning="";
    private readonly FantasiaHud _hud;
    private readonly FantasiaCrossbars _crossbars;
    private int _guidePreview; // 1 CF, 2 in-duty, 3 notification
    private long _lastHudError;
    private uint _duty;
    private string? _pending;
    private FantasiaGreetingWait? _greetingWait;
    private uint _pendingTerritory;
    private ulong _pendingPlayer;
    private bool _sentStart, _sentEnd;
    private readonly FantasiaDeathGreeting _deathGreeting=new();
    private bool _disposed;
    internal static FantasiaSuite? Current;
    private readonly HashSet<string> _present = new(), _previous = new();
    private long _lastSound;
    internal FantasiaSuite(IDalamudPluginInterface pi)
    {
        _pi = pi;
        _navPatch=new(pi);
        _bmrSetup=new(pi);
        _path = Path.Combine(pi.ConfigDirectory.FullName, "fantasia-options.json");
        try { _config = FantasiaConfigStore.Load(_path); }
        catch(Exception e)
        {
            Service.Logger.Error(e,"Fantasia settings load failed");
            _config=new();
            _settingsWarning="設定ファイルを読み込めず、初期値を使用しています。";
            try
            {
                if(File.Exists(_path))
                {
                    File.Copy(_path,_path+".invalid-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
                    _settingsWarning+=" 旧ファイルを保管しました。";
                }
            }
            catch(Exception backupError){Service.Logger.Error(backupError,"Fantasia settings backup failed");}
        }
        _storyRecap=new(_config);
        _combatLog=new(_config);
        _config.Volume = Math.Clamp(_config.Volume, 0, 100);
        _config.ArrivalVolume = Math.Clamp(_config.ArrivalVolume,0,100);
        _currentMove = new(new FantasiaGameTeleport(), realm:new FantasiaRealmMove(),readStoryEvent:FantasiaTravelStoryGame.Read){PreferRealm=_config.PreferRealm,PreferFlight=_config.AutoFly,AutoMount=_config.AutoMount,AutoSprint=_config.AutoSprint,AutoDismount=_config.AutoDismount,AutoInteract=_config.AutoInteract,ContinueInCombat=_config.ContinueInCombat,AutoTeleport=_config.AutoTeleport,TeleportMaxGil=_config.TeleportMaxGil};
        _currentMove.Arrived += PlayArrival;
        _questionable = new(_currentMove);
        _partyFollow=new(()=>_currentMove.Busy||_questionable.Running,MovementInput);
        _currentMove.StopOtherMovement=()=>_partyFollow.Stop("別の移動に切り替えたため追従を解除しました。");
        _coordinates = new(pi.ConfigDirectory.FullName);
        _guide = new(_currentMove,_questionable,_config,Save,_coordinates);
        _currentMove.RealmFailureFallback=_guide.MarkRealmFallback;
        _nativeRuntime=new(pi);
        _nativeQuests=new(_nativeRuntime,_guide,()=>_config.Navigation,()=>_config.NativeExclusiveBumpers,()=>{_config.NavigationWindowOpen=true;Save();});
        _hud = new(pi, _config);
        _crossbars=new(_config,Save);
        _dutyGuide = new(_config,_hud);
        _nativeFinder=new(_nativeRuntime,_dutyGuide,()=>_config.FinderNativeWindow&&_config.FinderGuide,()=>_config.NativeExclusiveBumpers);
        Current = this;
        pi.UiBuilder.Draw += Draw;
        Service.Condition.ConditionChange += StoryConditionChanged;
        Service.Framework.Update += Update;
        Service.DutyState.DutyStarted += DutyStarted;
        Service.DutyState.DutyCompleted += DutyCompleted;
        Service.ClientState.TerritoryChanged += TerritoryChanged;
        Service.CommandManager.AddHandler("/fantasia", new CommandInfo((_, args) => { if(args.Trim().Equals("moveflag",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_currentMove.StartFlag();} else if(args.Trim().Equals("moveflag tp",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_currentMove.StartFlag(true);} else if(args.Trim().Equals("moveflag nearest",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_currentMove.StartFlagNearest();} else if(args.Trim().Equals("questflag",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_guide.MoveSelectedQuest();} else if((args.Trim().Equals("nativequests",StringComparison.OrdinalIgnoreCase)||args.Trim().Equals("nativenav",StringComparison.OrdinalIgnoreCase))){if(!_config.Navigation){_config.Navigation=true;Save();}_nativeQuests.Toggle();} else if(args.Trim().Equals("nav",StringComparison.OrdinalIgnoreCase)||args.Trim().Equals("quests",StringComparison.OrdinalIgnoreCase))ToggleNavigationWindow(); else if(args.Trim().Equals("bookmark",StringComparison.OrdinalIgnoreCase)||args.Trim().StartsWith("bookmark ",StringComparison.OrdinalIgnoreCase))_guide.BookmarkCommand(args.Trim().Length==8?"":args.Trim()[9..]); else if(args.Trim().Equals("cf",StringComparison.OrdinalIgnoreCase)||args.Trim().Equals("nativememo",StringComparison.OrdinalIgnoreCase))_nativeFinder.Toggle(); else if(args.Trim().Equals("memo next",StringComparison.OrdinalIgnoreCase)){if(!_nativeFinder.Page(1))_hud.MoveFinderPage(1);} else if(args.Trim().Equals("memo prev",StringComparison.OrdinalIgnoreCase)){if(!_nativeFinder.Page(-1))_hud.MoveFinderPage(-1);} else if(args.Trim().Equals("follow",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation)_partyFollow.Toggle();} else if(args.Trim().Equals("crossbars",StringComparison.OrdinalIgnoreCase))_crossbars.Toggle(); else if(args.Trim().Equals("combatlog",StringComparison.OrdinalIgnoreCase))_combatLog.Toggle(); else if(args.Trim().Equals("recap",StringComparison.OrdinalIgnoreCase))_storyRecap.Replay(); else if(args.Trim().Equals("stop",StringComparison.OrdinalIgnoreCase)){_partyFollow.Stop("追従を解除しました。");_currentMove.Cancel();} else Open(); }) { HelpMessage = "Fantasia 設定 /fantasia moveflag 旗へ移動 /fantasia questflag 設定クエストまたは旗へ移動 /fantasia nav 探索ウィンドウ /fantasia nativequests ネイティブクエスト /fantasia bookmark 名前で保存地点へ /fantasia cf ネイティブ攻略メモ /fantasia follow パーティメンバー追従 /fantasia crossbars 追加クロスホットバー /fantasia combatlog 戦闘ログ・死亡前10秒 /fantasia recap ジャーナル更新を自分だけのチャットに再表示 /fantasia stop 移動中止" });
    }
    public void Open() => _open = true;
    private void Save()
    {
        try { FantasiaConfigStore.Save(_path,_config); _settingsWarning=""; }
        catch (Exception e) { _settingsWarning="設定を保存できませんでした。"; Service.Logger.Error(e, "Fantasia settings save failed"); }
    }
    private void TerritoryChanged(uint _) { _partyFollow.Stop("エリア変更により追従を解除しました。"); if(_currentMove.Busy&&!_currentMove.WaitingTeleport&&!_currentMove.RealmActive)_currentMove.Cancel("エリアが変わったため中止しました。"); _duty = 0; _pending = null; _sentStart = _sentEnd = false; _deathGreeting.Reset(); }
    private void DutyStarted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || (_duty == id && _sentStart) || GreetingDuty(id)==null) return;
        _duty = id; _sentStart = true; _sentEnd = false;
        Schedule(EntryGreeting(id), _config.StartDelay, true);
    }
    private void DutyCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || _sentEnd || GreetingDuty(id)==null) return;
        _duty = id; _sentEnd = true;
        Schedule(_config.End, _config.EndDelay, false);
    }
    private void Schedule(string text, int delay, bool waitForMovement)
    {
        _pending = null;
        if (!_config.Greetings || GreetingDuty(_duty)==null || !FantasiaLogic.SafeGreeting(text)) return;
        _pending = text.Trim();
        _pendingTerritory = Service.ClientState.TerritoryType;
        _pendingPlayer = Service.PlayerState.ContentId;
        _greetingWait = new(waitForMovement,delay);
    }
    private void StoryConditionChanged(ConditionFlag flag,bool value)
    {
        if(!_disposed)_currentMove.OnStoryConditionChanged(flag,value);
    }
    private void Update(IFramework _)
    {
        if (_disposed) return;
        try
        {
            bool storyProtected=_currentMove.ProtectStory();
            // Logging must never interrupt existing story guards, navigation or greetings.
            try{_combatLog.Update();_combatLog.SetHookStatus(_dutyGuide.ObserveCombatLog(_config.CombatLog?_combatLog:null));}
            catch(Exception e){_combatLog.CaptureFailed(e);}
            try{_dutyGuide.UpdateProgress();_pi.UiBuilder.DisableUserUiHide=_dutyGuide.WantsLoadingMemo;}
            catch(Exception e){_pi.UiBuilder.DisableUserUiHide=false;if(Environment.TickCount64-_lastHudError>10000){_lastHudError=Environment.TickCount64;Service.Logger.Error(e,"Fantasia encounter scan");}}
            if(!_config.Navigation&&_currentMove.Busy)_currentMove.Cancel();
            if(!_config.Navigation)_partyFollow.Stop("探索ナビがOFFになったため追従を解除しました。");
            if(!storyProtected){_partyFollow.Update();_currentMove.Update();}
            _questionable.Update();
            _guide.UpdateAutoTrack();
            _nativeQuests.Update();
            _nativeFinder.Update();
            TryArmEntryGreeting();
            if (_pending != null && (!_config.Greetings || !Service.PlayerState.IsLoaded ||
                Service.PlayerState.ContentId != _pendingPlayer || Service.ClientState.TerritoryType != _pendingTerritory ||
                Service.DutyState.ContentFinderCondition.RowId != _duty || GreetingDuty(_duty)==null)) _pending = null;
            if (_pending != null && _greetingWait != null && Service.ObjectTable.LocalPlayer is {} player &&
                _greetingWait.Ready(Environment.TickCount64, GreetingBlocked(), player.Position, !GreetingBlocked() && MovementInput()))
            {
                var msg = _pending; _pending = null;
                if (HasHumanPartyMember() && GreetingDuty(_duty)!=null) SendCommand("/p " + msg);
            }
            ObserveDeathGreeting();
            _storyRecap.Update();
        }
        catch (Exception e) { _pending = null; Service.Logger.Error(e, "Fantasia update"); }
    }
    // DutyStarted is raised when the starting barrier opens. Arm earlier, after
    // the actual duty ID and bound-duty state are known, but never on mid-duty reload.
    private void TryArmEntryGreeting()
    {
        if(!_config.Greetings||_sentStart||!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||
            Service.DutyState.IsDutyStarted||Service.ObjectTable.LocalPlayer==null||
            Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.BetweenAreas51])return;
        if(!Service.Condition[ConditionFlag.BoundByDuty]&&!Service.Condition[ConditionFlag.BoundByDuty56]&&!Service.Condition[ConditionFlag.BoundByDuty95])return;
        var id=Service.DutyState.ContentFinderCondition.RowId;
        if(id==0||GreetingDuty(id)==null)return;
        _duty=id;_sentStart=true;_sentEnd=false;
        Schedule(EntryGreeting(id),_config.StartDelay,true);
    }
    internal static unsafe bool MovementInput()
    {
        var ui=UIInputData.Instance();
        if(ui==null)return false;
        // Native configured movement bindings, not fixed WASD; the axes are the movement stick.
        return Math.Abs(ui->GetAxisInput(3))>20||Math.Abs(ui->GetAxisInput(4))>20||
            ui->IsInputIdDown(InputId.MOVE_FORE)||ui->IsInputIdDown(InputId.MOVE_BACK)||
            ui->IsInputIdDown(InputId.MOVE_LEFT)||ui->IsInputIdDown(InputId.MOVE_RIGHT)||
            ui->IsInputIdDown(InputId.MOVE_STRIFE_L)||ui->IsInputIdDown(InputId.MOVE_STRIFE_R);
    }
    private static ContentFinderCondition? GreetingDuty(uint id)
    {
        if(id==0||!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP)return null;
        var row=Service.LuminaGameData.GetExcelSheet<ContentFinderCondition>()?.GetRowOrDefault(id);
        if(row is not {} duty||duty.TerritoryType.RowId!=Service.ClientState.TerritoryType||
            !FantasiaGreetingPolicy.PartyPve(duty.ContentType.RowId,duty.PvP,duty.ContentLinkType))return null;
        return duty;
    }
    private static bool HasHumanPartyMember()
    {
        var own=Service.PlayerState.ContentId;
        if(own==0||Service.PartyList.Length<=1)return false;
        foreach(var member in Service.PartyList)
            if(member!=null&&FantasiaGreetingPolicy.OtherHuman(own,member.ContentId))return true;
        return false;
    }
    private string EntryGreeting(uint id)
    {
        bool? completed=null;
        if(_config.FirstTimeGreeting&&GreetingDuty(id) is {} duty&&duty.Content.RowId!=0)
            completed=UIState.IsInstanceContentCompleted(duty.Content.RowId);
        return FantasiaGreetingPolicy.EntryText(_config.FirstTimeGreeting,completed,_config.Start,_config.FirstTimeStart);
    }
    private static bool GreetingChatBlocked() =>
        Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51] ||
        Service.Condition[ConditionFlag.WatchingCutscene] || Service.Condition[ConditionFlag.WatchingCutscene78] ||
        Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Service.Condition[ConditionFlag.OccupiedInEvent] ||
        !HasHumanPartyMember();
    private static bool GreetingBlocked() =>
        GreetingChatBlocked() || Service.Condition[ConditionFlag.Unconscious];
    private void ObserveDeathGreeting()
    {
        if(!_config.Greetings||!_config.DeathGreeting||!FantasiaLogic.SafeGreeting(_config.DeathMessage))
        {
            _deathGreeting.Observe(false,false);
            return;
        }
        var player=Service.ObjectTable.LocalPlayer;
        bool eligible=
            !_sentEnd&&Service.DutyState.IsDutyStarted&&player!=null&&
            GreetingDuty(Service.DutyState.ContentFinderCondition.RowId)!=null&&!GreetingChatBlocked();
        bool dead=player!=null&&(player.IsDead||(player.MaxHp>0&&player.CurrentHp==0)||Service.Condition[ConditionFlag.Unconscious]);
        if(_deathGreeting.Observe(eligible,dead))SendCommand("/p "+_config.DeathMessage.Trim());
    }
    internal static unsafe void SendCommand(string command)
    {
        if (!Service.PlayerState.IsLoaded || UIModule.Instance() == null) return;
        using var text = new Utf8String(command);
        UIModule.Instance()->ProcessChatBoxEntry(&text, 0, false);
    }
    private void ToggleNavigationWindow()
    {
        if(!_config.Navigation){_config.Navigation=true;_config.NavigationWindowOpen=true;}
        else _config.NavigationWindowOpen=!_config.NavigationWindowOpen;
        Save();
    }
    private void DrawNavigationWindow()
    {
        if(!_config.Navigation||!_config.NavigationWindowOpen||Service.GameGui.GameUiHidden||
            Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||Service.Condition[ConditionFlag.OccupiedInCutSceneEvent])return;
        ImGui.SetNextWindowSize(new Vector2(440,500),ImGuiCond.FirstUseEver);
        bool open=_config.NavigationWindowOpen;
        if(ImGui.Begin("Fantasia 探索ナビ###FantasiaNavigation",ref open))_guide.DrawNavigation();
        ImGui.End();
        if(open!=_config.NavigationWindowOpen){_config.NavigationWindowOpen=open;Save();}
    }
    private void Draw()
    {
        // While loading only the explicitly enabled, confirmed-duty memo may bypass UI hiding.
        if(_dutyGuide.WantsLoadingMemo){_dutyGuide.Draw();return;}
        if(!_open){_guidePreview=0;_dutyGuide.StopPreview(PreviewOrigin.Settings);_bmrSetup.CloseTab();}
        _dutyGuide.Draw(_guidePreview,_nativeFinder.SuppressOverlay,_nativeFinder.SuppressOverlay&&_nativeFinder.IsOpen);
        DrawCombatHud();
        _crossbars.Draw();
        _combatLog.DrawWindow();
        DrawNavigationWindow();
        _guide.DrawBookmarkEditor();
        if (!_open) return;
        ImGui.SetNextWindowSize(new Vector2(640, 470), ImGuiCond.FirstUseEver);
        bool guideTabDrawn=false;
        if (ImGui.Begin("Fantasia###FantasiaMain", ref _open))
        {
            ImGui.TextDisabled("FINAL FANTASY XIV  /  QUALITY OF LIFE");
            if(_settingsWarning.Length>0)ImGui.TextWrapped(_settingsWarning);
            ImGui.Separator();
            if (ImGui.BeginTabBar("FantasiaTabs"))
            {
                if (ImGui.BeginTabItem("攻略"))
                {
                    guideTabDrawn=true;
                    var dirty = ImGui.Checkbox("日本語ギミック通知", ref _config.Hints);
                    _bmrSetup.Draw();
                    dirty |= ImGui.Checkbox("突入時の攻略メモ（CF選択時は手動）",ref _config.FinderGuide);
                    dirty |= ImGui.Checkbox("CF攻略メモをネイティブUIで表示",ref _config.FinderNativeWindow);
                    if(ImGui.SmallButton(_nativeFinder.IsOpen?"ネイティブ攻略メモを閉じる":"ネイティブ攻略メモを開く"))_nativeFinder.Toggle();
                    ImGui.TextDisabled(_nativeFinder.Status+" /fantasia cf");
                    dirty |= ImGui.Checkbox("突入ロード中もCFメモを表示",ref _config.FinderLoadingMemo);
                    dirty |= ImGui.Checkbox("自分の初回攻撃で突入後メモを閉じる",ref _config.FinderCloseOnAttack);
                    dirty |= ImGui.SliderInt("突入後のCFメモ表示秒数（0でオフ）",ref _config.FinderEntrySeconds,0,60);
                    dirty |= ImGui.Checkbox("進行連動ガイド（道中・ボス）",ref _config.FollowDutyGuide);
                    dirty |= ImGui.SliderInt("通知の横位置 (%)", ref _config.HintX, 0, 100);
                    dirty |= ImGui.SliderInt("通知の縦位置 (%)", ref _config.HintY, 0, 85);
                    if(ImGui.BeginCombo("通知の文字サイズ",$"{_config.NotificationSize}px"))
                    {
                        foreach(var size in FantasiaHud.NotificationSizes)
                            if(ImGui.Selectable($"{size}px",_config.NotificationSize==size)){_config.NotificationSize=size;dirty=true;}
                        ImGui.EndCombo();
                    }
                    dirty |= EditColor("危険・回避通知の色",ref _config.NotificationWarningColor);
                    dirty |= EditColor("全体攻撃通知の色",ref _config.NotificationRaidwideColor);
                    dirty |= EditColor("通常通知の色",ref _config.NotificationNormalColor);
                    dirty |= ImGui.SliderInt("通知の背景濃度 (%)",ref _config.NotificationBackground,0,100);
                    if(ImGui.Button("通知表示を初期化")){_config.NotificationSize=24;_config.NotificationWarningColor=0xFF9CC8FF;_config.NotificationRaidwideColor=0xFFD0E4FF;_config.NotificationNormalColor=0xFFF5F5F5;_config.NotificationBackground=0;dirty=true;}
                    ImGui.SameLine();
                    ImGui.BeginDisabled(!_dutyGuide.PreviewSafe);
                    if(ImGui.Button(_dutyGuide.Preview.Clip!=null&&_dutyGuide.Preview.Origin==PreviewOrigin.Settings?"通知プレビューを閉じる":"戦闘通知の再生"))
                    {
                        if(_dutyGuide.Preview.Clip!=null&&_dutyGuide.Preview.Origin==PreviewOrigin.Settings)_dutyGuide.StopPreview(PreviewOrigin.Settings);
                        else _dutyGuide.StartDefaultPreview();
                    }
                    ImGui.EndDisabled();
                    ImGui.Separator();
                    dirty |= ImGui.SliderInt("CFメモの横位置 (%)", ref _config.FinderX, 0, 85);
                    dirty |= ImGui.SliderInt("CFメモの縦位置 (%)", ref _config.FinderY, 0, 85);
                    dirty |= ImGui.SliderInt("CFメモの背景濃度 (%)", ref _config.FinderBackground, 0, 100);
                    dirty |= ImGui.SliderInt("CFメモの1ボスあたりの項目数",ref _config.FinderMemoLines,3,10);
                    ImGui.TextDisabled("CFメモの続き：ページボタン・ホイール /fantasia memo next・memo prev");
                    if (ImGui.Button(_guidePreview==1?"CFプレビューを閉じる":"CFメモをプレビュー")) _guidePreview=_guidePreview==1?0:1;
                    dirty |= ImGui.SliderInt("進行メモの横位置 (%)", ref _config.GuideX, 0, 85);
                    dirty |= ImGui.SliderInt("進行メモの縦位置 (%)", ref _config.GuideY, 0, 85);
                    dirty |= ImGui.SliderInt("進行メモの背景濃度 (%)", ref _config.GuideBackground, 0, 100);
                    dirty |= ImGui.SliderInt("進行メモの項目数",ref _config.GuideMemoLines,3,12);
                    if (ImGui.Button(_guidePreview==2?"進行プレビューを閉じる":"進行メモをプレビュー")) _guidePreview=_guidePreview==2?0:2;
                    if (ImGui.Button("HUD位置を初期化")) { _config.HintX=50; _config.HintY=22; _config.GuideX=3; _config.GuideY=29; _config.FinderX=62; _config.FinderY=15; _config.FinderBackground=92; _config.GuideBackground=0; dirty=true; }
                    _dutyGuide.DrawSettingsPreview();
                    ImGui.Separator();
                    dirty |= ImGui.Checkbox("方向・行動アイコン", ref _config.Icons);
                    dirty |= ImGui.Checkbox("新しい指示でSEを鳴らす", ref _config.Sound);
                    dirty |= ImGui.SliderInt("SE音量", ref _config.Volume, 0, 100);
                    dirty |= ImGui.Checkbox("全体攻撃のヒント", ref _config.ShowGlobalHints);
                    dirty |= ImGui.Checkbox("その他の技のヒント", ref _config.ShowMechanicHints);
                    ImGui.TextWrapped("実戦のギミック通知はBMRのみ。再生は独立した表示例で、実際の戦闘判定・攻撃順ではありません。");
                    ImGui.TextWrapped("メモの位置・濃度はプレビューしながら調整できます。設定を閉じるとプレビューが終了します。");
                    if (ImGui.Button("SEテスト")) PlayCue("散開");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("装備"))
                {
                    if (ImGui.Checkbox("装備ナビ", ref _config.Gear)) Save();
                    if (_config.Gear) _guide.DrawGear();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("探索"))
                {
                    if (ImGui.Checkbox("探索ナビ", ref _config.Navigation)) Save();
                    if (_config.Navigation)
                    {
                        ImGui.TextWrapped("移動エンジン："+_currentMove.EngineLabel);
                        if(ImGui.Button(_partyFollow.Active?"パーティ追従を解除":"ターゲットしたパーティメンバーに追従"))_partyFollow.Toggle();
                        ImGui.TextWrapped(_partyFollow.Status+" /fantasia follow");
                        ImGui.TextDisabled("戦闘外・同一エリアのみ。発動時の距離を保つ地上経路。手動移動で解除。");
                        ImGui.TextWrapped(_coordinates.Status);
                        ImGui.BeginDisabled(_coordinates.Downloading);
                        if(ImGui.SmallButton(_coordinates.Ready?"Questionable座標データを再取得":"Questionable座標データを取得（GitHub）"))_coordinates.Download();
                        ImGui.EndDisabled();
                        ImGui.TextDisabled("外部のAGPL-3.0ソースを本人端末に取得。ゲームのクエスト段階と照合して使用。");
                        ImGui.BeginDisabled(_currentMove.Busy);
                        var changed=ImGui.Checkbox("MappingTheRealm 2.0を優先（未導入時はvnavmesh）",ref _config.PreferRealm);
                        ImGui.EndDisabled();
                        changed|=ImGui.Checkbox("マウント可能なら自動騎乗",ref _config.AutoMount);
                        changed|=ImGui.Checkbox("徒歩移動時はスプリントを自動使用（リキャスト毎）",ref _config.AutoSprint);
                        changed|=ImGui.Checkbox("戦闘状態になってもフィールド移動を継続",ref _config.ContinueInCombat);
                        changed|=ImGui.Checkbox("旗へ移動するとき時短テレポート（ギル消費あり）",ref _config.AutoTeleport);
                        changed|=ImGui.SliderInt(_currentMove.UsingRealm?"移動1回の上限ギル":"1回のテレポ上限ギル",ref _config.TeleportMaxGil,0,99999);
                        ImGui.TextWrapped(_currentMove.UsingRealm?"MTRが複数エリア・移動手段を比較します。上限は1回の移動全体のギル予算として扱います。":"vnavmesh：解放済み・同一目的地地図・上限内のテレポを比較します。");
                        changed|=ImGui.Checkbox("飛行可能なら飛行を優先",ref _config.AutoFly);
                        changed|=ImGui.Checkbox("到着時にマウントから降りる",ref _config.AutoDismount);
                        changed|=ImGui.Checkbox("クエスト・風脈到着後に自動インタラクト",ref _config.AutoInteract);
                        ImGui.TextDisabled("指定した対象のみ。会話・選択肢・報酬は手動。");
                        changed|=ImGui.Checkbox("到着時に通知音",ref _config.ArrivalSound);
                        changed|=ImGui.SliderInt("到着通知音の音量",ref _config.ArrivalVolume,0,100);
                        if(ImGui.SmallButton("到着音テスト"))PlayCue("移動到着",_config.ArrivalVolume);
                        if(changed){_currentMove.PreferRealm=_config.PreferRealm;_currentMove.AutoMount=_config.AutoMount;_currentMove.AutoSprint=_config.AutoSprint;_currentMove.AutoDismount=_config.AutoDismount;_currentMove.AutoInteract=_config.AutoInteract;_currentMove.ContinueInCombat=_config.ContinueInCombat;_currentMove.PreferFlight=_config.AutoFly;_currentMove.AutoTeleport=_config.AutoTeleport;_currentMove.TeleportMaxGil=_config.TeleportMaxGil;Save();}
                        ImGui.Separator();
                        if(ImGui.Checkbox("新規受注クエストを自動追跡（questflag）",ref _config.AutoTrackNewQuest))Save();
                        ImGui.TextDisabled("受注時に追跡対象を更新。手動設定・解除も可能です。");
                        if(ImGui.Checkbox("風脈：未訪問・到達未確認エリアも表示",ref _config.ShowUnvisitedWindAreas))Save();
                        ImGui.TextDisabled("既定は現在地・発見済み地図・解放済みエーテライト・風脈取得済みのエリアのみ。");
                        if(ImGui.Button(_config.NavigationWindowOpen?"探索ナビを閉じる":"探索ナビを別ウィンドウで開く"))ToggleNavigationWindow();
                        ImGui.TextWrapped("風脈・進行中クエスト・自動進行・未解放IDは独立ウィンドウで操作できます。 /fantasia nav でも開閉できます。");
                        if(ImGui.Button(_nativeQuests.IsOpen?"ネイティブ探索ナビを閉じる":"ネイティブ探索ナビを開く（実験的）"))_nativeQuests.Toggle();
                        ImGui.TextWrapped(_nativeQuests.Status+" /fantasia nativenav でも開閉できます。");
                        if(ImGui.Checkbox("ネイティブUI内でLB/RBを専有",ref _config.NativeExclusiveBumpers))Save();
                        ImGui.TextDisabled("フォーカス中だけ。オフにするとLB/RBタブ操作を無効にします。");
                        if(!_currentMove.UsingRealm)_navPatch.Draw();
                    }
                    ImGui.EndTabItem();
                }
                if(ImGui.BeginTabItem("ホットバー"))
                {
                    _crossbars.DrawSettings();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("戦闘ログ"))
                {
                    if(_combatLog.DrawSettings())Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("物語"))
                {
                    if(_storyRecap.DrawSettings())Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("挨拶"))
                {
                    var dirty = ImGui.Checkbox("パーティー挨拶を有効にする", ref _config.Greetings);
                    ImGui.TextDisabled("対象：ID・討滅戦・レイドなどのPT向けPvE（PvP・ソロ・NPCのみ除外）");
                    dirty |= ImGui.InputText("開始", ref _config.Start, 100);
                    dirty |= ImGui.Checkbox("自分が初見なら開始挨拶を変更", ref _config.FirstTimeGreeting);
                    if(_config.FirstTimeGreeting)dirty |= ImGui.InputText("初見の開始挨拶", ref _config.FirstTimeStart, 100);
                    dirty |= ImGui.SliderInt("初回移動入力から (秒)", ref _config.StartDelay, 0, 15);
                    dirty |= ImGui.InputText("終了", ref _config.End, 100);
                    dirty |= ImGui.SliderInt("終了から (秒)", ref _config.EndDelay, 0, 15);
                    dirty |= ImGui.Checkbox("戦闘不能時に謝罪する（1コンテンツにつき1回）", ref _config.DeathGreeting);
                    if(_config.DeathGreeting)dirty |= ImGui.InputText("戦闘不能", ref _config.DeathMessage, 100);
                    ImGui.TextWrapped("開始はムービー終了後、移動キー・スティックを操作してから指定秒数後（開始バリア内でも可能）。終了もムービーが終わってから送信します。退出・切断・別コンテンツへの移動で取り消します。");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        ImGui.End();
        if(!_open)_guidePreview=0;
        if(!guideTabDrawn||!_open){_dutyGuide.StopPreview(PreviewOrigin.Settings);_bmrSetup.CloseTab();}
    }
    private static bool EditColor(string label,ref uint rgba)
    {
        var rgb=new Vector3((rgba&255)/255f,((rgba>>8)&255)/255f,((rgba>>16)&255)/255f);
        if(!ImGui.ColorEdit3(label,ref rgb))return false;
        static uint Byte(float x)=>(uint)Math.Clamp((int)MathF.Round(x*255),0,255);
        rgba=0xFF000000u|Byte(rgb.X)|(Byte(rgb.Y)<<8)|(Byte(rgb.Z)<<16);
        return true;
    }
    private void DrawCombatHud()
    {
        if (!Service.PlayerState.IsLoaded || Service.ClientState.IsPvP || Service.GameGui.GameUiHidden ||
            Service.Condition[ConditionFlag.WatchingCutscene] || Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] ||
            Service.Condition[ConditionFlag.WatchingCutscene78] || Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51])
        {
            _previous.Clear();
            return;
        }
        try
        {
            // Explicitly marked, silent preview, only while safely out of
            // combat; never feed preview categories into the live SE state.
            if(_dutyGuide.PreviewRows() is {} preview)
            {
                _previous.Clear();_hud.Combat(preview);return;
            }
            if (!_config.Hints) { _previous.Clear(); return; }
            var rows=_dutyGuide.CombatRows;
            _present.Clear();
            foreach(var row in rows)
                if(row.Cue.Length>0 && _present.Add(row.Cue) && !_previous.Contains(row.Cue) && _config.Sound && Environment.TickCount64-_lastSound>900)
                {
                    _lastSound=Environment.TickCount64;PlayCue(row.Cue);
                }
            _hud.Combat(rows);
            _previous.Clear();_previous.UnionWith(_present);
        }
        catch (Exception e)
        {
            if (Environment.TickCount64-_lastHudError>10000) { _lastHudError=Environment.TickCount64; Service.Logger.Error(e,"Fantasia combat HUD"); }
        }
    }
    [DllImport("winmm.dll", CharSet=CharSet.Unicode)] private static extern bool PlaySoundW(string? name, nint module, uint flags);
    private void PlayArrival()
    {
        if(_config.ArrivalSound)PlayCue("移動到着",_config.ArrivalVolume);
    }
    private void PlayCue(string cue,int? overrideVolume=null)
    {
        int volume=Math.Clamp(overrideVolume??_config.Volume,0,100);
        if (!OperatingSystem.IsWindows() || volume <= 0) return;
        try
        {
            bool arrival=cue=="移動到着";
            int rate=22050, count=arrival?6615:2205;
            string variant=arrival?"arrival":cue=="全体攻撃"?"1":"0";
            var path=Path.Combine(_pi.ConfigDirectory.FullName, $"cue-{volume}-{variant}.wav");
            if (!File.Exists(path))
            {
                using var f=new BinaryWriter(File.Create(path));
                f.Write(Encoding.ASCII.GetBytes("RIFF")); f.Write(36+count*2); f.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); f.Write(16);
                f.Write((short)1); f.Write((short)1); f.Write(rate); f.Write(rate*2); f.Write((short)2); f.Write((short)16);
                f.Write(Encoding.ASCII.GetBytes("data")); f.Write(count*2);
                double hz=cue=="全体攻撃"?550:900;
                for(int i=0;i<count;i++)
                {
                    double t=(double)i/rate;
                    double local=arrival&&t>=.13?t-.13:t;
                    double freq=arrival?(t>=.13?1260:840):hz;
                    double envelope=Math.Min(1,local/.005)*Math.Exp(-local*(arrival?22:45));
                    double sample=Math.Sin(2*Math.PI*freq*local)*envelope;
                    f.Write((short)(sample*20000*volume/100));
                }
            }
            PlaySoundW(path,0,0x00020003);
        }
        catch (Exception e) { Service.Logger.Debug(e, "Fantasia cue"); }
    }
    internal async ValueTask DisposeNativeAsync()
    {
        try{await _nativeFinder.DisposeAsync();}
        finally{try{await _nativeQuests.DisposeAsync();}finally{await _nativeRuntime.DisposeAsync();}}
    }
    public void Dispose()
    {
        _disposed = true; _pending = null;
        _nativeQuests.StopRequests();
        _nativeFinder.StopRequests();
        _pi.UiBuilder.DisableUserUiHide=false;
        _pi.UiBuilder.Draw -= Draw;
        Service.Condition.ConditionChange -= StoryConditionChanged;
        Service.Framework.Update -= Update;
        Service.DutyState.DutyStarted -= DutyStarted;
        Service.DutyState.DutyCompleted -= DutyCompleted;
        Service.ClientState.TerritoryChanged -= TerritoryChanged;
        Service.CommandManager.RemoveHandler("/fantasia");
        _dutyGuide.ObserveCombatLog(null);
        _combatLog.Dispose();
        _storyRecap.Dispose();
        _bmrSetup.Dispose();
        _dutyGuide.Dispose();
        _hud.Dispose();
        _partyFollow.Dispose();
        _questionable.Dispose();
        _currentMove.Arrived -= PlayArrival;
        _currentMove.Dispose();
        _coordinates.Dispose();
        if (OperatingSystem.IsWindows()) PlaySoundW(null,0,0);
        Current = null;
    }
}

