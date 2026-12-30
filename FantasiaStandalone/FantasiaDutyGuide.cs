using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.DutyState;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using GameAction= Lumina.Excel.Sheets.Action;
using GameContentsFinder=FFXIVClientStructs.FFXIV.Client.Game.UI.ContentsFinder;

namespace Fantasia;

internal sealed class FantasiaDutyGuide: IDisposable
{
    private readonly FantasiaOptions _options;
    private readonly FantasiaHud _hud;
    private readonly DutyGuideCatalog _catalog=new();
    private readonly BmrHintSession _combat=new(()=>new BmrDalamudReader());
    private readonly Lazy<BattleHintPreviewCatalog> _previewCatalog=new(BattleHintPreviewCatalog.Load);
    internal BattleHintPreviewPlayer Preview {get;}=new();
    private string _previewMessage="";
    internal bool PreviewSafe=>NativeFinderSafe&&!Service.Condition[ConditionFlag.InCombat]&&Service.ObjectTable.LocalPlayer is {IsDead:false};
    internal void StopPreview(PreviewOrigin owner)=>Preview.Stop(owner);
    internal bool StartPreview(uint duty,string module,int variant,string title,PreviewOrigin owner)
    {
        if(!PreviewSafe)return false;
        var stage=_catalog.Bosses(duty).Concat(_catalog.Trash(duty)).FirstOrDefault(s=>s.Module==module&&s.Variant==variant);
        if(stage==null)return false;
        var clip=_previewCatalog.Value.Build(stage,title,ActionName);
        bool result=Preview.Start(clip,owner,Environment.TickCount64,PreviewSafe);
        _previewMessage=result?"":"この戦闘には通知の表示例がありません。";
        return result;
    }
    internal void StartDefaultPreview()
    {
        uint duty=_searchDuty!=0?_searchDuty:_lastFinderDuty!=0?_lastFinderDuty:39u;
        var stage=_catalog.Bosses(duty).FirstOrDefault();
        if(stage!=null){_searchDuty=duty;StartPreview(duty,stage.Module,stage.Variant,ActorName(stage),PreviewOrigin.Settings);}
    }
    internal IReadOnlyList<FantasiaHudLine>? PreviewRows()
    {
        if(!PreviewSafe){Preview.Stop();return null;}
        return Preview.Clip!=null?Preview.Rows(_options.ShowGlobalHints,_options.ShowMechanicHints):null;
    }
    private readonly DutyGuideProgress _progress=new();
    private readonly DutyEntryMemo _entryMemo=new();
    private readonly EntryAttackObserver _entryAttack=new();
    internal bool ObserveCombatLog(FantasiaCombatLog? log)=>_entryAttack.ObserveCombatLog(log);
    private uint _attackDuty;
    private DutyMemoView _memoView;
    private readonly Dictionary<uint,string> _dutyNames=[];
    private readonly Dictionary<uint,string> _actionNames=[];
    private readonly Dictionary<uint,string> _actorNames=[];
    private readonly DutyEncounterTracker _tracker;
    private long _nextScan;
    private uint _cfc,_zone;
    private bool _dutyCompleted;
    private int _manual=-1;
    private long _lastLog;
    private string _search="";
    private uint _searchDuty, _lastFinderDuty;
    internal FantasiaDutyGuide(FantasiaOptions options,FantasiaHud hud)
    {
        _options=options;_hud=hud;_tracker=new(_progress);
        Service.DutyState.DutyStarted+=OnStart;
        Service.DutyState.DutyWiped+=OnWipe;
        Service.DutyState.DutyCompleted+=OnComplete;
    }
    private void Reset(uint cfc)
    {
        _cfc=cfc;_dutyCompleted=false;_progress.Enter(cfc,_catalog.Bosses(cfc).Count);
        _manual=-1;_tracker.Clear();_combat.Reset();Preview.Stop();_nextScan=0;
    }
    private void OnStart(IDutyStateEventArgs _)=>Reset(Service.DutyState.ContentFinderCondition.RowId);
    private void OnWipe(IDutyStateEventArgs _)
    {
        _progress.Wipe();_tracker.Clear();_combat.Wipe();Preview.Stop();
    }
    private void OnComplete(IDutyStateEventArgs _){_dutyCompleted=true;_progress.Finish();_tracker.Clear();_combat.Reset();Preview.Stop();}
    private string DutyName(uint cfc)
    {
        if(!_dutyNames.TryGetValue(cfc,out var name))
        {
            name=Service.LuminaGameData.GetExcelSheet<ContentFinderCondition>(Lumina.Data.Language.Japanese)?.GetRowOrDefault(cfc)?.Name.ToString()??$"コンテンツ {cfc}";
            _dutyNames[cfc]=name;
        }
        return name;
    }
    private string ActorName(DutyGuideStage stage)
    {
        string name;
        if(stage.NameId==0)name="ボス";
        else if(!_actorNames.TryGetValue(stage.NameId,out name!))
        {
            name=Service.LuminaGameData.GetExcelSheet<BNpcName>(Lumina.Data.Language.Japanese)?.GetRowOrDefault(stage.NameId)?.Singular.ToString()??"ボス";
            _actorNames[stage.NameId]=name;
        }
        if(stage.Variant>0)name+=$" ({stage.Variant}戦目)";
        else if(stage.Module.EndsWith("MadisonSecond",StringComparison.Ordinal))name+=" (再戦)";
        return name;
    }
    private string ActionName(uint id)
    {
        if(!_actionNames.TryGetValue(id,out var name))
        {
            name=Service.LuminaGameData.GetExcelSheet<GameAction>(Lumina.Data.Language.Japanese)?.GetRowOrDefault(id)?.Name.ToString()??"";
            _actionNames[id]=name;
        }
        return name;
    }
    internal int GuideDataRevision=>0; // embedded static catalog, no runtime imports
    internal IReadOnlyList<FantasiaHudLine> CombatRows=>_combat.Rows(_options.ShowGlobalHints,_options.ShowMechanicHints);
    internal unsafe void UpdateProgress()
    {
        uint cfc=Service.DutyState.ContentFinderCondition.RowId,zone=Service.ClientState.TerritoryType;
        if(_catalog.IsLoaded)UpdateEntryMemo(cfc);
        if(cfc!=_cfc||zone!=_zone){_zone=zone;Reset(cfc);}
        long now=Environment.TickCount64;
        Preview.Tick(now,PreviewSafe);
        // BMR alone determines mechanics. For zone/cutscene/death/outside combat,
        // clear old snapshots immediately, even before the next poll interval.
        bool canRead=cfc!=0&&zone!=0&&!_dutyCompleted&&Service.PlayerState.IsLoaded&&!Service.ClientState.IsPvP&&
            !IsLoading()&&!IsCutscene()&&Service.ObjectTable.LocalPlayer is {IsDead:false};
        if(!canRead)
        {
            if(cfc==0&&Service.PlayerState.IsLoaded&&!IsLoading()&&!IsCutscene()&&!Service.ClientState.IsPvP)
                _combat.Update(now,zone,0,_options.Hints,false,"");
            else _combat.Suspend();
            _tracker.Clear();_nextScan=0;return;
        }
        var player=Service.ObjectTable.LocalPlayer!;
        bool fighting=Service.Condition[ConditionFlag.InCombat];
        _combat.Update(now,zone,cfc,_options.Hints,fighting,player.Name.ToString());
        // This is solely static CF chapter selection; no live casts/statuses/tethers,
        // no geometry-derived advice, no second combat engine.
        if(!_options.FollowDutyGuide||!_catalog.IsLoaded||!_catalog.Has(cfc)){_tracker.Clear();return;}
        if(now<_nextScan)return;
        _nextScan=now+100;
        List<EncounterActor> actors=[];
        foreach(var obj in Service.ObjectTable)
        {
            if(obj is not IBattleNpc npc||Vector3.DistanceSquared(obj.Position,player.Position)>80f*80f)continue;
            var flags=npc.StatusFlags;
            actors.Add(new(npc.GameObjectId,npc.BaseId,npc.NameId,npc.Position.X,(flags&StatusFlags.Hostile)!=0,
                (flags&StatusFlags.InCombat)!=0,npc.IsDead||(npc.MaxHp>0&&npc.CurrentHp==0)));
        }
        _tracker.Update(_catalog.Bosses(cfc),_catalog.Trash(cfc),actors);
    }
    private static bool IsLoading()=>Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.BetweenAreas51];
    private static bool IsCutscene()=>Service.Condition[ConditionFlag.WatchingCutscene]||
        Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||Service.Condition[ConditionFlag.WatchingCutscene78];
    internal bool WantsLoadingMemo=>_options.FinderGuide&&_options.FinderLoadingMemo&&_memoView.LoadingDuty!=0&&IsLoading()&&!IsCutscene()&&!Service.ClientState.IsPvP;
    private unsafe void UpdateEntryMemo(uint cfc)
    {
        if(!_options.FinderGuide||Service.ClientState.IsPvP){_entryMemo.Reset();_entryAttack.Disarm();_attackDuty=0;_memoView=default;return;}
        bool loading=IsLoading();
        var finder=GameContentsFinder.Instance();
        uint match=0;int token=0;bool roulette=false;
        DutyMemoQueueState queue=DutyMemoQueueState.None;
        if(finder!=null)
        {
            var info=finder->QueueInfo;
            queue=(DutyMemoQueueState)(byte)info.QueueState;
            token=info.QueueReadyTimestamp;
            roulette=info.QueuedContentRouletteId!=0||info.PoppedQueueEntry.ContentType==ContentsType.Roulette;
            if((queue is DutyMemoQueueState.Ready or DutyMemoQueueState.Accepted)&&info.PoppedQueueEntry.ContentType==ContentsType.Regular)
                match=info.PoppedQueueEntry.Id;
        }
        bool bound=Service.Condition[ConditionFlag.BoundByDuty]||Service.Condition[ConditionFlag.BoundByDuty56]||
            Service.Condition[ConditionFlag.BoundByDuty95]||Service.DutyState.IsDutyStarted;
        uint actual=bound||loading?cfc:0;
        bool readable=Service.PlayerState.IsLoaded&&bound&&!loading&&!IsCutscene()&&!Service.GameGui.GameUiHidden;
        if(!readable&&!loading&&!bound&&queue==DutyMemoQueueState.None&&!Service.PlayerState.IsLoaded){_entryMemo.Reset();_memoView=default;return;}
        bool attack=false;
        if(actual!=_attackDuty){_entryAttack.Disarm();_attackDuty=actual;}
        if(_options.FinderCloseOnAttack&&readable&&_options.FinderEntrySeconds>0&&Service.ObjectTable.LocalPlayer is {} local)
        {
            // Capture only this player's damage/misses. Party aggro and healing don't dismiss the memo.
            attack=_entryAttack.TakeAttack();
            if(_memoView.EntryDuty!=0||_memoView.LoadingDuty!=0||_memoView.RemainingSeconds>0)_entryAttack.Arm(local.EntityId);
            else _entryAttack.Disarm();
        }
        else _entryAttack.Disarm();
        _memoView=_entryMemo.Update(Environment.TickCount64,queue,token,match,roulette,actual,loading,readable,_options.FinderEntrySeconds,attack);
        if(_memoView.EntryDuty==0)_entryAttack.Disarm();
        if(_memoView.EntryDuty!=0)_lastFinderDuty=_memoView.EntryDuty;
    }
    public void Draw(int preview=0,bool suppressFinder=false,bool nativeOpen=false)
    {
        if(!_catalog.IsLoaded)return;
        try
        {
            // Loading is the sole exception to the ordinary HUD visibility gate.
            // We only draw an already identified duty; nothing is guessed from a roulette ID.
            if(WantsLoadingMemo){DrawFinderMemo(_memoView.LoadingDuty,"突入ロード中",false);return;}
            if(!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||Service.GameGui.GameUiHidden||IsCutscene()||IsLoading())return;
            if(preview==1){DrawFinderMemo(24);return;}
            if(preview==2){DrawGuidePreview();return;}
            if(_options.FinderGuide&&!suppressFinder)
            {
                if(_memoView.EntryDuty!=0&&_options.FinderEntrySeconds>0&&!_progress.Ended)
                {DrawFinderMemo(_memoView.EntryDuty,$"突入直後・残り{_memoView.RemainingSeconds}秒");return;}
                if(_memoView.MatchedDuty!=0){_lastFinderDuty=_memoView.MatchedDuty;DrawFinderMemo(_memoView.MatchedDuty,"突入確認");return;}
                if(_memoView.WaitingForRoulette){DrawRouletteWaiting();return;}
            }
            if(nativeOpen)return;
            if(_options.FollowDutyGuide&&_cfc!=0&&_catalog.Has(_cfc)&&!_progress.Ended)DrawRun();
        }
        catch(Exception e)
        {
            if(Environment.TickCount64-_lastLog>10000){_lastLog=Environment.TickCount64;Service.Logger.Error(e,"Fantasia duty guide");}
        }
    }
    internal bool NativeFinderSafe=>Service.PlayerState.IsLoaded&&!Service.ClientState.IsPvP&&!Service.GameGui.GameUiHidden&&!IsCutscene()&&!IsLoading();
    internal NativeFinderContext? CurrentNativeFinder()
    {
        if(!_catalog.IsLoaded||!_options.FinderGuide||!NativeFinderSafe)return null;
        if(_memoView.EntryDuty!=0&&_options.FinderEntrySeconds>0&&!_progress.Ended)
            return new(_memoView.EntryDuty,NativeFinderPhase.Entry,_memoView.RemainingSeconds);
        if(_memoView.MatchedDuty!=0){_lastFinderDuty=_memoView.MatchedDuty;return new(_memoView.MatchedDuty,NativeFinderPhase.Matched);}
        if(_memoView.WaitingForRoulette)return new(0,NativeFinderPhase.Waiting);
        return null;
    }
    internal NativeFinderContext ManualNativeFinder()
        =>CurrentNativeFinder()??SelectedFinder()??new(_cfc!=0?_cfc:_lastFinderDuty,NativeFinderPhase.Manual);
    internal unsafe NativeFinderContext? SelectedFinder()
    {
        var addon=(AtkUnitBase*)Service.GameGui.GetAddonByName("ContentsFinder").Address;
        if(addon==null||!addon->IsVisible)return null;
        var agent=AgentContentsFinder.Instance();
        if(agent==null||agent->SelectedDuty.Id==0)return null;
        if(agent->SelectedDuty.ContentType==ContentsType.Roulette&&_cfc==0)return new(0,NativeFinderPhase.Waiting);
        if(agent->SelectedDuty.ContentType!=ContentsType.Regular)return null;
        _lastFinderDuty=agent->SelectedDuty.Id;
        return new(_lastFinderDuty,NativeFinderPhase.Browse);
    }
    internal NativeFinderDocument BuildNativeFinder(NativeFinderContext context)
    {
        if(context.Duty==0)
            return new(0,context.Phase==NativeFinderPhase.Waiting?"コンテンツルーレット":"コンテンツ未選択",
                [new("攻略メモ","", [new(context.Phase==NativeFinderPhase.Waiting?"行き先が確定すると攻略メモを表示します。":"CFでコンテンツを選択してください。")])]);
        uint duty=context.Duty;
        var stages=new List<NativeFinderStage>();
        var bosses=_catalog.Bosses(duty);
        for(int i=0;i<bosses.Count;i++)
        {
            var road=_catalog.Route(duty).Where(x=>x.Before==i+1).Select(x=>new NativeFinderLine(x.Text,true)).ToList();
            if(road.Count>0)stages.Add(new($"道中・第{i+1}戦まで","道中",road));
            stages.Add(new($"{i+1}. {ActorName(bosses[i])}","ボス",NativeLines(bosses[i]),bosses[i].Module,bosses[i].Variant));
        }
        foreach(var trash in _catalog.Trash(duty))
            if(trash.Cards.Length>0||trash.Notes.Length>0||trash.Critical.Length>0)
                stages.Add(new("特殊敵："+ActorName(trash),"道中の特殊敵",NativeLines(trash),trash.Module,trash.Variant));
        if(stages.Count==0)stages.Add(new("攻略データ未登録","",[new("このコンテンツの攻略データはまだありません。")]));
        return new(duty,DutyName(duty),stages);
    }
    private IReadOnlyList<NativeFinderLine> NativeLines(DutyGuideStage stage)
    {
        var lines=DutyGuideMemo.Build(stage,int.MaxValue,ActionName,true).Select(row=>new NativeFinderLine(
            (row.Kind switch {DutyGuideMemoKind.Critical=>"！ ",DutyGuideMemoKind.Status=>"",_=>"・ "})+row.Text,
            row.Kind==DutyGuideMemoKind.Critical)).ToList();
        if(stage.Maturity=="wip")lines.Add(new("元の判定モジュールは検証途上。"));
        return lines;
    }
    private void DrawRouletteWaiting()=>_hud.Finder([new("コンテンツルーレット",FantasiaHudTone.Title),new("行き先が確定した時点で攻略メモを表示します。")]);
    private void DrawFinderMemo(uint duty,string context="",bool interactive=true)
    {
        List<FantasiaHudLine> lines = [new(DutyName(duty), FantasiaHudTone.Title)];
        if(context.Length>0)lines.Add(new(context,FantasiaHudTone.Safe));
        var rows = _catalog.Bosses(duty);
        for(int i=0;i<rows.Count;i++)
        {
            foreach(var note in _catalog.Route(duty)) if(note.Before==i+1)
                lines.Add(new("道中："+note.Text, FantasiaHudTone.Warning));
            lines.Add(new($"{i+1}. {ActorName(rows[i])}", FantasiaHudTone.Title));
            AddCards(lines, rows[i], _options.FinderMemoLines);
        }
        if(rows.Count==0) lines.Add(new("このコンテンツの攻略データはまだありません。"));
        _hud.Finder(lines,duty,interactive);
    }
    private void DrawGuidePreview()
    {
        var rows=_catalog.Bosses(24);
        if(rows.Count==0)return;
        List<FantasiaHudLine> lines=[new("次の戦闘　1/3　"+ActorName(rows[0]),FantasiaHudTone.Title)];
        AddCards(lines,rows[0],_options.GuideMemoLines);
        _hud.Guide(lines);
    }
    public void DrawSettingsPreview()
    {
        ImGui.Text($"登録: ID {_catalog.DungeonCount} / コンテンツ {_catalog.DutyCount} 　追加調査 {_catalog.ReviewedCount}");
        ImGui.TextWrapped("戦闘中の通知は Boss Mod Reborn の判定結果だけを使用します（読み取り専用）。");
        ImGui.TextWrapped(Service.PlayerState.IsLoaded?_combat.Status:"ゲームにログインしてから接続を確認できます。");
        ImGui.TextDisabled("対応するヒントIPCを持つBMRが必要です。未対応でも探索・CF攻略メモは使用できます。");
        if(_cfc!=0 && _catalog.Has(_cfc) && !_progress.Ended)
        {
            var index=_manual>=0?_manual:_progress.Visible;
            var count=_catalog.Bosses(_cfc).Count;
            if(ImGui.SmallButton("前の区間"))_manual=Math.Max(0,index-1);
            ImGui.SameLine(); if(ImGui.SmallButton("次の区間"))_manual=Math.Min(count-1,index+1);
            ImGui.SameLine(); if(ImGui.SmallButton("自動追従に戻す"))_manual=-1;
        }
        DrawReplayControls();
        if(_lastFinderDuty!=0 && ImGui.SmallButton("CFで最後に選択したコンテンツの詳細"))_searchDuty=_lastFinderDuty;
        if(ImGui.InputText("コンテンツ検索（名前またはID）",ref _search,80)){_searchDuty=0;Preview.Stop(PreviewOrigin.Settings);}
        if(!string.IsNullOrWhiteSpace(_search))
        {
            int n=0;
            foreach(var duty in _catalog.Duties)
            {
                var label=DutyName(duty);
                if(!label.Contains(_search,StringComparison.OrdinalIgnoreCase)&&!duty.ToString().Equals(_search.Trim(),StringComparison.Ordinal))continue;
                if(ImGui.Selectable($"{label}##{duty}",_searchDuty==duty)){_searchDuty=duty;Preview.Stop(PreviewOrigin.Settings);}
                if(++n>=20)break;
            }
        }
        if(_searchDuty!=0)DrawPreview(_searchDuty);
    }
    private void DrawPreview(uint duty)
    {
        ImGui.TextColored(new Vector4(.55f,.88f,1,1),DutyName(duty));
        var rows=_catalog.Bosses(duty);
        if(rows.Count==0){ImGui.TextWrapped("このコンテンツの攻略データはまだありません。");return;}
        ImGui.TextDisabled("攻略を必要なところだけ確認できます。自動スキル実行はしません。");
        for(int i=0;i<rows.Count;i++)
        {
            foreach(var note in _catalog.Route(duty))if(note.Before==i+1)
            {
                ImGui.TextColored(new Vector4(1,.76f,.42f,1),$"道中・第{i+1}戦まで");ImGui.TextWrapped(note.Text);
            }
            ImGui.PushID(i);
            if(ImGui.CollapsingHeader($"{i+1}. {ActorName(rows[i])}",i==0?ImGuiTreeNodeFlags.DefaultOpen:0))
            {
                ReplayButton(rows[i]);DrawCards(rows[i]);
            }
            ImGui.PopID();
        }
        foreach(var trash in _catalog.Trash(duty))
        {
            if(trash.Cards.Length==0&&trash.Notes.Length==0)continue;
            if(ImGui.CollapsingHeader("道中の特殊敵: "+ActorName(trash)+"###preview-trash-"+trash.Module))
            {
                ImGui.PushID(trash.Module);ReplayButton(trash);DrawCards(trash);ImGui.PopID();
            }
        }
        if(_catalog.Sources(duty).Count>0 && ImGui.CollapsingHeader("情報源"))
        {
            foreach(var url in _catalog.Sources(duty))ImGui.TextWrapped(url);
        }
    }
    private void ReplayButton(DutyGuideStage stage)
    {
        ImGui.BeginDisabled(!PreviewSafe);
        bool same=Preview.Owns(PreviewOrigin.Settings,PreviewClip.KeyFor(stage));
        if(ImGui.SmallButton(same?"再生を終了":"この戦闘の通知を再生"))
        {
            if(same)Preview.Stop();else StartPreview(stage.Cfc,stage.Module,stage.Variant,ActorName(stage),PreviewOrigin.Settings);
        }
        ImGui.EndDisabled();
    }
    private void DrawReplayControls()
    {
        ImGui.TextColored(new Vector4(.95f,.77f,.42f,1),"戦闘通知の再生");
        ImGui.TextWrapped("戦闘外専用。コンテンツを検索するかCFの攻略メモから戦闘を選びます。合成検証・上流ソース文例・攻略メモ例であり、実際の攻撃順や時刻を再現するものではありません。");
        if(!PreviewSafe){ImGui.TextDisabled("戦闘・ロード・ムービー中は再生できません。");return;}
        if(Preview.Clip is not {} clip)
        {
            if(_previewMessage.Length>0)ImGui.TextWrapped(_previewMessage);
            return;
        }
        if(Preview.Origin==PreviewOrigin.Finder){ImGui.TextDisabled("CF攻略メモから再生中。");return;}
        var now=Environment.TickCount64;
        ImGui.TextUnformatted(clip.Title);
        ImGui.TextWrapped($"{Preview.Current!.EvidenceLabel}　{Preview.Index+1}/{clip.Samples.Count}： {Preview.Current.Label}");
        if(ImGui.SmallButton(Preview.Playing?"一時停止":"再生"))Preview.Toggle(now);
        ImGui.SameLine();if(ImGui.SmallButton("前へ"))Preview.Step(-1,now);
        ImGui.SameLine();if(ImGui.SmallButton("次へ"))Preview.Step(1,now);
        ImGui.SameLine();if(ImGui.SmallButton("先頭"))Preview.Reset(now);
        ImGui.SameLine();if(ImGui.SmallButton("終了")){Preview.Stop();return;}
        int frame=Preview.Index+1;
        if(ImGui.SliderInt("表示例を指定",ref frame,1,clip.Samples.Count))Preview.Seek(frame-1,now);
        int ms=Preview.IntervalMs;
        if(ImGui.SliderInt("例の切替間隔(ms)",ref ms,1000,6000))Preview.SetInterval(ms,now);
        if(Preview.Current.Cues.Count==0)ImGui.TextDisabled("この検証条件ではBMR通知なし。");
    }
    private void DrawRun()
    {
        var rows=_catalog.Bosses(_cfc);
        var index=_manual>=0?_manual:_progress.Visible;
        if(index<0||index>=rows.Count)return;
        var stage=rows[index];
        var inBoss=_manual<0&&_progress.Active==index&&_tracker.Active!=null;
        List<FantasiaHudLine> lines = [
            new($"{(inBoss?"戦闘中":"次の戦闘")}　{index+1}/{rows.Count}　{ActorName(stage)}", FantasiaHudTone.Title)
        ];
        if(!inBoss && _manual<0)
        {
            foreach(var note in _catalog.Route(_cfc)) if(note.Before==index+1)
                lines.Add(new(note.Text, FantasiaHudTone.Warning));
            if(_tracker.TrashStage is {} trash)
            {
                lines.Add(new("特殊な敵： "+ActorName(trash), FantasiaHudTone.Title));
                AddCards(lines,trash,Math.Min(4,_options.GuideMemoLines));
            }
        }
        AddCards(lines,stage,_options.GuideMemoLines);
        _hud.Guide(lines);
    }
    private void AddCards(List<FantasiaHudLine> lines,DutyGuideStage stage,int max)
    {
        foreach(var row in DutyGuideMemo.Build(stage,Math.Clamp(max,3,12),ActionName))
            lines.Add(new((row.Kind switch { DutyGuideMemoKind.Critical=>"！ ", DutyGuideMemoKind.Status=>"", _=>"・" })+row.Text,
                row.Kind==DutyGuideMemoKind.Critical?FantasiaHudTone.Warning:FantasiaHudTone.Normal));
    }
    private void DrawCards(DutyGuideStage stage)
    {
        foreach(var row in DutyGuideMemo.Build(stage,int.MaxValue,ActionName,true))
        {
            if(row.Kind==DutyGuideMemoKind.Critical)ImGui.TextColored(new Vector4(1,.65f,.35f,1),"重要");
            else if(row.Kind==DutyGuideMemoKind.Status){ImGui.TextDisabled(row.Text);continue;}
            else ImGui.Bullet();
            ImGui.SameLine();ImGui.TextWrapped(row.Text);
        }
        if(stage.Maturity=="wip")ImGui.TextDisabled("元の判定モジュールは検証途上。");
    }
    public void Dispose()
    {
        _combat.Reset();Preview.Stop();
        _entryAttack.Dispose();
        Service.DutyState.DutyStarted-=OnStart;
        Service.DutyState.DutyWiped-=OnWipe;
        Service.DutyState.DutyCompleted-=OnComplete;
    }
}

