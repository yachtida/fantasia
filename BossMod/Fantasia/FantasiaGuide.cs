using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using System.Reflection;
using Item = Lumina.Excel.Sheets.Item;
using Quest = Lumina.Excel.Sheets.Quest;
using Level = Lumina.Excel.Sheets.Level;
using Map = Lumina.Excel.Sheets.Map;
using GamePlayer = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace BossMod;

internal sealed class FantasiaGuide(FantasiaCurrentMove currentMove)
{
    private static ExcelSheet<T>? Sheet<T>() where T:struct,IExcelRow<T> => Service.LuminaGameData.GetExcelSheet<T>(Lumina.Data.Language.Japanese);
    private sealed record Offer(Item Item, uint Cost, string Shop, uint ShopId, uint Quest, uint ListingQuest, uint Content, bool ContentComplete, uint Achievement);
    private readonly List<Offer> _offers = [];
    private readonly Dictionary<uint, string> _npcByShop = [];
    private readonly Dictionary<uint, Level> _locationByShop = [];
    private bool _loaded;
    private uint _lastJob;
    private int _lastLevel;
    private string _gearError = "";
    private string _dutySearch = "";
    private bool _showLocked = true;
    private static bool Complete(uint quest) => quest==0 || QuestManager.IsQuestComplete(quest);
    private static string QuestName(uint quest)
    {
        if(quest==0)return "なし";
        return Sheet<Quest>()?.GetRowOrDefault(quest)?.Name.ToString()??$"Quest #{quest}";
    }
    private static int NormalizeSlot(uint slot) => slot==13?1:(int)slot;
    private static bool CanEquip(Item item, PropertyInfo? job)
    {
        if(job==null || !item.ClassJobCategory.IsValid || item.EquipSlotCategory.RowId==0 || item.IsPvP)return false;
        return job.GetValue(item.ClassJobCategory.Value) is true;
    }
    private unsafe void LoadGear()
    {
        _loaded=true; _offers.Clear(); _npcByShop.Clear(); _locationByShop.Clear();_gearError="";
        _lastJob=Service.PlayerState.ClassJob.RowId;_lastLevel=Service.PlayerState.Level;
        try
        {
            var jobs=Service.LuminaGameData.GetExcelSheet<ClassJob>(Lumina.Data.Language.English);
            var abbrev=jobs?.GetRowOrDefault(_lastJob)?.Abbreviation.ToString()??"";
            var prop=typeof(ClassJobCategory).GetProperty(abbrev,BindingFlags.Public|BindingFlags.Instance);
            if(prop==null){_gearError="このジョブの装備判定に未対応です。";return;}
            var englishShops=Service.LuminaGameData.GetExcelSheet<SpecialShop>(Lumina.Data.Language.English);
            var shopIds=new HashSet<uint>();
            foreach(var shop in Sheet<SpecialShop>()!)
            {
                var english=englishShops?.GetRowOrDefault(shop.RowId)?.Name.ToString()??"";
                bool poeticsShop=english.Contains("Allagan Tomestones of Poetics",StringComparison.OrdinalIgnoreCase);
                foreach(var listing in shop.Item)
                {
                    uint price=0;bool other=false;
                    foreach(var cost in listing.ItemCosts)
                    {
                        if(cost.CurrencyCost==0)continue;
                        uint currency=cost.ItemCost.RowId;
                        // Currency-type 4 uses index 1 for the first tomestone (Poetics). Verify the named exchange.
                        if(shop.UseCurrencyType==4 && currency==1 && poeticsShop)currency=28;
                        if(currency==28)price+=cost.CurrencyCost;
                        else other=true;
                    }
                    if(price==0||other)continue;
                    foreach(var receive in listing.ReceiveItems)
                    {
                        if(receive.ReceiveCount==0||!receive.Item.IsValid)continue;
                        var item=receive.Item.Value;
                        if(item.LevelEquip>_lastLevel||!CanEquip(item,prop))continue;
                        _offers.Add(new(item,price,shop.Name.ToString(),shop.RowId,shop.Quest.RowId!=0?shop.Quest.RowId:TierQuest(item.LevelEquip),listing.Quest.RowId,shop.RequiredContentFinderCondition.RowId,shop.RequiredContentFinderConditionComplete,listing.AchievementUnlock.RowId));
                        shopIds.Add(shop.RowId);
                    }
                }
            }
            var npcToShop=new Dictionary<uint,List<uint>>();
            foreach(var npc in Sheet<ENpcBase>()!)
            {
                foreach(var data in npc.ENpcData)
                {
                    if(!shopIds.Contains(data.RowId))continue;
                    if(!npcToShop.TryGetValue(npc.RowId,out var list))npcToShop[npc.RowId]=list=[];
                    list.Add(data.RowId);
                    _npcByShop.TryAdd(data.RowId,Sheet<ENpcResident>()?.GetRowOrDefault(npc.RowId)?.Singular.ToString()??"");
                }
            }
            foreach(var loc in Sheet<Level>()!)
            {
                if(loc.Map.RowId==0||!npcToShop.TryGetValue(loc.Object.RowId,out var list))continue;
                foreach(var id in list)_locationByShop.TryAdd(id,loc);
            }
            _offers.Sort((a,b)=>{int cmp=b.Item.LevelItem.RowId.CompareTo(a.Item.LevelItem.RowId);return cmp!=0?cmp:a.Cost.CompareTo(b.Cost);});
        }
        catch(Exception e){_gearError="装備データ取得に失敗: "+e.GetType().Name;Service.Logger.Error(e,"Fantasia gear");}
    }
    // Quest rows from the game-data table: confirmed cap/area milestones.
    private static uint TierQuest(int level) => level switch { 50=>66060, 60=>67191, 70=>68089, 80=>69190, 90=>70000, _=>0 };
    private static unsafe bool Available(Offer offer)
    {
        if(offer.Quest==0||!Complete(offer.Quest)||!Complete(offer.ListingQuest)||offer.Achievement!=0)return false;
        if(offer.Content==0)return true;
        var row=Sheet<ContentFinderCondition>()?.GetRowOrDefault(offer.Content);
        var state=UIState.Instance();
        if(row==null||state==null||row.Value.ContentLinkType!=1)return false;
        return offer.ContentComplete?UIState.IsInstanceContentCompleted(row.Value.Content.RowId):UIState.IsInstanceContentUnlocked(row.Value.Content.RowId);
    }
    private static int Primary(Item item,uint param)
    {
        int value=0;
        for(int i=0;i<item.BaseParam.Count;i++)if(item.BaseParam[i].RowId==param)value+=item.BaseParamValue[i];
        return value;
    }
    public unsafe void DrawGear()
    {
        if(!Service.PlayerState.IsLoaded){ImGui.TextDisabled("ログイン後に利用できます。");return;}
        if(ImGui.Button("現在の装備・詩学交換候補を取得")||(_loaded&&(_lastJob!=Service.PlayerState.ClassJob.RowId||_lastLevel!=Service.PlayerState.Level)))LoadGear();
        ImGui.SameLine(); ImGui.Text($"Lv {Service.PlayerState.Level}");
        if(!_loaded){ImGui.TextWrapped("実際のゲームデータから、現在のジョブで装備可能な詩学交換品を読み込みます。");return;}
        if(_gearError!=""){ImGui.TextWrapped(_gearError);return;}
        var inv=InventoryManager.Instance();if(inv==null)return;
        var equipped=inv->GetInventoryContainer(InventoryType.EquippedItems);if(equipped==null||!equipped->IsLoaded)return;
        uint stat=Service.PlayerState.ClassJob.Value.PrimaryStat;
        var current=new Dictionary<int,Item>();
        for(int i=0;i<equipped->Size;i++)
        {
            var slot=equipped->GetInventorySlot(i);if(slot==null||slot->GetBaseItemId()==0)continue;
            if(Sheet<Item>()?.GetRowOrDefault(slot->GetBaseItemId()) is Item item)current[NormalizeSlot(item.EquipSlotCategory.RowId)]=item;
        }
        ImGui.Text($"詩学 {inv->GetInventoryItemCount(28)}  /  交換候補 {_offers.Count}");
        ImGui.Checkbox("未解放候補も表示",ref _showLocked);
        ImGui.TextWrapped("IL順の詩学装備候補。購入可否はクエスト・コンテンツ条件を確認しています。NPCの間接交換条件はゲーム内で最終確認してください。");
        if(ImGui.BeginChild("GearList",new Vector2(0,0),false))
        {
            var seen=new HashSet<int>();int idx=0;
            foreach(var a in _offers)
            {
                int slot=NormalizeSlot(a.Item.EquipSlotCategory.RowId);
                if(slot==0||seen.Contains(slot)||!Available(a))continue;
                current.TryGetValue(slot,out var before);
                seen.Add(slot);
                if(before.RowId!=0&&a.Item.LevelItem.RowId<=before.LevelItem.RowId)continue;
                DrawOffer(a,before,stat,idx++);
            }
            if(_showLocked)
            {
                ImGui.Separator();ImGui.TextDisabled("未解放・条件未確認の上位装備");
                var lockedSlots=new HashSet<int>();
                foreach(var a in _offers)
                {
                    int slot=NormalizeSlot(a.Item.EquipSlotCategory.RowId);
                    if(slot==0||Available(a)||!lockedSlots.Add(slot))continue;
                    current.TryGetValue(slot,out var before);
                    if(before.RowId!=0&&a.Item.LevelItem.RowId<=before.LevelItem.RowId)continue;
                    DrawOffer(a,before,stat,idx++);
                }
            }
            if(idx==0)ImGui.TextWrapped("上位の詩学交換候補がないか、交換データを確認できませんでした。");
        }
        ImGui.EndChild();
    }
    private unsafe void DrawOffer(Offer a,Item old,uint stat,int idx)
    {
        ImGui.PushID(idx);
        var ok=Available(a);
        ImGui.TextColored(ok?new Vector4(.45f,.85f,.62f,1):new Vector4(.9f,.65f,.35f,1),a.Item.Name.ToString());
        ImGui.Text($"IL {(old.RowId==0?0:old.LevelItem.RowId)} → {a.Item.LevelItem.RowId}   詩学 {a.Cost}");
        if(old.RowId!=0)
        {
            var delta=Primary(a.Item,stat)-Primary(old,stat);
            ImGui.TextDisabled($"{old.Name} → 基本主能力 {delta:+#;-#;0} / 魔法基本性能 {old.DamageMag} → {a.Item.DamageMag}");
        }
        ImGui.TextWrapped($"交換: {(_npcByShop.TryGetValue(a.ShopId,out var npc)&&npc!=""?npc:a.Shop)}");
        if(!Complete(a.Quest))ImGui.TextWrapped("解放: "+QuestName(a.Quest));
        if(!Complete(a.ListingQuest))ImGui.TextWrapped("解放: "+QuestName(a.ListingQuest));
        if(a.Content!=0&&!ok)ImGui.TextWrapped("コンテンツ条件: "+(Sheet<ContentFinderCondition>()?.GetRowOrDefault(a.Content)?.Name.ToString()??a.Content.ToString()));
        if(_locationByShop.TryGetValue(a.ShopId,out var loc)&&ImGui.Button("地図"))OpenMap(loc);
        ImGui.Separator(); ImGui.PopID();
    }
    private static void OpenMap(Level loc)
    {
        if(loc.Territory.RowId!=0&&loc.Map.RowId!=0)Service.GameGui.OpenMapWithMapLink(loc.Territory.RowId,loc.Map.RowId,new Vector3(loc.X,loc.Y,loc.Z));
    }
    private static string Location(Level loc)
    {
        if(!loc.Map.IsValid)return "座標不明";
        var map=loc.Map.Value;
        double factor=map.SizeFactor/100.0;
        if(factor<=0)return "座標不明";
        var x=41/factor*((loc.X+map.OffsetX)*factor+1024)/2048+1;
        var y=41/factor*((loc.Z+map.OffsetY)*factor+1024)/2048+1;
        return $"{(map.PlaceName.IsValid?map.PlaceName.Value.Name.ToString():"")} X:{x:0.0} Y:{y:0.0}";
    }
    private static void MapButton(Level loc,string id)
    {
        ImGui.PushID(id); ImGui.TextWrapped(Location(loc));
        ImGui.SameLine();
        if(ImGui.SmallButton("地図"))OpenMap(loc);
        ImGui.PopID();
    }
    public unsafe void DrawNavigation()
    {
        if(!Service.PlayerState.IsLoaded){ImGui.TextDisabled("ログイン後に利用できます。");return;}
        if(ImGui.BeginTabBar("GuideTabs"))
        {
            if(ImGui.BeginTabItem("風脈")){DrawCurrents();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("進行中クエスト")){DrawQuests();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("未解放ID")){DrawDuties();ImGui.EndTabItem();}
            ImGui.EndTabBar();
        }
    }
    private uint _currentZone;
    private readonly Dictionary<uint,Level> _currentLocations = [];
    private unsafe void DrawCurrents()
    {
        uint territory=Service.ClientState.TerritoryType;
        var zone=Sheet<TerritoryType>()?.GetRowOrDefault(territory);
        if(zone==null||!zone.Value.AetherCurrentCompFlgSet.IsValid){ImGui.TextWrapped("現在地に風脈データはありません。");return;}
        var group=zone.Value.AetherCurrentCompFlgSet.Value;
        var state=GamePlayer.Instance();if(state==null)return;
        if(_currentZone!=territory)
        {
            _currentLocations.Clear();_currentZone=territory;
            var ids=new HashSet<uint>();foreach(var c in group.AetherCurrents)if(c.RowId!=0)ids.Add(c.RowId);
            var objects=new Dictionary<uint,uint>();
            foreach(var e in Sheet<EObj>()!) if(ids.Contains(e.Data.RowId))objects[e.RowId]=e.Data.RowId;
            foreach(var loc in Sheet<Level>()!)
                if(loc.Territory.RowId==territory&&loc.Map.RowId!=0)
                {
                    if(objects.TryGetValue(loc.Object.RowId,out var current))_currentLocations.TryAdd(current,loc);
                    if(ids.Contains(loc.EventId.RowId))_currentLocations.TryAdd(loc.EventId.RowId,loc);
                    if(ids.Contains(loc.Object.RowId))_currentLocations.TryAdd(loc.Object.RowId,loc);
                }
        }
        int total=0,done=0;
        foreach(var c in group.AetherCurrents){if(c.RowId==0)continue;total++;if(state->IsAetherCurrentUnlocked(c.RowId))done++;}
        ImGui.Text($"{zone.Value.PlaceName.Value.Name}  {done}/{total}");
        ImGui.ProgressBar(total==0?0:(float)done/total,new Vector2(-1,12));
        ImGui.TextWrapped(currentMove.Status);
        if(currentMove.Busy&&ImGui.Button("移動を中止"))currentMove.Cancel();
        var list=new List<(uint Id,Level? Pos,float Dist,string Label)>();
        var player=Service.ObjectTable.LocalPlayer;
        foreach(var c in group.AetherCurrents)
        {
            if(c.RowId==0||state->IsAetherCurrentUnlocked(c.RowId)||!c.IsValid)continue;
            if(c.Value.Quest.RowId!=0)
            {
                var q=c.Value.Quest.Value;
                list.Add((c.RowId,q.IssuerLocation.IsValid?q.IssuerLocation.Value:null,float.MaxValue,"クエスト: "+q.Name.ToString()));
            }
            else
            {
                Level? loc=_currentLocations.TryGetValue(c.RowId,out var found)?found:null;
                float dist=loc is Level l&&player!=null?Vector3.Distance(player.Position,new Vector3(l.X,l.Y,l.Z)):float.MaxValue;
                list.Add((c.RowId,loc,dist,"フィールド風脈"));
            }
        }
        list.Sort((a,b)=>a.Dist.CompareTo(b.Dist));
        foreach(var entry in list)
        {
            ImGui.TextColored(new Vector4(.5f,.85f,.95f,1),entry.Label+(entry.Dist<float.MaxValue?$"  {entry.Dist:0}y":""));
            if(entry.Pos is Level loc&&loc.Map.RowId!=0)
            {
                if(player!=null&&loc.Territory.RowId==territory)
                { var dir=DirectionFrom(player.Position,new Vector3(loc.X,loc.Y,loc.Z)); ImGui.TextDisabled("方角 "+dir+"（直線距離順・地形は未考慮）"); }
                ImGui.PushID("current"+entry.Id);
                ImGui.TextWrapped(Location(loc));
                if(entry.Dist<float.MaxValue&&loc.Territory.RowId==territory)
                {
                    if(ImGui.SmallButton("ここへ移動"))currentMove.Start(territory,new Vector3(loc.X,loc.Y,loc.Z));
                    ImGui.SameLine();
                }
                if(ImGui.SmallButton("地図"))OpenMap(loc);
                ImGui.PopID();
            }
            else ImGui.TextDisabled("地図データなし（風脈のコンパスで確認）");
        }
        if(done==total)ImGui.Text("このエリアの風脈は完了しました。");
    }
    private static string DirectionFrom(Vector3 start, Vector3 goal)
    {
        string[] directions=["北","北東","東","南東","南","南西","西","北西"];
        var angle=Math.Atan2(goal.X-start.X,-(goal.Z-start.Z))*180/Math.PI;
        return directions[((int)Math.Round(angle/45)+8)%8];
    }
    private static unsafe void DrawQuests()
    {
        var mgr=QuestManager.Instance();if(mgr==null)return;
        foreach(var work in mgr->NormalQuests)
        {
            if(work.QuestId==0)continue;
            uint id=0x10000u|work.QuestId;
            var q=Sheet<Quest>()?.GetRowOrDefault(id);
            if(q==null)continue;
            var seq=QuestManager.GetQuestSequence(id);
            ImGui.TextColored(new Vector4(.8f,.90f,1,1),q.Value.Name.ToString());
            byte next=byte.MaxValue;
            foreach(var todo in q.Value.TodoParams)
                if(todo.ToDoCompleteSeq>seq&&todo.ToDoCompleteSeq<next)
                    foreach(var r in todo.ToDoLocation)if(r.IsValid&&r.Value.Map.RowId!=0){next=todo.ToDoCompleteSeq;break;}
            bool found=false;
            foreach(var todo in q.Value.TodoParams)
                if(todo.ToDoCompleteSeq==next)
                    foreach(var r in todo.ToDoLocation)if(r.IsValid&&r.Value.Map.RowId!=0){MapButton(r.Value,$"q{id}-{r.RowId}");found=true;}
            if(!found)ImGui.TextDisabled("現在の目的地を取得できません。");
            ImGui.Separator();
        }
    }
    private readonly List<ContentFinderCondition> _locked=[];
    private readonly Dictionary<uint,Quest> _unlockQuests=[];
    private bool _dutyLoaded;
    private unsafe void DrawDuties()
    {
        if(ImGui.Button("未解放リスト更新"))
        {
            _locked.Clear();_unlockQuests.Clear();_dutyLoaded=true;
            var state=UIState.Instance();if(state==null)return;
            foreach(var q in Sheet<Quest>()!)if(q.InstanceContentUnlock.RowId!=0)_unlockQuests.TryAdd(q.InstanceContentUnlock.RowId,q);
            foreach(var c in Sheet<ContentFinderCondition>()!)
                if(c.IsInDutyFinder&&!c.PvP&&c.ContentLinkType==1&&c.ClassJobLevelRequired<=Service.PlayerState.Level&&c.Content.RowId!=0&&!UIState.IsInstanceContentUnlocked(c.Content.RowId))
                    _locked.Add(c);
            _locked.Sort((a,b)=>a.ClassJobLevelRequired.CompareTo(b.ClassJobLevelRequired));
        }
        ImGui.InputText("検索",ref _dutySearch,100);
        if(!_dutyLoaded){ImGui.TextDisabled("更新ボタンで現在のレベルの未解放コンテンツを取得します。");return;}
        foreach(var c in _locked)
        {
            var name=c.Name.ToString();if(name.Length==0||!name.Contains(_dutySearch,StringComparison.OrdinalIgnoreCase))continue;
            ImGui.TextColored(new Vector4(.8f,.9f,1,1),$"Lv{c.ClassJobLevelRequired}  {name}");
            Quest? quest=_unlockQuests.TryGetValue(c.Content.RowId,out var q)?q:null;
            if(quest==null&&c.UnlockCriteria.RowId>=0x10000)quest=Sheet<Quest>()?.GetRowOrDefault(c.UnlockCriteria.RowId);
            if(quest is Quest unlock)
            {
                ImGui.TextWrapped("解放クエスト: "+unlock.Name.ToString());
                foreach(var prev in unlock.PreviousQuest)if(prev.RowId!=0&&!Complete(prev.RowId))ImGui.TextWrapped("前提候補: "+QuestName(prev.RowId));
                if(unlock.IssuerLocation.IsValid)MapButton(unlock.IssuerLocation.Value,"d"+c.RowId);
            }
            else ImGui.TextDisabled($"解放クエストの関連データなし / 必要IL {c.ItemLevelRequired}");
            ImGui.Separator();
        }
    }
}
