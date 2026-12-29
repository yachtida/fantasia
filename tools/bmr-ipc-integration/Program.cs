// Synthetic WorldState driver derived from the compatible BMR fork's real IPC smoke (BSD-3-Clause).
// BMR and Fantasia DLLs are both actual product builds; only the transport is modeled.
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using BossMod;
using BossMod.Heavensward.Dungeon.D03Aery.D031Rangda;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

AssemblyLoadContext.Default.Resolving += (_,name)=>
{
    foreach(var path in new[]{Environment.GetEnvironmentVariable("DALAMUD_HOME"),Environment.GetEnvironmentVariable("BMR_BUILD"),Path.GetDirectoryName(Environment.GetEnvironmentVariable("FANTASIA_DLL"))})
        if(path!=null && File.Exists(Path.Combine(path,name.Name+".dll")))
            return AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(path,name.Name+".dll")));
    return null;
};
Console.WriteLine("BMR patched DLL: "+typeof(BossModule).Assembly.GetName().Version);
Service.Config.Initialize();
var providers=new Dictionary<string,Delegate>();
var pi=DispatchProxy.Create<IDalamudPluginInterface,WireProxy>();
((WireProxy)(object)pi).Dispatch=(method,args)=>
{
    if(method.Name is not ("GetIpcProvider" or "GetIpcSubscriber"))throw new NotSupportedException(method.Name);
    var key=(string)args![0]!;
    var proxy=DispatchProxy.Create(method.ReturnType,typeof(WireProxy));
    ((WireProxy)proxy).Dispatch=(p,a)=>
    {
        switch(p.Name)
        {
            case "RegisterFunc":providers.Add(key,(Delegate)a![0]!);return null;
            case "get_HasFunction":return providers.ContainsKey(key);
            case "InvokeFunc":return providers[key].DynamicInvoke(a);
            case "UnregisterFunc":providers.Remove(key);return null;
            default:throw new NotSupportedException(p.Name);
        }
    };
    return proxy;
};
var fw=DispatchProxy.Create<IFramework,WireProxy>();
((WireProxy)(object)fw).Dispatch=(m,a)=>m.Name=="get_IsInFrameworkUpdateThread"?true:throw new NotSupportedException(m.Name);
typeof(Service).GetProperty(nameof(Service.Framework))!.SetValue(null,fw);
typeof(Service).GetProperty(nameof(Service.PluginInterface))!.SetValue(null,pi);
var ws=new WorldState(1000,"readonly-smoke");
ws.Frame=new(new DateTime(2026,12,29),0,1,0.1f,0.1f,1);
ws.CurrentZone=1065;ws.CurrentCFCID=39;
var mgr=new BossModuleManager(ws,false,true);
var hints=new AIHints();
var ptype=typeof(BossModule).Assembly.GetType("BossMod.IPCProvider",true)!;
var provider=(IDisposable)RuntimeHelpers.GetUninitializedObject(ptype);
ptype.GetMethod("RegisterFantasiaReadOnly",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(provider,[mgr,hints]);
const string prefix="BossModReborn.";
T Call<T>(string name)=>((Func<T>)providers[prefix+name])();
string Duty(uint id)=>((Func<uint,string>)providers[prefix+"Modules.GetForDuty"])(id);
List<(string Text,bool IsRisk)> Player()=>Call<List<(string,bool)>>("Hints.GetPlayerHints");
List<string> Global()=>Call<List<string>>("Hints.GetGlobalHints");
bool Active()=>Call<bool>("HasActiveModule");
int checks=0;
void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
string fantasiaPath=Path.GetFullPath(Environment.GetEnvironmentVariable("FANTASIA_DLL")??throw new Exception("FANTASIA_DLL required"));
var fantasia=AssemblyLoadContext.Default.LoadFromAssemblyPath(fantasiaPath);
fantasia.GetType("Fantasia.Service",true)!.GetProperty("PluginInterface")!.SetValue(null,pi);
var reader=Activator.CreateInstance(fantasia.GetType("Fantasia.BmrDalamudReader",true)!,true)!;
var adapter=Activator.CreateInstance(fantasia.GetType("Fantasia.BmrExternalHints",true)!,[reader])!;
long now=0;
string[] Display()
{
    adapter.GetType().GetMethod("Refresh")!.Invoke(adapter,[now+=100,1065u,39u,true,"Alice"]);
    var rows=(System.Collections.IEnumerable)adapter.GetType().GetMethod("HudRows")!.Invoke(adapter,[true,true])!;
    return rows.Cast<object>().Select(row=>(string)row.GetType().GetProperty("Text")!.GetValue(row)!).ToArray();
}
void Translated(string? hint,string label)
{
    var rows=Display();Check(hint==null?rows.Length==0:rows.Any(row=>row.Contains(hint)),label+": "+string.Join(" / ",rows));
}
Check(providers.Count==8&&Call<(int,int)>("ApiVersion")== (1,0),"compiled BMR register / actual Dalamud interface signatures");
using(var d=JsonDocument.Parse(Duty(39)))
{
    Check(d.RootElement.GetArrayLength()==3,"real generated registry lists exactly three Aery bosses");
    Check(d.RootElement.EnumerateArray().All(e=>e.GetProperty("CanLoad").GetBoolean()),"verified Aery modules loadable");
}
Check(!Active()&&Player().Count==0&&Global().Count==0,"no encounter yet");
var actorId=0x10000001ul;var bossId=0x40000001ul;var otherId=0x10000002ul;
void Spawn(ulong id,uint oid,string name,ActorType type,float x,float z)
{
    ws.Execute(new ActorState.OpCreate(id,oid,0,0,name,0,type,Class.WHM,60,new Vector4(x,0,z,0),1,new(10000,10000,0,10000,10000),true,false,0,0,0));
}
Spawn(actorId,0,"Alice",ActorType.Player,332,-201);
Spawn(otherId,0,"Bob",ActorType.Player,334,-201);
ws.Execute(new PartyState.OpModify(0,new(1,actorId,false)));
ws.Execute(new PartyState.OpModify(1,new(2,otherId,false)));
Spawn(bossId,0xEA6,"Rangda",ActorType.Enemy,332,-201);
var boss=ws.Actors.Find(bossId)!;
using(var module=new D031Rangda(ws,boss))
{
    mgr.ActiveModule=module;
    Check(!Active(),"loaded encounter not active");
    module.StateMachine.Start(ws.CurrentTime);
    Check(Active()&&Player().Count==0,"active encounter with empty notification");
    Translated(null,"healthy BMR empty reaches real Fantasia reader");
    BossModuleManager.Config.EnableRadar=false;
    BossModuleManager.Config.ShowGlobalHints=false;
    BossModuleManager.Config.ShowPlayerHints=false;
    BossModuleManager.Config.HintsInSeparateWindow=false;
    ws.Execute(new ActorState.OpTether(bossId,new(6,actorId)));ws.Frame.Index++;
    Check(Player().Any(h=>h.Text=="Pass the tether to a statue!"&&h.IsRisk),"real Rangda, tether 6 on self; text available with BMR radar and hints off");
    Translated("像に線を渡す！","actual BMR tether -> actual Fantasia Japanese HUD model");
    ws.Execute(new ActorState.OpTether(bossId,new(6,otherId)));ws.Frame.Index++;
    Check(!Player().Any(h=>h.Text=="Pass the tether to a statue!"),"real tether transfers to other player");
    Translated(null,"other player -> real Fantasia no call");
    ws.Execute(new ActorState.OpTether(bossId,new(0,0)));ws.Frame.Index++;
    Check(!Player().Any(h=>h.Text=="Pass the tether to a statue!"),"real tether clears");
    Translated(null,"real Fantasia tether cleared");
    hints.AddPredictedDamage(new(1),ws.CurrentTime.AddSeconds(2.5),AIHints.PredictedDamageType.Raidwide);
    Check(Call<float>("Hints.NextRaidwideDamageIn")==2.5f,"compiled provider accesses real AIHints prediction buffer");
    Translated("残り3秒","actual prediction buffer -> Fantasia countdown");
    module.StateMachine.Reset();ws.Frame.Index++;
    Check(!Active()&&Player().Count==0&&Call<float>("Hints.NextRaidwideDamageIn")==float.MaxValue,"reset suppresses previous hints/AI damage");
    Translated(null,"actual module reset -> no old Fantasia hint");
    hints.Clear();
    mgr.ActiveModule=null;
}
var gyascutusId=0x40000002ul;
Spawn(gyascutusId,0x3970,"Gyascutus",ActorType.Enemy,12,68);
using(var module=new BossMod.Heavensward.Dungeon.D03Aery.D032Gyascutus.D032Gyascutus(ws,ws.Actors.Find(gyascutusId)!))
{
    mgr.ActiveModule=module;
    module.StateMachine.Start(ws.CurrentTime);
    ws.Execute(new ActorState.OpCastInfo(gyascutusId,new ActorCastInfo
    {
        Action=ActionID.MakeSpell(BossMod.Heavensward.Dungeon.D03Aery.D032Gyascutus.AID.DeafeningBellow),
        TotalTime=4
    }));
    ws.Frame.Index++;
    Check(Global().Contains("Raidwide"),"real Gyascutus raidwide 31233 arrives through global IPC while ShowGlobalHints=false");
    Translated("全体攻撃","actual global IPC -> Fantasia Japanese HUD model");
    ws.Execute(new ActorState.OpCastInfo(gyascutusId,null));ws.Frame.Index++;
    Check(Global().Count==0,"real raidwide clears at cast end");
    Translated(null,"actual cast ends -> Fantasia silence");
    mgr.ActiveModule=null;
}
provider.Dispose();
Check(providers.Count==0,"compiled DLL unregisters all eight");
Translated(null,"unregistered provider -> real Fantasia no stale hints");
Console.WriteLine($"TOTAL {checks} TWO PRODUCT DLL checks — BMR + Fantasia through real call-gate interfaces on a shared fake transport, synthetic WorldState inputs, HUD model only; no game process.");
public class WireProxy:DispatchProxy
{
    public Func<MethodInfo,object?[]?,object?> Dispatch=null!;
    protected override object? Invoke(MethodInfo? targetMethod,object?[]? args)=>Dispatch(targetMethod!,args);
}
