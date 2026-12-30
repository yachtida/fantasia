using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
if(args.Length!=2)throw new Exception("Usage: assembly version");
using var stream=File.OpenRead(args[0]);
using var pe=new PEReader(stream);
var md=pe.GetMetadataReader();
var assembly=md.GetAssemblyDefinition();
if(md.GetString(assembly.Name)!="Fantasia"||assembly.Version!=Version.Parse(args[1]))throw new Exception("Identity changed");
var refs=md.AssemblyReferences.Select(h=>md.GetString(md.GetAssemblyReference(h).Name)).ToArray();
foreach(var name in refs)
    if(!name.StartsWith("System",StringComparison.Ordinal)&&name is not ("Dalamud" or "Dalamud.Common" or "Dalamud.Bindings.ImGui" or "FFXIVClientStructs" or "InteropGenerator.Runtime" or "Lumina" or "Lumina.Excel" or "mscorlib" or "netstandard" or "Microsoft.CSharp" or "KamiToolKit"))
        throw new Exception("Unexpected external dependency: "+name);
var types=md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).ToArray();
if(types.Any(t=>md.GetString(t.Namespace).StartsWith("BossMod",StringComparison.Ordinal)||md.GetString(t.Name).Contains("FantasiaController")||md.GetString(t.Name).Contains("Cactbot",StringComparison.OrdinalIgnoreCase)))throw new Exception("Legacy BMR or controller type compiled");
if(!types.Any(t=>md.GetString(t.Namespace)=="Fantasia"&&md.GetString(t.Name)=="Plugin"))throw new Exception("No independent entrypoint");
if(types.Any(t=>md.GetString(t.Namespace)=="Fantasia"&&md.GetString(t.Name)=="QuestRecapWindow")||
   !types.Any(t=>md.GetString(t.Namespace)=="Fantasia"&&md.GetString(t.Name)=="QuestRecapChat"))
    throw new Exception("Story recap must be Echo-only, without the old dedicated popup");

var resources=md.ManifestResources.Select(h=>md.GetString(md.GetManifestResource(h).Name)).ToArray();
if(!resources.Contains("Fantasia.NavPatch.Detour.dll")||!resources.Contains("Fantasia.NavPatch.Helper.exe"))throw new Exception("Missing pinned high-speed payload or helper");
if(!resources.Contains("Fantasia.HintPreview.Aery")||!resources.Contains("Fantasia.HintPreview.Source"))throw new Exception("Missing battle HUD preview corpus");
if(resources.Contains("Fantasia.CactbotRuntimeManifest")||!resources.Contains("Fantasia.BmrHintsJa")||!resources.Contains("Fantasia.GuideData.catalog-ja.json.gz"))throw new Exception("Expected BMR translation and static catalog only, no JavaScript manifest");
if(stream.Length>2_000_000)throw new Exception("Unexpected assembly size");
Console.WriteLine($"PASS standalone Fantasia {assembly.Version}: {stream.Length:n0} bytes, references: {string.Join(", ",refs)}");
