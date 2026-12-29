using Fantasia;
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

// Independent encounter tracking: match the actual BMR-derived OID, not speculative name text.
var stages=catalog.Bosses(24);
Check(stages.All(x=>x.Oid!=0));
var progress2=new DutyGuideProgress();progress2.Enter(24,stages.Count);
var tracker=new DutyEncounterTracker(progress2);
EncounterActor A(ulong id,uint oid,uint name,bool hostile=true,bool combat=true,bool dead=false,uint cast=0,float x=0)=>new(id,oid,name,x,hostile,combat,dead,cast,3,false);
var boss1=A(11,stages[0].Oid,stages[0].NameId);
var add=A(12,0xBE8,999);
tracker.Update(stages,[],[add]);Check(progress2.Active==-1);
tracker.Update(stages,[],[boss1,add]);Check(progress2.Active==0&&tracker.Active?.Id==11);
Check(tracker.Cues.Any(x=>x.Text.Contains("直接攻撃しない")));
tracker.Update(stages,[],[boss1 with {Cast=2393},add]);Check(tracker.Cues.Any(x=>x.Action==2393));
tracker.Update(stages,[],[]);Check(progress2.Completed==-1);
tracker.Update(stages,[],[boss1 with {Dead=true}]);Check(progress2.Completed==0&&progress2.Next==1);
var boss2=A(21,stages[1].Oid,stages[1].NameId);
tracker.Update(stages,[],[boss2,A(22,0xBEB,0,hostile:false)]);Check(progress2.Active==1&&tracker.Cues.Any(x=>x.Text.Contains("紫の球")));
progress2.Wipe();tracker.Clear();Check(progress2.Next==1&&tracker.Cues.Count==0);
tracker.Update(stages,[],[boss2 with {Dead=true}]);Check(progress2.Completed==0);
var boss3=A(31,stages[2].Oid,stages[2].NameId);
tracker.Update(stages,[],[boss3,A(32,0xBF0,0)]);Check(progress2.Active==2&&tracker.Cues.Any(x=>x.Text.Contains("グルーム")));
tracker.Update(stages,[],[boss3 with {Dead=true}]);Check(progress2.Ended);
var gubal2=catalog.Bosses(31);progress2.Enter(31,gubal2.Count);tracker.Clear();
var book=A(41,gubal2[0].Oid,gubal2[0].NameId,cast:3518);
tracker.Update(gubal2,[],[book]);Check(tracker.Cues.Any(x=>x.Action==3518&&x.Text.Contains("背後")));
tracker.Update(gubal2,[],[book with {Dead=true}]);Check(progress2.Completed==0);
var byblos=A(42,gubal2[1].Oid,gubal2[1].NameId);
tracker.Update(gubal2,[],[byblos,A(43,0x10B7,0)]);Check(tracker.Cues.Any(x=>x.Text.Contains("64ページ")));
var final=A(44,gubal2[2].Oid,gubal2[2].NameId,cast:3524);
tracker.Update(gubal2,[],[final]);Check(progress2.Active==2&&tracker.Cues.Any(x=>x.Action==3524&&x.Text.Contains("光柱")));
var variants=catalog.Bosses(2);
for(int i=0;i<3;i++)
{
    float x=i==0?0:i==1?-20:-35;
    Check(DutyEncounterTracker.FindStage(variants,A(50,variants[i].Oid,variants[i].NameId,x:x),0)==i);
}
int verified=0;
foreach(var duty in catalog.Duties)
    foreach(var stage in catalog.Bosses(duty))
        if(stage.Oid!=0)verified++;
Check(verified>=830);
int totalWithRoad=catalog.Duties.Sum(d=>catalog.Bosses(d).Count(x=>x.Oid!=0)+catalog.Trash(d).Count(x=>x.Oid!=0));
Check(totalWithRoad>=900);
Console.WriteLine($"PASS {n}/{n} independent encounter and guide checks; {verified} registered boss OIDs");

