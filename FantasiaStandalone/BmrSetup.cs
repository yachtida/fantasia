using System.Diagnostics;
using System.Net.Http;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Plugin;

namespace Fantasia;

// Explicit user actions only; installing/loading plugins is left to Dalamud's
// supported UI. This wrapper never changes BMR or Dalamud configuration.
internal sealed class BmrSetup(IDalamudPluginInterface pi,BmrPackageSpec? descriptor=null,Func<HttpClient>? createClient=null):IDisposable
{
    private readonly string config=pi.ConfigDirectory.FullName;
    private readonly BmrPackageSpec spec=descriptor??BmrPinnedPackage.Spec;
    private readonly Func<HttpClient> factory=createClient??BmrPackage.CreateClient;
    private Task<string?>? worker;
    private CancellationTokenSource? cancellation;
    private string? verifiedDll;
    private string status="互換版は未確認です。";
    private string progress="";
    private bool checkedCache,disposed,registrationRequested;
    private BmrDalamudReader? reader;
    private long nextProbe;
    private string connection="接続確認中…";
    private bool compatible,pluginListKnown;
    private int installed,loaded;
    private string? missing;
    private bool incompatibleLoaded=>loaded!=0&&!compatible;

    private void Start(bool download,bool register=false)
    {
        if(disposed||worker!=null)return;
        checkedCache=true;registrationRequested=register;
        verifiedDll=null;status="";Volatile.Write(ref progress,download?"取得準備中…":"保存済みファイルを確認中…");
        cancellation=new(TimeSpan.FromMinutes(4));
        var ct=cancellation.Token;
        worker=Task.Run<string?>(async()=>
        {
            if(!download)return await BmrPackage.CachedAsync(config,spec,ct).ConfigureAwait(false);
            using var http=factory();
            return await BmrPackage.PrepareAsync(http,config,spec,s=>Volatile.Write(ref progress,s),ct).ConfigureAwait(false);
        });
    }
    private void Poll()
    {
        if(worker is not {IsCompleted:true} task)return;
        worker=null;
        bool register=registrationRequested;registrationRequested=false;
        cancellation?.Dispose();cancellation=null;
        try
        {
            verifiedDll=task.GetAwaiter().GetResult();
            status=verifiedDll==null?"互換版はまだ取得されていません。":"保存済み・全ファイルSHA-256照合完了（登録は別途必要）。";
            if(register&&verifiedDll!=null)
            {
                // Reverify bytes on explicit path handoff; if another BMR loaded
                // during verification, don't offer a duplicate registration.
                Probe(true);
                if(!pluginListKnown||loaded!=0||compatible)status="BMRの状態が変わりました。接続状態を確認してください。";
                else Guard(()=>
                {
                    ImGui.SetClipboardText(verifiedDll);
                    return pi.OpenDalamudSettingsTo(SettingsOpenKind.Experimental);
                });
            }
        }
        catch(OperationCanceledException){status="確認・取得を中止しました。既存プラグインは変更していません。";}
        catch(Exception e)
        {
            verifiedDll=null;
            // Network messages can include a short-lived URL; don't render it.
            string detail=e is HttpRequestException h?$"ダウンロード失敗 ({h.StatusCode?.ToString()??"接続エラー"})":
                e is IOException?e.Message:"保存・展開できませんでした。";
            status=detail+" 既存の登録・設定は変更していません。";
        }
    }
    private void Probe(bool force=false)
    {
        long now=Environment.TickCount64;
        if(!force&&now<nextProbe)return;
        nextProbe=now+1500;compatible=false;missing=null;
        installed=loaded=0;pluginListKnown=false;
        try
        {
            var bmr=pi.InstalledPlugins.Where(p=>p.InternalName=="BossModReborn").ToArray();
            installed=bmr.Length;loaded=bmr.Count(p=>p.IsLoaded);pluginListKnown=true;
            if(loaded>1){connection="同一BMRが複数起動しています。1つだけにしてください。";return;}
            reader??=new();
            var absent=reader.MissingEndpoints();
            if(absent.Count!=0)
            {
                missing=string.Join("、",absent);
                connection=loaded!=0?"BMR有効：通知IPCが不足（通常版など）":installed!=0?"BMR導入済み・未接続（有効化されていません）":"BMR未導入／未接続";
                return;
            }
            var (major,minor)=reader.ApiVersion();
            if(major!=1){connection=$"BMR接続：API {major}.{minor} は非互換（必要 1.x）";return;}
            compatible=true;connection=$"BMR接続済み • API {major}.{minor} / 8 API OK";
        }
        catch(Exception){reader=null;connection="BMRの通知IPCを確認できません。再確認します。";}
    }
    internal void Draw()
    {
        Probe();Poll();
        if(!checkedCache&&!compatible)Start(false);
        ImGui.TextUnformatted("戦闘通知エンジン • Boss Mod Reborn");
        ImGui.TextWrapped(connection);
        if(missing!=null&&ImGui.TreeNode("不足APIの詳細##BmrCompat"))
        {
            ImGui.TextWrapped("BossModReborn. : "+missing);ImGui.TreePop();
        }
        // If already compatible, there is no need to fetch our optional backport.
        if(compatible&&!checkedCache)
        {
            DrawConnectedHelp();ImGui.Separator();return;
        }
        ImGui.TextWrapped("固定互換版 "+BmrPinnedPackage.Version+"（非公式IPC対応版、約19.1 MiB / 展開約110 MiB）。");
        ImGui.TextWrapped(worker!=null?Volatile.Read(ref progress):status);
        if(!compatible)
        {
            ImGui.BeginDisabled(worker!=null);
            if(ImGui.Button(verifiedDll!=null?"保存済み互換版を再検証":"互換BMRをダウンロード・準備"))Start(true);
            ImGui.EndDisabled();
            if(worker!=null){ImGui.SameLine();if(ImGui.SmallButton("中止##BmrSetup"))cancellation?.Cancel();}
        }
        if(incompatibleLoaded)
        {
            ImGui.TextWrapped("通常版と互換版は同じプラグインIDです。同時起動はできません。設定をバックアップし、先に通常版を無効化（必要ならアンインストール）してください。");
            if(ImGui.SmallButton("既存BMRの管理を開く"))Guard(()=>pi.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins,"BossMod Reborn"));
        }
        if(verifiedDll is {} ready&&worker==null)
        {
            ImGui.TextWrapped("互換版のファイルは準備済みです。Dalamudの実験的機能 → 開発者モード（Enable Developer Mode）→ Dev Plugin Locations の最下段にパスを貼り付け、「＋」→ 保存。インストール済み一覧で互換版を有効にしてください。");
            ImGui.BeginDisabled(!pluginListKnown||incompatibleLoaded||compatible);
            if(ImGui.Button("DLLパスをコピーしてDalamud設定を開く"))Start(false,true);
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.SmallButton("保存フォルダーを開く"))Guard(()=>
            {
                using var process=Process.Start(new ProcessStartInfo(Path.GetDirectoryName(ready)!){UseShellExecute=true});
                return process!=null;
            });
            ImGui.TextWrapped(ready);
        }
        if(!compatible)
        {
            ImGui.TextWrapped("この操作はダウンロードと検証だけです。BMRの設定・他のプラグイン・登録済みDLLは変更しません。自動登録・自動有効化の公開APIはないため、最後の登録操作はDalamudで行います。開発者モードは他の挙動にも影響する場合があります。");
            if(worker==null&&verifiedDll==null&&status.Contains("専用フォルダー",StringComparison.Ordinal))
            {
                ImGui.TextWrapped("既存ファイルに問題がある場合は登録を解除してゲームを終了し、保存先フォルダー名を変更してから再取得してください。上書きは行いません。");
                ImGui.TextWrapped(BmrPackage.Destination(config,spec));
            }
            if(ImGui.SmallButton("互換版の配布ページ"))Guard(()=>
            {
                using var process=Process.Start(new ProcessStartInfo(BmrPinnedPackage.ReleasePage){UseShellExecute=true});return process!=null;
            });
        }
        else DrawConnectedHelp();
        ImGui.Separator();
    }
    private void DrawConnectedHelp()
    {
        ImGui.TextWrapped("戦闘通知は接続済みです。必要ならBMR側の自動戦闘・自動操作を無効化し、既存HUD・レーダーは非表示にしてください（Fantasiaは設定を変更しません）。");
        if(ImGui.SmallButton("BMR設定を開く"))Guard(()=>
        {
            var p=pi.InstalledPlugins.FirstOrDefault(p=>p.InternalName=="BossModReborn"&&p.IsLoaded);
            if(p?.HasConfigUi==true)p.OpenConfigUi();else if(p?.HasMainUi==true)p.OpenMainUi();else return false;
            return true;
        });
    }
    // Never open settings later if the user closed or left the initiating tab.
    internal void CloseTab()=>registrationRequested=false;
    private void Guard(Func<bool> run)
    {
        try{if(!run())status="画面・フォルダーを開けませんでした。上の手順から手動で開いてください。";}
        catch(Exception){status="画面・フォルダーを開けませんでした。上の手順から手動で開いてください。";}
    }
    public void Dispose()
    {
        disposed=true;
        var cts=cancellation;cts?.Cancel();
        if(worker is {} task)_=task.ContinueWith(t=>{_=t.Exception;cts?.Dispose();},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        else cts?.Dispose();
        cancellation=null;worker=null;
    }
}
