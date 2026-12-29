using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace Fantasia;

// Optional, read-only upstream dataset. The source archive is downloaded by the
// player directly from Questionable's repository, unchanged with its license.
// It is deliberately not included in Fantasia's BSD distribution.
internal sealed class FantasiaQuestCoordinates : IDisposable
{
    internal const string SourceCommit="c8e3c2d932640fec5b65d594927e1b77b3268dd5";
    private const string ArchiveUrl="https://codeload.github.com/PunishXIV/Questionable/zip/"+SourceCommit;
    private const long MaxArchive=64L*1024*1024, MaxJson=256L*1024;
    private readonly string file;
    private readonly CancellationTokenSource lifetime=new();
    private Task? download;
    private volatile string status="";
    public FantasiaQuestCoordinates(string directory)
    {
        file=Path.Combine(directory,"questionable-coordinates-"+SourceCommit[..12]+".zip");
        status=File.Exists(file)?"Questionable座標データあり":"Questionable座標データ未取得（任意）";
    }
    public string Status=>status;
    public bool Downloading=>download is {IsCompleted:false};
    public bool Ready=>File.Exists(file);
    public void Download()
    {
        if(Downloading||lifetime.IsCancellationRequested)return;
        status="Questionable公式ソースの座標データを取得中…";
        var token=lifetime.Token;
        download=Task.Run(async ()=>
        {
            string temp=file+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using var http=new HttpClient(){Timeout=TimeSpan.FromMinutes(2)};
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Fantasia-QuestCoordinates/1.0");
                using var res=await http.GetAsync(ArchiveUrl,HttpCompletionOption.ResponseHeadersRead,token);
                res.EnsureSuccessStatusCode();
                if(res.Content.Headers.ContentLength>MaxArchive)throw new InvalidDataException("archive too large");
                await using(var source=await res.Content.ReadAsStreamAsync(token))
                await using(var destination=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None,65536,true))
                {
                    byte[] buffer=new byte[65536];long length=0;int count;
                    while((count=await source.ReadAsync(buffer,token))>0)
                    {
                        length+=count;if(length>MaxArchive)throw new InvalidDataException("archive too large");
                        await destination.WriteAsync(buffer.AsMemory(0,count),token);
                    }
                }
                int countFiles;
                using(var archive=ZipFile.OpenRead(temp))
                {
                    if(archive.Entries.Count>40000||!archive.Entries.Any(e=>e.FullName.EndsWith("/LICENSE",StringComparison.Ordinal)))
                        throw new InvalidDataException("unexpected source archive");
                    countFiles=archive.Entries.Count(IsQuestJson);
                    if(countFiles<1000)throw new InvalidDataException("missing quest paths");
                }
                token.ThrowIfCancellationRequested();
                File.Move(temp,file,true);
                status=$"Questionable座標データ取得済み（{countFiles} JSON・必要時のみ参照）";
            }
            catch(OperationCanceledException){status="座標データ取得を中止しました。";}
            catch(Exception e){status="座標データ取得失敗："+e.GetType().Name;}
            finally {try{if(File.Exists(temp))File.Delete(temp);}catch{}}
        },token);
    }
    private static bool IsQuestJson(ZipArchiveEntry e)=>
        e.FullName.Contains("/QuestPaths/",StringComparison.Ordinal)&&
        e.Name.EndsWith(".json",StringComparison.OrdinalIgnoreCase)&&
        e.Length>0&&e.Length<=MaxJson;

    public QuestGuidePoint Refine(uint questId,byte seq,QuestGuidePoint original)
    {
        if(questId==0||!original.Valid||!Ready)return original;
        try
        {
            string prefix=(questId&0xffff).ToString(System.Globalization.CultureInfo.InvariantCulture)+"_";
            using var archive=ZipFile.OpenRead(file);
            var entries=archive.Entries.Where(e=>IsQuestJson(e)&&e.Name.StartsWith(prefix,StringComparison.Ordinal)).Take(2).ToArray();
            if(entries.Length!=1)return original;
            using var stream=entries[0].Open();
            using var reader=new StreamReader(stream);
            return RefineJson(reader.ReadToEnd(),seq,original);
        }
        catch{return original;}
    }

    // Use only the actual game sequence and same territory, and retain game's
    // current objective selection. Ambiguous or stale path entries never override it.
    internal static QuestGuidePoint RefineJson(string json,byte sequence,QuestGuidePoint original)
    {
        if(!original.Valid)return original;
        try
        {
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
            if(!doc.RootElement.TryGetProperty("QuestSequence",out var sequences)||sequences.ValueKind!=JsonValueKind.Array)return original;
            List<QuestGuidePoint> matches=[];
            foreach(var group in sequences.EnumerateArray())
            {
                if(!Number(group,"Sequence",out var seq)||seq!=sequence||!group.TryGetProperty("Steps",out var steps)||steps.ValueKind!=JsonValueKind.Array)continue;
                Number(group,"TerritoryId",out var defaultTerritory);
                foreach(var step in steps.EnumerateArray())
                {
                    uint territory=Number(step,"TerritoryId",out var localTerritory)?localTerritory:defaultTerritory;
                    if(territory!=original.Territory||!Number(step,"DataId",out var npc)||npc==0)continue;
                    if(original.InteractionId!=0&&original.InteractionId!=npc)continue;
                    if(!step.TryGetProperty("InteractionType",out var kind)||kind.ValueKind!=JsonValueKind.String||
                       kind.GetString() is not ("Interact" or "AcceptQuest" or "CompleteQuest" or "SinglePlayerDuty"))continue;
                    if(!step.TryGetProperty("Position",out var xyz)||xyz.ValueKind!=JsonValueKind.Array||xyz.GetArrayLength()!=3)continue;
                    if(!xyz[0].TryGetSingle(out var x)||!xyz[1].TryGetSingle(out var y)||!xyz[2].TryGetSingle(out var z)||
                       !float.IsFinite(x)||!float.IsFinite(y)||!float.IsFinite(z))continue;
                    // With a matching base ID, allow a modest map-marker offset.
                    // Without one, require a much tighter horizontal match.
                    float max=original.InteractionId!=0?32f:10f;
                    if(Vector2.DistanceSquared(new(original.Position.X,original.Position.Z),new(x,z))>max*max)continue;
                    var target=original with{Position=new(x,y,z),NpcBaseId=original.EventObjectBaseId==0?npc:0,
                        PreciseElevation=true,AutoInteractBlocked=original.AutoInteractBlocked||kind.GetString()=="SinglePlayerDuty"};
                    if(!matches.Contains(target))matches.Add(target);
                }
            }
            return matches.Count==1?matches[0]:matches.Any(x=>x.AutoInteractBlocked)?original with{AutoInteractBlocked=true}:original;
        }
        catch(JsonException){return original;}
        catch(InvalidOperationException){return original;}
    }
    private static bool Number(JsonElement elem,string property,out uint value)
    {
        value=0;
        return elem.ValueKind==JsonValueKind.Object&&elem.TryGetProperty(property,out var p)&&p.ValueKind==JsonValueKind.Number&&p.TryGetUInt32(out value);
    }
    public void Dispose(){lifetime.Cancel();if(download is {} task)_=task.ContinueWith(t=>{_=t.Exception;lifetime.Dispose();});else lifetime.Dispose();}
}
