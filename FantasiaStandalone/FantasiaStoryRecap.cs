using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Events;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace Fantasia;

// Read-only, local game data. Never changes a game window, invokes event
// callbacks, adds quest progress, sends text or calls a remote service.
internal sealed class FantasiaStoryRecap:IDisposable
{
    private readonly FantasiaOptions options;
    private readonly QuestRecapModel model=new();
    private readonly QuestRecapPresentation view;
    private long nextPoll;
    private bool subscribed,disposed;
    private (nint Addon,nint Event,int Param)? pendingYes;
    internal FantasiaStoryRecap(FantasiaOptions options)
    {
        this.options=options;view=new(ReadEntry);
        try
        {
            Service.AddonLifecycle.RegisterListener(AddonEvent.PreReceiveEvent,"SelectYesno",OnSkipPre);
            Service.AddonLifecycle.RegisterListener(AddonEvent.PostReceiveEvent,"SelectYesno",OnSkipPost);
            subscribed=true;
        }
        catch
        {
            Unsubscribe();
            // Journal updates and manual reading remain usable.
        }
    }
    private static bool Cond(ConditionFlag flag)=>Service.Condition[flag];
    private static bool Watching=>Cond(ConditionFlag.WatchingCutscene)||Cond(ConditionFlag.WatchingCutscene78)||Cond(ConditionFlag.OccupiedInCutSceneEvent);
    private static bool Loading=>Cond(ConditionFlag.BetweenAreas)||Cond(ConditionFlag.BetweenAreas51);
    private static bool QuestEvent=>Cond(ConditionFlag.OccupiedInQuestEvent)||Cond(ConditionFlag.OccupiedInEvent)||Cond(ConditionFlag.Occupied);
    private static bool MayRead=>Service.PlayerState.IsLoaded&&Service.PlayerState.ContentId!=0&&Service.ClientState.IsLoggedIn&&
         !Service.ClientState.IsPvP&&!Service.ClientState.IsGPosing&&!Cond(ConditionFlag.DutyRecorderPlayback)&&
         !Cond(ConditionFlag.LoggingOut)&&!Loading&&Service.ObjectTable.LocalPlayer is {IsDead:false};
    private static bool SafeToDisplay=>MayRead&&!Watching&&!QuestEvent&&!Cond(ConditionFlag.InCombat)&&!Service.GameGui.GameUiHidden;
    private static unsafe bool RedoVisible()
    {
        // Explicit UI signal for New Game+ when available. Independently,
        // IsQuestComplete excludes historically completed active quests.
        var ptr=(AtkUnitBase*)Service.GameGui.GetAddonByName("QuestRedoHud").Address;
        return ptr!=null&&ptr->IsVisible;
    }
    private unsafe void OnSkipPre(AddonEvent _,AddonArgs args)
    {
        pendingYes=null;
        if(disposed||!options.StoryRecap||!model.Pending||!Watching||
           args is not AddonReceiveEventArgs e||e.AtkEventType!=AddonEventType.ButtonClick||e.AtkEvent==0||e.Addon.Address==0||e.PreventOriginalRequested)return;
        try
        {
            var addon=(AddonSelectYesno*)e.Addon.Address;
            var cut=AgentCutscene.Instance();
            if(cut==null||addon->YesButton==null||addon->YesButton->OwnerNode==null)return;
            var ev=(AtkEvent*)e.AtkEvent;
            // No assumed eventParam or Japanese prompt analysis. Only the
            // exact game agent's dialog ID and the actual Yes-button node.
            var evidence=new SkipConfirmationEvidence(Watching,cut->SkipDialogAddonId,addon->Id,cut->SkipCallback!=null,
                addon->IsVisible,addon->YesButton->IsEnabled,true,(nint)addon->YesButton->OwnerNode,(nint)ev->Target);
            if(evidence.Matches)pendingYes=(e.Addon.Address,e.AtkEvent,e.EventParam);
        }
        catch{pendingYes=null;}
    }
    private void OnSkipPost(AddonEvent _,AddonArgs args)
    {
        var pending=pendingYes;pendingYes=null;
        if(disposed||!options.StoryRecap||pending==null||args is not AddonReceiveEventArgs e||
            e.PreventOriginalRequested||e.AtkEventType!=AddonEventType.ButtonClick)return;
        // No dereference after the original may have closed the addon. This
        // records processing the Yes-click, not proof of a completed skip.
        if(pending.Value==(e.Addon.Address,e.AtkEvent,e.EventParam))model.ConfirmSkipOperation();
    }

