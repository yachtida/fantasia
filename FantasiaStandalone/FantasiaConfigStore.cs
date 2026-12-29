using System.IO;
using System.Text.Json;

namespace Fantasia;

// Options intentionally use public fields for ImGui's ref parameters. IncludeFields
// must be used on *both* read and write; otherwise every save is literally {}.
internal static class FantasiaConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        IncludeFields=true,
        WriteIndented=true
    };
    public static FantasiaOptions Load(string path)
    {
        if(!File.Exists(path))return new();
        var options=JsonSerializer.Deserialize<FantasiaOptions>(File.ReadAllText(path),JsonOptions)
            ?? throw new InvalidDataException("Settings JSON was null.");
        options.Start??=new FantasiaOptions().Start;
        options.End??=new FantasiaOptions().End;
        options.FirstTimeStart??=new FantasiaOptions().FirstTimeStart;
        options.DeathMessage??=new FantasiaOptions().DeathMessage;
        options.Bookmarks=(options.Bookmarks??[]).Where(b=>b!=null&&b.Valid).DistinctBy(b=>b.Id).DistinctBy(b=>b.Name,StringComparer.OrdinalIgnoreCase).Take(200).ToList();
        return options;
    }
    public static void Save(string path,FantasiaOptions options)
    {
        string temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(options,JsonOptions));
        File.Move(temp,path,true);
    }
}
