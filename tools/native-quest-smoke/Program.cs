using Fantasia;
int n=0;void C(bool yes){n++;if(!yes)throw new Exception("Native quest check "+n);}
C(NativeQuestModel.PageCount(0)==1);C(NativeQuestModel.PageCount(3)==1);C(NativeQuestModel.PageCount(4)==2);C(NativeQuestModel.PageCount(30)==10);
C(NativeQuestModel.ClampPage(-1,6)==0);C(NativeQuestModel.ClampPage(8,4)==1);C(NativeQuestModel.ClampPage(5,0)==0);
var row=new NativeQuestCard(67355,2,"クエスト","説明","次","座標",true,false);
C(NativeQuestModel.SameStage(row,67355,2,true));C(!NativeQuestModel.SameStage(row,67355,3,true));C(!NativeQuestModel.SameStage(row,67356,2,true));C(!NativeQuestModel.SameStage(row,67355,2,false));
C(NativeQuestModel.Compact("あいうえお",4)=="あいう…");C(NativeQuestModel.Compact("a\nb",20)=="a b");C(NativeQuestModel.Compact("a🙂bc",3)=="a…");
Console.WriteLine($"PASS {n}/{n} native quest pagination and stale-action checks");
