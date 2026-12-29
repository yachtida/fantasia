using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace Fantasia;

internal sealed class DutyGuideCard
{
    public uint Action { get; set; }
    public string Type { get; set; } = "";
    public string Text { get; set; } = "";
    public int Priority { get; set; }
    public bool Targeted { get; set; }
}
internal sealed class DutyLiveRule
{
    public uint Cast {get;set;}
    public uint[] Oids {get;set;}=[];
    public string Type {get;set;}="";
    public string Text {get;set;}="";
    public int Priority {get;set;}=20;
}
internal sealed class DutyGuideStage
{
    public uint Cfc { get; set; }
    public uint NameId { get; set; }
    public uint Oid { get; set; }
    public string Module { get; set; } = "";
    public string Kind { get; set; } = "boss";
    public bool Dungeon { get; set; }
    public int Sort { get; set; }
    public int Variant { get; set; }
    public string Maturity { get; set; } = "";
    public DutyGuideCard[] Cards { get; set; } = [];
    public DutyLiveRule[] LiveRules {get;set;}=[];
    public string[] Notes { get; set; } = [];
    public string[] Critical { get; set; } = [];
    public string Source { get; set; } = "";
    public bool IsSynthetic => Module.StartsWith("Synthetic",StringComparison.Ordinal);
    public bool IsTrash => Kind=="trash";
}
internal sealed class DutyGuideRouteNote
{
    public int Before { get; set; } // 1-based upcoming encounter
    public string Text { get; set; } = "";
}
internal sealed class DutyGuideDocument
{
    public int Schema { get; set; }
    public DutyGuideStage[] Modules { get; set; } = [];
    public Dictionary<uint,DutyGuideRouteNote[]> Routes { get; set; } = [];
    public Dictionary<uint,string[]> Sources { get; set; } = [];
    public uint[] ReviewedDuties { get; set; } = [];
}
internal sealed class DutyGuideCatalog
{
    private readonly Dictionary<uint,List<DutyGuideStage>> _bosses=[];
    private readonly Dictionary<uint,List<DutyGuideStage>> _trash=[];
    private readonly DutyGuideDocument _doc;
    public bool IsLoaded {get;}
    public int DungeonCount {get;}
    public int DutyCount => _bosses.Count;
    public int ReviewedCount=>_doc.ReviewedDuties.Length;
    public DutyGuideCatalog()
    {
        try
        {
            using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Fantasia.GuideData.catalog-ja.json.gz")
                ?? throw new InvalidDataException("Guide catalog resource not found");
            using var gzip=new GZipStream(stream,CompressionMode.Decompress);
            _doc=JsonSerializer.Deserialize<DutyGuideDocument>(gzip,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Guide catalog empty");
            if(_doc.Schema!=1)throw new InvalidDataException("Guide catalog version unsupported");
            var dungeons=new HashSet<uint>();
            foreach(var entry in _doc.Modules)
            {
                var map=entry.IsTrash?_trash:_bosses;
                if(!map.TryGetValue(entry.Cfc,out var rows))map[entry.Cfc]=rows=[];
                rows.Add(entry);
                if(entry.Dungeon)dungeons.Add(entry.Cfc);
            }
            foreach(var rows in _bosses.Values)rows.Sort((a,b)=>a.Sort!=b.Sort?a.Sort.CompareTo(b.Sort):string.CompareOrdinal(a.Module,b.Module));
            DungeonCount=dungeons.Count;IsLoaded=true;
        }
        catch(Exception e)
        {
            _doc=new();Service.Logger.Error(e,"Fantasia guide catalog");
        }
    }
    public IReadOnlyList<DutyGuideStage> Bosses(uint cfc)=>_bosses.TryGetValue(cfc,out var list)?list:Array.Empty<DutyGuideStage>();
    public IReadOnlyList<DutyGuideStage> Trash(uint cfc)=>_trash.TryGetValue(cfc,out var list)?list:Array.Empty<DutyGuideStage>();
    public IReadOnlyList<DutyGuideRouteNote> Route(uint cfc)=>_doc.Routes.TryGetValue(cfc,out var list)?list:Array.Empty<DutyGuideRouteNote>();
    public IReadOnlyList<string> Sources(uint cfc)=>_doc.Sources.TryGetValue(cfc,out var list)?list:Array.Empty<string>();
    public IEnumerable<uint> Duties=>_bosses.Keys;
    public bool Has(uint cfc)=>_bosses.ContainsKey(cfc);
}

