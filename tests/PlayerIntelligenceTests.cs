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

static class PlayerIntelligenceTests {
 static int checks;
 static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);checks++;}
 static readonly DateTime Now=new DateTime(2026,11,22,12,0,0,DateTimeKind.Utc);
 static readonly long Epoch=(long)(Now-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
 static readonly BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;

 static ScoutMatch Game(int id,int hero=15,int mode=4){
  return new ScoutMatch{Id=id,Start=Epoch-(id%6+1)*86400,Hero=hero,Mode=mode,Duration=1800,Team=0,Outcome=1,Kills=7,Deaths=3,Assists=8,Souls=24000,Badge=83};
 }
 static ScoutProfile Profile(int account,IEnumerable<int> ids){
  return new ScoutProfile{Account=account,Badge=83,Fetched=Now,MatesFetched=Now,Loaded=true,History=ids.Select(i=>Game(i)).ToArray()};
 }
 static void Mate(ScoutProfile from,long to,params int[] ids){
  from.Mates=from.Mates.Concat(new[]{new HistoricalMate{Account=to,Matches=ids.Length,MatchIds=ids.Select(i=>(long)i).ToArray()}}).ToArray();
 }
 static void Parties(){
  var a=Profile(1,new[]{11,12,13,21,22,23});
  var b=Profile(2,new[]{11,12,13,31,32,33});
  var c=Profile(3,new[]{21,22,23,31,32,33});
  Mate(a,2,11,12,13);Mate(a,3,21,22,23);Mate(b,3,31,32,33);
  var map=new Dictionary<long,ScoutProfile>{{1,a},{2,b},{3,c}};
  var rows=map.Keys.Select(i=>new ScoutRow{Team=2,Account=i}).ToArray();
  var found=PartyDetectionService.Analyze(rows,i=>map[i],null,11,Now,new PartySessionRegistry());
  Check(found.Values.All(p=>p.Members.Length<3),"pairwise edges from different matches cannot form a triple");
  for(int i=1;i<=12;i++)map[i]=Profile(i,i<=6?new[]{11,12,13,14}:new[]{21,22,23,24});
  rows=map.Keys.Select(i=>new ScoutRow{Team=i<=6?2:3,Account=i}).ToArray();
  foreach(var group in new[]{Enumerable.Range(1,6).ToArray(),new[]{7,8},new[]{9,10},new[]{11,12}})
   foreach(int i in group)foreach(int j in group.Where(x=>x>i))Mate(map[i],j,i<=6?new[]{11,12,13,14}:new[]{21,22,23,24});
  var registry=new PartySessionRegistry();
  found=PartyDetectionService.Analyze(rows,i=>map[i],null,12,Now,registry);
  Check(found[1].Members.Length==6&&found[1].Confidence==PartyConfidence.Likely,"six-player repeated lineup stays likely");
  Check(found[7].Group!=found[9].Group&&found[9].Group!=found[11].Group&&found[1].Color!=found[7].Color,"multiple groups on both sides");
  var refreshed=PartyDetectionService.Analyze(rows.Reverse().Where(r=>r.Account!=12).ToArray(),i=>map[i],null,12,Now,registry);
  Check(refreshed[7].Group==found[7].Group&&refreshed[1].Color==found[1].Color,"stable group color on roster change");
  rows[0].Hero=31;
  var swapped=PartyDetectionService.Analyze(rows,i=>map[i],null,12,Now,registry);
  Check(swapped[rows[0].Account].Group==found[rows[0].Account].Group,"hero swap preserves party identity");
  var tied=new[]{Profile(41,new[]{11,12,13,14}),Profile(42,new[]{11,12,13,14}),Profile(43,new[]{11,12,13,14})};
  Mate(tied[0],42,11,12,13,14);Mate(tied[1],43,11,12,13,14);
  var ambiguous=PartyDetectionService.Analyze(tied.Select(p=>new ScoutRow{Account=p.Account,Team=2}).ToArray(),id=>tied.Single(p=>p.Account==id),null,12,Now,registry);
  Check(ambiguous.Values.All(p=>p.Confidence==PartyConfidence.Unknown),"equally strong overlapping pairs abstain");
  // Controlled ground truth: repeated public matchmaking can correlate friends who queued separately.
  int negatives=0,falseLinks=0;
  for(int overlap=0;overlap<=3;overlap++){
   var left=Profile(51,Enumerable.Range(10,5));var right=Profile(52,Enumerable.Range(10,overlap).Concat(Enumerable.Range(30,5-overlap)));
   Mate(left,52,Enumerable.Range(10,overlap).ToArray());
   negatives++;
   if(PartyDetectionService.LikelyEvidence(left,right,Now)!=null)falseLinks++;
  }
  Check(negatives==4&&falseLinks==0,"short independent-player control cases avoid false links");
  var friends=Profile(61,Enumerable.Range(10,12));var independentlyQueued=Profile(62,Enumerable.Range(10,4).Concat(Enumerable.Range(30,8)));
  Mate(friends,62,10,11,12,13);
  Check(PartyDetectionService.LikelyEvidence(friends,independentlyQueued,Now)!=null,"strong historical friendship alone cannot distinguish independent queues");
  Check(PartyDetectionService.Analyze(rows,i=>map[i],null,12,Now.AddMinutes(31),registry).Values.All(p=>p.Confidence==PartyConfidence.Unknown),"stale evidence expires");
 }
 static PerformanceSample Performance(long account,long match,bool stronger=false){
  return new PerformanceSample{Account=account,Match=match,Hero=15,Mode=4,Patch="fixture-1",RankTier=8,End=Epoch-86400+match,Seconds=1800,
   Kills=stronger?20:4,Assists=stronger?20:4,Deaths=stronger?1:5,Damage=stronger?38000:11000,Objectives=stronger?4000:1500,AllyHealing=stronger?8000:400,NetWorth=stronger?35000:16000};
 }
 static void Calibration(string output){
  var baseline=Enumerable.Range(2,35).Select(id=>Performance(id,id+300)).ToArray();
  var history=Enumerable.Range(100,20).Select(id=>Performance(1,id,true)).ToArray();
  Check(PerformanceCalibration.Score(1,Epoch,20,history,baseline)==100,"cohort rating weights complete comparable history");
  Check(PerformanceCalibration.Score(1,Epoch,10,history,baseline)==100,"stable synthetic holdout sizes");
  File.WriteAllText(Path.Combine(output,"calibration-fixture.json"),Json.Serializer().Serialize(new{
   Baseline=baseline,Holdout=new[]{
    new{Account=1L,PredictionBefore=Epoch,HoldoutEnd=Epoch+86400,ObservedClass="high",History=history},
    new{Account=101L,PredictionBefore=Epoch,HoldoutEnd=Epoch+86400,ObservedClass="low",History=Enumerable.Range(200,20).Select(id=>Performance(101,id)).ToArray()}
   }
  }));
  baseline[0].End=Epoch+1;
  Check(!PerformanceCalibration.Score(1,Epoch,20,history,baseline.Take(30)).HasValue,"future reference cannot satisfy cohort");
  history[0].Patch="different";
  Check(!PerformanceCalibration.Score(1,Epoch,20,history,baseline).HasValue,"patch mixing rejected");
  Check(!PerformanceCalibration.Score(1,Epoch,10,history,baseline.Take(5)).HasValue,"insufficient independent accounts");
  var future=Performance(1,999,true);future.End=Epoch;future.Patch="future";
  Check(PerformanceCalibration.Score(1,Epoch,10,history.Concat(new[]{future}),baseline)==100,"cutoff is strictly earlier than prediction");
  WritePreparationFixture(output);
 }
 static void WritePreparationFixture(string output){
  const int duration=1800;
  var sources=new List<object>();
  Action<int,long,long[]> save=(match,start,accounts)=>{
   string file="calibration-match-"+match+".json";
   var roster=accounts.Select((account,i)=>new{
    account_id=account,team=i/6,hero_id=15,kills=account==1?20:4,deaths=account==1?1:5,assists=account==1?20:4,net_worth=account==1?35000:16000,
    player_rank_data=new{initial_display_rank=83},
    stats=new[]{new{time_stamp_s=duration,player_damage=account==1?38000:11000,boss_damage=account==1?4000:1500,teammate_healing=account==1?8000:400}}
   }).ToArray();
   var raw=new{match_info=new{match_id=match,start_time=start,duration_s=duration,game_mode=1,match_mode=4,winning_team=0,players=roster}};
   File.WriteAllText(Path.Combine(output,file),Json.Serializer().Serialize(raw));
   sources.Add(new{Path=file,Patch="synthetic-1"});
  };
  for(int i=0;i<3;i++)save(8400+i,Epoch-72000,Enumerable.Range(10+i*12,12).Select(n=>(long)n).ToArray());
  var historyAccounts=new[]{1L}.Concat(Enumerable.Range(500,11).Select(n=>(long)n)).ToArray();
  for(int i=0;i<20;i++)save(8500+i,Epoch-(21-i)*3600,historyAccounts);
  save(8600,Epoch+3600,historyAccounts);
  var labels=new[]{new{Account=1L,PredictionBefore=Epoch,HoldoutEnd=Epoch+3600+duration,HoldoutMatch=8600L,ObservedClass="high",LabelSource="synthetic scripted ground truth"}};
  File.WriteAllText(Path.Combine(output,"calibration-manifest.json"),Json.Serializer().Serialize(new{Matches=sources,Labels=labels}));
 }
 static object PublicPayload(MatchSummary initial,bool partial,bool old) {
  return Json.Obj("{\"match_info\":{\"match_id\":"+initial.MatchId+",\"winning_team\":0,\"duration_s\":1801,\"players\":["+
   string.Join(",",initial.Players.Select(p=>"{\"account_id\":"+p.AccountId+",\"team\":"+(p.Team-2)+",\"hero_id\":"+p.Hero+
    ",\"kills\":5,\"assists\":9,\"deaths\":3,\"net_worth\":25000,\"stats\":[{\"time_stamp_s\":"+(old?1500:1801)+
    ",\"player_damage\":19000,\"boss_damage\":"+(partial&&p.Slot==0?"null":(p.Slot==0?3745:2000).ToString())+",\"player_healing\":500}]}"))+
   "]}}");
 }
 static void Review(MatchSummary initial,string publicFixture) {
  initial.Source="local-capture";
  var report=PublicFinalReport.Create(initial,PublicPayload(initial,false,false));
  Check(report!=null&&report.Players[0].ObjectDamage==3745&&initial.Players[0].ObjectDamage==3553,"late final updates separate report without altering local values");
  Check(report.OriginalCapture==initial.Captured&&report.DurationSeconds==1801&&report.PublicSnapshotSeconds.All(t=>t==1801),"provenance and sampled time preserved");
  Check(PublicFinalReport.Create(initial,PublicPayload(initial,true,false))==null&&PublicFinalReport.Create(initial,PublicPayload(initial,false,true))==null,"partial or early metadata rejected");
  initial.Save();report.Save();
  Check(initial.SavedPath!=report.SavedPath&&File.Exists(initial.SavedPath)&&File.Exists(report.SavedPath),"original and public report coexist on disk");
  var restored=Json.Serializer().Deserialize<MatchSummary>(File.ReadAllText(Path.ChangeExtension(report.SavedPath,".json")));
  Check(restored.Source=="public-final"&&restored.PublicSnapshotSeconds.Length==12,"late revision round trips");
  var comparison=ReviewComparison.Between(report.Rank().Single(r=>r.Player.Slot==0),report.Rank().Single(r=>r.Player.Slot==1));
  Check(comparison[4].Difference==1745&&comparison[4].Unit.Contains("damage")&&comparison[7].Unit.Contains("pts"),"comparison keeps absolute units and impact points");
  Check(ReviewComparison.Leaders(report.Rank()).Single(r=>r.Label=="Objective damage").Players.Single().Slot==0,"objective leader uses observed value");
  initial.Players[1].Damage=null;
  Check(ReviewComparison.Between(initial.Rank()[0],initial.Rank()[1])[3].Difference==null,"missing total leaves comparison gap");
  int fetches=0;
  var lookup=new LateReportLookup(_=>{Interlocked.Increment(ref fetches);return PublicPayload(initial,false,false);});
  lookup.Queue(initial,Now);
  Check(lookup.Poll(Now,true)==null&&fetches==0,"no metadata request before completion delay");
  lookup.Poll(Now.AddSeconds(15),true);
  MatchSummary late=null;
  SpinWait.SpinUntil(()=>{late=lookup.Poll(Now.AddSeconds(16),true);return late!=null;},1000);
  Check(late!=null&&fetches==1,"bounded lookup fetches once and publishes accepted report");
  using(var started=new ManualResetEventSlim())using(var released=new ManualResetEventSlim()){
   var replacement=new MatchSummary{MatchId="788",Players=initial.Players,Captured=initial.Captured.AddMinutes(30),DurationSeconds=1800,WinningTeam=2};
   var pending=new LateReportLookup(url=>{
    if(url.Contains("/787/")){started.Set();released.Wait(2000);return PublicPayload(initial,false,false);}
    return PublicPayload(replacement,false,false);
   });
   pending.Queue(initial,Now);pending.Poll(Now.AddSeconds(15),true);
   try{Check(started.Wait(1000),"prior final request entered transport");
    pending.Queue(replacement,Now.AddSeconds(16));released.Set();
    MatchSummary delivered=null;
    SpinWait.SpinUntil(()=>{delivered=pending.Poll(Now.AddSeconds(31),true);return delivered!=null;},1000);
    Check(delivered!=null&&delivered.MatchId=="788","stale async public final cannot replace the new match");
   }finally{released.Set();}
  }
  if(!string.IsNullOrEmpty(publicFixture)){
   var serializer=new JavaScriptSerializer{MaxJsonLength=16*1024*1024};
   object actual=serializer.DeserializeObject(File.ReadAllText(publicFixture));
   var info=Json.Obj(Json.Get(Json.Obj(actual),"match_info"));
   var data=(Json.Get(info,"players") as object[]).Select(Json.Obj).ToArray();
   var local=new MatchSummary{MatchId=Json.Str(info,"match_id"),DurationSeconds=Json.Number(info,"duration_s"),WinningTeam=(int?)Json.Number(info,"winning_team")+2,
    Players=data.Select((p,i)=>new Player{Slot=i,Team=(int)Json.Number(p,"team").Value+2,Hero=(int)Json.Number(p,"hero_id").Value,SteamId=Json.Str(p,"account_id")}).ToArray()};
   var actualReport=PublicFinalReport.Create(local,actual);
   Check(actualReport!=null&&actualReport.PublicSnapshotSeconds.Length==12&&actualReport.Rank().All(p=>p.Score.HasValue),"stored public metadata verifies 12 real final rows");
  }
 }
 static HelperSource Catalogue(){
  var json=Json.Serializer();
  return HelperSource.Parse(Json.Obj("{\"persona\":{\"req\":{}}}"),
   Json.Obj("{\"heroes\":{\"Bebop\":{\"top\":[\"Healbane\",\"Armor\"],\"stages\":{\"Healbane\":\"early\",\"Armor\":\"early\"}},\"Lash\":{\"top\":[\"Armor\"],\"stages\":{\"Armor\":\"early\"}}}}"),
   json.DeserializeObject("[{\"type\":\"upgrade\",\"shopable\":true,\"id\":191,\"name\":\"Healbane\",\"cost\":1600,\"description\":{\"desc\":\"Spirit damage reduces the enemy's Incoming Healing.\"}},{\"type\":\"upgrade\",\"shopable\":true,\"id\":192,\"name\":\"Armor\",\"cost\":3200,\"description\":{\"desc\":\"Reduces incoming damage and boosts healing.\"}}]"));
 }
 static Dictionary<string,object> Packet(int sequence,string phase,object[] rows){
  return new Dictionary<string,object>{{"kind","snapshot"},{"session","fixture"},{"match_id",787},{"sequence",sequence},{"phase",phase},{"players",rows}};
 }
 static void Step(Control control,int y){
  typeof(Control).GetMethod("OnMouseClick",Private).Invoke(control,new object[]{new MouseEventArgs(MouseButtons.Left,1,70,y,0)});
 }
 static void Render(Control control,Size size,string path){
  control.Size=size;control.CreateControl();
  using(var bmp=new Bitmap(size.Width,size.Height)){
   control.DrawToBitmap(bmp,new Rectangle(Point.Empty,size));
   Check(bmp.GetPixel(10,10).A>0,"offscreen render is opaque");
   if(path!=null)bmp.Save(path);
  }
 }
 static void Integrated(string output,string fixture){
  var players=Enumerable.Range(1,12).Select(i=>new Dictionary<string,object>{{"slot",i},{"steam_id",i.ToString()},{"is_local",i==1},{"team",i<=6?2:3},
   {"hero_id",i==7?15:i==1?7:31},{"name",i==7?new string('W',64):"Fixture "+i},{"hero_damage",19000+i},{"objective_damage",i==1?3553:2000},
   {"healing",500},{"kills",5},{"deaths",3},{"assists",9},{"net_worth",25000},{"unspent_souls",2200}}).ToArray();
  var settings=new Settings{Scout=new ScoutOptions{Network=false,AutoOpen=false}};
  var state=new MatchState();var map=new MapSnapshot{Fresh=true,Seconds=300};
  using(var form=new SettingsWindow(settings,()=>{},_=>{}))using(var controller=new ScoutController(settings,form))using(var advice=new HudAdvice(Catalogue())){
   var service=form.Scout.Service;
   var profiles=(Dictionary<long,ScoutProfile>)typeof(ScoutService).GetField("profiles",Private).GetValue(service);
   foreach(int i in Enumerable.Range(1,11)){var p=Profile(i,Enumerable.Range(10,20));p.Fetched=p.MatesFetched=DateTime.UtcNow;
    long epoch=(long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
    foreach(var match in p.History)match.Start=epoch-(match.Id%6+1)*86400;
    p.History[0].Abandoned=100;p.History[1].Abandoned=200;p.History[2].Abandoned=300;profiles[i]=p;}
   Mate(profiles[7],8,11,12,13,14);
   var tick=typeof(ScoutController).GetMethod("Tick",Private);
   Action<int,string> deliver=(seq,phase)=>{var raw=Packet(seq,phase,players);controller.Observe(raw);tick.Invoke(controller,null);state.Apply(LocalSnapshot.Packet(raw),DateTime.UtcNow);advice.Update(state,map,settings);};
   deliver(1,"PreGameWait");
   var scout=form.Scout;var decoration=ScoutDecorations.Get(7);
   Check(scout.Rows.Length==12&&decoration.Badge==83&&service.Requests==0,"Scout loads supplied ranks and history without network");
   Check(decoration.Party.Confidence==PartyConfidence.Likely&&decoration.Party.Group==ScoutDecorations.Get(8).Party.Group,"Scout and overlay share party evidence");
   Check(decoration.Tags.Any(t=>t.Key=="main")&&PlayerInsightEngine.Analyze(profiles[7],15,settings.Scout).Length>=4,"coexisting tags and current main");
   Func<long,ScoutMatchDetail> details=id=>new ScoutMatchDetail{Available=true,Hero=15,Seconds=1800,TeamHealing=5400,Objectives=2000,Damage=14000};
   var assessment=ScoutAssessment.Create(profiles[7].History,15,details,false);
   Check(assessment.CheckAntiHeal&&assessment.Observations.Length<=3&&assessment.Evidence.Any(t=>t.Contains("healing")),"sample-backed enemy note");
   Check(advice.GetHistoricalAntiHeal(7,15).Single().Id==191&&advice.GetHistoricalAntiHeal(7,15).Single().Affordable==null,"only catalogue-confirmed anti-heal is offered in pregame");
   var view=scout;
   using(var offscreen=new ScoutView{Service=service,Options=settings.Scout,Rows=scout.Rows,Parties=scout.Parties}){
    offscreen.SetReviewDpi(192);
    Render(offscreen,new Size(1280,720),Path.Combine(output,"scout-roster-1280-dpi192.png"));
    offscreen.SetReviewDpi(144);
    Render(offscreen,new Size(1920,1080),Path.Combine(output,"scout-roster-1920-dpi144.png"));
    foreach(var size in new[]{new Size(1280,720),new Size(1920,1080),new Size(2560,1440)})
     foreach(int dpi in new[]{96,120,144,192}){
      offscreen.SetReviewDpi(dpi);offscreen.OpenProfile(scout.Rows.Single(r=>r.Account==7));
      Render(offscreen,size,Path.Combine(output,"scout-"+size.Width+"-dpi"+dpi+".png"));
     }
    offscreen.OpenProfile(scout.Rows.Single(r=>r.Account==12));
    Render(offscreen,new Size(1280,720),Path.Combine(output,"scout-missing.png"));
    offscreen.OpenProfile(scout.Rows.Single(r=>r.Account==7));
    typeof(ScoutView).GetField("profileTab",Private).SetValue(offscreen,1);
    typeof(ScoutView).GetField("historyFilter",Private).SetValue(offscreen,1);
    Render(offscreen,new Size(1920,1080),Path.Combine(output,"scout-ranked-filter.png"));
   }
   var windows=ScoutAssessment.CompareWindows(profiles[7].History,1,details);
   Check(windows!=null&&windows[0]==800&&windows[1]==800,"10 vs 10 normalized to per-minute values");
   profiles[7].History[0].Mode=1;Check(ScoutAssessment.CompareWindows(profiles[7].History,1,details)==null,"mixed modes not compared");
   Check(ScoutAssessment.Filter(profiles[7].History,1,15).Length==19&&ScoutAssessment.Filter(profiles[7].History,2,15).Length==1&&
    ScoutAssessment.Filter(profiles[7].History,3,31).Length==0,"profile mode and hero filters share the same model");
   players[6]["hero_id"]=31;deliver(2,"GameInProgress");
   Check(ScoutDecorations.Get(7).Hero==31&&!ScoutDecorations.Get(7).Tags.Any(t=>t.Key=="main")&&ScoutStatistics.MostPlayedHero(profiles[7])==15,"hero swap updates MAIN and preserves account history");
   Check(!ScoutAssessment.Create(profiles[7].History,31,details,false).CheckAntiHeal&&advice.GetHistoricalAntiHeal(7,15).Length==0,"new hero context removes stale tactical advice");
   players[6]["hero_id"]=15;deliver(1,"GameInProgress");
   Check(state.KnownRoster.Single(p=>p.AccountId==7).Hero==31&&view.Rows.Single(p=>p.Account==7).Hero==31,"stale source cannot replace new Scout and live roster state");
   players[6]["hero_id"]=31;deliver(3,"PostGame");state.WinningTeam=2;state.DurationSeconds=1800;
   var final=MatchSummary.Capture(state,"fixture local final");
   Check(final.Players.Length==12&&final.Rank().All(r=>r.Score.HasValue),"finalized match contains full measurable stats");
   using(var dash=new ReviewDashboard(final){Metric=5}){
    Render(dash,new Size(1160,760),null);
    Step(dash,202);Step(dash,247);
    Check(dash.Height==1150,"two selections open the signed comparison panel");
    Render(dash,new Size(1160,1150),Path.Combine(output,"match-review-compare.png"));
   }
   Review(final,fixture);
  }
 }
 [STAThread] public static void Main(string[] args){
  Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");
  Application.EnableVisualStyles();UiReview.Active=true;L.Language="en";
  string output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);
  typeof(SettingsManager).GetField("Folder").SetValue(null,Path.Combine(output,"test-data"));
  var original=Game(66);var partial=Game(66);partial.Kills=null;partial.Souls=null;partial.Assists=0;
  var merged=ScoutService.MergeHistory(new[]{original,Game(65)},new[]{partial});
  Check(merged.Length==2&&merged.Single(m=>m.Id==66).Kills==original.Kills&&merged.Single(m=>m.Id==66).Assists==0,"partial history keeps known fields and real zeros");
  var winSample=Enumerable.Range(1,21).Select(i=>Game(i)).ToArray();
  foreach(var match in winSample.Skip(16))match.Outcome=2;
  Check(ScoutStatistics.Rate(winSample).StartsWith("76.2%")&&ScoutView.Rank(89)=="—","Scout rate includes scored denominator and rejects invalid rank divisions");
  Parties();Calibration(output);Integrated(output,args.Length>1?args[1]:null);
  Console.WriteLine("Player Intelligence checks passed: "+checks);
 }
}
