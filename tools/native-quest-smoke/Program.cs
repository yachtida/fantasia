using Fantasia;
int n=0;void C(bool yes){n++;if(!yes)throw new Exception("Native quest check "+n);}
C(NativeQuestModel.PageCount(0)==1);C(NativeQuestModel.PageCount(3)==1);C(NativeQuestModel.PageCount(4)==2);C(NativeQuestModel.PageCount(30)==10);
C(NativeQuestModel.ClampPage(-1,6)==0);C(NativeQuestModel.ClampPage(8,4)==1);C(NativeQuestModel.ClampPage(5,0)==0);
var row=new NativeQuestCard(67355,2,"クエスト","説明","次","座標",true,false);
C(NativeQuestModel.SameStage(row,67355,2,true));C(!NativeQuestModel.SameStage(row,67355,3,true));C(!NativeQuestModel.SameStage(row,67356,2,true));C(!NativeQuestModel.SameStage(row,67355,2,false));
C(NativeQuestModel.Compact("あいうえお",4)=="あいう…");C(NativeQuestModel.Compact("a\nb",20)=="a b");C(NativeQuestModel.Compact("a🙂bc",3)=="a…");
C(NativeQuestModel.SameCurrent(400,400,10,10,false));C(!NativeQuestModel.SameCurrent(400,401,10,10,false));C(!NativeQuestModel.SameCurrent(400,400,10,11,false));C(!NativeQuestModel.SameCurrent(400,400,10,10,true));
var buttons=NativeQuestModel.QuestButtons(true,true,true,true);
C(buttons.Count==4&&buttons[0].Label=="追跡解除"&&buttons.Any(x=>x.Action==NativeNavAction.Start));
buttons=NativeQuestModel.QuestButtons(false,false,false,false);
C(buttons.Count==2&&buttons.All(x=>!x.Enabled)&&buttons.All(x=>x.Action!=NativeNavAction.Track));
Console.WriteLine($"PASS {n}/{n} native quest pagination and stale-action checks");
