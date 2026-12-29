using System.Text.Json;
using Fantasia;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

if(args.Length!=1)throw new Exception("Supply bmr-v7.5.8.39-aery.jsonl");
int checks=0;
void Check(bool ok,string why){if(!ok)throw new Exception(why);++checks;}
var reader=new FakeReader();
int creates=0;var provider=new BmrHintSession(()=>{creates++;return reader;});
using var hud=new FantasiaHud(new FakePlugin(),new FantasiaOptions());
long now=0;
IReadOnlyList<FantasiaHudLine> Render(uint zone=1065,uint duty=39,bool allow=true,bool fighting=true,string name="Alice",bool raidwide=true,bool mechanics=true,int elapsed=100)
{
    provider.Update(now+=elapsed,zone,duty,allow,fighting,name);
    var rows=provider.Rows(raidwide,mechanics);
    ImGui.Texts.Clear();hud.Combat(rows);
    foreach(var row in rows)Check(string.Concat(ImGui.Texts.Where(t=>t.Color>>24==255).Select(t=>t.Text)).Replace(" ","").Contains(row.Text.Replace(" ","")),"Actual HUD draw: "+row.Text);
    if(rows.Count==0)Check(ImGui.Texts.Count==0,"No stale draw");
    return rows;
}
bool Has(IReadOnlyList<FantasiaHudLine> rows,string t)=>rows.Any(x=>x.Text.Contains(t));
var expectations=new Dictionary<string,string>{
 ["rangda.self"]="像に線を渡す",["rangda.other"]="",["rangda.other.local2"]="像に線を渡す",["rangda.clear"]="",
 ["rangda.donut.outside"]="攻撃範囲外",["rangda.donut.inside"]="",["rangda.castend"]="",
 ["gyascutus.gas"]="攻撃範囲外",["gyascutus.gas.castend"]="攻撃範囲外",["gyascutus.floor.unsupported"]="攻撃範囲外",["gyascutus.floor.extended"]="",["gyascutus.nowshrunk"]="",["gyascutus.bellow"]="全体攻撃",
 ["gyascutus.slam.unsafe"]="ノックバック",["gyascutus.slam.safe"]="",["gyascutus.castend"]="",
 ["nidhogg.30203"]="",["nidhogg.status.only"]="",["nidhogg.cast.only"]="",["nidhogg.fetters.other"]="Bob の拘束具",["nidhogg.fetters.other.viewAsTarget"]="自分が拘束",["nidhogg.fetters.clear"]="",["nidhogg.fetters.self"]="自分が拘束",["nidhogg.fetters.clear2"]="",
 ["nidhogg.stack"]="頭割り",["nidhogg.stack.target"]="頭割り",["nidhogg.spread.self"]="散開！",["nidhogg.spread.other"]="散開対象から離れる",["nidhogg.spread.other.safe"]="",["nidhogg.castend"]="",
 ["prewipe"]="頭割り",["wipe"]="",["repull"]="",["prezone"]="頭割り",["zone"]=""
};
Check(Render(allow:false).Count==0&&creates==0,"disabled has no dependency initialization");
int replayed=0;
foreach(var line in File.ReadLines(args[0]))
{
    using var d=JsonDocument.Parse(line);
    if(!d.RootElement.TryGetProperty("label",out var l))continue;
    var label=l.GetString()!;var state=d.RootElement.GetProperty("r");reader.Module=state.GetProperty("Module").GetString();
    reader.Player=state.GetProperty("Raid").EnumerateArray().Select(v=>v.GetString()!.Split('|')).Select(a=>(a[0],a[^1]=="risk")).ToList();
    reader.Global=state.GetProperty("Global").EnumerateArray().Select(v=>v.GetString()!).ToList();
    if(label=="wipe")provider.Wipe();
    if(label=="zone")provider.Reset();
    var rows=Render(label=="zone"?0u:1065u,label=="zone"?0u:39u,fighting:label is not ("wipe" or "zone"),name:label.Contains("viewAsTarget")?"Bob":"Alice");
    if(expectations.TryGetValue(label,out var expected))Check(expected.Length==0?rows.Count==0:Has(rows,expected),label);
    ++replayed;
}
Check(replayed==35,"all upstream replay cases");
provider.Reset();reader.Module="D031Rangda";reader.Player=[("Pass the tether to a statue!",true)];reader.Global=[];
Check(Has(Render(),"像に線を渡す"),"active provider");
reader.Global=["Pass the tether to a statue!"];Check(Render().Count==1,"player/global duplicate");
provider.Wipe();provider.Suspend();Check(Render().Count==0,"wipe must wait through dead/cutscene suspension");
Check(Render(fighting:false).Count==0,"idle releases wipe guard");
Check(Has(Render(),"像に線を渡す"),"new pull reactivates");
reader.Global=[];reader.Player=[];Check(Render().Count==0,"healthy silence is not an unavailable warning");
reader.Global=["Raidwide"];reader.Raid=4.7f;
Check(Render().Count==1&&Has(Render(),"残り5秒"),"canonical singleton/countdown dedup");
reader.Global=["Raidwide 2.7s left"];Check(Render().Count==1&&Has(Render(),"2.7"),"dynamic timer and scalar cannot duplicate");
Check(Render(raidwide:false).Count==0,"raidwide filter");
reader.Global=["Spread!"];reader.Raid=float.MaxValue;
Check(Render(mechanics:false).Count==0,"mechanic filter");
reader.Player=[("untranslated custom call",false)];reader.Global=[];
var info=Render().Single();Check(info.Text=="untranslated custom call"&&info.Tone==FantasiaHudTone.Normal&&info.Cue=="","unknown original and no false urgency");
reader.Player=[("Pass the tether to a statue!",true)];reader.Throw=true;
Check(Has(Render(),"応答が途切れました")&&!Has(Render(),"像に線を渡す"),"failed IPC: no partial/stale frame");
reader.Throw=false;reader.Exists=false;Check(Has(Render(elapsed:3000),"未接続"),"missing module IPC");
reader.Exists=true;reader.Major=2;Check(Has(Render(elapsed:3000),"非互換"),"API mismatch");
reader.Major=1;reader.Module="Other duty";Check(Has(Render(elapsed:3000),"非アクティブ"),"foreign module not accepted");
reader.Module="D031Rangda";Check(Has(Render(),"像に線を渡す"),"recover after module active");
Check(Has(Render(zone:448,duty:91),"未対応"),"no data coverage is explicit");
provider.Reset();reader.Exists=false;var polls=reader.Calls;Render(zone:200,duty:0,fighting:false,elapsed:1000);
Check(reader.Calls==polls+1&&provider.Status.Contains("未接続"),"connection status outside duty");Render(zone:200,duty:0,fighting:false);
Check(reader.Calls==polls+1,"idle status is rate-limited");
Render(zone:200,duty:0,allow:false,fighting:false,elapsed:3000);Check(reader.Calls==polls+1,"disable stops IPC");
var failedConnector=new BmrHintSession(()=>throw new InvalidOperationException("No plugin"));failedConnector.Update(0,1065,39,true,true,"Alice");Check(failedConnector.Rows(true,true).Single().Text.Contains("接続できません"),"call gate creation failure is safe");
Console.WriteLine($"PASS {checks} assertions, 35 real-core replay outputs routed through mock IPC + production session + production HUD draw commands. No game or actual IPC transport.");
sealed class FakeReader:IBmrHintReader
{
    public bool Exists=true,Throw;public int Calls,Major=1;public string? Module="D031Rangda";
    public List<(string Text,bool IsRisk)> Player=[];public List<string> Global=[];public float Raid=float.MaxValue;
    public bool Available{get{++Calls;return Exists;}}
    public (int,int) ApiVersion()=>(Major,0);
    public string GetForDuty(uint cfc)=>JsonSerializer.Serialize((cfc==39?new[]{"D031Rangda","D032Gyascutus","D033Nidhogg"}:Array.Empty<string>()).Select(type=>new{Type=type,GroupID=cfc,CanLoad=true}));
    public bool HasActiveModule()=>!string.IsNullOrEmpty(Module);
    public string? ActiveModuleType()=>Module;
    public List<(string Text,bool IsRisk)> PlayerHints()=>Player;
    public List<string> GlobalHints()=>Throw?throw new InvalidOperationException("disconnected"):Global;
    public float RaidwideIn()=>Raid;
    public float TankbusterIn()=>float.MaxValue;
}
