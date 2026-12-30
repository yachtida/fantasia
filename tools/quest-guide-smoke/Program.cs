using Fantasia;
int n=0;
void Check(bool v){n++;if(!v)throw new Exception($"Check {n} failed");}
var first=new QuestGuidePoint(1,2,new(5,6,7));
var second=new QuestGuidePoint(9,10,new(50,60,70));
var third=new QuestGuidePoint(9,10,new(55,66,77));
var end=new QuestGuidePoint(2,4,new(14,15,16));
QuestGuideCandidate[] candidates=[new(1,false,first),new(2,false,second),new(2,false,second),new(2,false,third),new(255,false,end)];
Check(FantasiaQuestGuideLogic.Select(1,candidates).SequenceEqual([first]));
Check(FantasiaQuestGuideLogic.Select(2,candidates).SequenceEqual([second,third]));
Check(FantasiaQuestGuideLogic.Select(255,candidates).SequenceEqual([end]));
Check(FantasiaQuestGuideLogic.Select(0,candidates).Count==0);
Check(FantasiaQuestGuideLogic.Select(3,candidates).Count==0);
Check(FantasiaQuestGuideLogic.Select(1,[new(1,true,first),new(2,false,second)]).Count==0);
Check(FantasiaQuestGuideLogic.Select(2,[new(2,true,second),new(2,false,third)]).SequenceEqual([third]));
Check(FantasiaQuestGuideLogic.Select(1,[new(1,false,new(0,2,default)),new(1,false,new(1,0,default)),new(1,false,new(1,2,new(float.NaN,0,0)))]).Count==0);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818065,67328)==67326);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818066,67334)==67333);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818096,67365)==67364);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818110,67437)==67410);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818328,70030)==69793);
Check(FantasiaQuestGuideLogic.CurrentQuest(2818065,99999)==99999);
Check(FantasiaQuestGuideLogic.CurrentQuest(123,67328)==67328);
Console.WriteLine($"PASS {n}/{n} objective selection checks");

Check(FantasiaQuestGuideLogic.NextSequence(1,[1u,255u,3u,2u])==2);
Check(FantasiaQuestGuideLogic.NextSequence(2,[1u,255u,2u])==255);
Check(FantasiaQuestGuideLogic.NextSequence(255,[1u,255u])==null);
Check(FantasiaQuestGuideLogic.QuestTextSheet(67355,"HeaVnz401_01819")=="quest/018/HeaVnz401_01819");
Check(FantasiaQuestGuideLogic.QuestTextSheet(67364,"HeaVnz410_01828")=="quest/018/HeaVnz410_01828");
Check(FantasiaQuestGuideLogic.QuestTextSheet(67364,"../x_01828")==null);
Check(FantasiaQuestGuideLogic.PreviewText("うろうろモーグリに報告")=="うろうろモーグリに報告");
Check(FantasiaQuestGuideLogic.PreviewText("を討伐").Contains("詳細は進行時"));
Console.WriteLine($"PASS {n}/{n} current and next quest objectives");

Check(FantasiaQuestGuideLogic.MatchesFlag(first,1,2,5,7));
Check(!FantasiaQuestGuideLogic.MatchesFlag(first,9,2,5,7));
Check(!FantasiaQuestGuideLogic.MatchesFlag(first,1,3,5,7));
Check(!FantasiaQuestGuideLogic.MatchesFlag(first,1,2,5,8));
int marks=0,moves=0;
Check(!FantasiaQuestGuideLogic.MarkAndMove(first,()=>{marks++;return false;},()=>moves++)&&marks==1&&moves==0);
Check(FantasiaQuestGuideLogic.MarkAndMove(first,()=>{marks++;return true;},()=>moves++)&&marks==2&&moves==1);
Check(!FantasiaQuestGuideLogic.MarkAndMove(new(0,2,default),()=>{marks++;return true;},()=>moves++)&&marks==2&&moves==1);
Console.WriteLine($"PASS {n}/{n} quest objectives and one-click navigation checks");

var npcPoint=new QuestGuidePoint(1,2,new(5,2,7),1012284);
var resolved=FantasiaQuestGuideLogic.ResolveNpc(npcPoint,[new(999,new(5,90,7)),new(1012284,new(9,18,9)),new(1012284,new(100,100,100))]);
Check(resolved.Position.Y==18&&resolved.NpcBaseId==1012284);
Check(FantasiaQuestGuideLogic.ResolveNpc(npcPoint,[new(999,new(5,50,7))])==npcPoint);
Check(FantasiaQuestGuideLogic.PickDestination([second,first,third],1,2,new(5,0,0))==first);
Check(FantasiaQuestGuideLogic.PickDestination([second,third],9,10,new(55,66,77))==third);
Check(FantasiaQuestGuideLogic.PickDestination([third,first],99,99,default)==third);
Console.WriteLine($"PASS {n}/{n} quest macro and exact NPC navigation checks");

