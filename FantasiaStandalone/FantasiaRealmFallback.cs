using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Map=Lumina.Excel.Sheets.Map;
namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    // Only called after an explicitly requested cross-territory MTR route fails.
    // No second route or teleport is started automatically. A map link is an
    // entrance candidate, not proof that the story gate or exact path is open.
    internal unsafe string? MarkRealmFallback(FantasiaFlag target)
    {
        var agent=AgentMap.Instance();
        if(agent==null||Service.ObjectTable.LocalPlayer is not {} player||target.Map==0||target.Territory==0)return null;
        uint currentTerritory=Service.ClientState.TerritoryType,currentMap=agent->CurrentMapId;
        List<QuestGatewayCandidate> candidates=[];
        var maps=Service.LuminaGameData.GetExcelSheet<Map>();
        var markers=Service.LuminaGameData.GetSubrowExcelSheet<MapMarker>();
        if(maps!=null&&markers!=null)
        {
            List<QuestGuidePoint> Gateways(uint mapId)
            {
                List<QuestGuidePoint> result=[];
                if(maps.GetRowOrDefault(mapId) is not {} map||map.TerritoryType.RowId==0||
                    markers.GetRowOrDefault(map.MapMarkerRange) is not {} rows)return result;
                foreach(var marker in rows)
                {
                    // 60441 = native zone-change link. DataType 1 identifies a
                    // linked map (not local point of interest, aethernet or inset).
                    if(marker.Icon!=60441||marker.DataType!=1||marker.DataKey.RowId!=target.Map)continue;
                    if(FantasiaTeleportPlanner.MarkerWorld(marker.X,marker.Y,map.SizeFactor,map.OffsetX,map.OffsetY) is not {} world)continue;
                    result.Add(new(map.TerritoryType.RowId,mapId,world,0,false));
                }
                return result;
            }
            foreach(var exit in Gateways(currentMap))
                if(exit.Territory==currentTerritory)candidates.Add(new(exit,true,
                    Vector2.Distance(new(player.Position.X,player.Position.Z),new(exit.Position.X,exit.Position.Z)),0));
            if(candidates.Count==0)
            {
                // Restrict other maps to destinations in the player's actual
                // unlocked aetheryte list, and use exact map links only.
                var unlockedMaps=new HashSet<uint>();
                foreach(var entry in Service.AetheryteList)
                {
                    if(entry.SubIndex!=0||entry.Ward!=0||entry.Plot!=0||entry.IsSharedHouse||entry.IsApartment||!entry.AetheryteData.IsValid)continue;
                    var a=entry.AetheryteData.Value;
                    if(!a.IsAetheryte||a.Invisible||a.Territory.RowId!=entry.TerritoryId)continue;
                    if(a.Map.RowId!=0)unlockedMaps.Add(a.Map.RowId);
                    foreach(var level in a.Level)if(level.IsValid&&level.Value.Map.RowId!=0)unlockedMaps.Add(level.Value.Map.RowId);
                }
                var teleport=new FantasiaGameTeleport();
                foreach(uint mapId in unlockedMaps)
                {
                    if(mapId==target.Map||mapId==currentMap)continue;
                    foreach(var exit in Gateways(mapId))
                    {
                        var flag=new FantasiaFlag(exit.Territory,exit.Map,exit.Position.X,exit.Position.Z);
                        foreach(var crystal in teleport.Candidates(flag))
                            candidates.Add(new(exit,false,Vector2.Distance(new(crystal.Position.X,crystal.Position.Z),
                                new(exit.Position.X,exit.Position.Z)),crystal.Gil));
                    }
                }
            }
        }
        if(FantasiaQuestGuideLogic.PickGateway(candidates) is {} gateway&&FlagQuestPoint(gateway.Point,true))
            return "最寄りの入口候補をマークしました（通行条件は要確認）。";
        // A link was not provable: retain the actual quest destination instead
        // of guessing an unrelated neighboring map or overwriting with stale data.
        if(FlagQuestPoint(new(target.Territory,target.Map,new(target.X,0,target.Z),0,false),true))
            return "入口候補を確認できないため目的地をマークし、地図を開きました。";
        agent->OpenMap(target.Map,target.Territory);
        return "目的地の地図を開きました。";
    }
}
