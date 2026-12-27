using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit;
using KamiToolKit.BaseTypes;
using KamiToolKit.Nodes;
using Lumina.Data.Parsing.Uld;

namespace Fantasia;

// Opt-in experimental UI; KTK is not initialized at plugin startup. No native
// game addon is modified or replaced; this creates one separate NativeAddon.
internal sealed class FantasiaNativeQuests(IDalamudPluginInterface pi,FantasiaGuide guide,Func<bool> enabled,Action fallback)
{
    private bool _requested,_disposed,_started,_ready,_failed;
    private Task? _initialization;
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
            if(_initialization is {} init&&init.IsCompleted)
            {
                _initialization=null;
                init.GetAwaiter().GetResult();
                _ready=true;
                Status="ネイティブUIを準備しました。";
            }
            if(!_requested)return;
            if(_addon?.IsOpen==true){_requested=false;_addon.Close();return;}
            if(!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP||
                Service.Condition[ConditionFlag.BetweenAreas]||Service.GameGui.GameUiHidden||
                Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78])
            {_requested=false;Status="ログイン後、通常フィールドで開いてください。";return;}
            if(!_ready)
            {
                if(!_started)
                {
                    _started=true;Status="ネイティブUIを初期化中…";
                    // The toolkit schedules its own required game-thread work.
                    _initialization=KamiToolKitLibrary.InitializeAsync(pi,"Fantasia");
                }
                return;
            }
            _requested=false;
            _addon??=new QuestAddon(guide,()=>!_disposed&&enabled())
            {InternalName="FantasiaQuestList",Title="探索ナビ",Size=new(500,580),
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
        if(_initialization!=null)
            try{await _initialization;}catch(Exception e){Service.Logger.Debug(e,"Fantasia native init shutdown");}
        if(_addon!=null)
            try{await _addon.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia native addon close");}
        if(_started)
            try{await KamiToolKitLibrary.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia native toolkit shutdown");}
    }
}

internal sealed unsafe class QuestAddon(FantasiaGuide guide,Func<bool> enabled):NativeAddon
{
    private sealed record Row(TextNode Title,TextNode Objective,TextNode Next,TextNode Place,TextButtonNode[] Actions);
    private readonly List<Row> _rows=[];
    private readonly NativeNavItem?[] _visible=new NativeNavItem?[NativeQuestModel.PageSize];
    private readonly List<TextButtonNode> _tabs=[];
    private TextNode? _status,_header,_pageLabel;
    private TextButtonNode? _prev,_next,_flag,_stop,_nearest,_refreshDuties;
    private TextInputNode? _search;
    private NativeNavTab _tab=NativeNavTab.Quests;
    private string _filter="";
    private int _page;
    private long _refresh;
    private static readonly string[] TabNames=["進行中","風脈","自動進行","未解放ID"];
    private TextNode AddText(float x,float y,float width,float height,uint font)
    {
        var node=new TextNode{Position=ContentStartPosition+new Vector2(x,y),Size=new(width,height),FontSize=font,LineSpacing=font+2};
        node.AddTextFlags(TextFlags.MultiLine,TextFlags.WordWrap);node.AttachNode(this);return node;
    }
    private TextButtonNode AddButton(float x,float y,float width,string label,Action action,int nav)
    {
        var node=new TextButtonNode{Position=ContentStartPosition+new Vector2(x,y),Size=new(width,26),
            String=label,OnClick=action,NavIndex=nav};
        node.AttachNode(this);return node;
    }
    protected override void OnSetup(AtkUnitBase* addon,Span<AtkValue> values)
    {
        _rows.Clear();_tabs.Clear();Array.Clear(_visible);_page=0;_refresh=0;
        float tabWidth=(ContentSize.X-12)/4;
        for(int i=0;i<4;i++)
        {
            var tab=(NativeNavTab)i;
            _tabs.Add(AddButton(i*(tabWidth+4),0,tabWidth,TabNames[i],()=>ChangeTab(tab),1+i));
        }
        _flag=AddButton(0,32,110,"旗へ移動",()=>Safe(guide.NativeFlagMove),5);
        _nearest=AddButton(116,32,181,"テレポ（ギル消費）",()=>Safe(guide.NativeNearestMove),6);
        _stop=AddButton(303,32,100,"移動中止",()=>Safe(guide.NativeStop),7);
        _search=new TextInputNode{Position=ContentStartPosition+new Vector2(0,64),Size=new(280,26),
            MaxCharacters=100,ShowLimitText=false,PlaceholderString="ID名で検索",AutoSelectAll=false,NavIndex=8,
            OnInputReceived=text=>{_filter=text.ToString();_page=0;_refresh=0;}};
        _search.AttachNode(this);
        _refreshDuties=AddButton(286,64,122,"更新",()=>Safe(guide.NativeRefreshDuties),9);
        _status=AddText(0,64,ContentSize.X,39,12);
        _header=AddText(0,104,ContentSize.X,26,13);
        float buttonWidth=(ContentSize.X-18)/4;
        for(int i=0;i<NativeQuestModel.PageSize;i++)
        {
            int row=i;float y=133+i*112;
            var title=AddText(0,y,ContentSize.X,20,14);
            var objective=AddText(0,y+21,ContentSize.X,29,12);
            var next=AddText(0,y+50,ContentSize.X,16,12);
            var place=AddText(0,y+66,ContentSize.X,16,12);
            var buttons=new TextButtonNode[4];
            for(int j=0;j<buttons.Length;j++)
            {
                int slot=j;
                buttons[j]=AddButton(j*(buttonWidth+6),y+84,buttonWidth,"",()=>Invoke(row,slot),10+i*4+j);
            }
            _rows.Add(new(title,objective,next,place,buttons));
        }
        _prev=AddButton(0,477,96,"前へ",()=>{_page--;_refresh=0;},22);
        _pageLabel=AddText(105,482,ContentSize.X-210,20,12);
        _next=AddButton(ContentSize.X-96,477,96,"次へ",()=>{_page++;_refresh=0;},23);
        if(_tab==NativeNavTab.Duties)Safe(guide.NativeRefreshDuties);
        Refresh();
    }
    private void ChangeTab(NativeNavTab tab)
    {
        if(!enabled()||tab==_tab)return;
        _search?.ClearFocus();_tab=tab;_page=0;_refresh=0;Array.Clear(_visible);
        if(tab==NativeNavTab.Duties)Safe(guide.NativeRefreshDuties);
        Refresh();
    }
    private void Safe(Action action)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.GameGui.GameUiHidden||
            Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||
            Service.Condition[ConditionFlag.BetweenAreas]||Service.ClientState.IsPvP)return;
        try{action();_refresh=0;}catch(Exception e){Service.Logger.Debug(e,"Fantasia native navigation action");}
    }
    private void Invoke(int row,int slot)
    {
        if(_visible[row] is not {} item||slot>=item.Buttons.Count||!item.Buttons[slot].Enabled)return;
        var action=item.Buttons[slot].Action;
        Safe(()=>guide.NativeNavCommand(item,action));
    }
    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP)return;
        if(Environment.TickCount64>=_refresh&&_rows.Count==NativeQuestModel.PageSize)Refresh();
    }
    private void Refresh()
    {
        _refresh=Environment.TickCount64+750;
        var page=guide.NativePage(_tab,_filter);
        var cards=page.Items;_page=NativeQuestModel.ClampPage(_page,cards.Count);
        bool duties=_tab==NativeNavTab.Duties;
        if(_search!=null)_search.IsVisible=duties;
        if(_refreshDuties!=null)_refreshDuties.IsVisible=duties;
        if(_status!=null){_status.IsVisible=!duties;Set(_status,NativeQuestModel.Compact(guide.NativeQuestStatus,100));}
        if(_header!=null)Set(_header,NativeQuestModel.Compact(page.Header,53));
        for(int i=0;i<_tabs.Count;i++)SetButton(_tabs[i],(i==(int)_tab?"● ":"")+TabNames[i]);
        for(int i=0;i<_rows.Count;i++)
        {
            int index=_page*NativeQuestModel.PageSize+i;
            var row=_rows[i];var card=index<cards.Count?cards[index]:null;
            _visible[i]=card;
            bool visible=card!=null;
            row.Title.IsVisible=row.Objective.IsVisible=row.Next.IsVisible=row.Place.IsVisible=visible;
            for(int j=0;j<row.Actions.Length;j++)
            {
                bool has=card!=null&&j<card.Buttons.Count;
                var button=row.Actions[j];button.IsVisible=has;button.IsEnabled=has&&card!.Buttons[j].Enabled;
                if(has)SetButton(button,card!.Buttons[j].Label);
            }
            if(card==null)continue;
            Set(row.Title,NativeQuestModel.Compact(card.Title,35));
            Set(row.Objective,NativeQuestModel.Compact(card.Objective,75));
            Set(row.Next,card.Next.Length>0?(_tab==NativeNavTab.Quests||card.Kind==NativeNavKind.CurrentQuest?"次： ":"")+NativeQuestModel.Compact(card.Next,40):"");
            Set(row.Place,NativeQuestModel.Compact(card.Place,41));
        }
        if(_pageLabel!=null)Set(_pageLabel,cards.Count==0?"表示項目なし":$"{_page+1} / {NativeQuestModel.PageCount(cards.Count)}  全{cards.Count}件");
        if(_prev!=null)_prev.IsEnabled=_page>0;
        if(_next!=null)_next.IsEnabled=_page+1<NativeQuestModel.PageCount(cards.Count);
        // Native focus graph only references visible and enabled components.
        List<ComponentNode> nav=[.._tabs];
        if(_flag!=null)nav.Add(_flag);if(_nearest!=null)nav.Add(_nearest);if(_stop!=null)nav.Add(_stop);
        if(duties&&_search!=null)nav.Add(_search);
        if(duties&&_refreshDuties!=null)nav.Add(_refreshDuties);
        foreach(var row in _rows)foreach(var button in row.Actions)
            if(button.IsVisible&&button.IsEnabled)nav.Add(button);
        if(_prev?.IsEnabled==true)nav.Add(_prev);if(_next?.IsEnabled==true)nav.Add(_next);
        for(int i=0;i<nav.Count;i++)
        {
            var prior=nav[(i+nav.Count-1)%nav.Count].NavIndex;var after=nav[(i+1)%nav.Count].NavIndex;
            nav[i].NavUp=nav[i].NavLeft=prior;nav[i].NavDown=nav[i].NavRight=after;
        }
    }
    private static void Set(TextNode node,string value)
    {if(node.String.ToString()!=value)node.String=value;}
    private static void SetButton(TextButtonNode node,string value)
    {if(node.String.ToString()!=value)node.String=value;}
    protected override void OnFinalize(AtkUnitBase* addon)
    {
        _rows.Clear();_tabs.Clear();Array.Clear(_visible);_status=_header=_pageLabel=null;_prev=_next=_flag=_nearest=_stop=_refreshDuties=null;_search=null;
        base.OnFinalize(addon);
    }
}
