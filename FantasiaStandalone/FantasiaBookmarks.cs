using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
namespace Fantasia;

internal sealed partial class FantasiaGuide
{
    private bool _bookmarkEditorOpen;
    private string _bookmarkName="";
    private string _bookmarkStatus="";
    private uint _deleteBookmark;
    private static QuestGuidePoint BookmarkPoint(FantasiaBookmark b)=>new(b.Territory,b.Map,new(b.X,b.Y,b.Z),0,b.Precise);
    private FantasiaBookmark? FindBookmark(string name)=>options.Bookmarks.FirstOrDefault(b=>b.Name.Equals(name.Trim(),StringComparison.OrdinalIgnoreCase));
    private bool BookmarkReady()=>options.Navigation&&Service.PlayerState.IsLoaded&&!Service.ClientState.IsPvP&&
        !Service.Condition[ConditionFlag.BetweenAreas]&&!Service.Condition[ConditionFlag.BetweenAreas51]&&
        !Service.Condition[ConditionFlag.BoundByDuty]&&!Service.Condition[ConditionFlag.WatchingCutscene]&&
        !Service.Condition[ConditionFlag.WatchingCutscene78]&&!Service.Condition[ConditionFlag.OccupiedInCutSceneEvent];
    private unsafe bool RegisterBookmark(string name,bool flag)
    {
        name=name.Trim();
        if(name.Length==0||name.Length>60||name.Any(char.IsControl)){_bookmarkStatus="名前を1～60文字で入力してください。";return false;}
        if(!BookmarkReady()){_bookmarkStatus="フィールドでログインしてから登録してください。";return false;}
        if(FindBookmark(name)!=null){_bookmarkStatus="同じ名前の保存地点があります。別の名前にしてください。";return false;}
        if(options.Bookmarks.Count>=200){_bookmarkStatus="保存地点は200件までです。";return false;}
        var map=AgentMap.Instance();
        if(map==null){_bookmarkStatus="地図情報を取得できません。";return false;}
        uint territory;uint mapId;Vector3 pos;
        if(flag)
        {
            if(map->FlagMarkerCount==0){_bookmarkStatus="地図に旗を立ててください。";return false;}
            var f=map->FlagMapMarkers[0];territory=f.TerritoryId;mapId=f.MapId;pos=new(f.XFloat,0,f.YFloat);
        }
        else
        {
            if(Service.ObjectTable.LocalPlayer is not {} player){_bookmarkStatus="現在地を取得できません。";return false;}
            territory=Service.ClientState.TerritoryType;mapId=map->CurrentMapId;pos=player.Position;
        }
        uint id=1;while(options.Bookmarks.Any(b=>b.Id==id))id++;
        var bookmark=new FantasiaBookmark(id,name,territory,mapId,pos.X,pos.Y,pos.Z,!flag);
        if(!bookmark.Valid){_bookmarkStatus="保存地点の座標が無効です。";return false;}
        options.Bookmarks.Add(bookmark);save();_bookmarkStatus=name+" を登録しました。";_questMoveStatus=_bookmarkStatus;return true;
    }
    private void ActBookmark(FantasiaBookmark b,bool mark)
    {
        if(!BookmarkReady()){_bookmarkStatus="今の状態では保存地点へ移動・マークできません。";return;}
        _bookmarkStatus="";
        if(mark)_questMoveStatus=FlagQuestPoint(BookmarkPoint(b),true)?"保存地点に旗を設定しました。":"地図に旗を設定できませんでした。";
        else MoveQuestPoint(BookmarkPoint(b));
        _bookmarkStatus=_questMoveStatus.Length>0?_questMoveStatus:currentMove.Status;
    }
    internal void BookmarkCommand(string args)
    {
        args=args.Trim();
        if(args.Length==0){_bookmarkEditorOpen=true;return;}
        var first=args.Split(' ',2,StringSplitOptions.RemoveEmptyEntries);
        string verb=first[0].ToLowerInvariant(),name=first.Length>1?first[1].Trim():"";
        if(verb is "add" or "flag")
        {
            if(RegisterBookmark(name,verb=="flag"))return;
            _questMoveStatus=_bookmarkStatus;_bookmarkEditorOpen=true;return;
        }
        bool mark=verb=="mark"&&name.Length>0;
        string target=mark||verb=="go"&&name.Length>0?name:args;
        if(FindBookmark(target) is {} b){ActBookmark(b,mark);return;}
        _bookmarkStatus="保存地点がありません: "+target;_questMoveStatus=_bookmarkStatus;_bookmarkEditorOpen=true;
    }
    internal void DrawBookmarkEditor()
    {
        if(!_bookmarkEditorOpen||Service.GameGui.GameUiHidden||Service.Condition[ConditionFlag.WatchingCutscene]||Service.Condition[ConditionFlag.WatchingCutscene78])return;
        ImGui.SetNextWindowSize(new Vector2(440,440),ImGuiCond.FirstUseEver);
        if(ImGui.Begin("Fantasia ブックマーク###FantasiaBookmarkEditor",ref _bookmarkEditorOpen))DrawBookmarks();
        ImGui.End();
    }
    private void DrawBookmarks()
    {
        ImGui.TextWrapped("名前を付けて現在地（高さを含む）または旗を保存。");
        ImGui.InputText("名前",ref _bookmarkName,120);
        if(ImGui.Button("現在地を登録")){if(RegisterBookmark(_bookmarkName,false))_bookmarkName="";}
        ImGui.SameLine();
        if(ImGui.Button("旗を登録")){if(RegisterBookmark(_bookmarkName,true))_bookmarkName="";}
        if(_bookmarkStatus.Length>0)ImGui.TextWrapped(_bookmarkStatus);
        ImGui.TextDisabled("/fantasia bookmark 名前");
        ImGui.Separator();
        if(options.Bookmarks.Count==0)ImGui.TextDisabled("登録地点はありません。");
        foreach(var b in options.Bookmarks.ToArray())
        {
            ImGui.PushID((int)b.Id);
            ImGui.TextUnformatted(b.Name);ImGui.TextDisabled(QuestPointText(BookmarkPoint(b))+(b.Precise?" / 高さ保存済み":" / 旗の概略座標"));
            if(ImGui.SmallButton("マーク"))ActBookmark(b,true);
            ImGui.SameLine();
            if(ImGui.SmallButton("移動"))ActBookmark(b,false);
            ImGui.SameLine();
            if(_deleteBookmark!=b.Id){if(ImGui.SmallButton("削除"))_deleteBookmark=b.Id;}
            else
            {
                if(ImGui.SmallButton("削除する")){options.Bookmarks.Remove(b);save();_deleteBookmark=0;}
                ImGui.SameLine();if(ImGui.SmallButton("取消"))_deleteBookmark=0;
            }
            ImGui.PopID();ImGui.Separator();
        }
    }
    private NativeNavPage NativeBookmarkPage()
    {
        List<NativeNavItem> items=[new(NativeNavKind.BookmarkRegister,0,0,null,false,"＋ 保存地点を登録","現在地または地図の旗に名前を付けて保存します。","","",[new(NativeNavAction.Register,"登録・管理")])];
        foreach(var b in options.Bookmarks)
            items.Add(new(NativeNavKind.Bookmark,b.Id,b.Territory,null,false,b.Name,b.Precise?"正確な3D座標":"地図の旗（高さは未確定）","/fantasia bookmark "+b.Name,QuestPointText(BookmarkPoint(b)),
                [new(NativeNavAction.Mark,"マーク"),new(NativeNavAction.Move,"移動",!questionable.Running)]));
        return new($"保存地点 {options.Bookmarks.Count}件",items);
    }
    private void NativeBookmarkCommand(NativeNavItem item,NativeNavAction action)
    {
        if(item.Kind==NativeNavKind.BookmarkRegister&&action==NativeNavAction.Register){_bookmarkEditorOpen=true;return;}
        var b=options.Bookmarks.FirstOrDefault(b=>b.Id==item.Id&&b.Territory==item.Territory&&b.Name==item.Title);
        if(b!=null&&action is NativeNavAction.Mark or NativeNavAction.Move)ActBookmark(b,action==NativeNavAction.Mark);
    }
}
