using Fantasia;
int n=0;
void Check(bool v){n++;if(!v)throw new Exception($"Check {n} failed");}
GearSetItem[] items=[new(1,3,210,"Orison Hood"),new(2,4,210,"Orison Robe"),new(3,5,210,"Orison Fingerless Gloves"),new(4,7,210,"Orison Skirt"),new(5,8,210,"Orison Thighboots"),new(6,4,270,"Orison Robe"),new(7,4,210,"Other Robe"),new(8,1,210,"Orison Cane")];
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 210)",items).SequenceEqual([1u,2u,3u,4u,5u]));
Check(FantasiaGearLogic.ResolveAttire("Other Attire Coffer (IL 210)",items).Length==0);
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 200)",items).Length==0);
Check(FantasiaGearLogic.ResolveAttire("Orison Weapon Coffer (IL 210)",items).Length==0);
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 210)",items.Where(a=>a.Id!=5)).Length==0);
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 210)",items.Append(new(9,3,210,"Orison Crown"))).Length==0);
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 210)",items.Append(items[0])).Length==5);
Check(FantasiaGearLogic.PrerequisitesMet([],1));
Check(FantasiaGearLogic.PrerequisitesMet([true,true],1));
Check(!FantasiaGearLogic.PrerequisitesMet([true,false],1));
Check(FantasiaGearLogic.PrerequisitesMet([true,false],2));
Check(!FantasiaGearLogic.PrerequisitesMet([false,false],2));
Check(FantasiaGearLogic.Better(210,130));
Check(!FantasiaGearLogic.Better(130,130));
Check(!FantasiaGearLogic.Better(200,130,210));
Check(!FantasiaGearLogic.Better(210,130,210));
Check(FantasiaGearLogic.Better(270,130,210));
Check(FantasiaGearLogic.ResolveAttire("Orison Armor Coffer (IL 210)",items).Length==5);
Check(FantasiaGearLogic.ResolveAttire("Orison Garb Coffer (IL 210)",items).Length==5);
Check(FantasiaGearLogic.ResolveAttire("Orison Attire Coffer (IL 210)",items.Select(x=>x with {Name="Antiquated "+x.Name})).Length==5);
Check(FantasiaGearLogic.CofferIl("Example Weapon Coffer (IL 270)")==270);
Check(FantasiaGearLogic.CofferIl("Example Coffer")==null);
// Heavensward accessories may be wearable by all jobs; suitability uses the actual main stat.
Check(!FantasiaGearLogic.SuitableStats(4,5,60,11,35,0,28,0,0)); // Fending bracelet on WHM
Check(!FantasiaGearLogic.SuitableStats(4,5,54,11,0,0,20,25,0)); // Casting bracelet on WHM
Check(FantasiaGearLogic.SuitableStats(4,5,60,11,0,0,28,0,35)); // Healing bracelet on WHM
Check(FantasiaGearLogic.SuitableStats(4,5,25,4,0,0,6,7,7)); // Shared INT/MND robe
Check(!FantasiaGearLogic.SuitableStats(4,5,60,10,0,0,35,0,0)); // Vitality-only accessory
Check(FantasiaGearLogic.SuitableStats(1,1,60,11,0,0,35,0,0)); // Legacy tank vitality
Check(!FantasiaGearLogic.SuitableStats(1,1,60,11,0,0,35,0,30));
Check(FantasiaGearLogic.SuitableStats(4,5,10,4,0,0,0,0,0));
Check(FantasiaGearLogic.SuitableStats(3,4,80,1,0,0,0,0,0)); // Limited-job statless weapon
Check(FantasiaGearLogic.SuitableStats(0,0,90,11,0,0,0,0,0)); // DoH/DoL
Check(FantasiaGearLogic.OffhandCompatible(1));
Check(!FantasiaGearLogic.OffhandCompatible(13));
Check(!FantasiaGearLogic.OffhandCompatible(14));
Check(!FantasiaGearLogic.OffhandCompatible(0));
Check(!FantasiaGearLogic.PreservesRolePower(11,0,35,0,0));
Check(FantasiaGearLogic.PreservesRolePower(11,40,35,0,0));
Check(!FantasiaGearLogic.PreservesRolePower(1,55,50,42,45));
Check(FantasiaGearLogic.PreservesRolePower(1,49,50,46,45));
Console.WriteLine($"PASS {n}/{n} free gear recommendation checks");
