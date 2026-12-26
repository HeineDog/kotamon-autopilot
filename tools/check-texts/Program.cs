using KotamonAutopilot;
Console.OutputEncoding=System.Text.Encoding.UTF8; int bad=0;
foreach(var l in Texts.Languages) if(Texts.Count(l)!=Texts.KeyCount){bad++;Console.WriteLine($"{l}: {Texts.Count(l)} instead of {Texts.KeyCount}");}
var f=typeof(Texts).GetField("Keys",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static); var keys=((string)f.GetRawConstantValue()).Split('|');
var it=new System.Text.RegularExpressions.Regex("[0-9]+");
foreach(var l in Texts.Languages){ Texts.Use(l); foreach(var k in keys){ var s=k.Replace("#","1234"); var r=Texts.Tr(s); if(r==s&&!(k is "Autopilot" or "AUTOPILOT" or "Rares")){bad++;Console.WriteLine($"{l}: untranslated '{s}'");} if(r.Contains('#')){bad++;Console.WriteLine($"{l}: # left '{r}'");} if(k.Count(x=>x=='#')!=it.Matches(r).Where(m=>m.Value=="1234").Count()){bad++;Console.WriteLine($"{l}: numbers '{s}' -> '{r}'");} } }
foreach(var l in new[]{"it","en","de","ja"}){ Texts.Use(l); Console.WriteLine("== "+l); foreach(var s in new[]{"AUTOPILOT  -  F8 to stop","Items 120   Bags 3   Beers 2","Cards 5   Rares 1   Piles 2","Cards done 7","UNDER 1000 IN THE PILES: 3","Can  412/1000  (18 here)","DONE: no more cards to upgrade","to clean 12, parts 4","card 31 -> Good","F8   Autopilot","close the album first"}) Console.WriteLine("   "+Texts.Tr(s)); }
foreach(var (a,z) in new[]{("it","Italian"),("en-US","English"),("pt-BR","Portuguese (Brazil)"),("pt-PT","Portuguese"),("zh-CN","Chinese (Simplified)"),("nb","Norwegian"),("","Italian"),("","Korean"),("xx","Klingon"),("es-ES","Spanish"),("","Simplified Chinese")}) Console.Write($"{a}/{z}={Texts.Pick(a,z)}  ");
Console.WriteLine($"\nproblems: {bad}");
return bad == 0 ? 0 : 1;
