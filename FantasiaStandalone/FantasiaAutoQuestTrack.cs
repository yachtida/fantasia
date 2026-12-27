using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    private readonly QuestAutoTracker _autoQuestTracker=new();
    private long _nextAutoQuestCheck,_questIntentUntil;
    private uint _questIntent;
    private void NoteQuestIntent(uint quest)
    {
        if(quest==0)return;
        _questIntent=quest;_questIntentUntil=Environment.TickCount64+10*60*1000;
    }
    internal unsafe void UpdateAutoTrack(bool force=false)
    {
        if(!options.Navigation||!options.AutoTrackNewQuest)
        {_autoQuestTracker.Reset();_nextAutoQuestCheck=0;return;}
        if(!Service.PlayerState.IsLoaded)
        {
            // Don't turn temporarily unavailable quest memory into an empty quest list.
            // A different content ID triggers a fresh baseline.
            if(Service.PlayerState.ContentId==0)_autoQuestTracker.Reset();
            return;
        }
        if(Service.ClientState.IsPvP||Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.BetweenAreas51])return;
        long now=Environment.TickCount64;
        if(!force&&now<_nextAutoQuestCheck)return;
        _nextAutoQuestCheck=now+200;
        var manager=QuestManager.Instance();if(manager==null)return;
        List<uint> accepted=[];
        foreach(var work in manager->NormalQuests)
        {
            if(work.QuestId==0)continue;
            uint id=0x10000u|work.QuestId;
            if(manager->IsQuestAccepted(id))accepted.Add(id);
        }
        uint preferred=now<=_questIntentUntil?_questIntent:0;
        uint selected=_autoQuestTracker.Observe(Service.PlayerState.ContentId,accepted,preferred);
        if(selected==0)return;
        if(selected==_questIntent){_questIntent=0;_questIntentUntil=0;}
        if(options.SelectedQuestId==selected)return;
        options.SelectedQuestId=selected;save();
        _questMoveStatus="新規受注クエストを追跡："+QuestName(selected);
    }
}
