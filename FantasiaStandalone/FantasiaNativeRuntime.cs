using Dalamud.Plugin;
using KamiToolKit;
using KamiToolKit.BaseTypes;
using KamiToolKit.Nodes;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Data.Parsing.Uld;

namespace Fantasia;

// One lazy toolkit owner for every Fantasia native window. Individual windows
// may open/close independently; dispose them before shutting down the toolkit.
internal sealed class FantasiaNativeRuntime(IDalamudPluginInterface pi)
{
    private Task? _initialization;
    public NativeBumperCapture Bumpers{get;}=new();
    private bool _started,_ready,_disposed;
    public bool Failed{get;private set;}
    public bool Prepare()
    {
        if(_disposed||Failed)return false;
        if(_ready)return true;
        try
        {
            if(!_started){_started=true;_initialization=KamiToolKitLibrary.InitializeAsync(pi,"Fantasia");}
            if(_initialization is {IsCompleted:true}){_initialization.GetAwaiter().GetResult();_ready=true;}
            return _ready;
        }
        catch(Exception e){Failed=true;Service.Logger.Error(e,"Fantasia shared native toolkit initialization");return false;}
    }
    public async ValueTask DisposeAsync()
    {
        if(_disposed)return;
        _disposed=true;
        Bumpers.Dispose();
        if(_initialization!=null)try{await _initialization;}catch(Exception e){Service.Logger.Debug(e,"Fantasia native init shutdown");}
        if(_started)try{await KamiToolKitLibrary.DisposeAsync();}catch(Exception e){Service.Logger.Error(e,"Fantasia shared native toolkit shutdown");}
    }
}

// Shared native styling and focus behavior. No modifications to game-owned addons.
internal abstract unsafe class FantasiaNativeWindow:NativeAddon
{
    protected static readonly Vector4 Gold=new(1f,.86f,.61f,1f),White=new(.98f,.96f,.90f,1f),Muted=new(.84f,.82f,.76f,1f);
    protected TextNode AddText(float x,float y,float width,float height,uint font,Vector4 color,bool multiline=false)
    {
        var node=new TextNode{Position=ContentStartPosition+new Vector2(x,y),Size=new(width,height),FontSize=font,TextColor=color,LineSpacing=font+2};
        if(multiline)node.AddTextFlags(TextFlags.MultiLine,TextFlags.WordWrap);
        else node.AddTextFlags(TextFlags.Ellipsis);
        node.AttachNode(this);return node;
    }
    protected TextButtonNode AddButton(float x,float y,float width,string label,Action action,int nav)
    {
        var node=new TextButtonNode{Position=ContentStartPosition+new Vector2(x,y),Size=new(width,26),String=label,OnClick=action,NavIndex=nav};
        node.AttachNode(this);return node;
    }
    protected void AddBar(float x,float y,float width,float height,Vector4 color)
    {
        var line=new ColorImageNode{Position=ContentStartPosition+new Vector2(x,y),Size=new(width,height),Color=color};
        line.AttachNode(this);
    }

    protected static bool MatchesFocus(AtkResNode* owner,AtkResNode* collision,AtkResNode* focus)
        =>focus!=null&&(focus==owner||focus==collision);
    protected static void FocusComponent(AtkUnitBase* addon,ComponentNode target)
    {
        // Only called during this addon's own frame while it owns focus.
        var component=target.ComponentBase;
        if(component==null||component->OwnerNode==null||!target.IsVisible)return;
        // Request both component and visible controller-cursor focus through the native UI API.
        addon->SetComponentFocusNode(component);
        var collision=(AtkResNode*)target.CollisionNode.Node;
        if(collision!=null)addon->SetFocusNode(collision,true);
    }

    protected static void Set(TextNode node,string value,bool force=false)
    {if(force||node.String.ToString()!=value)node.String=value;}

}