var approx=new QuestGuidePoint(398,50,new(-122f,50f,-615f),1013635,false);
string stepJson="""{"QuestSequence":[{"Sequence":4,"TerritoryId":398,"Steps":[{"DataId":1013635,"Position":[-122.45,0.72,-615.81],"InteractionType":"SinglePlayerDuty"}]}]}""";
var exact=FantasiaQuestCoordinates.RefineJson(stepJson,4,approx);
Check(exact.PreciseElevation&&exact.NpcBaseId==1013635&&Math.Abs(exact.Position.Y-.72f)<.01f);
Check(FantasiaQuestCoordinates.RefineJson(stepJson,3,approx)==approx);
Check(FantasiaQuestCoordinates.RefineJson(stepJson,4,approx with{Territory=7})==(approx with{Territory=7}));
Check(FantasiaQuestCoordinates.RefineJson(stepJson,4,approx with{NpcBaseId=1010000})==(approx with{NpcBaseId=1010000}));
Check(FantasiaQuestCoordinates.RefineJson(stepJson,4,approx with{Position=new(50,50,50)})==(approx with{Position=new(50,50,50)}));
Check(FantasiaQuestCoordinates.RefineJson(stepJson.Replace("SinglePlayerDuty","Combat"),4,approx)==approx);
string two="""{"QuestSequence":[{"Sequence":4,"TerritoryId":398,"Steps":[{"DataId":1013635,"Position":[-122,0.72,-615],"InteractionType":"Interact"},{"DataId":1013635,"Position":[-121,10,-615],"InteractionType":"Interact"}]}]}""";
Check(FantasiaQuestCoordinates.RefineJson(two,4,approx)==approx);
Check(FantasiaQuestCoordinates.RefineJson("not json",4,approx)==approx);
Console.WriteLine($"PASS {n}/{n} objective selection, exact NPC, and external data matching checks");

var stacked=FantasiaQuestGuideLogic.ResolveNpc(npcPoint,[new(1012284,new(5,29,7)),new(1012284,new(6,2,7))]);
Check(stacked.Position.Y==2);
Console.WriteLine($"PASS {n}/{n} NPC floor selection checks");

var redCircle=new QuestGuidePoint(398,50,new(-122f,0,-615f),0,false,42f);
Check(redCircle.IsArea&&redCircle.Radius==42f);
Check(!new QuestGuidePoint(398,50,default,0,false,float.NaN).IsArea);
Check(FantasiaQuestCoordinates.RefineJson(stepJson,4,redCircle).IsArea);
Check(FantasiaQuestCoordinates.RefineJson(stepJson,3,redCircle).IsArea);
var localGate=new QuestGatewayCandidate(new(1,2,new(5,0,3),0,false),true,30,0);
var crystalGate=new QuestGatewayCandidate(new(9,10,new(2,0,2),0,false),false,10,200);
var farGate=crystalGate with{Distance=90};
Check(FantasiaQuestGuideLogic.PickGateway([localGate,crystalGate])==localGate);
Check(FantasiaQuestGuideLogic.PickGateway([farGate,crystalGate])==crystalGate);
Check(FantasiaQuestGuideLogic.PickGateway([crystalGate with{Distance=float.NaN}])==null);
Console.WriteLine($"PASS {n}/{n} area radius, verified NPC and gateway selection checks");

var tracking=new QuestAutoTracker();
Check(tracking.Observe(123,[0x10001,0x10002])==0); // do not select old quests at plugin load
Check(tracking.Observe(123,[0x10001,0x10002,0x10003])==0x10003);
Check(tracking.Observe(123,[0x10001,0x10002,0x10003])==0); // manual override/clear is untouched
Check(tracking.Observe(123,[0x10001,0x10002])==0); // completion doesn't choose a random old quest
Check(tracking.Observe(123,[0x10001,0x10002,0x10004,0x10005],0x10005)==0x10005);
Check(tracking.Observe(123,[0x10001,0x10002,0x10004,0x10005,0x10006,0x10007])==0); // ambiguous batch
Check(tracking.Observe(456,[0x10011])==0); // character change
Check(tracking.Observe(456,[0x10011,0x10012])==0x10012);
tracking.Reset();Check(tracking.Observe(456,[0x10011,0x10012])==0); // after turning setting back on
Console.WriteLine($"PASS {n}/{n} quest tracking, area radius, NPC and gateway selection checks");

