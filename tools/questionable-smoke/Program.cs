using Fantasia;
using Dalamud.Game.ClientState.Conditions;
using System.Text.Json;
var api=Service.PluginInterface;
var nav=new FantasiaCurrentMove();
var wrapper=new FantasiaQuestionable(nav);
int n=0;
void Check(bool v){n++;if(!v)throw new Exception($"Check {n} failed: {wrapper.Status}");}
Check(FantasiaQuestionableProfile.QuestId(67326)=="1790");
Check(FantasiaQuestionableProfile.QuestId(123)==null);
using(var doc=JsonDocument.Parse(FantasiaQuestionableProfile.Patch))
{
    var root=doc.RootElement;
    Check(root.GetProperty("General").GetProperty("CombatModule").GetString()=="None");
    Check(root.GetProperty("General").GetProperty("DontSkipCutscenes").GetBoolean());
    Check(!root.GetProperty("Duties").GetProperty("RunInstancedContentWithAutoDuty").GetBoolean());
    Check(!root.GetProperty("SinglePlayerDuties").GetProperty("RunSoloInstancesWithBossMod").GetBoolean());
}
api.Offline=true;wrapper.Start(67326);Check(api.Starts==0);api.Offline=false;
Service.Condition[ConditionFlag.InCombat]=true;wrapper.Start(67326);Check(api.Starts==0);Service.Condition[ConditionFlag.InCombat]=false;
Service.Condition[ConditionFlag.BoundByDuty]=true;wrapper.Start(67326);Check(api.Starts==0);Service.Condition[ConditionFlag.BoundByDuty]=false;
Service.PluginInterface.InstalledPlugins.Add(new("BossModReborn",true));wrapper.Start(67326);Check(api.Starts==0);Service.PluginInterface.InstalledPlugins.Clear();
api.Running=true;wrapper.Start(67326);Check(api.Starts==0&&api.Stops==0);api.Running=false;
api.Known=false;wrapper.Start(67326);Check(api.Starts==0);api.Known=true;
api.ProfileOK=false;wrapper.Start(67326);Check(api.Starts==0&&api.Active=="HumanProfile");api.ProfileOK=true;
api.SessionOK=false;wrapper.Start(67326);Check(api.Starts==0&&api.Removes==1);api.SessionOK=true;
api.StartOK=false;wrapper.Start(67326);Check(api.Starts==1&&api.Active=="HumanProfile"&&!wrapper.Owned);api.StartOK=true;
nav.Busy=true;wrapper.Start(67326);Check(api.Starts==2&&wrapper.Owned&&api.Active.StartsWith("Fantasia Manual ")&&!nav.Busy);
Check(api.LastId=="1790"&&api.Running&&api.Patch==FantasiaQuestionableProfile.Patch);
wrapper.Start(67333);Check(api.Starts==2);
wrapper.Stop();Check(api.Stops==1&&!api.Running&&!wrapper.Owned&&api.Active=="HumanProfile"&&api.Names.SetEquals(["HumanProfile"]));
wrapper.Start(67326);api.Active="OtherProfile";wrapper.Update();Check(!api.Running&&api.Stops==2);
wrapper.Stop();Check(api.Active=="OtherProfile"&&!wrapper.Owned);
Console.WriteLine($"PASS {n}/{n} Questionable wrapper checks (mock IPC)");
