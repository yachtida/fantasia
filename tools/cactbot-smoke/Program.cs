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
Check(hints.Count(h=>h.Live)==3);
Check(hints.Any(h=>h.Action==0xA123&&h.Type=="raidwide"&&h.Source=="Example Boss"&&h.Live));
Check(hints.Any(h=>h.Action==0xA124&&h.Live));
Check(hints.Any(h=>h.Action==0xABCD&&!h.Live));
Check(hints.Any(h=>h.Action==0xC123&&h.Text=="結晶から離れる"&&h.Live));
Check(hints.Any(h=>h.Action==0&&h.Label=="頭上マーカー"&&!h.Live&&h.Text.StartsWith("対象の場合")));
Check(hints.Any(h=>h.Action==0xD123&&!h.Live));
Check(hints.Any(h=>h.Action==0xE123&&!h.Live));
Check(!hints.Any(h=>h.Action==0xB123||h.Action==0xF123||h.Action==0x1234||h.Action==0x1235));
Check(CactbotStaticImport.ParseZone(ts.Replace("  zoneId:", "  comments: {\n    en: 'pre-6.2 rework',\n  },\n  zoneId:"),timeline).Count==0);
var conflicts=CactbotStaticImport.ParseZone(ts.Replace("id: 'C123'","id: 'A123', source: 'Example Boss'"),timeline);
Check(conflicts.Where(h=>h.Action==0xA123).All(h=>!h.Live));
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
    Check(index.ZoneCount==1&&index.HintCount==7&&index.LiveCount==3&&index.FileCount==1);
    Check(index.ForZone(456).Count==0);
    Check(index.ForZone(123).Any(h=>h.Action==0xC123));
}
if(args.Length>0)
{
    using var zip=ZipFile.OpenRead(args[0]);
    var index=CactbotStaticImport.Parse(zip);
    Check(index.ZoneCount>=30&&index.HintCount>=100&&index.LiveCount>=50);
    Console.WriteLine($"Upstream actual archive: {index.ZoneCount} zones, {index.HintCount} hints, {index.LiveCount} simple cast hints, {index.FileCount} files, skipped {index.Skipped}");
}
Console.WriteLine($"PASS {n}/{n} cactbot static import checks");
