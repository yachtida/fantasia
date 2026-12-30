using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using System.Reflection;
using Item = Lumina.Excel.Sheets.Item;
using Quest = Lumina.Excel.Sheets.Quest;
using Level = Lumina.Excel.Sheets.Level;
using Map = Lumina.Excel.Sheets.Map;
using GamePlayer = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace Fantasia;

internal sealed partial class FantasiaGuide(FantasiaCurrentMove currentMove, FantasiaQuestionable questionable,FantasiaOptions options,System.Action save,FantasiaQuestCoordinates coordinates)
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
    private string _questMoveStatus="";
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
        if(job.GetValue(item.ClassJobCategory.Value) is not true)return false;
        var cls=Service.PlayerState.ClassJob.Value;
        return FantasiaGearLogic.SuitableStats(cls.Role,(int)cls.PrimaryStat,item.LevelEquip,NormalizeSlot(item.EquipSlotCategory.RowId),
            Primary(item,1),Primary(item,2),Primary(item,3),Primary(item,4),Primary(item,5));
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
            LoadRewardGear(prop);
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
    private static bool OffhandAllowed(Dictionary<int,Item> equipped)
        => equipped.TryGetValue(1,out var main)&&FantasiaGearLogic.OffhandCompatible(main.EquipSlotCategory.RowId);
    private static bool Improves(Item candidate,Item before,int alternative=0)
    {
        if(!FantasiaGearLogic.Better((int)candidate.LevelItem.RowId,before.RowId==0?0:(int)before.LevelItem.RowId,alternative))return false;
        if(before.RowId==0)return true;
        var cls=Service.PlayerState.ClassJob.Value;
        uint stat=cls.PrimaryStat;
        if(cls.Role==0||stat is not (1 or 2 or 4 or 5))return true;
        int a=stat is 4 or 5?candidate.DamageMag:candidate.DamagePhys;
        int b=stat is 4 or 5?before.DamageMag:before.DamagePhys;
        return FantasiaGearLogic.PreservesRolePower(NormalizeSlot(candidate.EquipSlotCategory.RowId),Primary(candidate,stat),Primary(before,stat),a,b);
    }
    public unsafe void DrawGear()
    {
        if(!Service.PlayerState.IsLoaded){ImGui.TextDisabled("ログイン後に利用できます。");return;}
        if(ImGui.Button("装備候補を再取得")||!_loaded||_lastJob!=Service.PlayerState.ClassJob.RowId||_lastLevel!=Service.PlayerState.Level)LoadGear();
        ImGui.SameLine(); ImGui.Text($"Lv {Service.PlayerState.Level}");
        if(_gearError!="")ImGui.TextWrapped(_gearError);
        var inv=InventoryManager.Instance();if(inv==null)return;
        var equipped=inv->GetInventoryContainer(InventoryType.EquippedItems);if(equipped==null||!equipped->IsLoaded)return;
        uint stat=Service.PlayerState.ClassJob.Value.PrimaryStat;
        var current=new Dictionary<int,Item>();
        var equippedIds=new HashSet<uint>();
        for(int i=0;i<equipped->Size;i++)
        {
            var slot=equipped->GetInventorySlot(i);if(slot==null||slot->GetBaseItemId()==0)continue;
            if(Sheet<Item>()?.GetRowOrDefault(slot->GetBaseItemId()) is Item item)
            {
                equippedIds.Add(item.RowId);
                int key=NormalizeSlot(item.EquipSlotCategory.RowId);
                if(!current.TryGetValue(key,out var previous)||previous.LevelItem.RowId>item.LevelItem.RowId)current[key]=item;
            }
        }
        ImGui.Text($"詩学 {inv->GetInventoryItemCount(28)}  /  交換候補 {_offers.Count}");
        ImGui.Checkbox("未解放候補も表示",ref _showLocked);
        ImGui.TextWrapped("現在のジョブの主能力・武器との組み合わせを確認した上で、無料報酬と詩学交換を比較します。選択報酬・未受注クエストは別の選択肢です。");
        if(ImGui.BeginChild("GearList",new Vector2(0,0),false))
        {
            var free=DrawFreeGear(ReadFreeGear(inv,equippedIds),current);
            ImGui.TextColored(new Vector4(.8f,.9f,1,1),"詩学交換の更新候補");
            var seen=new HashSet<int>();int idx=0;
            foreach(var a in _offers)
            {
                int slot=NormalizeSlot(a.Item.EquipSlotCategory.RowId);
                if(slot==0||(slot==2&&!OffhandAllowed(current))||seen.Contains(slot)||!Available(a)||(a.Item.IsUnique&&equippedIds.Contains(a.Item.RowId)))continue;
                current.TryGetValue(slot,out var before);
                if(!Improves(a.Item,before,free.GetValueOrDefault(slot)))continue;
                seen.Add(slot);
                DrawOffer(a,before,stat,idx++);
            }
            if(_showLocked)
            {
                ImGui.Separator();ImGui.TextDisabled("未解放・条件未確認の上位装備");
                var lockedSlots=new HashSet<int>();
                foreach(var a in _offers)
                {
                    int slot=NormalizeSlot(a.Item.EquipSlotCategory.RowId);
                    if(slot==0||(slot==2&&!OffhandAllowed(current))||Available(a)||(a.Item.IsUnique&&equippedIds.Contains(a.Item.RowId))||lockedSlots.Contains(slot))continue;
                    current.TryGetValue(slot,out var before);
                    if(!Improves(a.Item,before,free.GetValueOrDefault(slot)))continue;
                    lockedSlots.Add(slot);
                    DrawOffer(a,before,stat,idx++);
                }
            }
            if(idx==0)ImGui.TextWrapped("無料候補より強い詩学交換候補はありません（未確認条件を除く）。");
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
            string statName=stat switch{1=>"STR",2=>"DEX",4=>"INT",5=>"MND",_=>"主能力"};
            int oldDmg=stat is 4 or 5?old.DamageMag:old.DamagePhys;int newDmg=stat is 4 or 5?a.Item.DamageMag:a.Item.DamagePhys;
            ImGui.TextDisabled($"{old.Name} → {statName} {delta:+#;-#;0}"+(NormalizeSlot(a.Item.EquipSlotCategory.RowId)==1?$" / 武器基本性能 {oldDmg} → {newDmg}":""));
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
        if(!questionable.Running)
        {
            if(ImGui.SmallButton("旗へ移動"))currentMove.StartFlag();
            ImGui.SameLine();
            if(ImGui.SmallButton("最寄りテレポ（ギル消費）"))currentMove.StartFlagNearest();
        }
        if(currentMove.Busy){ImGui.SameLine();if(ImGui.SmallButton("移動中止##flag"))currentMove.Cancel();}
        ImGui.TextWrapped(currentMove.Status);
        if(currentMove.TeleportDecision.Length>0&&ImGui.CollapsingHeader("移動の詳細"))ImGui.TextWrapped(currentMove.TeleportDecision);
        if(_questMoveStatus.Length>0)ImGui.TextWrapped(_questMoveStatus);
        if(ImGui.BeginTabBar("GuideTabs"))
        {
            if(ImGui.BeginTabItem("進行中クエスト")){DrawQuests();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("風脈")){DrawCurrents();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("クエスト自動進行")){questionable.Draw();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("未解放ID")){DrawDuties();ImGui.EndTabItem();}
            if(ImGui.BeginTabItem("ブックマーク")){DrawBookmarks();ImGui.EndTabItem();}
            ImGui.EndTabBar();
        }
    }
    private static string DirectionFrom(Vector3 start, Vector3 goal)
    {
        string[] directions=["北","北東","東","南東","南","南西","西","北西"];
        var angle=Math.Atan2(goal.X-start.X,-(goal.Z-start.Z))*180/Math.PI;
        return directions[((int)Math.Round(angle/45)+8)%8];
    }
    private static QuestGuidePoint Point(Level loc)
    {
        // A static area is not an NPC, aether crystal, gathering point or EObj.
        float radius=loc.Type is not (8 or 9 or 12 or 14 or 45)&&float.IsFinite(loc.Radius)&&loc.Radius>0?loc.Radius:0;
        return new(loc.Territory.RowId,loc.Map.RowId,new(loc.X,loc.Y,loc.Z),loc.Type==8?loc.Object.RowId:0,radius<=0,radius,loc.Type==45?loc.Object.RowId:0);
    }

    private static unsafe bool FlagQuestPoint(QuestGuidePoint point,bool showMap)
    {
        if(!point.Valid)return false;
        var map=AgentMap.Instance();
        if(map==null)return false;
        map->SetFlagMapMarker(point.Territory,point.Map,point.Position);
        if(map->FlagMarkerCount==0)return false;
        var flag=map->FlagMapMarkers[0];
        if(!FantasiaQuestGuideLogic.MatchesFlag(point,flag.TerritoryId,flag.MapId,flag.XFloat,flag.YFloat))return false;
        if(showMap)map->OpenMap(point.Map,point.Territory);
        return true;
    }
    private QuestGuidePoint ResolveNpc(QuestGuidePoint point)
    {
        if(point.InteractionId==0||Service.ClientState.TerritoryType!=point.Territory)return point;
        List<QuestNpcCandidate> candidates=[];
        foreach(var obj in Service.ObjectTable)
        {
            if(obj.BaseId!=point.InteractionId||!IsQuestInteractionKind(obj,point.InteractionId))continue;
            candidates.Add(new(obj.BaseId,obj.Position));
        }
        return FantasiaQuestGuideLogic.ResolveNpc(point,candidates);
    }
    private static unsafe byte[]? SurveyQuestVariables(uint questId,byte sequence)
    {
        var manager=QuestManager.Instance();
        if(manager==null||questId==0||!manager->IsQuestAccepted(questId))return null;
        foreach(var work in manager->NormalQuests)
            if(work.QuestId==(ushort)(questId&0xffff)&&work.Sequence==sequence)
                return work.Variables.ToArray();
        return null;
    }

    private static QuestGoalObject QuestObject(uint questId,uint id)
    {
        bool eventObject=Sheet<EObj>()?.GetRowOrDefault(id)?.Data.RowId==questId;
        bool eventNpc=false;
        if(Sheet<ENpcBase>()?.GetRowOrDefault(id) is {} npc)
            foreach(var data in npc.ENpcData)
                if(data.RowId==questId){eventNpc=true;break;}
        return eventNpc==eventObject?QuestGoalObject.Unknown:eventNpc?QuestGoalObject.Npc:QuestGoalObject.EventObject;
    }

    private List<QuestSurveyResolution> SurveyResolutions(uint questId,byte sequence,IReadOnlyList<QuestGuidePoint> points)
    {
        List<QuestGuidePoint> geometry=[..points];
        // Retain authored centers of already-hidden/completed sites for the
        // spatial assignment, but never add them to the navigable point list.
        if(points.Any(p=>p.IsArea||p.InteractionId!=0)&&Sheet<Quest>()?.GetRowOrDefault(questId) is {} quest)
            foreach(var marker in StaticQuestPoints(quest,sequence))
                if(!geometry.Any(p=>p.Territory==marker.Territory&&p.Map==marker.Map&&p.InteractionId==marker.InteractionId&&
                    MathF.Abs(p.Position.X-marker.Position.X)<.1f&&MathF.Abs(p.Position.Z-marker.Position.Z)<.1f))
                    geometry.Add(marker);
        return coordinates.ResolveSurveys(questId,sequence,points,SurveyQuestVariables(questId,sequence),
            id=>QuestObject(questId,id),geometry);
    }

    private QuestSurveyResolution SelectedSurvey(uint questId,byte sequence,QuestGuidePoint point)
    {
        // Re-read all current markers when a user clicks a specific point; the
        // optional archive never chooses another quest step or a cached objective.
        List<QuestGuidePoint> context=[point];
        if((point.IsArea||point.InteractionId!=0)&&Sheet<Quest>()?.GetRowOrDefault(questId) is {} quest)
        {
            var native=TrackedQuestPoints(questId,sequence);
            var points=native.Found?native.Points:StaticQuestPoints(quest,sequence);
            foreach(var other in points)
                if(other.Territory!=point.Territory||other.Map!=point.Map||
                    MathF.Abs(other.Position.X-point.Position.X)>=.1f||MathF.Abs(other.Position.Z-point.Position.Z)>=.1f||
                    other.InteractionId!=point.InteractionId)context.Add(other);
        }
        return SurveyResolutions(questId,sequence,context)[0];
    }

    private QuestGuidePoint? PickQuestMovePoint(uint questId,byte sequence,IReadOnlyList<QuestGuidePoint> points,uint map)
        =>FantasiaQuestCoordinates.PickOriginalDestination(points,SurveyResolutions(questId,sequence,points),
            Service.ClientState.TerritoryType,map,Service.ObjectTable.LocalPlayer?.Position);

    private static unsafe bool QuestMoveStageCurrent(uint questId,byte sequence)
    {
        if(questId==0)return true;
        var manager=QuestManager.Instance();
        return manager!=null&&!Complete(questId)&&
            (manager->IsQuestAccepted(questId)?QuestManager.GetQuestSequence(questId)==sequence:sequence==0);
    }

    private void MoveQuestPoint(QuestGuidePoint point,uint questId=0,byte sequence=0,uint windId=0)
    {
        if(!QuestMoveStageCurrent(questId,sequence))
        {_questMoveStatus="クエストが更新されました。再度選択してください。";return;}
        if(questionable.Running||currentMove.WaitingTeleport||currentMove.PlanningTeleport)
        {_questMoveStatus="別の移動処理中です。";return;}
        if(currentMove.Busy&&!currentMove.Cancel("移動先を変更しました。"))
        {_questMoveStatus="現在の移動を停止できません。";return;}
        var survey=SelectedSurvey(questId,sequence,point);
        if(!survey.CanMove)
        {_questMoveStatus="この指定地点は確認済み、または現在の進捗では対象外です。残りの地点を選んでください。";return;}
        var refined=survey.State==QuestSurveyState.Pending?survey.Point:
            survey.State==QuestSurveyState.Unverified?survey.Point:point.IsArea?point:coordinates.Refine(questId,sequence,point);
        // Use the exact upstream placement for a verified quest EObj. Do not
        // substitute another same-name or even same-ID object from a loose scan.
        var resolved=survey.State==QuestSurveyState.None?ResolveNpc(refined):refined;
        Func<ArrivalInteractionResult>? interaction=null;
        string reason="";
        try{(interaction,reason)=CreateArrivalInteraction(point,VerifiedArrivalPoint(refined,resolved),questId,sequence,windId);}
        catch(Exception e){reason="自動インタラクトの対象情報を確認できませんでした。";Service.Logger.Debug(e,"Fantasia interaction metadata");}
        currentMove.QuestMove(interaction,()=>StartQuestRoute(point,resolved,survey.State!=QuestSurveyState.None));
        if(survey.State==QuestSurveyState.Unverified)
            reason=point.IsArea?"目的の正確な地点・進捗を確実に識別できないため、赤範囲までの移動です。範囲内で手動で探してください。":"目的の進捗・行動を確認できないため、到着後の操作は手動になります。";
        if(point.IsArea&&survey.State==QuestSurveyState.None&&!coordinates.Ready)
            reason="Questionable座標データが未取得のため、赤範囲までの移動です。探索設定から座標データを取得できます。";
        if(reason.Length>0)_questMoveStatus=(_questMoveStatus.Length>0?_questMoveStatus+" ":"")+reason;
    }
    private void StartQuestRoute(QuestGuidePoint point,QuestGuidePoint resolved,bool preserveExact=false)
    {
        // An unresolved range marker is not an exact location. Preserve its
        // intentionally approximate center on the map, and send MTR the real radius.
        // A verified Questionable/live NPC point still bypasses the flag entirely.
        if(resolved.IsArea)
        {
            bool marked=FantasiaQuestGuideLogic.MarkAndMove(resolved,()=>FlagQuestPoint(resolved,false),
                ()=>currentMove.StartFlag(areaRadius:resolved.Radius));
            _questMoveStatus=marked?"":"範囲の旗を確認できなかったため移動を開始しませんでした。";
            return;
        }
        if(currentMove.TryStartQuest(resolved.Territory,resolved.Position,resolved.PreciseElevation,resolved.InteractionId,resolved.Map,verifyExactGoal:preserveExact))
        {_questMoveStatus="";return;}
        // Legacy local navigation can also preserve XYZ without mutating a flag.
        if(resolved.PreciseElevation&&resolved.Territory==Service.ClientState.TerritoryType&&!currentMove.AutoTeleport)
        {currentMove.Start(resolved.Territory,resolved.Position);_questMoveStatus="";return;}
        bool started=FantasiaQuestGuideLogic.MarkAndMove(resolved,()=>FlagQuestPoint(resolved,false),
            ()=>currentMove.StartFlag(false,flag=>
            {
                if(flag.Territory!=point.Territory||flag.Map!=point.Map)return null;
                var target=preserveExact?resolved:ResolveNpc(resolved);
                return target.PreciseElevation?target.Position:null;
            }));
        _questMoveStatus=started?"":"新しい旗を確認できなかったため、移動を開始しませんでした。";
    }
    private void QuestPointButtons(QuestGuidePoint point,bool issuer,uint questId,byte sequence)
    {
        if(ImGui.SmallButton(issuer?"受注地点をマーク":"目的地をマーク"))
        {
            if(issuer)NoteQuestIntent(questId);
            if(!QuestMoveStageCurrent(questId,sequence))
            {_questMoveStatus="クエストが更新されました。再度選択してください。";}
            else
            {
                var surveyed=SelectedSurvey(questId,sequence,point);
                var marker=surveyed.State==QuestSurveyState.Pending?surveyed.Point:
                    surveyed.State==QuestSurveyState.None?ResolveNpc(point):point;
                _questMoveStatus=!surveyed.CanMove?"この指定地点は確認済みです。":FlagQuestPoint(marker,true)?"":"旗を設定できませんでした。ゲームの状態を確認してください。";
            }
        }
        ImGui.SameLine();
        ImGui.BeginDisabled(questionable.Running||currentMove.WaitingTeleport||currentMove.PlanningTeleport);
        if(ImGui.SmallButton(issuer?"受注地点へ移動":"目的地へ移動")){if(issuer)NoteQuestIntent(questId);MoveQuestPoint(point,questId,sequence);}
        ImGui.EndDisabled();
    }

    internal unsafe void MoveSelectedQuest()
    {
        UpdateAutoTrack(true);
        if(options.SelectedQuestId==0){_questMoveStatus="";currentMove.StartFlag();return;}
        var mgr=QuestManager.Instance();
        if(mgr==null||!Service.PlayerState.IsLoaded)return;
        uint id=options.SelectedQuestId;
        if(!mgr->IsQuestAccepted(id)||Sheet<Quest>()?.GetRowOrDefault(id) is not {} q)
        {
            options.SelectedQuestId=0;save();_questMoveStatus="設定したクエストは未受注または完了しています。";return;
        }
        byte seq=QuestManager.GetQuestSequence(id);
        var native=TrackedQuestPoints(id,seq);
        var points=native.Found?native.Points:StaticQuestPoints(q,seq);
        var map=AgentMap.Instance();
        if(PickQuestMovePoint(id,seq,points,map==null?0:map->CurrentMapId) is not {} target)
        {_questMoveStatus="現在のクエスト目的地を取得できません。ジャーナルを確認してください。";return;}
        MoveQuestPoint(target,id,seq);
    }

    private static string QuestPointText(QuestGuidePoint point)
    {
        var map=Sheet<Map>()?.GetRowOrDefault(point.Map);
        if(map==null||map.Value.SizeFactor==0)return "地図座標を取得できません。";
        double factor=map.Value.SizeFactor/100.0;
        var x=41/factor*((point.Position.X+map.Value.OffsetX)*factor+1024)/2048+1;
        var y=41/factor*((point.Position.Z+map.Value.OffsetY)*factor+1024)/2048+1;
        return $"{(map.Value.PlaceName.IsValid?map.Value.PlaceName.Value.Name.ToString():"")} X:{x:0.0} Y:{y:0.0}"+(point.IsArea?$"（範囲 半径{point.Radius:0.#}y）":"");
    }

    // Use the actual tracked Todo list when the game has loaded this quest and sequence.
    // This is read-only; if the quest is not tracked, fall back to the exact EXD sequence.
    private static unsafe (bool Found, List<QuestGuidePoint> Points, List<string> Objectives) TrackedQuestPoints(uint questId,byte seq)
    {
        var candidates=new List<QuestGuideCandidate>();
        var objectives=new List<string>();
        bool found=false;
        var ui=UIState.Instance();
        if(ui==null)return (false,[],[]);
        var vec=&ui->QuestTodoList.Todo.TrackedQuests;
        if(vec->LongCount<0||vec->LongCount>30||vec->First==null)return (false,[],[]);
        for(int i=0;i<vec->Count;i++)
        {
            ref var tracked=ref (*vec)[i];
            if(tracked.QuestId!=(ushort)(questId&0xffff)||tracked.Sequence!=seq)continue;
            var rows=tracked.Objectives;
            int count=Math.Clamp(tracked.ObjectivesCount,0,rows.Length);
            for(int j=0;j<count;j++)
            {
                ref var obj=ref rows[j];
                if(obj.Sequence!=seq)continue;
                found=true;
                if(obj.IsTodoChecked)continue;
                var text=obj.Objective.ToString();
                if(!string.IsNullOrWhiteSpace(text)&&!objectives.Contains(text))objectives.Add(text);
                foreach(var loc in obj.LevelEntries)
                {
                    if(loc.LevelId!=0 && Sheet<Level>()?.GetRowOrDefault(loc.LevelId) is Level level)
                    {
                        var point=Point(level);
                        // Level rows keep the correct map/terrain. The live red
                        // circle's radius is authoritative when present.
                        if(level.Type is not (8 or 45)&&float.IsFinite(loc.Radius)&&loc.Radius>0)
                            point=point with{Radius=loc.Radius,PreciseElevation=false,NpcBaseId=0,EventObjectBaseId=0};
                        candidates.Add(new(seq,false,point));
                    }
                    else if(loc.Icon!=0||loc.Radius>0)
                    {
                        // Game-supplied positions without an EXD Level row are still usable if their
                        // territory/map are known. Do not treat zero-filled placeholder entries as targets.
                        uint territory=obj.TerritoryTypeId,mapId=obj.MapId;
                        if(mapId!=0&&territory==0&&Sheet<Map>()?.GetRowOrDefault(mapId) is {} map)territory=map.TerritoryType.RowId;
                        if(mapId==0&&territory!=0&&Sheet<TerritoryType>()?.GetRowOrDefault(territory) is {} zone)mapId=zone.Map.RowId;
                        candidates.Add(new(seq,false,new(territory,mapId,new(loc.X,loc.Y,loc.Z),PreciseElevation:false,Radius:float.IsFinite(loc.Radius)&&loc.Radius>0?loc.Radius:0)));
                    }
                }
            }
        }
        return (found,FantasiaQuestGuideLogic.Select(seq,candidates),objectives);
    }

    private static List<QuestGuidePoint> StaticQuestPoints(Quest q,byte seq)
    {
        var candidates=new List<QuestGuideCandidate>();
        foreach(var todo in q.TodoParams)
        {
            if(todo.ToDoCompleteSeq!=seq)continue;
            foreach(var r in todo.ToDoLocation)
                if(r.IsValid)candidates.Add(new(seq,false,Point(r.Value)));
        }
        return FantasiaQuestGuideLogic.Select(seq,candidates);
    }

    private readonly Dictionary<uint,Dictionary<uint,List<string>>> _questTextCache=[];
    private Dictionary<uint,List<string>> ReadQuestText(Quest q)
    {
        if(_questTextCache.TryGetValue(q.RowId,out var cached))return cached;
        Dictionary<uint,List<string>> result=[];
        if(_questTextCache.Count>=256)_questTextCache.Clear();
        _questTextCache[q.RowId]=result;
        try
        {
            var sheetName=FantasiaQuestGuideLogic.QuestTextSheet(q.RowId,q.Id.ToString());
            if(sheetName==null)return result;
            var sheet=Service.LuminaGameData.Excel.GetSheet<RawRow>(Lumina.Data.Language.Japanese,sheetName);
            int index=0;
            foreach(var todo in q.TodoParams)
            {
                // TODO_00..23 are indexed by the quest's TodoParams array, not by sequence.
                var row=sheet.GetRowOrDefault((uint)(24+index));
                var suffix=$"_TODO_{index:D2}";
                index++;
                if(todo.ToDoCompleteSeq==0 || row is not {} raw || raw.Columns.Count<2 ||
                    !raw.ReadStringColumn(0).ExtractText().EndsWith(suffix,StringComparison.Ordinal))continue;
                var text=FantasiaQuestGuideLogic.PreviewText(raw.ReadStringColumn(1).ExtractText());
                if(!result.TryGetValue(todo.ToDoCompleteSeq,out var texts))result[todo.ToDoCompleteSeq]=texts=[];
                if(text.Length>0&&!texts.Contains(text))texts.Add(text);
            }
        }
        catch(Exception e){Service.Logger.Debug(e,"Fantasia quest future text");}
        return result;
    }
    private void DrawNextQuest(Quest q,uint sequence,bool unaccepted)
    {
        var text=ReadQuestText(q);
        List<uint> seqs=[];
        foreach(var todo in q.TodoParams)if(todo.ToDoCompleteSeq!=0)seqs.Add(todo.ToDoCompleteSeq);
        var next=FantasiaQuestGuideLogic.NextSequence(sequence,seqs);
        if(!next.HasValue)return;
        var step=next.Value;
        ImGui.TextColored(new Vector4(.72f,.82f,1f,1),unaccepted?"受注後の予定":"次の予定（進行で変わる場合あり）");
        if(text.TryGetValue(step,out var labels)&&labels.Count>0)
            foreach(var label in labels)ImGui.TextWrapped("・"+label);
        else if(step==255)ImGui.TextWrapped("・報告・完了");
        else ImGui.TextDisabled("次の目的の文章は未取得です。");
        var destinations=StaticQuestPoints(q,(byte)step);
        int max=0;
        foreach(var point in destinations)
        {
            ImGui.TextDisabled(QuestPointText(point));
            if(++max>=2)break;
        }
    }

    private unsafe void DrawQuestDestination(Quest q,string id,bool windCurrent)
    {
        ImGui.PushID(id);
        try
        {
            ImGui.Separator();
            ImGui.TextColored(new Vector4(.8f,.90f,1,1),q.Name.ToString());
            var mgr=QuestManager.Instance();
            if(mgr==null)return;
            bool accepted=mgr->IsQuestAccepted(q.RowId);
            if(!accepted)
            {
                if(Complete(q.RowId))
                {
                    ImGui.TextDisabled(windCurrent?"クリア済み（風脈の解放状況を確認）":"クリア済み");
                    return;
                }
                ImGui.TextDisabled("未受注：クエスト開始地点");
                questionable.DrawStartButton(q.RowId);
                if(q.IssuerLocation.IsValid)
                {
                    var point=Point(q.IssuerLocation.Value);
                    if(point.Valid)
                    {
                        ImGui.TextWrapped(QuestPointText(point));
                        QuestPointButtons(point,true,q.RowId,0);
                        DrawNextQuest(q,0,true);
                        return;
                    }
                }
                ImGui.TextDisabled("受注地点が不明です。");
                DrawNextQuest(q,0,true);
                return;
            }
            questionable.DrawStartButton(q.RowId);
            if(options.SelectedQuestId==q.RowId)
            {
                ImGui.TextColored(new Vector4(.55f,.9f,.65f,1),"マクロ移動対象に設定中");
                ImGui.SameLine();if(ImGui.SmallButton("解除")){options.SelectedQuestId=0;save();}
            }
            else if(ImGui.SmallButton("マクロ移動対象に設定")){options.SelectedQuestId=q.RowId;save();}
            var seq=QuestManager.GetQuestSequence(q.RowId);
            ImGui.TextColored(new Vector4(.45f,.85f,.62f,1),seq==255?"報告・完了地点":"受注済み：現在の目的地");
            var native=TrackedQuestPoints(q.RowId,seq);
            var points=native.Found?native.Points:StaticQuestPoints(q,seq);
            foreach(var objective in native.Objectives)ImGui.TextWrapped(objective);
            if(!native.Found&&points.Count>0)ImGui.TextDisabled("現在の段階の地図データ（複数の候補を含む場合あり）");
            if(points.Count==0)
            {
                ImGui.TextDisabled("現在の段階の目的地は取得できません。クエストジャーナルを確認してください。");
                DrawNextQuest(q,seq,false);
                return;
            }
            for(int i=0;i<points.Count;i++)
            {
                ImGui.PushID(i);
                ImGui.TextWrapped(QuestPointText(points[i]));
                QuestPointButtons(points[i],false,q.RowId,seq);
                ImGui.PopID();
            }
            DrawNextQuest(q,seq,false);
        }
        finally {ImGui.PopID();}
    }

    internal bool NativeMoveBusy=>currentMove.Busy;
    internal uint NativeIcon(NativeNavItem item)
    {
        if(item.Kind is NativeNavKind.Bookmark or NativeNavKind.BookmarkRegister)return 60452;
        if(item.Kind==NativeNavKind.WindFolder)return 60033;
        if(item.Kind==NativeNavKind.CurrentQuest)return 71021; // stable quest icon, not unused map-announcement texture
        if(item.Kind==NativeNavKind.FieldCurrent)return 60033;
        if(item.Kind==NativeNavKind.Provider)return 104;
        if(item.Kind==NativeNavKind.Duty)
        {
            if(Sheet<ContentFinderCondition>()?.GetRowOrDefault(item.Id) is ContentFinderCondition content&&content.ContentType.IsValid)
            {
                var id=content.ContentType.Value.Icon;
                if(id!=0)return id;
            }
            return 61801;
        }
        if(item.Quest is {} card&&Sheet<Quest>()?.GetRowOrDefault(card.Id) is Quest q&&q.EventIconType.IsValid)
        {
            var icon=q.EventIconType.Value;
            if(icon.MapIconAvailable!=0)return icon.MapIconAvailable+(item.Accepted&&icon.IconRange>1?1u:0u);
        }
        return item.Accepted?71021u:71020u;
    }
    internal string NativeQuestStatus => _questMoveStatus.Length>0?_questMoveStatus:currentMove.Status;
    internal unsafe List<NativeQuestCard> NativeQuestCards()
    {
        List<NativeQuestCard> cards=[];
        if(!Service.PlayerState.IsLoaded)return cards;
        var mgr=QuestManager.Instance();if(mgr==null)return cards;
        foreach(var work in mgr->NormalQuests)
        {
            if(work.QuestId==0)continue;
            uint id=0x10000u|work.QuestId;
            if(Sheet<Quest>()?.GetRowOrDefault(id) is not Quest q||!mgr->IsQuestAccepted(id))continue;
            byte seq=QuestManager.GetQuestSequence(id);
            var native=TrackedQuestPoints(id,seq);
            var points=native.Found?native.Points:StaticQuestPoints(q,seq);
            var map=AgentMap.Instance();
            var point=FantasiaQuestGuideLogic.PickDestination(points,Service.ClientState.TerritoryType,map==null?0:map->CurrentMapId,Service.ObjectTable.LocalPlayer?.Position);
            var labels=ReadQuestText(q);
            string objective=native.Objectives.Count>0?string.Join(" / ",native.Objectives):
                labels.TryGetValue(seq,out var now)&&now.Count>0?string.Join(" / ",now):
                seq==255?"報告・完了地点":"ジャーナルで目的を確認";
            List<uint> sequences=[];foreach(var todo in q.TodoParams)if(todo.ToDoCompleteSeq!=0)sequences.Add(todo.ToDoCompleteSeq);
            var nextSeq=FantasiaQuestGuideLogic.NextSequence(seq,sequences);
            string next=nextSeq is {} step&&labels.TryGetValue(step,out var future)&&future.Count>0?string.Join(" / ",future):
                nextSeq==255?"報告・完了":"";
            string place=point is {} destination?QuestPointText(destination)+(points.Count>1?$"（候補{points.Count}件）":""):"目的地不明";
            cards.Add(new(id,seq,q.Name.ToString(),objective,next,place,point.HasValue,options.SelectedQuestId==id));
        }
        // Keep the macro-tracked quest at the top, preserve game order for the rest.
        return cards.OrderByDescending(x=>x.Tracked).ToList();
    }
    internal unsafe void NativeQuestCommand(NativeQuestCard shown,NativeQuestAction action)
    {
        if(!Service.PlayerState.IsLoaded||!options.Navigation)return;
        var mgr=QuestManager.Instance();if(mgr==null)return;
        if(!NativeQuestModel.SameStage(shown,shown.Id,QuestManager.GetQuestSequence(shown.Id),mgr->IsQuestAccepted(shown.Id))||
           Sheet<Quest>()?.GetRowOrDefault(shown.Id) is not Quest q)
        {_questMoveStatus="クエストが更新されました。再度選択してください。";return;}
        if(action==NativeQuestAction.Track)
        {
            options.SelectedQuestId=options.SelectedQuestId==shown.Id?0:shown.Id;save();
            _questMoveStatus=options.SelectedQuestId==0?"マクロ対象を解除しました。":"マクロ対象に設定しました。";return;
        }
        if(action==NativeQuestAction.Start){if(questionable.Connected)questionable.Start(shown.Id);return;}
        // Never trust a cached destination from the UI: resolve the actual current stage again.
        var native=TrackedQuestPoints(shown.Id,shown.Sequence);
        var points=native.Found?native.Points:StaticQuestPoints(q,shown.Sequence);
        var map=AgentMap.Instance();
        if(PickQuestMovePoint(shown.Id,shown.Sequence,points,map==null?0:map->CurrentMapId) is not {} point)
        {_questMoveStatus="現在の目的地を取得できません。";return;}
        if(action==NativeQuestAction.Mark)
        {
            var surveyed=SelectedSurvey(shown.Id,shown.Sequence,point);
            if(!surveyed.CanMove){_questMoveStatus="指定地点を確認できません。";return;}
            var marker=surveyed.State==QuestSurveyState.Pending?surveyed.Point:
                surveyed.State==QuestSurveyState.None?ResolveNpc(point):point;
            _questMoveStatus=FlagQuestPoint(marker,true)?"旗を設定しました。":"旗を設定できませんでした。";
        }
        else if(action==NativeQuestAction.Move)MoveQuestPoint(point,shown.Id,shown.Sequence);
    }
    internal void NativeFlagMove(){if(options.Navigation&&!questionable.Running){_questMoveStatus="";currentMove.StartFlag();}}
    internal void NativeNearestMove(){if(options.Navigation&&!questionable.Running){_questMoveStatus="";currentMove.StartFlagNearest();}}
    internal void NativeStop(){_questMoveStatus="";currentMove.Cancel();}
    private NativeNavItem ActiveNavItem(NativeQuestCard card,NativeNavKind kind,uint source,uint territory)
        =>new(kind,source,territory,card,true,(card.Tracked?"★ ":"")+card.Name,card.Objective,card.Next,card.Place,
            NativeQuestModel.QuestButtons(true,card.Tracked,card.HasTarget,questionable.Connected));
    internal unsafe NativeNavPage NativePage(NativeNavTab tab,string filter,IReadOnlySet<uint>? windExpanded=null)
    {
        if(!Service.PlayerState.IsLoaded)return new("ログイン後に利用できます。",[]);
        if(tab==NativeNavTab.Quests)
        {
            var accepted=NativeQuestCards().Select(card=>ActiveNavItem(card,NativeNavKind.Quest,card.Id,0)).ToList();
            var available=AvailableJobQuestItems();
            return new(NativeQuestModel.QuestHeader(accepted.Count,available.Count),NativeQuestModel.QuestCards([],accepted.Concat(available)));
        }
        if(tab==NativeNavTab.Currents)return NativeWindPage(windExpanded??new HashSet<uint>{CurrentWindAreaTerritory});
        if(tab==NativeNavTab.Bookmarks)return NativeBookmarkPage();
        if(tab==NativeNavTab.Automation)
        {
            List<NativeNavButton> buttons=[];
            if(questionable.Connected)
            {
                buttons.Add(new(NativeNavAction.OpenProvider,"画面"));
                buttons.Add(new(NativeNavAction.ProviderConfig,"設定"));
                buttons.Add(new(NativeNavAction.ProviderJournal,"対応クエスト"));
                buttons.Add(new(NativeNavAction.ProviderStop,"停止",questionable.Running||questionable.Owned));
            }
            string quest=questionable.CurrentQuest.Length>0?"Quest #"+questionable.CurrentQuest:"";
            return new("戦闘・ID・ソロ戦闘は手動。ムービーはスキップしません。",
                [new(NativeNavKind.Provider,0,0,null,false,"Questionable 連携",questionable.Status,
                questionable.Running?(questionable.Waiting?"手動操作待ち":"進行中")+" "+quest:"",
                questionable.Task,buttons)]);
        }
        if(!_dutyLoaded||UIState.Instance()==null)return new("更新するとレベルに合う未解放IDを表示します。",[]);
        List<NativeNavItem> locked=[];
        foreach(var c in _locked)
        {
            if(UIState.IsInstanceContentUnlocked(c.Content.RowId))continue;
            string name=c.Name.ToString();
            if(name.Length==0||!name.Contains(filter,StringComparison.OrdinalIgnoreCase))continue;
            var quest=UnlockQuest(c);
            string objective=quest is Quest q?"解放："+q.Name.ToString():"関連クエストなし / 必要IL "+c.ItemLevelRequired;
            List<string> prerequisiteNames=[];
            if(quest is Quest prev)foreach(var prerequisite in prev.PreviousQuest)if(prerequisite.RowId!=0&&!Complete(prerequisite.RowId))prerequisiteNames.Add(QuestName(prerequisite.RowId));
            string prereq=string.Join(" / ",prerequisiteNames);
            string place=quest is Quest loc&&loc.IssuerLocation.IsValid?Location(loc.IssuerLocation.Value):"";
            locked.Add(new(NativeNavKind.Duty,c.RowId,0,null,false,$"Lv{c.ClassJobLevelRequired}  {name}",objective,prereq,place,
                [new(NativeNavAction.Map,"地図",quest is Quest uq&&uq.IssuerLocation.IsValid)]));
        }
        return new($"未解放ID  {locked.Count}件",locked);
    }
    internal unsafe void NativeNavCommand(NativeNavItem item,NativeNavAction action)
    {
        if(!options.Navigation||!Service.PlayerState.IsLoaded||!item.Buttons.Any(b=>b.Action==action&&b.Enabled))return;
        if(item.Kind is NativeNavKind.Bookmark or NativeNavKind.BookmarkRegister){NativeBookmarkCommand(item,action);return;}
        if(item.Kind==NativeNavKind.Quest&&item.Quest is {} card)
        {
            if(!item.Accepted){NativeAvailableJobQuestCommand(item,action);return;}
            NativeQuestCommand(card,action switch{NativeNavAction.Track=>NativeQuestAction.Track,NativeNavAction.Mark=>NativeQuestAction.Mark,NativeNavAction.Start=>NativeQuestAction.Start,_=>NativeQuestAction.Move});
            return;
        }
        if(item.Kind==NativeNavKind.Provider)
        {
            if(!questionable.Connected)return;
            switch(action)
            {
                case NativeNavAction.OpenProvider:Service.CommandManager.ProcessCommand("/qst");break;
                case NativeNavAction.ProviderConfig:Service.CommandManager.ProcessCommand("/qst config");break;
                case NativeNavAction.ProviderJournal:Service.CommandManager.ProcessCommand("/qst journal");break;
                case NativeNavAction.ProviderStop:if(questionable.Owned||questionable.Running)questionable.Stop();break;
            }
            return;
        }
        if(item.Kind==NativeNavKind.Duty)
        {
            if(action!=NativeNavAction.Map||Sheet<ContentFinderCondition>()?.GetRowOrDefault(item.Id) is not ContentFinderCondition c||
                UIState.IsInstanceContentUnlocked(c.Content.RowId))return;
            if(UnlockQuest(c) is Quest q&&q.IssuerLocation.IsValid)OpenMap(q.IssuerLocation.Value);
            return;
        }
        // The selected wind item may belong to any area; revalidate that
        // exact catalog group, its live unlock state and the current quest stage.
        EnsureWindCatalog();
        var state=GamePlayer.Instance();
        var area=_windAreas.FirstOrDefault(a=>a.Territory==item.Territory);
        if(state==null||area==null||!area.Ids.Contains(item.Id)||state->IsAetherCurrentUnlocked(item.Id)||
            Sheet<AetherCurrent>()?.GetRowOrDefault(item.Id) is not {} windCurrent)
        {_questMoveStatus="風脈の状況が変わりました。";return;}
        if(item.Kind==NativeNavKind.FieldCurrent&&windCurrent.Quest.RowId==0&&_currentLocations.TryGetValue(item.Id,out var loc)&&
            loc.Territory.RowId==area.Territory&&loc.Map.RowId!=0)
        {
            var point=new QuestGuidePoint(loc.Territory.RowId,loc.Map.RowId,new(loc.X,loc.Y,loc.Z),EventObjectBaseId:WindObject(item.Id,loc));
            if(action==NativeNavAction.Mark)_questMoveStatus=FlagQuestPoint(point,true)?"旗を設定しました。":"旗を設定できませんでした。";
            else if(action==NativeNavAction.Move&&!questionable.Running)MoveQuestPoint(point,windId:item.Id);
            return;
        }
        if(item.Kind==NativeNavKind.CurrentQuest&&item.Quest is {} quest&&windCurrent.Quest.RowId!=0&&
            FantasiaQuestGuideLogic.CurrentQuest(item.Id,windCurrent.Quest.RowId)==quest.Id)
        {
            var mgr=QuestManager.Instance();
            if(mgr==null||mgr->IsQuestAccepted(quest.Id)!=item.Accepted||Complete(quest.Id))
            {_questMoveStatus="クエストが更新されました。再選択してください。";return;}
            if(item.Accepted)
            {
                NativeQuestCommand(quest,action switch{NativeNavAction.Track=>NativeQuestAction.Track,NativeNavAction.Mark=>NativeQuestAction.Mark,NativeNavAction.Start=>NativeQuestAction.Start,_=>NativeQuestAction.Move});
                return;
            }
            if(action==NativeNavAction.Start&&questionable.Connected){NoteQuestIntent(quest.Id);questionable.Start(quest.Id);return;}
            if(Sheet<Quest>()?.GetRowOrDefault(quest.Id) is Quest q&&q.IssuerLocation.IsValid)
            {
                var point=Point(q.IssuerLocation.Value);
                if(action is NativeNavAction.Mark or NativeNavAction.Move)NoteQuestIntent(quest.Id);
                if(action==NativeNavAction.Mark)_questMoveStatus=FlagQuestPoint(ResolveNpc(point),true)?"旗を設定しました。":"旗を設定できませんでした。";
                else if(action==NativeNavAction.Move)MoveQuestPoint(point,quest.Id,0);
            }
            return;
        }
        _questMoveStatus="現在の風脈データと一致しません。";
    }
    private unsafe void DrawQuests()
    {
        ImGui.TextWrapped(options.SelectedQuestId!=0?$"マクロ対象：{QuestName(options.SelectedQuestId)}  /fantasia questflag":"/fantasia questflag はマクロ対象未設定時に地図の旗へ移動します。");
        var mgr=QuestManager.Instance();if(mgr==null)return;
        DrawAvailableJobQuests();
        foreach(var work in mgr->NormalQuests)
        {
            if(work.QuestId==0)continue;
            uint id=0x10000u|work.QuestId;
            if(Sheet<Quest>()?.GetRowOrDefault(id) is Quest q)DrawQuestDestination(q,$"q{id}",false);
        }
    }
    private readonly List<ContentFinderCondition> _locked=[];
    private readonly Dictionary<uint,Quest> _unlockQuests=[];
    private bool _dutyLoaded;
    internal unsafe void NativeRefreshDuties()
    {
            _locked.Clear();_unlockQuests.Clear();_dutyLoaded=true;
            var state=UIState.Instance();if(state==null)return;
            foreach(var q in Sheet<Quest>()!)if(q.InstanceContentUnlock.RowId!=0)_unlockQuests.TryAdd(q.InstanceContentUnlock.RowId,q);
            foreach(var c in Sheet<ContentFinderCondition>()!)
                if(c.IsInDutyFinder&&!c.PvP&&c.ContentLinkType==1&&c.ClassJobLevelRequired<=Service.PlayerState.Level&&c.Content.RowId!=0&&!UIState.IsInstanceContentUnlocked(c.Content.RowId))
                    _locked.Add(c);
            _locked.Sort((a,b)=>a.ClassJobLevelRequired.CompareTo(b.ClassJobLevelRequired));
    }
    private Quest? UnlockQuest(ContentFinderCondition c)
    {
        Quest? quest=_unlockQuests.TryGetValue(c.Content.RowId,out var q)?q:null;
        if(quest==null&&c.UnlockCriteria.RowId>=0x10000)quest=Sheet<Quest>()?.GetRowOrDefault(c.UnlockCriteria.RowId);
        return quest;
    }
    private unsafe void DrawDuties()
    {
        if(ImGui.Button("未解放リスト更新"))NativeRefreshDuties();
        ImGui.InputText("検索",ref _dutySearch,100);
        if(!_dutyLoaded){ImGui.TextDisabled("更新ボタンで現在のレベルの未解放コンテンツを取得します。");return;}
        foreach(var c in _locked)
        {
            var name=c.Name.ToString();if(name.Length==0||!name.Contains(_dutySearch,StringComparison.OrdinalIgnoreCase))continue;
            ImGui.TextColored(new Vector4(.8f,.9f,1,1),$"Lv{c.ClassJobLevelRequired}  {name}");
            Quest? quest=UnlockQuest(c);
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

