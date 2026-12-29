using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Jint;

namespace Fantasia;

// Only CI-built scripts with the hashes embedded in this plugin are executable.
// No JavaScript from arbitrary imported ZIPs is executed. No CLR/IO/network bindings.
internal sealed class CactbotNativeRuntime : IDisposable
{
    internal const string Revision="3b179f895b994fdd7c40fb3643b0b7dd1778b68d";
    private sealed record Manifest(string revision,uint[] zones,Dictionary<uint,string> hashes);
    private sealed record Box(uint Zone,int Epoch,bool Ready,long At,CactbotNotice[] Notices,string Status);
    internal sealed record Actor(uint ID,string Name,uint Job,uint BNpcID,uint BNpcNameID,uint CurrentHP,uint MaxHP,float PosX,float PosY,float PosZ,float Heading,bool IsTargetable,uint CurrentMP=0,uint MaxMP=0,uint Level=0,int Type=2);
    internal sealed record Member(string id,string name,uint worldId,uint job,bool inParty);
    internal sealed record Frame(uint Zone,int Epoch,long Now,bool Combat,string Player,uint Job,Member[] Party,Actor[] Actors,CactbotSignal[] Snapshots,CactbotSignal[] Events,Dictionary<uint,string> Actions);
    private readonly string archive;
    private readonly Manifest? manifest;
    private readonly CancellationTokenSource cancel=new();
    private readonly ConcurrentQueue<Frame> queue=new();
    private readonly SemaphoreSlim signal=new(0);
    private Task? download,worker;
    private volatile Box box=new(0,0,false,0,[],"JSエンジン未取得（任意）");
    private volatile string downloadStatus="";
    private int epoch;
    private uint requestedZone;
    private bool failed;
    public bool Busy=>download is {IsCompleted:false};
    public string Status=>Busy?downloadStatus:downloadStatus.Length>0?downloadStatus+" / "+box.Status:box.Status;
    public bool Has(uint zone)=>manifest?.hashes.ContainsKey(zone)==true&&File.Exists(archive);
    public CactbotNativeRuntime(string dir)
    {
        archive=Path.Combine(dir,"cactbot-runtime-"+Revision[..8]+".zip");
        try {using var s=typeof(CactbotNativeRuntime).Assembly.GetManifestResourceStream("Fantasia.CactbotRuntimeManifest");if(s!=null)manifest=JsonSerializer.Deserialize<Manifest>(s);if(manifest?.revision!=Revision)manifest=null;}catch{manifest=null;}
        if(File.Exists(archive))downloadStatus="検証済みランタイム取得済み："+Revision[..8];
    }
    public void Download()
    {
        if(Busy||manifest==null||cancel.IsCancellationRequested)return;
        downloadStatus="検証済みcactbot JSを取得中…";
        download=Task.Run(async()=>{
            var tmp=archive+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
                var version=typeof(CactbotNativeRuntime).Assembly.GetName().Version;
                using var http=new HttpClient{Timeout=TimeSpan.FromMinutes(5)};
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Fantasia-CactbotRuntime/1.0");
                using var res=await http.GetAsync($"https://github.com/yachtida/fantasia/releases/download/v{version}/cactbot-runtime.zip",HttpCompletionOption.ResponseHeadersRead,cancel.Token);
                res.EnsureSuccessStatusCode();
                const long cap=150L*1024*1024;
                if(res.Content.Headers.ContentLength>cap)throw new InvalidDataException();
                await using(var input=await res.Content.ReadAsStreamAsync(cancel.Token))
                await using(var output=File.Create(tmp))
                {
                    byte[] buf=new byte[65536];long length=0;int read;
                    while((read=await input.ReadAsync(buf,cancel.Token))>0){length+=read;if(length>cap)throw new InvalidDataException();await output.WriteAsync(buf.AsMemory(0,read),cancel.Token);}
                }
                // Every executable entry is checked independently on use, and all
                // expected entries must exist before switching the archive.
                using(var zip=ZipFile.OpenRead(tmp))foreach(var z in manifest.zones){cancel.Token.ThrowIfCancellationRequested();_ = ReadVerified(zip,z);}
                File.Move(tmp,archive,true);downloadStatus=$"検証済みJS取得完了：{manifest.zones.Length}エリア／{Revision[..8]}";
            }catch(Exception e){downloadStatus="JS取得失敗（以前のデータを維持）："+e.GetType().Name;}
            finally{try{File.Delete(tmp);}catch{}}
        },cancel.Token);
    }
    private string ReadVerified(ZipArchive zip,uint zone)
    {
        var entry=zip.GetEntry($"{zone}.js")??throw new InvalidDataException("zone script missing");
        if(entry.Length<=0||entry.Length>4_000_000)throw new InvalidDataException("script size");
        using var input=entry.Open();using var ms=new MemoryStream();byte[] buffer=new byte[65536];int read;while((read=input.Read(buffer))>0){if(ms.Length+read>4_000_000)throw new InvalidDataException("script cap");ms.Write(buffer,0,read);}var bytes=ms.ToArray();
        if(bytes.Length!=entry.Length||!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),manifest!.hashes[zone],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("script hash mismatch");
        return System.Text.Encoding.UTF8.GetString(bytes);
    }
    public void Clear()
    {
        if(requestedZone==0)return;
        requestedZone=0;epoch++;queue.Clear();signal.Release();box=new(0,epoch,false,0,[],"JS待機中");failed=false;
    }
    public void Submit(Frame frame)
    {
        if(cancel.IsCancellationRequested)return;
        if(requestedZone!=frame.Zone){Clear();requestedZone=frame.Zone;epoch++;failed=false;}
        if(!Has(frame.Zone)||failed)return;
        if(box.Epoch==epoch&&box.Status.StartsWith("JS停止",StringComparison.Ordinal)){failed=true;return;}
        if(queue.Count>=64){queue.Clear();epoch++;box=new(frame.Zone,epoch,false,frame.Now,[],"JS再同期中");}
        queue.Enqueue(frame with{Epoch=epoch});signal.Release();
        worker??=Task.Run(Run);
    }
    public IReadOnlyList<CactbotNotice>? Notices(uint zone,long now)
    {
        var b=box;return b.Zone==zone&&b.Epoch==epoch&&b.Ready&&now-b.At<600?b.Notices:null;
    }
    private async Task Run()
    {
        Engine? engine=null;int activeEpoch=-1;long lastNow=0;bool fighting=false,eligible=false;string previousParty="";
        Dictionary<(CactbotEventKind,uint,ulong,ulong),CactbotSignal> last=[];
        List<(string Id,CactbotNotice Notice,long Expires)> active=[];
        try
        {
            while(!cancel.IsCancellationRequested)
            {
                await signal.WaitAsync(cancel.Token);
                if(!queue.TryDequeue(out var f)){if(activeEpoch!=Volatile.Read(ref epoch)){engine=null;last.Clear();active.Clear();activeEpoch=-1;}continue;}
                if(f.Epoch!=Volatile.Read(ref epoch))continue;
                try
                {
                    if(activeEpoch!=f.Epoch)
                    {
                        activeEpoch=f.Epoch;engine=null;last.Clear();active.Clear();fighting=false;eligible=false;lastNow=0;previousParty="";
                        box=new(f.Zone,f.Epoch,false,f.Now,[],"上流JS初期化中…");
                        string script;using(var zip=ZipFile.OpenRead(archive))script=ReadVerified(zip,f.Zone);
                        engine=new Engine(o=>o.LimitMemory(512_000_000).TimeoutInterval(TimeSpan.FromSeconds(20)).MaxStatements(30_000_000).LimitRecursion(128));
                        engine.Execute("globalThis.console={log(){},warn(){},error(){},assert(){}};globalThis.URLSearchParams=class{get(){return null;}};");
                        engine.Execute(script);
                        previousParty=JsonSerializer.Serialize(f.Party);
                        engine.Invoke("fantasiaInit",f.Zone,f.Zone.ToString(),f.Player,f.Job,previousParty);
                    }
                    if(engine==null)continue;
                    // Skip stale frames while initializing, never emit ancient calls.
                    if(Environment.TickCount64-f.Now>1000){last.Clear();eligible=false;continue;}
                    if(!f.Combat)eligible=true;
                    if(!eligible){box=new(f.Zone,f.Epoch,false,f.Now,[],"JS待機：戦闘途中は既存判定を使用");continue;}
                    var party=JsonSerializer.Serialize(f.Party);if(party!=previousParty){engine.Invoke("fantasiaParty",party);previousParty=party;}
                    engine.Invoke("fantasiaSnapshot",JsonSerializer.Serialize(f.Actors));
                    if(fighting!=f.Combat){engine.Invoke("fantasiaCombat",f.Combat);fighting=f.Combat;active.Clear();}
                    engine.Invoke("fantasiaTick",f.Now);
                    var byId=f.Actors.ToDictionary(a=>a.ID);
                    var current=f.Snapshots.GroupBy(Key).ToDictionary(g=>g.Key,g=>g.Last());
                    if(f.Combat)
                    {
                        foreach(var (k,s) in current)
                            if(!last.TryGetValue(k,out var l)||s.Event==CactbotEventKind.Cast&&s.Remaining>l.Remaining+0.5f||s.Event==CactbotEventKind.Gain&&(s.Param!=l.Param||s.Remaining>l.Remaining+1))Send(s);
                        foreach(var (k,s) in last)
                            if(s.Event==CactbotEventKind.Gain&&!current.ContainsKey(k)&&byId.ContainsKey((uint)s.Target))Send(s with{Event=CactbotEventKind.Lose,Remaining=0});
                        foreach(var s in f.Events)Send(s);
                    }
                    last=current;
                    engine.Advanced.ProcessTasks();
                    var result=engine.Invoke("fantasiaDrain").AsString();
                    using var json=JsonDocument.Parse(result);
                    if(json.RootElement.GetProperty("errors").GetArrayLength()>0)throw new InvalidDataException("upstream JS trigger error");
                    if(f.Combat)foreach(var n in json.RootElement.GetProperty("notices").EnumerateArray())
                    {
                        string text=n.GetProperty("text").GetString()??"";if(text.Length==0||text.Length>500)continue;
                        string id=n.GetProperty("id").GetString()??"";
                        uint.TryParse(n.GetProperty("action").GetString(),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var action);
                        int priority=n.GetProperty("severity").GetString() switch{"alarm"=>90,"alert"=>70,_=>50};
                        string type=text.Contains("全体攻撃")?"raidwide":text.Contains("強攻撃")?"tank":text.Contains("頭割り")?"stack":text.Contains("散開")?"spread":"special";
                        var duration=Math.Clamp(n.GetProperty("duration").GetDouble(),0.5,30);
                        active.RemoveAll(a=>a.Id==id&&id.Length>0||a.Notice.Text==text);
                        active.Add((id,new(action,type,text,priority,null),f.Now+(long)(1000*duration)));
                    }
                    active.RemoveAll(a=>a.Expires<=f.Now);if(active.Count>64)active.RemoveRange(0,active.Count-64);
                    lastNow=f.Now;
                    if(f.Epoch==Volatile.Read(ref epoch))box=new(f.Zone,f.Epoch,true,lastNow,active.OrderByDescending(a=>a.Notice.Priority).Select(a=>a.Notice).Take(12).ToArray(),"上流JS稼働中："+Revision[..8]);
                    void Send(CactbotSignal s){var line=RawLine(s,byId,f.Actions);if(line!=null)engine.Invoke("fantasiaLog",line);}
                }
                catch(Exception e){engine=null;active.Clear();last.Clear();if(f.Epoch==Volatile.Read(ref epoch))box=new(f.Zone,f.Epoch,false,0,[],"JS停止・既存判定へ切替："+e.GetType().Name);while(queue.TryPeek(out var pending)&&pending.Epoch==f.Epoch)queue.TryDequeue(out _);}
            }
        }catch(OperationCanceledException){}
    }
    private static (CactbotEventKind,uint,ulong,ulong) Key(CactbotSignal s)=>(s.Event,s.Match,s.Source,s.Target);
    internal static string? RawLine(CactbotSignal s,IReadOnlyDictionary<uint,Actor> actors,IReadOnlyDictionary<uint,string> actions)
    {
        static string H(ulong x,int n=8)=>x.ToString("X"+n,CultureInfo.InvariantCulture);
        static string N(float x)=>x.ToString("0.000",CultureInfo.InvariantCulture);
        static string Safe(string? x)=>(x??"").Replace('|',' ').Replace('\r',' ').Replace('\n',' ');
        actors.TryGetValue((uint)s.Source,out var a);actors.TryGetValue((uint)s.Target,out var b);
        string source=Safe(a?.Name??s.SourceName),target=Safe(b?.Name),action=Safe(actions.GetValueOrDefault(s.Match));
        string timestamp=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture);
        string[] line;
        switch(s.Event)
        {
            case CactbotEventKind.Cast:
                if(a==null)return null;
                line=["20",timestamp,H(s.Source),source,H(s.Match,4),action,H(s.Target),target,N(s.Remaining),N(a.PosX),N(a.PosY),N(a.PosZ),N(a.Heading),""];break;
            case CactbotEventKind.Ability:
                if(a==null)return null;
                line=Enumerable.Repeat("",55).ToArray();line[0]="21";line[1]=timestamp;line[2]=H(s.Source);line[3]=source;line[4]=H(s.Match,4);line[5]=action;line[6]=H(s.Target);line[7]=target;
                if(b!=null){line[24]=b.CurrentHP.ToString();line[25]=b.MaxHP.ToString();line[26]=b.CurrentMP.ToString();line[27]=b.MaxMP.ToString();line[30]=N(b.PosX);line[31]=N(b.PosY);line[32]=N(b.PosZ);line[33]=N(b.Heading);}line[34]=a.CurrentHP.ToString();line[35]=a.MaxHP.ToString();line[36]=a.CurrentMP.ToString();line[37]=a.MaxMP.ToString();line[40]=N(a.PosX);line[41]=N(a.PosY);line[42]=N(a.PosZ);line[43]=N(a.Heading);break;
            case CactbotEventKind.Gain:case CactbotEventKind.Lose:
                if(b==null||s.Source==0)return null;
                line=[s.Event==CactbotEventKind.Gain?"26":"30",timestamp,H(s.Match,3),"",N(s.Remaining),H(s.Source),source,H(s.Target),target,H(s.Param,2),b.MaxHP.ToString(),a?.MaxHP.ToString()??"",""];break;
            case CactbotEventKind.Tether:
                if(a==null||b==null)return null;
                line=["35",timestamp,H(s.Source),source,H(s.Target),target,"","",H(s.Match,4),"",""];break;
            case CactbotEventKind.HeadMarker:
                if(b==null)return null;
                line=["27",timestamp,H(s.Target),target,"","",H(s.Match,4),"",""];break;
            case CactbotEventKind.AddedBase:
                if(a==null)return null;
                line=["03",timestamp,H(s.Source),source,H(a.Job,2),H(a.Level,2),"","","",a.BNpcNameID.ToString(),a.BNpcID.ToString(),a.CurrentHP.ToString(),a.MaxHP.ToString(),a.CurrentMP.ToString(),a.MaxMP.ToString(),"","",N(a.PosX),N(a.PosY),N(a.PosZ),N(a.Heading),""];break;
            default:return null;
        }
        return string.Join('|',line);
    }
    public void Dispose(){cancel.Cancel();queue.Clear();}
}
