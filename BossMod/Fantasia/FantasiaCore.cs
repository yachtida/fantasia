using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace BossMod;

public sealed class FantasiaOptions
{
    public bool Controller;
    public bool ControllerSafeParty;
    public int ControllerSafetyVersion;
    public bool ControllerBridgeExtended;
    public bool Hints = true;
    public bool FollowDutyGuide = true;
    public bool FinderGuide = true;
    public bool GuideLock; // legacy preference retained for settings migration
    public int HintX = 50;
    public int HintY = 22;
    public int GuideX = 3;
    public int GuideY = 29;
    public int FinderX = 62;
    public int FinderY = 15;
    public int FinderBackground = 92;
    public int GuideBackground = 0;
    public int FinderMemoLines = 5;
    public int GuideMemoLines = 8;
    public bool Icons = true;
    public bool Sound;
    public int Volume = 45;
    public bool Gear = true;
    public bool Navigation = true;
    public bool AutoFly = true;
    public bool AutoMount = true;
    public bool ContinueInCombat = true;
    public bool AutoTeleport;
    public int TeleportMaxGil=2000;
    public bool ArrivalSound = true;
    public int ArrivalVolume = 60;
    public bool Greetings;
    public string Start = "よろしくお願いします！";
    public string End = "お疲れ様でした！";
    public int StartDelay = 3;
    public int EndDelay = 2;
    public int LivingPage = 8;
    public int HoldMs = 500;
    public string[] Bindings = ["PT前", "PT次", "WXHB左", "WXHB右"]; // L4, R4, PL, PR
    public bool LivingLongPress = true;
}

