using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using Map = Lumina.Excel.Sheets.Map;

namespace Fantasia;

// Uses the documented Dalamud list of unlocked teleport destinations. Native call is a
// single normal teleport action, not a hook, and its own availability/result is honored.
internal sealed class FantasiaGameTeleport : IFantasiaTeleportService
{
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<Vector3,bool,float,Vector3?> _floor=
        Service.PluginInterface.GetIpcSubscriber<Vector3,bool,float,Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
    public string LastFailure {get;private set;}="";
    private Vector3? MarkerPosition(uint crystal,FantasiaFlag flag)
    {
        var map=Service.LuminaGameData.GetExcelSheet<Map>()?.GetRowOrDefault(flag.Map);
        if(map is not {} m||m.TerritoryType.RowId!=flag.Territory)return null;
        var rows=Service.LuminaGameData.GetSubrowExcelSheet<MapMarker>();
        if(rows==null)return null;
        var markers=rows.GetRowOrDefault(m.MapMarkerRange);
        if(markers is not {} list)return null;
        foreach(var marker in list)
        {
            if(marker.DataType!=3||marker.DataKey.RowId!=crystal)continue;
            if(FantasiaTeleportPlanner.MarkerWorld(marker.X,marker.Y,m.SizeFactor,m.OffsetX,m.OffsetY) is not {} world)return null;
            // The same-zone mesh supplies actual terrain elevation. For other zones,
            // only horizontal distances are used until a verified arrival.
            if(Service.ClientState.TerritoryType==flag.Territory)
            {
                try {if(_floor.InvokeFunc(new(world.X,1024,world.Z),true,10f) is {} floor&&FantasiaTeleportPlanner.Finite(floor))return floor;}
                catch(Exception e){Service.Logger.Debug(e,"Fantasia crystal floor");}
            }
            return world;
        }
        return null;
    }
    public IReadOnlyList<FantasiaCrystal> Candidates(FantasiaFlag flag)
    {
        List<FantasiaCrystal> result=[];
        foreach(var entry in Service.AetheryteList)
        {
            if(entry.TerritoryId!=flag.Territory||entry.SubIndex!=0||entry.Ward!=0||entry.Plot!=0||entry.IsSharedHouse||entry.IsApartment||!entry.AetheryteData.IsValid)continue;
            var row=entry.AetheryteData.Value;
            if(!row.IsAetheryte||row.Invisible||row.Territory.RowId!=flag.Territory)continue;
            bool added=false;
            // Level coordinates are real world X/Y/Z (not the map's displayed 1-42 coordinates).
            foreach(var levelRef in row.Level)
            {
                if(!levelRef.IsValid)continue;
                var level=levelRef.Value;
                if(level.Territory.RowId!=flag.Territory||level.Map.RowId!=flag.Map)continue;
                var pos=new Vector3(level.X,level.Y,level.Z);
                if(!FantasiaTeleportPlanner.Finite(pos))continue;
                string name=row.PlaceName.IsValid?row.PlaceName.Value.Name.ToString():$"エーテライト {entry.AetheryteId}";
                result.Add(new(entry.AetheryteId,entry.SubIndex,entry.TerritoryId,level.Map.RowId,pos,entry.GilCost,name));added=true;break;
            }
            if(!added&&row.Map.RowId==flag.Map&&MarkerPosition(entry.AetheryteId,flag) is {} marker)
            {
                string name=row.PlaceName.IsValid?row.PlaceName.Value.Name.ToString():$"エーテライト {entry.AetheryteId}";
                result.Add(new(entry.AetheryteId,entry.SubIndex,entry.TerritoryId,flag.Map,marker,entry.GilCost,name));
            }
        }
        return result;
    }

    public unsafe bool TryTeleport(FantasiaCrystal crystal)
    {
        // Re-read unlocked list and current fee immediately before the request.
        LastFailure="";
        bool available=false;
        foreach(var entry in Service.AetheryteList)
            if(entry.AetheryteId==crystal.Id&&entry.SubIndex==0&&entry.TerritoryId==crystal.Territory&&
                entry.GilCost<=crystal.Gil&&entry.Ward==0&&entry.Plot==0&&!entry.IsSharedHouse&&!entry.IsApartment)
            {available=true;break;}
        if(!available){LastFailure="解放・料金条件が変化しました。";return false;}
        var manager=ActionManager.Instance();
        var telepo=Telepo.Instance();
        if(manager==null||telepo==null){LastFailure="ゲームのテレポート状態を取得できません。";return false;}
        var status=manager->GetActionStatus(FFXIVClientStructs.FFXIV.Client.Game.ActionType.Action,5);
        if(status!=0){LastFailure=$"現在テレポ不可（ゲーム状態コード {status}）。";return false;}
        bool ok=telepo->Teleport(crystal.Id,crystal.SubIndex);
        if(!ok)LastFailure="ゲームがテレポート要求を拒否しました。";
        return ok;
    }
}