Check(exact.AutoInteractBlocked); // scripted solo entry must remain manual
var objPoint=new QuestGuidePoint(10,50,new(4,0,7),EventObjectBaseId:2005536);
Check(objPoint.InteractionId==2005536&&objPoint.Valid);
Check(FantasiaQuestGuideLogic.ResolveNpc(objPoint,[new(2005536,new(4,1,7))]).Position.Y==1);
var objectStep=FantasiaQuestCoordinates.RefineJson("""{"QuestSequence":[{"Sequence":1,"TerritoryId":10,"Steps":[{"DataId":2005536,"Position":[4,0,7],"InteractionType":"Interact"}]}]}""",1,objPoint);
Check(objectStep.EventObjectBaseId==2005536&&objectStep.NpcBaseId==0&&!objectStep.AutoInteractBlocked);
var pos=new Vector3(4,0,7);
ArrivalObject candidate=new(2005536,true,true,pos);
bool NativeRange(int i)=>true;
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate],NativeRange)==0);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate with{Id=9}],NativeRange)==-1);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate with{CorrectKind=false}],NativeRange)==-1);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate with{Targetable=false}],NativeRange)==-1);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate with{Position=pos+new Vector3(0,8,0)}],NativeRange)==-1);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos+new Vector3(8,0,0),[candidate],_=>false)==-3);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate,candidate with{Position=pos+new Vector3(1,0,0)}],NativeRange)==-2);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate,candidate with{Position=pos+new Vector3(0,8,0)}],NativeRange)==0);
Check(FantasiaArrivalTarget.Pick(0,pos,pos,[candidate],NativeRange)==-1);
    // Regression: MTR can finish at 5.5y (ordinary NPC reach is >= 6y
    // before its margin). The old fixed 4.5y gate incorrectly timed out.
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos+new Vector3(5.5f,0,0),[candidate],NativeRange)==0);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos+new Vector3(5.5f,0,0),[candidate],_=>false)==-3);
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos+new Vector3(0,3,0),[candidate],NativeRange)==-3);
int rangeCalls=0;
Check(FantasiaArrivalTarget.Pick(2005536,pos,pos,[candidate,candidate],i=>{rangeCalls++;return true;})==-2&&rangeCalls==0);
// A unique current live placement can repair missing elevation; never pick a
// duplicate or an unverified position just because navigation found it.
var elevated=pos+new Vector3(0,15,0);
Check(FantasiaArrivalTarget.ConfirmsResolvedPoint(2005536,pos,elevated,[candidate with{Position=elevated}]));
Check(!FantasiaArrivalTarget.ConfirmsResolvedPoint(2005536,pos,elevated,[candidate,candidate with{Position=elevated}]));
Check(!FantasiaArrivalTarget.ConfirmsResolvedPoint(2005536,pos,elevated,[candidate with{Position=elevated,Targetable=false}]));
Check(!FantasiaArrivalTarget.ConfirmsResolvedPoint(2005536,pos,elevated,[candidate with{Position=elevated+new Vector3(9,0,0)}]));
Check(!FantasiaArrivalTarget.ConfirmsResolvedPoint(2005536,pos,elevated,[candidate]));
var arrival=new FantasiaArrivalInteraction();int attempts=0;
ArrivalInteractionResult Attempt(){attempts++;return new(ArrivalInteractionOutcome.Sent,"sent");}
arrival.Arm(Attempt);Check(arrival.Armed&&!arrival.Pending&&arrival.Tick(1000)==null&&attempts==0);
arrival.Arrived(1000);Check(arrival.Pending&&arrival.Tick(1199)==null);
Check(arrival.Tick(1200)?.Outcome==ArrivalInteractionOutcome.Sent&&attempts==1&&!arrival.Pending);
Check(arrival.Tick(1300)==null&&attempts==1);
arrival.Arm(Attempt);arrival.Arrived(2000);arrival.Cancel();Check(arrival.Tick(2300)==null&&attempts==1);
arrival.Arm(Attempt);arrival.Arrived(3000);Check(arrival.Tick(13000)?.Outcome==ArrivalInteractionOutcome.Stop&&attempts==1);
arrival.Arm(()=>new(ArrivalInteractionOutcome.Wait,"waiting"));arrival.Arrived(14000);Check(arrival.Tick(14200)?.Outcome==ArrivalInteractionOutcome.Wait&&arrival.Pending);
Check(arrival.Tick(24000)?.Message.Contains("waiting")==true&&!arrival.Pending);
arrival.Cancel();Check(!arrival.Pending);
var stable=new ArrivalGroundStability();
Check(!stable.Ready(0,false)&&!stable.Ready(100,true)&&!stable.Ready(399,true)&&stable.Ready(400,true));
Check(!stable.Ready(401,false)&&!stable.Ready(402,true)&&!stable.Ready(701,true)&&stable.Ready(702,true));
// Independently cross-checked factual Level/EObj and selected upstream step
// coordinates; fixtures are minimized records, not a bundled quest archive.
// Quest 67771 "ただいま警備強化中！" (397/211): two distinct survey points.
var wolf1=new QuestGuidePoint(397,211,new(334.802f,180.305f,442.239f),PreciseElevation:false,Radius:203);
var wolf2=new QuestGuidePoint(397,211,new(440.012f,160.916f,342.067f),PreciseElevation:false,Radius:203);
QuestGuidePoint[] wolfMarkers=[wolf1,wolf2];
const string wolvesSurvey="""{"QuestSequence":[{"Sequence":1,"TerritoryId":397,"Steps":[{"DataId":2006869,"Position":[334.7981,186.11426,442.22168],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,128]},{"DataId":2006870,"Position":[439.9939,165.45349,344.74695],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,64]}]}]}""";
byte[] Work(byte last)=>[0,0,0,0,0,last];
bool WolfObject(uint id)=>id is 2006869 or 2006870;
QuestSurveyResolution Wolf(QuestGuidePoint p,byte value)=>FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey,1,p,Work(value),WolfObject,wolfMarkers);
var firstSurvey=Wolf(wolf1,0);var secondSurvey=Wolf(wolf2,0);
Check(firstSurvey.State==QuestSurveyState.Pending&&firstSurvey.Point.EventObjectBaseId==2006869&&firstSurvey.Point.PreciseElevation&&firstSurvey.Point.Position.Y==186.11426f&&!firstSurvey.Point.IsArea&&firstSurvey.Point.AutoInteractBlocked);
Check(secondSurvey.State==QuestSurveyState.Pending&&secondSurvey.Point.EventObjectBaseId==2006870&&secondSurvey.Point.Position.X==439.9939f&&secondSurvey.Point.AutoInteractBlocked);
Check(Wolf(wolf1,128).State==QuestSurveyState.Completed&&!Wolf(wolf1,128).CanMove&&Wolf(wolf2,128).CanMove);
Check(Wolf(wolf2,64).State==QuestSurveyState.Completed&&!Wolf(wolf2,64).CanMove&&Wolf(wolf1,64).CanMove);
Check(!Wolf(wolf1,192).CanMove&&!Wolf(wolf2,192).CanMove);
var nextWolf=FantasiaQuestGuideLogic.PickDestination(wolfMarkers.Where(p=>Wolf(p,128).CanMove).ToArray(),397,211,wolf1.Position);
Check(nextWolf==wolf2); // even standing beside the completed site
Check(FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey,2,wolf1,Work(0),WolfObject,wolfMarkers).State==QuestSurveyState.None);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey,1,wolf1,Work(0),_=>false,wolfMarkers).State==QuestSurveyState.Unverified);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey,1,wolf1,null,WolfObject,wolfMarkers).State==QuestSurveyState.Unverified);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey.Replace("AfterInteraction","OverworldEnemies"),1,wolf1,Work(0),WolfObject,wolfMarkers).State==QuestSurveyState.None);
var nearSameFloor=wolf1 with{Position=wolf1.Position+new Vector3(.5f,0,0),Map=999};
Check(FantasiaQuestCoordinates.ResolveSurveyJson(wolvesSurvey,1,wolf1,Work(0),WolfObject,[wolf1,nearSameFloor,wolf2]).State==QuestSurveyState.Unverified);

