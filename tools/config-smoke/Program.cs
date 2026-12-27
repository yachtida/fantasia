using Fantasia;
using System.Text.Json;
int n=0;
void Check(bool ok){n++;if(!ok)throw new Exception($"settings check {n} failed");}
var directory=Path.Combine(Path.GetTempPath(),"fantasia-config-"+Guid.NewGuid());
Directory.CreateDirectory(directory);
try
{
    var path=Path.Combine(directory,"fantasia-options.json");
    var initial=FantasiaConfigStore.Load(path);
    Check(initial.NativeExclusiveBumpers);
    Check(initial.FinderLoadingMemo&&initial.FinderEntrySeconds==15);
    Check(initial.Navigation&&initial.Hints&&!initial.AutoTeleport&&initial.FinderMemoLines==5);
    var set=new FantasiaOptions {Navigation=false,Hints=false,ShowGlobalHints=false,ShowMechanicHints=false,FollowDutyGuide=false,FinderGuide=false,FinderLoadingMemo=false,FinderEntrySeconds=30,
        NavigationWindowOpen=true,NativeExclusiveBumpers=false,SelectedQuestId=67355,NotificationSize=40,NotificationWarningColor=0xFF1122FF,NotificationRaidwideColor=0xFF880033,NotificationNormalColor=0xFF123456,NotificationBackground=71,HintX=11,HintY=12,GuideX=22,GuideY=23,FinderX=34,FinderY=35,FinderBackground=44,GuideBackground=55,FinderMemoLines=7,GuideMemoLines=10,
        PreferRealm=false,AutoSprint=false,AutoTeleport=true,TeleportMaxGil=554,AutoFly=false,AutoMount=false,AutoDismount=true,ContinueInCombat=false,ArrivalSound=false,ArrivalVolume=70,Volume=18,
        Greetings=true,Start="こんにちは！",End="またね！",StartDelay=6,EndDelay=8,Icons=false,Sound=true,Gear=false};
    FantasiaConfigStore.Save(path,set);
    using(var json=JsonDocument.Parse(File.ReadAllText(path)))
    {
        Check(json.RootElement.GetProperty("AutoTeleport").GetBoolean());
        Check(!json.RootElement.GetProperty("Navigation").GetBoolean());
        Check(json.RootElement.GetProperty("Start").GetString()=="こんにちは！");
    }
    var reloaded=FantasiaConfigStore.Load(path);
    // Compare every actual persisted field, including default-true flags set false.
    foreach(var field in typeof(FantasiaOptions).GetFields())Check(Equals(field.GetValue(set),field.GetValue(reloaded)));
    reloaded.TeleportMaxGil=999;FantasiaConfigStore.Save(path,reloaded);
    Check(FantasiaConfigStore.Load(path).TeleportMaxGil==999&&!File.Exists(path+".tmp"));
    // Old files had {}. Keep defaults; legacy controller or future unknown fields must be ignored.
    File.WriteAllText(path,"{}");Check(FantasiaConfigStore.Load(path).Navigation&&!FantasiaConfigStore.Load(path).AutoTeleport);
    File.WriteAllText(path,"{\"Controller\":true,\"AutoTeleport\":true,\"Start\":null,\"UnknownFuture\":7}");
    var legacy=FantasiaConfigStore.Load(path);Check(legacy.AutoTeleport&&legacy.Navigation&&legacy.Start=="よろしくお願いします！");
    File.WriteAllText(path,"{broken");
    bool failed=false;try{FantasiaConfigStore.Load(path);}catch(JsonException){failed=true;}
    Check(failed&&File.ReadAllText(path)=="{broken");
}
finally{Directory.Delete(directory,true);}
Console.WriteLine($"PASS {n}/{n} settings persistence and migration checks");