int memoStart=n;
var entry=new DutyEntryMemo();
DutyMemoView S(long now,DutyMemoQueueState queue=DutyMemoQueueState.None,int ticket=0,uint match=0,bool roulette=false,uint actual=0,bool load=false,bool readable=false,int seconds=15,bool attack=false)
    =>entry.Update(now,queue,ticket,match,roulette,actual,load,readable,seconds,attack);
Check(S(0,DutyMemoQueueState.Queued,roulette:true)==default);
Check(S(100,DutyMemoQueueState.Ready,1,roulette:true).WaitingForRoulette);
Check(S(200,DutyMemoQueueState.Ready,1,31,true).MatchedDuty==31);
Check(S(300,DutyMemoQueueState.Accepted,1,31,true).MatchedDuty==31);
Check(S(400,DutyMemoQueueState.Accepted,1,0,true,load:true).LoadingDuty==31);
Check(S(500,DutyMemoQueueState.InContent,actual:31,load:true).LoadingDuty==31);
Check(S(10000,DutyMemoQueueState.InContent,actual:31,load:true).RemainingSeconds==15);
Check(S(11000,DutyMemoQueueState.InContent,actual:31).EntryDuty==0); // cutscene, no reading
var entered=S(20000,DutyMemoQueueState.InContent,actual:31,readable:true);
Check(entered.EntryDuty==31&&entered.RemainingSeconds==15);
Check(S(21000,DutyMemoQueueState.InContent,actual:31,readable:true).RemainingSeconds==14);
Check(S(22000,DutyMemoQueueState.InContent,actual:31,readable:false).RemainingSeconds==14);
Check(S(32000,DutyMemoQueueState.InContent,actual:31,readable:true).RemainingSeconds==14);
for(int i=1;i<=14;i++)S(32000+i*1000,DutyMemoQueueState.InContent,actual:31,readable:true);
Check(S(47000,DutyMemoQueueState.InContent,actual:31,readable:true).EntryDuty==0);
Check(S(48000,DutyMemoQueueState.InContent,actual:31,load:true).LoadingDuty==0); // leaving, not initial load
Check(S(49000).EntryDuty==0);
entry.Reset();
Check(S(0,DutyMemoQueueState.Ready,1,31,true).MatchedDuty==31);
Check(S(10).MatchedDuty==0);
Check(S(20,DutyMemoQueueState.Ready,2,roulette:true).WaitingForRoulette);
Check(S(30,DutyMemoQueueState.Accepted,2,roulette:true,load:true).LoadingDuty==0);
Check(S(40,DutyMemoQueueState.InContent,actual:24,load:true).LoadingDuty==24); // real duty not known until zoning in
Check(S(50,DutyMemoQueueState.InContent,actual:24,readable:true).EntryDuty==24);
Check(S(60,DutyMemoQueueState.InContent,actual:24,readable:true,seconds:0).EntryDuty==0);
entry.Reset();
Check(S(0,DutyMemoQueueState.Ready,1,31,true).MatchedDuty==31);
Check(S(10,DutyMemoQueueState.Ready,2,roulette:true).WaitingForRoulette); // changed match ticket
Check(S(20,DutyMemoQueueState.Accepted,2,40,true).MatchedDuty==40);
Check(S(30,DutyMemoQueueState.None,load:true).LoadingDuty==40); // transient state during accepted load
Check(S(40,DutyMemoQueueState.None,load:false).LoadingDuty==0);
entry.Reset();
Check(S(0,DutyMemoQueueState.InContent,actual:31,readable:true,seconds:0).EntryDuty==0);
entry.Reset();
Check(S(100,DutyMemoQueueState.InContent,actual:31,readable:true,seconds:60).EntryDuty==31);
Check(S(200,DutyMemoQueueState.InContent,actual:31,readable:true,seconds:60,attack:true).EntryDuty==0);
Check(S(300,DutyMemoQueueState.InContent,actual:31,readable:true,seconds:60).RemainingSeconds==0);
Check(S(400,DutyMemoQueueState.InContent,actual:32,readable:true,seconds:60).EntryDuty==32);
Console.WriteLine($"PASS {n-memoStart}/{n-memoStart} roulette, loading, attack dismissal and timed entry memo checks");

