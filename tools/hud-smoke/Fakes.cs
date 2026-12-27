using System.Numerics;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
namespace Dalamud.Interface.GameFonts
{
    public enum GameFontFamilyAndSize { Axis12, Axis18, Axis36 }
    public enum GameFontFamily { Axis }
    public record GameFontStyle(GameFontFamilyAndSize Family)
    {
        public GameFontStyle(GameFontFamily family,float size):this(size>24?GameFontFamilyAndSize.Axis36:GameFontFamilyAndSize.Axis18){Size=size;}
        public float Size {get;init;}=Family==GameFontFamilyAndSize.Axis12?16:24;
    }
}
namespace Dalamud.Interface.ManagedFontAtlas
{
    public interface IFontHandle : IDisposable { IDisposable Push(); bool Available {get;} }
    public sealed class FontHandle(GameFontStyle style) : IFontHandle
    {
        public bool Disposed;
        public bool Available=>true;
        public IDisposable Push() { Dalamud.Bindings.ImGui.ImGui.Pushed = style.Family; Dalamud.Bindings.ImGui.ImGui.PushedSize=style.Size; return new Scope(); }
        public void Dispose() => Disposed = true;
        private sealed class Scope : IDisposable { public void Dispose() => Dalamud.Bindings.ImGui.ImGui.Pushed = null; }
    }
    public sealed class Atlas
    {
        public List<FontHandle> Handles = [];
        public IFontHandle NewGameFontHandle(GameFontStyle style) { FontHandle h = new(style); Handles.Add(h); return h; }
    }
}
namespace Dalamud.Plugin
{
    public sealed class Builder { public Atlas FontAtlas = new(); }
    public interface IDalamudPluginInterface { Builder UiBuilder {get;} }
    public sealed class FakePlugin : IDalamudPluginInterface { public Builder UiBuilder {get;} = new(); }
}
namespace Dalamud.Bindings.ImGui
{
    [Flags] public enum ImGuiWindowFlags {NoDecoration=1,NoBackground=2,NoInputs=4,NoSavedSettings=8,NoFocusOnAppearing=16,NoBringToFrontOnFocus=32,NoScrollbar=64,NoScrollWithMouse=128,NoNav=256}
    public enum ImGuiStyleVar {WindowPadding,WindowBorderSize}
    public enum ImGuiCond {Always}
    public sealed class Viewport { public Vector2 Pos=new(0,0);public Vector2 Size=new(1920,1080); }
    public static class ImGui
    {
        public static Viewport View = new();
        public static GameFontFamilyAndSize? Pushed;
        public static float PushedSize;
        public static Vector2 Position, Size;
        public static ImGuiWindowFlags Flags;
        public static bool Began; public static int Styles;
        public static List<(Vector2 Pos,uint Color,string Text,GameFontFamilyAndSize? Font)> Texts=[];
        public static List<(Vector2 Min,Vector2 Max,uint Color)> Rects=[];
        public static Viewport GetMainViewport()=>View;
        public static void SetNextWindowPos(Vector2 pos,ImGuiCond _)=>Position=pos;
        public static void SetNextWindowSize(Vector2 sz,ImGuiCond _)=>Size=sz;
        public static void PushStyleVar(ImGuiStyleVar _,Vector2 val)=>Styles++;
        public static void PushStyleVar(ImGuiStyleVar _,int val)=>Styles++;
        public static void PopStyleVar(int n)=>Styles-=n;
        public static bool Begin(string id,ImGuiWindowFlags f){Flags=f;Began=true;return true;}
        public static void End()=>Began=false;
        public static float GetFontSize()=>PushedSize;
        public static Vector2 CalcTextSize(string s)=>new(s.Length*GetFontSize(),GetFontSize());
        public static bool Hovered; public sealed class FakeIO{public float MouseWheel;} public static FakeIO IO=new();
        public static FakeIO GetIO()=>IO; public static bool IsWindowHovered()=>Hovered;
        public static void SetCursorScreenPos(Vector2 p){}
        public static void BeginDisabled(bool value){} public static void EndDisabled(){}
        public static bool SmallButton(string text)=>false;
        public static DrawList GetWindowDrawList()=>new();
        public sealed class DrawList { public void AddText(Vector2 p,uint c,string text)=>Texts.Add((p,c,text,Pushed)); public void AddRectFilled(Vector2 min,Vector2 max,uint c,float radius)=>Rects.Add((min,max,c)); }
    }
}
namespace Fantasia
{
    public sealed class FantasiaOptions
    {
        public bool Icons=true;
        public int NotificationSize=24,NotificationBackground=0;
        public uint NotificationWarningColor=0xFF9CC8FF,NotificationRaidwideColor=0xFFD0E4FF,NotificationNormalColor=0xFFF5F5F5;
        public int HintX=50,HintY=22,GuideX=3,GuideY=29,FinderX=62,FinderY=15,FinderBackground=92,GuideBackground=0;
    }
}
