using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace Fantasia;

// The payload is data, not a loaded assembly. A small .NET Framework helper performs the
// checked file transaction after the exact game process has exited. Opt-in only.
internal sealed class FantasiaNavPatch
{
    private const string Version="1.2.3.15", Name="DotRecast.Detour.dll";
    private const string PayloadResource="Fantasia.NavPatch.Detour.dll", HelperResource="Fantasia.NavPatch.Helper.exe";
    private const string ManualFast="b17da351fa862442fcf9098f18fc88e3224b73856418e4f833eb08642019c591";
    private readonly string _configDir;
    private readonly string? _directory;
    private readonly string _statusPath,_pendingPath;
    private readonly byte[]? _payload,_helper;
    private readonly string _payloadHash;
    private string _status="",_detail="";
    private bool _canInstall,_canRestore,_busy;
    private long _nextPoll;
    private sealed record Pending(int Pid,long StartTicks);
    internal FantasiaNavPatch(IDalamudPluginInterface pi)
    {
        _configDir=pi.ConfigDirectory.FullName;
        _statusPath=Path.Combine(_configDir,"navpatch-status.txt");
        _pendingPath=Path.Combine(_configDir,"navpatch-pending.json");
        var conf=pi.ConfigDirectory.Parent;
        if(conf!=null&&string.Equals(conf.Name,"pluginConfigs",StringComparison.OrdinalIgnoreCase)&&conf.Parent!=null)
            _directory=Path.Combine(conf.Parent.FullName,"installedPlugins","vnavmesh",Version);
        _payload=ReadResource(PayloadResource);_helper=ReadResource(HelperResource);
        _payloadHash=_payload==null?"":Convert.ToHexString(SHA256.HashData(_payload)).ToLowerInvariant();
    }
    private static byte[]? ReadResource(string name)
    {
        using var resource=typeof(FantasiaNavPatch).Assembly.GetManifestResourceStream(name);
        if(resource==null)return null;
        using var bytes=new MemoryStream();resource.CopyTo(bytes);return bytes.ToArray();
    }
    private static string Hash(string path)
    {using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();}
    private Process? Worker()
    {
        try
        {
            if(!File.Exists(_pendingPath))return null;
            var p=JsonSerializer.Deserialize<Pending>(File.ReadAllText(_pendingPath));
            if(p==null)return null;
            var proc=Process.GetProcessById(p.Pid);
            if(proc.ProcessName=="Fantasia.NavPatch"&&proc.StartTime.ToUniversalTime().Ticks==p.StartTicks&&!proc.HasExited)return proc;
            proc.Dispose();
        }
        catch{}
        return null;
    }
    private bool ValidTarget(out string target)
    {
        target="";
        if(_directory==null||!Directory.Exists(_directory))return false;
        var parent=Directory.GetParent(_directory);
        if(parent==null||parent.GetDirectories().Any(d=>d.Name!=Version&&File.Exists(Path.Combine(d.FullName,"vnavmesh.json"))))return false;
        using var j=JsonDocument.Parse(File.ReadAllText(Path.Combine(_directory,"vnavmesh.json")));
        if(j.RootElement.GetProperty("InternalName").GetString()!="vnavmesh"||
           j.RootElement.GetProperty("AssemblyVersion").GetString()!=Version)return false;
        target=Path.Combine(_directory,Name);return File.Exists(target);
    }
    private void Refresh()
    {
        _nextPoll=Environment.TickCount64+1500;
        _canInstall=_canRestore=false;
        try
        {
            using var worker=Worker();
            _busy=worker!=null;
            if(File.Exists(_statusPath))_detail=File.ReadAllText(_statusPath);
            if(_busy){_status="ゲーム終了待ち。キャンセル可能です。";return;}
            if(!OperatingSystem.IsWindows()||_payload==null||_helper==null){_status="このビルドには高速版導入機能がありません。";return;}
            if(!ValidTarget(out var target)){_status=$"vnavmesh {Version} の単一インストールが必要です。";return;}
            var checksum=Hash(target);
            var backup=target+".fantasia-original.bak";
            var record=target+".fantasia-hashes.txt";
            bool verified=false;string original="",patched="";
            if(File.Exists(record))
            {
                var lines=File.ReadAllLines(record);
                if(lines.Length==2){original=lines[0];patched=lines[1];verified=File.Exists(backup)&&Hash(backup)==original;}
            }
            bool fast=checksum==_payloadHash||checksum==ManualFast||(verified&&checksum==patched);
            if(fast)
            {
                _status="高速版が導入されています。";
                _canRestore=verified&&checksum==patched;
                if(!_canRestore)_status+=" Fantasiaによる元版バックアップはありません。";
            }
            else if(File.Exists(backup)&&(!verified||checksum!=original))
                _status="既存のバックアップを検証できないため変更しません。";
            else if(File.Exists(record)&&original!=checksum)
                _status="保存済みの元版情報と一致しないため変更しません。";
            else {_status="通常版です。高速版の導入が可能です。";_canInstall=true;}
        }
        catch(Exception e){_status="vnavmeshの状態を確認できません。";_detail=e.Message;}
    }
    internal void Draw()
    {
        if(Environment.TickCount64>=_nextPoll)Refresh();
        ImGui.Separator();
        ImGui.TextUnformatted("vnavmesh 地上経路の高速化（実験的）");
        ImGui.TextWrapped($"対応版: {Version} のみ。飛行・メッシュ生成は変わりません。別プラグインのDLLを変更するため、ゲームを終了してから適用します。元版は自動バックアップします。");
        ImGui.TextWrapped(_status);
        if(!string.IsNullOrEmpty(_detail))ImGui.TextWrapped(_detail);
        ImGui.BeginDisabled(!_canInstall||_busy);
        if(ImGui.Button("高速版を導入（ゲーム終了後）"))Schedule(false);
        ImGui.EndDisabled();ImGui.SameLine();
        ImGui.BeginDisabled(!_canRestore||_busy);
        if(ImGui.Button("通常版に戻す（ゲーム終了後）"))Schedule(true);
        ImGui.EndDisabled();
        if(_busy&&ImGui.Button("導入・復元の予約を取り消す"))
        {
            try{using var worker=Worker();if(worker!=null){worker.Kill();File.WriteAllText(_statusPath,"予約を取り消しました。");}}
            catch(Exception e){_detail=e.Message;}
            _nextPoll=0;
        }
    }
    private void Schedule(bool restore)
    {
        try
        {
            Refresh();
            if(_busy||!(restore?_canRestore:_canInstall)||_payload==null||_helper==null||!ValidTarget(out var target))return;
            using var game=Process.GetCurrentProcess();
            if(game.ProcessName!="ffxiv_dx11"&&game.ProcessName!="ffxiv")throw new InvalidOperationException("FFXIV process not detected.");
            Directory.CreateDirectory(_configDir);
            string dir=Path.Combine(_configDir,"navpatch-staging",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string executable=Path.Combine(dir,"Fantasia.NavPatch.exe"),payload=Path.Combine(dir,Name);
            File.WriteAllBytes(executable,_helper);File.WriteAllBytes(payload,_payload);
            if(Hash(payload)!=_payloadHash)throw new IOException("Payload checksum mismatch.");
            var info=new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=dir};
            foreach(var arg in new[]{restore?"restore":"install",game.Id.ToString(),game.StartTime.ToUniversalTime().Ticks.ToString(),
                _directory!,payload,Hash(target),_payloadHash,_statusPath})info.ArgumentList.Add(arg);
            using var worker=Process.Start(info)??throw new InvalidOperationException("Helper did not start.");
            File.WriteAllText(_pendingPath,JsonSerializer.Serialize(new Pending(worker.Id,worker.StartTime.ToUniversalTime().Ticks)));
            _status="予約しました。FF14を終了し、補助プログラムの完了を待ってから再起動してください。";
            _detail="";_busy=true;_canInstall=_canRestore=false;_nextPoll=0;
        }
        catch(Exception e){_status="導入・復元の予約に失敗しました。";_detail=e.Message;Service.Logger.Debug(e,"Fantasia nav patch helper");}
    }
}
