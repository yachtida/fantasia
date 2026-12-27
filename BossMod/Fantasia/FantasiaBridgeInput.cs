namespace BossMod;

// The companion emits held keyboard keys, not macros. No arbitrary keyboard data is read.
internal static class FantasiaBridgeInput
{
    public static int Decode(Func<int,bool> keyDown,bool extended)
    {
        // VK_CONTROL / VK_MENU / VK_SHIFT. The alternate preset uses reserved F13-F16.
        if(!extended && (!keyDown(0x11)||!keyDown(0x12)||!keyDown(0x10)))return 0;
        int start=extended?0x7C:0x78; // F13 or F9
        int mask=0;
        for(int i=0;i<4;i++)if(keyDown(start+i))mask|=1<<i;
        return mask;
    }
}

// Requiring a neutral state prevents a held key from entering game actions on focus/mode changes.
internal sealed class FantasiaBridgeGate
{
    private bool _armed;
    public int Filter(int mask)
    {
        if(!_armed){if(mask==0)_armed=true;return 0;}
        return mask&15;
    }
    public void Reset()=>_armed=false;
}
