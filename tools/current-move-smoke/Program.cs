using Fantasia;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Dalamud.Game.ClientState.Conditions;
var api=Service.PluginInterface;
var nav=new FantasiaCurrentMove(){AutoMount=false,ContinueInCombat=false};
int arrivals=0;nav.Arrived+=()=>arrivals++;
int n=0;
void Check(bool result){n++;if(!result)throw new Exception($"check {n} failed: {nav.Status}");}
var dest=new Vector3(50,0,0);
nav.Update();Check(api.Requests==0&&api.Moves==0);
nav.Start(11,dest);Check(api.Requests==0);
nav.Start(10,new(float.NaN,0,0));Check(api.Requests==0);
Service.Condition[ConditionFlag.InCombat]=true;nav.Start(10,dest);Check(api.Requests==0);Service.Condition[ConditionFlag.InCombat]=false;
Service.ClientState.IsPvP=true;nav.Start(10,dest);Check(api.Requests==0);Service.ClientState.IsPvP=false;
api.Ready=false;nav.Start(10,dest);Check(api.Requests==0);api.Ready=true;
api.Running=true;nav.Start(10,dest);Check(api.Requests==0&&api.Stops==0);api.Running=false;
nav.Start(10,dest);Check(api.Requests==1&&nav.Busy);nav.Update();Check(api.Moves==0);
var stale=api.Next;nav.Cancel();stale.SetResult([dest]);nav.Update();Check(!nav.Busy&&api.Moves==0);
nav.Start(10,dest);api.Next.SetResult([new(1,0,0)]);nav.Update();Check(!nav.Busy&&api.Moves==0);
nav.Start(10,dest);api.OtherPending=true;api.Next.SetResult([dest]);nav.Update();Check(!nav.Busy&&api.Moves==0);api.OtherPending=false;
nav.Start(10,dest);api.Next.SetResult([dest]);nav.Update();Check(nav.Busy&&api.Moves==1&&api.Running);
Service.ObjectTable.LocalPlayer!.Position=dest;nav.Update();Check(!nav.Busy&&!api.Running&&api.Stops==1&&arrivals==1);nav.Update();Check(arrivals==1);
Service.ObjectTable.LocalPlayer.Position=default;
nav.Start(10,dest);api.Next.SetResult([dest]);nav.Update();Check(api.Moves==2&&nav.Busy);
Service.Condition[ConditionFlag.InCombat]=true;nav.Update();Check(api.Stops==2&&!nav.Busy);Service.Condition[ConditionFlag.InCombat]=false;
nav.Start(10,dest);var zoned=api.Next;Service.ClientState.TerritoryType=11;nav.Update();zoned.SetResult([dest]);nav.Update();Check(api.Moves==2&&!nav.Busy);
nav.Dispose();Check(api.Stops==2&&arrivals==1);
Service.ClientState.TerritoryType=10;
unsafe
{
    var player=PlayerState.Instance();
    player->CanFly=true;player->NumOwnedMounts=1;nav.AutoMount=true;
    Service.Condition[ConditionFlag.Mounted]=true;
    nav.Start(10,dest);Check(api.LastFindFly);
    api.Next.SetResult([dest]);nav.Update();Check(api.LastMoveFly&&nav.Busy);
    nav.Cancel();
    Service.Condition[ConditionFlag.Mounted]=false;
    nav.Start(10,dest);Check(nav.Busy);nav.Update();Check(ActionManager.MountRequests==1);
    nav.Update();Check(ActionManager.MountRequests==1);
    Service.Condition[ConditionFlag.Mounted]=true;nav.Update();Check(api.LastFindFly);
    api.Next.SetResult([dest]);nav.Update();Check(api.LastMoveFly);
    nav.Cancel();Service.Condition[ConditionFlag.Mounted]=false;
    ActionManager.MountAvailable=false;nav.Start(10,dest);nav.Update();Check(!api.LastFindFly);
    nav.Cancel();ActionManager.MountAvailable=true;
    nav.PreferFlight=false;nav.AutoMount=false;nav.Start(10,dest);Check(!api.LastFindFly);nav.Cancel();
    nav.AutoMount=true;
    nav.PreferFlight=true;Service.Condition[ConditionFlag.Mounted]=true;
    nav.Start(10,dest);api.Next.SetResult([]);nav.Update();Check(nav.Busy&&!api.LastFindFly);
    nav.Cancel();
    Service.Condition[ConditionFlag.InFlight]=true;nav.Start(10,dest);Check(api.LastFindFly);
    api.Next.SetResult([]);nav.Update();Check(!nav.Busy);
    Service.Condition[ConditionFlag.InFlight]=false;
    player->CanFly=false;nav.Start(10,dest);Check(!api.LastFindFly);nav.Cancel();
    Service.Condition[ConditionFlag.Mounted]=false;
    int before=api.Requests, attempts=ActionManager.MountRequests;
    nav.Start(10,dest);Check(nav.Busy&&api.Requests==before);
    nav.Update();Check(ActionManager.MountRequests==attempts+1&&api.Requests==before);
    nav.Update();Check(ActionManager.MountRequests==attempts+1);
    Service.Condition[ConditionFlag.Mounted]=true;nav.Update();Check(api.Requests==before+1&&!api.LastFindFly);
    api.Next.SetResult([dest]);nav.Update();Check(!api.LastMoveFly&&nav.Status.Contains("騎乗"));
    nav.Cancel();
    Service.Condition[ConditionFlag.Mounted]=false;
    ActionManager.MountAvailable=false;nav.Start(10,dest);nav.Update();Check(nav.Busy&&!api.LastFindFly);
    api.Next.SetResult([dest]);nav.Update();Check(nav.Status.Contains("徒歩"));
    nav.Cancel();ActionManager.MountAvailable=true;
    nav.AutoMount=false;nav.Start(10,dest);Check(!api.LastFindFly);nav.Cancel();
    var map=AgentMap.Instance();map->FlagMarkerCount=1;map->CurrentMapId=50;
    AgentMap.Markers[0]=new(){TerritoryId=11,MapId=50};api.Flag=dest;
    nav.StartFlag();Check(!nav.Busy);
    AgentMap.Markers[0]=new(){TerritoryId=10,MapId=50};nav.StartFlag();Check(nav.Busy&&!api.LastFindFly);nav.Cancel();
    nav.AutoMount=true;Service.Condition[ConditionFlag.Mounted]=false;player->NumOwnedMounts=0;
    int priorMounts=ActionManager.MountRequests;nav.Start(10,dest);nav.Update();Check(api.LastFindFly==false&&ActionManager.MountRequests==priorMounts);nav.Cancel();
    player->NumOwnedMounts=1;nav.Start(10,dest);Service.Condition[ConditionFlag.InCombat]=true;nav.Update();Check(!nav.Busy&&ActionManager.MountRequests==priorMounts);Service.Condition[ConditionFlag.InCombat]=false;
    nav.Start(10,dest);nav.Update();Check(ActionManager.MountRequests==priorMounts+1);int beforeCancel=api.Requests;nav.Cancel();
    Service.Condition[ConditionFlag.Mounted]=true;nav.Update();Check(!nav.Busy&&api.Requests==beforeCancel&&arrivals==1);
    nav.AutoMount=false;nav.Start(10,dest);api.Next.SetResult([dest]);nav.Update();
    api.Running=false;Service.ObjectTable.LocalPlayer!.Position=dest-new Vector3(3.5f,0,0);nav.Update();Check(!nav.Busy&&arrivals==2);
    nav.Update();Check(arrivals==2);
    Service.ObjectTable.LocalPlayer.Position=default;nav.Start(10,dest);api.Next.SetResult([dest]);nav.Update();api.Running=false;nav.Update();Check(!nav.Busy&&arrivals==2);
}
// Smart teleport planning is conservative, requires the exact map and caps gil.
var flag = new FantasiaFlag(11,51,900,0);
var cheap = new FantasiaCrystal(1,0,11,51,new(850,0,0),300,"近い");
var expensive = new FantasiaCrystal(2,0,11,51,new(899,0,0),2500,"高い");
var wrong = new FantasiaCrystal(3,0,11,52,new(900,0,0),0,"別地図");
Check(FantasiaTeleportPlanner.Choose(flag,default,false,true,500,[expensive,wrong,cheap])==cheap);
Check(FantasiaTeleportPlanner.Choose(flag,default,true,true,500,[cheap])==cheap);
Check(FantasiaTeleportPlanner.Choose(flag,new(800,0,0),true,true,500,[cheap])==null);
Check(FantasiaTeleportPlanner.Choose(flag,default,false,true,0,[cheap])==null);
Check(FantasiaTeleportPlanner.Choose(flag,default,false,true,3000,[cheap,expensive])==expensive);
Check(FantasiaTeleportPlanner.Choose(flag,default,false,true,500,[wrong])==null);
Check(FantasiaTeleportPlanner.Choose(flag with {X=float.NaN},default,false,true,500,[cheap])==null);
Check(FantasiaTeleportPlanner.Matches(flag,flag with {X=900.01f}));
Check(!FantasiaTeleportPlanner.Matches(flag,flag with {Map=52}));
var tp=new FakeTeleport(){Crystals=[cheap]};
var smart=new FantasiaCurrentMove(tp){AutoTeleport=true,AutoMount=false,TeleportMaxGil=500};
unsafe
{
    Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
    Service.Condition[ConditionFlag.Mounted]=false;Service.Condition[ConditionFlag.BetweenAreas]=false;api.Running=false;
    var map=AgentMap.Instance();map->FlagMarkerCount=1;map->CurrentMapId=50;
    AgentMap.Markers[0]=new(){TerritoryId=11,MapId=51,XFloat=900,YFloat=0};
    var before=api.Requests;smart.StartFlag();Check(smart.WaitingTeleport&&tp.Calls==1&&api.Requests==before);
    smart.StartFlag();Check(tp.Calls==1);smart.Update();Check(api.Requests==before);
    Service.Condition[ConditionFlag.BetweenAreas]=true;smart.Update();Check(smart.WaitingTeleport);
    Service.Condition[ConditionFlag.BetweenAreas]=false;Service.ClientState.TerritoryType=11;map->CurrentMapId=51;
    Service.ObjectTable.LocalPlayer.Position=cheap.Position;api.Flag=new(900,0,0);smart.Update();
    Check(smart.WaitingTeleport&&api.Requests==before);
    Thread.Sleep(530);smart.Update();Check(!smart.WaitingTeleport&&smart.Busy&&api.Requests==before+1&&tp.Calls==1);
    smart.Cancel();
    // No teleport when direct travel is closer.
    Service.ObjectTable.LocalPlayer.Position=new(800,0,0);before=api.Requests;smart.StartFlag();
    Check(smart.PlanningTeleport&&api.Requests==before+1&&tp.Calls==1);
    api.Next.SetResult([new(900,0,0)]);smart.Update();Check(smart.PlanningTeleport&&api.Requests==before+2);
    api.Next.SetResult([new(900,0,0)]);smart.Update();
    Check(!smart.WaitingTeleport&&smart.Busy&&api.Requests==before+2&&tp.Calls==1&&api.Running);smart.Cancel();
    // Snapshot protects against flag changes and user-request cancellation.
    Service.ClientState.TerritoryType=10;map->CurrentMapId=50;Service.ObjectTable.LocalPlayer.Position=default;
    smart.StartFlag();Check(smart.WaitingTeleport&&tp.Calls==2);smart.Cancel();Check(!smart.Busy);
    Service.ClientState.TerritoryType=11;map->CurrentMapId=51;Service.ObjectTable.LocalPlayer.Position=cheap.Position;before=api.Requests;smart.Update();Check(api.Requests==before);
    Service.ClientState.TerritoryType=10;map->CurrentMapId=50;Service.ObjectTable.LocalPlayer.Position=default;
    smart.StartFlag();Check(smart.WaitingTeleport&&tp.Calls==3);
    Service.Condition[ConditionFlag.BetweenAreas]=true;smart.Update();Service.Condition[ConditionFlag.BetweenAreas]=false;
    Service.ClientState.TerritoryType=11;map->CurrentMapId=51;Service.ObjectTable.LocalPlayer.Position=cheap.Position;
    AgentMap.Markers[0]=new(){TerritoryId=11,MapId=51,XFloat=999,YFloat=0};
    smart.Update();Thread.Sleep(530);smart.Update();Check(!smart.Busy&&api.Requests==before);
    // Same-territory teleport must observe an actual transition/discontinuous movement.
    Service.ClientState.TerritoryType=11;map->CurrentMapId=51;Service.ObjectTable.LocalPlayer.Position=default;
    AgentMap.Markers[0]=new(){TerritoryId=11,MapId=51,XFloat=900,YFloat=0};
    smart.StartFlag();Check(smart.PlanningTeleport);
    // A long or unreachable direct route can be beaten by a short crystal route.
    api.Next.SetResult([new(0,0,500),new(900,0,0)]);smart.Update();Check(smart.PlanningTeleport);
    api.Next.SetResult([new(900,0,0)]);smart.Update();Check(smart.WaitingTeleport&&tp.Calls==4);
    before=api.Requests;
    smart.Update();Check(smart.WaitingTeleport);
    Service.ObjectTable.LocalPlayer.Position=cheap.Position;smart.Update();Thread.Sleep(530);smart.Update();
    Check(!smart.WaitingTeleport&&smart.Busy&&api.Requests==before+1);smart.Cancel();
    // Explicit one-shot override respects gil limits even when auto mode is disabled.
    smart.AutoTeleport=false;smart.TeleportMaxGil=0;Service.ClientState.TerritoryType=10;map->CurrentMapId=50;
    Service.ObjectTable.LocalPlayer.Position=default;smart.StartFlag(true);
    Check(!smart.Busy&&tp.Calls==4);
    // Check that cancellation during the measured phase never spends gil.
    smart.AutoTeleport=true;smart.TeleportMaxGil=500;Service.ClientState.TerritoryType=11;map->CurrentMapId=51;
    Service.ObjectTable.LocalPlayer.Position=default;
    smart.StartFlag();Check(smart.PlanningTeleport);
    var stalePlan=api.Next;smart.Cancel();stalePlan.SetResult([new(900,0,0)]);smart.Update();
    Check(!smart.Busy&&tp.Calls==4);
    smart.StartFlagNearest();Check(smart.WaitingTeleport&&tp.Calls==5);
    smart.Cancel();
}
// Default field movement continues through incidental combat, but never mounts in combat or enters duties.
Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
var follow=new FantasiaCurrentMove(){AutoMount=false};
follow.Start(10,dest);api.Next.SetResult([dest]);follow.Update();
int stops=api.Stops;Service.Condition[ConditionFlag.InCombat]=true;follow.Update();
Check(follow.Busy&&api.Running&&api.Stops==stops);
Service.Condition[ConditionFlag.BoundByDuty]=true;follow.Update();Check(!follow.Busy&&api.Stops==stops+1);
Service.Condition[ConditionFlag.BoundByDuty]=false;Service.Condition[ConditionFlag.InCombat]=false;
follow.AutoMount=true;follow.Start(10,dest);int mounts=ActionManager.MountRequests;
Service.Condition[ConditionFlag.InCombat]=true;follow.Update();Check(follow.Busy&&ActionManager.MountRequests==mounts&&!api.LastFindFly);
api.Next.SetResult([dest]);follow.Update();Check(follow.Busy&&api.Running);
Service.Condition[ConditionFlag.Unconscious]=true;follow.Update();Check(!follow.Busy&&!api.Running);
Service.Condition[ConditionFlag.Unconscious]=false;Service.Condition[ConditionFlag.InCombat]=false;
follow.Dispose();
// Churning Mists map marker data: 214 (95% scale), Aetheryte 79 at 466,1322.
var marker=FantasiaTeleportPlanner.MarkerWorld(466,1322,95,0,0);
Check(marker.HasValue&&Math.Abs(marker.Value.X+587.3684f)<.02f&&Math.Abs(marker.Value.Z-313.6842f)<.02f);
Check(FantasiaTeleportPlanner.MarkerWorld(466,1322,0,0,0)==null);
Check(FantasiaTeleportPlanner.ChooseMeasured(100,false,[(cheap,50f)])==null);
Check(FantasiaTeleportPlanner.ChooseMeasured(1000,false,[(cheap,50f)])==cheap);
Check(FantasiaTeleportPlanner.ChooseMeasured(float.PositiveInfinity,false,[(cheap,50f)])==cheap);
Check(FantasiaTeleportPlanner.RouteLength(default,new(9,0,0),[new(0,0,10),new(9,0,0)])>20f);
Check(FantasiaTeleportPlanner.RouteLength(default,new(9,0,0),[new(0,0,1)])==null);
Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
var precise=new FantasiaCurrentMove(){AutoMount=false};
unsafe
{
    var map=AgentMap.Instance();map->CurrentMapId=50;map->FlagMarkerCount=1;AgentMap.Markers[0]=new(){TerritoryId=10,MapId=50,XFloat=50,YFloat=0};
    api.Flag=new(50,100,0);
    precise.StartFlag(false,_=>new Vector3(50,12,0));Check(precise.Busy&&api.LastFindTarget.Y==12);
    precise.Cancel();
    precise.StartFlag(false,_=>new Vector3(999,12,0));Check(precise.Busy&&api.LastFindTarget.Y==100);
    precise.Cancel();
}
// Long comparisons must stop only our cancellable IPC and make a decision, not abort the move.
long tick=100;
var slowTp=new FakeTeleport(){Crystals=[cheap]};
var slow=new FantasiaCurrentMove(slowTp,()=>tick){AutoMount=false,AutoTeleport=true,TeleportMaxGil=500};
unsafe
{
    Service.ClientState.TerritoryType=11;Service.ObjectTable.LocalPlayer!.Position=default;
    var map=AgentMap.Instance();map->CurrentMapId=51;map->FlagMarkerCount=1;
    AgentMap.Markers[0]=new(){TerritoryId=11,MapId=51,XFloat=900,YFloat=0};api.Flag=new(900,0,0);
    slow.StartFlag();Check(slow.PlanningTeleport);
    var ownToken=api.LastPlanToken;tick+=FantasiaCurrentMove.ComparisonBudgetMs+1;
    slow.Update();Check(ownToken.IsCancellationRequested&&slow.WaitingTeleport&&slowTp.Calls==1);
    slow.Cancel();
    Service.ObjectTable.LocalPlayer.Position=new(800,0,0);
    slow.StartFlag();Check(slow.PlanningTeleport);
    ownToken=api.LastPlanToken;tick+=FantasiaCurrentMove.ComparisonBudgetMs+1;
    slow.Update();Check(ownToken.IsCancellationRequested&&!slow.WaitingTeleport&&slow.Busy&&slowTp.Calls==1);
    slow.Cancel();
    Service.ObjectTable.LocalPlayer.Position=default;
    slow.StartFlag();ownToken=api.LastPlanToken;Service.ObjectTable.LocalPlayer.Position=new(20,0,0);
    slow.Update();Check(!slow.Busy&&ownToken.IsCancellationRequested&&slowTp.Calls==1);
}
// Arrival dismount: only once on proven arrival; never in the air, combat, or cancellation.
Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
Service.Condition[ConditionFlag.Mounted]=true;
var dismount=new FantasiaCurrentMove(){AutoMount=false,PreferFlight=false,AutoDismount=true};
int drops=ActionManager.DismountRequests;
dismount.Start(10,dest);api.Next.SetResult([dest]);dismount.Update();
Service.ObjectTable.LocalPlayer.Position=dest;dismount.Update();
Check(!dismount.Busy&&ActionManager.DismountRequests==drops+1);
dismount.Update();Check(ActionManager.DismountRequests==drops+1);
Service.ObjectTable.LocalPlayer.Position=default;
dismount.Start(10,dest);api.Next.SetResult([dest]);dismount.Update();dismount.Cancel();
Check(ActionManager.DismountRequests==drops+1);
dismount.Start(10,dest);api.Next.SetResult([dest]);dismount.Update();
Service.Condition[ConditionFlag.InCombat]=true;Service.ObjectTable.LocalPlayer.Position=dest;dismount.Update();
Check(!dismount.Busy&&ActionManager.DismountRequests==drops+1);
Service.Condition[ConditionFlag.InCombat]=false;
unsafe{PlayerState.Instance()->CanFly=true;}
dismount.PreferFlight=true;Service.ObjectTable.LocalPlayer.Position=default;Service.Condition[ConditionFlag.InFlight]=true;
dismount.Start(10,dest);api.Next.SetResult([dest]);dismount.Update();
Service.ObjectTable.LocalPlayer.Position=dest;dismount.Update();
Check(dismount.Busy&&ActionManager.DismountRequests==drops+1);
Service.Condition[ConditionFlag.InFlight]=false;dismount.Update();
Check(!dismount.Busy&&ActionManager.DismountRequests==drops+2);
dismount.AutoDismount=false;Service.ObjectTable.LocalPlayer.Position=default;
dismount.Start(10,dest);api.Next.SetResult([dest]);dismount.Update();Service.ObjectTable.LocalPlayer.Position=dest;dismount.Update();
Check(!dismount.Busy&&ActionManager.DismountRequests==drops+2);
dismount.Dispose();Service.Condition[ConditionFlag.Mounted]=false;

 // MTR preference, exact 3D NPC requests, cross-zone completion, cancellation and fallback.
