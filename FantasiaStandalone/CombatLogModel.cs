using System.Text;

namespace Fantasia;

internal enum CombatLogKind { Native, Damage, Heal, Hp, Death }
internal sealed record CombatLogLine(long Tick, DateTimeOffset Time, int Area, CombatLogKind Kind,
    ulong Subject, string Text, uint Amount=0);
internal sealed record CombatLogMember(ulong Id, string Name, uint Hp, uint MaxHp);
internal sealed class CombatDeath
{
    public required long Id { get; init; }
    public required CombatLogMember Member { get; init; }
    public required long Tick { get; init; }
    public required DateTimeOffset Time { get; init; }
    public required int Area { get; init; }
    public required int ObservedMs { get; init; }
    public required bool Truncated { get; init; }
    public required CombatLogLine[] Before { get; init; }
    public List<CombatLogLine> LateNative { get; } = [];
}

// Memory-only bounded journal. All times and windows use monotonic receipt time, not wall clock.
internal sealed class CombatLogModel
{
    public const int WindowMs=10000, RetentionMs=600000, MaxLines=20000, MaxDeaths=30, LateMs=750, MaxDeathLines=2000;
    private readonly Queue<CombatLogLine> lines=new();
    private readonly Dictionary<ulong,CombatLogMember> previous=new();
    private readonly List<CombatDeath> deaths=[];
    private ulong character;
    private uint territory;
    private int area;
    private long serial;
    private long started;
    private long lastEvicted=-1;
    public bool Ready=>character!=0;
    public int Area=>area;
    public IReadOnlyList<CombatDeath> Deaths=>deaths;
    public int Count=>lines.Count;
    public void SetScope(ulong who,uint zone,bool available,long now)
    {
        if(who!=character)
        {
            Clear();character=who;territory=0;
        }
        if(!available||who==0||zone==0)
        {
            previous.Clear();territory=0;return;
        }
        if(territory!=zone)
        {
            previous.Clear();territory=zone;area++;started=now;lastEvicted=-1;
        }
        Prune(now);
    }
    public bool InScope(ulong who,uint zone)=>who!=0&&who==character&&zone!=0&&zone==territory;
    public void Clear()
    {
        lines.Clear();previous.Clear();deaths.Clear();
        character=0;territory=0;area=0;started=0;serial=0;lastEvicted=-1;
    }
    public void BreakObservation(){previous.Clear();territory=0;}
    private void Prune(long now)
    {
        while(lines.TryPeek(out var first)&&(now-first.Tick>RetentionMs||lines.Count>MaxLines))
        {
            if(first.Area==area)lastEvicted=first.Tick;
            lines.Dequeue();
        }
    }
    public void Add(long now,DateTimeOffset time,CombatLogKind kind,ulong subject,string text,uint amount=0)
    {
        if(territory==0||string.IsNullOrWhiteSpace(text))return;
        var line=new CombatLogLine(now,time,area,kind,subject,Clean(text),amount);
        lines.Enqueue(line);Prune(now);
        if(kind==CombatLogKind.Native)
            foreach(var death in deaths)
                if(death.Area==area&&now>death.Tick&&now-death.Tick<=LateMs&&death.LateNative.Count<256)
                    death.LateNative.Add(line);
    }
    public void Observe(long now,DateTimeOffset time,IReadOnlyList<CombatLogMember> members)
    {
        if(territory==0)return;
        var present=new HashSet<ulong>();
        foreach(var member in members)
        {
            if(member.Id==0||member.MaxHp==0||member.Hp>member.MaxHp||!present.Add(member.Id))continue;
            var clean=member with {Name=Clean(member.Name,160)};
            if(previous.TryGetValue(member.Id,out var last)&&last.Name==clean.Name)
            {
                if(last.Hp!=member.Hp||last.MaxHp!=member.MaxHp)
                    Add(now,time,CombatLogKind.Hp,member.Id,$"{clean.Name} HP {last.Hp:N0}/{last.MaxHp:N0} → {member.Hp:N0}/{member.MaxHp:N0}");
                if(last.Hp>0&&member.Hp==0)
                {
                    Add(now,time,CombatLogKind.Death,member.Id,$"{clean.Name} 戦闘不能（HP 0を検知）");
                    // The death itself is included. Prior raw native battle lines are context
                    // for DoT/ground effects as well as unnamed mechanics, not attributed hits.
                    var before=lines.Where(l=>l.Area==area&&l.Tick>=now-WindowMs&&l.Tick<=now&&
                        (l.Subject==member.Id||l.Kind==CombatLogKind.Native)).ToArray();
                    bool truncated=before.Length>MaxDeathLines||lastEvicted>=now-WindowMs&&lastEvicted>=started;
                    // Keep the selected subject's own records ahead of contextual raw lines.
                    if(before.Length>MaxDeathLines)
                    {
                        var target=before.Where(l=>l.Kind!=CombatLogKind.Native).TakeLast(MaxDeathLines).ToArray();
                        before=before.Where(l=>l.Kind==CombatLogKind.Native).TakeLast(MaxDeathLines-target.Length)
                            .Concat(target).OrderBy(l=>l.Tick).ToArray();
                    }
                    deaths.Insert(0,new CombatDeath{Id=++serial,Member=clean,Tick=now,Time=time,Area=area,
                        Before=before,ObservedMs=(int)Math.Clamp(now-started,0,WindowMs),Truncated=truncated});
                    if(deaths.Count>MaxDeaths)deaths.RemoveAt(deaths.Count-1);
                }
            }
            else Add(now,time,CombatLogKind.Hp,member.Id,$"{clean.Name} HP {member.Hp:N0}/{member.MaxHp:N0}（観測開始）");
            previous[member.Id]=clean;
        }
        foreach(var id in previous.Keys.Where(id=>!present.Contains(id)).ToArray())previous.Remove(id);
        Prune(now);
    }
    public CombatLogLine[] Recent(long now)
    {
        Prune(now);
        return lines.ToArray();
    }
    public CombatLogLine[] RecentTail(long now,int count)
    {
        Prune(now);
        return lines.TakeLast(count).ToArray();
    }
    public static bool NativeBattleKind(int kind)=>kind is >=41 and <=49;
    public static uint EffectAmount(ushort value,byte param3,byte param4)=>
        (uint)value+((param4&0x40)!=0?(uint)param3<<16:0);
    public static bool TryEffect(byte type,byte param3,byte param4,ushort value,ulong caster,ulong target,
        out CombatLogKind kind,out ulong source,out ulong recipient,out uint amount)
    {
        source=(param4&0x20)!=0?target:caster;
        recipient=(param4&0x80)!=0?caster:target;
        amount=EffectAmount(value,param3,param4);
        kind=type==4?CombatLogKind.Heal:CombatLogKind.Damage;
        return (type is 3 or 4 or 5 or 6)&&source!=0&&recipient!=0;
    }
    public static string RecentText(IEnumerable<CombatLogLine> source)
    {
        var b=new StringBuilder("Fantasia 戦闘ログ（直近10分・最大20,000件 / 受信順）\n");
        b.AppendLine("技効果は受信値（実回復・過剰回復・バリア吸収とは区別）。ゲーム原文とは重複するため合算しないでください。");
        int last=-1;
        foreach(var l in source)
        {
            if(last!=l.Area){b.AppendLine("── エリア区間 "+l.Area+" ──");last=l.Area;}
            b.AppendLine($"[{l.Time:HH:mm:ss.fff}] {Label(l.Kind)} {l.Text}");
        }
        return b.ToString();
    }
    public static string DeathText(CombatDeath death,bool includeContext)
    {
        var b=new StringBuilder($"Fantasia 戦闘不能ログ: {death.Member.Name}\n");
        b.AppendLine($"検知時刻 {death.Time:yyyy-MM-dd HH:mm:ss.fff} / 直前10秒（端末の受信・HP観測時刻）");
        if(death.ObservedMs<WindowMs)b.AppendLine($"観測開始から {death.ObservedMs/1000.0:F1}秒分のみ（エリア遷移・起動直後など）。");
        if(death.Truncated)b.AppendLine("記録上限により一部の古い行を省略しました。");
        b.AppendLine("被ダメージ・回復の技効果は受信値。最後の攻撃が死亡原因とは限りません。");
        b.AppendLine("── 対象の技効果とHP推移 ──");
        foreach(var l in death.Before.Where(l=>l.Kind!=CombatLogKind.Native))b.AppendLine(Relative(l,death.Tick));
        if(!death.Before.Any(l=>l.Kind is CombatLogKind.Damage or CombatLogKind.Heal))
            b.AppendLine("対象への直接の技効果を記録していません。継続ダメージ・即死等はゲーム原文も確認してください。");
        if(includeContext)
        {
            b.AppendLine("── ゲーム戦闘ログ原文（周囲の文脈・対象以外も含む／重複集計不可） ──");
            foreach(var l in death.Before.Where(l=>l.Kind==CombatLogKind.Native))b.AppendLine(Relative(l,death.Tick));
            if(death.LateNative.Count>0)
            {
                b.AppendLine("── 補足：死亡検知後0.75秒以内に受信した原文（死亡前とは断定しない） ──");
                foreach(var l in death.LateNative)b.AppendLine(Relative(l,death.Tick));
            }
        }
        return b.ToString();
    }
    private static string Relative(CombatLogLine line,long deathTick)=>
        $"[{(line.Tick-deathTick)/1000.0:+0.000;-0.000;0.000}s] {Label(line.Kind)} {line.Text}";
    private static string Label(CombatLogKind kind)=>kind switch
    {
        CombatLogKind.Damage=>"被ダメージ",CombatLogKind.Heal=>"回復",
        CombatLogKind.Hp=>"HP",CombatLogKind.Death=>"KO",_=>"原文"
    };
    private static string Clean(string s,int max=512)
    {
        string text=new(s.Where(c=>!char.IsControl(c)).Take(max).ToArray());
        if(text.Length>0&&char.IsHighSurrogate(text[^1]))text=text[..^1];
        return text;
    }
}
