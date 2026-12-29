using Fantasia;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

int checks=0;
void Check(bool success,string label){if(!success)throw new Exception(label);checks++;}
var catalog=new DutyGuideCatalog();
var samples=BattleHintPreviewCatalog.Load();
var all=catalog.Duties.SelectMany(d=>catalog.Bosses(d).Concat(catalog.Trash(d))).ToArray();
Check(catalog.DutyCount==409&&all.Length==920,"original static CF catalog");
int total=0,empty=0,source=0,replays=0,cards=0,sourceStages=0,replayStages=0;
HashSet<uint> dutyExamples=[];
foreach(var stage in all)
{
    var c=samples.Build(stage,stage.Module,id=>$"技{id}");
    Check(c.Key==PreviewClip.KeyFor(stage)&&c.Title==stage.Module,"scope "+stage.Module);
    if(c.Samples.Count==0){empty++;continue;}
    dutyExamples.Add(stage.Cfc);total+=c.Samples.Count;
    source+=c.Samples.Count(s=>s.Evidence==PreviewEvidence.BmrSource);
    replays+=c.Samples.Count(s=>s.Evidence==PreviewEvidence.BmrReplay);
    cards+=c.Samples.Count(s=>s.Evidence==PreviewEvidence.GuideExample);
    if(c.Samples.Any(s=>s.Evidence==PreviewEvidence.BmrSource))sourceStages++;
    if(c.Samples.Any(s=>s.Evidence==PreviewEvidence.BmrReplay))replayStages++;
    foreach(var sample in c.Samples.Where(s=>s.Evidence!=PreviewEvidence.BmrReplay))
        Check(sample.Cues.Count>0&&sample.Cues.All(x=>x.Remaining==null),"never invent timers");
}
Check(replays==30&&replayStages==3,"real BMR captured frame coverage");
Check(source>0&&sourceStages>0,"embedded pinned BMR literal sample coverage");
Console.WriteLine($"{dutyExamples.Count}/{catalog.DutyCount} contents; {all.Length-empty}/{all.Length} stage rows; {total} samples (BMR actual replay {replays}, pinned source {source}; {sourceStages} source stages, memo examples {cards}); {empty} empty stage rows left honest.");
var rangda=samples.Build(catalog.Bosses(39).First(x=>x.Oid==0xEA6),"ランダ",id=>$"技{id}");
var gyas=samples.Build(catalog.Bosses(39).First(x=>x.Oid==0x3970),"グヤスクトゥス",id=>$"技{id}");
var nidhogg=samples.Build(catalog.Bosses(39).First(x=>x.Oid==0x39CA),"ニーズヘッグ",id=>$"技{id}");
Check(rangda.Samples[0].Cues.Single().Text=="像に線を渡す！","real self tether");
Check(rangda.Samples[1].Cues.Count==0,"other player real silence");
Check(rangda.Samples[4].Cues.Single().Text=="攻撃範囲外へ！"&&rangda.Samples[5].Cues.Count==0,"danger vs safe position in replay");
Check(gyas.Samples.Any(f=>f.Evidence==PreviewEvidence.BmrReplay&&f.Cues.Any(c=>c.Type=="raidwide")),"real raidwide");
Check(nidhogg.Samples.Any(f=>f.Cues.Any(c=>c.Text.Contains("Bob の拘束具")))&&nidhogg.Samples.Any(f=>f.Cues.Any(c=>c.Text.Contains("自分が拘束"))),"synthetic actor values kept");
var p=new BattleHintPreviewPlayer();
Check(!p.Start(rangda,PreviewOrigin.Finder,0,false)&&p.Clip==null,"cannot start during real combat/loading");
Check(p.Start(rangda,PreviewOrigin.Finder,100,true)&&p.Playing&&p.Index==0,"start selected stage");
p.Tick(1300,true);Check(p.Index==0,"sample interval not mechanic timer");
p.Toggle(1300);Check(!p.Playing,"pause");
p.Tick(20000,true);Check(p.Index==0,"paused no skip");
p.Toggle(20000);p.Tick(21199,true);Check(p.Index==0,"resume preserves partial time");p.Tick(21200,true);Check(p.Index==1,"advance one sample");
p.Step(1,21200);Check(p.Index==2&&!p.Playing,"manual forward freezes");
p.Step(-1,21200);Check(p.Index==1,"manual previous");
p.Seek(-100,22000);Check(p.Index==0,"clamped seek lower");
p.Seek(int.MaxValue,22000);Check(p.Index==rangda.Samples.Count-1,"clamped seek upper");
p.Toggle(22000);p.Tick(24400,true);Check(p.Finished&&!p.Playing,"natural finish holds last sample");
p.Toggle(24400);Check(p.Playing&&p.Index==0,"restart finished");
p.Tick(long.MaxValue,true);Check(p.Index==1,"no catch-up storm");
p.Reset(0);Check(p.Index==0&&!p.Playing,"reset first sample");
p.Stop(PreviewOrigin.Settings);Check(p.Owns(PreviewOrigin.Finder,rangda.Key),"unrelated owner cannot close native preview");
p.Tick(1,false);Check(p.Clip==null&&p.Rows(true,true).Count==0,"combat, load, cutscene, death leave no old sample");
Check(!p.Start(new(rangda.Key,"no examples",[]),PreviewOrigin.Settings,0,true),"unsupported shows no invented replay");
using var hud=new FantasiaHud(new FakePlugin(),new FantasiaOptions());
p.Start(rangda,PreviewOrigin.Settings,100,true);
void DrawRows(string expected,bool silent=false)
{
    var rows=p.Rows(true,true);
    ImGui.Texts.Clear();hud.Combat(rows);
    var visible=string.Concat(ImGui.Texts.Where(t=>t.Color>>24==255).Select(t=>t.Text));
    Check(visible.Contains("プレビュー")&&visible.Contains(expected),"actual HUD renderer "+expected);
    if(silent)Check(rows.Count==1,"only preview badge on legitimate silence");
}
DrawRows("像に線を渡す！");
p.Step(1,100);DrawRows("BMR合成検証",true);
p.Start(gyas,PreviewOrigin.Settings,100,true);
int raid=gyas.Samples.ToList().FindIndex(f=>f.Evidence==PreviewEvidence.BmrReplay&&f.Cues.Any(c=>c.Type=="raidwide"));
p.Seek(raid,100);DrawRows("全体攻撃");
Check(p.Rows(false,true).Count==1,"use actual player's raidwide visibility preference");
p.Start(nidhogg,PreviewOrigin.Finder,100,true);Check(p.Owns(PreviewOrigin.Finder,nidhogg.Key),"new selected clip replaces other owner");
p.Stop(PreviewOrigin.Finder);Check(p.Clip==null,"closing native window stops owned sample");
var live=new BmrHintSession(()=>new LiveReader());live.Update(0,1065,39,true,true,"Alice");
p.Start(rangda,PreviewOrigin.Settings,0,true);
p.Tick(1,false);
ImGui.Texts.Clear();hud.Combat(live.Rows(true,true));
Check(ImGui.Texts.Any(t=>t.Text.Contains("散開！"))&&ImGui.Texts.All(t=>!t.Text.Contains("プレビュー")),"live combat reuses real BMR session, not preview");
Console.WriteLine($"PASS {checks} assertions: shipped catalog, pinned BMR literals, real-core synthetic replays, play/pause/seek/lifecycle, filter, and actual production HUD draw commands via simulated ImGui. No FF14 instance or Pad hardware tested.");
sealed class LiveReader:IBmrHintReader
{
    public bool Available=>true;
    public (int,int) ApiVersion()=>(1,0);
    public string GetForDuty(uint cfc)=>"""[{"Type":"D031Rangda","GroupID":39,"CanLoad":true}]""";
    public bool HasActiveModule()=>true;
    public string ActiveModuleType()=>"D031Rangda";
    public List<(string Text,bool IsRisk)> PlayerHints()=>[("Spread!",true)];
    public List<string> GlobalHints()=>[];
    public float RaidwideIn()=>float.MaxValue;
    public float TankbusterIn()=>float.MaxValue;
}
