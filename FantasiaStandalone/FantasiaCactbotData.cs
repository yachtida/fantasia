using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Fantasia;

// The upstream archive is optional, fetched on explicit user action, and kept
// unchanged in the player's configuration directory along with its LICENSE.
// Fantasia distributes only its independent reader; upstream code is never run.
internal sealed class FantasiaCactbotData:IDisposable
{
    public const string SourceCommit="3b179f895b994fdd7c40fb3643b0b7dd1778b68d";
    public const string SourcePage="https://github.com/OverlayPlugin/cactbot/tree/main";
    // Explicit refresh downloads the pinned tested upstream; the previous validated ZIP remains available on failure.
    public const string ArchiveUrl="https://codeload.github.com/OverlayPlugin/cactbot/zip/3b179f895b994fdd7c40fb3643b0b7dd1778b68d";
    private const long MaxArchive=128L*1024*1024;
    private readonly string file;
    private readonly CancellationTokenSource lifetime=new();
    private Task? work;
    private volatile CactbotIndex? _index;
    private volatile string _status="cactbotの補足データは未取得（任意）";
    private int _revision;
    public FantasiaCactbotData(string dir)
    {
        file=Path.Combine(dir,"cactbot-source.zip");
        if(File.Exists(file))Begin(file,false);
    }
    public CactbotIndex? Index=>_index;
    public int Revision=>Volatile.Read(ref _revision);
    public string Status=>_status;
    public bool Busy=>work is {IsCompleted:false};
    public void Download()=>Begin(null,true);
    public void Import(string path)
    {
        if(string.IsNullOrWhiteSpace(path)){_status="cactbotソースZIPのパスを指定してください。";return;}
        Begin(path.Trim().Trim('"'),false);
    }
    private void Begin(string? path,bool download)
    {
        if(Busy||lifetime.IsCancellationRequested)return;
        var token=lifetime.Token;
        _status=download?"cactbot公式ソースを取得中…":"cactbot攻略ルールを読み込み中…";
        work=Task.Run(async ()=>
        {
            string temp=file+".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                bool existing=!download&&path!=null&&Path.GetFullPath(path)==Path.GetFullPath(file);
                string archivePath=existing?file:temp;
                if(!existing)
                {
                    if(download)
                    {
                        using var http=new HttpClient(){Timeout=TimeSpan.FromMinutes(3)};
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("Fantasia-CactbotImport/1.0");
                        using var res=await http.GetAsync(ArchiveUrl,HttpCompletionOption.ResponseHeadersRead,token);
                        res.EnsureSuccessStatusCode();
                        if(res.Content.Headers.ContentLength>MaxArchive)throw new InvalidDataException("archive too large");
                        await using var input=await res.Content.ReadAsStreamAsync(token);
                        await CopyBounded(input,temp,token);
                    }
                    else
                    {
                        if(path==null||!File.Exists(path)||new FileInfo(path).Length>MaxArchive)throw new InvalidDataException("invalid source zip");
                        await using var input=File.OpenRead(path);
                        await CopyBounded(input,temp,token);
                    }
                }
                if(new FileInfo(archivePath).Length>MaxArchive)throw new InvalidDataException("archive too large");
                CactbotIndex index;
                using(var archive=ZipFile.OpenRead(archivePath))index=CactbotStaticImport.Parse(archive,token);
                token.ThrowIfCancellationRequested();
                if(!existing){if(File.Exists(file))File.Copy(file,file+".last-good",true);File.Move(temp,file,true);}
                _index=index;Interlocked.Increment(ref _revision);
                _status=$"cactbot攻略：{index.ZoneCount}エリア・{index.HintCount}件（実行可能な通知ルール {index.LiveCount}件、対象外 {index.Skipped}ファイル）";
            }
            catch(OperationCanceledException){_status="cactbotの取り込みを中止しました。";}
            catch(Exception e){_status="cactbot取り込み失敗："+e.GetType().Name+"（以前のデータは維持）";}
            finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
        },token);
    }
    private static async Task CopyBounded(Stream input,string destination,CancellationToken token)
    {
        await using var output=new FileStream(destination,FileMode.Create,FileAccess.Write,FileShare.None,65536,true);
        byte[] buf=new byte[65536];long length=0;int count;
        while((count=await input.ReadAsync(buf,token))>0)
        {
            length+=count;if(length>MaxArchive)throw new InvalidDataException("archive too large");
            await output.WriteAsync(buf.AsMemory(0,count),token);
        }
    }
    public void Dispose(){lifetime.Cancel();if(work is {} task)_=task.ContinueWith(t=>{_=t.Exception;lifetime.Dispose();});else lifetime.Dispose();}
}