var realm=new FakeRealm();
var world=new FantasiaCurrentMove(realm:realm){AutoMount=true,PreferFlight=true,AutoTeleport=true,TeleportMaxGil=777,AutoDismount=true};
Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
int realmArrivals=0;world.Arrived+=()=>realmArrivals++;
Check(world.UsingRealm&&world.EngineLabel.Contains("MappingTheRealm"));
int legacyCalls=api.Requests;
var cave=new Vector3(-122,0.72f,-615);
Check(world.TryStartQuest(11,cave,true,1013635));
Check(world.RealmActive&&world.Busy&&realm.Territory==11&&realm.Target==cave&&realm.Npc==1013635&&realm.Precise);
Check(realm.Policy is {Mount:true,Flight:true,Dismount:true,Paid:true,MaxGil:777,Sprint:true}&&api.Requests==legacyCalls);
Service.ClientState.TerritoryType=11;
realm.Next.SetResult();world.Update();
Check(!world.Busy&&realmArrivals==1);
world.Update();Check(realmArrivals==1);
Service.Condition[ConditionFlag.Mounted]=true;int realmDropCount=ActionManager.DismountRequests;
world.TryStartQuest(11,cave,true,1013635);realm.Next.SetResult();world.Update();
Check(ActionManager.DismountRequests==realmDropCount&&realmArrivals==2);
Thread.Sleep(320);world.Update();
Check(ActionManager.DismountRequests==realmDropCount+1&&realmArrivals==2);
Service.Condition[ConditionFlag.Mounted]=false;
world.AutoTeleport=false;world.TryStartQuest(11,cave,true,1013635);
Check(realm.Policy is {Paid:false});
realm.Next.SetException(new InvalidOperationException("route failed"));world.Update();Check(!world.Busy&&realmArrivals==2);
world.TryStartQuest(10,cave,true,0);Check(world.Cancel()&&realm.Stopped==1&&!world.Busy);
world.TryStartQuest(11,cave,false,0);Check(!realm.Precise&&realm.Npc==0);world.Cancel();
realm.ExternalBusy=true;int started=realm.Starts;world.Start(11,cave);Check(realm.Starts==started&&!world.Busy);realm.ExternalBusy=false;
realm.Available=false;Check(!world.UsingRealm&&!world.TryStartQuest(11,cave,true,1013635));
world.PreferRealm=false;realm.Available=true;Check(!world.UsingRealm);
world.Dispose();

