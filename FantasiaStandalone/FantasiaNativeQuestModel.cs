namespace Fantasia;

internal sealed record NativeQuestCard(uint Id,byte Sequence,string Name,string Objective,string Next,string Place,bool HasTarget,bool Tracked);
internal enum NativeQuestAction { Track,Mark,Move,Start }
internal enum NativeNavTab { Quests,Currents,Automation,Duties }
internal enum NativeNavKind { Quest,FieldCurrent,CurrentQuest,Provider,Duty }
internal enum NativeNavAction { Track,Mark,Move,Start,OpenProvider,ProviderConfig,ProviderJournal,ProviderStop,Map }
internal sealed record NativeNavButton(NativeNavAction Action,string Label,bool Enabled=true);
internal sealed record NativeNavItem(NativeNavKind Kind,uint Id,uint Territory,NativeQuestCard? Quest,bool Accepted,string Title,string Objective,string Next,string Place,IReadOnlyList<NativeNavButton> Buttons);
internal sealed record NativeNavPage(string Header,IReadOnlyList<NativeNavItem> Items);
internal static class NativeQuestModel
{
    public const int PageSize=3;
    public static int PageCount(int count)=>Math.Max(1,(count+PageSize-1)/PageSize);
    public static int ClampPage(int page,int count)=>Math.Clamp(page,0,PageCount(count)-1);
    public static bool SameStage(NativeQuestCard shown,uint actualId,byte actualSequence,bool accepted)
        =>accepted&&shown.Id!=0&&shown.Id==actualId&&shown.Sequence==actualSequence;
    public static bool SameCurrent(uint shownTerritory,uint actualTerritory,uint shownId,uint actualId,bool unlocked)
        =>shownId!=0&&shownTerritory==actualTerritory&&shownId==actualId&&!unlocked;
    public static IReadOnlyList<NativeNavButton> QuestButtons(bool accepted,bool tracked,bool target,bool canStart)
    {
        List<NativeNavButton> buttons=[];
        if(accepted)buttons.Add(new(NativeNavAction.Track,tracked?"追跡解除":"追跡設定"));
        buttons.Add(new(NativeNavAction.Mark,"マーク",target));buttons.Add(new(NativeNavAction.Move,"移動",target));
        if(canStart)buttons.Add(new(NativeNavAction.Start,"自動進行"));
        return buttons;
    }
    public static string Compact(string? text,int max)
    {
        var value=(text??"").Replace('\n',' ').Replace('\r',' ').Trim();
        if(value.Length<=max)return value;
        int n=Math.Max(0,max-1);
        if(n>0&&char.IsHighSurrogate(value[n-1]))n--;
        return value[..n]+"…";
    }
}
