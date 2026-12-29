using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Fantasia;

int checks=0;
void Check(bool ok,string why){if(!ok)throw new Exception(why);++checks;}
async Task Reject(Func<Task> action,string why)
{
    try{await action();}catch(Exception e) when(e is IOException or HttpRequestException or OperationCanceledException or InvalidDataException){++checks;return;}
    throw new Exception("Accepted "+why);
}
string Hex(byte[] data)=>Convert.ToHexStringLower(SHA256.HashData(data));
byte[] Zip(params (string name,byte[] data,int attributes)[] files)
{
    using var mem=new MemoryStream();
    using(var z=new ZipArchive(mem,ZipArchiveMode.Create,true))
        foreach(var (name,data,attributes) in files)
        {
            var e=z.CreateEntry(name);e.ExternalAttributes=attributes;using var s=e.Open();s.Write(data);
        }
    return mem.ToArray();
}
var dll="sample binary for test only"u8.ToArray();var json="{}"u8.ToArray();
var bytes=Zip(("BossModReborn.dll",dll,0),("BossModReborn.json",json,0));
BmrPackageSpec spec=new(new("https://github.com/test/repo/releases/download/fixed/test.zip"),"test-pinned",bytes.LongLength,Hex(bytes),
    [new("BossModReborn.dll",dll.LongLength,Hex(dll)),new("BossModReborn.json",json.LongLength,Hex(json))]);
