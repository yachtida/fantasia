using Fantasia;
using System.IO.Compression;
int n=0;
void Check(bool ok){n++;if(!ok)throw new Exception($"Cactbot check {n} failed");}
string ts="""
const triggerSet = {
  zoneId: ZoneId.ExampleZone,
  timelineFile: 'example.txt',
  timelineTriggers: [
    {
      id: 'Example Test',
      regex: /Test Attack/,
      beforeSeconds: 5,
      response: Responses.tankCleave(),
    },
  ],
  triggers: [
    {
      id: 'Example AoE',
      type: 'StartsUsing',
      netRegex: { id: ['A123', 'A124'], source: 'Example Boss', capture: false },
      response: Responses.aoe(),
    },
    {
      id: 'Example Dynamic Ignored',
      type: 'StartsUsing',
      netRegex: { id: 'B123' },
      condition: (data) => data.phase === 2,
      response: Responses.spread(),
    },
    {
      id: 'Example Plain Japanese',
      type: 'StartsUsing',
      netRegex: { id: 'C123' },
      infoText: (_data, _matches, output) => output.text!(),
      outputStrings: {
        text: {
          en: 'Move away from the crystal',
          ja: '結晶から離れる',
        },
      },
    },
    {
      id: 'Example Marker',
      type: 'HeadMarker',
      netRegex: { id: '003E' },
      condition: Conditions.targetIsYou(),
      response: Responses.spread(),
    },
    {
      id: 'Example Delayed',
      type: 'StartsUsing',
      netRegex: { id: 'D123' },
      delaySeconds: 2,
      response: Responses.getOut(),
    },
    {
      id: 'Example Other Predicate',
      type: 'StartsUsing',
      netRegex: { id: 'E123', target: 'Different' },
      response: Responses.getIn(),
    },
    {
      id: 'Example Regex Id',
      type: 'StartsUsing',
      netRegex: { id: 'A[0-9A-F]{3}' },
      response: Responses.getOut(),
    },
    {
      id: 'Example JS Ignore',
      type: 'StartsUsing',
      netRegex: { id: 'F123' },
      infoText: (data, matches, output) => {
        return output.text!({ player: matches.target });
      },
      outputStrings: {
        text: {
          ja: '動的な出力',
        },
      },
    },
  ],
};
""";
string timeline="""
0.0 "--sync--" Ability { id: "1234", source: "Example Boss" }
5.0 "Test Attack" Ability { id: "ABCD", source: "Example Boss" }
6.0 "Other Attack" # Ability { id: "1235" }
""";
var hints=CactbotStaticImport.ParseZone(ts,timeline);
Console.WriteLine(string.Join("\n",hints.Select(h=>$"{h.Action:X} {h.Source} {h.Live} {h.Text}")));
Check(hints.Count==7);
Check(hints.Count(h=>h.Live)==5);
Check(hints.Any(h=>h.Action==0xA123&&h.Type=="raidwide"&&h.Source=="Example Boss"&&h.Live));
Check(hints.Any(h=>h.Action==0xA124&&h.Live));
Check(hints.Any(h=>h.Action==0xABCD&&!h.Live));
Check(hints.Any(h=>h.Action==0xC123&&h.Text=="結晶から離れる"&&h.Live));
Check(hints.Any(h=>h.Action==0&&h.Label=="頭上マーカー"&&h.Live&&h.Text.StartsWith("対象の場合")));
Check(hints.Any(h=>h.Action==0xD123&&h.Live));
Check(hints.Any(h=>h.Action==0xE123&&!h.Live));
Check(!hints.Any(h=>h.Action==0xB123||h.Action==0xF123||h.Action==0x1234||h.Action==0x1235));
Check(CactbotStaticImport.ParseZone(ts.Replace("  zoneId:", "  comments: {\n    en: 'pre-6.2 rework',\n  },\n  zoneId:"),timeline).Count==0);
var conflicts=CactbotStaticImport.ParseZone(ts.Replace("id: 'C123'","id: 'A123', source: 'Example Boss'"),timeline);
Check(conflicts.Where(h=>h.Action==0xA123).Count(h=>h.Live)==2);
var zones=CactbotStaticImport.ParseZones("const data = {\n  'ExampleZone': 123,\n  'OtherZone': 456,\n};");
Check(zones.Count==2&&zones["ExampleZone"]==123);
using var mem=new MemoryStream();
using(var zip=new ZipArchive(mem,ZipArchiveMode.Create,true))
{
    void Add(string path,string text)
    {using var writer=new StreamWriter(zip.CreateEntry("source/"+path).Open());writer.Write(text);}
    Add("LICENSE","Apache License");
    Add("resources/zone_id.ts","const data = {\n  'ExampleZone': 123,\n};");
    Add("ui/raidboss/data/03-hw/dungeon/example.ts",ts);
    Add("ui/raidboss/data/03-hw/dungeon/example.txt",timeline);
    Add("ui/raidboss/data/99-custom/custom/example.ts",ts);
}
mem.Position=0;
using(var zip=new ZipArchive(mem,ZipArchiveMode.Read,true))
{
    var index=CactbotStaticImport.Parse(zip);
    Check(index.ZoneCount==1&&index.HintCount==7&&index.LiveCount==5&&index.FileCount==1);
    Check(index.ForZone(456).Count==0);
    Check(index.ForZone(123).Any(h=>h.Action==0xC123));
}

