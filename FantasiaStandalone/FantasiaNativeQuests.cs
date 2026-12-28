using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit;
using KamiToolKit.BaseTypes;
using KamiToolKit.Nodes;
using Lumina.Data.Parsing.Uld;

namespace Fantasia;

// Opt-in experimental UI; KTK is not initialized at plugin startup. No native
// game addon is modified or replaced; this creates one separate NativeAddon.
internal sealed class FantasiaNativeQuests(FantasiaNativeRuntime runtime,FantasiaGuide guide,Func<bool> enabled,Func<bool> exclusiveBumpers,Action fallback)
{
    private bool _requested,_disposed,_failed;
    private QuestAddon? _addon;
    public string Status {get;private set;}="実験的：ゲーム標準UIの新規ウィンドウ。";
    public bool IsOpen=>_addon?.IsOpen==true;
    internal void Toggle()
    {
        if(_disposed)return;
        if(_failed){fallback();return;}
        _requested=!_requested;
    }
    internal void Update()
    {
        if(_disposed)return;
        try
        {
            if(!enabled())
            {
                _requested=false;
                if(_addon?.IsOpen==true)_addon.Close();
                return;
            }
            if(!_requested)return;
            if(_addon?.IsOpen==true){_requested=false;_addon.Close();return;}
            if(!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||
                Service.Condition[ConditionFlag.BetweenAreas]||Service.GameGui.GameUiHidden||
                Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78])
            {_requested=false;Status="ログイン後、通常フィールドで開いてください。";return;}
            if(!runtime.Prepare())
            {
                if(runtime.Failed)throw new InvalidOperationException("Native toolkit initialization failed");
                Status="ネイティブUIを初期化中…";return;
            }
            _requested=false;
            _addon??=new QuestAddon(guide,()=>!_disposed&&enabled(),exclusiveBumpers,runtime.Bumpers)
            {InternalName="FantasiaQuestList",Title="Fantasia",Subtitle="Navigation",Size=new(690,450),
             RememberClosePosition=true,DisableClamping=false,RespectCloseAll=true};
            _addon.Open();
            Status="ネイティブ探索ナビを開きました。";
        }
        catch(Exception e)
        {
            _failed=true;_requested=false;Status="ネイティブUIを開始できませんでした。通常版に切り替えました。";
            Service.Logger.Error(e,"Fantasia native quest window");
            fallback();
        }
    }
    internal void StopRequests(){_disposed=true;_requested=false;}
    internal async ValueTask DisposeAsync()
    {
        StopRequests();
        if(_addon!=null)
            try{await _addon.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia native addon close");}


    }
}

