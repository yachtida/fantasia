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
    private readonly FantasiaHud _hud;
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
    private int _manual=-1;
    private long _lastLog;
    private string _search="";
    private uint _searchDuty;
    internal BossModule? CombatModule => _active ?? _trash;
    internal FantasiaDutyGuide(FantasiaOptions options,BossModuleManager manager,FantasiaHud hud)
    {
        _options=options;_manager=manager;_hud=hud;
        Service.DutyState.DutyStarted+=OnStart;
        Service.DutyState.DutyWiped+=OnWipe;
        Service.DutyState.DutyCompleted+=OnComplete;
    }
    private void Reset(uint cfc)
    {
        _cfc=cfc;_progress.Enter(cfc,_catalog.Bosses(cfc).Count);
        _manual=-1;_lastActor=null;_active=null;_trash=null;_trashData=null;_observedActorStage=-1;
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
        if(cfc==0||!_catalog.Has(cfc)||_progress.Ended){_active=null;_trash=null;_trashData=null;return;}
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
    public void Draw(int preview=0)
    {
        if(!_catalog.IsLoaded)return;
        try
        {
            UpdateProgress();
            if(!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||Service.GameGui.GameUiHidden||
                Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||
                Service.Condition[ConditionFlag.WatchingCutscene78]||Service.Condition[ConditionFlag.BetweenAreas])return;
            if(preview==1){DrawFinderMemo(24);return;}
            if(preview==2){DrawGuidePreview();return;}
            if(_options.FinderGuide && DrawFinder())return;
            if(_options.FollowDutyGuide&&_cfc!=0&&_catalog.Has(_cfc)&&!_progress.Ended)DrawRun();
        }
        catch(Exception e)
        {
            if(Environment.TickCount64-_lastLog>10000){_lastLog=Environment.TickCount64;Service.Logger.Error(e,"Fantasia duty guide");}
        }
    }
    private unsafe bool DrawFinder()
    {
        var addon=(AtkUnitBase*)Service.GameGui.GetAddonByName("ContentsFinder").Address;
        if(addon==null||!addon->IsVisible)return false;
        var agent=AgentContentsFinder.Instance();
        if(agent==null||agent->SelectedDuty.ContentType!=ContentsType.Regular||agent->SelectedDuty.Id==0)return false;
        DrawFinderMemo(agent->SelectedDuty.Id);
        return true;
    }
    private void DrawFinderMemo(uint duty)
    {
        List<FantasiaHudLine> lines = [new(DutyName(duty), FantasiaHudTone.Title)];
        var rows = _catalog.Bosses(duty);
        for(int i=0;i<rows.Count;i++)
        {
            foreach(var note in _catalog.Route(duty)) if(note.Before==i+1)
                lines.Add(new("道中："+note.Text, FantasiaHudTone.Warning));
            lines.Add(new($"{i+1}. {ActorName(rows[i])}", FantasiaHudTone.Title));
            AddCards(lines, rows[i], 2);
        }
        if(rows.Count==0) lines.Add(new("このコンテンツの攻略データはまだありません。"));
        _hud.Finder(lines);
    }
    private void DrawGuidePreview()
    {
        var rows=_catalog.Bosses(24);
        if(rows.Count==0)return;
        List<FantasiaHudLine> lines=[new("次の戦闘　1/3　"+ActorName(rows[0]),FantasiaHudTone.Title)];
        AddCards(lines,rows[0],4);
        _hud.Guide(lines);
    }
    public void DrawSettingsPreview()
    {
        ImGui.Text($"登録: ID {_catalog.DungeonCount} / コンテンツ {_catalog.DutyCount} 　追加調査 {_catalog.ReviewedCount}");
        if(_cfc!=0 && _catalog.Has(_cfc) && !_progress.Ended)
        {
            var index=_manual>=0?_manual:_progress.Visible;
            var count=_catalog.Bosses(_cfc).Count;
            if(ImGui.SmallButton("前の区間"))_manual=Math.Max(0,index-1);
            ImGui.SameLine(); if(ImGui.SmallButton("次の区間"))_manual=Math.Min(count-1,index+1);
            ImGui.SameLine(); if(ImGui.SmallButton("自動追従に戻す"))_manual=-1;
        }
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
        var inBoss=_manual<0&&_progress.Active==index&&(_active!=null||_lastActor?.InCombat==true);
        List<FantasiaHudLine> lines = [
            new($"{(inBoss?"戦闘中":"次の戦闘")}　{index+1}/{rows.Count}　{ActorName(stage)}", FantasiaHudTone.Title)
        ];
        if(!inBoss && _manual<0)
        {
            foreach(var note in _catalog.Route(_cfc)) if(note.Before==index+1)
                lines.Add(new(note.Text, FantasiaHudTone.Warning));
            if(_trash!=null&&_trashData!=null)
            {
                lines.Add(new("特殊な敵： "+ActorName(_trashData), FantasiaHudTone.Title));
                AddCurrentCast(lines,_trashData,_trash.PrimaryActor);
                AddCards(lines,_trashData,2);
            }
        }
        if(inBoss)
        {
            if(_active!=null&&_active.StateMachine.Phases.Count>1)
                lines.Add(new($"フェーズ {_active.StateMachine.ActivePhaseIndex+1}/{_active.StateMachine.Phases.Count}"));
            AddCurrentCast(lines,stage,_active?.PrimaryActor??_lastActor);
        }
        AddCards(lines,stage,inBoss?3:4);
        _hud.Guide(lines);
    }
    private void AddCurrentCast(List<FantasiaHudLine> lines,DutyGuideStage stage,Actor? actor)
    {
        if(actor?.CastInfo is not {}cast||!cast.IsSpell())return;
        foreach(var card in stage.Cards)
            if(card.Action==cast.Action.ID)
            {
                var action=ActionName(card.Action);
                lines.Add(new((action.Length==0?"現在の詠唱":action)+"： "+card.Text, FantasiaHudTone.Warning));
                return;
            }
    }
    private void AddCards(List<FantasiaHudLine> lines,DutyGuideStage stage,int max)
    {
        int n=0;
        // Specific mechanics and prohibitions outrank generic damage shapes.
        foreach(var warning in stage.Critical)
        {
            if(n>=max)break;
            lines.Add(new("！ "+warning,FantasiaHudTone.Warning));n++;
        }
        if(n>0)return;
        foreach(var note in stage.Notes)
        {
            if(n>=max)break;
            lines.Add(new("・"+note));n++;
        }
        if(n>0)return;
        var kinds=new HashSet<string>();
        // Only unusually actionable standard categories belong in a quick memo.
        foreach(var card in stage.Cards)
        {
            if(n>=max)break;
            if(card.Type is not ("gaze" or "interrupt" or "knockback" or "stack" or "spread"))continue;
            if(!kinds.Add(card.Type))continue;
            var action=ActionName(card.Action);
            if(action.Length==0)continue;
            lines.Add(new("・"+action+"： "+card.Text));n++;
        }
        if(n==0)lines.Add(new("固有の事故要因は未確認。"));
    }
    private void DrawCards(DutyGuideStage stage,int max,bool brief)
    {
        int n=0;
        foreach(var warning in stage.Critical)
        {
            if(n>=max)break;
            ImGui.TextColored(new Vector4(1,.65f,.35f,1),"重要");ImGui.SameLine();ImGui.TextWrapped(warning);n++;
        }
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