var areaRealm=new FakeRealm(){Floor=new(44,12,55)};
var areaNav=new FantasiaCurrentMove(realm:areaRealm);
Service.ClientState.TerritoryType=10;
AgentMap.Markers[0]=new(){TerritoryId=10,MapId=50,XFloat=44,YFloat=55};
unsafe{var areaMap=AgentMap.Instance();areaMap->CurrentMapId=50;areaMap->FlagMarkerCount=1;}
areaNav.StartFlag(areaRadius:42f);
Check(areaNav.RealmActive&&!areaRealm.Precise&&areaRealm.Target==new Vector3(44,12,55)&&areaRealm.Policy?.AreaRadius==42f);
areaNav.Cancel();
areaNav.StartFlag();Check(areaRealm.Precise&&areaRealm.Policy?.AreaRadius==3f);areaNav.Cancel();
// Preserve authored area XZ even if the backend floor snapped near the flag.
areaRealm.Floor=new(44.5f,12,55.5f);
var savedPosition=Service.ObjectTable.LocalPlayer!.Position;
int areaArrivals=0;areaNav.Arrived+=()=>areaArrivals++;
Service.ClientState.MapId=50;
areaNav.StartFlag(areaRadius:42f);
Check(areaRealm.Target==new Vector3(44,12,55));
Service.ObjectTable.LocalPlayer.Position=new(85.9f,99,55); // horizontal edge inside; height is intentionally ignored
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==1&&areaNav.Status.Contains("赤範囲内")&&!areaNav.Busy);
areaNav.StartFlag(areaRadius:42f);
Service.ObjectTable.LocalPlayer.Position=new(86.1f,12,55); // outside original (even if within snapped circle)
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==1&&areaNav.Status.Contains("確認できません")&&!areaNav.Busy);
areaNav.StartFlag(areaRadius:42f);
Service.ClientState.MapId=51;Service.ObjectTable.LocalPlayer.Position=new(44,12,55);
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==1&&areaNav.Status.Contains("確認できません"));
// Exact authored quest point routes are not broad area routes; task
// completion on another map, wrong floor or distant XZ is not arrival.
Service.ClientState.MapId=50;
var authoredGoal=new Vector3(44,12,55);
areaNav.TryStartQuest(10,authoredGoal,true,0,50,verifyExactGoal:true);
Check(areaRealm.Precise&&areaRealm.Npc==0&&areaRealm.Target==authoredGoal);
Service.ObjectTable.LocalPlayer.Position=new(44,30,55);
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==1&&areaNav.Status.Contains("確認できません"));
areaNav.TryStartQuest(10,authoredGoal,true,0,50,verifyExactGoal:true);
Service.ObjectTable.LocalPlayer.Position=new(44,12,63);
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==1&&areaNav.Status.Contains("確認できません"));
areaNav.TryStartQuest(10,authoredGoal,true,0,50,verifyExactGoal:true);
Service.ObjectTable.LocalPlayer.Position=authoredGoal+new Vector3(0,1,2);
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==2&&areaNav.Status.Contains("指定地点に到着"));
areaNav.TryStartQuest(10,authoredGoal,true,1016581,50,verifyExactGoal:true);
Service.ClientState.MapId=51;Service.ObjectTable.LocalPlayer.Position=authoredGoal;
areaRealm.Next.SetResult();areaNav.Update();
Check(areaArrivals==2&&areaNav.Status.Contains("確認できません"));
Service.ClientState.MapId=50;Service.ObjectTable.LocalPlayer.Position=savedPosition;
AgentMap.Markers[0]=new(){TerritoryId=11,MapId=51,XFloat=24,YFloat=52};
int fallbackCalls=0;FantasiaFlag fallbackFlag=default;
areaNav.RealmFailureFallback=flag=>{fallbackCalls++;fallbackFlag=flag;return "入口候補";};
areaNav.StartFlag(areaRadius:60f);Check(areaRealm.Territory==11&&!areaRealm.Precise&&areaRealm.Policy?.AreaRadius==60f);
areaRealm.Next.SetException(new InvalidOperationException("no route"));areaNav.Update();
Check(fallbackCalls==1&&fallbackFlag.Map==51&&areaNav.Status.Contains("入口候補"));
areaNav.TryStartQuest(11,new(12,5,9),true,0,51);areaRealm.Next.SetResult();areaNav.Update();
Check(fallbackCalls==2); // route completed in the wrong territory
areaNav.StartFlag(areaRadius:60f);areaNav.Cancel();areaNav.Update();Check(fallbackCalls==2);
areaNav.Dispose();


 // Explicit cooldown-gated sprint during an owned MTR walking route.