int allianceStart=n;
var syrcus=catalog.Bosses(102);
var syrcusRoad=catalog.Trash(102);
Check(syrcus.Count==4&&syrcusRoad.Count==3);
Check(syrcus.Select(b=>b.Oid).SequenceEqual([0xBC1u,0xBD7u,0xBE0u,0xBDBu]));
Check(catalog.Bosses(92).Count==4&&catalog.Bosses(111).Count==4);
var raidProgress=new DutyGuideProgress();raidProgress.Enter(102,syrcus.Count);
var raidTracker=new DutyEncounterTracker(raidProgress);
raidTracker.Update(syrcus,syrcusRoad,[A(101,0xBCC,2799,cast:2375)]);
Check(raidProgress.Active==-1&&raidProgress.Next==0&&raidTracker.TrashStage!=null);
var scylla=A(102,syrcus[0].Oid,syrcus[0].NameId,cast:2317);
raidTracker.Update(syrcus,syrcusRoad,[scylla]);
Check(raidProgress.Active==0&&raidTracker.Cues.Any(c=>c.Action==2317&&c.Text.Contains("水たまり")));
raidTracker.Update(syrcus,syrcusRoad,[scylla with {Dead=true}]);Check(raidProgress.Next==1);
raidTracker.Update(syrcus,syrcusRoad,[A(103,0xBCE,2795)]);
Check(raidProgress.Active==-1&&raidProgress.Next==1);
var glasya=A(104,syrcus[1].Oid,syrcus[1].NameId,cast:2353);
raidTracker.Update(syrcus,syrcusRoad,[glasya]);
Check(raidProgress.Active==1&&raidTracker.Cues.Any(c=>c.Type=="raidwide"));
raidTracker.Update(syrcus,syrcusRoad,[glasya with {Dead=true}]);Check(raidProgress.Next==2);
raidTracker.Update(syrcus,syrcusRoad,[A(105,0xBD3,2792)]);
Check(raidProgress.Active==-1&&raidProgress.Next==2);
var amon=A(106,syrcus[2].Oid,syrcus[2].NameId,cast:2441);
raidTracker.Update(syrcus,syrcusRoad,[amon]);
Check(raidProgress.Active==2&&raidTracker.Cues.Any(c=>c.Action==2441&&c.Text.Contains("氷塊")));
raidTracker.Update(syrcus,syrcusRoad,[amon with {Dead=true}]);Check(raidProgress.Next==3&&!raidProgress.Ended);
var xande=A(107,syrcus[3].Oid,syrcus[3].NameId,cast:2361);
raidTracker.Update(syrcus,syrcusRoad,[xande,A(108,0xBDC,0)]);
Check(raidProgress.Active==3&&!raidProgress.Ended&&raidTracker.Cues.Any(c=>c.Action==2361&&c.Text.Contains("浮遊")));
Check(raidTracker.Cues.Any(c=>c.Text.Contains("魔紋")));
raidTracker.Update(syrcus,syrcusRoad,[xande with {Dead=true}]);Check(raidProgress.Ended);
Console.WriteLine($"PASS {n-allianceStart}/{n-allianceStart} Crystal Tower road/boss ordering and live warnings");

