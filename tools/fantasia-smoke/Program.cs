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
Console.WriteLine($"Fantasia smoke: {passed} passed.");
