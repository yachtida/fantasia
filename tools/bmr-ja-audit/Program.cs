using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.Json;
var srcRoot=Path.Combine(args[0],"BossMod");
var fixedRows=new SortedSet<string>(StringComparer.Ordinal);
var dynamicRows=new SortedDictionary<string, List<Sample>>(StringComparer.Ordinal);
var otherRows=new SortedSet<string>(StringComparer.Ordinal);
var count=new Dictionary<string,int>();
foreach(var p in Directory.EnumerateFiles(srcRoot,"*.cs",SearchOption.AllDirectories)){
 var s=File.ReadAllText(p);if(!s.Contains("hints.Add("))continue;
 var ast=CSharpSyntaxTree.ParseText(s);
 foreach(var i in ast.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()){
  if(i.Expression.ToString()!="hints.Add"||i.ArgumentList.Arguments.Count==0)continue;
  var m=i.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
  if(m==null||!m.ParameterList.Parameters.Any(p=>p.Identifier.Text=="hints"&&(p.Type?.ToString() is "TextHints" or "GlobalHints")))continue;
  var a=i.ArgumentList.Arguments[0].Expression;Walk(a);
 }
 void Walk(ExpressionSyntax e){
  if(e is ConditionalExpressionSyntax q){Walk(q.WhenTrue);Walk(q.WhenFalse);return;}
  if(e is SwitchExpressionSyntax sw){foreach(var a in sw.Arms)Walk(a.Expression);return;}
  if(e is LiteralExpressionSyntax l&&l.Token.Value is string){fixedRows.Add(l.Token.ValueText);Increment("literal");return;}
  if(e is InterpolatedStringExpressionSyntax it){Increment("interpolation");Dynamic(it);return;}
  if(e is BinaryExpressionSyntax b&&b.Kind()==SyntaxKind.AddExpression&&b.Left is LiteralExpressionSyntax ls&&ls.Token.Value is string&&b.Right is InterpolatedStringExpressionSyntax rhs){Increment("concatenatedInterpolation");Dynamic(rhs,ls.Token.ValueText);return;}
  otherRows.Add(e.ToString());Increment("other");
 }
 void Dynamic(InterpolatedStringExpressionSyntax i,string prefix=""){
  var key=(prefix==""?"":prefix+" + ")+i.ToString();
  if(!dynamicRows.TryGetValue(key,out var samples)){
   dynamicRows[key]=samples=[];
   for(int pass=0;pass<2;pass++)foreach(var s in Expand(i,pass))samples.Add(new(prefix+s.Text,s.Slots));
   if(samples.Count==0)otherRows.Add(key);
  }
 }
 void Increment(string k){count[k]=count.GetValueOrDefault(k)+1;}
}
var json=JsonSerializer.Serialize(new {count,fixedRows,dynamicRows=dynamicRows.Select(p=>new{expression=p.Key,samples=p.Value.DistinctBy(s=>s.Text)}),otherRows},new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
File.WriteAllText(args[1],json+"\n");
Console.WriteLine($"Direct human hint literals {fixedRows.Count}; interpolated expressions {dynamicRows.Count}; other expressions {otherRows.Count}.");

static List<Sample> Expand(InterpolatedStringExpressionSyntax i,int pass){
 List<Sample> accum=[new("",[])];int k=0;
 foreach(var c in i.Contents){
  if(c is InterpolatedStringTextSyntax t){foreach(var a in accum.ToArray()){accum[accum.IndexOf(a)]=a with{Text=a.Text+t.TextToken.ValueText.Replace("{{","{").Replace("}}","}")};}continue;}
  if(c is not InterpolationSyntax v)continue;
  string[] variants=Values(v.Expression, pass,k,v.FormatClause?.FormatStringToken.ValueText);
  if(variants.Length==0)return [];
  accum=accum.SelectMany(a=>variants.Select(s=>new Sample(a.Text+s,[..a.Slots,s]))).Take(24).ToList();k++;
 }
 return accum;
}
static string[] Values(ExpressionSyntax expr,int pass,int k,string? fmt=null){
 if(expr is ParenthesizedExpressionSyntax p)return Values(p.Expression,pass,k,fmt);
 if(expr is LiteralExpressionSyntax l&&l.Token.Value is string)return[l.Token.ValueText];
 if(expr is LiteralExpressionSyntax n&&n.Token.Value!=null)return[n.Token.ValueText];
 if(expr is PostfixUnaryExpressionSyntax pf&&pf.Kind()==SyntaxKind.SuppressNullableWarningExpression)return Values(pf.Operand,pass,k,fmt);
 if(expr is ConditionalExpressionSyntax q)return [..Values(q.WhenTrue,pass,k,fmt),..Values(q.WhenFalse,pass,k,fmt)];
 if(expr is SwitchExpressionSyntax s)return s.Arms.SelectMany(a=>Values(a.Expression,pass,k,fmt)).Distinct().ToArray();
 if(expr is InterpolatedStringExpressionSyntax it)return Expand(it,pass).Select(x=>x.Text).ToArray();
 if(expr is BinaryExpressionSyntax add&&add.Kind()==SyntaxKind.AddExpression&&(add.Left is LiteralExpressionSyntax lit&&lit.Token.Value is string))return Values(add.Left,pass,k).SelectMany(a=>Values(add.Right,pass,k+1).Select(b=>a+b)).ToArray();
 // Distinct sentinels; don't imply any actual snapshot/game state. Two samples per opaque slot.
 // This is format-path coverage, not correctness of arbitrary calculated values.
 string input=expr.ToString();
 if(expr is IdentifierNameSyntax id){
  // Lexically enclosing preceding declarations only; sample string-literal branch values, never execute upstream code.
  foreach(var block in expr.Ancestors().OfType<BlockSyntax>()){
   var decl=block.Statements.OfType<LocalDeclarationStatementSyntax>().Where(st=>st.SpanStart<expr.SpanStart).SelectMany(st=>st.Declaration.Variables).LastOrDefault(v=>v.Identifier.Text==id.Identifier.Text);
   if(decl!=null){if(decl.Initializer is { } init&&Choice(init.Value) is { Length:>0 } v)return v;break;}
  }
 }
 if(input=="state.Tether")return pass==0?["Near"]:["Far"];
 if(input=="Name(direction)")return pass==0?["north","east"]:["south","west"];
 if(input=="Hint")return pass==0?["Raidwide"]:["Unknown new instruction"];
 if(input=="currentTowerSet")return pass==0?["4","8"]:["1","2"];
 
 // Confirmed via FRUNaur.Direction/ClockSpot in the pinned source: cardinal/diagonal and associated waymark.
 if(input.StartsWith("FRUNaur.Direction("))return pass==0?["N (A)","SW (4)","center"]:["E (B)","NE (2)"];
 if(input.StartsWith("FRUNaur.ClockSpot("))return pass==0?["N (A)","SW (4)","?"]:["E (B)","NE (2)"];
 // Pinned DirectedGrotesquerie._sides array.
 if(input=="_sides[side]")return pass==0?["front","right"]:["back","left"];
 // The C# bit mask and numeric variable expressions preserve number formats.
 if(input.Contains(" & 0xFF")||input=="_remaining"||input is "westWeight" or "eastWeight")return[(pass==0?3+k:42+k).ToString()];
 
 // Formats / obviously numeric fields and arithmetic.
 if(fmt!=null){
  int digits=fmt.ToLowerInvariant().StartsWith("f")&&fmt.Length>1&&char.IsDigit(fmt[1])?fmt[1]-'0':1;
  var number=(k+3).ToString()+ (digits>0?(pass==0?".":",")+new string((char)('1'+k%8),digits):"");return[number];
 }
 if(input.Contains(".Name")||input is "name" or "label")return[pass==0?$"Rin O'ra-{k}":$"蒼月 なまえ{k}"];
 if(input.Contains("string.Join")||input is "sb")return [pass==0?$"A{k}, B{k}":$"X{k} -> Y{k}"];
 if(input.Contains("Order",StringComparison.OrdinalIgnoreCase)||input.Contains("count",StringComparison.OrdinalIgnoreCase)||input.Contains("stacks",StringComparison.OrdinalIgnoreCase)||input.Contains("Num",StringComparison.OrdinalIgnoreCase)||input.Contains("Group",StringComparison.OrdinalIgnoreCase)||input.Contains("TotalSeconds")||input.Contains("left",StringComparison.OrdinalIgnoreCase)||input.Contains(" * ")||input.Contains(" + ")||input.Contains(" - ")||input.Contains("Distance")||input is "max" or "dist" or "delta" or "own" or "inside" or "remaining" or "difference" or "checkIn")return[(pass==0?3+k:42+k).ToString()];
 return[pass==0?$"VALUE{(char)('A'+k)}":$"Unmapped-{(char)('A'+k)}"];
}
static string[]? Choice(ExpressionSyntax n){
 if(n is ParenthesizedExpressionSyntax p)return Choice(p.Expression);
 if(n is LiteralExpressionSyntax l&&l.Token.Value is string)return[l.Token.ValueText];
 if(n is ConditionalExpressionSyntax c){var a=Choice(c.WhenTrue);var b=Choice(c.WhenFalse);return a!=null&&b!=null?[..a,..b]:null;}
 if(n is SwitchExpressionSyntax sw){var a=sw.Arms.Select(x=>Choice(x.Expression)).ToArray();return a.All(x=>x!=null)?a.SelectMany(x=>x!).ToArray():null;}
 return null;
}
record Sample(string Text,string[] Slots);
