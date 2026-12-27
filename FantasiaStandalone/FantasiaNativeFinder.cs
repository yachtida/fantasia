using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.BaseTypes;
using KamiToolKit.Nodes;
using Lumina.Data.Parsing.Uld;

namespace Fantasia;

// Native presentation for confirmed CF/entry contexts. Original overlay remains
// available during load, when disabled, or when native initialization fails.
internal sealed class FantasiaNativeFinder(FantasiaNativeRuntime runtime,FantasiaDutyGuide guide,Func<bool> enabled,Func<bool> bumpers)
{
    private readonly NativeFinderSession _session=new();
    private FinderMemoAddon? _addon;
    private FinderMemoTab? _tab;
    private bool _manualFromFinder,_tabClosing,_tabFailed;
    private long _nextTabOpen;
    private NativeFinderRightEdge _rightEdge;
    private NativeFinderContext? _manual;
    private bool _toggle,_disposed,_failed,_closing,_explicitOpen;
    private long _nextOpen;
    public bool SuppressOverlay{get;private set;}
    public bool IsOpen=>_addon?.IsOpen==true;
    public string Status{get;private set;}="ネイティブ攻略メモ：手動／突入時";
    public void Toggle(){if(!_disposed)_toggle=true;}
    public bool Page(int delta)
    {
        if(!IsOpen||_closing)return false;
        _addon!.PageAcross(delta);return true;
    }
    public unsafe void Update()
    {
        if(_disposed)return;
        SuppressOverlay=false;
        if(_failed)return;
        try
        {
            if(!guide.NativeFinderSafe)
            {
                _session.Reset();_rightEdge=default;_manual=null;_manualFromFinder=false;_toggle=false;_explicitOpen=false;CloseTab();Close();return;
            }
            var finder=(AtkUnitBase*)Service.GameGui.GetAddonByName("ContentsFinder").Address;
            bool cfVisible=finder!=null&&finder->IsVisible;
            UpdateTab(cfVisible?finder:null);
            HandleFinderRight(cfVisible?finder:null);
            var automatic=enabled()?guide.CurrentNativeFinder():null;
            if(_manualFromFinder)
            {
                if(!cfVisible){_manual=null;_manualFromFinder=false;_explicitOpen=false;}
                else if(_manual!=null)_manual=guide.SelectedFinder()??new NativeFinderContext(0,NativeFinderPhase.Manual);
            }
            bool open=IsOpen;
            if(_closing)
            {
                if(open){SuppressOverlay=automatic!=null&&_session.Dismissed;return;}
                _closing=false;
            }
            _session.Observe(automatic,open);
            if(_toggle)
            {
                _toggle=false;
                if(open){_session.Dismiss();_manual=null;_manualFromFinder=false;_explicitOpen=false;SuppressOverlay=automatic!=null;Close();return;}
                _session.Reopen();_explicitOpen=true;
                if(automatic==null){_manual=cfVisible?guide.SelectedFinder()??new NativeFinderContext(0,NativeFinderPhase.Manual):guide.ManualNativeFinder();_manualFromFinder=cfVisible;}
            }
            // If a manually opened window is closed by the game's X/B/Esc,
            // do not reopen it until explicitly requested.
            if(_manual!=null&&!open&&!_explicitOpen){_manual=null;_manualFromFinder=false;}
            if(automatic!=null){_manual=null;_manualFromFinder=false;}
            var context=automatic??_manual;
            if(context==null){Close();return;}
            if(automatic!=null&&_session.Dismissed){SuppressOverlay=true;Close();return;}
            if(!runtime.Prepare())
            {
                if(runtime.Failed)throw new InvalidOperationException("Native toolkit initialization failed");
                Status="ネイティブ攻略メモを初期化中…";return;
            }
            _addon??=new FinderMemoAddon(guide,bumpers,runtime.Bumpers)
            {
                InternalName="FantasiaFinderMemo",Title="Fantasia",Subtitle="攻略メモ",Size=new(690,448),
                RememberClosePosition=true,DisableClamping=false,RespectCloseAll=true,OpenWindowSoundEffectId=0
            };
            _addon.SetContext(context.Value);
            if(!open&&Environment.TickCount64>=_nextOpen)
            {
                _nextOpen=Environment.TickCount64+500;
                _addon.OpenWithoutFocus=!_explicitOpen;
                _addon.Open();
            }
            if(IsOpen)
            {
                _explicitOpen=false;
                SuppressOverlay=automatic!=null;
                Status="ネイティブ攻略メモを表示中";
                _session.Observe(automatic,true);
            }
        }
        catch(Exception e)
        {
            _failed=true;SuppressOverlay=false;CloseTab();Close();
            Status="ネイティブ攻略メモを開始できませんでした。通常表示に戻しました。";
            Service.Logger.Error(e,"Fantasia native finder window");
        }
    }
    // A deliberate right press at the edge of the game's own CF navigation
    // opens/focuses the memo. If CF handled right and changed its focus/choice,
    // leave that behavior alone. The small companion stays non-focusable.
    private unsafe void HandleFinderRight(AtkUnitBase* finder)
    {
        var manager=RaptureAtkUnitManager.Instance();
        var input=UIInputData.Instance();
        bool usable=enabled()&&finder!=null&&manager!=null&&manager->FocusedAddon==finder&&input!=null;
        if(!usable){_rightEdge=default;return;}
        var context=guide.SelectedFinder();
        if(context==null||IsTextFocus(finder->ComponentFocusNode)||IsTextFocus(manager->CursorFocusNode))
        {_rightEdge=default;return;}
        var agent=AgentContentsFinder.Instance();
        var key=new NativeFinderFocusKey((nint)finder->FocusNode,(nint)finder->ComponentFocusNode,(nint)manager->CursorFocusNode,
            agent==null?context.Value.Duty:agent->SelectedDuty.Id);
        var raw=input->GamepadInputs.Buttons|input->GamepadInputs2.Buttons;
        if((raw&(GamepadButtonsFlags.L2|GamepadButtonsFlags.R2))!=0){_rightEdge=default;return;}
        const GamepadButtonsFlags right=GamepadButtonsFlags.DPadRight;
        bool held=(raw&right)!=0;
        bool pressed=((input->GamepadInputs.ButtonsPressed|input->GamepadInputs2.ButtonsPressed)&right)!=0||input->IsInputIdPressed(InputId.VIRTUAL_PAD_RIGHT);
        bool released=((input->GamepadInputs.ButtonsReleased|input->GamepadInputs2.ButtonsReleased)&right)!=0||input->IsInputIdReleased(InputId.VIRTUAL_PAD_RIGHT);
        if(!_rightEdge.Sample(key,held,pressed,released))return;
        if(IsOpen)_addon?.FocusSelectedStage();
        else _toggle=true;
    }
    private static unsafe bool IsTextFocus(AtkResNode* node)
    {
        for(int i=0;i<8&&node!=null;i++,node=node->ParentNode)
            if(node->GetAsAtkComponentTextInput()!=null||node->GetAsAtkComponentNumericInput()!=null)return true;
        return false;
    }
    private unsafe void UpdateTab(AtkUnitBase* finder)
    {
        if(!enabled()||finder==null||_tabFailed){CloseTab();return;}
        try
        {
            if(!runtime.Prepare())return;
            _tab??=new FinderMemoTab(Toggle,()=>IsOpen)
            {
                InternalName="FantasiaFinderTab",Title="Fantasia",Subtitle="",Size=new(142,44),
                RememberClosePosition=false,DisableClamping=false,RespectCloseAll=false,
                DisableScaleContextOption=true,EnableContextMenu=false,OpenWindowSoundEffectId=0
            };
            if(_tabClosing)
            {
                if(_tab.IsOpen)return;
                _tabClosing=false;
            }
            if(!_tab.IsOpen&&Environment.TickCount64>=_nextTabOpen)
            {
                _nextTabOpen=Environment.TickCount64+300;
                _tab.Open();
            }
            _tab.Anchor(finder);
        }
        catch(Exception e)
        {
            _tabFailed=true;CloseTab();Service.Logger.Error(e,"Fantasia CF memo tab");
        }
    }
    private void CloseTab()
    {
        if(_tab?.IsOpen==true&&!_tabClosing){_tabClosing=true;_tab.Close();}
    }
    private void Close()
    {
        if(_addon?.IsOpen==true&&!_closing){_closing=true;_addon.Close();}
    }
    public void StopRequests(){_disposed=true;SuppressOverlay=false;_toggle=false;}
    public async ValueTask DisposeAsync()
    {
        StopRequests();
        if(_tab!=null)try{await _tab.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia native finder tab dispose");}
        if(_addon!=null)try{await _addon.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia native finder dispose");}

    }
}

// Small independently owned native button; never attaches nodes to ContentsFinder.
internal sealed unsafe class FinderMemoTab(Action toggle,Func<bool> memoOpen):FantasiaNativeWindow
{
    private TextButtonNode? _button;
    protected override void OnSetup(AtkUnitBase* addon,Span<AtkValue> values)
    {
        MakePassive(addon);
        addon->DisableShowHideSoundEffects=true;
        if(WindowNode is KamiToolKit.Nodes.WindowNode window)
        {
            window.HeaderContainerNode.IsVisible=false;
            window.HeaderCollisionNode.IsVisible=false;
        }
        _button=new TextButtonNode{Position=new(8,8),Size=new(126,28),String="攻略メモ",FontSize=14,NavIndex=0,OnClick=toggle};
        _button.AttachNode(this);
        Anchor((AtkUnitBase*)Service.GameGui.GetAddonByName("ContentsFinder").Address);
    }
    // This companion is a visible mouse/touch button, not a second gamepad
    // navigation destination. Same controller-nav flag as the toolkit overlay,
    // without click-through so the button remains clickable.
    private static void MakePassive(AtkUnitBase* addon)
    {
        addon->DisableFocusOnShow=true;
        addon->DisableFocusability=true;
        addon->Flags1A2|=0x2;
    }
    protected override void OnShow(AtkUnitBase* addon)
    {
        MakePassive(addon);
        base.OnShow(addon);
    }
    public void Anchor(AtkUnitBase* finder)
    {
        if(finder==null||!finder->IsVisible||InternalAddon==null)return;
        var screen=AtkStage.Instance()->ScreenSize;
        var pos=NativeFinderLayout.TabPosition(finder->X,finder->Y,finder->GetScaledWidth(true),finder->GetScaledHeight(true),
            InternalAddon->GetScaledWidth(true),InternalAddon->GetScaledHeight(true),screen.Width,screen.Height);
        if(InternalAddon->X!=(short)pos.X||InternalAddon->Y!=(short)pos.Y)SetWindowPosition(new(pos.X,pos.Y));
    }
    protected override void OnUpdate(AtkUnitBase* addon)
    {
        if(_button==null)return;
        string label=memoOpen()?"メモを閉じる":"攻略メモ →";
        if(_button.String.ToString()!=label)_button.String=label;
    }
    protected override void OnFinalize(AtkUnitBase* addon)
    {
        _button=null;base.OnFinalize(addon);
    }
}

internal sealed unsafe class FinderMemoAddon(FantasiaDutyGuide guide,Func<bool> exclusiveBumpers,NativeBumperCapture bumpers):FantasiaNativeWindow
{
    private const float ListWidth=235,RightX=248,RowY=64,RowHeight=26;
    private const int ListRows=10;
    private readonly record struct ListRow(ListButtonNode Button,IconImageNode Icon);
    private readonly List<ListRow> _rows=[];
    private readonly List<TextNode> _detailRows=[];
    private ScrollingNode<ResNode>? _detailScroll;
    private long _lastScrollTick;
    private float _scrollRemainder;
    private readonly NativeBumperCapture _bumper=bumpers;
    private NativeFinderContext _context;
    private NativeFinderDocument? _document;
    private IReadOnlyList<NativeFinderLine> _lines=[];
    private TextNode? _title,_status,_stageTitle,_category,_leftPage;
    private TextButtonNode? _leftPrev,_leftNext;
    private int _stage,_listPage,_guideRevision=int.MinValue;
    private bool _capture,_captureShoulders,_firstPlacement=true;
    public bool OpenWithoutFocus{get;set;}=true;
    public void FocusSelectedStage()
    {
        if(!IsOpen||InternalAddon==null)return;
        InternalAddon->Focus();
        int row=_stage-_listPage*ListRows;
        if(row>=0&&row<_rows.Count)FocusComponent(InternalAddon,_rows[row].Button);
    }
    public void SetContext(NativeFinderContext context)
    {
        int revision=guide.GuideDataRevision;
        bool changed=_document==null||_document.Duty!=context.Duty||_guideRevision!=revision||
            context.Duty==0&&_context.Phase!=context.Phase;
        _context=context;
        if(changed){_guideRevision=revision;_document=guide.BuildNativeFinder(context);_stage=_listPage=0;WrapDetail();}
        if(_rows.Count!=ListRows)return;
        if(_status!=null)Set(_status,context.Status);
        if(changed)Render();
    }
    protected override void OnSetup(AtkUnitBase* addon,Span<AtkValue> values)
    {
        addon->DisableFocusOnShow=OpenWithoutFocus;
        addon->DisableShowHideSoundEffects=true;
        _rows.Clear();_detailRows.Clear();_capture=false;_lastScrollTick=0;_scrollRemainder=0;
        _title=AddText(0,4,ContentSize.X-210,28,17,Gold);
        _status=AddText(0,32,ContentSize.X,22,12,Muted);
        AddText(ContentSize.X-208,8,208,22,12,Muted).String="LB / RB：戦闘　R：詳細スクロール";
        AddBar(0,55,ContentSize.X,1,new(.66f,.54f,.32f,.6f));
        AddBar(ListWidth+6,61,1,330,new(.65f,.54f,.33f,.45f));
        AddBar(RightX,61,ContentSize.X-RightX,330,new(.04f,.04f,.04f,.20f));
        for(int i=0;i<ListRows;i++)
        {
            int index=i;
            var row=new ListButtonNode{Position=ContentStartPosition+new Vector2(0,RowY+i*RowHeight),Size=new(ListWidth,RowHeight),String="",FontSize=13,NavIndex=10+i,OnClick=()=>SelectStage(_listPage*ListRows+index)};
            row.AttachNode(this);
            var icon=new IconImageNode{Position=new(5,4),Size=new(18,18),FitTexture=true,IconId=61801};icon.AttachNode(row);
            row.LabelNode.Position=new(27,2);row.LabelNode.Size=new(ListWidth-30,RowHeight-3);
            _rows.Add(new(row,icon));
        }
        float footer=RowY+ListRows*RowHeight+8;
        _leftPrev=AddButton(0,footer,65,"前へ",()=>ListPage(-1),30);
        _leftPage=AddText(67,footer+3,ListWidth-134,22,13,White);_leftPage.AlignmentType=AlignmentType.Center;
        _leftNext=AddButton(ListWidth-65,footer,65,"次へ",()=>ListPage(1),31);
        float width=ContentSize.X-RightX-18;
        _stageTitle=AddText(RightX+9,65,width,28,15,Gold);
        _category=AddText(RightX+9,94,width,20,12,Muted);
        AddBar(RightX+9,116,width,1,new(.65f,.54f,.33f,.45f));
        _detailScroll=new ScrollingNode<ResNode>{Position=ContentStartPosition+new Vector2(RightX+9,122),AutoHideScrollBar=true,ScrollSpeed=38};
        _detailScroll.ContentNode.Size=new(width-12,19);
        _detailScroll.Size=new(width,footer+26-122);
        _detailScroll.AttachNode(this);
        WrapDetail();Render();
        // A new automatic memo should not cover the center of CF. Respect any
        // remembered native position; only move from the toolkit's centered default.
        if(_firstPlacement&&OpenWithoutFocus)
        {
            _firstPlacement=false;
            var screen=AtkStage.Instance()->ScreenSize;
            var center=new Vector2(screen.Width/2f-Size.X/2f,screen.Height/2f-Size.Y/2f);
            if(Math.Abs(addon->X-center.X)<4&&Math.Abs(addon->Y-center.Y)<4)
                SetWindowPosition(new(Math.Max(0,screen.Width-Size.X-12),Math.Max(0,center.Y)));
        }
    }
    private void WrapDetail()
    {
        _lines=_document!=null&&_stage>=0&&_stage<_document.Stages.Count?
            NativeFinderLayout.Wrap(_document.Stages[_stage].Lines):[];
        _scrollRemainder=0;
    }
    private void SelectStage(int index)
    {
        if(_document==null||index<0||index>=_document.Stages.Count||index==_stage)return;
        _stage=index;_listPage=index/ListRows;WrapDetail();Render();
    }
    private void ListPage(int delta)
    {
        if(_document==null)return;
        int page=Math.Clamp(_listPage+delta,0,Math.Max(0,(_document.Stages.Count-1)/ListRows));
        if(page!=_listPage)SelectStage(page*ListRows);
    }
    public void PageAcross(int delta)
    {
        if(_document==null||_detailScroll==null||delta==0)return;
        var bar=_detailScroll.ScrollBarNode;
        int before=(int)bar.ScrollPosition;
        int next=NativeFinderLayout.ClampScroll(before+delta*(int)_detailScroll.Height,bar.ScrollMaxPosition);
        if(before!=next){bar.ScrollPosition=next;return;}
        int stage=_stage+Math.Sign(delta);
        if(stage<0||stage>=_document.Stages.Count)return;
        SelectStage(stage);
        if(delta<0)_detailScroll.ScrollToEnd();
    }
    private void Render()
    {
        if(_document==null||_rows.Count!=ListRows)return;
        Set(_title!,_document.Title);Set(_status!,_context.Status);
        for(int i=0;i<ListRows;i++)
        {
            var row=_rows[i];int index=_listPage*ListRows+i;
            bool show=index<_document.Stages.Count;
            row.Button.IsVisible=show;row.Button.IsEnabled=show;row.Icon.IsVisible=show;
            if(!show)continue;
            var stage=_document.Stages[index];
            row.Button.String=NativeQuestModel.Compact(stage.Title,31);row.Button.IsSelected=index==_stage;
            row.Button.LabelNode.TextColor=index==_stage?Gold:White;
            row.Icon.IconId=stage.Category=="ボス"?61801u:104u;
        }
        _leftPrev!.IsEnabled=_listPage>0;_leftNext!.IsEnabled=(_listPage+1)*ListRows<_document.Stages.Count;
        Set(_leftPage!,$"{_listPage+1} / {Math.Max(1,(_document.Stages.Count+ListRows-1)/ListRows)}");
        RenderDetail();FocusGraph();
    }
    private void RenderDetail()
    {
        if(_document==null||_detailScroll==null)return;
        var stage=_document.Stages[_stage];
        Set(_stageTitle!,stage.Title);Set(_category!,stage.Category);
        float width=_detailScroll.Width-12;
        while(_detailRows.Count<_lines.Count)
        {
            var node=new TextNode{Position=new(0,_detailRows.Count*19),Size=new(width,19),FontSize=14,TextColor=White};
            node.AttachNode(_detailScroll.ContentNode);
            _detailRows.Add(node);
        }
        for(int i=0;i<_detailRows.Count;i++)
        {
            var node=_detailRows[i];node.IsVisible=i<_lines.Count;
            if(i>=_lines.Count)continue;
            var line=_lines[i];node.TextColor=line.Important?Gold:White;Set(node,line.Text);
        }
        _detailScroll.ScrollToStart();
        _detailScroll.ContentNode.Height=Math.Max(19,_lines.Count*19);
        _detailScroll.UpdateLayout();
        _detailScroll.ScrollToStart();
    }
    private void FocusGraph()
    {
        var nav=new List<ComponentNode>();
        foreach(var r in _rows)if(r.Button.IsVisible)nav.Add(r.Button);
        foreach(var b in new[]{_leftPrev,_leftNext})if(b?.IsEnabled==true)nav.Add(b);
        var points=nav.Select(n=>new NativeFocusPosition(n.NavIndex,n.X+n.Width/2,n.Y+n.Height/2)).ToArray();
        foreach(var node in nav)
        {
            node.NavUp=NativeQuestModel.FocusNeighbor(points,node.NavIndex,0,-1);
            node.NavDown=NativeQuestModel.FocusNeighbor(points,node.NavIndex,0,1);
            node.NavLeft=NativeQuestModel.FocusNeighbor(points,node.NavIndex,-1,0);
            node.NavRight=NativeQuestModel.FocusNeighbor(points,node.NavIndex,1,0);
        }
    }
    protected override void OnUpdate(AtkUnitBase* addon)
    {
        var manager=RaptureAtkUnitManager.Instance();
        bool focused=IsOpen&&guide.NativeFinderSafe&&manager!=null&&manager->FocusedAddon==addon;
        bool shoulders=exclusiveBumpers();
        if(focused&&(!_capture||_captureShoulders!=shoulders))
        {
            _capture=_bumper.Start(addon,shoulders,true);_captureShoulders=shoulders;
        }
        else if(!focused&&_capture){_bumper.Stop(addon);_capture=false;}
        int step=_bumper.TakeStep(addon);
        long now=Environment.TickCount64;
        long elapsed=_lastScrollTick==0?0:Math.Clamp(now-_lastScrollTick,0,100);
        _lastScrollTick=focused?now:0;
        if(!focused||_document==null){_scrollRemainder=0;return;}
        if(_capture&&_detailScroll!=null)
        {
            int axis=_bumper.ReadRightStickY(addon);
            float change=NativeFinderLayout.StickScroll(axis,elapsed);
            if(change==0)_scrollRemainder=0;
            else
            {
                change+=_scrollRemainder;
                int pixels=(int)change;_scrollRemainder=change-pixels;
                var bar=_detailScroll.ScrollBarNode;
                if(pixels!=0)bar.ScrollPosition=NativeFinderLayout.ClampScroll((int)bar.ScrollPosition+pixels,bar.ScrollMaxPosition);
            }
        }
        if(step!=0&&_document.Stages.Count>0)
        {
            SelectStage(Math.Clamp(_stage+step,0,_document.Stages.Count-1));
            int row=_stage-_listPage*ListRows;if(row>=0&&row<_rows.Count)FocusComponent(addon,_rows[row].Button);
            return;
        }
        for(int i=0;i<_rows.Count;i++)
        {
            var row=_rows[i].Button;
            if(!row.IsVisible||row.ComponentBase==null)continue;
            var owner=(AtkResNode*)row.ComponentBase->OwnerNode;var collision=(AtkResNode*)row.CollisionNode.Node;
            if(MatchesFocus(owner,collision,addon->FocusNode)||MatchesFocus(owner,collision,addon->ComponentFocusNode)||MatchesFocus(owner,collision,manager->CursorFocusNode))
            {SelectStage(_listPage*ListRows+i);break;}
        }
    }
    protected override void OnHide(AtkUnitBase* addon){_bumper.Stop(addon);_capture=false;_lastScrollTick=0;_scrollRemainder=0;base.OnHide(addon);}
    protected override void OnFinalize(AtkUnitBase* addon)
    {
        _bumper.Stop(addon);_capture=false;_rows.Clear();_detailRows.Clear();
        _title=_status=_stageTitle=_category=_leftPage=null;_detailScroll=null;
        _leftPrev=_leftNext=null;
        base.OnFinalize(addon);
    }

}