// Quest 66764 "焼かれし者どもの浄化": 15-26y offsets, overlapping broad
// markers and two sites tied to one marker. Nibble flags distinguish progress.
var temper1=new QuestGuidePoint(146,23,new(-75.126f,-10.55f,-105.268f),PreciseElevation:false,Radius:203);
var temper2=new QuestGuidePoint(146,23,new(-175.726f,-2.574f,-146.808f),PreciseElevation:false,Radius:204);
QuestGuidePoint[] temperMarkers=[temper1,temper2,new(146,23,new(-160.083f,-2.961f,-50.128f),PreciseElevation:false,Radius:202),new(146,23,new(-36.578f,-7.079f,-2.388f),PreciseElevation:false,Radius:204)];
const string temperedSurvey="""{"QuestSequence":[{"Sequence":1,"TerritoryId":146,"Steps":[{"DataId":2003167,"Position":[-88.06805,-2.7869687,-96.64889],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":4}]},{"DataId":2003169,"Position":[-191.18036,3.6774292,-162.00513],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":1}]},{"DataId":2003168,"Position":[-155.44366,3.8604736,-132.21948],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":2}]}]}]}""";
QuestSurveyResolution Temper(QuestGuidePoint p,byte value)=>FantasiaQuestCoordinates.ResolveSurveyJson(temperedSurvey,1,p,Work(value),id=>id is 2003167 or 2003168 or 2003169,temperMarkers);
Check(Temper(temper1,0).Point.EventObjectBaseId==2003167); // >10y
Check(Temper(temper1,64).State==QuestSurveyState.Completed);
Check(Temper(temper2,0).State==QuestSurveyState.Pending&&Temper(temper2,0).Point.EventObjectBaseId==2003169&&Temper(temper2,0).Point.AutoInteractBlocked); // two verified pending distinct sites, authored order
Check(Temper(temper2,16).State==QuestSurveyState.Pending&&Temper(temper2,16).Point.EventObjectBaseId==2003168&&Temper(temper2,16).Point.AutoInteractBlocked);
Check(Temper(temper2,48).State==QuestSurveyState.Completed);
// Quest 66754 "灰燼を成す者": exact single-step event object, no mask.
var singleSurvey=new QuestGuidePoint(146,23,new(-268.526f,4.757f,-77.143f),EventObjectBaseId:2002931);
const string singleJson="""{"QuestSequence":[{"Sequence":1,"TerritoryId":146,"Steps":[{"DataId":2002931,"Position":[-268.54352,4.7455444,-77.16492],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction"}]}]}""";
var singleResolved=FantasiaQuestCoordinates.ResolveSurveyJson(singleJson,1,singleSurvey,Work(0),i=>i==2002931);
Check(singleResolved.State==QuestSurveyState.Pending&&singleResolved.Point.AutoInteractBlocked);
const string multiSurvey="""{"QuestSequence":[{"Sequence":1,"TerritoryId":146,"Steps":[{"DataId":2002931,"Position":[-268.54,4.74,-77.16],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction"},{"InteractionType":"WalkTo"}]}]}""";
var multiDirect=FantasiaQuestCoordinates.ResolveSurveyJson(multiSurvey,1,singleSurvey,Work(0),i=>i==2002931);
Check(multiDirect.State==QuestSurveyState.Pending&&multiDirect.Point.AutoInteractBlocked);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(multiSurvey,1,singleSurvey with{EventObjectBaseId=0,PreciseElevation=false,Radius=50},Work(0),i=>i==2002931).State==QuestSurveyState.Unverified);
// Live report "償うべきは" 67773: source and game sheet confirm an
// NPC 62.44y from the red Level center. ENpcBase links it to this quest.
var honoroitCircle=new QuestGuidePoint(397,211,new(473.749f,219.58f,810.344f),PreciseElevation:false,Radius:205);
const string honoroitJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"Interact"}]}]}""";
QuestSurveyResolution Honoroit(Func<uint,QuestGoalObject> identity,IReadOnlyList<QuestGuidePoint>? markers=null)=>
    FantasiaQuestCoordinates.ResolveSurveyJson(honoroitJson,2,honoroitCircle,Work(0),identity,markers);
QuestGoalObject HonoroitNpc(uint id)=>id==1016581?QuestGoalObject.Npc:QuestGoalObject.Unknown;
var honoroit=Honoroit(HonoroitNpc);
Check(honoroit.State==QuestSurveyState.Pending&&honoroit.Point.PreciseElevation&&!honoroit.Point.IsArea&&honoroit.Point.Radius==0&&honoroit.Point.NpcBaseId==1016581&&honoroit.Point.EventObjectBaseId==0&&honoroit.Point.Position.Y==223.92603f);
Check(Honoroit(_=>QuestGoalObject.Unknown).State==QuestSurveyState.Unverified);
Check(Honoroit(HonoroitNpc,[honoroitCircle,honoroitCircle with{Map=333}]).State==QuestSurveyState.Unverified);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(honoroitJson,1,honoroitCircle,Work(0),HonoroitNpc).State==QuestSurveyState.None);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(honoroitJson,2,honoroitCircle,null,HonoroitNpc).State==QuestSurveyState.Unverified);
Check(!FantasiaQuestCoordinates.ResolveSurveyJson(honoroitJson,2,honoroitCircle,Work(0),HonoroitNpc).Point.AutoInteractBlocked);
// A concrete ID marker for the NPC supersedes a neighboring red area.
var honoroitExact=honoroit.Point;
Check(Honoroit(HonoroitNpc,[honoroitCircle,honoroitExact]).State==QuestSurveyState.None);

// 66856 人造硝石強奪犯を追え seq5, actual Level4629006.
// A sole authored WalkTo is a precise story trigger location, no object ID.
var walkCircle=new QuestGuidePoint(180,30,new(18.4517f,8.44693f,-194.786f),PreciseElevation:false,Radius:203);
const string walkJson="""{"QuestSequence":[{"Sequence":5,"TerritoryId":180,"Steps":[{"Position":[19.274828,16.260347,-199.21056],"InteractionType":"WalkTo"}]}]}""";
var walk=FantasiaQuestCoordinates.ResolveSurveyJson(walkJson,5,walkCircle,Work(0),_=>QuestGoalObject.Unknown);
Check(walk.State==QuestSurveyState.Pending&&walk.Point.InteractionId==0&&walk.Point.PreciseElevation&&walk.Point.Position.Y==16.260347f&&walk.Point.AutoInteractBlocked);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(walkJson.Replace("WalkTo","WaitForManualProgress"),5,walkCircle,Work(0),_=>QuestGoalObject.Unknown).State==QuestSurveyState.None);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(walkJson.Replace("\"WalkTo\"","\"Combat\",\"EnemySpawnType\":\"OverworldEnemies\""),5,walkCircle,Work(0),_=>QuestGoalObject.Unknown).State==QuestSurveyState.None);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(walkJson.Replace("\"WalkTo\"","\"Combat\",\"EnemySpawnType\":\"AutoOnEnterArea\""),5,walkCircle,Work(0),_=>QuestGoalObject.Unknown).State==QuestSurveyState.Pending);
const string transitJson="""{"QuestSequence":[{"Sequence":5,"TerritoryId":180,"Steps":[{"Position":[19.274828,16.260347,-199.21056],"InteractionType":"WalkTo","TargetTerritoryId":181}]}]}""";
Check(FantasiaQuestCoordinates.ResolveSurveyJson(transitJson,5,walkCircle,Work(0),_=>QuestGoalObject.Unknown).State==QuestSurveyState.Unverified);

// 66280 シルフ族と蛮神ラムウ: exact lookout position; action stays manual.
var lookoutCircle=new QuestGuidePoint(152,5,new(190.541f,-2.6767f,187.766f),PreciseElevation:false,Radius:202);
const string lookoutJson="""{"QuestSequence":[{"Sequence":1,"TerritoryId":152,"Steps":[{"Position":[190.6642,8.673417,187.67012],"InteractionType":"Emote","Emote":"lookout"}]}]}""";
var lookout=FantasiaQuestCoordinates.ResolveSurveyJson(lookoutJson,1,lookoutCircle,Work(0),_=>QuestGoalObject.Unknown);
Check(lookout.State==QuestSurveyState.Pending&&lookout.Point.AutoInteractBlocked&&lookout.Point.InteractionId==0&&lookout.Point.Position.Y==8.673417f);

// 67033 風のごとく: verified NPC for /say, never auto-interact/chat.
var sayCircle=new QuestGuidePoint(154,7,new(241.713f,-30.2672f,359.957f),PreciseElevation:false,Radius:203);
const string sayJson="""{"QuestSequence":[{"Sequence":1,"TerritoryId":154,"Steps":[{"DataId":1009633,"Position":[254.77979,-20.989405,351.76624],"InteractionType":"Say"}]}]}""";
var say=FantasiaQuestCoordinates.ResolveSurveyJson(sayJson,1,sayCircle,Work(0),id=>id==1009633?QuestGoalObject.Npc:QuestGoalObject.Unknown);
Check(say.State==QuestSurveyState.Pending&&say.Point.NpcBaseId==1009633&&say.Point.AutoInteractBlocked);

// 68307 臆病な羊の捕獲: Snipe EObj; move only.
var snipeCircle=new QuestGuidePoint(622,372,new(-91.0612f,24.008f,-176.515f),PreciseElevation:false,Radius:204);
const string snipeJson="""{"QuestSequence":[{"Sequence":1,"TerritoryId":622,"Steps":[{"DataId":2008318,"Position":[-83.48212,33.21875,-210.22363],"InteractionType":"Snipe"}]}]}""";
var snipe=FantasiaQuestCoordinates.ResolveSurveyJson(snipeJson,1,snipeCircle,Work(0),id=>id==2008318?QuestGoalObject.EventObject:QuestGoalObject.Unknown);
Check(snipe.State==QuestSurveyState.Pending&&snipe.Point.EventObjectBaseId==2008318&&snipe.Point.AutoInteractBlocked);

// 66323 怨念岩の謎: even a concrete EObj Level marker must not be
// auto-interacted when the authored objective is a position-only item use.
var groundItemMarker=new QuestGuidePoint(154,7,new(-222.713f,-65.8987f,396.869f),EventObjectBaseId:2001983);
const string groundUse="""{"QuestSequence":[{"Sequence":1,"TerritoryId":154,"Steps":[{"Position":[-222.67735,-66.345436,396.86935],"InteractionType":"UseItem","ItemId":2000616,"GroundTarget":true}]}]}""";
var groundGoal=FantasiaQuestCoordinates.ResolveSurveyJson(groundUse,1,groundItemMarker,Work(0),_=>QuestGoalObject.Unknown);
Check(groundGoal.State==QuestSurveyState.Pending&&groundGoal.Point.InteractionId==0&&groundGoal.Point.AutoInteractBlocked);

// Required flags are exact-nibble OR across the six slots; completion
// flags are bitwise AND by default, including explicit Exact zero.
const string conditionJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"Interact","RequiredQuestVariables":[null,[{"Low":2}],null,null,[{"High":3}],null],"CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":0,"Mode":"Exact"}]}]}]}""";
QuestSurveyResolution Condition(byte[] values)=>FantasiaQuestCoordinates.ResolveSurveyJson(conditionJson,2,honoroitCircle,values,HonoroitNpc);
Check(Condition([0,2,0,0,0,16]).State==QuestSurveyState.Pending);
Check(Condition([0,0,0,0,48,16]).State==QuestSurveyState.Pending);
Check(Condition([0,3,0,0,16,16]).State==QuestSurveyState.Inactive&&!Condition([0,3,0,0,16,16]).CanMove);
Check(Condition([0,2,0,0,0,0]).State==QuestSurveyState.Completed);
Check(FantasiaQuestCoordinates.ResolveSurveyJson(conditionJson.Replace("Exact","Unknown"),2,honoroitCircle,Work(0),HonoroitNpc).State==QuestSurveyState.Unverified);
const string mixedJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"Interact"},{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"UseItem"}]}]}""";
var mixed=FantasiaQuestCoordinates.ResolveSurveyJson(mixedJson,2,honoroitExact,Work(0),HonoroitNpc);
Check(mixed.State is QuestSurveyState.Unverified or QuestSurveyState.Pending&&mixed.Point.AutoInteractBlocked);
const string neverGuess="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"Interact","SkipConditions":{"StepIf":{"InTerritory":[397]}}}]}]}""";
Check(FantasiaQuestCoordinates.ResolveSurveyJson(neverGuess,2,honoroitCircle,Work(0),HonoroitNpc).State==QuestSurveyState.Unverified);
// Work in Progress (67120) seq2: overlapping 204y circles with true
// quest-specific EObjs. Third is 34.6y from its own marker.
QuestGuidePoint[] workMarkers=[new(397,211,new(453.698f,218.263f,803.694f),PreciseElevation:false,Radius:204),
    new(397,211,new(541.659f,221.019f,756.313f),PreciseElevation:false,Radius:204),
    new(397,211,new(455.845f,204.556f,703.299f),PreciseElevation:false,Radius:204)];
