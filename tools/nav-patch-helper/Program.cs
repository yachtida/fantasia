using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Fantasia.NavPatch;

internal static class Program
{
    private static void EnsureClosed()
    {
        foreach(var name in new[]{"ffxiv_dx11","ffxiv"})
        {
            var instances=Process.GetProcessesByName(name);
            try {if(instances.Length!=0)throw new InvalidOperationException("FFXIV is running; no files were replaced.");}
            finally{foreach(var instance in instances)instance.Dispose();}
        }
    }
    private static int Main(string[] args)
    {
        if(args.Length!=8 || (args[0]!="install"&&args[0]!="restore") ||
            !int.TryParse(args[1],out int pid)||!long.TryParse(args[2],out long ticks))return 2;
        string status=args[7];
        void Report(string s)
        {
            Console.WriteLine(s);
            try{File.WriteAllText(status,s,new UTF8Encoding(false));}catch{}
        }
        try
        {
            Report("Waiting for FFXIV to close. Close this helper window to cancel.");
            Process? game;
            try{game=Process.GetProcessById(pid);}catch(ArgumentException){game=null;}
            using(game)
            {
                if(game!=null)
                {
                    if(game.ProcessName!="ffxiv_dx11"&&game.ProcessName!="ffxiv" ||
                       game.StartTime.ToUniversalTime().Ticks!=ticks)
                        throw new InvalidOperationException("Game process identity changed.");
                    if(!game.WaitForExit(28800000))throw new TimeoutException("Game did not close within 8 hours.");
                }
            }
            EnsureClosed();
            Report(PatchTransaction.Apply(args[3],args[4],args[5],args[6],args[0]=="restore",EnsureClosed));
            return 0;
        }
        catch(Exception e){Report("Not applied: "+e.Message);return 1;}
    }
}