var footRealm=new FakeRealm(){ActualMoving=true};long stepClock=10000;
var foot=new FantasiaCurrentMove(planClock:()=>stepClock,realm:footRealm){AutoSprint=true,AutoMount=true};
Service.ClientState.TerritoryType=10;Service.ObjectTable.LocalPlayer!.Position=default;
ActionManager.SprintAvailable=true;int sprintBase=ActionManager.SprintRequests;
foot.Start(10,new(100,0,0));foot.Update();Check(ActionManager.SprintRequests==sprintBase);
stepClock+=600;Service.ObjectTable.LocalPlayer.Position=new(3,0,0);foot.Update();
Check(ActionManager.SprintRequests==sprintBase+1);
stepClock+=1500;Service.ObjectTable.LocalPlayer.Position=new(6,0,0);foot.Update();
Check(ActionManager.SprintRequests==sprintBase+1);
ActionManager.SprintAvailable=true;stepClock+=600;Service.ObjectTable.LocalPlayer.Position=new(9,0,0);foot.Update();
Check(ActionManager.SprintRequests==sprintBase+2);
ActionManager.SprintAvailable=true;Service.Condition[ConditionFlag.Mounted]=true;
stepClock+=1500;Service.ObjectTable.LocalPlayer.Position=new(12,0,0);foot.Update();
Check(ActionManager.SprintRequests==sprintBase+2);
Service.Condition[ConditionFlag.Mounted]=false;foot.AutoSprint=false;
stepClock+=600;Service.ObjectTable.LocalPlayer.Position=new(15,0,0);foot.Update();
Check(ActionManager.SprintRequests==sprintBase+2);
foot.Cancel();foot.AutoSprint=true;stepClock+=1500;foot.Update();
Check(ActionManager.SprintRequests==sprintBase+2);
foot.Dispose();

