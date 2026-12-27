using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace Fantasia.NavPatch
{
    // This helper only replaces the exact, separately installed, supported vnavmesh dependency.
    // No registry, elevation, network, arbitrary command or DLL loading is involved.
    internal static class PatchTransaction
    {
        internal const string Version = "1.2.3.15";
        internal const string DllName = "DotRecast.Detour.dll";
        internal const string ManualFast = "b17da351fa862442fcf9098f18fc88e3224b73856418e4f833eb08642019c591";
        [DataContract] private sealed class Manifest
        {
            [DataMember(Name="InternalName")] public string? Name;
            [DataMember(Name="AssemblyVersion")] public string? Version;
        }
        internal static string Hash(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        private static bool HashText(string s)
        {
            if (s.Length!=64) return false;
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }
        private static void NoReparse(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Reparse points are not supported: "+Path.GetFileName(path));
        }
        internal static string ValidateDirectory(string directory)
        {
            var dir=new DirectoryInfo(Path.GetFullPath(directory));
            if(dir.Name!=Version || dir.Parent?.Name!="vnavmesh" ||
               !string.Equals(dir.Parent.Parent?.Name,"installedPlugins",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported plugin directory.");
            NoReparse(dir.FullName);NoReparse(dir.Parent.FullName);NoReparse(dir.Parent.Parent!.FullName);
            var manifest=Path.Combine(dir.FullName,"vnavmesh.json");
            NoReparse(manifest);
            using(var stream=File.OpenRead(manifest))
            {
                var m=(Manifest?)new DataContractJsonSerializer(typeof(Manifest)).ReadObject(stream);
                if(m?.Name!="vnavmesh"||m.Version!=Version)throw new InvalidDataException("vnavmesh version mismatch.");
            }
            // A stale cached version alongside an installed update is ambiguous. Do not modify either.
            foreach(var other in dir.Parent.GetDirectories())
                if(other.Name!=Version&&File.Exists(Path.Combine(other.FullName,"vnavmesh.json")))
                    throw new InvalidDataException("Multiple installed vnavmesh versions found; update or remove the old version first.");
            return dir.FullName;
        }
        internal static string Apply(string directory,string payload,string expectedCurrent,string expectedPayload,bool restore,Action ensureGameClosed)
        {
            directory=ValidateDirectory(directory);
            if(!HashText(expectedCurrent)||!HashText(expectedPayload)||Hash(payload)!=expectedPayload)
                throw new InvalidDataException("Payload checksum mismatch.");
            var target=Path.Combine(directory,DllName);
            var backup=target+".fantasia-original.bak";
            var record=target+".fantasia-hashes.txt";
            NoReparse(target);
            // Atomic update and transaction lock (only held during file operations).
            var lockPath=target+".fantasia.lock";
            if(File.Exists(lockPath))NoReparse(lockPath);
            using(var gate=new FileStream(lockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                ensureGameClosed();
                ValidateDirectory(directory);
                var current=Hash(target);
                if(current!=expectedCurrent)throw new InvalidDataException("DLL changed after you clicked; no files were replaced.");
                var identity=AssemblyName.GetAssemblyName(target);
                var newIdentity=AssemblyName.GetAssemblyName(payload);
                if(identity.Name!="DotRecast.Detour"||identity.FullName!=newIdentity.FullName)throw new InvalidDataException("Assembly identity mismatch.");
                string? original=null, installed=null;
                if(File.Exists(record))
                {
                    NoReparse(record);
                    var lines=File.ReadAllLines(record);
                    if(lines.Length!=2||!HashText(lines[0])||!HashText(lines[1]))throw new InvalidDataException("Backup record invalid.");
                    original=lines[0];installed=lines[1];
                }
                if(File.Exists(backup))
                {
                    NoReparse(backup);
                    if(original==null||Hash(backup)!=original)throw new InvalidDataException("Existing backup not verified; no changes.");
                }
                else if(original!=null&&current!=original)throw new InvalidDataException("Original backup missing; no changes.");
                if(restore)
                {
                    if(original==null||!File.Exists(backup))throw new InvalidDataException("No verified Fantasia backup.");
                    if(current==original)return "Already restored.";
                    if(current!=installed)throw new InvalidDataException("Current DLL not installed by Fantasia; no changes.");
                    if(AssemblyName.GetAssemblyName(backup).FullName!=identity.FullName)throw new InvalidDataException("Backup identity mismatch.");
                    Replace(backup,original,target,null,ensureGameClosed);
                    return "Original DotRecast restored.";
                }
                if(current==expectedPayload||current==ManualFast||(installed!=null&&current==installed))
                    return "Fast version already installed. No files changed.";
                if(original!=null&&current!=original)throw new InvalidDataException("Current DLL is not the recorded original.");
                // Persist hashes before replacement: even if interrupted, an original DLL is never lost.
                // An existing verified backup is never overwritten.
                WriteRecord(record,current,expectedPayload);
                Replace(payload,expectedPayload,target,File.Exists(backup)?null:backup,ensureGameClosed);
                return "Fast DotRecast installed. Original backup retained.";
            }
        }
        private static void WriteRecord(string path,string original,string patched)
        {
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,original+Environment.NewLine+patched+Environment.NewLine);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        private static void Replace(string source,string checksum,string target,string? backup,Action ensureGameClosed)
        {
            var temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.Copy(source,temp);
                if(Hash(temp)!=checksum)throw new InvalidDataException("Staged DLL checksum mismatch.");
                ensureGameClosed();
                File.Replace(temp,target,backup);
                if(Hash(target)!=checksum)throw new IOException("Replacement verification failed. Backup retained.");
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
