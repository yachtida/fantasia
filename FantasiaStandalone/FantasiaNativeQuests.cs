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
            {InternalName="FantasiaQuestList",Title="進行中クエスト",Size=new(474,520),
             RememberClosePosition=true,DisableClamping=false,RespectCloseAll=true};
            _addon.Open();
            Status="ネイティブクエスト一覧を開きました。";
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
    private sealed record Row(TextNode Title,TextNode Objective,TextNode Next,TextNode Place,
        TextButtonNode Track,TextButtonNode Mark,TextButtonNode Move);
    private readonly List<Row> _rows=[];
    private readonly NativeQuestCard?[] _visible=new NativeQuestCard?[NativeQuestModel.PageSize];
    private TextNode? _status,_pageLabel;
    private TextButtonNode? _prev,_next,_flag,_stop;
    private int _page;
    private long _refresh;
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
        _rows.Clear();Array.Clear(_visible);_page=0;_refresh=0;
        _flag=AddButton(0,0,110,"旗へ移動",()=>Safe(guide.NativeFlagMove),1);
        _stop=AddButton(116,0,100,"移動中止",()=>Safe(guide.NativeStop),2);
        _status=AddText(0,31,ContentSize.X,39,12);
        for(int i=0;i<NativeQuestModel.PageSize;i++)
        {
            int row=i;float y=74+i*120;
            var title=AddText(0,y,ContentSize.X,20,14);
            var objective=AddText(0,y+21,ContentSize.X,30,12);
            var next=AddText(0,y+51,ContentSize.X,17,12);
            var place=AddText(0,y+69,ContentSize.X,17,12);
            var track=AddButton(0,y+87,136,"追跡設定",()=>Invoke(row,NativeQuestAction.Track),3+i*3);
            var mark=AddButton(142,y+87,122,"マーク",()=>Invoke(row,NativeQuestAction.Mark),4+i*3);
            var move=AddButton(270,y+87,122,"目的地へ移動",()=>Invoke(row,NativeQuestAction.Move),5+i*3);
            _rows.Add(new(title,objective,next,place,track,mark,move));
        }
        _prev=AddButton(0,439,96,"前へ",()=>{_page--;_refresh=0;},12);
        _pageLabel=AddText(105,444,ContentSize.X-210,20,12);
        _next=AddButton(ContentSize.X-96,439,96,"次へ",()=>{_page++;_refresh=0;},13);
        Refresh();
    }
    private void Safe(Action action)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.GameGui.GameUiHidden||
            Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78]||
            Service.Condition[ConditionFlag.BetweenAreas]||Service.ClientState.IsPvP)return;
        try{action();_refresh=0;}catch(Exception e){Service.Logger.Debug(e,"Fantasia native quest action");}
    }
    private void Invoke(int row,NativeQuestAction action)
    {
        if(_visible[row] is not {} item)return;
        Safe(()=>guide.NativeQuestCommand(item,action));
    }
    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if(!enabled()||!Service.PlayerState.IsLoaded||Service.ClientState.IsPvP)return;
        if(Environment.TickCount64>=_refresh&&_rows.Count==NativeQuestModel.PageSize)Refresh();
    }
    private void Refresh()
    {
        _refresh=Environment.TickCount64+750;
        var cards=guide.NativeQuestCards();
        _page=NativeQuestModel.ClampPage(_page,cards.Count);
        if(_status!=null)Set(_status,NativeQuestModel.Compact(guide.NativeQuestStatus,100));
        for(int i=0;i<_rows.Count;i++)
        {
            int index=_page*NativeQuestModel.PageSize+i;
            var row=_rows[i];var card=index<cards.Count?cards[index]:null;
            _visible[i]=card;
            bool visible=card!=null;
            row.Title.IsVisible=row.Objective.IsVisible=row.Next.IsVisible=row.Place.IsVisible=visible;
            row.Track.IsVisible=row.Mark.IsVisible=row.Move.IsVisible=visible;
            if(card==null)continue;
            Set(row.Title,(card.Tracked?"★ ":"")+NativeQuestModel.Compact(card.Name,33));
            Set(row.Objective,NativeQuestModel.Compact(card.Objective,68));
            Set(row.Next,card.Next.Length>0?"次： "+NativeQuestModel.Compact(card.Next,36):"");
            Set(row.Place,NativeQuestModel.Compact(card.Place,36));
            row.Track.String=card.Tracked?"追跡解除":"追跡設定";
            row.Mark.IsEnabled=row.Move.IsEnabled=card.HasTarget;
        }
        if(_pageLabel!=null)Set(_pageLabel,cards.Count==0?"進行中クエストなし":$"{_page+1} / {NativeQuestModel.PageCount(cards.Count)}  全{cards.Count}件");
        if(_prev!=null)_prev.IsEnabled=_page>0;
        if(_next!=null)_next.IsEnabled=_page+1<NativeQuestModel.PageCount(cards.Count);
        // Native button focus graph: enabled/visible components only, including page controls.
        List<TextButtonNode> nav=[];
        if(_flag!=null)nav.Add(_flag);if(_stop!=null)nav.Add(_stop);
        foreach(var row in _rows)foreach(var button in new[]{row.Track,row.Mark,row.Move})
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
    protected override void OnFinalize(AtkUnitBase* addon)
    {
        // The toolkit/game owns attached nodes. Do not manually free them a second time.
        _rows.Clear();Array.Clear(_visible);_status=_pageLabel=null;_prev=_next=_flag=_stop=null;
        base.OnFinalize(addon);
    }
}
