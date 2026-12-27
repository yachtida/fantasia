using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.DutyState;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using GameAction= Lumina.Excel.Sheets.Action;

namespace BossMod;

internal sealed class FantasiaDutyGuide: IDisposable
{
    private readonly FantasiaOptions _options;
    private readonly BossModuleManager _manager;
    private readonly DutyGuideCatalog _catalog=new();
    private readonly DutyGuideProgress _progress=new();
    private readonly Dictionary<uint,string> _dutyNames=[];
    private readonly Dictionary<uint,string> _actionNames=[];
    private readonly Dictionary<uint,string> _actorNames=[];
    private Actor? _lastActor;
    private BossModule? _active;
    private BossModule? _trash;
    private DutyGuideStage? _trashData;
    private int _observedActorStage=-1;
    private uint _cfc;
    private uint _lastFinderSelection;
    private bool _finderClosed;
    private bool _runClosed;
    private int _manual=-1;
    private long _lastLog;
    private string _search="";
    private uint _searchDuty;
    internal bool OwnsLive=>_options.FollowDutyGuide && _catalog.Has(_manager.WorldState.CurrentCFCID) && !_runClosed;
    internal FantasiaDutyGuide(FantasiaOptions options,BossModuleManager manager)
    {
        _options=options;_manager=manager;
        Service.DutyState.DutyStarted+=OnStart;
        Service.DutyState.DutyWiped+=OnWipe;
        Service.DutyState.DutyCompleted+=OnComplete;
    }
    private void Reset(uint cfc)
    {
        _cfc=cfc;_progress.Enter(cfc,_catalog.Bosses(cfc).Count);
        _manual=-1;_runClosed=false;_lastActor=null;_active=null;_trash=null;_trashData=null;_observedActorStage=-1;
    }
    private void OnStart(IDutyStateEventArgs _)=>Reset(Service.DutyState.ContentFinderCondition.RowId);
    private void OnWipe(IDutyStateEventArgs _)
    {
        _progress.Wipe();_lastActor=null;_active=null;_observedActorStage=-1;
    }
    private void OnComplete(IDutyStateEventArgs _)=>_progress.Finish();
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
    private static int VariantFor(Actor actor,uint cfc)
        => cfc==2 ? (actor.PosRot.X>-10f?1:actor.PosRot.X is >-25f and <-15f?2:3):0;
    private int IndexFor(IReadOnlyList<DutyGuideStage> stages,BossModule? module,Actor actor)
    {
        var full=module?.GetType().FullName;
        for(int i=0;i<stages.Count;i++)
        {
            var s=stages[i];
            if(full!=null&&s.Module==full&&(! (s.Cfc==2 && s.Variant>0) || s.Variant==VariantFor(actor,s.Cfc)))return i;
        }
        // Researched encounters without a BMR module (e.g. two early Toto-Rak bosses).
        if(_lastActor?.InstanceID==actor.InstanceID&&_observedActorStage>=0)return _observedActorStage;
        for(int i=Math.Max(0,_progress.Completed+1);i<stages.Count;i++)
            if(stages[i].IsSynthetic&&stages[i].NameId==actor.NameID)return i;
        return -1;
    }
    private void UpdateProgress()
    {
        uint cfc=_manager.WorldState.CurrentCFCID;
        if(cfc!=_cfc)Reset(cfc);
        if(cfc==0||!_catalog.Has(cfc)||_progress.Ended)return;
        var stages=_catalog.Bosses(cfc);
        // A verified kill or explicitly modeled surrender advances, not disappearance.
        if(_lastActor!=null && _observedActorStage>=0 && _observedActorStage<stages.Count)
        {
            var stage=stages[_observedActorStage];
            bool defeated=_lastActor.IsDead || (_lastActor.HPMP.MaxHP>0 && _lastActor.HPMP.CurHP==0)
                || (stage.Cfc==4&&stage.Module.Contains("CaptainMadison",StringComparison.Ordinal)&&_lastActor.IsAlly);
            if(defeated)
            {
                _progress.Defeated(_observedActorStage,true);
                _lastActor=null;_observedActorStage=-1;
            }
        }
        _active=null;_trash=null;_trashData=null;
        int selected=-1;
        foreach(var m in _manager.LoadedModules)
        {
            if(m.StateMachine.ActiveState==null||m.PrimaryActor.IsDeadOrDestroyed)continue;
            var info=BossModuleRegistry.FindByType(m.GetType());
            if(info?.GroupID!=cfc)continue;
            int i=IndexFor(stages,m,m.PrimaryActor);
            if(i>=0&&i>_progress.Completed&&i>selected){selected=i;_active=m;}
            if(i<0)
                foreach(var t in _catalog.Trash(cfc))
                    if(t.Module==m.GetType().FullName&&(t.Notes.Length>0||t.Cards.Length>0)){_trash=m;_trashData=t;break;}
        }
        if(selected>=0&&_active!=null)
        {
            _progress.Observe(selected);
            _lastActor=_active.PrimaryActor;_observedActorStage=selected;
        }
        else
        {
            var pc=_manager.WorldState.Party[0];
            if(pc!=null)
                foreach(var actor in _manager.WorldState.Actors)
                {
                    if(!actor.InCombat||actor.IsAlly||actor.IsDeadOrDestroyed||actor.Type!=ActorType.Enemy||(actor.Position-pc.Position).LengthSq()>2500)continue;
                    int i=IndexFor(stages,null,actor);
                    if(i<0||i<=_progress.Completed)continue;
                    _progress.Observe(i);_lastActor=actor;_observedActorStage=i;break;
                }
        }
        // If a boss vanishes without defeat, retain the current/next stage; do not advance.
    }
    public void Draw()
    {
        if(!_catalog.IsLoaded)return;
        try
        {
            UpdateProgress();
            if(!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||Service.GameGui.GameUiHidden||
                Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||
                Service.Condition[ConditionFlag.WatchingCutscene78]||Service.Condition[ConditionFlag.BetweenAreas])return;
            if(_options.FinderGuide)DrawFinder();
            if(_options.FollowDutyGuide&&_cfc!=0&&_catalog.Has(_cfc)&&!_progress.Ended&&!_runClosed)DrawRun();
        }
        catch(Exception e)
        {
            if(Environment.TickCount64-_lastLog>10000){_lastLog=Environment.TickCount64;Service.Logger.Error(e,"Fantasia duty guide");}
        }
    }
    private unsafe void DrawFinder()
    {
        var addon=(AtkUnitBase*)Service.GameGui.GetAddonByName("ContentsFinder").Address;
        if(addon==null||!addon->IsVisible){_lastFinderSelection=0;_finderClosed=false;return;}
        var agent=AgentContentsFinder.Instance();
        if(agent==null||agent->SelectedDuty.ContentType!=ContentsType.Regular||agent->SelectedDuty.Id==0)return;
        uint duty=agent->SelectedDuty.Id;
        if(duty!=_lastFinderSelection){_lastFinderSelection=duty;_finderClosed=false;}
        if(_finderClosed)return;
        bool open=true;
        ImGui.SetNextWindowSize(new Vector2(420,410),ImGuiCond.FirstUseEver);
        if(ImGui.Begin("Fantasia　選択中コンテンツの攻略###FantasiaDutyFinderGuide",ref open,ImGuiWindowFlags.NoFocusOnAppearing))
        {
            try{DrawPreview(duty);}finally{ImGui.End();}
        }
        else ImGui.End();
        if(!open)_finderClosed=true;
    }
    public void DrawSettingsPreview()
    {
        ImGui.Text($"登録: ID {_catalog.DungeonCount} / コンテンツ {_catalog.DutyCount} 　追加調査 {_catalog.ReviewedCount}");
        if(ImGui.Button("表示位置を解放・再表示")){_runClosed=false;_finderClosed=false;_manual=-1;_options.GuideLock=false;}
        if(ImGui.InputText("コンテンツ検索",ref _search,80))_searchDuty=0;
        if(!string.IsNullOrWhiteSpace(_search))
        {
            int n=0;
            foreach(var duty in _catalog.Duties)
            {
                var label=DutyName(duty);
                if(!label.Contains(_search,StringComparison.OrdinalIgnoreCase))continue;
                if(ImGui.Selectable($"{label}##{duty}",_searchDuty==duty))_searchDuty=duty;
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
                DrawCards(rows[i],max:7,brief:false);
            ImGui.PopID();
        }
        foreach(var trash in _catalog.Trash(duty))
        {
            if(trash.Cards.Length==0&&trash.Notes.Length==0)continue;
            if(ImGui.CollapsingHeader("道中の特殊敵: "+ActorName(trash)+"###preview-trash-"+trash.Module))
                DrawCards(trash,max:3,brief:false);
        }
        if(_catalog.Sources(duty).Count>0 && ImGui.CollapsingHeader("情報源"))
        {
            foreach(var url in _catalog.Sources(duty))ImGui.TextWrapped(url);
        }
    }
    private void DrawRun()
    {
        var rows=_catalog.Bosses(_cfc);
        var index=_manual>=0?_manual:_progress.Visible;
        if(index<0||index>=rows.Count)return;
        var stage=rows[index];
        bool open=true;
        var flags=ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.AlwaysAutoResize;
        if(_options.GuideLock)flags|=ImGuiWindowFlags.NoMove|ImGuiWindowFlags.NoInputs;
        ImGui.SetNextWindowSize(new Vector2(370,0),ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowBgAlpha(.86f);
        if(ImGui.Begin("Fantasia　進行ガイド###FantasiaLiveDutyGuide",ref open,flags))
        {
            try
            {
                ImGui.TextDisabled(DutyName(_cfc));
                var inBoss=_manual<0&&_progress.Active==index&&(_active!=null||_lastActor?.InCombat==true);
                ImGui.TextColored(new Vector4(.55f,.88f,1,1),$"{(inBoss?"戦闘中":"次の戦闘")}　{index+1}/{rows.Count}　{ActorName(stage)}");
                ImGui.ProgressBar((float)(_progress.Completed+1)/rows.Count,new Vector2(350,8));
                if(!_options.GuideLock)
                {
                    if(ImGui.SmallButton("前"))_manual=Math.Max(0,index-1);
                    ImGui.SameLine();if(ImGui.SmallButton("次"))_manual=Math.Min(rows.Count-1,index+1);
                    ImGui.SameLine();if(ImGui.SmallButton("自動追従"))_manual=-1;
                    ImGui.SameLine();ImGui.TextDisabled(_manual<0?"自動":"手動閲覧");
                }
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX()+350);
                try
                {
                    if(!inBoss && _manual<0)
                    {
                        foreach(var note in _catalog.Route(_cfc))if(note.Before==index+1)
                        {ImGui.TextColored(new Vector4(1,.75f,.4f,1),"道中の注意");ImGui.TextWrapped(note.Text);}
                        if(_trash!=null&&_trashData!=null)
                        {
                            ImGui.TextColored(new Vector4(1,.75f,.4f,1),"特殊な敵: "+ActorName(_trashData));
                            DrawCurrentCast(_trashData,_trash.PrimaryActor);
                            DrawCards(_trashData,2,true);
                            if(_options.Hints)DrawLiveHints(_trash);
                        }
                    }
                    if(inBoss)
                    {
                        if(_active!=null&&_active.StateMachine.Phases.Count>1)ImGui.TextDisabled($"フェーズ {_active.StateMachine.ActivePhaseIndex+1}/{_active.StateMachine.Phases.Count}");
                        DrawCurrentCast(stage,_active?.PrimaryActor??_lastActor);
                        if(_active!=null&&_options.Hints)DrawLiveHints(_active);
                    }
                    ImGui.Separator();
                    DrawCards(stage,max:inBoss?3:4,brief:true);
                }
                finally{ImGui.PopTextWrapPos();}
            }
            finally{ImGui.End();}
        }
        else ImGui.End();
        if(!open)_runClosed=true;
    }
    private void DrawCurrentCast(DutyGuideStage stage,Actor? actor)
    {
        if(actor?.CastInfo is not {}cast||!cast.IsSpell())return;
        foreach(var card in stage.Cards)
            if(card.Action==cast.Action.ID)
            {
                ImGui.TextColored(new Vector4(1,.55f,.42f,1),"いま："+ActionName(card.Action));
                ImGui.TextWrapped(card.Text);return;
            }
    }
    private void DrawLiveHints(BossModule module)
    {
        var pc=module.Raid[PartyState.PlayerSlot];if(pc==null)return;
        using var scope=FantasiaSuite.HintScope();
        int count=0;
        if(BossModuleManager.Config.ShowGlobalHints)
            foreach(var hint in module.CalculateGlobalHints(pc))
            {
                if(string.IsNullOrWhiteSpace(hint))continue;
                FantasiaSuite.PresentHint(hint);ImGui.TextWrapped(HintTranslation.Translate(hint));
                if(++count>=4)break;
            }
        if(BossModuleManager.Config.ShowPlayerHints)
            foreach(var (hint,risk) in module.CalculateHintsForRaidMember(PartyState.PlayerSlot,pc))
            {
                if(!risk||string.IsNullOrWhiteSpace(hint))continue;
                FantasiaSuite.PresentHint(hint);ImGui.TextColored(new Vector4(1,.48f,.4f,1), "注意");ImGui.SameLine();
                ImGui.TextWrapped(HintTranslation.Translate(hint));
                if(++count>=6)break;
            }
    }
    private void DrawCards(DutyGuideStage stage,int max,bool brief)
    {
        int n=0;
        if(stage.Notes.Length>0)
        {
            foreach(var note in stage.Notes)
            {
                if(n>=max)break;
                ImGui.Bullet();ImGui.SameLine();ImGui.TextWrapped(note);n++;
            }
        }
        // Group mechanically equivalent instructions; use actual Japanese game action name.
        var kinds=new HashSet<string>();
        foreach(var card in stage.Cards)
        {
            if(n>=max)break;
            if(!kinds.Add(card.Type))continue;
            var action=ActionName(card.Action);
            if(action.Length==0)continue;
            ImGui.Bullet();ImGui.SameLine();ImGui.TextWrapped(action+"： "+card.Text);n++;
        }
        if(n==0)ImGui.TextDisabled("個別攻略データ未登録。画面の予兆を確認。");
        if(!brief)
        {
            if(stage.Notes.Length==0)ImGui.TextDisabled("実装中のギミック分類から生成した候補です。");
            if(stage.Maturity=="wip")ImGui.TextDisabled("元の判定モジュールは検証途上。");
        }
    }
    public void Dispose()
    {
        Service.DutyState.DutyStarted-=OnStart;
        Service.DutyState.DutyWiped-=OnWipe;
        Service.DutyState.DutyCompleted-=OnComplete;
    }
}
