using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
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

    private QuestGuidePoint VerifiedArrivalPoint(QuestGuidePoint original,QuestGuidePoint resolved)
    {
        if(original.PreciseElevation||original.IsArea||!original.Valid||original.InteractionId==0||
            !resolved.PreciseElevation||Service.ClientState.TerritoryType!=original.Territory||
            Service.ClientState.MapId!=original.Map)return original;
        List<ArrivalObject> candidates=[];
        foreach(var obj in Service.ObjectTable)
            if(obj.BaseId==original.InteractionId&&obj.Address!=0)
                candidates.Add(new(obj.BaseId,IsQuestInteractionKind(obj,original.InteractionId),obj.IsTargetable,obj.Position));
        return FantasiaArrivalTarget.ConfirmsResolvedPoint(original.InteractionId,original.Position,resolved.Position,candidates)?resolved:original;
    }

    // Capture the exact quest stage or uncollected current at the user click.
    // Re-check that state at the one and only interaction attempt.
    private unsafe (Func<ArrivalInteractionResult>? Attempt,string Reason) CreateArrivalInteraction(
        QuestGuidePoint original,QuestGuidePoint exact,uint questId,byte sequence,uint windId)
    {
        if(!options.AutoInteract||questId==0&&windId==0)return (null,"");
        if(!exact.Valid||!exact.PreciseElevation||exact.IsArea)
            return (null,"目的の正確な座標を確認できないため、到着後の操作は手動になります。");
        if(exact.InteractionId==0||exact.AutoInteractBlocked)
            return (null,"安全なインタラクト対象IDが確定していない、または対象外の目的です。");
        if(!Service.PlayerState.IsLoaded||Service.PlayerState.ContentId==0)
            return (null,"プレイヤー情報を確認できないため、自動インタラクトは無効です。");
        uint id=exact.InteractionId;
        bool npc=Sheet<ENpcBase>()?.GetRowOrDefault(id) is not null;
        bool eobj=Sheet<EObj>()?.GetRowOrDefault(id) is not null;
        if(npc==eobj||windId!=0&&(!eobj||Sheet<EObj>()?.GetRowOrDefault(id)?.Data.RowId!=windId))
            return (null,"対象NPC・イベントオブジェクト・風脈IDを確認できないため、手動で調べてください。");
        ulong owner=Service.PlayerState.ContentId;
        bool accepted=false;
        if(questId!=0)
        {
            var mgr=QuestManager.Instance();
            if(mgr==null||Complete(questId))return (null,"クエストが完了済み、または状態を確認できません。");
            accepted=mgr->IsQuestAccepted(questId);
            if(accepted&&QuestManager.GetQuestSequence(questId)!=sequence||!accepted&&sequence!=0)
                return (null,"クエストの進行段階が一致しないため、自動インタラクトは無効です。");
        }
        var ground=new ArrivalGroundStability();
        return (()=>AttemptArrivalInteraction(original,exact,questId,sequence,windId,owner,accepted,npc,ground),"");
    }

    private static unsafe bool ArrivalGrounded(IGameObject player)
    {
        bool transition=Service.Condition[ConditionFlag.Mounted]||
            Service.Condition[ConditionFlag.RidingPillion]||Service.Condition[ConditionFlag.InFlight]||
            Service.Condition[ConditionFlag.MountOrOrnamentTransition]||
            Service.Condition[ConditionFlag.Jumping]||Service.Condition[ConditionFlag.Jumping61]||
            Service.Condition[ConditionFlag.Casting]||Service.Condition[ConditionFlag.Casting87];
        // MTR uses these native movement flags as well as the Dalamud flags
        // to decide if it has actually landed. Missing native state is not consent
        // to send an interaction. Wait for a stable, grounded player.
        bool grounded=false;
        if(!transition)
        {
            var native=Control.GetLocalPlayer();
            grounded=native!=null&&(nint)native==player.Address&&!native->MoveController.IsFlying()&&!native->IsJumping();
        }
        return grounded;
    }

    private unsafe ArrivalInteractionResult AttemptArrivalInteraction(
        QuestGuidePoint original,QuestGuidePoint exact,uint questId,byte sequence,uint windId,
        ulong owner,bool accepted,bool npc,ArrivalGroundStability ground)
    {
        static ArrivalInteractionResult Stop(string text)=>new(ArrivalInteractionOutcome.Stop,text);
        static ArrivalInteractionResult Wait(string text)=>new(ArrivalInteractionOutcome.Wait,text);
        var player=Service.ObjectTable.LocalPlayer;
        // Never interact during combat, duty, cutscene/dialogue, player movement,
        // teleport or a different character/map. Do not turn an interaction into
        // a menu click or automatically advance dialogue.
        if(!options.Navigation||!options.AutoInteract||questionable.Running)
            return Stop("探索・自動インタラクト無効、または別のクエスト移動のため中止しました。");
        if(!Service.PlayerState.IsLoaded||Service.PlayerState.ContentId!=owner||player==null||
            Service.ClientState.TerritoryType!=exact.Territory||Service.ClientState.MapId!=exact.Map)
            return Stop("キャラクターまたは目的のエリア・地図が一致しないため自動インタラクトを中止しました。");
        if(Service.ClientState.IsPvP||Service.Condition[ConditionFlag.InCombat]||
            Service.Condition[ConditionFlag.BoundByDuty]||Service.Condition[ConditionFlag.BoundByDuty56]||
            Service.Condition[ConditionFlag.BoundByDuty95]||Service.Condition[ConditionFlag.Unconscious])
            return Stop("戦闘・コンテンツ中、または行動不能のため自動インタラクトを中止しました。");
        if(Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||
            Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]||Service.Condition[ConditionFlag.OccupiedInEvent]||
            Service.Condition[ConditionFlag.OccupiedInQuestEvent]||Service.Condition[ConditionFlag.BetweenAreas]||
            Service.Condition[ConditionFlag.BetweenAreas51]||Service.Condition[ConditionFlag.Diving])
            return Stop("会話・イベント・ロード・潜水中のため自動インタラクトを中止しました。");
        if(FantasiaSuite.MovementInput())
            return Stop("プレイヤーの移動入力を検出したため自動インタラクトを中止しました。");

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
        if(!ground.Ready(Environment.TickCount64,ArrivalGrounded(player)))
            return Wait("降機・飛行・ジャンプ・詠唱の終了と地上での安定を待っています…");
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
        // MTR PathToInteractable with range 0 uses the game-native range check.
        // Its successfully completed path can end more than 4.5y from an NPC's
        // center. Use that same authority, not a second center-distance limit.
        var events=EventFramework.Instance();
        var nativePlayer=(NativeGameObject*)player.Address;
        if(events==null||nativePlayer==null)return Wait("ゲーム側のインタラクト範囲を確認できません");
        int selected=FantasiaArrivalTarget.Pick(exact.InteractionId,exact.Position,player.Position,candidates,i=>
        {
            var native=(NativeGameObject*)actual[i].Address;
            return native!=null&&actual[i].IsTargetable&&events->CheckInteractRange(nativePlayer,native,1,false);
        });
        if(selected==-2)return Stop("同じIDの対象が複数あるため自動インタラクトを中止しました。");
        if(selected==-3)return Wait("対象は見つかりましたが、同一階層またはインタラクト範囲内であることを確認できません");
        if(selected<0)return Wait("到着しました。指定したNPC・オブジェクトの読み込み待ち");
        var target=actual[selected];
        var targetSystem=TargetSystem.Instance();
        if(targetSystem==null||target.Address==0||!target.IsTargetable)return Stop("対象にアクセスできません。手動で操作してください。");
        // Native object lookup can coincide with a condition change. Check
        // the story latch and actual ground again immediately before sending.
        if(currentMove.StoryProtected||Service.Condition[ConditionFlag.InCombat]||
            Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.BetweenAreas51]||
            Service.Condition[ConditionFlag.OccupiedInEvent]||Service.Condition[ConditionFlag.Occupied]||
            FantasiaSuite.MovementInput())return Stop("操作状態が変化したため自動インタラクトを中止しました。");
        if(!ground.Ready(Environment.TickCount64,ArrivalGrounded(player)))
            return Wait("地上で操作できる状態を待っています…");
        // Use the game's normal interaction with line-of-sight checking.
        // No retries, menu automation, choice selection or combat actions.
        targetSystem->InteractWithObject((NativeGameObject*)target.Address,true);
        return new(ArrivalInteractionOutcome.Sent,"対象へのインタラクトを1回実行しました。反応しない場合や続きの操作は手動で行ってください。");
    }
}
