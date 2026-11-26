using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using DeadlockOverlay;

static class PlayerMemoryTests {
 static readonly BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
 static int checks;
 static T Field<T>(object instance,string name){return (T)instance.GetType().GetField(name,Private).GetValue(instance);}
 static void Set(object instance,string name,object value){instance.GetType().GetField(name,Private).SetValue(instance,value);}
 static void Check(bool valid,string label){if(!valid)throw new Exception(label);checks++;}
 static void Draw(Control view,string path=null){
  view.CreateControl();
  using(var image=new Bitmap(view.Width,view.Height)){
   view.DrawToBitmap(image,new Rectangle(Point.Empty,view.Size));
   if(path!=null)image.Save(path);
  }
 }
 static void Click(ReviewDashboard view,int x,int y){
  typeof(ReviewDashboard).GetMethod("OnMouseClick",Private).Invoke(view,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,y,0)});
 }
 static Player[] Roster(){
  return Enumerable.Range(1,12).Select(i=>new Player{Slot=i-1,SteamId=(76561197960265728L+i).ToString(),Local=i==1,Team=i<=6?2:3,
   Name=i==7?new string('W',85):"Fixture "+i,Hero=i==7?15:17,HeroName=LocalSnapshot.HeroName(i==7?15:17),
   Damage=10000+i*1000,ObjectDamage=2000+i*100,Healing=i==9?null:(long?)(100*i),Souls=20000+i*1000,Kills=i,Deaths=2,Assists=3}).ToArray();
 }
 static void Memory(string root,Player[] players){
  string path=Path.Combine(root,"player-memory.json"),export=Path.Combine(root,"export.json");
  File.WriteAllText(path,"{\"Notes\":[{\"Account\":7,\"Name\":\"old name\",\"Text\":\"legacy\"}]}");
  var store=new PlayerMemory(path);
  Check(store.Note(7).Text=="legacy"&&!store.ReadOnly,"unversioned note migration");
  var now=DateTime.UtcNow.AddMinutes(-35);
  var state=new MatchState{MatchId="10240",Phase="GameInProgress",Healthy=true,Spectator=true};
  foreach(var player in players)state.Players.Add(player.Slot,player);
  store.Observe(state,now);store.Flush();Check(store.Count(7)==0,"spectator creates no encounters");
  state.Spectator=false;players[6].SteamId=players[5].SteamId;
  store.Observe(state,now);store.Flush();Check(store.Count(7)==0,"duplicate account is rejected");
  players[6].SteamId="7";store.Observe(state,now);store.Flush();
  Check(store.Count(1)==0&&store.Count(7)==1&&store.Encounters(2)[0].Team==2&&store.Encounters(7)[0].Team==3,"own game confirms ally and enemy matches");
  state.Phase="PostGame";state.WinningTeam=2;players[6].Hero=31;
  store.Observe(state,now.AddMinutes(30));store.Flush();
  var encounter=store.Encounters(7).Single();
  Check(encounter.Hero==31&&encounter.OwnHero==17&&encounter.Winner==2&&encounter.Date==now,"same player changes hero, final winner enriches one match");
  Check(store.Count(7,10240)==0,"current encounter is excluded");
  store.SaveNote(new PersonalNote{Account=7,Name="fixture renamed",Text="Observed personally",Tags=new[]{
   new PersonalTag{Name="Lane partner",Color=0x42bbaa},new PersonalTag{Name="lane partner",Color=1},new PersonalTag{Name="Friend",Color=0x1144bb}}});
  var saved=new PlayerMemory(path).Note(7);
  Check(saved.Name=="fixture renamed"&&saved.Tags.Length==2&&saved.Tags[0].Color==0x42bbaa&&saved.Modified>DateTime.UtcNow.AddMinutes(-1),"note, timestamp and colors persist");
  saved.Tags[0].Name="changed outside store";Check(store.Note(7).Tags[0].Name=="Lane partner","copy protects published state");
  store.ExportNotes(export);
  var imported=new PlayerMemory(Path.Combine(root,"imported.json"));
  Check(imported.ImportNotes(export)==1&&imported.HasNote(7)&&imported.Count(7)==0,"export/import contains notes only");
  store.SaveNote(new PersonalNote{Account=8,Name="temporary",Text="backup anchor"});
  File.WriteAllText(path,"{}");
  var recovered=new PlayerMemory(path);
  Check(recovered.HasNote(7)&&!recovered.HasNote(8)&&!recovered.ReadOnly,"corruption restores last backup");
  recovered.SaveNote(new PersonalNote{Account=9,Name="after recovery",Text="valid write"});
  File.WriteAllText(path,"broken");
  recovered=new PlayerMemory(path);
  Check(recovered.HasNote(7)&&!recovered.ReadOnly,"first recovered write retains good backup");
  recovered.DeleteNote(7);Check(!new PlayerMemory(path).HasNote(7)&&recovered.Count(7)==1,"delete keeps encounter history");
  File.WriteAllText(path,"{\"Version\":99,\"Notes\":[]}");
  Check(new PlayerMemory(path).ReadOnly,"future document schema is protected");
  string many=Path.Combine(root,"many-notes.json");
  File.WriteAllText(many,new JavaScriptSerializer().Serialize(new PlayerMemory.Document{Version=1,
   Notes=Enumerable.Range(1,PlayerMemory.MaxNotes+1).Select(i=>new PersonalNote{Account=i,Name="Fixture "+i,Text="Private note",Modified=now}).ToArray()}));
  Check(new PlayerMemory(many).Notes().Length==PlayerMemory.MaxNotes,"large library stays bounded");
 }
 static void LocalCaching(string root,ScoutMatch[] history){
  string profiles=Path.Combine(root,"cached-profiles");Directory.CreateDirectory(profiles);
  var profile=new ScoutProfile{Account=7,Loaded=true,Fetched=DateTime.UtcNow.AddHours(-1),Badge=81,History=history};
  var serializer=new JavaScriptSerializer();
  File.WriteAllText(Path.Combine(profiles,"7.json"),serializer.Serialize(profile));File.WriteAllText(Path.Combine(profiles,"8.json"),serializer.Serialize(profile));
  using(var service=new ScoutService(profiles)){
   service.WarmLocal(new long[]{7,8});
   Check(SpinWait.SpinUntil(()=>service.Get(7).Loaded,TimeSpan.FromSeconds(3))&&service.Get(7).History.Length==20&&
    service.Requests==0,"offline profile retrieval retains stale verified local history");
   Check(!service.Get(8).Loaded,"offline search never substitutes another account");
  }
  string markerFile=Path.Combine(root,"party-markers.json");
  var party=new PartyInfo{Confidence=PartyConfidence.Likely,Members=new[]{7L,8L},Reason="Five shared matches in 14 days"};
  var groups=new Dictionary<long,PartyInfo>{{7,party},{8,party}};
  new PartyMarkers(markerFile).Assign("10240",groups);
  var markers=serializer.Deserialize<PartyMarkers.State>(File.ReadAllText(markerFile));
  Check(markers.Explanations["7,8"]==party.Reason&&groups[7].Confidence==PartyConfidence.Likely,"reproducible explanation persisted with inferred group");
 }
 static ScoutMatch[] History(){
  var epoch=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
  return Enumerable.Range(0,20).Select(i=>new ScoutMatch{Id=15000-i,Hero=15,Mode=4,Start=epoch-i*3600,Duration=1800,
   Outcome=i<10?1:2,Kills=4,Deaths=2,Assists=8,Souls=20000-i*200}).ToArray();
 }
 static void Metrics(ScoutMatch[] history){
  Func<long,ScoutMatchDetail> lookup=id=>new ScoutMatchDetail{Match=id,Hero=15,Available=true,Seconds=1800,Damage=5000,Objectives=4000,Healing=3100,TeamHealing=2400};
  var filter=new ScoutHistoryFilter{Hero=15,Mode=4,Outcome=1,Days=2,MinMinutes=25,MaxMinutes=30,Minimum=new double?[]{5,5000,4000,3100,18000}};
  Check(filter.Apply(history,lookup,DateTime.UtcNow).Length==10,"filters compose");
  Check(filter.Apply(history,id=>null,DateTime.UtcNow).Length==0,"uncached details never satisfy thresholds");
  Check(filter.Apply(history,id=>lookup(id+1),DateTime.UtcNow).Length==0,"wrong match metadata rejected");
  var rates=ScoutAssessment.CompareWindows(history,2,lookup);
  Check(rates[0]==100&&rates[1]==0,"period win rates are comparable");
  Check(ScoutAssessment.CompareWindows(history,7,lookup).SequenceEqual(new[]{80d,80d}),"ally healing per minute has distinct definition");
  var insights=ScoutAssessment.Create(history,15,lookup,false);
  Check(insights.Tactical.Length==3&&insights.Tactical.Any(t=>t.Category=="objectives"&&t.Action.Length>0)&&
   insights.Tactical.Select(t=>t.Category).Distinct().Count()==3,"prioritized, nonduplicate hero observations");
  var unrelated=ScoutAssessment.Create(history,31,lookup,false);
  Check(!unrelated.CheckAntiHeal&&unrelated.Observations.Single().Contains("All heroes"),"off-hero history is labeled");
  history[0].Mode=1;Check(ScoutAssessment.CompareWindows(history,2,lookup)==null,"mixed modes are excluded");
  history[0].Mode=4;
  var detail=new ScoutMatchDetail{Seconds=900,Purchases=new[]{new ReviewPurchase{Second=0,Item=1,Sold=620},new ReviewPurchase{Second=300,Item=2},new ReviewPurchase{Second=900,Item=3},new ReviewPurchase{Second=700,Item=1}}};
  var inventory=ReviewInventoryAnalysis.Build(detail,id=>new ReviewItem{Shop=true,Kind=id==1?"weapon":id==2?"spirit":"vitality"});
  var phases=inventory.BuildPhases(900);
  Check(phases[0]["weapon"]==1&&phases[1]["spirit"]==1&&phases[2]["vitality"]==1&&phases[2].Count==1&&inventory.KnownSales==1,"item bands use first events only and preserve sales");
 }
 static void Views(string root,Player[] players,ScoutMatch[] history){
  var notes=new PlayerMemory(Path.Combine(root,"views-notes.json"));
  notes.SaveNote(new PersonalNote{Account=7,Text="Private lane note",Name=players[6].Name});
  using(var scout=new ScoutView{Memory=notes,Options=new ScoutOptions{Network=false}})using(var service=new ScoutService(Path.Combine(root,"profiles"))){
   scout.Service=service;
   scout.Rows=players.Select(p=>new ScoutRow{Account=p.AccountId,Team=p.Team,Hero=p.Hero,Name=p.Name,Slot=p.Slot}).ToArray();
   var data=Field<Dictionary<long,ScoutProfile>>(service,"profiles");
   data[7]=new ScoutProfile{Account=7,Loaded=true,Fetched=DateTime.UtcNow,Badge=81,History=history};
   data[7].History[0].Hero=31;
   scout.OpenProfile(scout.Rows[6]);
   Check(Field<long>(scout,"selected")==7&&notes.HasNote(7),"profile uses stable account");
   Set(scout,"profileTab",1);Set(scout,"advancedFilter",new ScoutHistoryFilter{Outcome=1});
   data[7].History[0].Hero=15;
   int reopened=0;scout.OpenHistorical(7,players[6].Name,15,()=>reopened++);
   foreach(var size in new[]{new Size(1280,720),new Size(1920,1080),new Size(2560,1440)})foreach(int dpi in new[]{96,120,144,192}){
    scout.Size=new Size(size.Width-(int)(185*dpi/96f),size.Height-60);scout.SetReviewDpi(dpi);
    Set(scout,"profileTab",3);Draw(scout,size.Width==1280&&dpi==192?Path.Combine(root,"scout-hero-fhd-small.png"):null);
    Check(Field<int>(scout,"extent")>=0,"hero view uses bounded scroll");
   }
   typeof(ScoutView).GetMethod("BackToTeams",Private).Invoke(scout,null);
   Check(reopened==1&&scout.HistoricalAccount==0,"historical profile returns to original surface");
   Check(Field<int>(scout,"profileTab")==1&&Field<ScoutHistoryFilter>(scout,"advancedFilter").Outcome==1,"previous profile keeps its selected tab and filters");
   typeof(ScoutView).GetMethod("BackToTeams",Private).Invoke(scout,null);
   Set(scout,"quickAccount",7L);scout.Size=new Size(1100,790);scout.SetReviewDpi(96);L.Language="ru";Draw(scout,Path.Combine(root,"scout-quick-ru.png"));L.Language="en";
   Check(Field<int>(scout,"rosterTop")>180,"inline quick card is integrated");
  }
  var summary=new MatchSummary{MatchId="10240",Players=players,WinningTeam=2,Reason="Fixture",DurationSeconds=1800};
  summary.Captured=DateTime.UtcNow;summary.Save();
  var cached=MatchSummary.LoadSaved(10240);
  Check(cached!=null&&cached.Players[6].AccountId==7&&File.Exists(cached.SavedPath)&&MatchSummary.LoadSaved(10239)==null,"historical report resolves only the selected match");
  Check(ReviewComparison.TeamTotal(players,3,p=>p.Healing)==null&&ReviewComparison.TeamShare(12,0)==null,"incomplete and zero denominators suppress shares");
  Check(ReviewComparison.TeamDamageLeader(players)!=null,"known complete damage share has a leader");
  using(var dash=new ReviewDashboard(summary){Width=1160,Metric=5}){
   Draw(dash);var cards=Field<RectangleF[]>(dash,"cards");
   Click(dash,(int)cards[0].X+5,(int)cards[0].Y+5);Click(dash,(int)cards[6].X+5,(int)cards[6].Y+5);
   Draw(dash,Path.Combine(root,"match-review-pair-en.png"));
   Check(dash.Height==1150&&Field<ImpactRow>(dash,"second")!=null,"pair renders and respects compact height");
   Click(dash,50,1105);Check(dash.Height==1450,"pair expands exact breakdown");dash.Metric=6;
   Draw(dash);Click(dash,100,154);Draw(dash,Path.Combine(root,"match-review-teams-en.png"));
   Check(Field<bool>(dash,"showShare"),"team share switch works");
  }
  using(var window=new SummaryWindow(summary,notes,(report,p)=>{})){
   window.Center.SetCompact(true);window.Center.ShowRoute("compare");
   window.OpenPlayer(players[6]);Check(Field<Panel>(window,"detailPane")!=null&&!window.Visible,"embedded drilldown stays headless during test");
   window.ReturnToMatch();Check(Field<Panel>(window,"detailPane")==null&&window.Center.Route=="compare"&&window.Center.Compact,"drilldown retains dashboard context");
  }
 }
 [STAThread] static void Main(string[] args){
  UiReview.Active=true;L.Language="en";Application.EnableVisualStyles();
  string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
  typeof(SettingsManager).GetField("Folder").SetValue(null,root);
  var players=Roster();var history=History();
  Memory(root,players);Metrics(history);LocalCaching(root,history);Views(root,players,history);
  Console.WriteLine("Player Memory checks passed: "+checks);
 }
}