const string workSurvey="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"DataId":2005403,"Position":[430.5067,225.0027,800.9321],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,128]},{"DataId":2005404,"Position":[552.39185,228.3512,725.9784],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,64]},{"DataId":2005405,"Position":[421.59143,212.69543,708.1559],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","CompletionQuestVariablesFlags":[null,null,null,null,null,32]}]}]}""";
QuestSurveyResolution WorkSite(int i,byte bits)=>FantasiaQuestCoordinates.ResolveSurveyJson(workSurvey,2,workMarkers[i],Work(bits),id=>id is 2005403 or 2005404 or 2005405,workMarkers);
Check(WorkSite(0,0).Point.EventObjectBaseId==2005403&&WorkSite(1,0).Point.EventObjectBaseId==2005404&&WorkSite(2,0).Point.EventObjectBaseId==2005405);
Check(!WorkSite(0,192).CanMove&&!WorkSite(1,192).CanMove&&WorkSite(2,192).CanMove);
Check(FantasiaQuestGuideLogic.PickDestination(workMarkers.Where((p,i)=>WorkSite(i,192).CanMove).ToArray(),397,211,workMarkers[0].Position)==workMarkers[2]);

// Alisaie's Stones (68017) seq2: the same actual Level marker is repeated
// for two distinct quest-specific EObjs, both 59y away. Both require item
// use before combat, which Fantasia must never perform.
var stonesCircle=new QuestGuidePoint(613,371,new(197.242f,-1.49283f,-683.212f),PreciseElevation:false,Radius:105);
const string stonesJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":613,"Steps":[{"DataId":2007912,"Position":[138.10938,0.9613037,-688.1666],"InteractionType":"Combat","EnemySpawnType":"AfterItemUse","ItemId":2002093,"CompletionQuestVariablesFlags":[null,null,null,null,null,128]},{"DataId":2007913,"Position":[256.21423,-0.015319824,-673.4874],"InteractionType":"Combat","EnemySpawnType":"AfterItemUse","ItemId":2002093,"CompletionQuestVariablesFlags":[null,null,null,null,null,64]}]}]}""";
QuestSurveyResolution Stones(byte bits)=>FantasiaQuestCoordinates.ResolveSurveyJson(stonesJson,2,stonesCircle,Work(bits),id=>id is 2007912 or 2007913,[stonesCircle,stonesCircle]);
Check(Stones(0).State==QuestSurveyState.Pending&&Stones(0).Point.EventObjectBaseId==2007912&&Stones(0).Point.AutoInteractBlocked);
Check(Stones(128).State==QuestSurveyState.Pending&&Stones(128).Point.EventObjectBaseId==2007913&&Stones(128).Point.AutoInteractBlocked);
Check(Stones(64).Point.EventObjectBaseId==2007912&&!Stones(192).CanMove);

