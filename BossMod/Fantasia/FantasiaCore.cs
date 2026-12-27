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
    public bool Hints = true;
    public bool FollowDutyGuide = true;
    public bool FinderGuide = true;
    public bool GuideLock;
    public bool Icons = true;
    public bool Sound;
    public int Volume = 45;
    public bool Gear = true;
    public bool Navigation = true;
    public bool AutoFly = true;
    public bool AutoMount = true;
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
    private bool _previewHints;
    private uint _duty;
    private string? _pending;
    private long _due;
    private uint _pendingTerritory;
    private ulong _pendingPlayer;
    private bool _sentStart, _sentEnd;
    private bool _disposed;
    internal static FantasiaSuite? Current;
    internal static bool HintsEnabled => Current==null || (Current._config.Hints&&!Current._dutyGuide.OwnsLive);
    private readonly HashSet<string> _present = new(), _previous = new();
    private bool _drawingHints;
    private long _lastSound;
    internal FantasiaSuite(IDalamudPluginInterface pi,BossModuleManager manager)
    {
        _pi = pi;
        _path = Path.Combine(pi.ConfigDirectory.FullName, "fantasia-options.json");
        try { _config = JsonSerializer.Deserialize<FantasiaOptions>(File.ReadAllText(_path)) ?? new(); }
        catch { _config = new(); }
        if (_config.Bindings.Length != 4) _config.Bindings = new FantasiaOptions().Bindings;
        _config.Volume = Math.Clamp(_config.Volume, 0, 100);
        _config.ArrivalVolume = Math.Clamp(_config.ArrivalVolume,0,100);
        _currentMove = new(){PreferFlight=_config.AutoFly,AutoMount=_config.AutoMount};
        _currentMove.Arrived += PlayArrival;
        _questionable = new(_currentMove);
        _guide = new(_currentMove,_questionable);
        _dutyGuide = new(_config,manager);
        _controller = new(_config);
        Current = this;
        pi.UiBuilder.Draw += Draw;
        Service.Framework.Update += Update;
        Service.DutyState.DutyStarted += DutyStarted;
        Service.DutyState.DutyCompleted += DutyCompleted;
        Service.ClientState.TerritoryChanged += TerritoryChanged;
        Service.CommandManager.AddHandler("/fantasia", new CommandInfo((_, args) => { if(args.Trim().Equals("moveflag",StringComparison.OrdinalIgnoreCase)){if(!_questionable.Running)_currentMove.StartFlag();} else if(args.Trim().Equals("stop",StringComparison.OrdinalIgnoreCase))_currentMove.Cancel(); else Open(); }) { HelpMessage = "Fantasia 設定 /fantasia moveflag 旗へ移動 /fantasia stop 移動中止" });
    }
    public void Open() => _open = true;
    private void Save()
    {
        try { var tmp = _path + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true })); File.Move(tmp, _path, true); }
        catch (Exception e) { Service.Logger.Error(e, "Fantasia settings save failed"); }
    }
    private void TerritoryChanged(uint _) { if(_currentMove.Busy)_currentMove.Cancel("エリアが変わったため中止しました。"); _duty = 0; _pending = null; _sentStart = _sentEnd = false; }
    private void DutyStarted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || (_duty == id && _sentStart)) return;
        _duty = id; _sentStart = true; _sentEnd = false;
        Schedule(_config.Start, _config.StartDelay);
    }
    private void DutyCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs _)
    {
        var id = Service.DutyState.ContentFinderCondition.RowId;
        if (id == 0 || _sentEnd) return;
        _duty = id; _sentEnd = true;
        Schedule(_config.End, _config.EndDelay);
    }
    private void Schedule(string text, int delay)
    {
        _pending = null;
        if (!_config.Greetings || !FantasiaLogic.SafeGreeting(text)) return;
        _pending = text.Trim();
        _pendingTerritory = Service.ClientState.TerritoryType;
        _pendingPlayer = Service.PlayerState.ContentId;
        _due = Environment.TickCount64 + Math.Clamp(delay, 0, 15) * 1000;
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
            if (_pending != null && Environment.TickCount64 >= _due)
            {
                var msg = _pending; _pending = null;
                if (Service.PartyList.Length > 1) SendCommand("/p " + msg);
            }
        }
        catch (Exception e) { _pending = null; Service.Logger.Error(e, "Fantasia update"); }
    }
    internal static unsafe void SendCommand(string command)
    {
        if (!Service.PlayerState.IsLoaded || UIModule.Instance() == null) return;
        using var text = new Utf8String(command);
        UIModule.Instance()->ProcessChatBoxEntry(&text, 0, false);
    }
    private void Draw()
    {
        _dutyGuide.Draw();
        if (_previewHints)
        {
            ImGui.SetNextWindowSize(new Vector2(320,100),ImGuiCond.FirstUseEver);
            if(ImGui.Begin("Fantasia 通知プレビュー",ref _previewHints))
            {
                using var scope=HintScope();
                UIText.DrawHint("Spread out!",BossModuleManager.Config);
                UIText.DrawHint("Raidwide damage incoming!",BossModuleManager.Config);
                UIText.DrawHint("Move out of the AoE!",BossModuleManager.Config);
            }
            ImGui.End();
        }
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
                    var dirty = ImGui.Checkbox("コントローラー拡張（実験版）", ref _config.Controller);
                    ImGui.TextWrapped("Ultimate 2 Wireless / DInput（2.4GHz、Bを押しながら起動）。追加ボタンを未割り当てにしてください。");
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
                    dirty |= ImGui.Checkbox("L4/R4のPT選択を長押しすると生活用パレット", ref _config.LivingLongPress);
                    dirty |= ImGui.SliderInt("長押し (ms)", ref _config.HoldMs, 250, 1000);
                    dirty |= ImGui.SliderInt("生活用XHBセット", ref _config.LivingPage, 1, 8);
                    ImGui.TextWrapped("通常のWXHB設定を有効にしてください。入力変換は操作中だけ行い、スキルは自分で押します。問題が出たらOFFに。");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("攻略"))
                {
                    var dirty = ImGui.Checkbox("日本語ギミック通知", ref _config.Hints);
                    dirty |= ImGui.Checkbox("コンテンツファインダーで選択した攻略ガイド",ref _config.FinderGuide);
                    dirty |= ImGui.Checkbox("進行連動ガイド（道中・ボス）",ref _config.FollowDutyGuide);
                    dirty |= ImGui.Checkbox("進行ガイドの位置を固定",ref _config.GuideLock);
                    _dutyGuide.DrawSettingsPreview();
                    ImGui.Separator();
                    dirty |= ImGui.Checkbox("方向・行動アイコン", ref _config.Icons);
                    dirty |= ImGui.Checkbox("新しい指示でSEを鳴らす", ref _config.Sound);
                    dirty |= ImGui.SliderInt("SE音量", ref _config.Volume, 0, 100);
                    var hintConfig = BossModuleManager.Config;
                    if (ImGui.Checkbox("全体攻撃のヒント", ref hintConfig.ShowGlobalHints)) hintConfig.Modified.Fire();
                    if (ImGui.Checkbox("個人へのヒント", ref hintConfig.ShowPlayerHints)) hintConfig.Modified.Fire();
                    if (ImGui.Checkbox("位置を固定", ref hintConfig.Lock)) hintConfig.Modified.Fire();
                    if (ImGui.Checkbox("透明背景", ref hintConfig.HintsInSeparateWindowTransparent)) hintConfig.Modified.Fire();
                    ImGui.TextWrapped("ヒントの位置はウィンドウをドラッグして変更できます。対応済みの戦闘でのみ表示します。");
                    if (ImGui.Button("SEテスト")) PlayCue("散開");
                    ImGui.SameLine(); if(ImGui.Button("通知プレビュー"))_previewHints=!_previewHints;
                    if (ImGui.Button("詳細設定・対応コンテンツ")) RebornUI.MaterialUI.OpenSettings("");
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
                        changed|=ImGui.Checkbox("飛行可能なら飛行を優先",ref _config.AutoFly);
                        changed|=ImGui.Checkbox("到着時に通知音",ref _config.ArrivalSound);
                        changed|=ImGui.SliderInt("到着通知音の音量",ref _config.ArrivalVolume,0,100);
                        if(ImGui.SmallButton("到着音テスト"))PlayCue("移動到着",_config.ArrivalVolume);
                        if(changed){_currentMove.AutoMount=_config.AutoMount;_currentMove.PreferFlight=_config.AutoFly;Save();}
                        _guide.DrawNavigation();
                    }
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem("挨拶"))
                {
                    var dirty = ImGui.Checkbox("開始・終了の定型文を送信", ref _config.Greetings);
                    dirty |= ImGui.InputText("開始", ref _config.Start, 100);
                    dirty |= ImGui.SliderInt("開始から (秒)", ref _config.StartDelay, 0, 15);
                    dirty |= ImGui.InputText("終了", ref _config.End, 100);
                    dirty |= ImGui.SliderInt("終了から (秒)", ref _config.EndDelay, 0, 15);
                    ImGui.TextWrapped("パーティーチャットに一度だけ送信します。退出・切断・別コンテンツへの移動で取り消します。");
                    if (dirty) Save();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
        }
        ImGui.End();
    }
    internal static IDisposable HintScope()
    {
        var self = Current;
        if (self != null) { self._drawingHints = true; self._present.Clear(); }
        return new Scope(self);
    }
    private sealed class Scope(FantasiaSuite? self) : IDisposable
    {
        public void Dispose()
        {
            if (self == null) return;
            self._drawingHints = false;
            self._previous.Clear();
            self._previous.UnionWith(self._present);
        }
    }
    internal static void PresentHint(string raw)
    {
        var self = Current;
        if (self == null || !self._drawingHints) return;
        var cue = FantasiaLogic.Classify(raw);
        if (cue == "") return;
        if (self._config.Icons)
        {
            var pos = ImGui.GetCursorScreenPos();
            var sz = ImGui.GetFontSize();
            var dl = ImGui.GetWindowDrawList();
            uint color = cue is "散開" or "回避" ? 0xFF7070FF : 0xFFFFD59B;
            Vector2 center = pos + new Vector2(sz / 2);
            if (cue == "集合")
            {
                dl.AddCircle(center, sz * .40f, color, 16, 2f);
                dl.AddCircleFilled(center, sz * .17f, color);
            }
            else if (cue == "散開")
            {
                dl.AddLine(center - new Vector2(sz*.35f), center + new Vector2(sz*.35f), color, 2);
                dl.AddLine(center + new Vector2(-sz*.35f,sz*.35f), center + new Vector2(sz*.35f,-sz*.35f), color, 2);
            }
            else if (cue == "全体攻撃")
            {
                dl.AddTriangleFilled(center + new Vector2(0,-sz*.44f),center+new Vector2(-sz*.42f,sz*.33f),center+new Vector2(sz*.42f,sz*.33f),color);
            }
            else
            {
                dl.AddCircle(center, sz*.4f, color, 16, 2f);
                dl.AddLine(center+new Vector2(-sz*.28f,sz*.28f),center+new Vector2(sz*.28f,-sz*.28f),color,2);
            }
            ImGui.Dummy(new Vector2(sz,sz));
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(1,.80f,.55f,1), cue);
            ImGui.SameLine();
        }
        if (self._present.Add(cue) && !self._previous.Contains(cue) && self._config.Sound && Environment.TickCount64-self._lastSound > 900)
        {
            self._lastSound = Environment.TickCount64;
            self.PlayCue(cue);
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
        _questionable.Dispose();
        _currentMove.Arrived -= PlayArrival;
        _currentMove.Dispose();
        _controller.Dispose();
        if (OperatingSystem.IsWindows()) PlaySoundW(null,0,0);
        Current = null;
    }
}
