using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace Fantasia;

// Optional, read-only upstream dataset. The source archive is downloaded by the
// player directly from Questionable's repository, unchanged with its license.
// It is deliberately not included in Fantasia's BSD distribution.
internal enum QuestSurveyState { None,Pending,Completed,Inactive,Unverified }
internal enum QuestGoalObject { Unknown,Npc,EventObject }
internal readonly record struct QuestSurveyResolution(QuestGuidePoint Point,QuestSurveyState State)
{
    public bool CanMove=>State is not (QuestSurveyState.Completed or QuestSurveyState.Inactive);
}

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

    private string? ReadQuestJson(uint questId)
    {
        if(questId==0||!Ready)return null;
        try
        {
            string prefix=(questId&0xffff).ToString(System.Globalization.CultureInfo.InvariantCulture)+"_";
            using var archive=ZipFile.OpenRead(file);
            var entries=archive.Entries.Where(e=>IsQuestJson(e)&&e.Name.StartsWith(prefix,StringComparison.Ordinal)).Take(2).ToArray();
            if(entries.Length!=1)return null;
            using var stream=entries[0].Open();
            using var reader=new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch{return null;}
    }

    public QuestGuidePoint Refine(uint questId,byte seq,QuestGuidePoint original)
    {
        if(!original.Valid||ReadQuestJson(questId) is not {} json)return original;
        return RefineJson(json,seq,original);
    }

    // An area may be the objective itself (e.g. hunt enemies), or merely a
    // search hint for an exact NPC, event object, or authored trigger point.
    // Promote only the current quest's evidenced, unambiguous pending goal.
    public List<QuestSurveyResolution> ResolveSurveys(uint questId,byte seq,IReadOnlyList<QuestGuidePoint> points,byte[]? variables,Func<uint,QuestGoalObject> belongsToQuest,IReadOnlyList<QuestGuidePoint>? geometry=null)
    {
        string? json=points.Any(p=>p.IsArea||p.InteractionId!=0)?ReadQuestJson(questId):null;
        return points.Select(p=>json!=null?ResolveSurveyJson(json,seq,p,variables,belongsToQuest,geometry??points):new QuestSurveyResolution(p,QuestSurveyState.None)).ToList();
    }

    // Rank using the verified destination, not a broad circle's displayed
    // center. Return the original marker so the final click revalidates stage.
    internal static QuestGuidePoint? PickOriginalDestination(IReadOnlyList<QuestGuidePoint> points,IReadOnlyList<QuestSurveyResolution> resolutions,uint territory,uint map,Vector3? here)
    {
        if(points.Count!=resolutions.Count)return null;
        QuestGuidePoint? chosen=null;int bestScope=-1,bestProof=-1;float bestDistance=float.PositiveInfinity;
        for(int i=0;i<points.Count;i++)
        {
            var result=resolutions[i];if(!result.CanMove||!points[i].Valid)continue;
            var goal=result.State==QuestSurveyState.Pending?result.Point:points[i];
            int scope=goal.Territory!=territory?0:goal.Map==map?2:1;
            int proof=result.State==QuestSurveyState.Unverified?0:1;
            float distance=scope>0&&here.HasValue?Vector3.DistanceSquared(here.Value,goal.Position):0;
            if(scope>bestScope||scope==bestScope&&(proof>bestProof||proof==bestProof&&distance<bestDistance))
            {chosen=points[i];bestScope=scope;bestProof=proof;bestDistance=distance;}
        }
        return chosen;
    }

    // Test helpers and existing EObj fixtures retain their explicit identity check.
    internal static QuestSurveyResolution ResolveSurveyJson(string json,byte sequence,QuestGuidePoint original,byte[]? variables,Func<uint,bool> belongsToQuest,IReadOnlyList<QuestGuidePoint>? activeMarkers=null)
        =>ResolveSurveyJson(json,sequence,original,variables,id=>belongsToQuest(id)?QuestGoalObject.EventObject:QuestGoalObject.Unknown,activeMarkers);

    internal static QuestSurveyResolution ResolveSurveyJson(string json,byte sequence,QuestGuidePoint original,byte[]? variables,Func<uint,QuestGoalObject> belongsToQuest,IReadOnlyList<QuestGuidePoint>? activeMarkers=null)
    {
        var none=new QuestSurveyResolution(original,QuestSurveyState.None);
        var unknown=new QuestSurveyResolution(original with{AutoInteractBlocked=true},QuestSurveyState.Unverified);
        if(!original.Valid||!original.IsArea&&original.InteractionId==0)return none;
        var markers=(activeMarkers??[original]).Where(p=>p.Valid&&(p.IsArea||p.InteractionId!=0)&&p.Territory==original.Territory)
            .DistinctBy(p=>(p.Map,p.Position.X,p.Position.Z,p.InteractionId)).ToArray();
        bool SameMarker(QuestGuidePoint p)=>p.Map==original.Map&&MathF.Abs(p.Position.X-original.Position.X)<.1f&&
            MathF.Abs(p.Position.Z-original.Position.Z)<.1f&&p.InteractionId==original.InteractionId;
        bool ambiguous=false;
        try
        {
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
            if(!doc.RootElement.TryGetProperty("QuestSequence",out var sequences)||sequences.ValueKind!=JsonValueKind.Array)return none;
            List<(QuestGuidePoint Point,JsonElement Step,int StepCount,bool Verified,bool Direct)> matches=[];
            foreach(var group in sequences.EnumerateArray())
            {
                if(!Number(group,"Sequence",out var seq)||seq!=sequence||!group.TryGetProperty("Steps",out var steps)||steps.ValueKind!=JsonValueKind.Array)continue;
                Number(group,"TerritoryId",out var defaultTerritory);
                foreach(var step in steps.EnumerateArray())
                {
                    uint territory=Number(step,"TerritoryId",out var localTerritory)?localTerritory:defaultTerritory;
                    if(territory!=original.Territory||!step.TryGetProperty("InteractionType",out var kind)||kind.ValueKind!=JsonValueKind.String)continue;
                    Number(step,"DataId",out var id);
                    string interaction=kind.GetString()!;
                    if(!step.TryGetProperty("Position",out var xyz)||xyz.ValueKind!=JsonValueKind.Array||xyz.GetArrayLength()!=3||
                        !xyz[0].TryGetSingle(out float x)||!xyz[1].TryGetSingle(out float y)||!xyz[2].TryGetSingle(out float z)||
                        !float.IsFinite(x)||!float.IsFinite(y)||!float.IsFinite(z))
                    {
                        // Even without an authored position, a concrete game's
                        // marker for a manual action must not auto-interact.
                        if(id!=0&&id==original.InteractionId&&interaction is not ("Interact" or "AcceptQuest" or "CompleteQuest"))ambiguous=true;
                        continue;
                    }
                    string? spawn=step.TryGetProperty("EnemySpawnType",out var spawnValue)&&spawnValue.ValueKind==JsonValueKind.String?spawnValue.GetString():null;
                    bool combatTrigger=interaction=="Combat"&&spawn is "AfterInteraction" or "AfterItemUse" or "AfterAction" or "AfterEmote";
                    // Position-only goals are distinct from a live/moving interaction target.
                    // Never treat merely waiting, instruction, route waypoints, or hunts as goals.
                    bool groundItem=interaction=="UseItem"&&Number(step,"ItemId",out var itemId)&&itemId!=0;
                    bool pointGoal=interaction=="WalkTo"&&id==0||interaction=="Combat"&&id==0&&
                        (spawn=="AutoOnEnterArea"||spawn=="AfterItemUse"&&Number(step,"ItemId",out var combatItem)&&combatItem!=0)||
                        id==0&&(interaction is "Emote" or "Action" or "Say" or "SinglePlayerDuty"||groundItem||
                            interaction=="None"&&step.TryGetProperty("CompletionQuestVariablesFlags",out _));
                    // A bare intermediate WalkTo is just a path waypoint.
                    if(interaction=="WalkTo"&&steps.GetArrayLength()>1&&!step.TryGetProperty("CompletionQuestVariablesFlags",out _))
                        pointGoal=false;
                    bool waitGoal=id!=0&&(interaction is "WaitForNpcAtPosition" or "WaitForObjectAtPosition"||
                        interaction=="WalkTo"&&(steps.GetArrayLength()==1||step.TryGetProperty("CompletionQuestVariablesFlags",out _))||
                        interaction=="Combat"&&spawn=="AutoOnEnterArea");
                    bool objectGoal=id!=0&&(interaction is "Interact" or "CompleteQuest" or "AcceptQuest" or "SinglePlayerDuty" or "UseItem" or "Action" or "Emote" or "Say" or "Snipe"||combatTrigger||waitGoal);
                    bool ordinary=interaction is "Interact" or "CompleteQuest" || interaction=="AcceptQuest"&&sequence==0;
                    var at=new Vector2(x,z);
                    float Distance(QuestGuidePoint p)=>Vector2.Distance(at,new(p.Position.X,p.Position.Z));
                    // The game's concrete ID marker outranks a broad circle. This
                    // avoids assigning an adjacent but unrelated dialogue NPC.
                    var exact=markers.Where(p=>(id!=0&&p.InteractionId==id&&Distance(p)<=32f||
                        id==0&&pointGoal&&p.InteractionId!=0&&Distance(p)<=10f)&&
                        (!p.PreciseElevation||MathF.Abs(p.Position.Y-y)<=32f))
                        .OrderBy(Distance).ToArray();
                    bool direct=exact.Length>0;
                    if(!objectGoal&&!pointGoal&&!direct)continue;
                    var nearby=direct?exact:markers.Where(p=>p.IsArea&&(p.InteractionId==0||p.InteractionId==id)&&Distance(p)<=p.Radius).OrderBy(Distance).ToArray();
                    if(nearby.Length==0)continue;
                    // A unique containing area can be broad (e.g. Honoroit is
                    // 62.44y from its 205y circle's center). For overlapping
                    // areas on the same map, require a clear best marker. Do
                    // not infer a different map/floor from horizontal closeness.
                    if(nearby.Length>1&&(nearby.Select(p=>p.Map).Distinct().Count()>1||
                        Distance(nearby[1])-Distance(nearby[0])<MathF.Max(2f,Distance(nearby[0])*.15f)))
                    {
                        if(nearby.Any(SameMarker))ambiguous=true;
                        continue;
                    }
                    if(!SameMarker(nearby[0]))continue;
                    var objectKind=id==0?QuestGoalObject.Unknown:belongsToQuest(id);
                    // A quest's explicit Level object ID is independent evidence
                    // for direct markers, even if its event table is incomplete.
                    if(direct&&objectKind==QuestGoalObject.Unknown)
                        objectKind=original.NpcBaseId==id?QuestGoalObject.Npc:original.EventObjectBaseId==id?QuestGoalObject.EventObject:QuestGoalObject.Unknown;
                    bool verified=pointGoal||objectGoal&&objectKind!=QuestGoalObject.Unknown;
                    // Accepting a different quest inside this sequence or
                    // travelling to a different territory is not this goal.
                    if(interaction=="AcceptQuest"&&sequence!=0||Number(step,"TargetTerritoryId",out var targetTerritory)&&targetTerritory!=0&&targetTerritory!=territory||
                        step.TryGetProperty("Disabled",out var disabled)&&disabled.ValueKind==JsonValueKind.True)verified=false;
                    // A wait-position is a rendezvous location; do not chase the
                    // moving NPC or interact with it. Keep manual-only operations.
                    uint npc=objectGoal&&!waitGoal&&objectKind==QuestGoalObject.Npc?id:0;
                    uint eobj=objectGoal&&!waitGoal&&objectKind==QuestGoalObject.EventObject?id:0;
                    matches.Add((original with{Position=new(x,y,z),NpcBaseId=npc,EventObjectBaseId=eobj,PreciseElevation=true,Radius=0,
                        AutoInteractBlocked=original.AutoInteractBlocked||!ordinary||npc==0&&eobj==0},step,steps.GetArrayLength(),verified,direct&&id!=0&&original.InteractionId==id));
                }
            }
            if(ambiguous)return unknown;
            if(matches.Count==0)return none;
            if(variables?.Length!=6&&sequence!=0)return unknown;
            variables??=new byte[6]; // current unaccepted issuer, not an accepted stage
            List<QuestGuidePoint> pending=[];
            bool inactive=false;
            foreach(var match in matches)
            {
                if(!match.Verified||!TryGoalProgress(match.Step,match.StepCount,variables,match.Direct,out bool complete,out bool available))
                    return unknown;
                if(complete)continue;
                if(!available){inactive=true;continue;}
                if(!pending.Contains(match.Point))pending.Add(match.Point);
            }
            if(pending.Count==0)return new(original with{AutoInteractBlocked=true},inactive?QuestSurveyState.Inactive:QuestSurveyState.Completed);
            // Multiple types at the same place may share a DataId; if their
            // current action cannot be established, retain manual-only.
            if(pending.Count>1&&pending.All(p=>p.InteractionId==pending[0].InteractionId&&p.Position==pending[0].Position))
                return new(pending[0] with{AutoInteractBlocked=true},QuestSurveyState.Pending);
            if(pending.Count==1)return new(pending[0],QuestSurveyState.Pending);
            // A single circle can intentionally cover several independent
            // quest targets. If every candidate is proved pending and each
            // concrete ID is distinct, visit the first authored pending site.
            // Completion flags select the next site on the next user request.
            if(pending.All(p=>p.InteractionId!=0)&&pending.Select(p=>p.InteractionId).Distinct().Count()==pending.Count)
                return new(pending[0] with{AutoInteractBlocked=true},QuestSurveyState.Pending);
            return unknown;
        }
        catch(JsonException){return unknown;}
        catch(InvalidOperationException){return unknown;}
    }

    private static bool TryWorkValue(JsonElement element,out byte? high,out byte? low,out bool exact)
    {
        high=null;low=null;exact=false;
        if(element.ValueKind==JsonValueKind.Number&&element.TryGetByte(out var mask)){high=(byte)(mask>>4);low=(byte)(mask&15);return true;}
        if(element.ValueKind!=JsonValueKind.Object)return false;
        foreach(var field in element.EnumerateObject())
        {
            if(field.Name=="High"){if(!field.Value.TryGetByte(out var v)||v>15)return false;high=v;}
            else if(field.Name=="Low"){if(!field.Value.TryGetByte(out var v)||v>15)return false;low=v;}
            else if(field.Name=="Mode")
            {
                if(field.Value.ValueKind!=JsonValueKind.String||field.Value.GetString() is not ("Exact" or "Bitwise"))return false;
                exact=field.Value.GetString()=="Exact";
            }
            else return false;
        }
        return high.HasValue||low.HasValue;
    }

    // Questionable QuestWorkUtils: six completion predicates AND, Bitwise
    // by default, Exact supported (including resetting a nibble to zero).
    private static bool TryCompletion(JsonElement flags,byte[] variables,out bool has,out bool complete)
    {
        has=false;complete=true;
        if(flags.ValueKind!=JsonValueKind.Array||flags.GetArrayLength() is not (0 or 6))return false;
        if(flags.GetArrayLength()==0){complete=false;return true;}
        for(int i=0;i<6;i++)
        {
            var flag=flags[i];if(flag.ValueKind==JsonValueKind.Null)continue;
            if(!TryWorkValue(flag,out var high,out var low,out bool exact))return false;
            has|=high!=0||low!=0;
            var actualHigh=(byte)(variables[i]>>4);var actualLow=(byte)(variables[i]&15);
            if(high is {} h&&(exact?actualHigh!=h:(actualHigh&h)!=h))complete=false;
            if(low is {} l&&(exact?actualLow!=l:(actualLow&l)!=l))complete=false;
        }
        complete&=has;return true;
    }

    // MatchesRequired uses exact specified nibbles and OR across alternatives
    // in all slots, not the bitwise AND used for completion.
    private static bool TryRequired(JsonElement requirement,byte[] variables,out bool available)
    {
        available=true;
        if(requirement.ValueKind!=JsonValueKind.Array||requirement.GetArrayLength() is not (0 or 6))return false;
        if(requirement.GetArrayLength()==0)return true;
        bool any=false,matched=false;
        for(int i=0;i<6;i++)
        {
            var alternatives=requirement[i];if(alternatives.ValueKind==JsonValueKind.Null)continue;
            if(alternatives.ValueKind!=JsonValueKind.Array)return false;
            foreach(var value in alternatives.EnumerateArray())
            {
                if(!TryWorkValue(value,out var h,out var l,out _))return false;
                any=true;
                if((h==null||h==(byte)(variables[i]>>4))&&(l==null||l==(byte)(variables[i]&15)))matched=true;
            }
        }
        available=!any||matched;return true;
    }

    private static bool TryGoalProgress(JsonElement step,int stepCount,byte[] variables,bool direct,out bool complete,out bool available)
    {
        complete=false;available=true;
        bool has=false;
        if(step.TryGetProperty("CompletionQuestVariablesFlags",out var flags)&&!TryCompletion(flags,variables,out has,out complete))return false;
        if(complete)return true;
        if(step.TryGetProperty("RequiredQuestVariables",out var required)&&!TryRequired(required,variables,out available))return false;
        if(!available)return true;
        // Unknown context predicates must not silently become active goals.
        if(step.TryGetProperty("RequiredCurrentJob",out var jobs)&&(jobs.ValueKind!=JsonValueKind.Array||jobs.GetArrayLength()!=0)||
            step.TryGetProperty("RequiredQuestAcceptedJob",out var acceptedJobs)&&(acceptedJobs.ValueKind!=JsonValueKind.Array||acceptedJobs.GetArrayLength()!=0))return false;
        if(step.TryGetProperty("SkipConditions",out var skip)&&skip.ValueKind!=JsonValueKind.Null)
        {
            if(skip.ValueKind!=JsonValueKind.Object)return false;
            bool skipKnown=false;
            foreach(var condition in skip.EnumerateObject())
            {
                if(condition.Name!="StepIf"||condition.Value.ValueKind!=JsonValueKind.Object)return false;
                foreach(var predicate in condition.Value.EnumerateObject())
                {
                    if(predicate.Name!="CompletionQuestVariablesFlags"||!TryCompletion(predicate.Value,variables,out _,out bool skipMatched))return false;
                    skipKnown|=skipMatched;
                }
            }
            if(skipKnown){available=false;return true;}
        }
        return has||stepCount==1||direct;
    }

    // Use only the actual game sequence and same territory, and retain game's
    // current objective selection. Ambiguous or stale path entries never override it.
    internal static QuestGuidePoint RefineJson(string json,byte sequence,QuestGuidePoint original)
    {
        if(!original.Valid||original.IsArea)return original;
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