// Party partySession: distance measured at activation, real path intersection,
// no combat or stale result movement, no takeover of an external route.
var direct=PartyFollowLogic.Approach(Vector3.Zero,[new(20,0,0)],new(20,0,0),5);
Check(direct!=null&&direct.Count==1&&Vector3.Distance(direct[^1],new(15,0,0))<.01f);
var corner=PartyFollowLogic.Approach(Vector3.Zero,[new(0,0,10),new(20,0,10),new(20,0,0)],new(20,0,0),5);
Check(corner!=null&&corner.Count==3&&Vector3.Distance(corner[^1],new(20,0,5))<.01f);
Check(PartyFollowLogic.Approach(Vector3.Zero,[new(3,0,0)],new(20,0,0),5)==null);
Check(PartyFollowLogic.Approach(Vector3.Zero,[new(float.NaN,0,0)],new(20,0,0),5)==null);
var fe=new FakeFollow();var partySession=new PartyFollowSession(fe);
var frame=new FollowFrame(1,10,2,Vector3.Zero,new(5,0,0),true,false,false);
Check(!partySession.Start(frame with{Allowed=false},0));
Check(!partySession.Start(frame with{Member=1},0));
fe.ExternalBusy=true;Check(!partySession.Start(frame,0));fe.ExternalBusy=false;
Check(partySession.Start(frame,0)&&partySession.Distance==5&&partySession.Active);
partySession.Update(frame,0);Check(fe.Finds==0);
partySession.Update(frame with{Target=new(5.7f,0,0)},5);Check(fe.Finds==0);
partySession.Update(frame with{Target=new(20,0,0)},10);Check(fe.Finds==1);
var staleFollow=fe.Next;partySession.Update(frame with{Allowed=false},11);Check(!partySession.Active);
staleFollow.SetResult([new(20,0,0)]);partySession.Update(frame,12);Check(fe.Moves==0);
Check(partySession.Start(frame,100));partySession.Update(frame with{Target=new(20,0,0)},101);
fe.Next.SetResult([new(20,0,0)]);partySession.Update(frame with{Target=new(20,0,0)},102);
Check(fe.Moves==1&&fe.Moving&&Vector3.Distance(fe.LastPath[^1],new(15,0,0))<.01f);
partySession.Update(frame with{Target=new(20,0,0),Here=new(15,0,0)},200);Check(fe.Stops==1&&partySession.Active&&!fe.Moving);
partySession.Update(frame with{Manual=true},201);Check(!partySession.Active);
Check(partySession.Start(frame,1000));partySession.Update(frame with{Target=new(20,0,0)},1001);
fe.Next.SetResult([new(20,0,0)]);partySession.Update(frame with{Target=new(30,0,0)},1002);Check(fe.Moves==1&&partySession.Active);
partySession.Update(frame with{Territory=11},1003);Check(!partySession.Active);
Check(partySession.Start(frame,1500));partySession.Update(frame with{Target=new(20,0,0)},1501);
fe.ExternalBusy=true;fe.Next.SetResult([new(20,0,0)]);partySession.Update(frame with{Target=new(20,0,0)},1502);Check(!partySession.Active&&fe.Moves==1&&fe.Stops==1);
fe.ExternalBusy=false;
Check(partySession.Start(frame,2000));partySession.Update(frame with{Target=new(20,0,0)},2001);
fe.Next.SetResult([new(20,0,0)]);partySession.Update(frame with{Target=new(20,0,0)},2002);Check(fe.Moves==2&&fe.Moving);
partySession.Update(frame with{Allowed=false},2003);Check(fe.Stops==2&&!partySession.Active&&!fe.Moving);
partySession.Dispose();
// Full route lifecycle: explicit quest only, exactly once after genuine arrival.
foreach(var c in Enum.GetValues<ConditionFlag>())Service.Condition[c]=false;
Service.ClientState.TerritoryType=10;Service.ClientState.IsPvP=false;Service.PlayerState.IsLoaded=true;Service.PlayerState.ContentId=123;
Service.ObjectTable.LocalPlayer!.Position=default;api.Running=false;api.OtherPending=false;api.Ready=true;
int interactions=0;
ArrivalInteractionResult Interact(){interactions++;return new(ArrivalInteractionOutcome.Sent,"interacted");}
var localQuest=new FantasiaCurrentMove(){AutoMount=false,AutoSprint=false};
localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));
api.Next.SetResult([dest]);localQuest.Update();Check(localQuest.Busy&&interactions==0);
Service.ObjectTable.LocalPlayer.Position=dest;localQuest.Update();Check(localQuest.Busy&&interactions==0);
Thread.Sleep(220);localQuest.Update();Check(!localQuest.Busy&&interactions==1);localQuest.Update();Check(interactions==1);
// Already at the exact target is also an arrival.
localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));Check(localQuest.Busy);
Thread.Sleep(220);localQuest.Update();Check(interactions==2&&!localQuest.Busy);
localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));localQuest.Cancel();Thread.Sleep(220);localQuest.Update();Check(interactions==2);
Service.ObjectTable.LocalPlayer.Position=default;
localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));var stalePath=api.Next;
localQuest.Cancel();stalePath.SetResult([dest]);localQuest.Update();Check(interactions==2&&!localQuest.Busy);
localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));api.Next.SetResult([new(1,0,0)]);localQuest.Update();Check(!localQuest.Busy);
localQuest.Start(10,dest);api.Next.SetResult([dest]);localQuest.Update();Service.ObjectTable.LocalPlayer.Position=dest;localQuest.Update();Thread.Sleep(220);localQuest.Update();Check(interactions==2);
localQuest.AutoInteract=false;localQuest.QuestMove(Interact,()=>localQuest.Start(10,dest));localQuest.Update();Check(interactions==2&&!localQuest.Busy);
var questRealm=new FakeRealm();
var realmQuest=new FantasiaCurrentMove(realm:questRealm){AutoMount=false,AutoSprint=false,AutoDismount=false};
realmQuest.QuestMove(Interact,()=>realmQuest.TryStartQuest(10,dest,true,2005536,50));Check(questRealm.Policy!.Dismount&&questRealm.Npc==2005536&&realmQuest.Busy&&questRealm.Policy.InteractionRange==FantasiaCurrentMove.AutoInteractionApproachRange);
questRealm.Next.SetResult();realmQuest.Update();Check(interactions==2&&realmQuest.Busy);
Thread.Sleep(220);realmQuest.Update();Check(interactions==3&&!realmQuest.Busy);
realmQuest.QuestMove(Interact,()=>realmQuest.TryStartQuest(10,dest,true,2005536,50));questRealm.Next.SetException(new Exception("failed"));realmQuest.Update();Thread.Sleep(220);realmQuest.Update();Check(interactions==3&&!realmQuest.Busy);
realmQuest.QuestMove(Interact,()=>realmQuest.TryStartQuest(10,dest,true,2005536,50));questRealm.Next.SetResult();realmQuest.Update();realmQuest.AutoInteract=false;Thread.Sleep(220);realmQuest.Update();Check(interactions==3&&!realmQuest.Busy);
// Return to the actual QuestMove -> MTR completion -> one verified target path.
// The upstream normal MTR route (range 0) can finish at 5.5y from a normal NPC;
// the old fixed 4.5y check could never reach the interaction callback's send.
var approachRealm=new FakeRealm();
var approachNav=new FantasiaCurrentMove(realm:approachRealm){AutoMount=false,AutoSprint=false};
var npcPos=new Vector3(15,0,8);
Service.ObjectTable.LocalPlayer.Position=npcPos+new Vector3(5.5f,0,0);
var seen=new ArrivalObject(1013635,true,true,npcPos);
int nativeSends=0;bool gameRange=false;
ArrivalInteractionResult NativeAttempt()
{
    int i=FantasiaArrivalTarget.Pick(seen.Id,npcPos,Service.ObjectTable.LocalPlayer!.Position,[seen],_=>gameRange);
    if(i<0)return new(ArrivalInteractionOutcome.Wait,"game-native range unavailable");
    nativeSends++;return new(ArrivalInteractionOutcome.Sent,"sent");
}
approachNav.QuestMove(NativeAttempt,()=>approachNav.TryStartQuest(10,npcPos,true,seen.Id,50));
approachRealm.Next.SetResult();approachNav.Update();
Thread.Sleep(220);approachNav.Update();
Check(nativeSends==0&&approachNav.Busy&&approachNav.Status.Contains("game-native range"));
gameRange=true;Thread.Sleep(120);approachNav.Update();
Check(nativeSends==1&&!approachNav.Busy);
Thread.Sleep(120);approachNav.Update();Check(nativeSends==1);
// Explicit approach range is used only when an exact selected interaction is
// armed. Ordinary MTR navigation and broad red/flag destinations remain native.
var rangeRealm=new FakeRealm();
var rangeNav=new FantasiaCurrentMove(realm:rangeRealm){AutoMount=false,AutoInteract=true};
rangeNav.QuestMove(Interact,()=>rangeNav.TryStartQuest(10,dest,true,1013635,50));
Check(rangeRealm.Policy!.InteractionRange==3.0f);rangeNav.Cancel();
rangeNav.AutoInteract=false;
rangeNav.QuestMove(Interact,()=>rangeNav.TryStartQuest(10,dest,true,1013635,50));
Check(rangeRealm.Policy!.InteractionRange==0f);rangeNav.Cancel();
rangeNav.AutoInteract=true;
rangeNav.TryStartQuest(10,dest,true,1013635,50);
Check(rangeRealm.Policy!.InteractionRange==0f);rangeNav.Cancel();
rangeNav.QuestMove(null,()=>rangeNav.TryStartQuest(10,dest,true,1013635,50));
Check(rangeRealm.Policy!.InteractionRange==0f);rangeNav.Cancel();
rangeNav.QuestMove(Interact,()=>rangeNav.TryStartQuest(10,dest,false,1013635,50));
Check(rangeRealm.Policy!.InteractionRange==0f);rangeNav.Cancel();