// Reusable upstream-like rule fixtures; use the same importer and engine as the plugin.
var extra="""
const triggerSet = {
  zoneId: ZoneId.ExampleZone,
  triggers: [
    {
      id: 'Personal tether',
      type: 'Tether',
      netRegex: { id: '0009' },
      condition: Conditions.targetIsYou(),
      durationSeconds: 4,
      suppressSeconds: 6,
      response: Responses.breakChains(),
    },
    {
      id: 'Status gain',
      type: 'GainsEffect',
      netRegex: { effectId: '123' },
      condition: Conditions.targetIsYou(),
      delaySeconds: 1,
      response: Responses.getOut(),
    },
    {
      id: 'Status lose',
      type: 'LosesEffect',
      netRegex: { effectId: '123' },
      condition: Conditions.targetIsYou(),
      response: Responses.getIn(),
    },
    {
      id: 'Kill add',
      type: 'AddedCombatant',
      netRegex: { npcBaseId: '4185' },
      response: Responses.killAdds(),
    },
    {
      id: 'Kill by name',
      type: 'AddedCombatant',
      netRegex: { name: 'Flame' },
      response: Responses.killAdds(),
    },
    {
      id: 'Personal stack',
      type: 'StartsUsing',
      netRegex: { id: '2000', source: 'Boss' },
      response: Responses.stackMarkerOn('alert'),
    },
    {
      id: 'Role gated',
      type: 'Ability',
      netRegex: { id: '2001' },
      condition: (data) => data.role === 'healer',
      response: Responses.aoe(),
    },
    {
      id: 'Other target',
      type: 'StartsUsing',
      netRegex: { id: '2002' },
      condition: Conditions.targetIsNotYou(),
      response: Responses.getIn(),
    },
    {
      id: 'Unknown dynamic timer',
      type: 'StartsUsing',
      netRegex: { id: '9999' },
      delaySeconds: (data) => data.phase,
      response: Responses.getIn(),
    },
    {
      id: 'Cannot capture target',
      type: 'Tether',
      netRegex: { id: '1234', capture: false },
      condition: Conditions.targetIsYou(),
      response: Responses.breakChains(),
    },
  ],
};
""";
var rules=CactbotStaticImport.ParseZone(extra,"");
Check(rules.Count==10&&rules.Count(h=>h.Live)==8);
Check(rules.Any(h=>h.Rule is {Event:CactbotEventKind.AddedBase,Match:4185}));
Check(rules.Any(h=>h.Rule is {Event:CactbotEventKind.AddedNameText}&&h.Source=="Flame"));
Check(!CactbotStaticImport.ParseZone(ts+"\nconst decOffset = 0;",timeline).Any(h=>h.Rule?.Event==CactbotEventKind.HeadMarker));
var engine=new CactbotRuleEngine();
var me=new CactbotContext(100,4,24);
CactbotSignal Signal(CactbotEventKind e,uint id,ulong src=1,ulong target=100,string name="Boss",bool party=true,float remaining=3)
    =>new(e,id,src,target,name,true,party,remaining);
