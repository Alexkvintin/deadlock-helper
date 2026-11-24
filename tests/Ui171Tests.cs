using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web;
using DeadlockOverlay;

static class Ui171Tests {
 static int checks;
 static readonly CancellationToken None=CancellationToken.None;
 static void Check(bool condition,string name){if(!condition)throw new Exception(name);checks++;}
 static object Read(string path){return ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path));}
 static Dictionary<string,object> Person(long id,string name){
  return new Dictionary<string,object>{{"account_id",id},{"personaname",name}};
 }
 static void Search(){
  var values=new[]{"Окультун","окультун","Гравес","Їжак","Misa","misa","玩家","한글","L'étoile","Player_123",
   "Player#123","♡misa♡","猫🐈","Mіsa","Player two","Cafe\u0301","name/with/slashes"};
  foreach(string name in values){
   var query=SteamQuery.Parse(name);
   Check(query!=null&&query.Nick==name,"original query retained: "+name);
   var service=new PlayerSearchService((path,token)=>{
    var parameters=HttpUtility.ParseQueryString(path.Substring(path.IndexOf('?')));
    Check(parameters["search_query"]==name.Normalize(),"UTF-8 query round trip: "+name);
    return new object[]{Person(3,"fuzzy"),Person(1,name),Person(2,name),Person(2,name)};
   });
   var result=service.Search(query,true,None);
   Check(result.Select(r=>r.Account).SequenceEqual(new long[]{1,2,3})&&result[0].Name==name,
    "exact names lead, original spelling and distinct account IDs are preserved");
  }
  int calls=0;
  var noActive=new PlayerSearchService((path,token)=>{
   calls++;
   return path.Contains("last_30d=5")?new object[0]:new object[]{Person(10,"Окультун")};
  });
  Check(noActive.Search(SteamQuery.Parse("Окультун"),false,None).Single().Account==10&&calls==2,"active search retries all profiles after confirmed empty");
  Check(noActive.Search(SteamQuery.Parse("окультун"),false,None).Length==1&&calls==2,"case-insensitive cached nickname");
  var rate=new PlayerSearchService((path,token)=>{throw new ArchiveTransport.CooldownException();});
  try{rate.Search(SteamQuery.Parse("猫🐈"),false,None);Check(false,"rate limit treated as no matches");}
  catch(ArchiveTransport.CooldownException){checks++;}
  var cancelled=new CancellationToken(true);
  try{noActive.Search(SteamQuery.Parse("Окультун"),false,cancelled);Check(false,"cancel must precede cached results");}catch(OperationCanceledException){checks++;}
  Check(SteamQuery.Parse("211377163").Account==211377163&&SteamQuery.Parse("76561198171642891").Account==211377163&&
   SteamQuery.Parse("steamcommunity.com/profiles/76561198171642891").Account==211377163&&
   SteamQuery.Parse("https://steamcommunity.com/id/misa/").Vanity=="misa","public identifier formats");
  Check(SteamQuery.DisplayName(new string('x',95)+"🐈z").EndsWith("🐈"),"truncated display keeps a surrogate pair");
 }
 static void Analytics(string folder,string availableCache){
  var account=SteamPerson.Parse(((object[])Read(Path.Combine(folder,"misa.json"))).Single());
  Check(account.Name=="misa","Steam name matches numeric public identity");
  var history=ScoutService.MergeHistory(null,ScoutService.ReadHistory((object[])Read(Path.Combine(folder,"misa-history.json")),account.Account));
  var all=HeroAnalytics.Sample(history,limit:int.MaxValue);
  Check(all.Length==all.Select(m=>m.Id).Distinct().Count()&&all.Length>400,"full distinct normal-format public history");
  var allMain=ProfileHero.Leading(all);
  var independent=all.GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).First();
  Check(allMain.Id==independent.Key&&allMain.Games==independent.Count()&&allMain.Main,"historical MAIN comes from all validated headers");
  var aggregate=((object[])Read(Path.Combine(folder,"misa-heroes.json"))).Select(Json.Obj).Where(d=>Json.Number(d,"account_id")==account.Account)
   .OrderByDescending(d=>Json.Number(d,"matches_played")).First();
  Check(allMain.Id==Json.Number(aggregate,"hero_id")&&allMain.Games==Json.Number(aggregate,"matches_played")&&allMain.Wins==Json.Number(aggregate,"wins"),"independent hero aggregate confirms MAIN");
  var recent=ProfileHero.Leading(all.Take(30).ToArray());
  Check(recent.Id!=allMain.Id,"recent and historical leaders differ for this stored case");
  var calendar=RankedSeasons.Parse(Read(Path.Combine(folder,"seasons.json")));
  Check(calendar.Length>=2,"public ranked calendar parsed");
  long boundary=calendar[1].Start;
  var current=RankedSeasons.Choose(calendar,RankedSeasons.Current,boundary);
  var previous=RankedSeasons.Choose(calendar,RankedSeasons.Previous,boundary);
  Check(current!=null&&previous!=null&&!previous.Includes(boundary)&&current.Includes(boundary)&&!current.Includes(current.End),"season bounds are half-open");
  var ranked=all.Where(m=>RankedSeasons.Allows(m,RankedSeasons.Current,current)).ToArray();
  Check(ranked.Length>30&&ranked.All(m=>m.Mode==4&&current.Includes(m.Start)),"real current ranked sample exceeds 30");
  Check(all.Where(m=>RankedSeasons.Allows(m,RankedSeasons.Previous,previous)).All(m=>m.Mode==4&&m.Start<boundary)&&
    all.Where(m=>RankedSeasons.Allows(m,RankedSeasons.Unranked,null)).All(m=>m.Mode==1),"season and unranked remain separate");
  Check(!RankedSeasons.Allows(ranked[0],RankedSeasons.Current,null),"unknown current dates cannot widen the filter");
  var metadata=new Dictionary<long,ScoutMatchDetail>();
  foreach(var file in Directory.EnumerateFiles(Path.Combine(folder,"metadata"),"*.json")){
   long match=long.Parse(Path.GetFileNameWithoutExtension(file),CultureInfo.InvariantCulture);
   metadata[match]=ScoutMatchDetail.Parse(Read(file),match,account.Account);
  }
  if(Directory.Exists(availableCache))foreach(var m in ranked.Concat(all.Where(m=>m.Hero==allMain.Id).Take(50))){
   string file=Path.Combine(availableCache,account.Account+"-"+m.Id+".json");
   if(!metadata.ContainsKey(m.Id)&&File.Exists(file)){
    var detail=ArchiveTransport.Read<ScoutMatchDetail>(file,524288);
    if(detail!=null&&detail.Account==account.Account&&detail.Match==m.Id&&detail.Hero==m.Hero)metadata[m.Id]=detail;
   }
  }
  Func<long,ScoutMatchDetail> get=id=>metadata.ContainsKey(id)?metadata[id]:null;
  int verified;
  var outcomes=ranked.Where(m=>m.Won.HasValue).ToArray();
  var matchups=HeroAnalytics.Against(outcomes.Concat(outcomes),get,out verified);
  Check(verified>=8&&verified<=outcomes.Length&&matchups.All(r=>r.Wins+r.Losses==r.Matches&&r.Matches<=verified),"real duplicate match IDs never inflate matchup totals");
  var mainGames=all.Where(m=>m.Hero==allMain.Id).ToArray();
  foreach(int size in new[]{50,10}){
   var sample=mainGames.Take(size).ToArray();var groups=ProfileInsights.Laning(sample,get);
   Check(sample.Length==size&&groups.Sum(g=>g.Games)==size&&groups.Count(g=>g.Mode==4)<=1,"50/10 distinct headers and separate ranked/unranked groups");
   foreach(var group in groups){
    var same=sample.Where(m=>m.Mode==group.Mode).ToArray();
    foreach(var point in group.Points){
     var souls=same.Select(m=>get(m.Id)).Where(d=>d!=null).SelectMany(d=>d.Timeline)
      .Where(s=>s.Second==point.Second&&s.Souls.HasValue).Select(s=>(double)s.Souls.Value).ToArray();
     Check(point.Metrics[0].Count==souls.Length&&point.Metrics[0].Value==(souls.Length==0?(double?)null:souls.Average()),"souls from exact timestamps only");
    }
    Console.WriteLine("Lane {0}: {1}, reviewed {2}/{3}. Souls checkpoints {4}",size,group.Mode,group.Recorded,group.Games,
     string.Join(", ",group.Points.Select(p=>p.Second+"s="+p.Metrics[0].Count)));
   }
  }
  var combat=ProfileInsights.Encounters(metadata.Values.ToArray(),"kill");
  Check(combat.Length>0&&combat.Sum(x=>x.Count)==combat[0].Total&&combat.All(e=>e.Hero!=0),"confirmed enemy death events attribute real kills");
  var first=metadata.Values.First(d=>d.Available&&d.Purchases.Length>0);
  var purchases=ProfileInsights.Items(new[]{first},_=>true);
  Check(purchases.All(i=>i.Games==1&&i.Total==1)&&purchases.Length==first.Purchases.Select(x=>x.Item).Distinct().Count(),"one first acquisition per item per match");
  Console.WriteLine("Public history {0} matches. Historical hero {1}: {2} games and {3} wins. Recent leader {4}: {5}. Current ranked matchup scope {6}, verified {7}.",
   all.Length,LocalSnapshot.HeroName(allMain.Id),allMain.Games,allMain.Wins,LocalSnapshot.HeroName(recent.Id),recent.Games,outcomes.Length,verified);
 }
 static void Main(string[] args){
  Search();Analytics(args[0],args[1]);
  Console.WriteLine("1.7.1 checks passed: "+checks);
 }
}
