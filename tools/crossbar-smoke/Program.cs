using Fantasia;
using System.Numerics;
int n=0;
void C(bool check){n++;if(!check)throw new Exception($"Crossbar check {n} failed");}
List<CrossbarBindingCandidate> binds=[];
for(int l=0;l<3;l++)for(int k=0;k<8;k++)binds.Add(new(2+l,k,FantasiaCrossbarModel.Modifiers[l],49+k));
var resolved=FantasiaCrossbarModel.Resolve(binds);
C(resolved.Length==24);
for(int i=0;i<resolved.Length;i++)C(resolved[i].Found&&resolved[i].Bar==2+i/8&&resolved[i].Slot==i%8);
// Secondary keybind and different hotbar layout are detected by matching key, not slot number.
resolved=FantasiaCrossbarModel.Resolve([new(8,11,2,49),new(8,11,2,49),new(5,9,4,56),new(0,6,1,52)]);
C(resolved[0]==new CrossbarBinding(8,11,1));C(resolved[15]==new CrossbarBinding(5,9,1));C(resolved[19]==new CrossbarBinding(0,6,1));
C(resolved[1].Matches==0);
resolved=FantasiaCrossbarModel.Resolve([new(0,0,2,49),new(1,0,2,49),new(2,0,3,50),new(10,0,4,49),new(5,12,1,49),new(2,1,4,57)]);
C(resolved[0].Ambiguous&&!resolved[0].Found);C(resolved.Skip(1).All(x=>x.Matches==0));
var cells=FantasiaCrossbarModel.Cells(32);
C(cells.Select(c=>c.Number).SequenceEqual(Enumerable.Range(1,8)));
C(cells[0].Label=="A"&&cells[0].Position.Y>cells[1].Position.Y);
C(cells[2].Label=="X"&&cells[2].Position.X<cells[1].Position.X);
C(cells[3].Label=="Y"&&cells[3].Position.Y==0);
C(cells[4].Label=="↑"&&cells[4].Position.Y==0);
C(cells[5].Label=="↓"&&cells[5].Position.Y>cells[4].Position.Y);
C(cells[6].Position.X<cells[7].Position.X&&cells[7].Position.X<cells[2].Position.X);
for(int i=0;i<8;i++)for(int j=i+1;j<8;j++)
{
    var d=cells[i].Position-cells[j].Position;
    C(Math.Abs(d.X)>=32||Math.Abs(d.Y)>=32); // icons never overlap
}
var landscape=FantasiaCrossbarModel.WindowSize(32,false);
var vertical=FantasiaCrossbarModel.WindowSize(32,true);
C(landscape.X>landscape.Y&&vertical.Y>vertical.X);
C(FantasiaCrossbarModel.WindowSize(FantasiaCrossbarModel.FitIcon(56,new(800,480),false),false).X<=784);
C(FantasiaCrossbarModel.WindowSize(FantasiaCrossbarModel.FitIcon(56,new(800,480),true),true).Y<=464);
C(FantasiaCrossbarModel.Recast(50,10,2,1)==(.5f,10,1));
C(FantasiaCrossbarModel.Recast(-1,-1,1,0)==(0f,0,-1));
C(FantasiaCrossbarModel.Recast(200,1000,3,99)==(1f,999,3));
Console.WriteLine($"PASS {n}/{n} extra crossbar keybind mapping, geometry and cooldown checks");