    private unsafe JournalFrame Snapshot()
    {
        ulong who=Service.PlayerState.IsLoaded&&Service.ClientState.IsLoggedIn&&!Cond(ConditionFlag.LoggingOut)?Service.PlayerState.ContentId:0;
        bool watching=Watching,questEvent=QuestEvent;
        if(who==0||!MayRead||watching)
            return new(who,watching,questEvent,false,false,[],new HashSet<uint>());
        var manager=QuestManager.Instance();
        if(manager==null)return new(who,watching,questEvent,false,false,[],new HashSet<uint>());
        List<JournalQuestState> active=[];
        HashSet<uint> complete=[];
        foreach(ref var work in manager->NormalQuests)
        {
            if(work.QuestId==0)continue;
            uint id=(uint)work.QuestId|0x10000u;
            bool done=QuestManager.IsQuestComplete(id);
            if(done)complete.Add(id);
            // The game's own Hidden flags suppress entries not in the journal.
            if(!work.IsHidden)active.Add(new(id,work.Sequence,done));
        }
        foreach(uint id in model.WatchedIds)
            if(QuestManager.IsQuestComplete(id))complete.Add(id);
        return new(who,watching,questEvent,true,SafeToDisplay,active,complete);
    }
    private unsafe JournalEntry? ReadEntry(JournalDelta delta)
    {
        try
        {
            // Recheck progress at the read boundary (no future row, no stale
            // login, no repeatable quest). The proof is from QuestManager.
            if(!SafeToDisplay||RedoVisible()||Service.PlayerState.ContentId!=model.Character)return null;
            var manager=QuestManager.Instance();if(manager==null)return null;
            if(delta.Kind==JournalDeltaKind.Completed)
            {
                if(manager->IsQuestAccepted(delta.QuestId)||!QuestManager.IsQuestComplete(delta.QuestId))return null;
            }
            else
            {
                if(delta.Sequence is <1 or >QuestJournalText.MaxStage||QuestManager.IsQuestComplete(delta.QuestId))return null;
                var current=manager->GetQuestById((ushort)(delta.QuestId&0xFFFF));
                if(current==null||current->IsHidden||current->Sequence!=delta.Sequence)return null;
            }
            var quest=Service.LuminaGameData.GetExcelSheet<Quest>(Language.Japanese)?.GetRowOrDefault(delta.QuestId);
            if(quest is not {} q||q.IsRepeatable||q.JournalGenre.RowId==0)return null;
            var script=q.Id.ExtractText().Trim();
            var path=QuestJournalText.SheetPath(script);if(path==null)return null;
            var sheet=Service.LuminaGameData.GetExcelSheet<RawRow>(Language.Japanese,path);
            if(sheet==null||sheet.Language!=Language.Japanese||sheet.Columns.Count!=2)return null;
            var result=QuestJournalText.Select(delta,stage=>
            {
                if(!sheet.TryGetRow((uint)stage,out var row))return new(JournalTextState.Missing,"");
                var key=row.ReadStringColumn(0).ExtractText();
                return QuestJournalText.Decode(script,stage,key,()=>row.ReadStringColumn(1));
            });
            if(result.State!=JournalTextState.Available)return null;
            var name=q.Name.ExtractText().Trim();
            return new(delta.QuestId,string.IsNullOrWhiteSpace(name)?"クエスト":name,delta.Kind,result.Text);
        }
        catch{return null;}
    }
    internal void Update()
    {
        if(disposed)return;
        if(!options.StoryRecap){model.Reset();view.Reset();pendingYes=null;nextPoll=0;return;}
        long now=Environment.TickCount64;
        bool watching=Watching;view.Tick(now,watching);
        if(now<nextPoll)return;
        nextPoll=now+120;
        try
        {
            if(Service.ClientState.IsPvP||Service.ClientState.IsGPosing||Cond(ConditionFlag.DutyRecorderPlayback)||RedoVisible())
            {model.Reset();view.Reset();pendingYes=null;return;}
            var frame=Snapshot();
            if(frame.Character!=model.Character){view.Reset();pendingYes=null;}
            var capture=model.Observe(now,frame);
            if(capture!=null)
            {
                var recap=view.Accept(capture,now,options.StoryRecapAllMovies,options.StoryRecapSeconds);
                model.SetResultStatus(recap==null?"新しいジャーナル本文を安全に取得できませんでした。":"直近のジャーナル更新を取得しました。");
            }
        }
        catch
        {
            // No game text, character details or quest IDs in logs, no guesses.
            model.Reset();view.Reset();pendingYes=null;
        }
    }
    internal void Toggle(){if(options.StoryRecap&&SafeToDisplay)view.Toggle();}
    internal bool DrawSettings()
    {
        bool changed=ImGui.Checkbox("ムービー後のジャーナル更新を取得",ref options.StoryRecap);
        ImGui.TextWrapped("ゲーム内の日本語ジャーナルの新しく確定した段階のみ表示します。ムービーの台詞や要約を推測する機能ではありません。");
        if(!options.StoryRecap)return changed;
        changed|=ImGui.Checkbox("スキップ以外のムービー終了後も自動表示",ref options.StoryRecapAllMovies);
        changed|=ImGui.SliderInt("自動表示秒数（0で手動のみ）",ref options.StoryRecapSeconds,0,90);
        ImGui.TextWrapped(subscribed?"スキップ確認で「はい」のクリックが確認できた回は自動表示します。確認を取得できない場合も、次のボタンや /fantasia recap から再読できます。":"スキップ確認の検出は利用できません。すべてのムービー後の表示または手動表示を使用してください。");
        ImGui.TextWrapped(model.Status);
        ImGui.BeginDisabled(view.Latest==null||!SafeToDisplay);
        if(ImGui.Button("直近のジャーナル更新を読む"))view.Show();
        ImGui.EndDisabled();
        ImGui.TextDisabled("本文・クエスト履歴の保存や外部送信は行いません。");
        return changed;
    }
    internal void Draw()
    {
        if(!options.StoryRecap||!view.Open||view.Latest is not {} recap||!SafeToDisplay||
            Service.PlayerState.ContentId!=model.Character)return;
        if(!QuestRecapWindow.Draw(recap))view.Close();
    }
    private void Unsubscribe()
    {
        try{Service.AddonLifecycle.UnregisterListener(AddonEvent.PreReceiveEvent,"SelectYesno",OnSkipPre);}catch{}
        try{Service.AddonLifecycle.UnregisterListener(AddonEvent.PostReceiveEvent,"SelectYesno",OnSkipPost);}catch{}
        subscribed=false;
    }
    public void Dispose(){disposed=true;Unsubscribe();view.Reset();model.Reset();pendingYes=null;}
}
