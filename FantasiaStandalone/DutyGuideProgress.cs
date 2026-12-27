namespace Fantasia;

// Activity is evidence-driven: a despawn, phase reset or party wipe alone never advances a stage.
internal sealed class DutyGuideProgress
{
    public uint Duty { get; private set; }
    public int Count { get; private set; }
    public int Completed { get; private set; } = -1;
    public int Active { get; private set; } = -1;
    public bool Ended { get; private set; }
    public int Next => Ended || Count == 0 ? -1 : Math.Clamp(Completed+1,0,Count-1);
    public int Visible => Active>=0 ? Active : Next;
    public void Enter(uint duty,int count)
    {
        Duty=duty;Count=count;Completed=-1;Active=-1;Ended=false;
    }
    public void Observe(int index)
    {
        if(Ended||index<0||index>=Count||index<=Completed)return;
        // Observing a later boss is concrete evidence the earlier sections were passed.
        Completed=Math.Max(Completed,index-1);
        Active=index;
    }
    public void Defeated(int index,bool confirmed)
    {
        if(Ended||!confirmed||index!=Active||index<0)return;
        Completed=Math.Max(Completed,index);Active=-1;
        if(Completed>=Count-1)Ended=true;
    }
    public void Wipe(){Active=-1;}
    public void Finish(){Ended=true;Active=-1;Completed=Count-1;}
}