// Source-checked contextual mechanic fixtures. Snapshots are simulated, not gameplay.
int contextStart=n;
var self=new EncounterPlayer(800,800,10,0,true);
var ally=new EncounterPlayer(801,801,10,0,false);
DutyEncounterTracker StartEncounter(uint duty,uint oid,out IReadOnlyList<DutyGuideStage> rows,out EncounterActor boss)
{
    rows=catalog.Bosses(duty);
    var stage=rows.Single(x=>x.Oid==oid);
    var state=new DutyGuideProgress();
    state.Enter(duty,rows.Count);
    boss=A(700,oid,stage.NameId);
    return new(state);
}
var myath=StartEncounter(37,0xE91,out var myathRows,out var myathBoss);
var green=A(701,0xE92,0);
myath.Update(myathRows,[],[myathBoss,green],self);
Check(myath.Cues.Single(c=>c.Action==4995).Type=="kill"&&myath.Cues.Single(c=>c.Action==4995).Remaining==null);
myath.Update(myathRows,[],[myathBoss,green with {Cast=4995,Remaining=7.2f}],self);
Check(myath.Cues.Single(c=>c.Action==4995).Remaining==7.2f&&myath.Cues.All(c=>c.Type!="raidwide"));
myath.Update(myathRows,[],[myathBoss,green with {Dead=true}],self);
Check(myath.Cues.All(c=>c.Action!=4995));
myath.Update(myathRows,[],[myathBoss with {Cast=3808,CastTarget=800}],self);
Check(myath.Cues.Single(c=>c.Action==3808).Text.Contains("あなた"));
myath.Update(myathRows,[],[myathBoss with {Cast=3808,CastTarget=801}],self);
Check(myath.Cues.Single(c=>c.Action==3808).Text.Contains("対象から離れる"));
myath.Update(myathRows,[],[myathBoss with {Cast=3809,CastTarget=800}],self);
Check(myath.Cues.Single(c=>c.Action==3809).Text.Contains("あなたが頭割り"));
myath.Update(myathRows,[],[myathBoss with {Cast=3809,CastTarget=0}],self);
Check(myath.Cues.Single(c=>c.Action==3809).Text.Contains("マーカー"));
myath.Update(myathRows,[],[myathBoss with {Cast=3810,Remaining=2.7f}],self);
Check(myath.Cues.Single(c=>c.Action==3810).Remaining==2.7f);
var opinicus=StartEncounter(36,0xE8D,out var opRows,out var opBoss);
var rubble=A(702,0xE8E,0,hostile:false,x:5) with {Radius=2.5f};
var whirl=A(703,0x10A3,0,hostile:false);
opinicus.Update(opRows,[],[opBoss with {Cast=3695}],self);
Check(opinicus.Cues.Any(c=>c.Type=="shelter"&&c.Text.Contains("中央の竜巻")));
opinicus.Update(opRows,[],[opBoss,whirl,rubble],self);
Check(opinicus.Cues.Any(c=>c.Type=="shelter"&&c.Text.Contains("隠れ続ける")));
opinicus.Update(opRows,[],[opBoss,whirl,rubble with {Dead=true}],self);
Check(opinicus.Cues.Single(c=>c.Type=="shelter").Text.Contains("挟む"));
opinicus.Update(opRows,[],[opBoss with {Cast=3696},rubble],self);
Check(opinicus.Cues.Single(c=>c.Action==3696).Text.StartsWith("ボス"));
opinicus.Update(opRows,[],[opBoss with {Cast=3693,CastTarget=800}],self);
Check(opinicus.Cues.Single(c=>c.Action==3693).Text.Contains("瓦礫から離れる"));
opinicus.Update(opRows,[],[opBoss],self);
Check(opinicus.Cues.All(c=>c.Type!="shelter"));
var charibert=StartEncounter(34,0x1056,out var charRows,out var charBoss);
charibert.Update(charRows,[],[charBoss with {Cast=4147}],self);
Check(charibert.Cues.Single(c=>c.Action==4147).Text.Contains("線が付いたら"));
charibert.Update(charRows,[],[charBoss],self,[new(9,800,801)]);
Check(charibert.Cues.Single(c=>c.Type=="tether").Text.Contains("あなた"));
charibert.Update(charRows,[],[charBoss],self,[new(9,801,800)]);
Check(charibert.Cues.Single(c=>c.Type=="tether").Text.Contains("あなた"));
charibert.Update(charRows,[],[charBoss],self,[new(9,801,802)]);
Check(charibert.Cues.All(c=>c.Type!="tether"));
charibert.Update(charRows,[],[charBoss,A(704,0x1059,0)],self);
Check(charibert.Cues.Any(c=>c.Type=="kill"&&c.Text.Contains("聖火")));
charibert.Update(charRows,[],[charBoss,A(704,0x1059,0,dead:true)],self);
Check(charibert.Cues.All(c=>c.Type!="kill"));
var bib=StartEncounter(31,0xE83,out var bibRows,out var bibBoss);
var orb=A(705,0x10C4,0,hostile:false) with {Entity=705};
bib.Update(bibRows,[],[bibBoss with {Invincible=true},A(706,0x10B7,0)],self);
Check(bib.Cues.Any(c=>c.Type=="kill"&&c.Text.Contains("64ページ"))&&bib.Cues.Any(c=>c.Type=="raidwide"&&c.Text.Contains("ボーンシェイカー")));
bib.Update(bibRows,[],[bibBoss with {Invincible=true},orb],self,[new(3,705,800)]);
Check(bib.Cues.Any(c=>c.Type=="tether"&&c.Text.Contains("あなたの光球")));
bib.Update(bibRows,[],[bibBoss with {Invincible=true},orb],self,[new(3,705,801)]);
Check(bib.Cues.Any(c=>c.Text.Contains("味方が光球を誘導中"))&&bib.Cues.All(c=>c.Type!="tether"));
bib.Update(bibRows,[],[bibBoss,orb],ally,[new(3,705,800)]);
Check(bib.Cues.All(c=>c.Type!="raidwide"));
bib.Update(bibRows,[],[bibBoss,orb],self);
Check(bib.Cues.Any(c=>c.Text.Contains("線でつながれた人")));
bib.Update(bibRows,[],[bibBoss],self);
Check(bib.Cues.Count==0);
bib.Update(bibRows,[],[bibBoss with {Cast=4163,CastTarget=800}],self);
Check(bib.Cues.Single(c=>c.Action==4163).Text.Contains("あなたに突進"));
bib.Clear();
Check(bib.Cues.Count==0);
Console.WriteLine($"PASS {n-contextStart}/{n-contextStart} source-checked contextual mechanic snapshots");

