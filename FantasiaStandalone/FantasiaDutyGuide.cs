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
    private readonly FantasiaCactbotData _cactbot;
    private readonly CactbotRuleEngine _cactEngine=new();
    private readonly CactbotNativeRuntime _nativeCactbot;
    private readonly Dictionary<uint,string> _englishActions=[];
    private readonly CactbotMarkerObserver _markers=new();
    private readonly Dictionary<uint,uint> _dutyZones=[];
    private readonly Dictionary<uint,string> _englishActors=[];
    private IReadOnlyList<EncounterCue> _combinedCues=[];
    private string _cactbotPath="";
    private readonly DutyGuideProgress _progress=new();
    private readonly DutyEntryMemo _entryMemo=new();
    private readonly EntryAttackObserver _entryAttack=new();
    private uint _attackDuty;
    private DutyMemoView _memoView;
    private readonly Dictionary<uint,string> _dutyNames=[];
    private readonly Dictionary<uint,string> _actionNames=[];
    private readonly Dictionary<uint,string> _actorNames=[];
    private readonly DutyEncounterTracker _tracker;
    private long _nextScan;
    private uint _cfc;
    private int _manual=-1;
    private long _lastLog;
    private string _search="";
    private uint _searchDuty, _lastFinderDuty;
    internal IReadOnlyList<EncounterCue> CombatCues=>_options.CactbotEnabled?_combinedCues:_tracker.Cues;
    internal int GuideDataRevision=>_options.CactbotEnabled?_cactbot.Revision:-1;
    internal FantasiaDutyGuide(FantasiaOptions options,FantasiaHud hud)
    {
        _options=options;_hud=hud;_tracker=new(_progress);
        _cactbot=new(Service.PluginInterface.ConfigDirectory.FullName);
        _nativeCactbot=new(Service.PluginInterface.ConfigDirectory.FullName);
        Service.DutyState.DutyStarted+=OnStart;
        Service.DutyState.DutyWiped+=OnWipe;
        Service.DutyState.DutyCompleted+=OnComplete;
    }
    private void Reset(uint cfc)
    {
        _cfc=cfc;_progress.Enter(cfc,_catalog.Bosses(cfc).Count);
        _manual=-1;_tracker.Clear();_cactEngine.Clear();_nativeCactbot.Clear();_entryAttack.ObserveAbilities(false);_markers.Observe(false);_combinedCues=[];_nextScan=0;
    }
    private void OnStart(IDutyStateEventArgs _)=>Reset(Service.DutyState.ContentFinderCondition.RowId);
    private void OnWipe(IDutyStateEventArgs _)
    {
        _progress.Wipe();_tracker.Clear();_cactEngine.Clear();_nativeCactbot.Clear();_entryAttack.ObserveAbilities(false);_markers.Observe(false);_combinedCues=[];
    }
    private void OnComplete(IDutyStateEventArgs _){_progress.Finish();_tracker.Clear();_cactEngine.Clear();_nativeCactbot.Clear();_entryAttack.ObserveAbilities(false);_markers.Observe(false);_combinedCues=[];}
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
    internal unsafe void UpdateProgress()
    {
        if(!_catalog.IsLoaded)return;
        uint cfc=Service.DutyState.ContentFinderCondition.RowId;
        UpdateEntryMemo(cfc);
        if(cfc!=_cfc)Reset(cfc);
        if(cfc==0 || (!_catalog.Has(cfc)&&Imported(cfc).Count==0&&!_nativeCactbot.Has(Service.ClientState.TerritoryType)) || _progress.Ended || !Service.PlayerState.IsLoaded || Service.ClientState.IsPvP ||
            Service.Condition[ConditionFlag.BetweenAreas] || Service.ObjectTable.LocalPlayer is not {} player)
        { _tracker.Clear();_cactEngine.Clear();_nativeCactbot.Clear();_entryAttack.ObserveAbilities(false);_markers.Observe(false);_combinedCues=[];return; }
        long now=Environment.TickCount64;
        if(now<_nextScan)return;
        _nextScan=now+100;
        uint zone=Service.ClientState.TerritoryType;
        var hints=_options.CactbotEnabled?_cactbot.Index?.ForZone(zone)??Array.Empty<CactbotHint>():Array.Empty<CactbotHint>();
        _cactEngine.SetRules(zone,_options.CactbotEnabled?_cactbot.Revision:-1,hints);
        bool native=_options.CactbotEnabled&&_nativeCactbot.Has(zone);
        if(!native)_nativeCactbot.Clear();
        bool imported=native||hints.Any(h=>h.Live&&h.Rule!=null);
        bool wantsAbilities=native||imported&&_cactEngine.Wants(CactbotEventKind.Ability);
        _entryAttack.ObserveAbilities(wantsAbilities);
        _markers.Observe(native||imported&&_cactEngine.Wants(CactbotEventKind.HeadMarker));
        List<EncounterActor> actors=[];
        List<EncounterTether> tethers=[];
        List<CactbotSignal> snapshots=[];
        List<CactbotSignal> events=[];
        List<CactbotNativeRuntime.Actor> nativeActors=[];
        List<CactbotNativeRuntime.Member> nativeParty=[];
        var partyIds=new Dictionary<ulong,ulong>{{player.GameObjectId,player.EntityId}};
        partyIds[player.EntityId]=player.EntityId;
        if(native)nativeParty.Add(new(player.EntityId.ToString("X8"),player.Name.ToString(),0,Service.PlayerState.ClassJob.RowId,true));
        if(imported)
            foreach(var member in Service.PartyList)
                if(member?.GameObject is IPlayerCharacter pc)
                {partyIds[pc.GameObjectId]=pc.EntityId;partyIds[pc.EntityId]=pc.EntityId;if(native&&pc.EntityId!=player.EntityId)nativeParty.Add(new(pc.EntityId.ToString("X8"),pc.Name.ToString(),0,pc.ClassJob.RowId,true));}
        ulong Normalize(ulong id)=>partyIds.TryGetValue(id,out var entity)?entity:id;
        bool IsParty(ulong id)=>partyIds.ContainsKey(id);
        bool contextualTethers=cfc is 31 or 34;
        bool scanTethers=native||imported&&_cactEngine.Wants(CactbotEventKind.Tether);
        bool scanStatuses=native||imported&&(_cactEngine.Wants(CactbotEventKind.Gain)||_cactEngine.Wants(CactbotEventKind.Lose));
        bool scanAdds=native||imported&&(_cactEngine.Wants(CactbotEventKind.AddedBase)||_cactEngine.Wants(CactbotEventKind.AddedName)||_cactEngine.Wants(CactbotEventKind.AddedNameText));
        foreach(var obj in Service.ObjectTable)
        {
            if(Vector3.DistanceSquared(obj.Position,player.Position)>80f*80f)continue;
            bool party=IsParty(obj.GameObjectId);
            string sourceName=imported&&obj is IBattleNpc sourceNpc?EnglishActor(sourceNpc.NameId):"";
            if(native&&obj is IBattleChara nativeChara&&obj.EntityId!=0&&obj.EntityId!=0xE0000000)
            {
                var npcInfo=obj as IBattleNpc;
                nativeActors.Add(new(obj.EntityId,npcInfo!=null?sourceName:obj.Name.ToString(),nativeChara.ClassJob.RowId,npcInfo?.BaseId??0,npcInfo?.NameId??0,nativeChara.CurrentHp,nativeChara.MaxHp,obj.Position.X,obj.Position.Z,obj.Position.Y,obj.Rotation,obj.IsTargetable,nativeChara.CurrentMp,nativeChara.MaxMp,nativeChara.Level,npcInfo!=null?2:1));
            }
            if((contextualTethers||scanTethers)&&obj is IBattleChara character&&!character.IsDead&&obj.Address!=nint.Zero)
            {
                var chr=(FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)obj.Address;
                foreach(var tether in chr->Vfx.Tethers)
                {
                    ulong target=(ulong)tether.TargetId;
                    if(tether.Id==0||target==0||target==0xE0000000)continue;
                    tethers.Add(new(tether.Id,obj.EntityId,target));
                    if(scanTethers)snapshots.Add(new(CactbotEventKind.Tether,tether.Id,obj.EntityId,Normalize(target),sourceName,obj is IBattleNpc,IsParty(target)));
                }
            }
            if(scanStatuses&&obj is IBattleChara statusActor&&!statusActor.IsDead&&(party||obj is IBattleNpc))
            {
                snapshots.Add(new(CactbotEventKind.Presence,1,obj.EntityId,0,"",false,false));
                foreach(var status in statusActor.StatusList)
                {
                    if(status.StatusId==0)continue;
                    var source=status.SourceObject;
                    string name=source is IBattleNpc sourceStatus?EnglishActor(sourceStatus.NameId):"";
                    snapshots.Add(new(CactbotEventKind.Gain,status.StatusId,source?.EntityId??status.SourceId,obj.EntityId,name,source is IBattleNpc,party,status.RemainingTime,status.Param));
                }
            }
            if(obj is not IBattleNpc npc)continue;
            var flags=npc.StatusFlags;
            bool hostile=(flags&StatusFlags.Hostile)!=0;
            bool combat=(flags&StatusFlags.InCombat)!=0;
            bool dead=npc.IsDead||(npc.MaxHp>0&&npc.CurrentHp==0);
            uint action=npc.IsCasting?npc.CastActionId:0;
            float remaining=action!=0?Math.Max(0,npc.TotalCastTime-npc.CurrentCastTime):0;
            ulong targetId=action!=0?npc.CastTargetObjectId:0;
            actors.Add(new(npc.GameObjectId,npc.BaseId,npc.NameId,npc.Position.X,hostile,combat,dead,action,remaining,action!=0&&npc.IsCastInterruptible,targetId,
                npc.Position.Z,npc.HitboxRadius,npc.IsTargetable,cfc==31&&npc.BaseId==0xE83&&npc.StatusList.Any(s=>s.StatusId==325),npc.EntityId));
            if(!imported||dead)continue;
            if(action!=0&&(combat||hostile||sourceName.Length>0))
                snapshots.Add(new(CactbotEventKind.Cast,action,npc.EntityId,Normalize(targetId),sourceName,hostile,IsParty(targetId),remaining));
            if(scanAdds)
            {
                if(npc.BaseId!=0)snapshots.Add(new(CactbotEventKind.AddedBase,npc.BaseId,npc.EntityId,0,sourceName,hostile,false));
                if(npc.NameId!=0)snapshots.Add(new(CactbotEventKind.AddedName,npc.NameId,npc.EntityId,0,sourceName,hostile,false));
                if(sourceName.Length>0)snapshots.Add(new(CactbotEventKind.AddedNameText,1,npc.EntityId,0,sourceName,hostile,false));
            }
        }
        _tracker.Update(_catalog.Bosses(cfc),_catalog.Trash(cfc),actors,
            new(player.GameObjectId,player.EntityId,player.Position.X,player.Position.Z,Service.PlayerState.ClassJob.Value.Role==4),tethers);
        foreach(var ability in _entryAttack.TakeAbilities())
        {
            if(now-ability.Time>1000)continue;
            // Resolve actual source by entity ID, never use an action ID on its own.
            var source=actors.FirstOrDefault(a=>a.Entity==ability.Source||a.Id==ability.Source);
            if(source.Dead||(source.Id==0&&ability.Source!=player.EntityId))continue;
            events.Add(new(CactbotEventKind.Ability,ability.Action,ability.Source,Normalize(ability.Target),
                EnglishActor(source.NameId),source.Hostile,IsParty(ability.Target)));
        }
        foreach(var marker in _markers.Take())
            if(now-marker.Time<=1000&&(native||IsParty(marker.Target)))
                events.Add(new(CactbotEventKind.HeadMarker,marker.Id,0,Normalize(marker.Target),"",false,true));
        bool fighting=Service.Condition[ConditionFlag.InCombat]||_tracker.Active!=null||actors.Any(a=>a.Hostile&&a.InCombat&&!a.Dead);
        if(_progress.Ended||player.IsDead)fighting=false;
        var notices=_cactEngine.Update(now,new(player.EntityId,(byte)Service.PlayerState.ClassJob.Value.Role,Service.PlayerState.ClassJob.RowId),fighting,snapshots,events);
        if(native)
        {
            foreach(uint id in snapshots.Concat(events).Where(s=>s.Event is CactbotEventKind.Cast or CactbotEventKind.Ability).Select(s=>s.Match).Distinct())
                if(!_englishActions.ContainsKey(id))_englishActions[id]=Service.LuminaGameData.GetExcelSheet<GameAction>(Lumina.Data.Language.English)?.GetRowOrDefault(id)?.Name.ToString()??"";
            _nativeCactbot.Submit(new(zone,0,now,fighting,player.Name.ToString(),Service.PlayerState.ClassJob.RowId,nativeParty.DistinctBy(m=>m.id).ToArray(),nativeActors.DistinctBy(a=>a.ID).ToArray(),snapshots.ToArray(),events.ToArray(),new(_englishActions)));
            var nativeNotices=_nativeCactbot.Notices(zone,now);
            if(nativeNotices!=null)
            {
                // Upstream JS owns matching actions. Existing non-overlapping
                // BMR metadata remains a fallback for unsupported log types.
                _combinedCues=FantasiaCactbotCombat.Merge(_tracker.Cues,nativeNotices);
                return;
            }
        }
        _combinedCues=FantasiaCactbotCombat.Merge(_tracker.Cues,notices);
    }
    private uint DutyZone(uint cfc)
    {
        if(!_dutyZones.TryGetValue(cfc,out var zone))
        {
            zone=Service.LuminaGameData.GetExcelSheet<ContentFinderCondition>()?.GetRowOrDefault(cfc)?.TerritoryType.RowId??0;
            _dutyZones[cfc]=zone;
        }
        return zone;
    }
    private IReadOnlyList<CactbotHint> Imported(uint cfc)=>_options.CactbotEnabled?_cactbot.Index?.ForZone(DutyZone(cfc))??Array.Empty<CactbotHint>():Array.Empty<CactbotHint>();
    private string EnglishActor(uint nameId)
    {
        if(nameId==0)return "";
        if(!_englishActors.TryGetValue(nameId,out var name))
        {
            name=Service.LuminaGameData.GetExcelSheet<BNpcName>(Lumina.Data.Language.English)?.GetRowOrDefault(nameId)?.Singular.ToString()??"";
            _englishActors[nameId]=name;
        }
        return name;
    }
    private bool MatchesCactbotStage(DutyGuideStage stage,CactbotHint hint)
        =>(hint.Source.Length>0&&string.Equals(hint.Source,EnglishActor(stage.NameId),StringComparison.OrdinalIgnoreCase))||
          (hint.Action!=0&&(stage.Cards.Any(x=>x.Action==hint.Action)||stage.LiveRules.Any(x=>x.Cast==hint.Action)));
    private IEnumerable<CactbotHint> StageImports(DutyGuideStage stage)=>Imported(stage.Cfc).Where(h=>MatchesCactbotStage(stage,h));
    private IEnumerable<CactbotHint> UnmatchedImports(uint duty)=>Imported(duty).Where(h=>!_catalog.Bosses(duty).Concat(_catalog.Trash(duty)).Any(s=>MatchesCactbotStage(s,h)));
    private string ImportedText(CactbotHint hint)
    {
        string name=hint.Action==0?hint.Label:ActionName(hint.Action);
        if(string.IsNullOrWhiteSpace(name))name=hint.Label;
        return "cactbot： "+name+" / "+hint.Text;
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
    internal string CueText(EncounterCue cue)
    {
        string prefix=cue.Remaining is float seconds&&float.IsFinite(seconds)&&seconds>=0?$"残り{Math.Ceiling(seconds)}秒  ":"";
        if(cue.Action==0||cue.Contextual)return prefix+cue.Text;
        string name=ActionName(cue.Action);
        return prefix+(name.Length==0?"現在の詠唱":name)+"： "+cue.Text;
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
            stages.Add(new($"{i+1}. {ActorName(bosses[i])}","ボス",NativeLines(bosses[i])));
        }
        foreach(var trash in _catalog.Trash(duty))
            if(trash.Cards.Length>0||trash.Notes.Length>0||trash.Critical.Length>0)
                stages.Add(new("特殊敵："+ActorName(trash),"道中の特殊敵",NativeLines(trash)));
        var unmatched=UnmatchedImports(duty).Select(h=>new NativeFinderLine(ImportedText(h))).Distinct().ToArray();
        if(unmatched.Length>0)stages.Add(new("cactbot補足（戦闘未分類）","静的データ",unmatched));
        if(stages.Count==0)stages.Add(new("攻略データ未登録","",[new("このコンテンツの攻略データはまだありません。")]));
        return new(duty,DutyName(duty),stages);
    }
    private IReadOnlyList<NativeFinderLine> NativeLines(DutyGuideStage stage)
    {
        var lines=DutyGuideMemo.Build(stage,int.MaxValue,ActionName,true).Select(row=>new NativeFinderLine(
            (row.Kind switch {DutyGuideMemoKind.Critical=>"！ ",DutyGuideMemoKind.Status=>"",_=>"・ "})+row.Text,
            row.Kind==DutyGuideMemoKind.Critical)).ToList();
        foreach(var text in StageImports(stage).Select(ImportedText).Distinct())lines.Add(new(text));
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
        foreach(var text in UnmatchedImports(duty).Select(ImportedText).Distinct().Take(_options.FinderMemoLines))lines.Add(new(text));
        if(rows.Count==0&&Imported(duty).Count==0) lines.Add(new("このコンテンツの攻略データはまだありません。"));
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
        if(ImGui.CollapsingHeader("cactbot攻略ルール（任意）"))
        {
            ImGui.TextWrapped(_nativeCactbot.Status);
            ImGui.BeginDisabled(_nativeCactbot.Busy);
            if(ImGui.Button("検証済みcactbot JSを取得（ACT不要）"))_nativeCactbot.Download();
            ImGui.EndDisabled();
            ImGui.TextWrapped("JSエンジンは対応エリアで優先します。既存の攻略メモ用ソースZIPは以下から取得できます。");
            ImGui.TextWrapped(_cactbot.Status);
            ImGui.BeginDisabled(_cactbot.Busy);
            if(ImGui.Button("cactbotソースZIPをダウンロードして取り込む"))_cactbot.Download();
            if(ImGui.SmallButton("GitHubのソースを開く"))OpenCactbotLink(FantasiaCactbotData.SourcePage);
            ImGui.SameLine();if(ImGui.SmallButton("ダウンロードリンク"))OpenCactbotLink(FantasiaCactbotData.ArchiveUrl);
            ImGui.InputText("ソースZIPのパス",ref _cactbotPath,1024);
            if(ImGui.SmallButton("ローカルZIPをインポート"))_cactbot.Import(_cactbotPath);
            ImGui.EndDisabled();
            ImGui.TextWrapped("ソースZIPは静的攻略メモとJS未取得／未対応時の補足専用です。任意ZIPのJSは実行しません。検証済みランタイムは別取得し、対応するゲームイベントのみを渡します。");
        }
        if(_cfc!=0 && _catalog.Has(_cfc) && !_progress.Ended)
        {
            var index=_manual>=0?_manual:_progress.Visible;
            var count=_catalog.Bosses(_cfc).Count;
            if(ImGui.SmallButton("前の区間"))_manual=Math.Max(0,index-1);
            ImGui.SameLine(); if(ImGui.SmallButton("次の区間"))_manual=Math.Min(count-1,index+1);
            ImGui.SameLine(); if(ImGui.SmallButton("自動追従に戻す"))_manual=-1;
        }
        if(_lastFinderDuty!=0 && ImGui.SmallButton("CFで最後に選択したコンテンツの詳細"))_searchDuty=_lastFinderDuty;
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
        if(rows.Count==0&&Imported(duty).Count==0){ImGui.TextWrapped("このコンテンツの攻略データはまだありません。");return;}
        ImGui.TextDisabled("攻略を必要なところだけ確認できます。自動スキル実行はしません。");
        for(int i=0;i<rows.Count;i++)
        {
            foreach(var note in _catalog.Route(duty))if(note.Before==i+1)
            {
                ImGui.TextColored(new Vector4(1,.76f,.42f,1),$"道中・第{i+1}戦まで");ImGui.TextWrapped(note.Text);
            }
            ImGui.PushID(i);
            if(ImGui.CollapsingHeader($"{i+1}. {ActorName(rows[i])}",i==0?ImGuiTreeNodeFlags.DefaultOpen:0))
                DrawCards(rows[i]);
            ImGui.PopID();
        }
        foreach(var trash in _catalog.Trash(duty))
        {
            if(trash.Cards.Length==0&&trash.Notes.Length==0)continue;
            if(ImGui.CollapsingHeader("道中の特殊敵: "+ActorName(trash)+"###preview-trash-"+trash.Module))
                DrawCards(trash);
        }
        var supplements=UnmatchedImports(duty).Select(ImportedText).Distinct().ToArray();
        if(supplements.Length>0&&ImGui.CollapsingHeader("cactbot補足（戦闘未分類）"))
            foreach(var text in supplements)ImGui.TextWrapped(text);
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
                AddCurrentCasts(lines);
                AddCards(lines,trash,Math.Min(4,_options.GuideMemoLines));
            }
        }
        if(inBoss)
        {
            AddCurrentCasts(lines);
        }
        AddCards(lines,stage,_options.GuideMemoLines);
        _hud.Guide(lines);
    }
    private void AddCurrentCasts(List<FantasiaHudLine> lines)
    {
        int n=0;
        foreach(var cue in CombatCues)
        {
            lines.Add(new(CueText(cue),FantasiaHudTone.Warning));
            if(++n>=3)break;
        }
    }
    private void AddCards(List<FantasiaHudLine> lines,DutyGuideStage stage,int max)
    {
        foreach(var row in DutyGuideMemo.Build(stage,Math.Clamp(max,3,12),ActionName))
            lines.Add(new((row.Kind switch { DutyGuideMemoKind.Critical=>"！ ", DutyGuideMemoKind.Status=>"", _=>"・" })+row.Text,
                row.Kind==DutyGuideMemoKind.Critical?FantasiaHudTone.Warning:FantasiaHudTone.Normal));
        foreach(var text in StageImports(stage).Select(ImportedText).Distinct().Take(2))lines.Add(new(text));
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
        foreach(var text in StageImports(stage).Select(ImportedText).Distinct())ImGui.TextWrapped(text);
        if(stage.Maturity=="wip")ImGui.TextDisabled("元の判定モジュールは検証途上。");
    }
    private static void OpenCactbotLink(string url)
    {
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception e){Service.Logger.Debug(e,"Fantasia cactbot link");}
    }
    public void Dispose()
    {
        _nativeCactbot.Dispose();
        _cactbot.Dispose();
        _markers.Dispose();
        _entryAttack.Dispose();
        Service.DutyState.DutyStarted-=OnStart;
        Service.DutyState.DutyWiped-=OnWipe;
        Service.DutyState.DutyCompleted-=OnComplete;
    }
}

