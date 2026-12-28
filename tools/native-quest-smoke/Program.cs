using Fantasia;
int n=0;void C(bool yes){n++;if(!yes)throw new Exception("Native quest check "+n);}
C(NativeQuestModel.PageCount(0)==1);C(NativeQuestModel.PageCount(9)==1);C(NativeQuestModel.PageCount(11)==2);C(NativeQuestModel.PageCount(30)==3);
C(NativeQuestModel.ClampPage(-1,6)==0);C(NativeQuestModel.ClampPage(8,14)==1);C(NativeQuestModel.ClampPage(5,0)==0);
var row=new NativeQuestCard(67355,2,"クエスト","説明","次","座標",true,false);
C(NativeQuestModel.SameStage(row,67355,2,true));C(!NativeQuestModel.SameStage(row,67355,3,true));C(!NativeQuestModel.SameStage(row,67356,2,true));C(!NativeQuestModel.SameStage(row,67355,2,false));
C(NativeQuestModel.Compact("あいうえお",4)=="あいう…");C(NativeQuestModel.Compact("a\nb",20)=="a b");C(NativeQuestModel.Compact("a🙂bc",3)=="a…");
C(NativeQuestModel.SameCurrent(400,400,10,10,false));C(!NativeQuestModel.SameCurrent(400,401,10,10,false));C(!NativeQuestModel.SameCurrent(400,400,10,11,false));C(!NativeQuestModel.SameCurrent(400,400,10,10,true));
var buttons=NativeQuestModel.QuestButtons(true,true,true,true);
C(buttons.Count==4&&buttons[0].Label=="追跡解除"&&buttons.Any(x=>x.Action==NativeNavAction.Start));
buttons=NativeQuestModel.QuestButtons(false,false,false,false);
C(buttons.Count==2&&buttons.All(x=>!x.Enabled)&&buttons.All(x=>x.Action!=NativeNavAction.Track));

