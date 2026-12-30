using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Data;
using GameAction=Lumina.Excel.Sheets.Action;

namespace Fantasia;

// Local observation only. No chat injection, disk files, telemetry or external dependencies.
internal sealed unsafe class FantasiaCombatLog:IDisposable
{
    private readonly FantasiaOptions options;
    private readonly object gate=new();
    private readonly CombatLogModel journal=new();
    private readonly Dictionary<ulong,CombatLogMember> members=[];
    private readonly Dictionary<(byte,uint),string> names=[];
    private long selected;
    private bool open, hookAvailable;
    private string exportStatus="";
    private long nextObserve;
    private string failure="";
    private ulong owner;
    private uint zone;
    public FantasiaCombatLog(FantasiaOptions options)
    {
        this.options=options;
        Service.ChatGui.ChatMessage+=OnChat;
    }
    public void Toggle()=>open=!open;
    public void SetHookStatus(bool available)=>hookAvailable=available;
    private static bool Loaded=>Service.PlayerState.IsLoaded&&Service.ClientState.IsLoggedIn&&
        !Service.Condition[ConditionFlag.LoggingOut];
    private static bool Stable=>!Service.Condition[ConditionFlag.BetweenAreas]&&
        !Service.Condition[ConditionFlag.BetweenAreas51]&&Service.ObjectTable.LocalPlayer!=null;
    public void Update()
    {
        lock(gate) UpdateLocked();
    }
    private void UpdateLocked()
    {
        if(!options.CombatLog){Clear();return;}
        long now=Environment.TickCount64;
        // Temporary loading may hide PlayerState even while logged in: retain the
        // same character's completed reports so they can be copied after leaving the duty.
        owner=!Service.ClientState.IsLoggedIn||Service.Condition[ConditionFlag.LoggingOut]?0:
            Service.PlayerState.IsLoaded?Service.PlayerState.ContentId:owner;
        zone=Service.ClientState.TerritoryType;
        int oldArea=journal.Area;
        journal.SetScope(owner,zone,Loaded&&Stable,now);
        if(oldArea!=journal.Area){members.Clear();nextObserve=0;}
        if(!journal.InScope(owner,zone)){members.Clear();nextObserve=0;selected=0;return;}
        // Do not sample invalid zero values during zone/loading transitions. Party HP is
        // available even when a party member's rendered object is out of range.
        if(now<nextObserve)return;
        nextObserve=now+100;
        members.Clear();
        var player=Service.ObjectTable.LocalPlayer;
        if(player!=null&&ValidEntity(player.EntityId)&&player.MaxHp>0)
            members[player.EntityId]=new(player.EntityId,player.Name.TextValue,player.CurrentHp,player.MaxHp);
        foreach(var member in Service.PartyList)
        {
            if(member==null||member.ContentId==0||!ValidEntity(member.EntityId)||member.MaxHP==0||
                member.Territory.RowId!=zone)continue;
            if(!members.ContainsKey(member.EntityId))
                members[member.EntityId]=new(member.EntityId,member.Name.TextValue,member.CurrentHP,member.MaxHP);
        }
        journal.Observe(now,DateTimeOffset.Now,members.Values.ToArray());
    }
    private static bool ValidEntity(uint id)=>id!=0&&id!=0xE0000000;
    private bool Capture=>options.CombatLog&&owner!=0&&Loaded&&Stable&&
        journal.InScope(Service.PlayerState.ContentId,Service.ClientState.TerritoryType);
    private void OnChat(IHandleableChatMessage message)
    {
        if(!CombatLogModel.NativeBattleKind((int)message.LogKind))return;
        lock(gate) try
        {
            if(!Capture)return;
            string text=message.OriginalMessage.ExtractText();
            journal.Add(Environment.TickCount64,DateTimeOffset.Now,CombatLogKind.Native,0,text);
        }
        catch(Exception e){Report(e);}
    }
    // Called from the existing EntryAttackObserver hook, before original processing.
    // Copy only scalar values; retain no native pointers. No new native hooks.
    public void ObserveAction(uint caster,ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects,GameObjectId* targets)
    {
        if(!options.CombatLog||header==null||effects==null||targets==null||header->NumTargets>32)return;
        lock(gate) try
        {
            if(members.Count==0||!Capture||!ValidEntity(caster))return;
            ulong casterId=caster;
            long now=Environment.TickCount64;
            var time=DateTimeOffset.Now;
            for(int i=0;i<header->NumTargets;i++)
            {
                ulong target=targets[i].Id;
                // Native action targets use GameObjectId, party rows EntityId. Normalize
                // networked actors; never treat non-networked 0xE0000000 as a player.
                if(target>uint.MaxValue)
                {
                    var obj=Service.ObjectTable.SearchById(target);
                    if(obj!=null&&ValidEntity(obj.EntityId))target=obj.EntityId;
                }
                if(target==0||target==0xE0000000)continue;
                if(!members.ContainsKey(casterId)&&!members.ContainsKey(target))continue;
                foreach(var effect in effects[i].Effects)
                {
                    if(!CombatLogModel.TryEffect(effect.Type,effect.Param3,effect.Param4,effect.Value,casterId,target,
                        out var kind,out var source,out var recipient,out var amount))continue;
                    // Restrict structured records to actions involving this character or party.
                    string verb=kind==CombatLogKind.Heal?"回復":"ダメージ";
                    string action=ActionName(header->ActionType,header->ActionId);
                    journal.Add(now,time,kind,recipient,
                        $"{ActorName(source)} → {ActorName(recipient)} | {action} | {verb} {amount:N0}",amount);
                }
            }
        }
        catch(Exception e){Report(e);}
    }
    private string ActorName(ulong actor)
    {
        if(members.TryGetValue(actor,out var member))return member.Name;
        return (actor<=uint.MaxValue?Service.ObjectTable.SearchByEntityId((uint)actor):Service.ObjectTable.SearchById(actor))?.Name.TextValue??"不明な対象";
    }
    private string ActionName(byte type,uint id)
    {
        if(names.TryGetValue((type,id),out var name))return name;
        name=type==1?Service.LuminaGameData.GetExcelSheet<GameAction>(Language.Japanese)?.GetRowOrDefault(id)?.Name.ExtractText()??"": "";
        if(string.IsNullOrWhiteSpace(name))name=$"技 ID {id}（種別 {type}）";
        if(names.Count>=4096)names.Clear();
        return names[(type,id)]=name;
    }
    public void CaptureFailed(Exception e)
    {
        lock(gate){members.Clear();journal.BreakObservation();nextObserve=0;Report(e);}
    }
    private void Report(Exception e)
    {
        if(failure.Length==0)Service.Logger.Debug(e,"Fantasia combat log capture");
        failure="一部の記録を取得できませんでした。";
    }
    public void Clear()
    {
        lock(gate){journal.Clear();members.Clear();selected=0;owner=0;zone=0;nextObserve=0;failure="";exportStatus="";}
    }
    public void DrawWindow()
    {
        if(!open||Service.GameGui.GameUiHidden)return;
        ImGui.SetNextWindowSize(new Vector2(740,550),ImGuiCond.FirstUseEver);
        if(ImGui.Begin("Fantasia 戦闘ログ###FantasiaCombatLog",ref open))DrawBody();
        ImGui.End();
    }
    public bool DrawSettings()
    {
        bool dirty=ImGui.Checkbox("戦闘ログを記録（端末のメモリのみ）",ref options.CombatLog);
        if(dirty&&!options.CombatLog)Clear();
        if(ImGui.Button(open?"戦闘ログを閉じる":"戦闘ログを開く"))Toggle();
        ImGui.TextDisabled("/fantasia combatlog でも開閉できます。");
        ImGui.TextWrapped("直近10分の戦闘ログと、自分・パーティメンバーのHPが0になった直前10秒を記録します。コピーは手動のみ。ACTやBMR不要。");
        DrawBody();
        return dirty;
    }
    private void DrawBody()
    {
        lock(gate) DrawBodyLocked();
    }
    private void DrawBodyLocked()
    {
        if(!options.CombatLog){ImGui.TextDisabled("記録はOFFです。");return;}
        ImGui.TextWrapped(hookAvailable?"技効果・ゲーム戦闘ログ・HPを観測中":"技効果を取得できません。利用可能なゲーム原文とHPを記録します。");
        if(failure.Length>0)ImGui.TextWrapped(failure);
        var recent=journal.RecentTail(Environment.TickCount64,100);
        int count=journal.Count;
        var deaths=journal.Deaths;
        ImGui.Text($"直近 {count:N0} 件　/　戦闘不能 {deaths.Count} 件");
        ImGui.BeginDisabled(count==0);
        if(ImGui.Button("直近の戦闘ログを一括コピー"))
        {ImGui.SetClipboardText(CombatLogModel.RecentText(journal.Recent(Environment.TickCount64)));exportStatus=$"{count:N0} 件をコピーしました。";}
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(deaths.Count==0);
        if(ImGui.Button("最新の死亡前10秒をコピー")&&deaths.Count>0)CopyDeath(deaths[0]);
        ImGui.EndDisabled();
        ImGui.TextDisabled(exportStatus);
        ImGui.Separator();
        var death=deaths.FirstOrDefault(d=>d.Id==selected)??deaths.FirstOrDefault();
        if(death!=null)
        {
            if(ImGui.BeginCombo("死亡履歴",$"{death.Time:HH:mm:ss} {death.Member.Name}"))
            {
                foreach(var item in deaths)
                    if(ImGui.Selectable($"{item.Time:HH:mm:ss} {item.Member.Name}##death{item.Id}",item.Id==death.Id))
                    {selected=item.Id;death=item;}
                ImGui.EndCombo();
            }
            if(ImGui.Button("選択した死亡ログをコピー"))CopyDeath(death);
            ImGui.SameLine();
            if(ImGui.SmallButton("対象の技効果・HPのみコピー"))
            {ImGui.SetClipboardText(CombatLogModel.DeathText(death,false));exportStatus="対象の死亡ログをコピーしました。";}
            ImGui.TextDisabled("直接技とHPは対象本人に限定。ゲーム原文は周囲の文脈も含みます。");
            if(ImGui.BeginChild("##deathHistory",new Vector2(0,230),true))
            {
                ImGui.PushTextWrapPos(0);
                ImGui.TextUnformatted(CombatLogModel.DeathText(death,true));
                ImGui.PopTextWrapPos();
            }
            ImGui.EndChild();
        }
        else ImGui.TextDisabled("戦闘不能の記録はまだありません。");
        ImGui.Separator();
        ImGui.TextDisabled("直近の記録（最大100件を表示。コピーは全件）");
        if(ImGui.BeginChild("##recentHistory",new Vector2(0,160),true))
        {
            ImGui.PushTextWrapPos(0);
            foreach(var line in recent.Reverse())ImGui.TextUnformatted($"[{line.Time:HH:mm:ss.fff}] {line.Text}");
            ImGui.PopTextWrapPos();
        }
        ImGui.EndChild();
        if(ImGui.SmallButton("記録を消去"))Clear();
    }
    private void CopyDeath(CombatDeath death)
    {
        ImGui.SetClipboardText(CombatLogModel.DeathText(death,true));exportStatus=$"{death.Member.Name} の死亡前10秒をコピーしました。";
    }
    public void Dispose(){Service.ChatGui.ChatMessage-=OnChat;Clear();}
}
