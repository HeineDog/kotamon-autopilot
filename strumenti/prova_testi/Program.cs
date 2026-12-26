using RaccoltaAutomatica;
Console.OutputEncoding=System.Text.Encoding.UTF8; int bad=0;
foreach(var l in Testi.Languages) if(Testi.Count(l)!=Testi.KeyCount){bad++;Console.WriteLine($"{l}: {Testi.Count(l)} instead of {Testi.KeyCount}");}
var f=typeof(Testi).GetField("Keys",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static); var keys=((string)f.GetRawConstantValue()).Split('|');
var it=new System.Text.RegularExpressions.Regex("[0-9]+");
foreach(var l in Testi.Languages){ Testi.Use(l); foreach(var k in keys){ var s=k.Replace("#","1234"); var r=Testi.Tr(s); if(r==s&&!(k.StartsWith("carta")&&l is "es" or "pt" or "pt-br")){bad++;Console.WriteLine($"{l}: untranslated '{s}'");} if(r.Contains('#')){bad++;Console.WriteLine($"{l}: # left '{r}'");} if(k.Count(x=>x=='#')!=it.Matches(r).Where(m=>m.Value=="1234").Count()){bad++;Console.WriteLine($"{l}: numbers '{s}' -> '{r}'");} } }
foreach(var l in new[]{"it","en","de","ja"}){ Testi.Use(l); Console.WriteLine("== "+l); foreach(var s in new[]{"PILOTA AUTOMATICO  -  F8 ferma","Pezzi 120   Sacchi 3   Birre 2","Carte 5   Rari 1   Cumuli 2","Carte finite 7","SOTTO I 1000 NEI CUMULI: 3","Latta  412/1000  (qui 18)","FINITO: nessun altra carta potenziabile","da pulire 12, pezzi 4","carta 31 -> Good","F8   Pilota automatico","chiudi prima l album"}) Console.WriteLine("   "+Testi.Tr(s)); }
foreach(var (a,z) in new[]{("it","Italian"),("en-US","English"),("pt-BR","Portuguese (Brazil)"),("pt-PT","Portuguese"),("zh-CN","Chinese (Simplified)"),("nb","Norwegian"),("","Italian"),("","Korean"),("xx","Klingon"),("es-ES","Spanish"),("","Simplified Chinese")}) Console.Write($"{a}/{z}={Testi.Pick(a,z)}  ");
Console.WriteLine($"\nproblems: {bad}");
return bad == 0 ? 0 : 1;