// Story protection is independent of automatic interaction; the user's
// original problem occurred during a plain MTR route before arrival.
Service.ObjectTable.LocalPlayer!.Position=default;
Service.ClientState.TerritoryType=10;
api.Running=api.OtherPending=false;
foreach(var condition in Enum.GetValues<ConditionFlag>())Service.Condition[condition]=false;
var cinemaRealm=new FakeRealm(){ActualMoving=true};
var cinema=new FantasiaCurrentMove(realm:cinemaRealm){AutoInteract=false,AutoMount=false};
int movieArrivals=0;cinema.Arrived+=()=>movieArrivals++;
Check(cinema.TryStartQuest(10,dest,true,1013635)&&cinema.RealmActive);
Service.Condition[ConditionFlag.BetweenAreas]=true;
cinema.Update();Check(cinema.RealmActive&&cinemaRealm.Stopped==0); // ordinary travel loading
Service.Condition[ConditionFlag.WatchingCutscene]=true;
cinema.ProtectStory(true); // actual rising ConditionChange path, before next Update
Check(cinemaRealm.Stopped==1&&!cinema.RealmActive&&!cinemaRealm.Moving&&movieArrivals==0&&cinema.StoryProtected);
Check(cinema.TryStartQuest(10,dest,true,1013635)&&cinemaRealm.Starts==1);
cinema.Update();
Service.Condition[ConditionFlag.WatchingCutscene]=false;
Service.Condition[ConditionFlag.BetweenAreas]=false;
cinema.Update();cinema.Update();
Check(!cinema.Busy&&cinemaRealm.Starts==1&&movieArrivals==0&&!cinema.StoryProtected); // never resume

// Reproduction of the user's 3-leg route (walking -> UseAethernet ->
// walking): MTR itself waits for OccupiedInQuestEvent with a crystal
// target. The real condition-edge entry and frame path must not stop it.
var transportRealm=new FakeRealm(){NavigationStatus="Walking"};
StoryEventEvidence travelEvidence=default;
var transportNav=new FantasiaCurrentMove(realm:transportRealm,readStoryEvent:()=>travelEvidence){AutoInteract=true,AutoMount=false,AutoSprint=false};
int transportArrival=0,transportInteraction=0;
transportNav.Arrived+=()=>transportArrival++;
transportNav.QuestMove(()=>{transportInteraction++;return new(ArrivalInteractionOutcome.Sent,"sent");},
    ()=>transportNav.TryStartQuest(10,dest,true,1012251,50));
transportRealm.NavigationStatus="UseAethernet";
travelEvidence=new(Target:StoryEventKind.Aethernet); // actual source crystal, native event attaching
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;
transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,true);
Check(transportNav.RealmActive&&transportRealm.Stopped==0&&!transportNav.StoryProtected&&transportNav.Status.Contains("通常交通"));
transportNav.Update();
Check(transportNav.RealmActive&&transportRealm.Stopped==0&&transportArrival==0&&transportInteraction==0);
// Opening the real event, then changing area can unload the old target.
travelEvidence=new(First:StoryEventKind.Aethernet,Target:StoryEventKind.Aethernet);
transportNav.Update();Check(transportNav.RealmActive&&transportRealm.Stopped==0);
transportRealm.NavigationStatus="WaitingForTerritory";travelEvidence=default;
Service.Condition[ConditionFlag.BetweenAreas51]=true;
transportNav.Update();Check(transportNav.RealmActive&&transportRealm.Stopped==0);
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,false);
Service.Condition[ConditionFlag.BetweenAreas51]=false;transportRealm.NavigationStatus="Walking";
transportRealm.Next.SetResult();transportNav.Update();Thread.Sleep(220);transportNav.Update();
Check(transportArrival==1&&transportInteraction==1&&transportRealm.Starts==1&&transportRealm.Stopped==0);

// Hard movie flags are unconditional even if the current route command
// and native event are indisputably transport, including overlapping load.
// They are processed synchronously through the same production edge method.
foreach(var hard in new[]{ConditionFlag.WatchingCutscene,ConditionFlag.WatchingCutscene78,ConditionFlag.OccupiedInCutSceneEvent})
{
    transportRealm.NavigationStatus="Walking";travelEvidence=default;
    transportNav.QuestMove(()=>{transportInteraction++;return new(ArrivalInteractionOutcome.Sent,"sent");},
        ()=>transportNav.TryStartQuest(10,dest,true,1012251,50));
    transportRealm.NavigationStatus="UseAethernet";
    travelEvidence=new(First:StoryEventKind.Aethernet,Target:StoryEventKind.Aethernet);
    Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;
    transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,true);
    Service.Condition[ConditionFlag.BetweenAreas]=true;
    int previousStops=transportRealm.Stopped,previousStarts=transportRealm.Starts;
    // An edge may be delivered just before the service's snapshot is updated.
    transportNav.OnStoryConditionChanged(hard,true);
    Check(transportRealm.Stopped==previousStops+1&&!transportNav.RealmActive&&transportNav.Status.Contains(hard.ToString())&&transportInteraction==1);
    Service.Condition[hard]=true;transportNav.Update();
    Service.Condition[hard]=false;Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
    transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,false);
    Service.Condition[ConditionFlag.BetweenAreas]=false;travelEvidence=default;
    transportNav.Update();transportNav.Update();
    Check(!transportNav.Busy&&transportRealm.Starts==previousStarts&&transportArrival==1&&transportInteraction==1);
}

