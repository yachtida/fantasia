undefined
// A fresh right gesture at an unchanged CF focus is a deliberate edge action.
// The base game gets first use of the direction; any native selection change
// cancels the request. Entering CF with a button held does not trigger anything.
internal readonly record struct NativeFinderFocusKey(nint Focus,nint Component,nint Cursor,uint Duty);
internal struct NativeFinderRightEdge
{
    private NativeFinderFocusKey _previous,_origin;
    private bool _valid,_held,_armed;
    public bool Sample(NativeFinderFocusKey key,bool held,bool pressed,bool released)
    {
        bool down=pressed||(held&&!_held),up=released||(_held&&!held);
        if(down){_origin=key;_armed=_valid&&_previous==key;}
        if(_armed&&key!=_origin)_armed=false;
        bool enter=up&&_armed;
        if(up)_armed=false;
        _previous=key;_held=held;_valid=true;
        return enter;
    }
}