internal sealed unsafe class QuestAddon(FantasiaGuide guide,Func<bool> enabled,Func<bool> exclusiveBumpers,NativeBumperCapture bumpers):FantasiaNativeWindow
{
    private sealed record ListRow(ListButtonNode Button,IconImageNode Icon);
    private readonly List<ListRow> _rows=[];
    private readonly List<TabBarRadioButtonNode> _tabs=[];
    private readonly List<TextButtonNode> _actions=[];
    private List<NativeNavItem> _cards=[];
    private NativeNavItem? _selected;
    private TextNode? _status,_header,_pageLabel,_detailTitle,_objectiveLabel,_objective,_nextLabel,_nextText,_placeLabel,_place;
    private IconImageNode? _detailIcon;
    private TextButtonNode? _prev,_next,_stop,_refreshDuties;
    private TextInputNode? _search;
    private NativeNavTab _tab=NativeNavTab.Quests;
    private string _filter="";
    private uint _windTerritory=uint.MaxValue;
    private readonly HashSet<uint> _windExpanded=[];
    private int _page,_selectedIndex,_pendingFocus;
    private long _refresh,_lastPageChange;
    private readonly NativeBumperCapture _bumpers=bumpers;
    private bool _bumperRequested;
    private const float ListWidth=254,RightX=270,RowY=82,RowHeight=25;
    private static readonly string[] TabNames=["進行中","風脈","自動進行","未解放ID","保存地点"];
    private static readonly uint[] TabIcons=[71021,60033,104,61801,60452];
    protected override void OnSetup(AtkUnitBase* addon,Span<AtkValue> values)
    {
        _cards.Clear();_rows.Clear();_tabs.Clear();_actions.Clear();_windExpanded.Clear();_windTerritory=uint.MaxValue;_selected=null;_page=0;_selectedIndex=0;_refresh=0;_lastPageChange=0;_pendingFocus=0;_bumperRequested=false;
        float tabWidth=(ContentSize.X-68)/TabNames.Length;
        AddText(0,5,32,22,12,Muted).String="LB";
        AddText(ContentSize.X-30,5,30,22,12,Muted).String="RB";
        for(int i=0;i<TabNames.Length;i++)
        {
            var tab=(NativeNavTab)i;
            var node=new TabBarRadioButtonNode{Position=ContentStartPosition+new Vector2(32+i*(tabWidth+1),0),Size=new(tabWidth,26),String=TabNames[i],OnClick=()=>ConfirmTab(tab),NavIndex=1+i,FontSize=13};
            node.AttachNode(this);
            // Add icon within the native tab and reserve the label's space.
            var icon=new IconImageNode{Position=new(8,4),Size=new(18,18),FitTexture=true,IconId=TabIcons[i]};icon.AttachNode(node);
            node.LabelNode.Position=new(29,2);node.LabelNode.Size=new(tabWidth-33,22);
            _tabs.Add(node);
        }
        AddBar(0,29,ContentSize.X,1,new(.66f,.54f,.32f,.6f));
        _status=AddText(0,35,ContentSize.X-110,22,12,Muted);
        _search=new TextInputNode{Position=ContentStartPosition+new Vector2(0,34),Size=new(280,26),MaxCharacters=100,ShowLimitText=false,PlaceholderString="ID名で検索",AutoSelectAll=false,NavIndex=8,
            OnInputReceived=text=>{_filter=text.ToString();_cards.Clear();_selected=null;_page=0;_selectedIndex=0;_refresh=0;}};
        _search.AttachNode(this);
        _search.SetValueSilent(_filter);
        _refreshDuties=AddButton(286,34,100,"更新",()=>Safe(guide.NativeRefreshDuties),6);
        _stop=AddButton(ContentSize.X-104,34,104,"移動中止",()=>Safe(guide.NativeStop),7);
        _header=AddText(0,62,ListWidth,22,13,Gold);
        float rightWidth=ContentSize.X-RightX;
        AddBar(ListWidth+6,62,1,305,new(.65f,.54f,.33f,.45f));
        AddBar(RightX,62,rightWidth,305,new(.04f,.04f,.04f,.20f));
        for(int i=0;i<NativeQuestModel.PageSize;i++)
        {
            int index=i;
            var node=new ListButtonNode{Position=ContentStartPosition+new Vector2(0,RowY+i*RowHeight),Size=new(ListWidth,RowHeight),String="",FontSize=13,NavIndex=10+i,OnClick=()=>SelectRow(index)};
            node.AttachNode(this);
            var icon=new IconImageNode{Position=new(5,3),Size=new(NativeQuestModel.RowIconSize,NativeQuestModel.RowIconSize),FitTexture=true,IconId=71021};
            icon.AttachNode(node);
            node.LabelNode.Position=new(27,2);node.LabelNode.Size=new(ListWidth-30,RowHeight-3);
            _rows.Add(new(node,icon));
        }
        float footer=RowY+NativeQuestModel.PageSize*RowHeight+7;
        _prev=AddButton(0,footer,65,"前へ",()=>ChangePage(-1),30);
        _pageLabel=AddText(69,footer+3,ListWidth-138,22,13,White);
        _pageLabel.AlignmentType=AlignmentType.Center;
        _next=AddButton(ListWidth-65,footer,65,"次へ",()=>ChangePage(1),31);

        _detailIcon=new IconImageNode{Position=ContentStartPosition+new Vector2(RightX+9,71),Size=new(28,28),FitTexture=true,IconId=71021};
        _detailIcon.AttachNode(this);
        _detailTitle=AddText(RightX+48,68,rightWidth-58,40,16,Gold,true);
        AddBar(RightX+9,108,rightWidth-18,1,new(.65f,.54f,.33f,.45f));
        _objectiveLabel=AddText(RightX+9,116,rightWidth-18,18,12,Gold);_objectiveLabel.String="現在の目的";
        _objective=AddText(RightX+9,135,rightWidth-18,54,14,White,true);
        _nextLabel=AddText(RightX+9,192,rightWidth-18,18,12,Gold);_nextLabel.String="次の予定";
        _nextText=AddText(RightX+9,211,rightWidth-18,44,13,Muted,true);
        _placeLabel=AddText(RightX+9,258,rightWidth-18,18,12,Gold);_placeLabel.String="目的地";
        _place=AddText(RightX+9,277,rightWidth-18,34,13,White,true);
        float actionWidth=(rightWidth-24)/2;
        for(int i=0;i<4;i++)
        {
            int slot=i;float y=314+(i/2)*28;
            _actions.Add(AddButton(RightX+9+i%2*(actionWidth+6),y,actionWidth,"",()=>Invoke(slot),40+i));
        }
        if(_tab==NativeNavTab.Duties)Safe(guide.NativeRefreshDuties);
        Refresh();
    }
    private void ChangeTab(NativeNavTab tab)
    {
        if(!enabled()||tab==_tab)return;
        _search?.ClearFocus();_pendingFocus=0;_tab=tab;
        _search?.SetValueSilent(_filter);
        _cards.Clear();_selected=null;_page=0;_selectedIndex=0;_refresh=0;
        if(tab==NativeNavTab.Duties)Safe(guide.NativeRefreshDuties);
        Refresh();
    }
    private void ConfirmTab(NativeNavTab tab)
    {
        if(!enabled())return;
        ChangeTab(tab);
        // A confirm on the current radio tab must also enter the list.
        // Resolve the selected row after any imminent periodic refresh.
        _pendingFocus=-1;
    }
    private void ChangePage(int delta)
    {
        long now=Environment.TickCount64;
        if(!enabled()||now-_lastPageChange<180)return;
        int next=NativeQuestModel.ClampPage(_page+delta,_cards.Count);
        if(next==_page)return;
        _lastPageChange=now;_pendingFocus=0;_page=next;_selectedIndex=_page*NativeQuestModel.PageSize;_selected=null;
        // Update the number, buttons, rows and detail from one cached snapshot now,
        // rather than depending on the next periodic quest refresh.
        RenderPage(true);
    }
    private void SelectRow(int row)
    {
        int index=_page*NativeQuestModel.PageSize+row;
        if(!enabled()||index<0||index>=_cards.Count)return;
        _selectedIndex=index;
        RenderPage(true);
        if(_selected is {Kind:NativeNavKind.WindFolder} folder){ToggleWindFolder(folder.Territory);return;}
        // Confirm enters the detail actions; it never executes the action on the same press.
        if(_selected is {} card){int action=NativeQuestModel.PreferredAction(card.Buttons);if(action>=0)_pendingFocus=40+action;}
    }
    private void ToggleWindFolder(uint territory)
    {
        if(!_windExpanded.Add(territory))_windExpanded.Remove(territory);
        _pendingFocus=0;Refresh();
    }
    private void Safe(Action action)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.GameGui.GameUiHidden||
            Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||
            Service.Condition[ConditionFlag.BetweenAreas]||Service.ClientState.IsPvP)return;
        try{action();_refresh=0;}catch(Exception e){Service.Logger.Debug(e,"Fantasia native navigation action");}
    }
    private void Invoke(int slot)
    {
        if(_selected is not {} card||slot>=card.Buttons.Count||!card.Buttons[slot].Enabled)return;
        if(card.Kind==NativeNavKind.WindFolder&&card.Buttons[slot].Action==NativeNavAction.ToggleFolder){ToggleWindFolder(card.Territory);return;}
        Safe(()=>guide.NativeNavCommand(card,card.Buttons[slot].Action));
    }
    protected override void OnHide(AtkUnitBase* addon){_bumpers.Stop(addon);_bumperRequested=false;base.OnHide(addon);}

    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||Service.GameGui.GameUiHidden||Service.Condition[ConditionFlag.BetweenAreas]||Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78])
        {if(_bumperRequested){_bumpers.Stop(addon);_bumperRequested=false;}return;}
        if(_rows.Count!=NativeQuestModel.PageSize)return;
        var mgr=RaptureAtkUnitManager.Instance();
        bool focused=IsOpen&&mgr!=null&&mgr->FocusedAddon==addon&&!Service.GameGui.GameUiHidden&&!Service.Condition[ConditionFlag.BetweenAreas]&&!Service.Condition[ConditionFlag.WatchingCutscene]&&!Service.Condition[ConditionFlag.WatchingCutscene78];
        bool requested=focused&&exclusiveBumpers();
        if(requested!=_bumperRequested)
        {
            _bumperRequested=requested;
            if(requested)_bumpers.Start(addon);else _bumpers.Stop(addon);
        }
        int step=_bumpers.TakeStep(addon);
        if(focused&&step!=0)
        {
            var dest=NativeQuestModel.StepTab(_tab,step);
            ChangeTab(dest);
            _pendingFocus=1+(int)dest;
        }
        if(Environment.TickCount64>=_refresh)Refresh();
        if(!focused){_pendingFocus=0;return;}
        if(_pendingFocus!=0)
        {
            int nav=_pendingFocus;_pendingFocus=0;
            ComponentNode? target=null;
            if(nav==-1)nav=NativeQuestModel.ListFocusNavIndex(_page,_selectedIndex,_cards.Count);
            if(nav>=10&&nav<10+_rows.Count&&_rows[nav-10].Button.IsVisible&&_rows[nav-10].Button.IsEnabled)target=_rows[nav-10].Button;
            else if(nav>=40&&nav-40<_actions.Count&&_actions[nav-40].IsVisible&&_actions[nav-40].IsEnabled)target=_actions[nav-40];
            else if(nav>=1&&nav<=_tabs.Count)target=_tabs[nav-1];
            if(target!=null)FocusComponent(addon,target);
            return;
        }
        // Selected radio components can consume confirm without a value change.
        // Use the release edge only while an actual tab has native focus, so the
        // same button press cannot also confirm a list row or execute its action.
        var input=UIInputData.Instance();
        if(input!=null&&input->IsInputIdReleased(InputId.PAD_OK))
        {
            for(int i=0;i<_tabs.Count;i++)
            {
                var tab=_tabs[i];var component=tab.ComponentBase;
                if(component==null)continue;
                var owner=(AtkResNode*)component->OwnerNode;
                var collision=(AtkResNode*)tab.CollisionNode.Node;
                if(!MatchesFocus(owner,collision,addon->FocusNode)&&!MatchesFocus(owner,collision,addon->ComponentFocusNode)&&!MatchesFocus(owner,collision,mgr->CursorFocusNode))continue;
                ConfirmTab((NativeNavTab)i);return;
            }
        }
        // Following the actual native focus (not mouse position) keeps the detail in sync
        // as the controller traverses the list. No extra click or global input capture.
        for(int i=0;i<_rows.Count;i++)
        {
            var row=_rows[i].Button;
            if(!row.IsVisible)continue;
            var component=row.ComponentBase;
            if(component==null)continue;
            var owner=(AtkResNode*)component->OwnerNode;
            var collision=(AtkResNode*)row.CollisionNode.Node;
            var cursor=mgr->CursorFocusNode;
            if(!MatchesFocus(owner,collision,addon->FocusNode)&&!MatchesFocus(owner,collision,addon->ComponentFocusNode)&&!MatchesFocus(owner,collision,cursor))continue;
            int index=_page*NativeQuestModel.PageSize+i;
            if(index<_cards.Count&&index!=_selectedIndex){_selectedIndex=index;RenderPage(true);}
            break;
        }
    }
    private void Refresh()
    {
        _refresh=Environment.TickCount64+750;
        bool currents=_tab==NativeNavTab.Currents;
        bool quests=_tab==NativeNavTab.Quests;
        if(currents&&_windTerritory!=Service.ClientState.TerritoryType)
        {
            _windTerritory=Service.ClientState.TerritoryType;_windExpanded.Clear();
            uint local=guide.CurrentWindAreaTerritory;if(local!=0)_windExpanded.Add(local);
            _cards.Clear();_selected=null;_page=0;_selectedIndex=0;
        }
        var data=guide.NativePage(_tab,_filter,_windExpanded);
        var previous=_selected;
        // An expanded folder's children must stay immediately after their parent.
        // Other tabs retain stable cards; wind content keeps hierarchy order.
        _cards=currents?data.Items.ToList():quests?NativeQuestModel.QuestCards(_cards,data.Items):NativeQuestModel.StableCards(_cards,data.Items);
        _page=NativeQuestModel.ClampPage(_page,_cards.Count);
        if(previous!=null)
        {
            int old=_cards.FindIndex(x=>NativeQuestModel.SameItem(x,previous));
            if(old>=0&&(currents||quests||old/NativeQuestModel.PageSize==_page)){if(currents||quests)_page=old/NativeQuestModel.PageSize;_selectedIndex=old;}
        }
        if(_header!=null)Set(_header,NativeQuestModel.Compact(data.Header,30));
        bool duties=_tab==NativeNavTab.Duties;
        if(_search!=null)_search.IsVisible=duties;
        if(_refreshDuties!=null)_refreshDuties.IsVisible=duties;
        if(_stop!=null){_stop.IsVisible=guide.NativeMoveBusy;_stop.IsEnabled=guide.NativeMoveBusy;}
        if(_status!=null)
        {
            _status.IsVisible=!duties;
            _status.Position=ContentStartPosition+new Vector2(0,35);
            _status.Size=new(ContentSize.X-110,22);
            string status=guide.NativeQuestStatus;
            if(status.StartsWith("風脈を選ぶ")&&_tab!=NativeNavTab.Currents)status="上下：項目選択　決定：右側へ　左：一覧へ";
            if(_bumpers.Failed)status="LB/RB専有を開始できません。タブを直接選んでください。";
            Set(_status,NativeQuestModel.Compact(status,48));
        }
        for(int i=0;i<_tabs.Count;i++)
        {
            bool selected=i==(int)_tab;
            if(_tabs[i].IsChecked!=selected)_tabs[i].IsChecked=selected;
            _tabs[i].IsSelected=selected;
        }
        RenderPage(false);
    }
    private void RenderPage(bool force)
    {
        _page=NativeQuestModel.ClampPage(_page,_cards.Count);
        int first=_page*NativeQuestModel.PageSize;
        int last=Math.Min(_cards.Count-1,first+NativeQuestModel.PageSize-1);
        _selectedIndex=last>=first?Math.Clamp(_selectedIndex,first,last):0;
        _selected=last>=first?_cards[_selectedIndex]:null;
        // The page indicator is explicitly written before any row/texture update.
        if(_pageLabel!=null)_pageLabel.String=NativeQuestModel.PageLabel(_page,_cards.Count);
        if(_prev!=null)_prev.IsEnabled=_page>0;
        if(_next!=null)_next.IsEnabled=_page+1<NativeQuestModel.PageCount(_cards.Count);
        for(int i=0;i<_rows.Count;i++)
        {
            int index=first+i;var row=_rows[i];
            var card=index<_cards.Count?_cards[index]:null;
            row.Button.IsVisible=card!=null;row.Icon.IsVisible=card!=null;
            if(card==null){row.Button.String="";continue;}
            bool selected=index==_selectedIndex;
            if(row.Button.IsSelected!=selected)row.Button.IsSelected=selected;
            row.Button.TextColor=selected?Gold:White;
            var title=NativeQuestModel.Compact(card.Title,37);
            if(force||row.Button.String.ToString()!=title)row.Button.String=title;
            bool child=_tab==NativeNavTab.Currents&&card.Kind!=NativeNavKind.WindFolder;
            row.Icon.Position=new(child?20:5,3);
            row.Button.LabelNode.Position=new(child?42:27,2);
            row.Button.LabelNode.Size=new(ListWidth-(child?45:30),RowHeight-3);
            uint icon=guide.NativeIcon(card);
            if(row.Icon.IconId!=icon)row.Icon.IconId=icon;
        }
        RenderDetail(force);
        UpdateFocusGraph();
    }
    private void RenderDetail(bool force)
    {
        var card=_selected;
        bool visible=card!=null;
        if(_detailTitle!=null)Set(_detailTitle,card==null?"表示項目なし":NativeQuestModel.Compact(card.Title,55),force);
        if(_detailIcon!=null)
        {
            _detailIcon.IsVisible=visible;
            if(card!=null){uint icon=guide.NativeIcon(card);if(_detailIcon.IconId!=icon)_detailIcon.IconId=icon;}
        }
        if(_objectiveLabel!=null)_objectiveLabel.IsVisible=visible;
        if(_objective!=null){_objective.IsVisible=visible;Set(_objective,NativeQuestModel.Compact(card?.Objective,120),force);}
        if(_nextLabel!=null)_nextLabel.IsVisible=visible&&!string.IsNullOrWhiteSpace(card?.Next);
        if(_nextText!=null){_nextText.IsVisible=visible&&!string.IsNullOrWhiteSpace(card?.Next);Set(_nextText,NativeQuestModel.Compact(card?.Next,85),force);}
        bool hasNext=!string.IsNullOrWhiteSpace(card?.Next);
        if(_placeLabel!=null){_placeLabel.IsVisible=visible&&!string.IsNullOrWhiteSpace(card?.Place);_placeLabel.Position=ContentStartPosition+new Vector2(RightX+9,hasNext?258:192);}
        if(_place!=null){_place.IsVisible=visible&&!string.IsNullOrWhiteSpace(card?.Place);_place.Position=ContentStartPosition+new Vector2(RightX+9,hasNext?277:211);Set(_place,NativeQuestModel.Compact(card?.Place,70),force);}
        for(int i=0;i<_actions.Count;i++)
        {
            var button=_actions[i];bool show=card!=null&&i<card.Buttons.Count;
            button.IsVisible=show;button.IsEnabled=show&&card!.Buttons[i].Enabled;
            if(show)
            {
                button.TextColor=card!.Buttons[i].Action==NativeNavAction.Move?Gold:White;
                string label=card.Buttons[i].Label;
                if(force||button.String.ToString()!=label)button.String=label;
            }
        }
    }
    private void UpdateFocusGraph()
    {
        List<ComponentNode> nav=[.._tabs];
        if(_search?.IsVisible==true)nav.Add(_search);
        if(_refreshDuties?.IsVisible==true)nav.Add(_refreshDuties);
        if(_stop?.IsVisible==true)nav.Add(_stop);
        foreach(var row in _rows)if(row.Button.IsVisible)nav.Add(row.Button);
        if(_prev?.IsEnabled==true)nav.Add(_prev);if(_next?.IsEnabled==true)nav.Add(_next);
        foreach(var button in _actions)if(button.IsVisible&&button.IsEnabled)nav.Add(button);
        var points=nav.Select(n=>new NativeFocusPosition(n.NavIndex,n.X+n.Width/2,n.Y+n.Height/2)).ToArray();
        foreach(var node in nav)
        {
            node.NavUp=NativeQuestModel.FocusNeighbor(points,node.NavIndex,0,-1);
            node.NavDown=NativeQuestModel.FocusNeighbor(points,node.NavIndex,0,1);
            node.NavLeft=NativeQuestModel.FocusNeighbor(points,node.NavIndex,-1,0);
            node.NavRight=NativeQuestModel.FocusNeighbor(points,node.NavIndex,1,0);
        }
        int listRow=_selectedIndex-_page*NativeQuestModel.PageSize;
        if(_selected is {} selected&&listRow>=0&&listRow<_rows.Count&&_rows[listRow].Button.IsVisible)
        {
            int action=NativeQuestModel.PreferredAction(selected.Buttons);
            if(action>=0&&action<_actions.Count&&_actions[action].IsVisible&&_actions[action].IsEnabled)
                foreach(var row in _rows)if(row.Button.IsVisible)row.Button.NavRight=_actions[action].NavIndex;
            // Left from the first enabled action in either detail row returns to
            // the selected quest, not an unrelated entry aligned with that button.
            for(int i=0;i<_actions.Count;i++)
                if(_actions[i].IsVisible&&_actions[i].IsEnabled&&(i%2==0||!_actions[i-1].IsVisible||!_actions[i-1].IsEnabled))
                    _actions[i].NavLeft=_rows[listRow].Button.NavIndex;
        }
    }
    protected override void OnFinalize(AtkUnitBase* addon)
    {
        _bumpers.Stop(addon);_bumperRequested=false;
        _rows.Clear();_tabs.Clear();_actions.Clear();_cards.Clear();_selected=null;
        _status=_header=_pageLabel=_detailTitle=_objectiveLabel=_objective=_nextLabel=_nextText=_placeLabel=_place=null;
        _detailIcon=null;_prev=_next=_stop=_refreshDuties=null;_search=null;_pendingFocus=0;
        base.OnFinalize(addon);
    }
}
