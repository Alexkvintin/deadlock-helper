using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using DeadlockOverlay;

static class Ui16Tests {
 static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
 static int checks;
 static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);checks++;}
 static T Field<T>(object view,string key){return (T)view.GetType().GetField(key,Flags).GetValue(view);}
 static void Set(object view,string key,object value){view.GetType().GetField(key,Flags).SetValue(view,value);}
 static void Call(object view,string method,params object[] args){view.GetType().GetMethod(method,Flags).Invoke(view,args);}
 static Dictionary<string,object> D(params object[] pairs){
  var result=new Dictionary<string,object>();for(int i=0;i<pairs.Length;i+=2)result[(string)pairs[i]]=pairs[i+1];return result;
 }
 static ScoutMatch[] History(int[] ids,int mode=4){
  return ids.Select((id,i)=>new ScoutMatch{Id=207000-i,Start=1700000000L-i*1800,Hero=id,Mode=mode,GameMode=1,Outcome=i%3==0?2:1,
   Duration=1600+i*10,Kills=i%15+1,Deaths=i%8,Assists=i%11,Souls=17000+i*731,Badge=51+(i%5)}).ToArray();
 }
 static void Heroes(){
  var weak=History(Enumerable.Repeat(15,9).Concat(Enumerable.Repeat(2,8)).Concat(Enumerable.Repeat(3,7)).Concat(Enumerable.Repeat(4,6)).ToArray());
  var pref=HeroPreference.Measure(weak,30);
  Check(pref.MostPlayed.SequenceEqual(new[]{15})&&pref.MostGames==9&&pref.Sample==30&&pref.Main==0,"9/30 most played only");
  var strong=History(Enumerable.Repeat(15,17).Concat(new[]{2,3,4}).ToArray());
  var profile=new ScoutProfile{Loaded=true,History=strong};
  pref=HeroPreference.Measure(strong,20);
  Check(pref.Main==15&&pref.MainGames==17&&pref.MainSample==20,"17/20 qualifies without conflating most-played");
  Check(PlayerInsightEngine.Analyze(profile,15,new ScoutOptions()).Any(i=>i.Key=="main")&&
   !PlayerInsightEngine.Analyze(profile,2,new ScoutOptions()).Any(i=>i.Key=="main"),"live hero mismatch removes badge");
  Check(ScoutStatistics.MostPlayedHero(profile)==15,"swap preserves history");
  var tied=HeroPreference.Measure(History(Enumerable.Repeat(2,10).Concat(Enumerable.Repeat(15,10)).ToArray()),20);
  Check(tied.MostPlayed.SequenceEqual(new[]{2,15})&&tied.Main==0,"equal heroes do not get an arbitrary MAIN");
  var partial=HeroPreference.Measure(History(Enumerable.Repeat(15,15).Concat(new[]{99999,0,1,2,3}).ToArray()),20);
  Check(partial.Sample==20&&partial.KnownHeroes==18&&partial.Main==0,"unknown IDs are counted as incomplete sample");
  var split=History(Enumerable.Repeat(2,20).ToArray()).Concat(History(Enumerable.Repeat(15,20).ToArray(),1)).ToArray();
  Check(HeroPreference.Measure(split,20,4).Main==2&&HeroPreference.Measure(split,20,1).Main==15,"mode-specific preference differs");
  Check(HeroCatalog.Name(2)=="Seven"&&HeroCatalog.Name(17)=="Grey Talon"&&HeroCatalog.Known(87),"catalog maps keyed playable names");
  Check(HeroCatalog.ParseId(4294967311L)==0&&!HeroCatalog.Known(99999)&&HeroCatalog.Art(99999)=="","oversized or missing ID gets no foreign art");
  var fixture=HeroCatalog.Parse(new[]{D("id",100,"name","Old name","art","https://assets-bucket.deadlock-api.com/assets-api-res/images/heroes/example_card.png"),
   D("id",4,"name","Renamed hero","art","https://invalid.example/hero.png"),D("id",9,"name","Dup A"),D("id",9,"name","Dup B")});
  Check(fixture[4].Name=="Renamed hero"&&fixture[4].Art.Length==0&&fixture[100].Art.Length>0&&!fixture.ContainsKey(9),"arbitrary ordering, rename, duplicate ID and asset host");
 }
 static void Playstyle(object raw){
  var info=Json.Obj(Json.Get(Json.Obj(raw),"match_info"));
  long id=Json.Number(info,"match_id").Value;
  var summary=ArchiveMatch.FromPublic(id,raw);
  Check(summary.FullRoster&&summary.KnownTotals==12,"real ranked fixture has complete totals");
  foreach(var player in summary.Summary.Players.Take(3)){
   var d=ScoutMatchDetail.Parse(raw,id,player.AccountId);
   var game=new ScoutMatch{Id=id,Hero=player.Hero,Mode=4,GameMode=1,Outcome=1,Duration=d.Seconds,
    Start=summary.Start,Kills=(int?)player.Kills,Assists=(int?)player.Assists,Deaths=(int?)player.Deaths,Souls=player.Souls};
   var style=PlayerPlaystyle.Measure(new[]{game},game.Hero,4,_=>d);
   Check(style.Matches==1&&style.Metrics[0].Value==d.Damage*60d/d.Seconds&&style.Metrics[1].Value==game.Souls*60d/d.Seconds,
    "real combat and economy use recorded denominators");
   Check(style.Metrics[2].Value==d.Objectives*60d/d.Seconds&&style.Metrics[3].Value==d.TeamHealing*60d/d.Seconds&&
    style.Metrics[4].Value==game.Deaths*600d/d.Seconds&&style.Description().Contains("Preliminary"),"objective, ally healing and survival use separate measured fields");
   var other=PlayerPlaystyle.Measure(new[]{game},99999,4,_=>d);
   Check(other.Matches==0&&other.Metrics.All(m=>!m.Value.HasValue),"hero scope never borrows another hero's data");
   var timing=d.Timeline.SingleOrDefault(p=>p.Second==600);
   Check(style.Metrics[5].Value==(timing==null?null:(double?)timing.Souls),"tempo requires an exact measured sample");
   var mismatch=PlayerPlaystyle.Measure(new[]{game},game.Hero,4,_=>new ScoutMatchDetail{Match=id+1,Hero=game.Hero,Available=true,Damage=100,Seconds=d.Seconds});
   Check(mismatch.Metrics[0].Count==0&&mismatch.Metrics[4].Value.HasValue,"partial and unrelated metadata do not override known history");
   Console.WriteLine("Real sample {0}: {1}; {2}; {3}.",
    player.HeroName,string.Join(", ",style.Metrics.Take(2).Select(m=>ScoutProfileData.N(m.Value)+" "+m.Unit)),
    string.Join(", ",style.Metrics.Skip(2).Take(2).Select(m=>ScoutProfileData.N(m.Value)+" "+m.Unit)),ScoutProfileData.N(style.Metrics[4].Value)+" "+style.Metrics[4].Unit);
  }
 }
 static void Render(Control view,string path=null){
  view.CreateControl();view.PerformLayout();
  using(var image=new Bitmap(view.Width,view.Height)){
   view.DrawToBitmap(image,new Rectangle(Point.Empty,view.Size));
   if(path!=null)image.Save(path);
   int light=0,samples=0;
   for(int y=3;y<image.Height;y+=17)for(int x=3;x<image.Width;x+=17){
    var c=image.GetPixel(x,y);if(c.R>238&&c.G>238&&c.B>238)light++;samples++;
   }
   Check(samples>0&&light<samples/30,"no white native surfaces in rendered viewport");
  }
 }
 static void Visuals(string output,object raw){
  long id=Json.Number(Json.Obj(Json.Get(Json.Obj(raw),"match_info")),"match_id").Value;
  var snapshot=ArchiveMatch.FromPublic(id,raw);
  var state=new Settings{Scout=new ScoutOptions{AutoOpen=false,Network=false}};state.Validate();
  using(var scout=new ScoutView{Options=state.Scout})using(var service=new ScoutService(Path.Combine(output,"scout"))){
   scout.Service=service;
   var people=Field<Dictionary<long,ScoutProfile>>(service,"profiles");
   scout.Rows=snapshot.Summary.Players.Select((p,i)=>new ScoutRow{Account=p.AccountId,Name=i==0?new string('W',72):"Player "+(i+1),Hero=p.Hero,Team=p.Team,Slot=p.Slot}).ToArray();
   var sample=History(Enumerable.Repeat(scout.Rows[0].Hero,17).Concat(new[]{2,3,4}).ToArray());
   people[scout.Rows[0].Account]=new ScoutProfile{Account=scout.Rows[0].Account,Loaded=true,Fetched=DateTime.UtcNow,Badge=51,History=sample};
   scout.Size=new Size(1140,810);Render(scout,Path.Combine(output,"scout-en.png"));
   scout.OpenProfile(scout.Rows[0]);Render(scout,Path.Combine(output,"profile-long-name.png"));
   scout.Rows[0].Name="Ranked profile";
   Render(scout,Path.Combine(output,"profile-en.png"));
   var filter=new ScoutHistoryFilter{Outcome=1};Set(scout,"advancedFilter",filter);
   foreach(var size in new[]{new Size(1280,720),new Size(1920,1080),new Size(2560,1440)})foreach(int dpi in new[]{96,120,144,168,192}){
    scout.Size=new Size(size.Width-(int)(170*dpi/96f),size.Height-70);
    scout.SetReviewDpi(dpi);
    foreach(int tab in new[]{0,1,2,3}){Set(scout,"profileTab",tab);Render(scout);}
   }
   Check(ReferenceEquals(Field<ScoutHistoryFilter>(scout,"advancedFilter"),filter),"tab draws preserve filters");
   L.Language="ru";scout.SetReviewDpi(96);scout.Size=new Size(1150,850);
   var player=snapshot.Summary.Players[0];var d=ScoutMatchDetail.Parse(raw,id,player.AccountId);
   var record=new ScoutMatch{Id=id,Hero=player.Hero,Mode=4,GameMode=1,Outcome=1,Duration=d.Seconds,
    Start=snapshot.Start,Kills=(int?)player.Kills,Assists=(int?)player.Assists,Deaths=(int?)player.Deaths,Souls=player.Souls,Badge=player.RankBadge};
   people[player.AccountId]=new ScoutProfile{Account=player.AccountId,Loaded=true,Fetched=DateTime.UtcNow,History=new[]{record},Badge=player.RankBadge??0};
   scout.OpenProfile(scout.Rows[0]);
   var metadata=Field<ScoutDetailService>(scout,"details");
   Field<Dictionary<string,ScoutMatchDetail>>(metadata,"matches")[player.AccountId+"-"+id]=d;
   Set(scout,"profileTab",2);Render(scout,Path.Combine(output,"playstyle-ru.png"));L.Language="en";
  }
  using(var workspace=new ArchiveWorkspace(new MatchArchive(output),new PlayerSearchService(),null,()=>false,null,null)){
   workspace.Size=new Size(1130,705);workspace.Dock=DockStyle.None;
   workspace.Select(9);
   Set(workspace,"candidates",Enumerable.Range(1,20).Select(i=>new SteamPerson{Account=i,Name=i==2?new string('M',55):"misa",RecentGames=i*2,TeamBadge=63}).ToArray());
   Call(workspace,"RenderPeople");
   Render(workspace,Path.Combine(output,"player-search-en.png"));
   Set(workspace,"ready",true);workspace.Select(10);Render(workspace,Path.Combine(output,"my-profile-guest.png"));
   workspace.SetAccount(new SteamPerson{Account=7,Name="Local profile"},"Local Linked Profile");
   var history=new MatchArchive.HistoryCache{Account=7,Rows=History(Enumerable.Repeat(snapshot.Summary.Players[0].Hero,48).Concat(Enumerable.Repeat(3,7)).ToArray()),Updated=DateTime.UtcNow};
   Set(workspace,"ready",true);Call(workspace,"SetHistory",history,null);
   Render(workspace,Path.Combine(output,"my-profile-en.png"));
   workspace.Select(8);Render(workspace,Path.Combine(output,"match-history-en.png"));
  }
  using(var review=new ReviewDashboard(snapshot.Summary){Width=1160})Render(review,Path.Combine(output,"match-review-en.png"));
  using(var settings=new SettingsWindow(state,()=>{},_=>{})){
   settings.SelectPage(13);Check(settings.SelectedPage==13&&!settings.Visible,"settings section navigation stays headless");
   settings.SelectPage(11);
   var page=Field<SettingsPage[]>(settings,"pages")[11];
   var categories=Field<FlowLayoutPanel>(settings,"categories");
   page.Parent.Controls.Remove(page);categories.Parent.Controls.Remove(categories);
   using(var surface=new Panel{Size=new Size(965,680),BackColor=Theme.Background}){
    surface.Controls.Add(page);surface.Controls.Add(categories);page.Visible=true;categories.Visible=true;
    Render(surface,Path.Combine(output,"settings-en.png"));
   }
  }
 }
 [STAThread] static void Main(string[] args){
  Application.EnableVisualStyles();UiReview.Active=true;L.Language="en";
  string output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);
  typeof(SettingsManager).GetField("Folder").SetValue(null,Path.Combine(output,"isolated"));
  string art=Path.Combine(SettingsManager.Folder,"art-library");Directory.CreateDirectory(art);
  foreach(var file in Directory.GetFiles(args[2],"*.png"))File.Copy(file,Path.Combine(art,Path.GetFileName(file)),true);
  var covers=Path.Combine(args[2],"local-art");
  if(Directory.Exists(covers)){Directory.CreateDirectory(Path.Combine(art,"local-art"));foreach(var file in Directory.GetFiles(covers,"hero-*.png"))
   File.Copy(file,Path.Combine(art,"local-art",Path.GetFileName(file)),true);}
  var raw=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(args[1]));
  Heroes();Playstyle(raw);Visuals(output,raw);
  Console.WriteLine("UI 1.6, Hero ID, preference and Playstyle checks passed: "+checks);
 }
}
