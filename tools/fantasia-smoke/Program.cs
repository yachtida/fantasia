using BossMod;
int passed = 0;
void Check(bool b,string name){if(!b)throw new Exception(name);passed++;}
for(int mask=0;mask<16;mask++)
{
    var buf=new byte[34];buf[0]=1;buf[10]=(byte)(mask&3);
    buf[8]=(byte)(((mask&4)!=0?32:0)|((mask&8)!=0?4:0));
    Check(FantasiaLogic.Decode(buf)==mask,"HID mask "+mask);
}
Check(FantasiaLogic.Decode(new byte[34])==-1,"invalid report id");
Check(FantasiaLogic.Decode(new byte[12])==-1,"short");
Check(FantasiaLogic.Classify("Spread out!")=="散開","spread");
Check(FantasiaLogic.Classify("Stack with party!")=="集合","stack");
Check(FantasiaLogic.Classify("Raidwide damage incoming!")=="全体攻撃","raidwide");
Check(FantasiaLogic.Classify("Hide behind rubble!")=="背後へ","behind");
Check(FantasiaLogic.Classify("Look away!")=="背を向ける","gaze");
Check(FantasiaLogic.Classify("Move out of the AoE!")=="回避","aoe");
Check(FantasiaLogic.Classify("Avoid stacking!")=="","avoid stacking");
Check(FantasiaLogic.Classify("Do not spread!")=="","negated");
Check(FantasiaLogic.Classify("You have 3 stacks!")=="","buff stacks");
Check(FantasiaLogic.Classify("Avoid gaze and stay behind target!")=="","ambiguous");
Check(FantasiaLogic.SafeGreeting("よろしくお願いします！"),"greeting");
Check(!FantasiaLogic.SafeGreeting(""),"empty");
Check(!FantasiaLogic.SafeGreeting("hello\r\n/leave"),"newline");
Check(!FantasiaLogic.SafeGreeting(new string('a',101)),"length");

var vals=new HashSet<int>();
bool Down(int key)=>vals.Contains(key);
for(int mask=0;mask<16;mask++)
{
    vals.Clear();
    for(int i=0;i<4;i++)if((mask&(1<<i))!=0)vals.Add(0x7C+i);
    Check(FantasiaBridgeInput.Decode(Down,true)==mask,"F13-F16 "+mask);
    vals.Clear();vals.UnionWith([0x11,0x12,0x10]);
    for(int i=0;i<4;i++)if((mask&(1<<i))!=0)vals.Add(0x78+i);
    Check(FantasiaBridgeInput.Decode(Down,false)==mask,"modified F9-F12 "+mask);
}
vals.Clear();vals.Add(0x78);Check(FantasiaBridgeInput.Decode(Down,false)==0,"bare F9 not used");
vals.UnionWith([0x11,0x12]);Check(FantasiaBridgeInput.Decode(Down,false)==0,"missing shift");
var gate=new FantasiaBridgeGate();
Check(gate.Filter(3)==0,"held at focus");
Check(gate.Filter(0)==0,"arm only on neutral");
Check(gate.Filter(3)==3,"independent simultaneous press");
Check(gate.Filter(0)==0,"release");
gate.Reset();Check(gate.Filter(1)==0,"focus loss does not rearm held key");
Check(gate.Filter(0)==0&&gate.Filter(1)==1,"release then new input");
var greet=new FantasiaGreetingWait(true,3);
Check(!greet.Ready(0,true,new(0,0,0)),"cutscene starts");
Check(!greet.Ready(30000,true,new(30,0,0)),"cutscene movement ignored");
Check(!greet.Ready(31000,false,new(30,0,0)),"first playable sample");
Check(!greet.Ready(40000,false,new(30.1f,0,0)),"standing still");
Check(!greet.Ready(41000,false,new(31,0,0)),"first move starts delay");
Check(!greet.Ready(43999,false,new(31,0,0)),"delay not elapsed");
Check(greet.Ready(44000,false,new(31,0,0)),"greeting ready");
var interrupted=new FantasiaGreetingWait(true,2);
Check(!interrupted.Ready(0,false,default)&&!interrupted.Ready(100,false,new(2,0,0)),"first move");
Check(!interrupted.Ready(3000,true,new(4,0,0)),"new cutscene cancels delay");
Check(!interrupted.Ready(4000,false,new(4,0,0))&&!interrupted.Ready(5000,false,new(4,0,0)),"must move again");
Check(!interrupted.Ready(6000,false,new(5,0,0))&&interrupted.Ready(8000,false,new(5,0,0)),"new delay");
var end=new FantasiaGreetingWait(false,2);
Check(!end.Ready(0,true,default)&&!end.Ready(10000,false,default)&&end.Ready(12000,false,default),"end waits for cutscene, not movement");
Console.WriteLine($"Fantasia smoke: {passed} passed.");
