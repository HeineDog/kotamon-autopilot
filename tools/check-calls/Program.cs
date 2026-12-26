using Mono.Cecil; using Mono.Cecil.Cil;
var res=new DefaultAssemblyResolver(); res.AddSearchDirectory(args[1]); res.AddSearchDirectory(args[2]);
var m=ModuleDefinition.ReadModule(args[0],new ReaderParameters{AssemblyResolver=res});
var seen=new HashSet<string>(); int ok=0,bad=0,unk=0;
bool Broken(MethodDefinition d)=>d.HasBody&&d.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldstr&&(string)i.Operand=="Method unstripping failed");
foreach(var t in m.GetTypes()) foreach(var me in t.Methods.Where(x=>x.HasBody)) foreach(var i in me.Body.Instructions) if(i.Operand is MethodReference r){
 if(!seen.Add(r.FullName)) continue; MethodDefinition d=null; try{d=r.Resolve();}catch{} if(d==null){unk++;continue;}
 var stack=new Stack<(MethodDefinition,string)>(); stack.Push((d,d.DeclaringType.Name+"."+d.Name)); var vis=new HashSet<string>(); bool b=false;
 while(stack.Count>0){ var (x,p)=stack.Pop(); if(!vis.Add(x.FullName)||vis.Count>60) continue; if(Broken(x)){b=true;Console.WriteLine($"MISSING in {me.Name}: {r.FullName}   via {p}");break;}
  if(!x.HasBody||!(x.DeclaringType.Namespace??"").StartsWith("UnityEngine")) continue;
  foreach(var j in x.Body.Instructions) if(j.Operand is MethodReference q&&(q.DeclaringType.Namespace??"").StartsWith("UnityEngine")){ MethodDefinition e=null; try{e=q.Resolve();}catch{} if(e!=null) stack.Push((e,p+" > "+e.Name)); } }
 if(b)bad++; else ok++; }
Console.WriteLine($"checked {ok+bad}, missing {bad}, unresolved {unk}");
