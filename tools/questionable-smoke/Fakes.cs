using System.Numerics;
namespace Dalamud.Bindings.ImGui {
    public static class ImGui {
        public static void TextColored(Vector4 c,string s){}
        public static void TextWrapped(string s){}
        public static void TextDisabled(string s){}
        public static bool Button(string s)=>false;
        public static bool SmallButton(string s)=>false;
        public static void SameLine(){}
    }
}
namespace Dalamud.Game.ClientState.Conditions {
    public enum ConditionFlag { InCombat, BoundByDuty, BetweenAreas, WatchingCutscene, WatchingCutscene78 }
}
namespace Dalamud.Plugin.Ipc {
    public interface ICallGateSubscriber<R>{R InvokeFunc();}
    public interface ICallGateSubscriber<A,R>{R InvokeFunc(A a);}
    public interface ICallGateSubscriber<A,B,R>{R InvokeFunc(A a,B b);}
}
namespace Fantasia {
    using Dalamud.Game.ClientState.Conditions;
    using Dalamud.Plugin.Ipc;
    internal static class Service {
        public static FakePI PluginInterface=new();
        public static FakePlayer PlayerState=new();
        public static FakeClient ClientState=new();
        public static FakeTable ObjectTable=new();
        public static Dictionary<ConditionFlag,bool> Condition=Enum.GetValues<ConditionFlag>().ToDictionary(c=>c,c=>false);
        public static FakeLog Logger=new();
        public static FakeCommand CommandManager=new();
    }
    internal class FakePlayer { public bool IsLoaded=true;public ulong ContentId=99; }
    internal class FakeClient {public bool IsPvP{get;set;}}
    internal class FakeTable {public object? LocalPlayer=new();}
    internal class FakeLog {public void Debug(Exception _,string __){}}
    internal class FakeCommand {public bool ProcessCommand(string s)=>true;}
    internal record FakePlugin(string InternalName,bool IsLoaded);
    internal class FantasiaCurrentMove {public Action? StopOtherMovement {get;set;} public bool Busy {get;set;} public void Cancel(string _)=>Busy=false;}
    internal class FakePI {
        public List<FakePlugin> InstalledPlugins=new();
        public bool Running, Ready=true, Known=true, ProfileOK=true, SessionOK=true, StartOK=true, Wait=false, Offline=false;
        public int Starts, Stops, Profiles, Removes;
        public string Active="HumanProfile", Prior="HumanProfile", LastId="", Patch="";
        public string? Selected;
        public HashSet<string> Names=new(){"HumanProfile"};
        private sealed class Gate<R>(Func<R> func):ICallGateSubscriber<R>{public R InvokeFunc()=>func();}
        private sealed class Gate<A,R>(Func<A,R> func):ICallGateSubscriber<A,R>{public R InvokeFunc(A a)=>func(a);}
        private sealed class Gate<A,B,R>(Func<A,B,R> func):ICallGateSubscriber<A,B,R>{public R InvokeFunc(A a,B b)=>func(a,b);}
        public ICallGateSubscriber<R> GetIpcSubscriber<R>(string n)=>new Gate<R>(()=>(R)Call(n,[])!);
        public ICallGateSubscriber<A,R> GetIpcSubscriber<A,R>(string n)=>new Gate<A,R>(a=>(R)Call(n,[a!])!);
        public ICallGateSubscriber<A,B,R> GetIpcSubscriber<A,B,R>(string n)=>new Gate<A,B,R>((a,b)=>(R)Call(n,[a!,b!])!);
        private object? Call(string n,object[] args){
            if(Offline)throw new Exception("missing");
            switch(n){
                case "Questionable.IsRunning":return Running;
                case "Questionable.GetCurrentQuestId":return Selected;
                case "Questionable.IsWaitingOnPlayer":return Wait;
                case "Questionable.GetCurrentTask":return "MockTask";
                case "Questionable.GetStopReason":return "";
                case "Questionable.HasQuestPath":return Known;
                case "Questionable.IsQuestAccepted":return true;
                case "Questionable.IsReadyToAcceptQuest":return Ready;
                case "Questionable.SetProfile":
                    if(!ProfileOK)return false;
                    Profiles++;Names.Add((string)args[0]);Patch=(string)args[1];return true;
                case "Questionable.GetActiveProfile":return Active;
                case "Questionable.SetSessionProfile":
                    if(!SessionOK||!Names.Contains((string)args[0]))return false;
                    Active=(string)args[0];return true;
                case "Questionable.ClearSessionProfile":Active=Prior;return true;
                case "Questionable.RemoveProfile":Removes++;return Names.Remove((string)args[0]);
                case "Questionable.StartSingleQuest":
                    Starts++;LastId=(string)args[0];
                    if(!StartOK)return false;
                    Running=true;Selected=LastId;return true;
                case "Questionable.Stop":Stops++;Running=false;return true;
                default:throw new Exception(n);
            }
        }
    }
}
