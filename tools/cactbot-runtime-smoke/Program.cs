using Jint;
using Fantasia;
using System.Text.Json;
var sw=System.Diagnostics.Stopwatch.StartNew();
var engine = new Engine(o => o.LimitMemory(512_000_000).TimeoutInterval(TimeSpan.FromSeconds(30)).MaxStatements(30_000_000).LimitRecursion(128));
engine.Execute("globalThis.console={log(){},warn(){},error(){},assert(){}};globalThis.URLSearchParams=class {get(){return null;}};");
engine.Execute(File.ReadAllText(args[0]));
string party="[{\"id\":\"10000001\",\"name\":\"Test Healer\",\"worldId\":0,\"job\":24,\"inParty\":true},{\"id\":\"10000002\",\"name\":\"Test Tank\",\"worldId\":0,\"job\":19,\"inParty\":true}]";
Console.WriteLine(engine.Invoke("fantasiaInit",448,"Thordan","Test Healer",24,party));
Console.WriteLine($"Init {sw.ElapsedMilliseconds}ms; RSS {System.Diagnostics.Process.GetCurrentProcess().WorkingSet64/1024/1024} MiB");
engine.Invoke("fantasiaCombat",true);
engine.Invoke("fantasiaTick",0);
var timelineWait=System.Diagnostics.Stopwatch.StartNew();string timelineText="";
while(timelineWait.Elapsed.TotalSeconds<3&&!timelineText.Contains("ThordanEX Ascalons Might")){
    await Task.Delay(100);engine.Invoke("fantasiaTick",timelineWait.ElapsedMilliseconds);engine.Advanced.ProcessTasks();timelineText+=engine.Invoke("fantasiaDrain").AsString();
}
if(!timelineText.Contains("タンク範囲攻撃を避ける"))throw new Exception("real upstream timeline combat sync not executed");
Console.WriteLine("PASS actual upstream timeline sync at combat start");
engine.Invoke("fantasiaCombat",false);engine.Invoke("fantasiaReset");engine.Invoke("fantasiaTick",0);engine.Invoke("fantasiaCombat",true);
engine.Invoke("fantasiaLog","20|2026-12-29T00:00:00.0000000+00:00|40000001|King Thordan|1485|Ancient Quaga|10000002|Test Tank|5.0|100|100|0|0|deadbeef");
var result=engine.Invoke("fantasiaDrain").AsString(); Console.WriteLine(result); if(!result.Contains("全体攻撃"))throw new Exception("raidwide missing");
engine.Invoke("fantasiaLog","20|2026-12-29T00:00:00.0000000+00:00|40000001|King Thordan|1487|Heavenly Heel|10000002|Test Tank|5.0|100|100|0|0|deadbeef");
result=engine.Invoke("fantasiaDrain").AsString(); Console.WriteLine(result);if(!result.Contains("強攻撃"))throw new Exception("tankbuster missing");
engine.Invoke("fantasiaLog","35|2026-12-29T00:00:00.0000000+00:00|10000001|Test Healer|10000002|Test Tank|0000|0000|0009|0|deadbeef");
result=engine.Invoke("fantasiaDrain").AsString();Console.WriteLine(result);if(!result.Contains("ThordanEX Holy Chains"))throw new Exception("dynamic tether missing");

var actor=new CactbotNativeRuntime.Actor(0x40000001,"King Thordan",0,1,1,100,100,100,100,0,0,true);
var tank=new CactbotNativeRuntime.Actor(0x10000002,"Test Tank",19,0,0,100,100,100,100,0,0,true);
var actors=new Dictionary<uint,CactbotNativeRuntime.Actor>{{actor.ID,actor},{tank.ID,tank}};
var ability=new CactbotSignal(CactbotEventKind.Ability,0x105A,actor.ID,tank.ID,actor.Name,true,true);
var raw=CactbotNativeRuntime.RawLine(ability,actors,new Dictionary<uint,string>{{0x105A,"Intermission"}})??throw new Exception("missing ability log");
engine.Invoke("fantasiaLog",raw);
engine.Invoke("fantasiaLog","20|2026-12-29T00:00:00.0000000+00:00|40000001|King Thordan|1489|Dragons Gaze|10000002|Test Tank|5.0|100|100|0|0|deadbeef");
result=engine.Invoke("fantasiaDrain").AsString(); Console.WriteLine(result);if(!result.Contains("ボスと目"))throw new Exception("phase change was not executed");
engine.Invoke("fantasiaCombat",false);engine.Invoke("fantasiaReset");engine.Invoke("fantasiaCombat",true);
engine.Invoke("fantasiaLog","20|2026-12-29T00:00:00.0000000+00:00|40000001|King Thordan|1489|Dragons Gaze|10000002|Test Tank|5.0|100|100|0|0|deadbeef");
result=engine.Invoke("fantasiaDrain").AsString();Console.WriteLine(result);if(!result.Contains("ボスを見ない"))throw new Exception("wipe reset missing");
engine.Invoke("fantasiaLog",raw);
var increment=CactbotNativeRuntime.RawLine(ability with{Match=0x148C},actors,new Dictionary<uint,string>{{0x148C,"Knights of the Round"}})!;
engine.Invoke("fantasiaLog",increment);engine.Invoke("fantasiaLog",increment);
var knight=actor with{ID=0x40000005,Name="Ser Grinnaux",PosX=10,PosY=0};actors[knight.ID]=knight;
var knightLog=CactbotNativeRuntime.RawLine(ability with{Match=0x1018,Source=knight.ID,SourceName=knight.Name},actors,new Dictionary<uint,string>{{0x1018,"Teleport"}})!;
engine.Invoke("fantasiaLog",knightLog);
result=engine.Invoke("fantasiaDrain").AsString();if(result.Contains("ノックバック"))throw new Exception("delayed notification fired early");
engine.Invoke("fantasiaTick",6999);result=engine.Invoke("fantasiaDrain").AsString();if(result.Contains("ノックバック"))throw new Exception("delay fired early");
engine.Invoke("fantasiaTick",7000);engine.Advanced.ProcessTasks();result=engine.Invoke("fantasiaDrain").AsString();Console.WriteLine(result);if(!result.Contains("ノックバック"))throw new Exception("upstream JS delay not executed");
Console.WriteLine($"PASS upstream stateful JS replay and raw bridge; elapsed {sw.ElapsedMilliseconds} ms");

