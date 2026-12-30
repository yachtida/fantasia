using Fantasia;
using Lumina.Text.ReadOnly;
using Lumina.Text.Payloads;
using Dalamud.Bindings.ImGui;
int tests=0;
void Check(bool yes,string why){if(!yes)throw new Exception(why);tests++;}
const uint q1=65537,q2=65538;
JournalQuestState Q(uint id,byte seq,bool complete=false)=>new(id,seq,complete);
JournalFrame F(bool movie=false,bool questEvent=false,bool read=true,bool safe=true,ulong player=11,
    JournalQuestState[]? quests=null,uint[]? completed=null)=>new(player,movie,questEvent,read,safe,quests??[],(completed??[]).ToHashSet());
var model=new QuestRecapModel();
JournalCapture? Capture(JournalFrame before,JournalFrame after,bool skip=false)
{
    model.Reset();
    Check(model.Observe(0,before)==null,"baseline only");
    Check(model.Observe(100,F(movie:true,questEvent:true,safe:false,player:before.Character))==null,"no replay inside movie");
    if(skip)model.ConfirmSkipOperation();
    Check(model.Observe(400,after)==null,"first safe observation does not publish");
    Check(model.Observe(650,after)==null,"settling delay");
    return model.Observe(1150,after);
}
var cap=Capture(F(quests:[Q(q1,1)]),F(quests:[Q(q1,2)]),true);
Check(cap is {SkipConfirmation:true,Deltas.Count:1}&&cap.Deltas[0]==new JournalDelta(q1,2,JournalDeltaKind.Advanced),"confirmed input + current exact stage");
var noSkip=Capture(F(quests:[Q(q1,2)]),F(quests:[Q(q1,5)]));
Check(noSkip is {SkipConfirmation:false,Deltas.Count:1}&&noSkip.Deltas[0].Sequence==5,"only observed destination, no branch interpolation");
Check(Capture(F(),F(quests:[Q(q2,1)]))?.Deltas.Single()==new JournalDelta(q2,1,JournalDeltaKind.Accepted),"new accepted stage");
Check(Capture(F(quests:[Q(q1,255)]),F(completed:[q1]))?.Deltas.Single()==new JournalDelta(q1,0,JournalDeltaKind.Completed),"first completed bit + removed from active");
Check(Capture(F(quests:[Q(q1,1)]),F(quests:[Q(q1,255)]))==null,"255 has no safe sequence");
Check(Capture(F(quests:[Q(q1,1)]),F(quests:[Q(q1,24)]))==null,"unknown stage excluded");
Check(Capture(F(quests:[Q(q1,4)]),F(quests:[Q(q1,2)]))==null,"backward progression not read");
Check(Capture(F(quests:[Q(q1,1,true)],completed:[q1]),F(completed:[q1]))==null,"historical completion/NG+ excluded");
Check(Capture(F(quests:[Q(q1,1)]),F())==null,"abandoned is not complete");
Check(Capture(F(quests:[Q(q1,1)]),F(quests:[Q(q1,2,true)],completed:[q1]))==null,"still active and completed ambiguously");
Check(Capture(F(quests:[Q(q1,1),Q(q1,1)]),F(quests:[Q(q1,2)]))==null,"duplicate ambiguous IDs");
Check(Capture(F(quests:[Q(q1,1)]),F(player:22,quests:[Q(q1,2)]))==null,"character switch cannot replay prior character");
Check(Capture(F(quests:[Q(q1,1)]),F(player:0,quests:[Q(q1,2)]))==null,"logout");
Check(Capture(F(quests:[Q(q1,1)]),F(quests:[Q(q1,1)]))==null,"same stage/no change is silent");