// A story scene may replace the transport interaction while the quest flag
// remains set: every frame must re-evaluate actual native event evidence.
transportRealm.NavigationStatus="Walking";transportNav.TryStartQuest(10,dest,true,1012251);
transportRealm.NavigationStatus="UseAethernet";
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;travelEvidence=new(Target:StoryEventKind.Aethernet);
transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,true);
Check(transportNav.RealmActive);
travelEvidence=new(First:StoryEventKind.Other,Target:StoryEventKind.Aethernet,TalkVisible:true);
int priorStops=transportRealm.Stopped;transportNav.Update();
Check(!transportNav.RealmActive&&transportRealm.Stopped==priorStops+1&&transportNav.Status.Contains("OccupiedInQuestEvent"));
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,false);transportNav.Update();

// Normal physically confirmed Warp/Porter/Teleport menu contexts must
// survive their own QuestEvent flag; an unverified Talk page never does.
foreach(var (phase,kind) in new[]{("UseWarp",StoryEventKind.Warp),("UseChocoboPorter",StoryEventKind.ChocoboPorter),("Teleporting",StoryEventKind.Aethernet)})
{
    transportRealm.NavigationStatus="Walking";travelEvidence=default;transportNav.TryStartQuest(10,dest,true,1012251);
    transportRealm.NavigationStatus=phase;travelEvidence=new(First:kind,Target:kind,TalkVisible:true);
    Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;
    int transportStops=transportRealm.Stopped;transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,true);transportNav.Update();
    Check(transportNav.RealmActive&&transportRealm.Stopped==transportStops);
    Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
    transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,false);transportNav.Cancel();
}
foreach(var (phase,evidence) in new (string?,StoryEventEvidence)[]{
    ("Walking",new(Target:StoryEventKind.Aethernet)),
    (null,new(Target:StoryEventKind.Aethernet)),
    ("UseAethernet",new(Target:StoryEventKind.Aethernet,TalkVisible:true)),
    ("UseWarp",new(First:StoryEventKind.Warp,TalkVisible:true)),
    ("UseChocoboPorter",new(First:StoryEventKind.ChocoboPorter,Target:StoryEventKind.Other)),
    ("UseAethernet",new(First:StoryEventKind.Other,Target:StoryEventKind.Aethernet)),
    ("UseWarp",new(First:StoryEventKind.Other,Target:StoryEventKind.Warp)),
    ("UseChocoboPorter",new(First:StoryEventKind.ChocoboPorter,Second:StoryEventKind.Other,Target:StoryEventKind.ChocoboPorter)),
    ("UseAethernet",new(First:StoryEventKind.Warp,Target:StoryEventKind.Aethernet)),
    ("UseAethernet",default)})
{
    transportRealm.NavigationStatus="Walking";travelEvidence=default;transportNav.TryStartQuest(10,dest,true,1012251);
    int transportStops=transportRealm.Stopped;transportRealm.NavigationStatus=phase;travelEvidence=evidence;
    Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;
    transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,true);
    Check(!transportNav.RealmActive&&transportRealm.Stopped==transportStops+1&&transportNav.Status.Contains("OccupiedInQuestEvent"));
    Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
    transportNav.OnStoryConditionChanged(ConditionFlag.OccupiedInQuestEvent,false);transportNav.Update();
}
// No matching method/ownership must not relax protection. A transport
// exception belongs to this route and only this uninterrupted flag.
Check(!FantasiaTravelStoryPolicy.TryTransport(false,"UseAethernet",new(Target:StoryEventKind.Aethernet),false,false,StoryEventKind.Unknown,out _));
Check(!FantasiaTravelStoryPolicy.TryTransport(true,"WaitingForTerritory",default,true,false,StoryEventKind.Unknown,out _));
Check(FantasiaTravelStoryPolicy.TryTransport(true,"UseChocoboPorter",default,false,true,StoryEventKind.ChocoboPorter,out _));
transportRealm.NavigationStatus="Walking";travelEvidence=default;transportNav.TryStartQuest(10,dest,true,1012251);
transportRealm.Next.SetCanceled();transportNav.Update();
Check(!transportNav.Busy&&transportNav.Status.Contains("ムービー保護による中止ではありません"));
transportNav.Dispose();

// Another plugin's own MTR route must not be stopped just because IsPathing is true.
var otherCinemaRealm=new FakeRealm(){ExternalBusy=true};
var otherCinema=new FantasiaCurrentMove(realm:otherCinemaRealm);
Service.Condition[ConditionFlag.WatchingCutscene78]=true;
otherCinema.ProtectStory(true);otherCinema.Update();
Check(otherCinemaRealm.Stopped==0&&otherCinemaRealm.ExternalBusy);
Service.Condition[ConditionFlag.WatchingCutscene78]=false;otherCinema.Update();

// Local task may have completed while MTR still reports caller ownership.
var residualRealm=new FakeRealm(){ActualMoving=true};
var residualNav=new FantasiaCurrentMove(realm:residualRealm);
int staleArrival=0;residualNav.Arrived+=()=>staleArrival++;
residualNav.TryStartQuest(10,dest,true,1013635);
residualRealm.Next.SetResult();residualRealm.ResidualOwned=true;
Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]=true;residualNav.Update();
Check(residualRealm.Stopped==1&&!residualRealm.Owned&&!residualNav.RealmActive&&staleArrival==0);
Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]=false;residualNav.Update();Check(!residualNav.Busy);
residualRealm.ResidualOwned=true;
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;residualNav.Update();
Check(residualRealm.Stopped==2&&!residualRealm.Owned); // orphan caller-owned route
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;residualNav.Update();

// Stop can fail or an asynchronous request can become owned after a movie starts.
// Keep cancellation pending after the movie ends, and never report its arrival.
var delayedRealm=new FakeRealm(){DeferOwnership=true,IgnoreStop=true,FailStop=true};
var delayedNav=new FantasiaCurrentMove(realm:delayedRealm);
int delayedArrivals=0;delayedNav.Arrived+=()=>delayedArrivals++;
delayedRealm.DuringStart=()=>
{
    Service.Condition[ConditionFlag.WatchingCutscene]=true;
    delayedNav.ProtectStory(true);
};
delayedNav.TryStartQuest(10,dest,true,1013635);
Check(delayedRealm.Stopped>=1&&!delayedNav.RealmActive&&delayedNav.Busy);
Check(delayedNav.Status.Contains("停止を確認できていません"));
Service.Condition[ConditionFlag.WatchingCutscene]=false;
delayedRealm.FailStop=false;delayedNav.Update();
Check(delayedNav.Busy&&delayedRealm.Starts==1&&delayedArrivals==0);
delayedRealm.DeferOwnership=false;delayedRealm.IgnoreStop=false;
delayedNav.Update();delayedNav.Update();
Check(!delayedNav.Busy&&!delayedRealm.Owned&&delayedRealm.Starts==1&&delayedArrivals==0);

// Preserve the one-shot arrival feature when enabled, but do not send anything
// while a cutscene is active nor revive a pending callback after the movie.
var pendingRealm=new FakeRealm();
var pendingNav=new FantasiaCurrentMove(realm:pendingRealm);
int pendingCalls=0;
ArrivalInteractionResult PendingInteract(){pendingCalls++;return new(ArrivalInteractionOutcome.Sent,"sent");}
pendingNav.QuestMove(PendingInteract,()=>pendingNav.TryStartQuest(10,dest,true,1013635));
pendingRealm.Next.SetResult();pendingNav.Update();Check(pendingNav.Busy&&pendingCalls==0);
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=true;pendingNav.ProtectStory(true);
Service.Condition[ConditionFlag.OccupiedInQuestEvent]=false;
Thread.Sleep(220);pendingNav.Update();Check(!pendingNav.Busy&&pendingCalls==0);

