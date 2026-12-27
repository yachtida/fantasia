using BossMod;
int n=0;
void Check(bool ok){n++;if(!ok)throw new Exception($"Check {n} failed");}
var p=new DutyGuideProgress();
p.Enter(31,3);Check(p.Next==0&&p.Visible==0&&!p.Ended);
p.Observe(0);Check(p.Active==0&&p.Completed==-1);
p.Defeated(0,false);Check(p.Active==0&&p.Completed==-1);
p.Wipe();Check(p.Active==-1&&p.Next==0);
p.Observe(0);p.Defeated(0,true);Check(p.Completed==0&&p.Next==1&&p.Active==-1);
p.Observe(0);Check(p.Active==-1);
p.Observe(1);p.Wipe();Check(p.Next==1&&p.Completed==0);
p.Observe(2);Check(p.Active==2&&p.Completed==1);
p.Defeated(1,true);Check(p.Active==2&&!p.Ended);
p.Defeated(2,true);Check(p.Ended&&p.Next==-1&&p.Visible==-1);
p.Enter(31,3);Check(p.Next==0&&p.Completed==-1&&!p.Ended);
p.Observe(-1);p.Observe(3);Check(p.Active==-1);
p.Observe(1);Check(p.Completed==0&&p.Active==1);
p.Finish();Check(p.Ended&&p.Completed==2&&p.Next==-1);
p.Enter(0,0);Check(p.Next==-1);
Console.WriteLine($"PASS {n}/{n} progression checks");

// The shipped catalog must retain concrete warnings, notes and mechanic categories together.
var catalog=new DutyGuideCatalog();Check(catalog.IsLoaded&&catalog.DungeonCount>=103);
var sample=new DutyGuideStage{Critical=["触れない","同じ注意"],Notes=["同じ注意","固有の対処"],Cards=[new(){Action=1,Type="raidwide",Text="全体を回復",Priority=10},new(){Action=2,Type="tank",Text="軽減",Priority=9},new(){Action=3,Type="raidwide",Text="全体を回復",Priority=8}]};
var memo=DutyGuideMemo.Build(sample,5,id=>$"技{id}");
Check(memo.Count==5&&memo[0].Kind==DutyGuideMemoKind.Critical&&memo[2].Kind==DutyGuideMemoKind.Note&&memo[4].Kind==DutyGuideMemoKind.Mechanic);
Check(memo.Count(x=>x.Text=="同じ注意")==1&&memo.Any(x=>x.Text.Contains("技1")));
Check(DutyGuideMemo.Build(sample,1,id=>$"技{id}").Count==2);
Check(DutyGuideMemo.Build(sample,1,id=>$"技{id}",true).Any(x=>x.Text.Contains("技3")));
var generic=DutyGuideMemo.Build(new(){Cards=[new(){Action=1,Type="circle",Text="離れる"}]},5,id=>$"技{id}");
Check(generic.Count==2&&generic[0].Kind==DutyGuideMemoKind.Status&&generic[1].Kind==DutyGuideMemoKind.Mechanic);
var tam=catalog.Bosses(24);Check(tam.Count==3);
var tamRows=DutyGuideMemo.Build(tam[0],8,id=>$"技{id}");Check(tamRows.Any(x=>x.Kind==DutyGuideMemoKind.Critical)&&tamRows.Count>=3&&tamRows.Any(x=>x.Kind!=DutyGuideMemoKind.Critical));
var gubal=catalog.Bosses(31);Check(gubal.Count==3);
Check(DutyGuideMemo.Build(gubal[2],8,id=>$"技{id}").Any(x=>x.Text.Contains("プレート")&&x.Text.Contains("球")));
Check(DutyGuideMemo.Build(gubal[1],8,id=>$"技{id}").Any(x=>x.Text.Contains("ボーンシェイカー")));
Console.WriteLine($"PASS {n}/{n} progression and richer memo checks");