// Verify the actual asynchronous plugin bridge using the exact same digest-checked bundle.
var dir=Path.Combine(Path.GetTempPath(),"fantasia-runtime-smoke-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
try {
  using(var zip=System.IO.Compression.ZipFile.Open(Path.Combine(dir,"cactbot-runtime-3b179f89.zip"),System.IO.Compression.ZipArchiveMode.Create))
      System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip,args[0],"448.js");
  using var runtime=new CactbotNativeRuntime(dir);
  if(!runtime.Has(448))throw new Exception("embedded manifest not wired");
  var partyRecords=new[]{new CactbotNativeRuntime.Member("10000001","Test Healer",0,24,true),new CactbotNativeRuntime.Member("10000002","Test Tank",0,19,true)};
  void Submit(bool combat,CactbotSignal[] casts) => runtime.Submit(new(448,0,Environment.TickCount64,combat,"Test Healer",24,partyRecords,actors.Values.ToArray(),casts,[],new(){{0x1485,"Ancient Quaga"}}));
  var wait=System.Diagnostics.Stopwatch.StartNew();
  while(runtime.Notices(448,Environment.TickCount64)==null && wait.Elapsed.TotalSeconds<30){Submit(false,[]);await Task.Delay(120);}
  if(runtime.Notices(448,Environment.TickCount64)==null)throw new Exception("worker failed: "+runtime.Status);
  var cast=new CactbotSignal(CactbotEventKind.Cast,0x1485,actor.ID,tank.ID,actor.Name,true,true,5);
  wait.Restart();bool observed=false;
  while(!observed&&wait.Elapsed.TotalSeconds<3){Submit(true,[cast]);await Task.Delay(120);observed=runtime.Notices(448,Environment.TickCount64)?.Any(n=>n.Text.Contains("全体攻撃"))==true;}
  if(!observed)throw new Exception("game bridge did not display official Japanese notice");
  runtime.Clear();if(runtime.Notices(448,Environment.TickCount64)!=null)throw new Exception("stale notice after clear");
  Console.WriteLine("PASS actual asynchronous native bridge, archive digest, zone reset");
} finally {try{Directory.Delete(dir,true);}catch{}}
if(args.Length>1)
{
  var spatial=new Engine(o=>o.LimitMemory(512_000_000).TimeoutInterval(TimeSpan.FromSeconds(30)).MaxStatements(30_000_000).LimitRecursion(128));
  spatial.Execute("globalThis.console={log(){},warn(){},error(){},assert(){}};globalThis.URLSearchParams=class{get(){return null;}};");
  spatial.Execute(File.ReadAllText(args[1]));
  spatial.Invoke("fantasiaInit",1266,"Underkeep","Test Healer",24,party);
  spatial.Invoke("fantasiaCombat",true);
  var a=actor with{ID=0x40000010,Name="Soldier S0",Heading=0};
  var b=actor with{ID=0x40000011,Name="Soldier S0",Heading=0};
  var map=new Dictionary<uint,CactbotNativeRuntime.Actor>{{a.ID,a},{b.ID,b},{tank.ID,tank}};
  spatial.Invoke("fantasiaSnapshot",JsonSerializer.Serialize(map.Values));
  var tether=new CactbotSignal(CactbotEventKind.Tether,0x147,a.ID,b.ID,a.Name,true,false);
  spatial.Invoke("fantasiaLog",CactbotNativeRuntime.RawLine(tether,map,new Dictionary<uint,string>())!);
  spatial.Invoke("fantasiaLog",CactbotNativeRuntime.RawLine(new(CactbotEventKind.Ability,0xA89B,a.ID,tank.ID,a.Name,true,true),map,new Dictionary<uint,string>{{0xA89B,"Sector Bisector"}})!);
  spatial.Advanced.ProcessTasks();
  result=spatial.Invoke("fantasiaDrain").AsString();Console.WriteLine(result);
  if(!result.Contains("half safe")||!result.Contains("Underkeep Soldier S0 Sector Bisector Call"))throw new Exception("actual async spatial lookup did not emit callout");
  Console.WriteLine("PASS real upstream async getCombatants and position-based decision");
}
