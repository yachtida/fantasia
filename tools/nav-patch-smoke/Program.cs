using Fantasia.NavPatch;
if(args.Length!=1)throw new Exception("Expected fast DLL path");
string root=Path.Combine(Path.GetTempPath(),"fantasia-patch-"+Guid.NewGuid().ToString("N"));
string dir=Path.Combine(root,"installedPlugins","vnavmesh",PatchTransaction.Version);
Directory.CreateDirectory(dir);
int n=0;
void C(bool yes){n++;if(!yes)throw new Exception("patch check "+n);}
void Reject(Action a){try{a();throw new Exception("unexpected success");}catch(Exception e) when(e.Message!="unexpected success"){n++;}}
try
{
    string manifest=Path.Combine(dir,"vnavmesh.json"),target=Path.Combine(dir,PatchTransaction.DllName),backup=target+".fantasia-original.bak";
    File.WriteAllText(manifest,"{\"InternalName\":\"vnavmesh\",\"AssemblyVersion\":\"1.2.3.15\"}");
    string payload=args[0],fast=PatchTransaction.Hash(payload);
    File.Copy(payload,target);
    // Appending test-only bytes preserves the assembly identity but gives a distinct checksum.
    using(var file=File.Open(target,FileMode.Append))file.WriteByte(0x42);
    string original=PatchTransaction.Hash(target);C(original!=fast);
    Reject(()=>PatchTransaction.Apply(dir,payload,fast,fast,false,()=>{}));C(PatchTransaction.Hash(target)==original&&!File.Exists(backup));
    Reject(()=>PatchTransaction.Apply(dir,payload,original,fast,true,()=>{}));C(!File.Exists(backup));
    Reject(()=>PatchTransaction.Apply(dir,payload,original,fast,false,()=>throw new IOException("game running")));C(!File.Exists(backup));
    File.WriteAllText(manifest,"{\"InternalName\":\"vnavmesh\",\"AssemblyVersion\":\"1.2.3.16\"}");
    Reject(()=>PatchTransaction.Apply(dir,payload,original,fast,false,()=>{}));C(PatchTransaction.Hash(target)==original);
    File.WriteAllText(manifest,"{\"InternalName\":\"vnavmesh\",\"AssemblyVersion\":\"1.2.3.15\"}");
    var other=Path.Combine(Directory.GetParent(dir)!.FullName,"1.2.3.16");Directory.CreateDirectory(other);File.Copy(manifest,Path.Combine(other,"vnavmesh.json"));
    Reject(()=>PatchTransaction.Apply(dir,payload,original,fast,false,()=>{}));Directory.Delete(other,true);
    C(PatchTransaction.Apply(dir,payload,original,fast,false,()=>{}).Contains("installed"));
    C(PatchTransaction.Hash(target)==fast&&PatchTransaction.Hash(backup)==original);
    C(PatchTransaction.Apply(dir,payload,fast,fast,false,()=>{}).Contains("already"));
    C(PatchTransaction.Apply(dir,payload,fast,fast,true,()=>{}).Contains("restored"));
    C(PatchTransaction.Hash(target)==original&&PatchTransaction.Hash(backup)==original);
    PatchTransaction.Apply(dir,payload,original,fast,false,()=>{});
    C(PatchTransaction.Hash(target)==fast&&PatchTransaction.Hash(backup)==original);
    File.AppendAllText(backup,"tamper");
    Reject(()=>PatchTransaction.Apply(dir,payload,fast,fast,true,()=>{}));C(PatchTransaction.Hash(target)==fast);
    Console.WriteLine($"PASS {n}/{n} verified patch/restore transaction checks");
}
finally{Directory.Delete(root,true);}
