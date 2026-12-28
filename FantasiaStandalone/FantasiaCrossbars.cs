using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Textures;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using SlotType=FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;
using ActionType=FFXIVClientStructs.FFXIV.Client.Game.ActionType;

namespace Fantasia;

// Read-only mirror of 24 existing keyboard hotbar bindings. No action
// execution, input injection, keybind edits, drag/drop or hotbar writes.
internal sealed class FantasiaCrossbars(FantasiaOptions options,Action save)
{
    private readonly record struct SlotView(uint Icon,bool Usable,float Recast,int Seconds,int Charges,bool Highlight);
    private CrossbarBinding[] _bindings=new CrossbarBinding[24];
    private readonly SlotView[] _slots=new SlotView[24];
    private long _nextBindings,_nextSlots,_lastError;
    private ulong _content;
    private uint _job;
    private int _activeModifier;
    private bool _ready;

    private static bool Available()=>Service.PlayerState.IsLoaded&&!Service.ClientState.IsPvP&&
        !Service.GameGui.GameUiHidden&&!Service.Condition[ConditionFlag.BetweenAreas]&&!Service.Condition[ConditionFlag.BetweenAreas51]&&
        !Service.Condition[ConditionFlag.WatchingCutscene]&&!Service.Condition[ConditionFlag.WatchingCutscene78]&&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent];

    private void Clear()
    {
        _ready=false;_content=0;_job=0;_activeModifier=0;_nextBindings=_nextSlots=0;
        Array.Clear(_bindings);Array.Clear(_slots);
    }

    private unsafe void Refresh()
    {
        if(!Available()){Clear();return;}
        var ui=UIInputData.Instance();
        var module=RaptureHotbarModule.Instance();
        if(ui==null||module==null||!module->ModuleReady||module->PvPHotbarsActive){Clear();return;}
        ulong content=Service.PlayerState.ContentId;
        uint job=Service.PlayerState.ClassJob.RowId;
        if(job==0||module->ActiveHotbarClassJobId!=job){Clear();return;}
        if(content!=_content||job!=_job){Clear();_content=content;_job=job;}
        _activeModifier=(int)ui->CurrentKeyModifier;
        long now=Environment.TickCount64;
        if(now>=_nextBindings)
        {
            _nextBindings=now+400;
            List<CrossbarBindingCandidate> entries=[];
            int first=(int)InputId.HOTBAR_1_1;
            // The 10 standard hotbars have 12 consecutive input IDs each.
            // Use both keyboard bindings, never the gamepad binding array.
            if((int)InputId.HOTBAR_10_B-first!=119||ui->NumKeybinds<=first+119||ui->Keybinds==null){Clear();return;}
            for(int bar=0;bar<10;bar++)for(int slot=0;slot<12;slot++)
            {
                var bind=ui->GetKeybind((InputId)(first+bar*12+slot));
                if(bind==null)continue;
                foreach(var key in bind->KeySettings)
                    entries.Add(new(bar,slot,(int)key.KeyModifier,(int)key.Key));
            }
            _bindings=FantasiaCrossbarModel.Resolve(entries);
            _nextSlots=0;
        }
        if(now>=_nextSlots)
        {
            _nextSlots=now+75;
            var manager=ActionManager.Instance();
            for(int i=0;i<24;i++)
            {
                var b=_bindings[i];
                _slots[i]=b.Found?ReadSlot(module,manager,b):default;
            }
        }
        _ready=true;
    }

    private static unsafe SlotView ReadSlot(RaptureHotbarModule* module,ActionManager* manager,CrossbarBinding binding)
    {
        if(!binding.Found||binding.Bar is <0 or >=10||binding.Slot is <0 or >=12)return default;
        var slot=module->GetSlotById((uint)binding.Bar,(uint)binding.Slot);
        if(slot==null||slot->CommandType==SlotType.Empty)return default;
        // Compute current appearance on a stack copy so the original hotbar
        // cannot be changed. Do not call PrepareSlotForRender or LoadIconId,
        // which mutate the game slot.
        var copy=*slot;
        SlotType type=copy.ApparentSlotType;
        uint id=copy.ApparentActionId;
        ushort param=copy.ApparentActionModeParam;
        RaptureHotbarModule.GetSlotAppearance(&type,&id,&param,module,&copy);
        if(type==SlotType.Empty){type=copy.CommandType;id=copy.CommandId;}
        copy.ApparentSlotType=type;copy.ApparentActionId=id;copy.ApparentActionModeParam=param;
        int icon=copy.GetIconIdForSlot(type,id);
        uint iconId=icon>0?(uint)icon:slot->IconId;
        if(iconId==0)return default;
        bool usable=copy.IsSlotUsable(type,id);
        bool highlight=copy.IsActionHighlighted(type,id);
        int seconds=0,percentage=copy.GetSlotActionCooldownPercentage(&seconds);
        int maxCharges=0,charges=0;
        ActionType actionType=copy.GetActionTypeForSlotType(type);
        if(manager!=null&&actionType!=ActionType.None&&(uint)actionType!=uint.MaxValue&&id!=0)
        {
            HotbarCooldownInfo info=default;
            manager->GetHotbarCooldownInfo(&info,actionType,id);
            maxCharges=info.CurrentMaxCharges;
            if(maxCharges>1)charges=(int)copy.GetApparentIconRecastCharges();
        }
        var recast=FantasiaCrossbarModel.Recast(percentage,seconds,maxCharges,charges);
        return new(iconId,usable,recast.Fraction,recast.Seconds,recast.Charges,highlight);
    }

    public void Toggle(){options.ExtraCrossbars=!options.ExtraCrossbars;save();}
    public void DrawSettings()
    {
        bool changed=ImGui.Checkbox("追加クロスホットバーを表示",ref options.ExtraCrossbars);
        changed|=ImGui.Checkbox("縦に3つ並べる",ref options.CrossbarVertical);
        changed|=ImGui.SliderInt("アイコンサイズ",ref options.CrossbarIconSize,22,56);
        changed|=ImGui.SliderInt("横位置 (%)",ref options.CrossbarX,0,100);
        changed|=ImGui.SliderInt("縦位置 (%)",ref options.CrossbarY,0,100);
        changed|=ImGui.SliderInt("背景濃度",ref options.CrossbarBackground,0,100);
        if(ImGui.Button("表示位置・サイズを初期化"))
        {options.CrossbarX=50;options.CrossbarY=68;options.CrossbarIconSize=32;options.CrossbarVertical=false;options.CrossbarBackground=45;changed=true;}
        ImGui.TextWrapped("実際のキーバインドから自動検出（通常ホットバー1～10）。PL＝Ctrl、PR＝Alt、PL+PR＝Shift＋1～8。入力やアクションの実行は変更しません。");
        ImGui.TextDisabled("A/B/X/Y＝1/2/3/4、上/下/左/右＝5/6/7/8。表示を有効にしてからFF14のキーバインドを設定してください。");
        if(_ready)
        {
            for(int layer=0;layer<3;layer++)
            {
                var missing=Enumerable.Range(0,8).Where(i=>!_bindings[layer*8+i].Found).Select(i=>$"{i+1}").ToArray();
                ImGui.TextDisabled(FantasiaCrossbarModel.Labels[layer]+(missing.Length==0?"：8/8 割り当て済み":"：未割り当て・重複 "+string.Join(", ",missing)));
            }
        }
        if(changed)save();
    }

    public void Draw()
    {
        if(!options.ExtraCrossbars){if(_ready)Clear();return;}
        if(!Available()){if(_ready)Clear();return;}
        try
        {
            Refresh();
            if(!_ready)return;
            var vp=ImGui.GetMainViewport();
            var icon=FantasiaCrossbarModel.FitIcon(options.CrossbarIconSize,vp.Size,options.CrossbarVertical);
            var size=FantasiaCrossbarModel.WindowSize(icon,options.CrossbarVertical);
            var group=FantasiaCrossbarModel.GroupSize(icon);
            float x=Math.Clamp(vp.Pos.X+vp.Size.X*Math.Clamp(options.CrossbarX,0,100)/100f-size.X/2,vp.Pos.X+8,MathF.Max(vp.Pos.X+8,vp.Pos.X+vp.Size.X-size.X-8));
            float y=Math.Clamp(vp.Pos.Y+vp.Size.Y*Math.Clamp(options.CrossbarY,0,100)/100f,vp.Pos.Y+8,MathF.Max(vp.Pos.Y+8,vp.Pos.Y+vp.Size.Y-size.Y-8));
            var origin=new Vector2(MathF.Round(x),MathF.Round(y));
            ImGui.SetNextWindowPos(origin,ImGuiCond.Always);ImGui.SetNextWindowSize(size,ImGuiCond.Always);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding,Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize,0);
            try
            {
                if(ImGui.Begin("###FantasiaExtraCrossbars",ImGuiWindowFlags.NoDecoration|ImGuiWindowFlags.NoBackground|ImGuiWindowFlags.NoSavedSettings|ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.NoBringToFrontOnFocus|ImGuiWindowFlags.NoInputs|ImGuiWindowFlags.NoNav))
                {
                    var draw=ImGui.GetWindowDrawList();
                    var cells=FantasiaCrossbarModel.Cells(icon);
                    for(int layer=0;layer<3;layer++)
                    {
                        var p=origin+new Vector2(6)+(options.CrossbarVertical?new Vector2(0,layer*(group.Y+9)):new Vector2(layer*(group.X+12),0));
                        bool active=_activeModifier==FantasiaCrossbarModel.Modifiers[layer];
                        uint alpha=(uint)(255*Math.Clamp(options.CrossbarBackground,0,100)/100);
                        if(alpha>0)draw.AddRectFilled(p-new Vector2(4),p+group+new Vector2(4),(alpha<<24)|0x101012,7);
                        if(active)draw.AddRect(p-new Vector2(4),p+group+new Vector2(4),0xFFE8CD87,7,ImDrawFlags.None,2);
                        string title=FantasiaCrossbarModel.Labels[layer];
                        draw.AddText(p+new Vector2((group.X-ImGui.CalcTextSize(title).X)/2,1),active?0xFFE8CD87:0xFFEAE1C4,title);
                        foreach(var c in cells)
                        {
                            int i=layer*8+c.Number-1;
                            DrawCell(draw,p+c.Position+new Vector2(0,22),icon,c,_bindings[i],_slots[i]);
                        }
                    }
                }
            }
            finally{ImGui.End();ImGui.PopStyleVar(2);}
        }
        catch(Exception e){Clear();if(Environment.TickCount64-_lastError>10000){_lastError=Environment.TickCount64;Service.Logger.Error(e,"Fantasia extra crossbars");}}
    }

    private static void DrawCell(ImDrawListPtr draw,Vector2 p,float size,CrossbarCell cell,CrossbarBinding binding,SlotView slot)
    {
        var end=p+new Vector2(size);
        draw.AddRectFilled(p,end,0xC0202020,3);
        if(slot.Icon!=0&&Service.TextureProvider.TryGetFromGameIcon(new GameIconLookup(slot.Icon),out var shared)&&shared.GetWrapOrDefault() is {} wrap)
            draw.AddImage(wrap.Handle,p,end,Vector2.Zero,Vector2.One,slot.Usable?0xFFFFFFFF:0xFF808080);
        if(slot.Recast>0)
        {
            // Native cooldown percentage. Draw a sector over the actual icon,
            // and native remaining seconds when the game provides them.
            var c=p+new Vector2(size/2);
            float radius=size*.48f;
            int segments=Math.Max(1,(int)MathF.Ceiling(slot.Recast*32));
            for(int j=0;j<segments;j++)
            {
                float a=-MathF.PI/2+2*MathF.PI*slot.Recast*j/segments;
                float b=-MathF.PI/2+2*MathF.PI*slot.Recast*(j+1)/segments;
                draw.AddTriangleFilled(c,c+radius*new Vector2(MathF.Cos(a),MathF.Sin(a)),c+radius*new Vector2(MathF.Cos(b),MathF.Sin(b)),0xB8000000);
            }
            if(slot.Seconds>0)
            {
                string time=slot.Seconds.ToString();
                var text=c-ImGui.CalcTextSize(time)/2;
                draw.AddText(text+Vector2.One,0xFF000000,time);
                draw.AddText(text,0xFFFFFFFF,time);
            }
        }
        draw.AddRect(p,end,slot.Highlight?0xFFFFD75D:binding.Found?0xFFBEB29D:0x707F7F7F,3,ImDrawFlags.None,slot.Highlight?2:1);
        // Small physical-button label remains legible even under recast.
        string label=cell.Label;
        var labelSize=ImGui.CalcTextSize(label);
        draw.AddRectFilled(p,p+labelSize+new Vector2(4,1),0xD0000000,2);
        draw.AddText(p+new Vector2(2,0),0xFFF2F2F2,label);
        if(!binding.Found)
        {
            string empty=binding.Ambiguous?"!":"–";
            draw.AddText(p+new Vector2(size/2)-ImGui.CalcTextSize(empty)/2,binding.Ambiguous?0xFF80BFFF:0xFF7F7F7F,empty);
        }
        if(slot.Icon!=0&&slot.Charges>=0)
        {
            string text=slot.Charges.ToString();var at=end-ImGui.CalcTextSize(text)-new Vector2(2);
            draw.AddText(at+Vector2.One,0xFF000000,text);
            draw.AddText(at,0xFFFFFFFF,text);
        }
    }
}
