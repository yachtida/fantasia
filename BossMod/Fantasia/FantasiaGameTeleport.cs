using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace BossMod;

// Uses the documented Dalamud list of unlocked teleport destinations. Native call is a
// single normal teleport action, not a hook, and its own availability/result is honored.
internal sealed class FantasiaGameTeleport : IFantasiaTeleportService
{
    public IReadOnlyList<FantasiaCrystal> Candidates(FantasiaFlag flag)
    {
        List<FantasiaCrystal> result=[];
        foreach(var entry in Service.AetheryteList)
        {
            if(entry.TerritoryId!=flag.Territory||entry.SubIndex!=0||entry.Ward!=0||entry.Plot!=0||entry.IsSharedHouse||entry.IsApartment||!entry.AetheryteData.IsValid)continue;
            var row=entry.AetheryteData.Value;
            if(!row.IsAetheryte||row.Invisible||row.Territory.RowId!=flag.Territory)continue;
            // Level coordinates are real world X/Y/Z (not the map's displayed 1-42 coordinates).
            foreach(var levelRef in row.Level)
            {
                if(!levelRef.IsValid)continue;
                var level=levelRef.Value;
                if(level.Territory.RowId!=flag.Territory||level.Map.RowId!=flag.Map)continue;
                var pos=new Vector3(level.X,level.Y,level.Z);
                if(!FantasiaTeleportPlanner.Finite(pos))continue;
                string name=row.PlaceName.IsValid?row.PlaceName.Value.Name.ToString():$"エーテライト {entry.AetheryteId}";
                result.Add(new(entry.AetheryteId,entry.SubIndex,entry.TerritoryId,level.Map.RowId,pos,entry.GilCost,name));
            }
        }
        return result;
    }

    public unsafe bool TryTeleport(FantasiaCrystal crystal)
    {
        // Re-read unlocked list and current fee immediately before the request.
        bool available=false;
        foreach(var entry in Service.AetheryteList)
            if(entry.AetheryteId==crystal.Id&&entry.SubIndex==0&&entry.TerritoryId==crystal.Territory&&
                entry.GilCost<=crystal.Gil&&entry.Ward==0&&entry.Plot==0&&!entry.IsSharedHouse&&!entry.IsApartment)
            {available=true;break;}
        if(!available)return false;
        var manager=ActionManager.Instance();
        var telepo=Telepo.Instance();
        if(manager==null||telepo==null||manager->GetActionStatus(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Action,5)!=0)return false;
        return telepo->Teleport(crystal.Id,crystal.SubIndex);
    }
}
