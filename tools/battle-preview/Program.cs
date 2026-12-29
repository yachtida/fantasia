using System.IO.Compression;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Extract only known literal human-facing hint text from the exact stable BMR
// source. A sample does not say the callback is active, condition true, mechanic
// ordered relative to other samples, or even current in a newer version.
if(args.Length!=3)throw new Exception("Usage: <BMR stable source root> <catalog-ja.json.gz> <output.json.gz>");
const string Revision="2851935a97a0774b7a75a91376ec883aa4c65d36";
using var gzip=new GZipStream(File.OpenRead(args[1]),CompressionMode.Decompress);
using var catalog=JsonDocument.Parse(gzip);
// Only explicitly audited base classes from the pinned source. Never infer a
// BMR notification from an action name, shape, static card or arbitrary method.
var components=Path.Combine(args[0],"BossMod","Encounters","Components");
void Require(string file,string snippet)
{
    if(!File.ReadAllText(Path.Combine(components,file)).Contains(snippet,StringComparison.Ordinal))
        throw new Exception("Upstream component contract changed: "+file+" "+snippet);
}
Require("GenericAOEs.cs","string warningText = \"GTFO from aoe!\"");
Require("GenericAOEs.cs","hints.Add(WarningText)");
Require("UnavoidableDamage.cs","string hint = \"Raidwide\"");
Require("UnavoidableDamage.cs","string hint = \"Tankbuster\"");
Require("StackSpread.cs","const string StackHint = \"Stack!\"");
Require("StackSpread.cs","hints.Add(\"Spread!\", inDanger)");
Require("StackSpread.cs","hints.Add(\"GTFO from spreads!\")");
Require("StackSpread.cs","hints.Add(StackHint, false)");
Require("Knockback.cs","hints.Add(\"About to be knocked into danger!\")");
Require("BaitAway.cs","hints.Add(\"GTFO from baited aoe!\")");
var result=new SortedDictionary<string,Hint[]>();
int matched=0,skipped=0,nonEmpty=0;
foreach(var stage in catalog.RootElement.GetProperty("modules").EnumerateArray())
{
    if(!stage.TryGetProperty("source",out var src)||!stage.TryGetProperty("module",out var mod))continue;
    string file=Path.Combine(args[0],src.GetString()??""),module=mod.GetString()??"";
    if(!File.Exists(file)||!module.StartsWith("BossMod.",StringComparison.Ordinal)){skipped++;continue;}
    var root=CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
    // Do not attribute helper callbacks from one encounter to another encounter
    // in a shared source file. Verify path, exact short module class, and CFC.
    var declarations=root.DescendantNodes().OfType<ClassDeclarationSyntax>()
        .SelectMany(c=>c.AttributeLists.SelectMany(l=>l.Attributes)
            .Where(a=>a.Name.ToString() is "ModuleInfo" or "ModuleInfoAttribute").Select(a=>(Class:c,Attribute:a))).ToArray();
    if(declarations.Length!=1||declarations[0].Class.Identifier.Text!=module.Split('.').Last()){skipped++;continue;}
    var group=declarations[0].Attribute.ArgumentList?.Arguments.FirstOrDefault(a=>a.NameEquals?.Name.Identifier.Text=="GroupID");
    if(group?.Expression is not LiteralExpressionSyntax n||Numeric(n)!=stage.GetProperty("cfc").GetUInt32()){skipped++;continue;}
    var ns=declarations[0].Class.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
    if(ns+"."+declarations[0].Class.Identifier.Text!=module){skipped++;continue;}
    matched++;
    List<Hint> hints=[];
    foreach(var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i=>i.Expression.ToString()=="hints.Add"&&i.ArgumentList.Arguments.Count>0))
    {
        var method=call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var p=method?.ParameterList.Parameters.FirstOrDefault(p=>p.Identifier.Text=="hints"&&(p.Type?.ToString() is "TextHints" or "GlobalHints"));
        if(p==null)continue;
        bool global=p.Type!.ToString()=="GlobalHints";bool risk=!global;
        // Skip data-dependent severity rather than pretending to know its value.
        if(!global&&call.ArgumentList.Arguments.Count>1)
        {
            var expr=call.ArgumentList.Arguments[1].Expression;
            if(expr is not LiteralExpressionSyntax l||l.Token.Value is not bool b)continue;
            risk=b;
        }
        foreach(string text in Fixed(call.ArgumentList.Arguments[0].Expression))
            if(!string.IsNullOrWhiteSpace(text)&&text.Length<=500)hints.Add(new(text,global,risk));
    }
    var actions=root.DescendantNodes().OfType<EnumDeclarationSyntax>().Where(e=>e.Identifier.Text=="AID").SelectMany(e=>e.Members)
        .Where(m=>m.EqualsValue?.Value is LiteralExpressionSyntax).GroupBy(m=>m.Identifier.Text)
        .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>Numeric((LiteralExpressionSyntax)g.First().EqualsValue!.Value));
    foreach(var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
    {
        // A component overriding the human hint method can replace its default
        // output; its direct fixed literals above remain valid examples.
        if(cls.Members.OfType<MethodDeclarationSyntax>().Any(m=>m.Identifier.Text is "AddHints" or "AddGlobalHints"))continue;
        var basis=cls.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault();
        if(basis==null)continue;
        string type=basis.Type.ToString();
        if(!type.StartsWith("Components.",StringComparison.Ordinal))continue;
        var ids=basis.ArgumentList.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(m=>m.Expression.ToString()=="AID").Select(m=>actions.GetValueOrDefault(m.Name.Identifier.Text))
            .Where(id=>id!=0).Distinct().ToArray();
        // If the source itself names the action with its exact ID, attach it
        // as a preview label. Do not add action parameters to the warning text.
        void Sample(string text,bool global,bool risk)
        {
            foreach(var id in ids.Length==0?[0u]:ids)hints.Add(new(text,global,risk,id));
        }
        string? CastHint(string fallback)
        {
            var args=basis.ArgumentList.Arguments;
            var named=args.FirstOrDefault(a=>a.NameColon?.Name.Identifier.Text=="hint");
            if(named!=null)return named.Expression is LiteralExpressionSyntax l&&l.Token.Value is string lit?lit:null;
            var positional=args.Where(a=>a.NameColon==null).ToArray();
            if(positional.Length==2)return fallback;
            return positional.Length>=3&&positional[2].Expression is LiteralExpressionSyntax t&&t.Token.Value is string v?v:null;
        }
        switch(type)
        {
            case "Components.SimpleAOEs":case "Components.SimpleAOEGroups":
                Sample("GTFO from aoe!",false,true);break;
            case "Components.GenericAOEs":
                // Default text or explicit string only; a computed/custom warning stays unevaluated.
                var warning=basis.ArgumentList.Arguments.FirstOrDefault(a=>a.NameColon?.Name.Identifier.Text=="warningText");
                var pos=basis.ArgumentList.Arguments.Where(a=>a.NameColon==null).ToArray();
                var expr=warning?.Expression??(pos.Length>=3?pos[2].Expression:null);
                if(expr==null)Sample("GTFO from aoe!",false,true);
                else if(expr is LiteralExpressionSyntax lit&&lit.Token.Value is string str)Sample(str,false,true);
                break;
            case "Components.GenericBaitAway":Sample("GTFO from baited aoe!",false,true);break;
            case "Components.RaidwideCast":case "Components.RaidwideCasts":
                if(CastHint("Raidwide") is {} raid)Sample(raid,true,false);break;
            case "Components.SingleTargetCast":case "Components.SingleTargetCasts":
                if(CastHint("Tankbuster") is {} tank)Sample(tank,true,false);break;
            case "Components.SimpleKnockbacks":Sample("About to be knocked into danger!",false,true);break;
            case "Components.SpreadFromCastTargets":
                Sample("Spread!",false,true);Sample("Spread!",false,false);Sample("GTFO from spreads!",false,true);break;
            case "Components.StackWithCastTargets":
                Sample("Stack!",false,true);Sample("Stack!",false,false);break;
        }
    }
    var rows=hints.Distinct().ToArray();
    if(rows.Length>0){result[module]=rows;nonEmpty++;}
}
var options=new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
using(var compressed=new GZipStream(File.Create(args[2]),CompressionLevel.SmallestSize))
    JsonSerializer.Serialize(compressed,new{Revision,Modules=result},options);
Console.WriteLine($"BMR stable {Revision}: matched {matched} stage rows; {skipped} skipped; {nonEmpty} matched rows with samples; {result.Count} unique modules / {result.Values.Sum(x=>x.Length)} direct literal or audited base-class sample variants. No attack sequence or conditions inferred.");
static IEnumerable<string> Fixed(ExpressionSyntax e)
{
    if(e is LiteralExpressionSyntax l&&l.Token.Value is string t)yield return t;
    else if(e is ConditionalExpressionSyntax q)
    {
        foreach(var v in Fixed(q.WhenTrue))yield return v;
        foreach(var v in Fixed(q.WhenFalse))yield return v;
    }
    else if(e is SwitchExpressionSyntax sw)
        foreach(var a in sw.Arms)foreach(var v in Fixed(a.Expression))yield return v;
}
static uint Numeric(LiteralExpressionSyntax l)=>l.Token.Value switch
{
    uint u=>u,int i when i>=0=>(uint)i,long n when n is >=0 and <=uint.MaxValue=>(uint)n,
    ulong n when n<=uint.MaxValue=>(uint)n,_=>0
};
record Hint(string Text,bool Global,bool Risk,uint Action=0);