// Modal dialogue prior to movie freezes the preceding real progress snapshot.
model.Reset();model.Observe(0,F(quests:[Q(q1,1)]));model.Observe(100,F(questEvent:true,safe:false,quests:[Q(q1,2)]));
model.Observe(300,F(movie:true,safe:false,questEvent:true));model.ConfirmSkipOperation();
Check(model.Observe(400,F(questEvent:true,safe:false,quests:[Q(q1,2)]))==null,"do not display during remaining dialogue");
Check(model.Observe(600,F(read:false,safe:false))==null,"loading only");
Check(model.Observe(1000,F(quests:[Q(q1,2)]))==null,"safe starts after loading");
Check(model.Observe(1751,F(quests:[Q(q1,2)])) is {SkipConfirmation:true,Deltas.Count:1},"captured progression before movie start and after stable safety");
Check(model.Observe(2300,F(quests:[Q(q1,2)]))==null,"no repeat without movie");

model.Reset();model.Observe(0,F(movie:true,safe:false));model.ConfirmSkipOperation();
Check(model.Observe(1000,F(quests:[Q(q1,2)]))==null&&model.Observe(2000,F(quests:[Q(q1,2)]))==null,"mid-movie plugin initialization no previous baseline");
model.Reset();model.Observe(0,F(quests:[Q(q1,1)]));model.Observe(100,F(movie:true,safe:false));
model.Observe(500,F(quests:[Q(q1,1)]));model.Observe(900,F(questEvent:true,safe:false,quests:[Q(q1,2)]));
Check(model.Observe(2000,F(quests:[Q(q1,2)]))==null,"unrelated later interaction cannot inherit old movie");
model.Reset();model.Observe(0,F(quests:[Q(q1,1)]));model.Observe(100,F(movie:true,safe:false));
model.Observe(200,F(quests:[Q(q1,1)]));Check(model.Observe(8201,F(quests:[Q(q1,1)]))==null&&!model.Pending,"no-change timeout");
model.Reset();model.Observe(0,F(quests:[Q(q1,1)]));model.Observe(100,F(movie:true,safe:false));model.Observe(90101,F(read:false,safe:false));
Check(!model.Pending,"long interrupted movie clears observation");

// Strict exact Yes-target event boundary without guessing params/words/timing.
var yes=new SkipConfirmationEvidence(true,123,123,true,true,true,true,(nint)8,(nint)8);
Check(yes.Matches,"exact cutscene Yes");
foreach(var other in new[]{yes with{Watching=false},yes with{ActualDialogId=42},yes with{EventTarget=(nint)9},yes with{YesEnabled=false},yes with{ButtonClick=false},yes with{CallbackPresent=false},yes with{Visible=false},yes with{AgentDialogId=0,ActualDialogId=0},yes with{YesNode=0,EventTarget=0}})
    Check(!other.Matches,"negative, canceled or unrelated dialog must not be called skip");

const string script="SubFst010_00001";
Check(QuestJournalText.SheetPath(script)=="quest/000/SubFst010_00001","actual game sheet naming convention");
Check(QuestJournalText.SheetPath("ClsHrv_03456")=="quest/034/ClsHrv_03456","five digit suffix prefix");
foreach(string invalid in new[]{"", "../Man_12345","a_2345","a_2345x","a_12345/../b","a_b_12345"})
    Check(QuestJournalText.SheetPath(invalid)==null,"invalid script path");
int reads=0;ReadOnlySeString Value(){reads++;return ReadOnlySeString.FromText("現在解放済みの文章");}
Check(QuestJournalText.Decode(script,1,QuestJournalText.Key(script,1),Value) is {State:JournalTextState.Available,Text:"現在解放済みの文章"}&&reads==1,"actual Lumina Japanese plain SeString");
foreach(var key in new[]{"TEXT_SUBFST010_00001_TODO_01","TEXT_OTHER_00001_SEQ_01","TEXT_SUBFST010_00001_SEQ_02","TEXT_SUBFST010_00001_NPC_01"})
    Check(QuestJournalText.Decode(script,1,key,Value).State==JournalTextState.Missing&&reads==1,"wrong key content never touched");
Check(QuestJournalText.Decode(script,255,"anything",Value).State==JournalTextState.Missing&&reads==1,"255 cannot decode");
var formatted=ReadOnlySeString.FromText("前")+
    new ReadOnlySePayload(ReadOnlySePayloadType.Macro,MacroCode.NewLine,ReadOnlyMemory<byte>.Empty)+ReadOnlySeString.FromText("後");
