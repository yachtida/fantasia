using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using Quest=Lumina.Excel.Sheets.Quest;
using Level=Lumina.Excel.Sheets.Level;
using GamePlayer=FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    private sealed record WindArea(uint Territory,uint Expansion,string Name,uint[] Ids);
    private sealed record WindView(WindArea Area,int Done,IReadOnlyList<NativeNavItem> Items);
    private readonly List<WindArea> _windAreas=[];
    private readonly Dictionary<uint,Level> _currentLocations=[];
    private bool _windCatalogLoaded;
    private List<WindView> _windViews=[];
    private long _windRefreshAt;
    private uint _windViewTerritory;
    private ulong _windPlayer;
    private string _windSearch="";
    private void EnsureWindCatalog()
    {
        if(_windCatalogLoaded)return;
        var areas=Sheet<AetherCurrentCompFlgSet>();
        var objects=Sheet<EObj>();var levels=Sheet<Level>();
        if(areas==null||objects==null||levels==null)return;
        _windAreas.Clear();_currentLocations.Clear();
        // The wind-current group points at its canonical territory. Do not enumerate
        // territory aliases/duty copies, and never include retired zero slots.
        Dictionary<uint,uint> territoryOf=[];
        foreach(var group in areas)
        {
            if(!group.Territory.IsValid||group.Territory.RowId==0)continue;
            var zone=group.Territory.Value;
            var ids=group.AetherCurrents.Select(c=>c.RowId).Where(id=>id>=0x2B0000).Distinct().Where(id=>!territoryOf.ContainsKey(id)).ToArray();
            if(ids.Length==0)continue;
            var title=zone.PlaceName.IsValid?zone.PlaceName.Value.Name.ToString():$"エリア {zone.RowId}";
            _windAreas.Add(new(zone.RowId,zone.ExVersion.RowId,title,ids));
            foreach(uint id in ids)territoryOf[id]=zone.RowId;
        }
        var objectToCurrent=new Dictionary<uint,uint>();
        foreach(var e in objects)if(territoryOf.ContainsKey(e.Data.RowId))objectToCurrent[e.RowId]=e.Data.RowId;
        // Scan immutable game tables only once, rather than rescanning them on
        // every territory change or native refresh.
        foreach(var loc in levels)
        {
            uint territory=loc.Territory.RowId;
            if(loc.Map.RowId==0||territory==0)continue;
            if(objectToCurrent.TryGetValue(loc.Object.RowId,out uint current)&&territoryOf.TryGetValue(current,out var owner)&&owner==territory)
                _currentLocations.TryAdd(current,loc);
            if(territoryOf.TryGetValue(loc.EventId.RowId,out var eventOwner)&&eventOwner==territory)_currentLocations.TryAdd(loc.EventId.RowId,loc);
            if(territoryOf.TryGetValue(loc.Object.RowId,out var objectOwner)&&objectOwner==territory)_currentLocations.TryAdd(loc.Object.RowId,loc);
        }
        _windCatalogLoaded=true;
    }
    private static uint CurrentWindTerritory(uint territory)
    {
        var zone=Sheet<TerritoryType>()?.GetRowOrDefault(territory);
        return zone is {} z&&z.AetherCurrentCompFlgSet.IsValid?z.AetherCurrentCompFlgSet.Value.Territory.RowId:0;
    }
    private unsafe IReadOnlyList<WindView> WindViews()
    {
        if(!Service.PlayerState.IsLoaded||GamePlayer.Instance()==null)return [];
        EnsureWindCatalog();
        if(!_windCatalogLoaded)return [];
        uint territory=Service.ClientState.TerritoryType,canonical=CurrentWindTerritory(territory);
        ulong playerId=Service.PlayerState.ContentId;
        long now=Environment.TickCount64;
        if(now<_windRefreshAt&&_windViewTerritory==territory&&_windPlayer==playerId)return _windViews;
        var state=GamePlayer.Instance();if(state==null)return [];
        _windRefreshAt=now+750;_windViewTerritory=territory;_windPlayer=playerId;
        var active=NativeQuestCards().ToDictionary(x=>x.Id);
        var player=Service.ObjectTable.LocalPlayer;
        var result=new List<WindView>();
        foreach(var area in NativeQuestModel.OrderWindAreas(_windAreas,canonical,a=>a.Territory,a=>a.Expansion))
        {
            int done=0,number=0;
            List<(float Distance,NativeNavItem Item)> fields=[];
            List<NativeNavItem> quests=[];
            foreach(uint id in area.Ids)
            {
                if(state->IsAetherCurrentUnlocked(id)){done++;continue;}
                if(Sheet<AetherCurrent>()?.GetRowOrDefault(id) is not {} c)
                {
                    fields.Add((float.MaxValue,new(NativeNavKind.FieldCurrent,id,area.Territory,null,false,
                        $"{area.Name}：風脈（データ不明）","現在の風脈データを確認できません。","","",[])));
                    continue;
                }
                if(c.Quest.RowId!=0)
                {
                    uint qid=FantasiaQuestGuideLogic.CurrentQuest(id,c.Quest.RowId);
                    if(Sheet<Quest>()?.GetRowOrDefault(qid) is not Quest q)
                    {
                        quests.Add(new(NativeNavKind.CurrentQuest,id,area.Territory,null,false,$"{area.Name}：クエスト風脈","クエスト情報なし","","",[]));continue;
                    }
                    NativeNavItem item;
                    if(active.TryGetValue(qid,out var card))item=ActiveNavItem(card,NativeNavKind.CurrentQuest,id,area.Territory);
                    else
                    {
                        bool completed=Complete(qid);
                        string nextText="";
                        if(area.Territory==canonical&&!completed)
                        {
                            var descriptions=ReadQuestText(q);var next=FantasiaQuestGuideLogic.NextSequence(0,descriptions.Keys);
                            if(next.HasValue&&descriptions.TryGetValue(next.Value,out var labels))nextText=string.Join(" / ",labels);
                        }
                        var questCard=new NativeQuestCard(qid,0,q.Name.ToString(),completed?"クリア済み・風脈の解放状況を確認":"未受注：開始地点",nextText,
                            !completed&&q.IssuerLocation.IsValid?Location(q.IssuerLocation.Value):"",!completed&&q.IssuerLocation.IsValid,false);
                        item=new(NativeNavKind.CurrentQuest,id,area.Territory,questCard,false,questCard.Name,questCard.Objective,questCard.Next,questCard.Place,
                            completed?[]:NativeQuestModel.QuestButtons(false,false,questCard.HasTarget,questionable.Connected));
                    }
                    quests.Add(item with{Title=area.Territory==canonical?item.Title:$"{area.Name}：{item.Title}",Objective=$"{area.Name}の風脈：{item.Objective}"});
                }
                else
                {
                    number++;
                    Level? loc=_currentLocations.TryGetValue(id,out var found)?found:null;
                    bool known=loc is Level l&&l.Map.RowId!=0&&l.Territory.RowId==area.Territory;
                    bool local=known&&area.Territory==canonical&&player!=null&&loc!.Value.Territory.RowId==territory;
                    float distance=local?Vector3.Distance(player!.Position,new(loc!.Value.X,loc.Value.Y,loc.Value.Z)):float.MaxValue;
                    string direction=local?"方角 "+DirectionFrom(player!.Position,new(loc!.Value.X,loc.Value.Y,loc.Value.Z))+"（直線距離）":"";
                    string title=(area.Territory==canonical?"フィールド風脈":area.Name+"：風脈")+" "+number+(local?$"  {distance:0}y":"");
                    fields.Add((distance,new(NativeNavKind.FieldCurrent,id,area.Territory,null,false,title,
                        direction.Length>0?direction:$"{area.Name}のフィールド風脈","交感は手動で行ってください。",
                        known?Location(loc!.Value):"座標データなし（風脈のコンパスで確認）",
                        [new(NativeNavAction.Mark,"マーク",known),new(NativeNavAction.Move,"移動",known&&!questionable.Running)])));
                }
            }
            result.Add(new(area,done,fields.OrderBy(x=>x.Distance).Select(x=>x.Item).Concat(quests).ToList()));
        }
        _windViews=result;return _windViews;
    }
    private NativeNavPage NativeWindPage(string filter)
    {
        var views=WindViews();
        uint current=CurrentWindTerritory(Service.ClientState.TerritoryType);
        var local=views.FirstOrDefault(v=>v.Area.Territory==current);
        int missing=views.Sum(v=>v.Items.Count);
        var all=views.SelectMany(v=>v.Items.Where(item=>NativeQuestModel.WindMatches(filter,v.Area.Name,item))).ToList();
        string header=local==null?$"未取得風脈 {missing}件":$"全未取得{missing}件｜現在地 {local.Done}/{local.Area.Ids.Length}";
        if(!string.IsNullOrWhiteSpace(filter))header+=$"（検索 {all.Count}件）";
        return new(header,all);
    }
    private void DrawCurrents()
    {
        var views=WindViews();
        uint current=CurrentWindTerritory(Service.ClientState.TerritoryType);
        ImGui.Text($"全エリアの未取得風脈：{views.Sum(v=>v.Items.Count)}件");
        ImGui.InputText("エリア・クエスト検索",ref _windSearch,100);
        foreach(var view in views)
        {
            bool local=view.Area.Territory==current;
            if(!local&&view.Items.Count==0)continue;
            var items=view.Items.Where(i=>NativeQuestModel.WindMatches(_windSearch,view.Area.Name,i)).ToList();
            if(items.Count==0&&!local)continue;
            ImGui.PushID((int)view.Area.Territory);
            string label=$"{(local?"★ 現在地　":"")}{view.Area.Name}  {view.Done}/{view.Area.Ids.Length}";
            if(ImGui.CollapsingHeader(label,local?ImGuiTreeNodeFlags.DefaultOpen:0))
            {
                ImGui.ProgressBar(view.Area.Ids.Length==0?0:(float)view.Done/view.Area.Ids.Length,new Vector2(-1,12));
                if(view.Done==view.Area.Ids.Length)ImGui.Text("このエリアの風脈は完了しました。");
                foreach(var item in items)
                {
                    if(item.Kind==NativeNavKind.CurrentQuest&&item.Quest is {} q&&Sheet<Quest>()?.GetRowOrDefault(q.Id) is Quest quest)
                    {DrawQuestDestination(quest,$"wind-{item.Id}",true);continue;}
                    ImGui.PushID((int)item.Id);
                    ImGui.TextColored(new Vector4(.5f,.85f,.95f,1),item.Title);
                    ImGui.TextWrapped(item.Place.Length>0?item.Place:item.Objective);
                    foreach(var b in item.Buttons)
                    {
                        ImGui.BeginDisabled(!b.Enabled);
                        if(ImGui.SmallButton(b.Label))NativeNavCommand(item,b.Action);
                        ImGui.EndDisabled();ImGui.SameLine();
                    }
                    if(item.Buttons.Count>0)ImGui.NewLine();
                    ImGui.Separator();ImGui.PopID();
                }
            }
            ImGui.PopID();
        }
    }
}