internal sealed class FantasiaSuite : IDisposable
{
    private readonly IDalamudPluginInterface _pi;
    private readonly string _path;
    private readonly FantasiaOptions _config;
    private readonly FantasiaController _controller;
    private readonly FantasiaGuide _guide;
    private readonly FantasiaCurrentMove _currentMove;
    private readonly FantasiaQuestionable _questionable;
    private readonly FantasiaDutyGuide _dutyGuide;
    private bool _open;
    private readonly FantasiaHud _hud;
    private readonly BossModuleManager _manager;
    private readonly ZoneModuleManager _zoneManager;
    private long _previewUntil;
    private int _guidePreview; // 1 CF, 2 in-duty
    private long _lastHudError;
    private uint _duty;
    private string? _pending;
    private FantasiaGreetingWait? _greetingWait;
    private uint _pendingTerritory;
    private ulong _pendingPlayer;
    private bool _sentStart, _sentEnd;
    private bool _disposed;
    internal static FantasiaSuite? Current;
    private readonly HashSet<string> _present = new(), _previous = new();
    private long _lastSound;
    internal FantasiaSuite(IDalamudPluginInterface pi,BossModuleManager manager,ZoneModuleManager zoneManager)
    {
        _pi = pi;
        _manager = manager; _zoneManager = zoneManager;
        _path = Path.Combine(pi.ConfigDirectory.FullName, "fantasia-options.json");
        try { _config = JsonSerializer.Deserialize<FantasiaOptions>(File.ReadAllText(_path)) ?? new(); }
        catch { _config = new(); }
        if (_config.ControllerSafetyVersion < 2)
        {
            // Prevent a crash-on-start loop after upgrading a previously enabled controller.
            _config.Controller=false;
            _config.ControllerSafeParty=false;
            _config.ControllerSafetyVersion=2;
            Save();
        }
        if (_config.Bindings.Length != 4) _config.Bindings = new FantasiaOptions().Bindings;
        _config.Volume = Math.Clamp(_config.Volume, 0, 100);
        _config.ArrivalVolume = Math.Clamp(_config.ArrivalVolume,0,100);
        _currentMove = new(new FantasiaGameTeleport()){PreferFlight=_config.AutoFly,AutoMount=_config.AutoMount,ContinueInCombat=_config.ContinueInCombat,AutoTeleport=_config.AutoTeleport,TeleportMaxGil=_config.TeleportMaxGil};
        _currentMove.Arrived += PlayArrival;
        _questionable = new(_currentMove);
        _guide = new(_currentMove,_questionable);
        _hud = new(pi, _config);
        _dutyGuide = new(_config,manager,_hud);
        _controller = new(_config);
        Current = this;
        pi.UiBuilder.Draw += Draw;
        Service.Framework.Update += Update;
        Service.DutyState.DutyStarted += DutyStarted;
        Service.DutyState.DutyCompleted += DutyCompleted;
        Service.ClientState.TerritoryChanged += TerritoryChanged;
        Service.CommandManager.AddHandler("/fantasia", new CommandInfo((_, args) => { if(args.Trim().Equals("moveflag",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_currentMove.StartFlag();} else if(args.Trim().Equals("moveflag tp",StringComparison.OrdinalIgnoreCase)){if(_config.Navigation&&!_questionable.Running)_currentMove.StartFlag(true);} else if(args.Trim().Equals("stop",StringComparison.OrdinalIgnoreCase))_currentMove.Cancel(); else Open(); }) { HelpMessage = "Fantasia 設定 /fantasia moveflag 旗へ移動 /fantasia stop 移動中止" });
    }
    public void Open() => _open = true;
    private void Save()
    {
        try { var tmp = _path + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true })); File.Move(tmp, _path, true); }
        catch (Exception e) { Service.Logger.Error(e, "Fantasia settings save failed"); }
    }
    private void TerritoryChanged(uint _) { if(_currentMove.Busy&&!_currentMove.WaitingTeleport)_currentMove.Cancel("エリアが変わったため中止しました。"); _duty = 0; _pending = null; _sentStart = _sentEnd = false; }
    private void DutyStarted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || (_duty == id && _sentStart)) return;
        _duty = id; _sentStart = true; _sentEnd = false;
        Schedule(_config.Start, _config.StartDelay, true);
    }
    private void DutyCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || _sentEnd) return;
        _duty = id; _sentEnd = true;
        Schedule(_config.End, _config.EndDelay, false);
    }
    private void Schedule(string text, int delay, bool waitForMovement)
    {
        _pending = null;
        if (!_config.Greetings || !FantasiaLogic.SafeGreeting(text)) return;
        _pending = text.Trim();
        _pendingTerritory = Service.ClientState.TerritoryType;
        _pendingPlayer = Service.PlayerState.ContentId;
        _greetingWait = new(waitForMovement,delay);
    }
    private void Update(IFramework _)
    {
        if (_disposed) return;
        try
        {
            _controller.Update();
            if(!_config.Navigation&&_currentMove.Busy)_currentMove.Cancel();
            _currentMove.Update();
            _questionable.Update();
            if (_pending != null && (!_config.Greetings || !Service.PlayerState.IsLoaded ||
                Service.PlayerState.ContentId != _pendingPlayer || Service.ClientState.TerritoryType != _pendingTerritory ||
                Service.DutyState.ContentFinderCondition.RowId != _duty)) _pending = null;
            if (_pending != null && _greetingWait != null && Service.ObjectTable.LocalPlayer is {} player &&
                _greetingWait.Ready(Environment.TickCount64, GreetingBlocked(), player.Position))
            {
                var msg = _pending; _pending = null;
                if (Service.PartyList.Length > 1) SendCommand("/p " + msg);
            }
        }
        catch (Exception e) { _pending = null; Service.Logger.Error(e, "Fantasia update"); }
    }
    private static bool GreetingBlocked() =>
        Service.Condition[ConditionFlag.BetweenAreas] || Service.Condition[ConditionFlag.BetweenAreas51] ||
        Service.Condition[ConditionFlag.WatchingCutscene] || Service.Condition[ConditionFlag.WatchingCutscene78] ||
        Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Service.Condition[ConditionFlag.OccupiedInEvent] ||
        Service.Condition[ConditionFlag.Unconscious] || Service.PartyList.Length <= 1;
    internal static unsafe void SendCommand(string command)
    {
        if (!Service.PlayerState.IsLoaded || UIModule.Instance() == null) return;
        using var text = new Utf8String(command);
        UIModule.Instance()->ProcessChatBoxEntry(&text, 0, false);
    }
    private void Draw()
    {
        if(!_open)_guidePreview=0;
        _dutyGuide.Draw(_guidePreview);
        DrawCombatHud();
        if (!_open) return;
        ImGui.SetNextWindowSize(new Vector2(640, 470), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Fantasia###FantasiaMain", ref _open))
        {
            ImGui.TextDisabled("FINAL FANTASY XIV  /  QUALITY OF LIFE");
            ImGui.Separator();
            if (ImGui.BeginTabBar("FantasiaTabs"))
            {
                if (ImGui.BeginTabItem("操作"))
                {
                    var dirty = ImGui.Checkbox("追加ボタン入力診断（安全モード）", ref _config.Controller);
                    dirty |= ImGui.Checkbox("PT選択だけ有効（任意）",ref _config.ControllerSafeParty);
                    ImGui.TextWrapped("クラッシュ報告を受け、ネイティブWXHB入力フックと生活パレット切替を無効にしています。まず入力診断で4ボタンを確認してください。");


                    dirty |= ImGui.Checkbox("F13～F16を使用（割り当てられる場合）",ref _config.ControllerBridgeExtended);
                    ImGui.TextWrapped(_config.ControllerBridgeExtended
                        ? "OpenControllerで L4=F13、R4=F14、PL=F15、PR=F16 を割り当てます。"
                        : "OpenControllerで L4=Ctrl+Alt+Shift+F9、R4=Ctrl+Alt+Shift+F10、PL=Ctrl+Alt+Shift+F11、PR=Ctrl+Alt+Shift+F12 を割り当てます。");
                    ImGui.TextWrapped("通常の操作は外部の仮想Xboxコントローラーで行います。HIDの直接読み取りはクラッシュ対策のため廃止しました。キーは押している間だけ送る設定にしてください。");
                    ImGui.Text($"入力: {_controller.Status}");
                    ImGui.Text($"L4 {(_controller.Mask & 1)}   R4 {((_controller.Mask >> 1)&1)}   PL {((_controller.Mask >> 2)&1)}   PR {((_controller.Mask >> 3)&1)}");
                    string[] labels = ["L4", "R4", "PL", "PR"];
                    string[] options = ["なし", "WXHB左", "WXHB右", "PT前", "PT次", "生活パレット"];
                    for (int i = 0; i < 4; ++i)
                    {
                        if (ImGui.BeginCombo(labels[i], _config.Bindings[i]))
                        {
                            foreach (var option in options) if (ImGui.Selectable(option, _config.Bindings[i] == option)) { _config.Bindings[i] = option; dirty = true; }
                            ImGui.EndCombo();
                        }
                    }
                    ImGui.TextWrapped("WXHBと生活パレットの割り当ては保存しますが安全モードでは動作しません。");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("攻略"))
                {
                    var dirty = ImGui.Checkbox("日本語ギミック通知", ref _config.Hints);
                    dirty |= ImGui.Checkbox("コンテンツファインダーで選択した攻略ガイド",ref _config.FinderGuide);
                    dirty |= ImGui.Checkbox("進行連動ガイド（道中・ボス）",ref _config.FollowDutyGuide);
                    dirty |= ImGui.SliderInt("通知の横位置 (%)", ref _config.HintX, 0, 100);
                    dirty |= ImGui.SliderInt("通知の縦位置 (%)", ref _config.HintY, 0, 85);
                    ImGui.Separator();
                    dirty |= ImGui.SliderInt("CFメモの横位置 (%)", ref _config.FinderX, 0, 85);
                    dirty |= ImGui.SliderInt("CFメモの縦位置 (%)", ref _config.FinderY, 0, 85);
                    dirty |= ImGui.SliderInt("CFメモの背景濃度 (%)", ref _config.FinderBackground, 0, 100);
                    dirty |= ImGui.SliderInt("CFメモの1ボスあたりの項目数",ref _config.FinderMemoLines,3,10);
                    if (ImGui.Button(_guidePreview==1?"CFプレビューを閉じる":"CFメモをプレビュー")) _guidePreview=_guidePreview==1?0:1;
                    dirty |= ImGui.SliderInt("進行メモの横位置 (%)", ref _config.GuideX, 0, 85);
                    dirty |= ImGui.SliderInt("進行メモの縦位置 (%)", ref _config.GuideY, 0, 85);
                    dirty |= ImGui.SliderInt("進行メモの背景濃度 (%)", ref _config.GuideBackground, 0, 100);
                    dirty |= ImGui.SliderInt("進行メモの項目数",ref _config.GuideMemoLines,3,12);
                    if (ImGui.Button(_guidePreview==2?"進行プレビューを閉じる":"進行メモをプレビュー")) _guidePreview=_guidePreview==2?0:2;
                    if (ImGui.Button("HUD位置を初期化")) { _config.HintX=50; _config.HintY=22; _config.GuideX=3; _config.GuideY=29; _config.FinderX=62; _config.FinderY=15; _config.FinderBackground=92; _config.GuideBackground=0; dirty=true; }
                    _dutyGuide.DrawSettingsPreview();
                    ImGui.Separator();
                    dirty |= ImGui.Checkbox("方向・行動アイコン", ref _config.Icons);
                    dirty |= ImGui.Checkbox("新しい指示でSEを鳴らす", ref _config.Sound);
                    dirty |= ImGui.SliderInt("SE音量", ref _config.Volume, 0, 100);
                    var hintConfig = BossModuleManager.Config;
                    if (ImGui.Checkbox("全体攻撃のヒント", ref hintConfig.ShowGlobalHints)) hintConfig.Modified.Fire();
                    if (ImGui.Checkbox("個人へのヒント", ref hintConfig.ShowPlayerHints)) hintConfig.Modified.Fire();
                    ImGui.TextWrapped("メモの位置・濃度はプレビューしながら調整できます。設定を閉じるとプレビューが終了します。");
                    if (ImGui.Button("SEテスト")) PlayCue("散開");
                    ImGui.SameLine(); if(ImGui.Button("通知プレビュー（8秒）")) { _previewUntil=Environment.TickCount64+8000; _open=false; }
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("装備"))
                {
                    if (ImGui.Checkbox("装備ナビ", ref _config.Gear)) Save();
                    if (_config.Gear) _guide.DrawGear();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("探索"))
                {
                    if (ImGui.Checkbox("探索ナビ", ref _config.Navigation)) Save();
                    if (_config.Navigation)
                    {
                        var changed=ImGui.Checkbox("マウント可能なら自動騎乗",ref _config.AutoMount);
                        changed|=ImGui.Checkbox("戦闘状態になってもフィールド移動を継続",ref _config.ContinueInCombat);
                        changed|=ImGui.Checkbox("旗へ移動するとき時短テレポート（ギル消費あり）",ref _config.AutoTeleport);
                        changed|=ImGui.SliderInt("1回のテレポ上限ギル",ref _config.TeleportMaxGil,0,99999);
                        ImGui.TextWrapped("テレポは解放済みで同じ目的地地図・上限内のものだけ。近い旗は直接移動します。/fantasia moveflag tp で一回だけ許可。");
                        changed|=ImGui.Checkbox("飛行可能なら飛行を優先",ref _config.AutoFly);
                        changed|=ImGui.Checkbox("到着時に通知音",ref _config.ArrivalSound);
                        changed|=ImGui.SliderInt("到着通知音の音量",ref _config.ArrivalVolume,0,100);
                        if(ImGui.SmallButton("到着音テスト"))PlayCue("移動到着",_config.ArrivalVolume);
                        if(changed){_currentMove.AutoMount=_config.AutoMount;_currentMove.ContinueInCombat=_config.ContinueInCombat;_currentMove.PreferFlight=_config.AutoFly;_currentMove.AutoTeleport=_config.AutoTeleport;_currentMove.TeleportMaxGil=_config.TeleportMaxGil;Save();}
                        _guide.DrawNavigation();
                    }
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("挨拶"))
                {
                    var dirty = ImGui.Checkbox("開始・終了の定型文を送信", ref _config.Greetings);
                    dirty |= ImGui.InputText("開始", ref _config.Start, 100);
                    dirty |= ImGui.SliderInt("初回移動から (秒)", ref _config.StartDelay, 0, 15);
                    dirty |= ImGui.InputText("終了", ref _config.End, 100);
                    dirty |= ImGui.SliderInt("終了から (秒)", ref _config.EndDelay, 0, 15);
                    ImGui.TextWrapped("開始はムービー終了後、実際に移動してから指定秒数後。終了もムービーが終わってから送信します。退出・切断・別コンテンツへの移動で取り消します。");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        ImGui.End();
        if(!_open)_guidePreview=0;
    }
    private void DrawCombatHud()
    {
        if (!Service.PlayerState.IsLoaded || Service.ClientState.IsPvP || Service.GameGui.GameUiHidden ||
            Service.Condition[ConditionFlag.WatchingCutscene] || Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] ||
            Service.Condition[ConditionFlag.WatchingCutscene78] || Service.Condition[ConditionFlag.BetweenAreas])
        {
            _previous.Clear();
            return;
        }
        try
        {
            if (Environment.TickCount64 < _previewUntil)
            {
                _hud.Combat([
                    new("散開！", FantasiaHudTone.Warning, "散開"),
                    new("全体攻撃が来る", FantasiaHudTone.Title, "全体攻撃"),
                    new("攻撃範囲外へ！", FantasiaHudTone.Warning, "回避")
                ]);
                return;
            }
            if (!_config.Hints) { _previous.Clear(); return; }
            List<FantasiaHudLine> rows = [];
            HashSet<string> seen = [];
            _present.Clear();
            var settings = BossModuleManager.Config;
            var module = _dutyGuide.CombatModule ?? _manager.ActiveModule;
            var zone = _zoneManager.ActiveModule;
            if (settings.ShowGlobalHints && module?.StateMachine.ActivePhase == null && zone?.WantDrawHints() == true)
            {
                foreach (var hint in zone.CalculateGlobalHints()) Add(hint, FantasiaHudTone.Title);
            }
            else if (module != null && module.Raid[PartyState.PlayerSlot] is {} player)
            {
                if (module.StateMachine.ActiveState == null && settings.ShowPrePullHints && module.Info is { HasPrePullHints: true } info && settings.ShowPrePullHintsFor(info.PrimaryActorOID))
                    foreach (var hint in module.PrePullHints) Add(hint, FantasiaHudTone.Normal);
                // Draw the player's immediate risks first; don't hide global messages behind guide cards.
                if (settings.ShowPlayerHints)
                    foreach (var (hint,risk) in module.CalculateHintsForRaidMember(PartyState.PlayerSlot, player))
                        Add(hint, risk ? FantasiaHudTone.Warning : FantasiaHudTone.Safe);
                if (settings.ShowGlobalHints)
                    foreach (var hint in module.CalculateGlobalHints(player)) Add(hint, FantasiaHudTone.Title);
            }
            _hud.Combat(rows);
            _previous.Clear();
            _previous.UnionWith(_present);

            void Add(string raw, FantasiaHudTone tone)
            {
                if (rows.Count >= 7 || string.IsNullOrWhiteSpace(raw)) return;
                var text = HintTranslation.Translate(raw);
                if (!seen.Add(text)) return;
                var cue = FantasiaLogic.Classify(raw);
                rows.Add(new(text,tone,cue));
                if (cue.Length > 0 && _present.Add(cue) && !_previous.Contains(cue) && _config.Sound && Environment.TickCount64-_lastSound > 900)
                {
                    _lastSound=Environment.TickCount64;
                    PlayCue(cue);
                }
            }
        }
        catch (Exception e)
        {
            if (Environment.TickCount64-_lastHudError>10000) { _lastHudError=Environment.TickCount64; Service.Logger.Error(e,"Fantasia combat HUD"); }
        }
    }
    [DllImport("winmm.dll", CharSet=CharSet.Unicode)] private static extern bool PlaySoundW(string? name, nint module, uint flags);
    private void PlayArrival()
    {
        if(_config.ArrivalSound)PlayCue("移動到着",_config.ArrivalVolume);
    }
    private void PlayCue(string cue,int? overrideVolume=null)
    {
        int volume=Math.Clamp(overrideVolume??_config.Volume,0,100);
        if (!OperatingSystem.IsWindows() || volume <= 0) return;
        try
        {
            bool arrival=cue=="移動到着";
            int rate=22050, count=arrival?6615:2205;
            string variant=arrival?"arrival":cue=="全体攻撃"?"1":"0";
            var path=Path.Combine(_pi.ConfigDirectory.FullName, $"cue-{volume}-{variant}.wav");
            if (!File.Exists(path))
            {
                using var f=new BinaryWriter(File.Create(path));
                f.Write(Encoding.ASCII.GetBytes("RIFF")); f.Write(36+count*2); f.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); f.Write(16);
                f.Write((short)1); f.Write((short)1); f.Write(rate); f.Write(rate*2); f.Write((short)2); f.Write((short)16);
                f.Write(Encoding.ASCII.GetBytes("data")); f.Write(count*2);
                double hz=cue=="全体攻撃"?550:900;
                for(int i=0;i<count;i++)
                {
                    double t=(double)i/rate;
                    double local=arrival&&t>=.13?t-.13:t;
                    double freq=arrival?(t>=.13?1260:840):hz;
                    double envelope=Math.Min(1,local/.005)*Math.Exp(-local*(arrival?22:45));
                    double sample=Math.Sin(2*Math.PI*freq*local)*envelope;
                    f.Write((short)(sample*20000*volume/100));
                }
            }
            PlaySoundW(path,0,0x00020003);
        }
        catch (Exception e) { Service.Logger.Debug(e, "Fantasia cue"); }
    }
    public void Dispose()
    {
        _disposed = true; _pending = null;
        _pi.UiBuilder.Draw -= Draw;
        Service.Framework.Update -= Update;
        Service.DutyState.DutyStarted -= DutyStarted;
        Service.DutyState.DutyCompleted -= DutyCompleted;
        Service.ClientState.TerritoryChanged -= TerritoryChanged;
        Service.CommandManager.RemoveHandler("/fantasia");
        _dutyGuide.Dispose();
        _hud.Dispose();
        _questionable.Dispose();
        _currentMove.Arrived -= PlayArrival;
        _currentMove.Dispose();
        _controller.Dispose();
        if (OperatingSystem.IsWindows()) PlaySoundW(null,0,0);
        Current = null;
    }
}