Check(QuestJournalText.Decode(script,1,QuestJournalText.Key(script,1),()=>formatted).Text=="前"+Environment.NewLine+"後","actual Lumina paragraph handling");
var conditional=ReadOnlySeString.FromText("SECRET")+
    new ReadOnlySePayload(ReadOnlySePayloadType.Macro,MacroCode.If,ReadOnlyMemory<byte>.Empty);
Check(QuestJournalText.Decode(script,1,QuestJournalText.Key(script,1),()=>conditional) is {State:JournalTextState.Unresolved,Text:""},"unresolved conditions not exposed");
Check(QuestJournalText.Decode(script,1,QuestJournalText.Key(script,1),()=>ReadOnlySeString.FromText("dummy")).State==JournalTextState.Blank,"dummy text omitted");

List<int> rows=[];
JournalTextResult ReadRow(int stage){rows.Add(stage);return stage==3?new(JournalTextState.Available,"完了済み記録"):new(JournalTextState.Blank,"");}
var active=QuestJournalText.Select(new(q1,2,JournalDeltaKind.Advanced),ReadRow);
Check(rows.SequenceEqual([2])&&active.State==JournalTextState.Blank,"active read exactly one row, not future even if blank");
rows.Clear();QuestJournalText.Select(new(q1,255,JournalDeltaKind.Advanced),ReadRow);Check(rows.Count==0,"unknown active stage reads nothing");
rows.Clear();Check(QuestJournalText.Select(new(q1,0,JournalDeltaKind.Completed),ReadRow).Text=="完了済み記録"&&rows.SequenceEqual(Enumerable.Range(3,21).Reverse()),"confirmed completion terminal row only after complete");
rows.Clear();Check(QuestJournalText.Select(new(q1,0,JournalDeltaKind.Completed),s=>{rows.Add(s);return new(JournalTextState.Missing,"");}).State==JournalTextState.Missing&&rows.SequenceEqual([23]),"malformed completed sheet fail closed");

// Actual presentation state and renderer, simulated frames and UI events.
List<JournalDelta> requested=[];
var view=new QuestRecapPresentation(d=>{requested.Add(d);return new(d.QuestId,"テストクエスト",d.Kind,"安全なジャーナル原文");});
view.Accept(cap!,2000,false,30);
Check(view.Open&&view.Latest?.SkipConfirmation==true&&requested.Count==1,"skip-confirmed auto-display");
ImGui.Text.Clear();Check(QuestRecapWindow.Draw(view.Latest!)&&ImGui.Text.Contains("スキップ確認操作後のジャーナル更新")&&ImGui.Text.Contains("安全なジャーナル原文"),"actual HUD renderer shows correct attribution");
Check(ImGui.Flags.HasFlag(ImGuiWindowFlags.NoFocusOnAppearing),"auto popup does not steal focus");
ImGui.Close=true;Check(!QuestRecapWindow.Draw(view.Latest!),"close button");ImGui.Close=false;
view.Tick(32001,false);Check(!view.Open,"automatic expiry");
view.Show();Check(view.Open,"manual view");
view.Tick(33000,true);Check(!view.Open,"new movie hides previous");
view.Accept(noSkip!,50000,false,30);Check(!view.Open&&view.Latest?.SkipConfirmation==false,"watched/unconfirmed movie captured but not automatically opened by default");
view.Show();ImGui.Text.Clear();Check(QuestRecapWindow.Draw(view.Latest!)&&ImGui.Text.Contains("ムービー後のジャーナル更新")&&!ImGui.Text.Any(x=>x.StartsWith("スキップ確認操作後")),"unconfirmed label not falsely skipped");
view.Accept(noSkip!,50000,true,30);Check(view.Open,"opt-in all movies");
view.Accept(cap!,50000,true,0);Check(!view.Open,"0 seconds manual only");
view.Reset();Check(view.Latest==null&&!view.Open,"logout clears local session");
Console.WriteLine($"PASS {tests} assertions: current-stage/complete proof, strict confirmation evidence, actual Lumina markup, actual recap window with fake ImGui. No game or pad verified.");
