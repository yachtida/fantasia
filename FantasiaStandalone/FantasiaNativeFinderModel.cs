using System.Globalization;
using System.Text;
namespace Fantasia;
internal enum NativeFinderPhase{Browse,Matched,Entry,Waiting,Manual}
internal readonly record struct NativeFinderContext(uint Duty,NativeFinderPhase Phase,int Remaining=0)
{
    public (uint,NativeFinderPhase) Key=>(Duty,Phase);
    public string Status=>Phase switch
    {
        NativeFinderPhase.Browse=>"CF選択中",
        NativeFinderPhase.Matched=>"突入確認",
        NativeFinderPhase.Entry=>$"突入直後・残り{Remaining}秒",
        NativeFinderPhase.Waiting=>"ルーレット・行き先確定待ち",
        _=>"攻略メモ",
    };
}
internal readonly record struct NativeFinderLine(string Text,bool Important=false);
internal sealed record NativeFinderStage(string Title,string Category,IReadOnlyList<NativeFinderLine> Lines);
internal sealed record NativeFinderDocument(uint Duty,string Title,IReadOnlyList<NativeFinderStage> Stages);
internal static class NativeFinderLayout
{
    // Fixed-size native text rows. Count wide Unicode characters as two columns,
    // keep grapheme clusters intact and never truncate any mechanics.
    public const int DetailRows=11;
    public const int DetailColumns=46;
    public static IReadOnlyList<NativeFinderLine> Wrap(IEnumerable<NativeFinderLine> lines,int columns=DetailColumns)
    {
        var result=new List<NativeFinderLine>();
        columns=Math.Max(4,columns);
        foreach(var row in lines)
        {
            foreach(var paragraph in (row.Text??"").Replace("\r","").Split('\n'))
            {
                var e=StringInfo.GetTextElementEnumerator(paragraph);var b=new StringBuilder();int width=0;
                while(e.MoveNext())
                {
                    string unit=e.GetTextElement();
                    int w=Rune.GetRuneAt(unit,0).Value<0x80?1:2;
                    if(width+w>columns&&b.Length>0){result.Add(new(b.ToString(),row.Important));b.Clear();width=0;}
                    b.Append(unit);width+=w;
                }
                if(b.Length>0||paragraph.Length==0)result.Add(new(b.ToString(),row.Important));
            }
        }
        return result;
    }
    // Anchor beside the base game window, not inside its content pane.
    public static (float X,float Y) TabPosition(float x,float y,float width,float height,float tabWidth,float tabHeight,float screenWidth,float screenHeight)
    {
        const float gap=4;
        float maxX=Math.Max(0,screenWidth-tabWidth),maxY=Math.Max(0,screenHeight-tabHeight);
        float right=x+width+gap,left=x-tabWidth-gap,above=y-tabHeight-gap,below=y+height+gap;
        if(right<=maxX)return (Math.Clamp(right,0,maxX),Math.Clamp(y,0,maxY));
        if(left>=0)return (Math.Clamp(left,0,maxX),Math.Clamp(y,0,maxY));
        if(above>=0)return (Math.Clamp(x+width-tabWidth,0,maxX),Math.Clamp(above,0,maxY));
        if(below<=maxY)return (Math.Clamp(x+width-tabWidth,0,maxX),Math.Clamp(below,0,maxY));
        // Fullscreen CF: reserve the smallest possible footprint at its top edge.
        return (Math.Clamp(x+width-tabWidth-36,0,maxX),Math.Clamp(y,0,maxY));
    }
    public static int ClampScroll(int pixels,int max)=>Math.Clamp(pixels,0,Math.Max(0,max));
    // PadData reports up as positive; scroll position increases downwards.
    public static float StickScroll(int axis,long elapsedMs)
    {
        const int deadzone=20;
        axis=Math.Clamp(axis,-99,99);
        int magnitude=Math.Abs(axis);
        if(magnitude<=deadzone)return 0;
        return -Math.Sign(axis)*(magnitude-deadzone)/(99f-deadzone)*420f*Math.Clamp(elapsedMs,0,100)/1000f;
    }
}
// Explicit per-context dismissal: manually closing a memo doesn't pop it back
// open every frame. A new CF selection, match, or entry phase is a fresh context.
internal sealed class NativeFinderSession
{
    private (uint,NativeFinderPhase)? _key;
    private bool _wasVisible,_dismissed;
    public bool Dismissed=>_dismissed;
    public void Observe(NativeFinderContext? context,bool visible)
    {
        if(context?.Key!=_key){_key=context?.Key;_wasVisible=false;_dismissed=false;}
        if(context==null)return;
        if(_wasVisible&&!visible)_dismissed=true;
        _wasVisible=visible;
    }
    public void Dismiss(){_dismissed=true;_wasVisible=false;}
    public void Reopen(){_dismissed=false;_wasVisible=false;}
    public void Reset(){_key=null;_wasVisible=false;_dismissed=false;}
}

// A fresh right gesture at an unchanged CF focus is a deliberate edge action.
// The base game gets first use of the direction; any native selection change
// cancels the request. Entering CF with a button held does not trigger anything.
internal readonly record struct NativeFinderFocusKey(nint Focus,nint Component,nint Cursor,uint Duty);
internal struct NativeFinderRightEdge
{
    private NativeFinderFocusKey _previous,_origin;
    private bool _valid,_held,_armed;
    public bool Sample(NativeFinderFocusKey key,bool held,bool pressed,bool released)
    {
        bool down=pressed||(held&&!_held),up=released||(_held&&!held);
        if(down){_origin=key;_armed=_valid&&_previous==key;}
        if(_armed&&key!=_origin)_armed=false;
        bool enter=up&&_armed;
        if(up)_armed=false;
        _previous=key;_held=held;_valid=true;
        return enter;
    }
}