var presence=Signal(CactbotEventKind.Presence,1,100,0);
engine.SetRules(123,1,rules.Concat(hints).ToArray());
Check(engine.Update(0,me,false,[presence],[]).Count==0);
var tether=Signal(CactbotEventKind.Tether,9);
var gain=Signal(CactbotEventKind.Gain,0x123);
Check(engine.Update(100,me,true,[presence,tether,gain],[]).Any(n=>n.Text.Contains("線")));
Check(!engine.Update(1000,me,true,[presence,tether,gain],[]).Any(n=>n.Text=="敵から離れる。"));
Check(engine.Update(1100,me,true,[presence,tether,gain],[]).Any(n=>n.Text=="敵から離れる。"));
Check(engine.Update(1200,me,true,[presence,tether],[]).Any(n=>n.Text=="敵に近づく。"));
Check(engine.Update(2000,me,true,[presence],[]).Count>0);
Check(engine.Update(5000,me,true,[presence,tether],[]).All(n=>!n.Text.Contains("線"))); // suppressed repeat
Check(engine.Update(6000,me,true,[presence],[]).Count==0);
Check(engine.Update(6200,me,true,[presence,tether],[]).Any(n=>n.Text.Contains("線")));
engine.Clear();
engine.Update(0,me,false,[presence],[]);
Check(engine.Update(100,me,true,[presence,Signal(CactbotEventKind.AddedBase,4185)],[]).Any(n=>n.Type=="kill"));
engine.Clear();engine.Update(0,me,false,[presence],[]);
Check(engine.Update(100,me,true,[presence,Signal(CactbotEventKind.AddedNameText,1,name:"Flame")],[]).Any(n=>n.Type=="kill"));
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0x2000)],[]).Single().Text.Contains("あなた"));
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0x2000,target:101)],[]).Single().Text.Contains("対象に集合"));
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0x2000,name:"Different")],[]).Count==0);
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0x2002,target:101)],[]).Count==1);
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0x2002,target:999,party:false)],[]).Count==0);
engine.Clear();
Check(engine.Update(0,me,true,[],[Signal(CactbotEventKind.Ability,0x2001)]).Any(n=>n.Type=="raidwide"));
engine.Clear();
Check(engine.Update(0,new(100,2,20),true,[],[Signal(CactbotEventKind.Ability,0x2001)]).Count==0);
engine.Clear();
Check(engine.Update(0,me,true,[],[Signal(CactbotEventKind.HeadMarker,0x3E)]).Any(n=>n.Type=="spread"));
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0xD123)],[]).Count==0);
Check(engine.Update(2000,me,true,[],[]).Any(n=>n.Text=="敵から離れる。"));
engine.Clear();
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0xA123,remaining:6,name:"Example Boss")],[]).Single().Remaining==6);
Check(engine.Update(100,me,true,[],[]).Count==0); // cancelled cast
engine.SetRules(123,2,conflicts);
Check(engine.Update(0,me,true,[Signal(CactbotEventKind.Cast,0xA123,name:"Example Boss")],[]).Count==0);
engine.SetRules(125,2,rules);
Check(engine.Update(100,me,false,[],[]).Count==0);
Console.WriteLine($"PASS {n}/{n} importer and event replay checks");
if(args.Length>0)
{
    using var zip=ZipFile.OpenRead(args[0]);
    var index=CactbotStaticImport.Parse(zip);
    Check(index.ZoneCount>=30&&index.HintCount>=100&&index.LiveCount>=50);
    Console.WriteLine($"Upstream actual archive: {index.ZoneCount} zones, {index.HintCount} hints, {index.LiveCount} executable event rules, {index.FileCount} files, skipped {index.Skipped}");
}
Console.WriteLine($"PASS {n}/{n} cactbot reusable trigger checks");
