using Fantasia;
using System.Text.Json;
using System.Text.RegularExpressions;
var expectations=new Dictionary<string,string>{
    ["Pass the tether to a statue!"]="像に線を渡す！",
    ["Destroy fetters on Rin O'ra-Tia!"]="Rin O'ra-Tia の拘束具を壊す！",
    ["Destroy fetters on 星空 しずく!"]="星空 しずく の拘束具を壊す！",
    ["Destroy fetters on $1 {0}!"]="$1 {0} の拘束具を壊す！",
    ["Spread!"]="散開！",
    ["Stack!"]="頭割り！",
    ["GTFO from aoe!"]="攻撃範囲外へ！",
    ["Get hit by AOE!"]="範囲攻撃を受ける！",
    ["Move!"]="移動！",
    ["Don't move!"]="動かない！",
    ["Raidwide"]="全体攻撃",
    ["Raidwides"]="全体攻撃が複数回",
    ["Spread and avoid the cone!"]="散開して、扇範囲を避ける！",
    ["Spread and get hit by the cone!"]="散開して、扇範囲を受ける！",
    ["Stack middle for chains!"]="鎖に備えて中央に集合！",
    ["Raidwide 3.2s left"]="全体攻撃（残り3.2秒）",
    ["Raidwide 3,2s left"]="全体攻撃（残り3,2秒）",
    ["Raidwide x5"]="全体攻撃 5 回",
    ["Tankbuster x3"]="タンク強攻撃 3 回",
    ["Clone HP: -1.2%, distance: 3,75, check in 0.2s"]="分身HP差：-1.2%　距離：3,75　判定まで0.2秒",
    ["Leave unsafe area! 3.1s until activation."]="危険範囲から離れる！発動まで3.1秒",
    ["Go west!"]="西へ！",
    ["Move CCW"]="反時計回りに移動",
    ["Move into spread cone!"]="散開の扇範囲に入る！",
    ["Move out of spread cone!"]="散開の扇範囲から出る！",
    ["Soak assigned tower (Left)!"]="担当の塔（左）に入る！",
    ["Soak assigned tower (Right)!"]="担当の塔（右）に入る！",
    ["Rotation: CW"]="回転：時計回り",
    ["NAUR: bait cone N (A), then pair up CCW"]="NAUR：北 (A)に扇範囲を誘導し、反時計回りにペア頭割り",
    ["NAUR: puddles, drop 3 at SW (4), then meet your south group"]="NAUR：床範囲、3回目を南西 (4)に捨て、南の自グループへ合流",
    ["Aim the cone at your back away!"]="扇範囲を自分の後ろ側、外へ向ける！",
    ["NAUR: knockback, left side facing Gaia, don't get knocked into the wall"]="NAUR：ノックバック、ガイアに向かって左側、壁に吹き飛ばされない位置へ",
    ["NAUR: fill E; lightning: N bait, fire: stack behind tether"]="NAUR：東側を補充、雷は北へ誘導、火は線の後ろで頭割り",
    ["Unknown new instruction behind tether"]="Unknown new instruction behind tether",
    ["NAUR: your turn, front of the right (dark) group"]="NAUR：自分の番、右（闇）グループの前へ",
    ["SPREAD West (Max Melee)!"]="西側に散開（最大近接距離）！",
    ["STACK North!"]="北側に頭割り！",
    ["NAUR: tethered, take the south stack"]="NAUR：線あり、南の頭割りを受ける",
    ["Unknown mechanic: Flare? 8.4s left"]="Unknown mechanic: Flare? 8.4s left",
    ["Do not Destroy fetters on Rin!"]="Do not Destroy fetters on Rin!",
    ["Someone will reflect all mind damage!"]="Someone will reflect all mind damage!",
    ["新しい仕掛け！"]="新しい仕掛け！",
    ["Rin O'ra-Tia is immune to magic damage! (Destroy crystal to remove buff)"]="Rin O'ra-Tia に魔法攻撃は無効！（クリスタルを壊して強化を解除）",
    [""]= "",
    [new string('x',5000)]=new string('x',5000),
};
foreach(var (raw,expected) in expectations)
{
 var actual=BmrHintLocalization.Translate(raw);
 if(actual!=expected)throw new Exception($"{raw} => {actual}, expected {expected}");
}
Console.WriteLine($"PASS {expectations.Count} direct entry tests: exact, names/unicode/$/braces, numbers, opposing directions and unknown fallback.");
// Exercise every curated template using constrained slot values. This catches damaged regex/data
// definitions even when the source coverage auditor did not sample a specific form.
using var dictStream=typeof(BmrHintLocalization).Assembly.GetManifestResourceStream("Fantasia.BmrHintsJa")!;
var data=JsonDocument.Parse(dictStream).RootElement;
var defs=data.GetProperty("dynamic").EnumerateArray().ToArray();
foreach(var def in defs){
 var pat=def.GetProperty("pattern").GetString()!;var input=Regex.Replace(pat,@"\{(\d+):(\w+)\}",m=>m.Groups[2].Value switch{
   "n"=>"4.2","name"=>"Rin O'ra-Fi","cw"=>"CCW","dir"=>"SW","side"=>"right","spot"=>"front","loc"=>"NE (2)","role"=>"Tanks/Healers","action"=>"spread","accept"=>"out of",_=>"X"
 });
 var actual=BmrHintLocalization.Translate(input);
 if(actual==input)throw new Exception("Curated template failed: "+pat+" => "+input);
 if(input.Contains("Rin O'ra-Fi")&&!actual.Contains("Rin O'ra-Fi",StringComparison.Ordinal))throw new Exception("Name lost: "+pat);
 if(input.Contains("4.2")&&!actual.Contains("4.2",StringComparison.Ordinal))throw new Exception("Numeric value lost: "+pat);
}
Console.WriteLine($"PASS {defs.Length} individual authored dynamic templates (representative formatted values).");
var typical=new[]{"Raidwide","Pass the tether to a statue!","Destroy fetters on Rin O'ra-Tia!","Stack!","Raidwide 3.2s left"};
foreach(var v in typical)BmrHintLocalization.Translate(v);
var perf=System.Diagnostics.Stopwatch.StartNew();int renderedLength=0;
for(int i=0;i<100000;i++)renderedLength+=BmrHintLocalization.Translate(typical[i%typical.Length]).Length;
Console.WriteLine($"100000 warmed display lookups: {perf.Elapsed.TotalMilliseconds:F2} ms (sum {renderedLength}, not an in-game benchmark).");
if(args.Length==0)return;
var d=JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
var fixedRows=d.GetProperty("fixedRows").EnumerateArray().Select(x=>x.GetString()!).ToArray();
var missing=fixedRows.Where(t=>BmrHintLocalization.Translate(t)==t).ToList();
var full=new List<string>();var partial=new List<string>();var unsupported=new List<string>();
int samples=0,covered=0,alteredTokens=0;
var uncoveredSamples=new List<object>();
foreach(var row in d.GetProperty("dynamicRows").EnumerateArray()){
 var expr=row.GetProperty("expression").GetString()!;int n=0,done=0;
 foreach(var s in row.GetProperty("samples").EnumerateArray()){
   var input=s.GetProperty("Text").GetString()!;var result=BmrHintLocalization.Translate(input);n++;samples++;
   if(result==input){uncoveredSamples.Add(new{expr,input});continue;}
   done++;covered++;
   foreach(var slot in s.GetProperty("Slots").EnumerateArray()){
    var check=slot.GetString()!;
    // Every opaque name and numerical sentinel must survive unless it was a known translated direction/option.
    if((Regex.IsMatch(check,@"^[+\-]?[0-9]+(?:[.,][0-9]+)?$")||check.StartsWith("Rin O'ra-")||check.StartsWith("蒼月 なまえ"))&&!result.Contains(check,StringComparison.Ordinal)){
     alteredTokens++;Console.WriteLine($"TOKEN LOSS {input} => {result} slot={check}");
    }
   }
 }
 if(n>0&&done==n)full.Add(expr);else if(done>0)partial.Add(expr);else unsupported.Add(expr);
}
var summary=new{literalUnique=fixedRows.Length,literalChanged=fixedRows.Length-missing.Count,missing,interpolationExpressions=full.Count+partial.Count+unsupported.Count,allSamplesRecognized=full.Count,someSamplesRecognized=partial.Count,noSamplesRecognized=unsupported.Count,samples,translatedSamples=covered,numericOrNameSampleLosses=alteredTokens,uncoveredSamples,full,partial,unsupported};
if(args.Length>1)File.WriteAllText(args[1],JsonSerializer.Serialize(summary,new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping})+"\n");
Console.WriteLine($"Fixed {summary.literalChanged}/{summary.literalUnique}; interpolation samples {covered}/{samples}; expression shapes full {full.Count} partial {partial.Count} unsupported {unsupported.Count}. Token losses {alteredTokens}. Opaque slot content may still be English.");
if(missing.Count>0||alteredTokens>0)throw new Exception("Coverage or data preservation regression.");