string root=Path.Combine(Path.GetTempPath(),"fantasia-bmr-setup-smoke-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
string Config(string name)=>Path.Combine(root,name);
string FileIn(string config,string file)=>Path.Combine(BmrPackage.Destination(config,spec),file);
var progress=new List<string>();
var token=CancellationToken.None;
HttpClient Create(byte[] data)=>new Handler(data).Client;
async Task<string> Prepare(string config,HttpClient client,BmrPackageSpec? test=null)=>await BmrPackage.PrepareAsync(client,config,test??spec,progress.Add,token);
void NoPublished(string config)=>Check(!Directory.Exists(BmrPackage.Destination(config,spec))&&
    (!Directory.Exists(Path.Combine(config,BmrPackage.CacheName))||!Directory.EnumerateFileSystemEntries(Path.Combine(config,BmrPackage.CacheName)).Any()),"failed publish cleans owned staging");
try
{
    string clean=Config("clean");
    var handler=new Handler(bytes);using var http=handler.Client;
    Check(await BmrPackage.CachedAsync(clean,spec,token)==null&&!Directory.Exists(clean),"cache probe is read only");
    string path=await Prepare(clean,http);
    Check(path==FileIn(clean,"BossModReborn.dll")&&File.ReadAllBytes(path).SequenceEqual(dll),"correct download and publish");
    Check(handler.Requests==1&&progress.Any(x=>x.Contains("100%"))&&progress.Any(x=>x.Contains("SHA-256")),"visible progress");
    Check(await Prepare(clean,http)==path&&handler.Requests==1,"reuse without network");
    Check(!Directory.EnumerateFileSystemEntries(Path.Combine(clean,BmrPackage.CacheName)).Any(x=>Path.GetFileName(x).StartsWith(".staging-")),"staging removed");
    File.WriteAllBytes(path,Enumerable.Repeat((byte)'X',dll.Length).ToArray());
    var modified=File.ReadAllBytes(path);
    await Reject(async()=>{await Prepare(clean,http);},"tampered existing DLL");
    Check(File.ReadAllBytes(path).SequenceEqual(modified)&&handler.Requests==1,"never overwrite even corrupt cache");

    var badHash=bytes.ToArray();badHash[^1]^=1;
    using(var h=Create(badHash)){await Reject(async()=>{await Prepare(Config("hash"),h);},"archive hash mismatch");NoPublished(Config("hash"));}
    using(var h=Create(bytes[..^1])){await Reject(async()=>{await Prepare(Config("short"),h);},"truncated archive");NoPublished(Config("short"));}
    using(var h=Create([..bytes,0])){await Reject(async()=>{await Prepare(Config("large"),h);},"oversize archive");NoPublished(Config("large"));}
    using(var h=new Handler(bytes){Chunked=true}.Client)
    {
        Check(await Prepare(Config("chunked"),h)==FileIn(Config("chunked"),"BossModReborn.dll"),"stream without Content-Length supported");
    }
    using(var h=new Handler([..bytes,0]){Chunked=true}.Client){await Reject(async()=>{await Prepare(Config("large-chunked"),h);},"streamed size limit");NoPublished(Config("large-chunked"));}
    var redirectGood=new Handler(bytes){Redirect=new("https://release-assets.githubusercontent.com/asset?test=1")};
    using(var h=redirectGood.Client)Check(await Prepare(Config("redirect-good"),h)==FileIn(Config("redirect-good"),"BossModReborn.dll")&&redirectGood.Requests==2,"approved HTTPS redirect");
    foreach(var uri in new[]{"http://github.com/test","https://some-other-host.invalid/test","https://github.com.attacker.invalid/test","https://user@github.com/test","https://github.com:777/test"})
    {
        var r=new Handler(bytes){Redirect=new(uri)};using var h=r.Client;
        await Reject(async()=>{await Prepare(Config("redirect-bad-"+checks),h);},"bad redirect "+uri);Check(r.Requests==1,"never contact disallowed redirect");
    }
    var untrusted=new[]{
        ("path",Zip(("../escape.dll",dll,0),("BossModReborn.json",json,0))),
        ("absolute",Zip(("/BossModReborn.dll",dll,0),("BossModReborn.json",json,0))),
        ("unexpected",Zip(("untrusted.dll",dll,0),("BossModReborn.json",json,0))),
        ("case",Zip(("bossmodreborn.dll",dll,0),("BossModReborn.json",json,0))),
        ("dupe",Zip(("BossModReborn.dll",dll,0),("BossModReborn.dll",dll,0))),
        ("symlink",Zip(("BossModReborn.dll",dll,unchecked((int)0xA0000000)),("BossModReborn.json",json,0))),
        ("junction",Zip(("BossModReborn.dll",dll,0x400),("BossModReborn.json",json,0))),
        ("wrong-size",Zip(("BossModReborn.dll",[1],0),("BossModReborn.json",json,0))),
        ("wrong-entry-hash",Zip(("BossModReborn.dll",modified,0),("BossModReborn.json",json,0))),
    };
    foreach(var (name,archive) in untrusted)
    {
        var test=spec with{Size=archive.LongLength,Sha256=Hex(archive)};
        using var h=Create(archive);await Reject(async()=>{await Prepare(Config(name),h,test);},"unsafe archive "+name);NoPublished(Config(name));
    }
    var tooLarge=spec with{Size=33L*1024*1024};await Reject(async()=>{await BmrPackage.CachedAsync(Config("tooLarge"),tooLarge,token);},"compressed bound");
    await Reject(async()=>{await BmrPackage.CachedAsync(Config("expanded"),spec with{Files=[new("BossModReborn.dll",161L*1024*1024,Hex(dll))]},token);},"expanded bound");
    var canceled=new CancellationToken(true);
    await Reject(async()=>{await BmrPackage.PrepareAsync(http,Config("canceled"),spec,_=>{},canceled);},"canceled");
    Check(!Directory.Exists(Config("canceled")),"cancel before filesystem mutation");
    if(!OperatingSystem.IsWindows())
    {
        var separate=Config("separate");Directory.CreateDirectory(separate);File.WriteAllText(Path.Combine(separate,"keep.txt"),"KEEP");
        var linkConfig=Config("link");Directory.CreateDirectory(linkConfig);Directory.CreateSymbolicLink(Path.Combine(linkConfig,BmrPackage.CacheName),separate);
        await Reject(async()=>{await Prepare(linkConfig,http);},"cache symlink");
        Check(Directory.EnumerateFiles(separate).Single()==Path.Combine(separate,"keep.txt"),"unrelated folder untouched");
    }

    // Actual production Draw entry, fake Dalamud API and HTTP. No native plugin
    // manager side effects or game-process loading are present in this harness.
    var uiConfig=Config("ui");
    var pi=new FakePi(uiConfig);Service.PluginInterface=pi;
    var ordinary=new FakeInstalled{IsLoaded=true};pi.Plugins.Add(ordinary);
    var uiHandler=new Handler(bytes);using var setup=new BmrSetup(pi,spec,()=>uiHandler.Client);
    bool TextHas(string s)=>ImGui.Texts.Any(x=>x.Contains(s,StringComparison.Ordinal));
    void Draw(string? click=null){ImGui.Clear();ImGui.Click=click;setup.Draw();}
    async Task WaitFor(string s)
    {
        for(int i=0;i<300;i++){Draw();if(TextHas(s))return;await Task.Delay(10);}
        throw new Exception("UI did not show "+s+"; "+string.Join(" / ",ImGui.Texts));
    }
    await WaitFor("まだ取得されていません");
    Check(uiHandler.Requests==0&&TextHas("通知IPCが不足")&&TextHas("Hints.GetGlobalHints"),"status & exact missing API, no automatic network");
    Draw("既存BMRの管理を開く");Check(pi.InstallerOpen==1,"public installer opens only");
    Draw("互換BMRをダウンロード・準備");
    await WaitFor("全ファイルSHA-256照合完了");
    Check(uiHandler.Requests==1&&File.Exists(FileIn(uiConfig,"BossModReborn.dll")),"download via actual settings button");
    Draw("DLLパスをコピーしてDalamud設定を開く");Check(pi.SettingsOpen==0&&ImGui.Clipboard==null,"loaded ordinary BMR blocks registration handoff");
    ordinary.IsLoaded=false;
    await Task.Delay(1550);Draw();
    Draw("DLLパスをコピーしてDalamud設定を開く");await WaitFor("全ファイルSHA-256照合完了");
    Check(pi.SettingsOpen==1&&pi.Page==Dalamud.Interface.SettingsOpenKind.Experimental&&ImGui.Clipboard==FileIn(uiConfig,"BossModReborn.dll"),"verified DLL path copied and public Experimental settings opened");
    File.WriteAllBytes(FileIn(uiConfig,"BossModReborn.dll"),modified);
    Draw("DLLパスをコピーしてDalamud設定を開く");await WaitFor("一致しません");
    Check(pi.SettingsOpen==1&&uiHandler.Requests==1,"reverify on handoff blocks corrupted cache");
    string[] gates=["ApiVersion","Modules.GetForDuty","HasActiveModule","ActiveModuleType","Hints.GetPlayerHints","Hints.GetGlobalHints","Hints.NextRaidwideDamageIn","Hints.NextTankbusterDamageIn"];
    foreach(var n in gates)pi.Gates.Add("BossModReborn."+n);
    ordinary.IsLoaded=true;
    using(var connected=new BmrSetup(pi,spec,()=>throw new Exception("No fetch needed")))
    {
        ImGui.Clear();connected.Draw();Check(TextHas("8 API OK")&&!ImGui.Buttons.Contains("互換BMRをダウンロード・準備"),"compatible BMR is reused");
        ImGui.Click="BMR設定を開く";connected.Draw();Check(ordinary.Opened==1,"public BMR config UI opens");
    }
    pi.Major=2;using(var wrong=new BmrSetup(pi,spec))
    {ImGui.Clear();wrong.Draw();Check(TextHas("API 2.0 は非互換"),"API mismatch diagnosed");}

    // Optional exact production ZIP: use the real pinned release bytes, not
    // an unverified generated fixture or a mock archive built from source.
    if(args.Length==1)
    {
        if(args[0]=="--live")
        {
            using var live=BmrPackage.CreateClient();using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var actual=await BmrPackage.PrepareAsync(live,Config("published"),BmrPinnedPackage.Spec,progress.Add,timeout.Token);
            Check(new FileInfo(actual).Length==114788864,"live GitHub download, all ten files verified");
            Check(await BmrPackage.CachedAsync(Config("published"),BmrPinnedPackage.Spec,token)==actual,"live cache reverified");
        }
        else
        {
            var published=File.ReadAllBytes(args[0]);
            Check(Hex(published)==BmrPinnedPackage.Spec.Sha256&&published.Length==BmrPinnedPackage.Spec.Size,"published SHA256 & byte count");
            var real=new Handler(published);using var h=real.Client;
            var actual=await BmrPackage.PrepareAsync(h,Config("published"),BmrPinnedPackage.Spec,progress.Add,token);
            Check(new FileInfo(actual).Length==114788864&&real.Requests==1,"published ZIP all ten files validated and extracted");
            Check(await BmrPackage.CachedAsync(Config("published"),BmrPinnedPackage.Spec,token)==actual,"published cache reverified");
        }
    }
    Console.WriteLine($"PASS {checks} assertions: pinned release installer, fault cases, actual setup UI with fake public Dalamud API and HTTP"+(args.Length==1?", actual published ZIP":"")+". No game client or real plugin registration.");
}
finally {Directory.Delete(root,true);}

sealed class Handler(byte[] data):HttpMessageHandler
{
    public Uri? Redirect;
    public bool Chunked;
    public int Requests;
    public HttpClient Client=>new(this,false);
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        Requests++;
        if(Redirect!=null&&Requests==1)
        {var r=new HttpResponseMessage(HttpStatusCode.Found);r.Headers.Location=Redirect;return Task.FromResult(r);}
        HttpContent content=Chunked?new NonseekContent(data):new ByteArrayContent(data);
        if(!Chunked)content.Headers.ContentLength=data.LongLength;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=content});
    }
}
sealed class NonseekContent(byte[] data):HttpContent
{
    protected override Task SerializeToStreamAsync(Stream s,TransportContext? c)=>s.WriteAsync(data).AsTask();
    protected override bool TryComputeLength(out long length){length=0;return false;}
}
