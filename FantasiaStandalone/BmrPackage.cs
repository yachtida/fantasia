using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace Fantasia;

internal sealed record BmrPackageFile(string Name,long Size,string Sha256);
internal sealed record BmrPackageSpec(Uri Url,string Folder,long Size,string Sha256,IReadOnlyList<BmrPackageFile> Files);

// The verified release, not "latest": changing either the binaries or ZIP requires
// a reviewed Fantasia update. No BMR executable is bundled or loaded here.
internal static class BmrPinnedPackage
{
    internal const string Version="7.5.8.39 / IPC preview 1";
    internal const string SourceCommit="7da82fbe80e87986bc1e7222dbcd2306d429414d";
    internal const string ReleasePage="https://github.com/yachtida/bossmodreborn/releases/tag/fantasia-readonly-7_5_8_39-preview1";
    internal static readonly BmrPackageSpec Spec=new(
        new Uri("https://github.com/yachtida/bossmodreborn/releases/download/fantasia-readonly-7_5_8_39-preview1/BossModReborn-7.5.8.39-fantasia-readonly-preview.1.zip"),
        "7.5.8.39-preview1-d389e725",20013290,"d389e725b0c8eab77c9bc2c4458e59f91430d715dc7fa673211c6fc4235152d4",
        [
            new("licenses/GPL-3.0.txt",35823,"230184f60bae2feaf244f10a8bac053c8ff33a183bcc365b4d8b876d2b7f4809"),
            new("licenses/LGPL-3.0.txt",7817,"7d3a95e5e06978064ed3f8e2b7c8f845e7fd8a405294727cc708f94cb83b8059"),
            new("BossModReborn.dll",114788864,"e08a9ab5d5c1eb5ec6234ccb08bfcc68f4ff0f880d57489d4606d1fbdd05b192"),
            new("BossModReborn.json",1123,"3a4b084f43d5dd4431f30e89f46c7d7633d657a1d621fa92f26ea678332a3598"),
            new("LICENSE",1533,"08a4a87d40591a37d1c54a987c575304487c757d6d9006e26e5822a6364998ba"),
            new("README-Fantasia-IPC.md",5728,"80c38b7cdb315951f6d477897c8056d9097f2b2dda5ea800ad16051aa238f265"),
            new("RebornMaterial.dll",524288,"54ac0b70732587919c443cd233b44ff0ee4eaecaa27c450baf05e60b2c054ad4"),
            new("RebornPresets.json",628,"c093b2f91db169f50204f7e70e5f3e0d4feb4c78a46f7ce62d9ce86b1f72bc05"),
            new("SOURCE-COMMIT.txt",42,"8b6f55fdd1b25795a315728f136030523a7e981d0f5bdaf5b234f3c77cd5b2c0"),
            new("THIRD_PARTY_NOTICES.md",1740,"a2fdd8e4716ab7fdee122a2da4f15dd595a188bc76860907f554ef61e2b22678"),
        ]);
}

internal static class BmrPackage
{
    private const long MaxCompressed=32L*1024*1024, MaxExpanded=160L*1024*1024;
    internal const string CacheName="bmr-compatibility";
    internal static HttpClient CreateClient()=>new(new HttpClientHandler
    {
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,UseDefaultCredentials=false
    }){Timeout=Timeout.InfiniteTimeSpan};