C(NativeQuestModel.PageLabel(0,23)=="1 / 3");
C(NativeQuestModel.PageLabel(1,23)=="2 / 3");
C(NativeQuestModel.PageLabel(2,23)=="3 / 3");
C(NativeQuestModel.PageLabel(23,23)=="3 / 3");
C(NativeQuestModel.PageLabel(0,0)=="0 / 0");
NativeNavItem Item(uint id,string title="")=>new(NativeNavKind.Quest,id,0,null,true,title,"","","",[]);
var oldList=Enumerable.Range(1,23).Select(i=>Item((uint)i)).ToList();
var newList=NativeQuestModel.StableCards(oldList,oldList.AsEnumerable().Reverse().Select(x=>x with {Title="new"}).Append(Item(12)).Append(Item(24)));
C(newList.Select(x=>x.Id).SequenceEqual(Enumerable.Range(1,24).Select(x=>(uint)x)));
C(newList.All(x=>x.Id==24||x.Title=="new"));
C(newList.Skip(10).Take(10).Select(x=>x.Id).SequenceEqual(Enumerable.Range(11,10).Select(x=>(uint)x)));
C(NativeQuestModel.StableCards(newList,newList.Where(x=>x.Id!=2)).Count==23);
// Job-quest offers come from the current native Scenario Guide's 16-bit IDs.
C(NativeQuestModel.OfferedJobQuestIds([0,123,123,456],id=>id!=0x101c8u).SequenceEqual(new uint[]{0x1007bu}));
C(NativeQuestModel.OfferedJobQuestIds([0,0],_=>true).Count()==0);
C(NativeQuestModel.JobQuestLevel(62,24,24,63,true,0,false)==null);
C(NativeQuestModel.JobQuestLevel(63,24,24,63,true,0,false)==63);
C(NativeQuestModel.JobQuestLevel(70,25,24,63,true,0,false)==null);
C(NativeQuestModel.JobQuestLevel(70,24,0,65,false,63,true)==63);
C(NativeQuestModel.JobQuestLevel(65,24,0,65,true,63,true)==63);
C(NativeQuestModel.JobQuestAvailable(false,false,false,true,true,63));
C(!NativeQuestModel.JobQuestAvailable(true,false,false,true,true,63));
C(!NativeQuestModel.JobQuestAvailable(false,true,false,true,true,63));
C(!NativeQuestModel.JobQuestAvailable(false,false,true,true,true,63));
C(!NativeQuestModel.JobQuestAvailable(false,false,false,false,true,63));
C(!NativeQuestModel.JobQuestAvailable(false,false,false,true,false,63));
C(!NativeQuestModel.JobQuestAvailable(false,false,false,true,true,null));
var acceptedQuest=Item(9) with {Quest=new NativeQuestCard(9,2,"追跡","目的","","",true,true)};
var jobOffer=new NativeNavItem(NativeNavKind.Quest,100,0,new NativeQuestCard(100,0,"ジョブクエスト","受注可","","",true,false),false,"受注可","","","",NativeQuestModel.QuestButtons(false,false,true,false));
var questList=NativeQuestModel.QuestCards(oldList,oldList.Where(x=>x.Id!=9).Append(acceptedQuest).Append(jobOffer));
C(questList[0].Id==9&&questList[1].Id==100); // visible on page 1 even when 23 accepted
C(questList[1].Buttons.All(x=>x.Action is NativeNavAction.Mark or NativeNavAction.Move));
C(NativeQuestModel.QuestHeader(23,1).Contains("ジョブ受注可 1件"));
C(NativeQuestModel.QuestHeader(23,0)=="進行中クエスト 23件");
var nowAccepted=jobOffer with {Accepted=true,Quest=jobOffer.Quest! with {Sequence=1}};
C(NativeQuestModel.SameItem(jobOffer,nowAccepted));
var afterAccept=NativeQuestModel.QuestCards(questList,questList.Where(x=>x.Id!=100).Append(nowAccepted));
C(afterAccept.Count(x=>x.Id==100)==1&&afterAccept.Single(x=>x.Id==100).Accepted);
C(NativeQuestModel.QuestCards(questList,questList.Where(x=>x.Id!=100)).All(x=>x.Id!=100));
C(NativeQuestModel.StepTab(NativeNavTab.Quests,-1)==NativeNavTab.Bookmarks);
C(NativeQuestModel.StepTab(NativeNavTab.Duties,1)==NativeNavTab.Bookmarks);
C(NativeQuestModel.StepTab(NativeNavTab.Bookmarks,1)==NativeNavTab.Quests);
NativeShoulderInput shoulders=default;
C(shoulders.Update(false,false,true)==0);
C(shoulders.Update(true,false,true)==0);
C(shoulders.Update(true,false,false)==0);
C(shoulders.Update(true,false,true)==1);
C(shoulders.Update(true,false,true)==0);
C(shoulders.Update(true,false,false)==0);
C(shoulders.Update(true,true,false)==-1);
C(shoulders.Update(true,true,true)==0);
C(shoulders.Update(false,true,false)==0);
C(shoulders.Update(true,true,false)==0);
NativeFocusPosition[] nodes=[new(1,0,0),new(2,90,0),new(3,0,30),new(4,130,55)];
C(NativeQuestModel.FocusNeighbor(nodes,1,1,0)==2);
C(NativeQuestModel.FocusNeighbor(nodes,1,0,1)==3);
C(NativeQuestModel.FocusNeighbor(nodes,3,1,0)==2);
C(NativeQuestModel.FocusNeighbor(nodes,3,0,-1)==1);
C(NativeQuestModel.PreferredAction(NativeQuestModel.QuestButtons(true,false,true,false))==2);
C(NativeQuestModel.PreferredAction(NativeQuestModel.QuestButtons(true,false,false,false))==0);
C(NativeQuestModel.PreferredAction(NativeQuestModel.QuestButtons(false,false,false,false))==-1);
C(NativeQuestModel.PreferredAction([new(NativeNavAction.Map,"地図",true)])==0);
C(NativeQuestModel.PreferredAction([])==-1);
C(NativeQuestModel.RowIconSize<25);
NativeBumperCaptureState capture=default;
const ushort L=NativeBumperCaptureState.Left,R=NativeBumperCaptureState.Right,T=NativeBumperCaptureState.Triggers,A=0x20;
C(capture.Sample(false,R,R)==new NativeBumperSample(0,0));
C(capture.Sample(true,R,0)==new NativeBumperSample(0,0)); // entered focus holding RB
C(capture.Sample(true,0,0)==new NativeBumperSample(0,0));
C(capture.Sample(true,(ushort)(R|A),R)==new NativeBumperSample(R,1));
C(capture.Sample(true,R,R)==new NativeBumperSample(R,0)); // repeated press bit, still one tab
C(capture.Sample(false,R,0)==new NativeBumperSample(R,0)); // captured press survives focus loss to release
C(capture.Sample(false,0,0)==new NativeBumperSample(R,0)); // release suppressed
C(capture.Sample(false,R,R)==new NativeBumperSample(0,0)); // new press outside unaffected
C(capture.Sample(false,0,0)==new NativeBumperSample(0,0));
C(capture.Sample(true,(ushort)(L|T),L)==new NativeBumperSample(0,0)); // triggers bypass
C(capture.Sample(true,0,0)==new NativeBumperSample(0,0));
C(capture.Sample(true,L,L)==new NativeBumperSample(L,-1));
C(capture.Sample(true,0,0)==new NativeBumperSample(L,0));
C(capture.Sample(true,(ushort)(L|R),(ushort)(L|R))==new NativeBumperSample((ushort)(L|R),0));
C(NativeBumperCaptureState.Filter((ushort)(R|A),R)==A);
C(NativeBumperCaptureState.Filter((ushort)(L|R|A|T),ushort.MaxValue)==(A|T));
C(NativeBumperCaptureState.Filter(ushort.MaxValue,0)==ushort.MaxValue);
// Memo context lifecycle and text pagination without truncation.
C(NativeQuestModel.ListFocusNavIndex(0,0,9)==10);
C(NativeQuestModel.ListFocusNavIndex(0,5,9)==15);
C(NativeQuestModel.ListFocusNavIndex(1,12,23)==12);
C(NativeQuestModel.ListFocusNavIndex(2,99,23)==12);
C(NativeQuestModel.ListFocusNavIndex(1,0,23)==10);
C(NativeQuestModel.ListFocusNavIndex(0,0,0)==0);
NativeRightTriggerState zr=default;
const ushort ZR=NativeRightTriggerState.ZR,ZL=NativeRightTriggerState.ZL;
C(zr.Sample(false,ZR,ZR)==new NativeRightTriggerSample(0,false));
C(zr.Sample(true,ZR,0)==new NativeRightTriggerSample(0,false)); // enter while held
C(zr.Sample(true,0,0)==new NativeRightTriggerSample(0,false));
C(zr.Sample(true,ZR,ZR)==new NativeRightTriggerSample(ZR,true));
C(zr.Sample(true,ZR,ZR)==new NativeRightTriggerSample(ZR,false)); // held/repeated press
C(zr.Sample(false,ZR,0)==new NativeRightTriggerSample(ZR,false)); // focus loss
C(zr.Sample(true,ZR,0)==new NativeRightTriggerSample(ZR,false)); // memo takes focus
C(zr.Sample(true,0,0)==new NativeRightTriggerSample(ZR,false)); // consume release
C(zr.Sample(true,ZR,ZR)==new NativeRightTriggerSample(ZR,true)); // close on new press
C(zr.Sample(true,0,0)==new NativeRightTriggerSample(ZR,false));
C(zr.Sample(true,(ushort)(ZL|ZR),ZR)==new NativeRightTriggerSample(0,false)); // preserve combination
C(zr.Sample(true,ZR,0)==new NativeRightTriggerSample(0,false));
C(zr.Sample(false,0,0)==new NativeRightTriggerSample(0,false));
C(zr.Sample(false,ZR,ZR)==new NativeRightTriggerSample(0,false)); // normal gameplay
C(zr.Sample(true,0,0)==new NativeRightTriggerSample(0,false));
C(zr.Sample(true,ZR,0)==new NativeRightTriggerSample(ZR,true)); // raw held edge fallback
C(zr.Owned);
C(zr.Sample(false,0,0)==new NativeRightTriggerSample(ZR,false)&&!zr.Owned);
var session=new NativeFinderSession();
var browse=new NativeFinderContext(102,NativeFinderPhase.Browse);
session.Observe(browse,false);C(!session.Dismissed);
session.Observe(browse,true);session.Observe(browse,false);C(session.Dismissed);
session.Observe(browse,false);C(session.Dismissed);
session.Observe(new(102,NativeFinderPhase.Matched),false);C(!session.Dismissed);
session.Observe(new(102,NativeFinderPhase.Entry,15),true);session.Observe(new(102,NativeFinderPhase.Entry,14),false);C(session.Dismissed);
session.Reopen();C(!session.Dismissed);
session.Reset();session.Observe(new(24,NativeFinderPhase.Browse),false);C(!session.Dismissed);
string longLine=string.Concat(Enumerable.Repeat("始皇帝ザンデの攻撃🙂",35));
var wrapped=NativeFinderLayout.Wrap([new(longLine,true),new("最後の警告")],12);
C(wrapped.Count>NativeFinderLayout.DetailRows);C(string.Concat(wrapped.Take(wrapped.Count-1).Select(x=>x.Text))==longLine);
C(wrapped.Take(wrapped.Count-1).All(x=>x.Important));C(wrapped.Last().Text=="最後の警告");
C(NativeFinderLayout.ClampScroll(-5,220)==0);
C(NativeFinderLayout.ClampScroll(225,220)==220);
C(NativeFinderLayout.ClampScroll(150,220)==150);
C(NativeFinderLayout.ClampScroll(50,0)==0);
C(NativeFinderLayout.StickScroll(0,100)==0);
C(NativeFinderLayout.StickScroll(20,100)==0);
C(NativeFinderLayout.StickScroll(-99,100)==42);
C(NativeFinderLayout.StickScroll(99,100)==-42);
C(NativeFinderLayout.StickScroll(-99,500)==42);
C(NativeFinderLayout.StickScroll(-50,16)>0&&NativeFinderLayout.StickScroll(-50,16)<NativeFinderLayout.StickScroll(-99,16));
C(NativeFinderLayout.TabPosition(100,80,500,400,142,44,1000,700)==(604f,80f));
C(NativeFinderLayout.TabPosition(400,80,600,400,142,44,1000,700)==(254f,80f));
C(NativeFinderLayout.TabPosition(0,100,1000,400,142,44,1000,700)==(858f,52f));
C(NativeFinderLayout.TabPosition(0,0,1000,500,142,44,1000,700)==(858f,504f));
C(NativeFinderLayout.TabPosition(0,0,1000,700,142,44,1000,700)==(822f,0f));
var wind=new NativeNavItem(NativeNavKind.FieldCurrent,2818048,397,null,false,"クルザス西部高地：風脈 1","フィールド風脈","交感は手動","X:12.1 Y:32.5",[new(NativeNavAction.Move,"移動")]);
var windAreas=new[]{(Territory:397u,Expansion:1u),(Territory:1190u,Expansion:5u),(Territory:614u,Expansion:2u),(Territory:398u,Expansion:1u)};
C(NativeQuestModel.OrderWindAreas(windAreas,614,x=>x.Territory,x=>x.Expansion).Select(x=>x.Territory).SequenceEqual(new uint[]{614,397,398,1190}));
C(NativeQuestModel.OrderWindAreas(windAreas,0,x=>x.Territory,x=>x.Expansion).Select(x=>x.Territory).SequenceEqual(new uint[]{397,398,614,1190}));
var closedFolder=NativeQuestModel.WindFolderRows(397,"クルザス西部高地",8,9,true,false,[wind]);
C(closedFolder.Count==1&&closedFolder[0].Kind==NativeNavKind.WindFolder&&closedFolder[0].Title.Contains("残り1"));
var openedFolder=NativeQuestModel.WindFolderRows(397,"クルザス西部高地",8,9,true,true,[wind]);
C(openedFolder.Count==2&&openedFolder[0].Kind==NativeNavKind.WindFolder&&openedFolder[1]==wind);
C(NativeQuestModel.WindFolderRows(397,"クルザス西部高地",9,9,false,false,[]).Count==0);
C(NativeQuestModel.WindFolderRows(397,"クルザス西部高地",9,9,true,true,[]).Count==1);
C(NativeQuestModel.WindAreaVisible(397,397,0,false,false,false));
C(NativeQuestModel.WindAreaVisible(397,398,0,true,false,false));
C(NativeQuestModel.WindAreaVisible(397,398,0,false,true,false));
C(NativeQuestModel.WindAreaVisible(397,398,1,false,false,false));
C(!NativeQuestModel.WindAreaVisible(397,398,0,false,false,false));
C(NativeQuestModel.WindAreaVisible(397,398,0,false,false,true));
Console.WriteLine($"PASS {n}/{n} native quest pagination, memo scrolling/lifecycle and wind area folders/visibility checks");