// BMR component-derived target semantics, independent of per-boss manual rules.
var generated=catalog.Duties.SelectMany(d=>catalog.Bosses(d)).SelectMany(s=>s.Cards.Where(c=>c.Targeted).Select(c=>(s,c))).ToArray();
Check(generated.Length>=350);
var genericTarget=generated.First(x=>x.s.Cfc==29&&x.c.Type=="spread");
var gt=StartEncounter(genericTarget.s.Cfc,genericTarget.s.Oid,out var gtRows,out var gtBoss);
gt.Update(gtRows,[],[gtBoss with {Cast=genericTarget.c.Action,CastTarget=800}],self);
Check(gt.Cues.Any(c=>c.Action==genericTarget.c.Action&&c.Text.Contains("あなた")));
gt.Update(gtRows,[],[gtBoss with {Cast=genericTarget.c.Action,CastTarget=801}],self);
Check(gt.Cues.Any(c=>c.Action==genericTarget.c.Action&&c.Text.Contains("対象者から")));
Console.WriteLine($"PASS generated BMR target semantics for {generated.Length} cards");

var merged=FantasiaCactbotCombat.Merge(
    [new(100,"spread","一般",10),new(200,"kill","検証済み",80,Contextual:true),new(300,"raidwide","別の技",10)],
    [new(100,"stack","cactbot",50,2),new(200,"spread","誤った重複",50,2)]);
Check(merged.Count==3&&merged.Any(x=>x.Action==100&&x.Text=="cactbot")&&merged.Any(x=>x.Action==200&&x.Text=="検証済み")&&merged.Any(x=>x.Action==300));
Check(FantasiaCactbotCombat.Merge([new(100,"spread","一般",10)],[]).Single().Text=="一般");
Console.WriteLine($"PASS cactbot-first merge and safe fallback");