// Reconnaissance Lost (67123) seq4: authored automatic encounter trigger
// (not combat automation); direct 3D point, 33.86y from red center.
var reconCircle=new QuestGuidePoint(397,211,new(100.181f,107.976f,124.364f),PreciseElevation:false,Radius:204);
const string reconJson="""{"QuestSequence":[{"Sequence":4,"TerritoryId":397,"Steps":[{"Position":[81.99244,117.19824,152.92575],"InteractionType":"Combat","EnemySpawnType":"AutoOnEnterArea"}]}]}""";
var recon=FantasiaQuestCoordinates.ResolveSurveyJson(reconJson,4,reconCircle,Work(0),_=>QuestGoalObject.Unknown);
Check(recon.State==QuestSurveyState.Pending&&recon.Point.InteractionId==0&&recon.Point.AutoInteractBlocked&&recon.Point.Position.Y==117.19824f);

// Direct EXD ID is trustworthy even when an earlier/later helper step
// has no flags. Mixed manual/ordinary actions at one location remain manual.
const string directJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":397,"Steps":[{"Position":[400,220,800],"InteractionType":"WalkTo"},{"DataId":1016581,"Position":[477.37842,223.92603,872.6787],"InteractionType":"Interact"}]}]}""";
var direct=FantasiaQuestCoordinates.ResolveSurveyJson(directJson,2,honoroitExact,Work(0),HonoroitNpc);
Check(direct.State==QuestSurveyState.Pending&&!direct.Point.AutoInteractBlocked&&direct.Point.NpcBaseId==1016581);
// The macro/native selection must rank the resolved destination rather
// than the circle's center, then return the original for fresh validation.
Check(FantasiaQuestCoordinates.PickOriginalDestination(workMarkers,[WorkSite(0,0),WorkSite(1,0),WorkSite(2,0)],397,211,new(490,220,740))==workMarkers[1]);
Check(FantasiaQuestCoordinates.PickOriginalDestination(workMarkers,[WorkSite(0,192),WorkSite(1,192),WorkSite(2,192)],397,211,new(490,220,740))==workMarkers[2]);
// RequiredQuestVariables in the actual 66764 daily quest select valid
// sites for the current low-nibble branch, not every authored alternative.
const string actualDaily="""{"QuestSequence":[{"Sequence":1,"TerritoryId":146,"Steps":[{"DataId":2003167,"Position":[-88.06805,-2.7869687,-96.64889],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","RequiredQuestVariables":[null,null,null,null,[{"Low":2},{"Low":5}],null],"CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":4}]},{"DataId":2003166,"Position":[-69.44385,-1.3275757,-106.49274],"InteractionType":"Combat","EnemySpawnType":"AfterInteraction","RequiredQuestVariables":[null,null,null,null,[{"Low":1}],null],"CompletionQuestVariablesFlags":[null,null,null,null,null,{"High":8}]}]}]}""";
QuestSurveyResolution Daily(byte branch,byte done)=>FantasiaQuestCoordinates.ResolveSurveyJson(actualDaily,1,temper1,[0,0,0,0,branch,done],id=>id is 2003166 or 2003167,temperMarkers);
Check(Daily(2,0).Point.EventObjectBaseId==2003167&&Daily(1,0).Point.EventObjectBaseId==2003166);
Check(Daily(3,0).State==QuestSurveyState.Inactive&&!Daily(3,0).CanMove);
Check(!Daily(2,64).CanMove);
// 68009 A Good Samurai Is Hard to Find: targetless item use, no
// GroundTarget field, but a real red circle and authored use location.
var samuraiCircle=new QuestGuidePoint(628,370,new(132.375f,14.6454f,92.327f),PreciseElevation:false,Radius:103);
const string samuraiJson="""{"QuestSequence":[{"Sequence":2,"TerritoryId":628,"Steps":[{"Position":[142.47339,14.77572,90.4707],"InteractionType":"UseItem","ItemId":2002099}]}]}""";
var samurai=FantasiaQuestCoordinates.ResolveSurveyJson(samuraiJson,2,samuraiCircle,Work(0),_=>QuestGoalObject.Unknown);
Check(samurai.State==QuestSurveyState.Pending&&samurai.Point.InteractionId==0&&samurai.Point.AutoInteractBlocked);
Console.WriteLine($"PASS {n}/{n} quest, wind object identity, and single arrival interaction rules");
