using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Quest=Lumina.Excel.Sheets.Quest;
using System.Reflection;

namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    // Read the game's own Scenario Guide, rather than guessing from titles or
    // scanning every quest in the game. The agent has primary and secondary
    // job-quest slots, including class/job and role quests displayed by the game.
    private unsafe IReadOnlyList<ushort> ScenarioJobQuestIds()
    {
        if(!Service.PlayerState.IsLoaded)return [];
        var agent=AgentScenarioTree.Instance();
        if(agent==null||agent->Data==null)return [];
        return agent->Data->JobQuestIds.ToArray();
    }

    private unsafe int? AvailableJobQuestLevel(Quest q)
    {
        var manager=QuestManager.Instance();
        if(manager==null||UIState.Instance()==null||q.IsRepeatable||q.Festival.RowId!=0||q.Name.ToString().Length==0)return null;
        uint job=Service.PlayerState.ClassJob.RowId;
        int level=Service.PlayerState.Level;
        // The native guide may not have refreshed immediately after a job swap.
        // Check the actual active class, level and quest restrictions as well.
        string abbreviation=Service.LuminaGameData.GetExcelSheet<ClassJob>(Lumina.Data.Language.English)?.GetRowOrDefault(job)?.Abbreviation.ToString()??"";
        var property=typeof(ClassJobCategory).GetProperty(abbreviation,BindingFlags.Public|BindingFlags.Instance);
        bool Match(uint category)=>category==0||property!=null&&Sheet<ClassJobCategory>()?.GetRowOrDefault(category) is ClassJobCategory row&&property.GetValue(row) is true;
        int? required=NativeQuestModel.JobQuestLevel(level,job,q.ClassJobRequired.RowId,
            q.ClassJobLevel[0],Match(q.ClassJobCategory0.RowId),
            q.ClassJobLevel[1],q.ClassJobCategory1.RowId!=0&&Match(q.ClassJobCategory1.RowId));
        bool locked=q.QuestLock.Any(x=>x.RowId!=0&&Complete(x.RowId));
        bool previous=FantasiaGearLogic.PrerequisitesMet(q.PreviousQuest.Where(x=>x.RowId!=0).Select(x=>Complete(x.RowId)),q.PreviousQuestJoin);
        bool duty=FantasiaGearLogic.PrerequisitesMet(q.InstanceContent.Where(x=>x.RowId!=0).Select(x=>UIState.IsInstanceContentCompleted(x.RowId)),q.InstanceContentJoin);
        return NativeQuestModel.JobQuestAvailable(manager->IsQuestAccepted(q.RowId),Complete(q.RowId),locked,previous,duty,required)?required:null;
    }

    private unsafe List<NativeNavItem> AvailableJobQuestItems()
    {
        var result=new List<NativeNavItem>();
        if(!Service.PlayerState.IsLoaded)return result;
        foreach(uint id in NativeQuestModel.OfferedJobQuestIds(ScenarioJobQuestIds(),_=>true))
        {
            if(Sheet<Quest>()?.GetRowOrDefault(id) is not Quest q||AvailableJobQuestLevel(q) is not int level)continue;
            QuestGuidePoint point=q.IssuerLocation.IsValid?Point(q.IssuerLocation.Value):default;
            bool target=point.Valid;
            var card=new NativeQuestCard(id,0,q.Name.ToString(),$"ジョブクエスト Lv{level}：未受注・受注可能","受注後は進行中に表示",
                target?QuestPointText(point):"受注地点不明",target,false);
            result.Add(new(NativeNavKind.Quest,id,0,card,false,$"【受注可】Lv{level} {card.Name}",card.Objective,card.Next,card.Place,
                NativeQuestModel.QuestButtons(false,false,target,false)));
        }
        return result;
    }

    private unsafe void NativeAvailableJobQuestCommand(NativeNavItem item,NativeNavAction action)
    {
        // Revalidate against the current job and scenario guide rather than
        // navigating to an obsolete issuer after a job swap or acceptance.
        if(item.Quest is not {} card||action is not (NativeNavAction.Mark or NativeNavAction.Move)||
            !NativeQuestModel.OfferedJobQuestIds(ScenarioJobQuestIds(),_=>true).Contains(card.Id)||
            Sheet<Quest>()?.GetRowOrDefault(card.Id) is not Quest q||AvailableJobQuestLevel(q)==null)
        {_questMoveStatus="ジョブクエストの状況が変わりました。再選択してください。";return;}
        QuestGuidePoint point=q.IssuerLocation.IsValid?Point(q.IssuerLocation.Value):default;
        if(!point.Valid){_questMoveStatus="受注地点を確認できません。";return;}
        NoteQuestIntent(q.RowId);
        if(action==NativeNavAction.Mark)
            _questMoveStatus=FlagQuestPoint(ResolveNpc(point),true)?"受注地点に旗を設定しました。":"旗を設定できませんでした。";
        else MoveQuestPoint(point,q.RowId,0);
    }

    private void DrawAvailableJobQuests()
    {
        var items=AvailableJobQuestItems();
        if(items.Count==0)return;
        ImGui.TextColored(new Vector4(.85f,.75f,.4f,1),$"受注可能なジョブクエスト {items.Count}件");
        foreach(var item in items)
        {
            ImGui.PushID($"jobquest-{item.Id}");
            ImGui.Separator();
            ImGui.TextWrapped(item.Title);
            ImGui.TextDisabled(item.Place);
            ImGui.BeginDisabled(item.Quest?.HasTarget!=true);
            if(ImGui.SmallButton("受注地点をマーク"))NativeNavCommand(item,NativeNavAction.Mark);
            ImGui.SameLine();
            if(ImGui.SmallButton("受注地点へ移動"))NativeNavCommand(item,NativeNavAction.Move);
            ImGui.EndDisabled();
            ImGui.PopID();
        }
    }
}