    internal static string Destination(string config,BmrPackageSpec spec)=>Path.Combine(Path.GetFullPath(config),CacheName,spec.Folder);
    internal static bool PermittedUri(Uri uri)=>uri.IsAbsoluteUri&&uri.Scheme==Uri.UriSchemeHttps&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&
        uri.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    private static IOException Invalid(string why)=>new(why);
    private static void NotLink(string path)
    {
        // Includes junctions/reparse points and Unix symbolic links. Refuse to
        // follow a pre-existing redirect inside this dedicated managed cache.
        try{if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw Invalid("専用フォルダー内のリンクは使用できません。");}
        catch(FileNotFoundException){}
        catch(DirectoryNotFoundException){}
    }
    private static void NewSafeDirectory(string path)
    {
        NotLink(path);
        Directory.CreateDirectory(path);
        NotLink(path);
    }
    private static string SafeFile(string directory,string name)
    {
        if(string.IsNullOrEmpty(name)||name.Contains('\\')||name.Contains(':')||
           name.Split('/').Any(part=>part.Length==0||part is "." or ".."))
            throw Invalid("ZIP内に安全でないパスがあります。");
        var root=Path.GetFullPath(directory)+Path.DirectorySeparatorChar;
        var file=Path.GetFullPath(Path.Combine(directory,name.Replace('/',Path.DirectorySeparatorChar)));
        if(!file.StartsWith(root,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            throw Invalid("ZIP内に安全でないパスがあります。");
        return file;
    }
    private static string Hex(byte[] digest)=>Convert.ToHexStringLower(digest);
    private static void ConfirmSpec(BmrPackageSpec spec)
    {
        if(spec.Size<=0||spec.Size>MaxCompressed||spec.Files.Count is <1 or >32||
           spec.Files.Any(f=>f.Size<=0||f.Size>MaxExpanded)||spec.Files.Sum(f=>f.Size)>MaxExpanded||
           spec.Files.Select(f=>f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=spec.Files.Count||
           spec.Folder.IndexOfAny(['/', '\\', ':'])>=0||spec.Folder is "" or "." or ".."||
           !PermittedUri(spec.Url))
            throw Invalid("互換版の配布情報が不正です。");
    }

    // Read only; no network or filesystem writes during verification.
    internal static async Task<string?> CachedAsync(string config,BmrPackageSpec spec,CancellationToken token)
    {
        ConfirmSpec(spec);
        var folder=Destination(config,spec);
        NotLink(Path.GetFullPath(config));NotLink(Path.Combine(Path.GetFullPath(config),CacheName));NotLink(folder);
        if(File.Exists(folder))throw Invalid("専用フォルダーと同名のファイルがあります。上書きしません。");
        if(!Directory.Exists(folder))return null;
        await VerifyTreeAsync(folder,spec,token).ConfigureAwait(false);
        return Path.Combine(folder,"BossModReborn.dll");
    }
    internal static async Task<string> PrepareAsync(HttpClient http,string config,BmrPackageSpec spec,Action<string> progress,CancellationToken token)
    {
        ConfirmSpec(spec);
        progress("保存済みファイルを確認中…");
        var existing=await CachedAsync(config,spec,token).ConfigureAwait(false);
        if(existing!=null)return existing;
        token.ThrowIfCancellationRequested();
        var final=Destination(config,spec);
        string cache=Path.GetDirectoryName(final)!;
        NewSafeDirectory(Path.GetFullPath(config));NewSafeDirectory(cache);
        string staging=Path.Combine(cache,".staging-"+Guid.NewGuid().ToString("N"));
        NewSafeDirectory(staging);
        try
        {
            var archive=Path.Combine(staging,"download.zip");
            var content=Path.Combine(staging,"content");
            await FetchAsync(http,spec,archive,progress,token).ConfigureAwait(false);
            progress("固定SHA-256照合済み・ファイル展開中…");
            NewSafeDirectory(content);
            await ExtractAsync(archive,content,spec,token).ConfigureAwait(false);
            await VerifyTreeAsync(content,spec,token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            // Same-volume publish: never update an existing/possibly loaded DLL.
            NotLink(cache);NotLink(final);
            if(Directory.Exists(final)||File.Exists(final))throw Invalid("同じ保存先が既にあります。既存ファイルは変更していません。");
            Directory.Move(content,final);
            return Path.Combine(final,"BossModReborn.dll");
        }
        finally
        {
            // Only clean up this operation's randomly named staging directory.
            try{NotLink(staging);Directory.Delete(staging,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    private static async Task<HttpResponseMessage> GetAsync(HttpClient http,Uri url,CancellationToken token)
    {
        for(int i=0;i<4;i++)
        {
            if(!PermittedUri(url))throw Invalid("許可されていない配布先への転送を拒否しました。");
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd("Fantasia-BMR-setup/1.0");
            request.Headers.CacheControl=new(){NoCache=true};
            var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                using(response)
                {
                    var target=response.Headers.Location??throw Invalid("配布先の転送情報がありません。");
                    url=new Uri(url,target);
                }
                continue;
            }
            return response;
        }
        throw Invalid("配布先の転送回数が多すぎます。");
    }
    internal static async Task FetchAsync(HttpClient http,BmrPackageSpec spec,string archive,Action<string> progress,CancellationToken token)
    {
        ConfirmSpec(spec);
        using var response=await GetAsync(http,spec.Url,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentLength is long length&&length!=spec.Size)
            throw Invalid("配布ZIPのサイズが固定値と異なります。");
        await using var from=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var to=new FileStream(archive,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
        using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block=new byte[65536];long count=0;int got,last=-1;
        while((got=await from.ReadAsync(block,token).ConfigureAwait(false))!=0)
        {
            count+=got;
            if(count>spec.Size)throw Invalid("配布ZIPがサイズ上限を超えました。");
            sha.AppendData(block,0,got);await to.WriteAsync(block.AsMemory(0,got),token).ConfigureAwait(false);
            int percent=(int)(count*100/spec.Size);
            if(percent!=last){last=percent;progress($"ダウンロード {percent}%（{count/1048576.0:0.0}/{spec.Size/1048576.0:0.0} MiB）");}
        }
        if(count!=spec.Size||Hex(sha.GetHashAndReset())!=spec.Sha256)
            throw Invalid("配布ZIPのSHA-256またはサイズが一致しません。展開・登録は行いません。");
    }
    // Called only after the compressed archive's pinned size/hash was checked.
    // Verify all names, exact lengths and hashes before anything is published.
    internal static async Task ExtractAsync(string archive,string directory,BmrPackageSpec spec,CancellationToken token)
    {
        ConfirmSpec(spec);
        using var zip=ZipFile.OpenRead(archive);
        var files=spec.Files.ToDictionary(f=>f.Name,StringComparer.Ordinal);
        if(zip.Entries.Count!=files.Count)throw Invalid("ZIP内のファイル個数が不正です。");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            var target=SafeFile(directory,entry.FullName);
            int unixType=(entry.ExternalAttributes>>16)&0xF000;
            if(!files.TryGetValue(entry.FullName,out var expected)||!seen.Add(entry.FullName)||
               entry.Length!=expected.Size||(unixType!=0&&unixType!=0x8000)||(entry.ExternalAttributes&0x410)!=0)
                throw Invalid("ZIP内のファイル名・属性・サイズが配布情報と一致しません。");
            var parent=Path.GetDirectoryName(target)!;
            if(parent!=directory)NewSafeDirectory(parent);
            NotLink(target);
            await using var from=entry.Open();
            await using var to=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
            using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var block=new byte[65536];int got;long count=0;
            while((got=await from.ReadAsync(block,token).ConfigureAwait(false))!=0)
            {
                count+=got;if(count>expected.Size)throw Invalid("展開サイズが上限を超えました。");
                sha.AppendData(block,0,got);
                await to.WriteAsync(block.AsMemory(0,got),token).ConfigureAwait(false);
            }
            if(count!=expected.Size||Hex(sha.GetHashAndReset())!=expected.Sha256)
                throw Invalid("展開したファイルのSHA-256が一致しません。");
        }
    }
    private static async Task VerifyTreeAsync(string folder,BmrPackageSpec spec,CancellationToken token)
    {
        var expected=spec.Files.ToDictionary(f=>f.Name,StringComparer.Ordinal);
        var dirs=expected.Keys.Select(Path.GetDirectoryName).Where(n=>!string.IsNullOrEmpty(n)).Select(n=>n!.Replace('\\','/')).ToHashSet(StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var seenDirs=new HashSet<string>(StringComparer.Ordinal);
        async Task Walk(string parent)
        {
            NotLink(parent);
            foreach(var path in Directory.EnumerateFileSystemEntries(parent))
            {
                token.ThrowIfCancellationRequested();NotLink(path);
                var relative=Path.GetRelativePath(folder,path).Replace('\\','/');
                if(Directory.Exists(path))
                {
                    if(!dirs.Contains(relative)||!seenDirs.Add(relative))throw Invalid("専用フォルダーに未確認のディレクトリーがあります。");
                    await Walk(path).ConfigureAwait(false);continue;
                }
                if(!expected.TryGetValue(relative,out var f)||!seen.Add(relative)||(new FileInfo(path)).Length!=f.Size)
                    throw Invalid("専用フォルダーのファイルが変更されています。上書きしません。");
                await using var s=File.OpenRead(path);
                if(Hex(await SHA256.HashDataAsync(s,token).ConfigureAwait(false))!=f.Sha256)
                    throw Invalid("専用フォルダーのSHA-256が一致しません。上書きしません。");
            }
        }
        await Walk(folder).ConfigureAwait(false);
        if(seen.Count!=expected.Count)throw Invalid("専用フォルダーに不足ファイルがあります。上書きしません。");
    }
}
