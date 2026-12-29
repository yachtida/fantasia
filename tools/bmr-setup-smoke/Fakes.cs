using Dalamud.Plugin.Ipc;
// Deliberately minimal public API boundary; no install or enable function.
namespace Dalamud.Interface { public enum SettingsOpenKind { General,Experimental } public enum PluginInstallerOpenKind { AllPlugins,InstalledPlugins } }
namespace Dalamud.Plugin
{
    using Dalamud.Interface;
    public interface IDalamudPluginInterface
    {
        DirectoryInfo ConfigDirectory{get;}
        IReadOnlyList<FakeInstalled> InstalledPlugins{get;}
        bool OpenPluginInstallerTo(PluginInstallerOpenKind openTo=PluginInstallerOpenKind.AllPlugins,string? searchText=null);
        bool OpenDalamudSettingsTo(SettingsOpenKind openTo=SettingsOpenKind.General,string? searchText=null);
        ICallGateSubscriber<T> GetIpcSubscriber<T>(string name);
        ICallGateSubscriber<T,TResult> GetIpcSubscriber<T,TResult>(string name);
    }
    public sealed class FakeInstalled
    {
        public string InternalName=>"BossModReborn";
        public bool IsLoaded,HasConfigUi=true,HasMainUi=true;
        public int Opened;
        public void OpenConfigUi()=>Opened++;
        public void OpenMainUi()=>Opened++;
    }
    public sealed class FakePi(string root):IDalamudPluginInterface
    {
        public DirectoryInfo ConfigDirectory=>new(root);
        public List<FakeInstalled> Plugins=[];
        public IReadOnlyList<FakeInstalled> InstalledPlugins=>Plugins;
        public HashSet<string> Gates=[];
        public int Major=1,Minor=0,SettingsOpen,InstallerOpen;
        public SettingsOpenKind Page;
        public ICallGateSubscriber<T> GetIpcSubscriber<T>(string name)=>new Gate<T>(this,name);
        public ICallGateSubscriber<T,TResult> GetIpcSubscriber<T,TResult>(string name)=>new Gate<T,TResult>(this,name);
        public bool OpenPluginInstallerTo(PluginInstallerOpenKind openTo=PluginInstallerOpenKind.AllPlugins,string? searchText=null){InstallerOpen++;return true;}
        public bool OpenDalamudSettingsTo(SettingsOpenKind openTo=SettingsOpenKind.General,string? searchText=null){Page=openTo;SettingsOpen++;return true;}
    }
    sealed class Gate<T>(FakePi pi,string name):ICallGateSubscriber<T>
    {
        public bool HasFunction=>pi.Gates.Contains(name);
        public T InvokeFunc()=>name.EndsWith("ApiVersion")?(T)(object)(pi.Major,pi.Minor):throw new Exception("unexpected gate invocation");
    }
    sealed class Gate<T,TResult>(FakePi pi,string name):ICallGateSubscriber<T,TResult>
    {
        public bool HasFunction=>pi.Gates.Contains(name);
        public TResult InvokeFunc(T _)=>throw new Exception("unexpected gate invocation");
    }
}
namespace Dalamud.Plugin.Ipc
{
    public interface ICallGateSubscriber<T> { bool HasFunction{get;} T InvokeFunc(); }
    public interface ICallGateSubscriber<T,TResult> { bool HasFunction{get;} TResult InvokeFunc(T value); }
}
namespace Fantasia
{
    internal static class Service { internal static Dalamud.Plugin.IDalamudPluginInterface PluginInterface=null!; }
}
namespace Dalamud.Bindings.ImGui
{
    public static class ImGui
    {
        public static string? Click,Clipboard;
        public static List<string> Texts=[],Buttons=[];
        private static readonly Stack<bool> disabled=new();
        public static void TextUnformatted(string t)=>Texts.Add(t);
        public static void TextWrapped(string t)=>Texts.Add(t);
        public static bool TreeNode(string t)=>true;
        public static void TreePop(){}
        public static void BeginDisabled(bool x=true)=>disabled.Push(x);
        public static void EndDisabled()=>disabled.Pop();
        public static bool Button(string t)
        {
            Buttons.Add(t);
            if(t==Click&&!disabled.Contains(true)){Click=null;return true;}
            return false;
        }
        public static bool SmallButton(string t)=>Button(t);
        public static void SameLine(){}
        public static void Separator(){}
        public static void SetClipboardText(string t)=>Clipboard=t;
        public static void Clear(){Texts.Clear();Buttons.Clear();Click=null;}
    }
}
