using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Item = Lumina.Excel.Sheets.Item;
using Quest = Lumina.Excel.Sheets.Quest;
using System.Reflection;

namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    private sealed record RewardGear(Item Item,uint QuestId,uint CofferId,bool Choice);
    private sealed record FreeGear(Item Item,string Source,int Rank,uint QuestId=0,uint CofferId=0,bool Choice=false,bool Locked=false);
    private readonly List<RewardGear> _rewardGear=[];
    private readonly Dictionary<uint,uint[]> _attireCoffers=[];
    private readonly Dictionary<uint,int> _otherCoffers=[];
    private readonly HashSet<uint> _ownedUnresolvedCoffers=[];
    private PropertyInfo? _gearJob;
    private string _rewardGearError="";
    private List<FreeGear> _freeGearSnapshot=[];
    private long _nextFreeGearRead;
    private static readonly InventoryType[] GearContainers=[
        InventoryType.Inventory1,InventoryType.Inventory2,InventoryType.Inventory3,InventoryType.Inventory4,
        InventoryType.ArmoryMainHand,InventoryType.ArmoryOffHand,InventoryType.ArmoryHead,InventoryType.ArmoryBody,
        InventoryType.ArmoryHands,InventoryType.ArmoryLegs,InventoryType.ArmoryFeets,InventoryType.ArmoryEar,
        InventoryType.ArmoryNeck,InventoryType.ArmoryWrist,InventoryType.ArmoryRings
    ];
    private bool EligibleGear(Item item) => item.LevelEquip<=_lastLevel&&CanEquip(item,_gearJob)&&NormalizeSlot(item.EquipSlotCategory.RowId) is >=1 and <=12&&item.LevelItem.RowId>0;
    private void LoadRewardGear(PropertyInfo job)
    {
        _gearJob=job;_nextFreeGearRead=0;_freeGearSnapshot.Clear();_rewardGear.Clear();_attireCoffers.Clear();_otherCoffers.Clear();_rewardGearError="";
        try
        {
            var items=Sheet<Item>()!;
            var english=Service.LuminaGameData.GetExcelSheet<Item>(Lumina.Data.Language.English)!;
            var eligible=new List<GearSetItem>();
            var coffers=new List<(uint Id,string Name)>();
            foreach(var i in english)
            {
                if(i.EquipSlotCategory.RowId==0)
                {
                    if(i.ItemAction.RowId!=0){var name=i.Name.ToString();if(name.Contains(" Coffer (IL ",StringComparison.OrdinalIgnoreCase))coffers.Add((i.RowId,name));}
                    continue;
                }
                if(EligibleGear(i))eligible.Add(new(i.RowId,NormalizeSlot(i.EquipSlotCategory.RowId),(int)i.LevelItem.RowId,i.Name.ToString()));
            }
            foreach(var c in coffers)
            {
                var ids=FantasiaGearLogic.ResolveAttire(c.Name,eligible);
                if(ids.Length>0)_attireCoffers[c.Id]=ids;
                else if(FantasiaGearLogic.CofferIl(c.Name) is int il)_otherCoffers[c.Id]=il;
            }
            var classRewards=Service.LuminaGameData.GetSubrowExcelSheet<QuestClassJobReward>(Lumina.Data.Language.Japanese);
            var seen=new HashSet<(uint Item,uint Quest,uint Coffer,bool Choice)>();
            void AddReward(uint id,uint questId,bool choice)
            {
                if(id==0)return;
                if(items.GetRowOrDefault(id) is Item direct&&EligibleGear(direct)&&seen.Add((id,questId,0,choice)))
                    _rewardGear.Add(new(direct,questId,0,choice));
                if(_attireCoffers.TryGetValue(id,out var contents))
                    foreach(var itemId in contents)
                        if(items.GetRowOrDefault(itemId) is Item piece&&seen.Add((itemId,questId,id,choice)))
                            _rewardGear.Add(new(piece,questId,id,choice));
            }
            foreach(var q in Sheet<Quest>()!)
            {
                if(q.IsRepeatable||q.Festival.RowId!=0||q.Name.ToString().Length==0)continue;
                // Match the current job against both quest class/level alternatives.
                bool Match(uint cat,int level)=>level<=_lastLevel&&(cat==0||Sheet<ClassJobCategory>()?.GetRowOrDefault(cat) is ClassJobCategory category&&job.GetValue(category) is true);
                if(!Match(q.ClassJobCategory0.RowId,q.ClassJobLevel[0])&&
                    !(q.ClassJobCategory1.RowId!=0&&Match(q.ClassJobCategory1.RowId,q.ClassJobLevel[1])))continue;
                if(q.ClassJobRequired.RowId!=0&&q.ClassJobRequired.RowId!=_lastJob)continue;
                for(int i=0;i<q.Reward.Count;i++)
                {
                    var reward=q.Reward[i].RowId;
                    if(reward==0)continue;
                    if((q.ItemRewardType is 1 or 3 or 5) && q.ItemCountReward[i]>0)AddReward(reward,q.RowId,false);
                    else if(q.ItemRewardType==6&&classRewards!=null&&classRewards.TryGetRow(reward,out var rows))
                    {
                        foreach(var row in rows)
                        {
                            if(!row.ClassJobCategory.IsValid||job.GetValue(row.ClassJobCategory.Value) is not true)continue;
                            for(int j=0;j<row.RewardItem.Count;j++)
                                if(row.RewardAmount[j]>0)AddReward(row.RewardItem[j].RowId,q.RowId,false);
                        }
                    }
                }
                for(int i=0;i<q.OptionalItemReward.Count;i++)
                    if(q.OptionalItemCountReward[i]>0)AddReward(q.OptionalItemReward[i].RowId,q.RowId,true);
            }
        }
        catch(Exception e){_rewardGearError="一部の報酬データを取得できません: "+e.GetType().Name;Service.Logger.Error(e,"Fantasia reward gear");}
    }

    private unsafe List<FreeGear> ReadFreeGear(InventoryManager* inv,IReadOnlySet<uint> equipped)
    {
        long now=Environment.TickCount64;
        if(now<_nextFreeGearRead)return _freeGearSnapshot;
        var items=Sheet<Item>()!;
        var result=new List<FreeGear>();
        var own=new HashSet<uint>();_ownedUnresolvedCoffers.Clear();
        foreach(var type in GearContainers)
        {
            var container=inv->GetInventoryContainer(type);
            if(container==null||!container->IsLoaded)continue;
            for(int i=0;i<container->Size;i++)
            {
                var slot=container->GetInventorySlot(i);
                if(slot==null||slot->GetBaseItemId()==0)continue;
                uint id=slot->GetBaseItemId();
                if(!own.Add(id))continue;
                if(_otherCoffers.ContainsKey(id))_ownedUnresolvedCoffers.Add(id);
                if(items.GetRowOrDefault(id) is Item item&&EligibleGear(item)&&!(item.IsUnique&&equipped.Contains(id)))result.Add(new(item,"所持済み装備",0));
                if(_attireCoffers.TryGetValue(id,out var contents))
                    foreach(var piece in contents)
                        if(items.GetRowOrDefault(piece) is Item gear)result.Add(new(gear,"所持済みチェスト",1,CofferId:id));
            }
        }
        var mgr=QuestManager.Instance();
        var states=new Dictionary<uint,int>();
        foreach(var r in _rewardGear)
        {
            if(r.Item.IsUnique&&equipped.Contains(r.Item.RowId))continue;
            if(!states.TryGetValue(r.QuestId,out var state))
            {
                state=-1;
                if(!Complete(r.QuestId)&&Sheet<Quest>()?.GetRowOrDefault(r.QuestId) is Quest q)
                {
                    if(mgr!=null&&mgr->IsQuestAccepted(r.QuestId))state=2;
                    else if(q.QuestLock.Any(p=>p.RowId!=0&&Complete(p.RowId)))state=-1;
                    else
                    {
                        bool previous=FantasiaGearLogic.PrerequisitesMet(q.PreviousQuest.Where(p=>p.RowId!=0).Select(p=>Complete(p.RowId)),q.PreviousQuestJoin);
                        bool duty=FantasiaGearLogic.PrerequisitesMet(q.InstanceContent.Where(p=>p.RowId!=0).Select(p=>UIState.IsInstanceContentCompleted(p.RowId)),q.InstanceContentJoin);
                        state=previous&&duty?3:4;
                    }
                }
                states[r.QuestId]=state;
            }
            if(state<0)continue;
            result.Add(new(r.Item,state==2?"進行中クエスト":state==3?"前提達成済みクエスト":"未解放クエスト",state,r.QuestId,r.CofferId,r.Choice,state==4));
        }
        _freeGearSnapshot=result;_nextFreeGearRead=now+750;
        return result;
    }

    // Return the best free, presently accessible IL per slot to suppress redundant purchases.
    private Dictionary<int,int> DrawFreeGear(List<FreeGear> free,Dictionary<int,Item> current)
    {
        var owned=new Dictionary<int,int>();
        ImGui.TextColored(new Vector4(.45f,.85f,.62f,1),"無料・所持品の更新候補");
        if(_rewardGearError.Length>0)ImGui.TextWrapped(_rewardGearError);
        int count=0;
        foreach(var group in free.GroupBy(x=>NormalizeSlot(x.Item.EquipSlotCategory.RowId)).OrderBy(g=>g.Key))
        {
            if(group.Key==2&&!OffhandAllowed(current))continue;
            current.TryGetValue(group.Key,out var old);
            int existing=old.RowId==0?0:(int)old.LevelItem.RowId;
            var have=group.Where(x=>x.Rank<=1&&Improves(x.Item,old))
                .OrderByDescending(x=>x.Item.LevelItem.RowId).ThenBy(x=>x.Rank).FirstOrDefault();
            int best=have==null?existing:(int)have.Item.LevelItem.RowId;
            var quest=group.Where(x=>x.Rank is 2 or 3&&Improves(x.Item,old,best))
                .OrderByDescending(x=>x.Item.LevelItem.RowId).ThenBy(x=>x.Rank).ThenBy(x=>x.Choice).FirstOrDefault();
            if(have!=null){DrawFreeOffer(have,old,count++);owned[group.Key]=best;}
            if(quest!=null)
            {
                DrawFreeOffer(quest,old,count++);
                // Selection rewards and merely reachable quests are alternatives, not guaranteed inventory.
                if(quest.Rank==2&&!quest.Choice)owned[group.Key]=Math.Max(best,(int)quest.Item.LevelItem.RowId);
            }
        }
        if(count==0)ImGui.TextDisabled("取得済み装備・確認できた無料報酬に現在の更新候補なし。");
        if(_showLocked)
        {
            if(ImGui.CollapsingHeader("未解放の無料報酬"))
                foreach(var group in free.Where(x=>x.Locked).GroupBy(x=>NormalizeSlot(x.Item.EquipSlotCategory.RowId)).OrderBy(g=>g.Key))
                {
                    if(group.Key==2&&!OffhandAllowed(current))continue;
                    current.TryGetValue(group.Key,out var old);
                     var next=group.Where(x=>Improves(x.Item,old,owned.GetValueOrDefault(group.Key))).OrderByDescending(x=>x.Item.LevelItem.RowId).FirstOrDefault();
                    if(next!=null)DrawFreeOffer(next,old,count++);
                }
        }
        if(_ownedUnresolvedCoffers.Count>0&&ImGui.CollapsingHeader("所持しているその他の装備チェスト（中身未確認）"))
            foreach(var id in _ownedUnresolvedCoffers.OrderByDescending(id=>_otherCoffers[id]))
                ImGui.TextWrapped((Sheet<Item>()?.GetRowOrDefault(id)?.Name.ToString()??$"Item #{id}")+" / 装備条件・中身はゲーム内で確認");
        ImGui.Separator();
        return owned;
    }

    private static void DrawFreeOffer(FreeGear row,Item old,int idx)
    {
        ImGui.PushID("free"+idx);
        int before=old.RowId==0?0:(int)old.LevelItem.RowId;
        ImGui.TextColored(row.Locked?new Vector4(.9f,.65f,.35f,1):new Vector4(.45f,.85f,.62f,1),
            $"{FantasiaGearLogic.SlotName(NormalizeSlot(row.Item.EquipSlotCategory.RowId))}：{row.Item.Name}  IL {before} → {row.Item.LevelItem.RowId}");
        var stat=Service.PlayerState.ClassJob.Value.PrimaryStat;
        string statName=stat switch{1=>"STR",2=>"DEX",4=>"INT",5=>"MND",_=>"主能力"};
        int current=old.RowId==0?0:Primary(old,stat);
        int next=Primary(row.Item,stat);
        if(next!=0||current!=0)ImGui.TextDisabled($"{statName} {current} → {next}");
        ImGui.TextWrapped($"{row.Source} / 詩学交換不要"+(row.Choice?"（選択報酬・1種類選択）":""));
        if(row.CofferId!=0)ImGui.TextWrapped("チェスト: "+(Sheet<Item>()?.GetRowOrDefault(row.CofferId)?.Name.ToString()??row.CofferId.ToString()));
        if(row.QuestId!=0&&Sheet<Quest>()?.GetRowOrDefault(row.QuestId) is Quest q)
        {
            ImGui.TextWrapped("クエスト: "+q.Name.ToString()+(row.Rank==3?"（受注条件はゲーム内で確認）":""));
            if(row.Locked)foreach(var p in q.PreviousQuest)if(p.RowId!=0&&!Complete(p.RowId))ImGui.TextWrapped("前提候補: "+QuestName(p.RowId));
            if(q.IssuerLocation.IsValid)MapButton(q.IssuerLocation.Value,"reward");
        }
        ImGui.Separator();ImGui.PopID();
    }
}