// If sending the user's one interaction itself starts the cutscene, its
// synchronous condition edge invalidates any pending continuation.
pendingNav.QuestMove(()=>
{
    pendingCalls++;
    Service.Condition[ConditionFlag.WatchingCutscene]=true;pendingNav.ProtectStory(true);
    return new(ArrivalInteractionOutcome.Sent,"sent");
},()=>pendingNav.TryStartQuest(10,dest,true,1013635));
pendingRealm.Next.SetResult();pendingNav.Update();Thread.Sleep(220);pendingNav.Update();
Check(pendingCalls==1&&!pendingNav.Busy&&pendingNav.Status.Contains("ムービー"));
Service.Condition[ConditionFlag.WatchingCutscene]=false;
Thread.Sleep(220);pendingNav.Update();Check(pendingCalls==1&&pendingRealm.Starts==2);

// vnavmesh must not act on late pathfinder success either.
var storyLocal=new FantasiaCurrentMove(){PreferRealm=false,AutoMount=false,AutoSprint=false};
storyLocal.Start(10,dest);var storyPath=api.Next;int storyMoves=api.Moves;
Service.Condition[ConditionFlag.WatchingCutscene78]=true;storyLocal.ProtectStory(true);
storyPath.SetResult([dest]);storyLocal.Update();
Service.Condition[ConditionFlag.WatchingCutscene78]=false;storyLocal.Update();
Check(!storyLocal.Busy&&api.Moves==storyMoves);
storyLocal.Start(10,dest);api.Next.SetResult([dest]);storyLocal.Update();
Check(api.Running);
Service.Condition[ConditionFlag.WatchingCutscene]=true;storyLocal.Update();Check(!api.Running);
Service.Condition[ConditionFlag.WatchingCutscene]=false;storyLocal.Update();Check(!storyLocal.Busy);

// Landing can leave Mounted false while Jumping61 is still true. Use the
// production ground-stability gate and actual arrival scheduling together.
var landingRealm=new FakeRealm();
var landingNav=new FantasiaCurrentMove(realm:landingRealm){AutoDismount=false,AutoInteract=true};
var ground=new ArrivalGroundStability();long groundedClock=0;int groundSends=0;
ArrivalInteractionResult StableAttempt()
{
    bool safe=!Service.Condition[ConditionFlag.Mounted]&&!Service.Condition[ConditionFlag.InFlight]&&
        !Service.Condition[ConditionFlag.Jumping]&&!Service.Condition[ConditionFlag.Jumping61];
    if(!ground.Ready(groundedClock,safe))return new(ArrivalInteractionOutcome.Wait,"waiting for stable ground");
    groundSends++;return new(ArrivalInteractionOutcome.Sent,"sent");
}
Service.Condition[ConditionFlag.Mounted]=true;
Service.Condition[ConditionFlag.Jumping]=true;
ActionManager.MountAvailable=true;
int dismountBefore=ActionManager.DismountRequests;
landingNav.QuestMove(StableAttempt,()=>landingNav.TryStartQuest(10,dest,true,1013635));
landingRealm.Next.SetResult();landingNav.Update();
Check(ActionManager.DismountRequests==dismountBefore&&groundSends==0&&landingNav.Busy);
Service.Condition[ConditionFlag.Jumping]=false;
Service.Condition[ConditionFlag.MountOrOrnamentTransition]=true;
Thread.Sleep(320);landingNav.Update();
Check(ActionManager.DismountRequests==dismountBefore&&groundSends==0);
Service.Condition[ConditionFlag.MountOrOrnamentTransition]=false;
landingNav.Update();
Check(ActionManager.DismountRequests==dismountBefore+1&&groundSends==0);
Service.Condition[ConditionFlag.Mounted]=false;
Service.Condition[ConditionFlag.Jumping61]=true;
Thread.Sleep(220);landingNav.Update();Check(groundSends==0&&landingNav.Busy);
Service.Condition[ConditionFlag.Jumping61]=false;
groundedClock+=100;Thread.Sleep(110);landingNav.Update();Check(groundSends==0);
groundedClock+=299;Thread.Sleep(110);landingNav.Update();Check(groundSends==0);
Service.Condition[ConditionFlag.Jumping]=true;groundedClock+=1;
Thread.Sleep(110);landingNav.Update();Check(groundSends==0); // intermittent airborne observation resets stability
Service.Condition[ConditionFlag.Jumping]=false;groundedClock+=100;
Thread.Sleep(110);landingNav.Update();Check(groundSends==0);
groundedClock+=ArrivalGroundStability.StableMs;Thread.Sleep(110);landingNav.Update();
Check(groundSends==1&&!landingNav.Busy&&ActionManager.DismountRequests==dismountBefore+1);
Thread.Sleep(110);landingNav.Update();Check(groundSends==1);

Console.WriteLine($"PASS {n}/{n} vnavmesh, MTR, sprint, party follow, teleport, single arrival interaction, and story cancellation checks (mock IPC)");
sealed class FakeTeleport:IFantasiaTeleportService
{
    public IReadOnlyList<FantasiaCrystal> Crystals=[];
    public int Calls;
    public IReadOnlyList<FantasiaCrystal> Candidates(FantasiaFlag flag)=>Crystals;
    public bool TryTeleport(FantasiaCrystal c){Calls++;return true;}
}


sealed class FakeRealm:IFantasiaRealm
{
    public bool Available{get;set;}=true;
    public string? NavigationStatus{get;set;}
    public bool ExternalBusy;
    public bool Busy=>ExternalBusy||Owned;
    public bool ResidualOwned,DeferOwnership,IgnoreStop,FailStop;
    public Action? DuringStart;
    public bool Owned=>ResidualOwned||(!DeferOwnership&&Next!=null&&!Next.Task.IsCompleted);
    public bool Moving=>Owned&&ActualMoving;
    public bool ActualMoving;
    public TaskCompletionSource Next=new();
    public uint Territory,Npc;
    public Vector3 Target;
    public bool Precise;
    public RealmMovePolicy? Policy;
    public int Stopped,Starts;
    public FakeRealm()=>Next.SetResult();
    public Vector3? Floor;
    public Vector3? FlagFloor()=>Floor;
    public Task Start(uint territory,Vector3 point,bool precise,uint npc,RealmMovePolicy policy)
    {
        Territory=territory;Target=point;Precise=precise;Npc=npc;Policy=policy;Starts++;
        Next=new();DuringStart?.Invoke();return Next.Task;
    }
    public void Stop()
    {
        Stopped++;
        if(FailStop)throw new InvalidOperationException("mock stop IPC failure");
        if(!IgnoreStop){ResidualOwned=false;ActualMoving=false;Next.TrySetCanceled();}
    }
}

sealed class FakeFollow:IPartyFollowEngine
{
    public bool Ready{get;set;}=true;
    public bool ExternalBusy{get;set;}
    public bool Moving{get;set;}
    public int Finds,Moves,Stops;
    public TaskCompletionSource<List<Vector3>> Next=new();
    public List<Vector3> LastPath=[];
    public Task<List<Vector3>> Find(Vector3 start,Vector3 target,CancellationToken cancel)
    {Finds++;Next=new();return Next.Task;}
    public void Move(List<Vector3> path){LastPath=path;Moves++;Moving=true;}
    public void Stop(){Stops++;Moving=false;}
}
