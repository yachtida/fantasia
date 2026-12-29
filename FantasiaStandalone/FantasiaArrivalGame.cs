using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using NativeGameObject=FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using Lumina.Excel.Sheets;
using GamePlayer=FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;
using ObjectKind=Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    private static bool IsQuestInteractionKind(IGameObject obj,uint id) =>
        obj.ObjectKind==ObjectKind.EventNpc&&Sheet<ENpcBase>()?.GetRowOrDefault(id) is not null ||
        obj is IEventObj&&Sheet<EObj>()?.GetRowOrDefault(id) is not null;

    // Capture the exact quest stage or uncollected current at the user click.
    // Re-check that state at the one and only interaction attempt.
    private unsafe Func<ArrivalInteractionResult>? CreateArrivalInteraction(
        QuestGuidePoint original,QuestGuidePoint exact,uint questId,byte sequence,uint windId)
    {
        if(!options.AutoInteract||!exact.Valid||!exact.PreciseElevation||exact.IsArea||
            exact.InteractionId==0||exact.AutoInteractBlocked||!Service.PlayerState.IsLoaded||
            Service.PlayerState.ContentId==0||questId==0&&windId==0)return null;
        uint id=exact.InteractionId;
        bool npc=Sheet<ENpcBase>()?.GetRowOrDefault(id) is not null;
        bool eobj=Sheet<EObj>()?.GetRowOrDefault(id) is not null;
        if(npc==eobj||windId!=0&&(!eobj||Sheet<EObj>()?.GetRowOrDefault(id)?.Data.RowId!=windId))return null;
        ulong owner=Service.PlayerState.ContentId;
        bool accepted=false;
        if(questId!=0)
        {
            var mgr=QuestManager.Instance();
            if(mgr==null||Complete(questId))return null;
            accepted=mgr->IsQuestAccepted(questId);
            if(accepted&&QuestManager.GetQuestSequence(questId)!=sequence||!accepted&&sequence!=0)return null;
        }
        return ()=>AttemptArrivalInteraction(original,exact,questId,sequence,windId,owner,accepted,npc);
    }

    private unsafe ArrivalInteractionResult AttemptArrivalInteraction(
        QuestGuidePoint original,QuestGuidePoint exact,uint questId,byte sequence,uint windId,
        ulong owner,bool accepted,bool npc)
    {
        static ArrivalInteractionResult Stop(string text)=>new(ArrivalInteractionOutcome.Stop,text);
        static ArrivalInteractionResult Wait(string text)=>new(ArrivalInteractionOutcome.Wait,text);
        var player=Service.ObjectTable.LocalPlayer;
        // Never interact during combat, duty, cutscene/dialogue, player movement,
        // teleport or a different character/map. Do not turn an interaction into
        // a menu click or automatically advance dialogue.
        if(!options.Navigation||!options.AutoInteract||questionable.Running||
            !Service.PlayerState.IsLoaded||Service.PlayerState.ContentId!=owner||player==null||
            Service.ClientState.TerritoryType!=exact.Territory||Service.ClientState.MapId!=exact.Map||
            Service.ClientState.IsPvP||Service.Condition[ConditionFlag.InCombat]||
            Service.Condition[ConditionFlag.BoundByDuty]||Service.Condition[ConditionFlag.BoundByDuty56]||
            Service.Condition[ConditionFlag.BoundByDuty95]||Service.Condition[ConditionFlag.Unconscious]||
            Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||
            Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||Service.Condition[ConditionFlag.OccupiedInEvent]||
            Service.Condition[ConditionFlag.OccupiedInQuestEvent]||Service.Condition[ConditionFlag.BetweenAreas]||
            Service.Condition[ConditionFlag.BetweenAreas51]||Service.Condition[ConditionFlag.Diving]||
            FantasiaSuite.MovementInput())return Stop("自動インタラクトを中止しました。必要な操作は手動で行ってください。");

        if(questId!=0)
        {
            var mgr=QuestManager.Instance();
            if(mgr==null||Complete(questId)||mgr->IsQuestAccepted(questId)!=accepted||
                accepted&&QuestManager.GetQuestSequence(questId)!=sequence)
                return Stop("クエストが進行したため自動インタラクトを中止しました。");
            if(accepted)
            {
                var tracked=TrackedQuestPoints(questId,sequence);
                if(tracked.Found&&!tracked.Points.Any(p=>p==original||p.Territory==original.Territory&&p.Map==original.Map&&
                    p.InteractionId==original.InteractionId&&Vector3.DistanceSquared(p.Position,original.Position)<1f))
                    return Stop("選択した目的が更新されたため自動インタラクトを中止しました。");
            }
        }
        if(windId!=0)
        {
            var state=GamePlayer.Instance();
            if(state==null||state->IsAetherCurrentUnlocked(windId))return Stop("風脈は取得済み、または状態を確認できません。");
        }
        if(Service.Condition[ConditionFlag.Mounted]||Service.Condition[ConditionFlag.RidingPillion]||
            Service.Condition[ConditionFlag.InFlight]||Service.Condition[ConditionFlag.MountOrOrnamentTransition]||
            Service.Condition[ConditionFlag.Casting]||Service.Condition[ConditionFlag.Casting87])
            return Wait("降機・操作可能な状態を待っています…");
        if(Service.Condition[ConditionFlag.Occupied])return Stop("他の操作中のため自動インタラクトを中止しました。");

        List<IGameObject> actual=[];
        List<ArrivalObject> candidates=[];
        foreach(var obj in Service.ObjectTable)
        {
            if(obj.BaseId!=exact.InteractionId||obj.Address==0)continue;
            bool correctKind=npc?obj.ObjectKind==ObjectKind.EventNpc:obj is IEventObj;
            if(!correctKind)continue;
            actual.Add(obj);candidates.Add(new(obj.BaseId,correctKind,obj.IsTargetable,obj.Position));
        }
        int selected=FantasiaArrivalTarget.Pick(exact.InteractionId,exact.Position,player.Position,candidates);
        if(selected==-2)return Stop("同じIDの対象が複数あるため自動インタラクトを中止しました。");
        if(selected<0)return Wait("到着しました。指定した対象の読み込み・範囲を確認中…");
        var target=actual[selected];
        var targetSystem=TargetSystem.Instance();
        if(targetSystem==null||target.Address==0||!target.IsTargetable)return Stop("対象にアクセスできません。手動で操作してください。");
        // Use the game's normal interaction with line-of-sight checking.
        // No retries, menu automation, choice selection or combat actions.
        targetSystem->InteractWithObject((NativeGameObject*)target.Address,true);
        return new(ArrivalInteractionOutcome.Sent,"対象へのインタラクトを1回実行しました。反応しない場合や続きの操作は手動で行ってください。");
    }
}
