using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DeadlockOverlay;

static class MatchReview19Tests {
 const BindingFlags Inspect=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
 static int checks;
 static string evidence;
 static void Check(bool result,string name){if(!result)throw new InvalidOperationException(name);checks++;}
 static T Get<T>(object obj,string name){return (T)obj.GetType().GetField(name,Inspect).GetValue(obj);}
 static object Call(object obj,string name,params object[] parameters){return obj.GetType().GetMethod(name,Inspect).Invoke(obj,parameters);}
 static object Read(string path){return ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path));}
 static void Until(Func<bool> ready,int time=4000){
  var start=Stopwatch.StartNew();
  while(!ready()&&start.ElapsedMilliseconds<time){Application.DoEvents();Thread.Sleep(15);}
  Check(ready(),"expected native UI state reached");
 }
 static void Wait(int milliseconds){
  var watch=Stopwatch.StartNew();while(watch.ElapsedMilliseconds<milliseconds){Application.DoEvents();Thread.Sleep(15);}
 }
 [DllImport("user32.dll")]static extern int GetGuiResources(IntPtr handle,uint flags);
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
 [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 static void Capture(Form form,string file){
  if(!form.Visible)throw new InvalidOperationException("Screenshot requires a displayed desktop window");
  form.Update();Application.DoEvents();
  using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap)){
   IntPtr dc=g.GetHdc();bool ok;
   try{ok=PrintWindow(form.Handle,dc,2);}finally{g.ReleaseHdc(dc);}
   if(!ok)throw new InvalidOperationException("Native window capture failed");
   Check(Enumerable.Range(0,400).Select(i=>bitmap.GetPixel(i*67%bitmap.Width,i*101%bitmap.Height).ToArgb()).Distinct().Count()>12,"visible content "+file);
   bitmap.Save(Path.Combine(evidence,file+".png"));
  }
 }
 static void Place(Form form,Screen screen,Size size){
  Rectangle work=screen.WorkingArea;
  form.StartPosition=FormStartPosition.Manual;
  form.Bounds=new Rectangle(work.X+18,work.Y+18,Math.Min(size.Width,work.Width-36),Math.Min(size.Height,work.Height-36));
 }
 static string RailPixels(Control rail){
  rail.Update();
  using(var b=new Bitmap(rail.Width,rail.Height)){
   rail.DrawToBitmap(b,rail.ClientRectangle);
   using(var memory=new MemoryStream()){
    b.Save(memory,System.Drawing.Imaging.ImageFormat.Png);
    using(var hash=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(memory.ToArray()));
   }
  }
 }
 static void CheckRail(Control rail,Control[] baseline){
  Check(rail.Controls.Cast<Control>().SequenceEqual(baseline),"stable nav button instances");
  for(int i=0;i<baseline.Length;i++){
   Check(baseline[i].Bounds.Width>0&&baseline[i].Bounds.Height>0&&rail.ClientRectangle.Contains(baseline[i].Bounds),"button fits rail");
   if(i>0)Check(baseline[i-1].Bottom<=baseline[i].Top,"native navigation buttons do not overlap");
  }
 }
 static void Navigation(Screen fhd,Screen qhd,ScoutRow[] roster,string cache,int idle){
  var prefs=new Settings{Language="en",Scout=new ScoutOptions{Network=false,AutoOpen=false}};prefs.Validate();
  using(var shell=new SettingsWindow(prefs,()=>{},_=>{}))
  using(var scouts=new ScoutService(Path.Combine(cache,"scout"))){
   shell.Scout.Service=scouts;shell.Scout.Options=prefs.Scout;shell.Scout.Rows=roster;shell.Scout.Phase="Saved Ranked match #134924960";
   var profiles=Get<Dictionary<long,ScoutProfile>>(scouts,"profiles");
   profiles[roster[0].Account]=new ScoutProfile{Account=roster[0].Account,Badge=51,Fetched=DateTime.UtcNow,Loaded=true};
   Place(shell,fhd,new Size(1260,820));shell.Show();Wait(180);
   var rail=Get<Control>(shell,"navigation");var buttons=rail.Controls.Cast<Control>().ToArray();
   shell.SelectPage(0);shell.Update();CheckRail(rail,buttons);Capture(shell,"01-navigation-fhd-before-hover");
   string clean=RailPixels(rail);
   var routes=new[]{6,8,9,10,0,3,1,2,4,7,5,12,14};
   var elapsed=Stopwatch.StartNew();
   for(int i=0;i<130;i++){
    shell.SelectPage(routes[i%routes.Length]);
    if(i%13==0)CheckRail(rail,buttons);
    shell.Update();Application.DoEvents();
   }
   shell.SelectPage(0);shell.Update();
   Check(RailPixels(rail)==clean,"130 route changes return the navigation to the same pixels");
   Capture(shell,"02-navigation-fhd-after-switches-before-hover");
   Call(buttons[2],"OnMouseEnter",EventArgs.Empty);buttons[2].Update();
   Check(RailPixels(rail)!=clean,"hover alters its own button");
   Call(buttons[2],"OnMouseLeave",EventArgs.Empty);buttons[2].Update();
   Check(RailPixels(rail)==clean,"mouse leave restores the idle pixels");
   var region=new Rectangle(10,6,80,13);buttons[2].Invalidate(region);buttons[2].Update();
   Check(RailPixels(rail)==clean,"partial repaint is stable");
   shell.WindowState=FormWindowState.Minimized;Wait(120);shell.WindowState=FormWindowState.Normal;Wait(140);
   CheckRail(rail,buttons);
   Place(shell,qhd,new Size(1660,1010));Wait(250);CheckRail(rail,buttons);
   L.Language="ru";shell.SelectPage(9);Capture(shell,"03-navigation-qhd-restored-ru");
   shell.SelectPage(6);Capture(shell,"11-scout-qhd");
   shell.Scout.OpenProfile(roster[0]);Capture(shell,"12-player-profile-qhd");Call(shell.Scout,"BackToTeams");
   foreach(float scale in new[]{1f,1.25f,1.5f,1.75f,2f}){
    shell.Scale(new SizeF(scale,scale));shell.Size=new Size(1260,820);shell.SelectPage(0);CheckRail(rail,buttons);
    shell.Scale(new SizeF(1/scale,1/scale));shell.SelectPage(0);
   }
   Console.WriteLine("130 route changes and two native captures took "+elapsed.ElapsedMilliseconds+" ms, "+fhd.DeviceName+" -> "+qhd.DeviceName);
   if(idle>0){
    shell.SelectPage(0);shell.Update();string before=RailPixels(rail);
    Wait(idle);
    Check(RailPixels(rail)==before,"navigation pixels survived native idle interval");
    Capture(shell,"04-navigation-after-idle");
   }
  }
 }
 static void ValidateReplay(MatchSummary summary,MatchIntelligence data,ReviewPositions replay){
  Check(summary.Players.Length==12&&data.Players.Length==12&&replay.Tracks.Length==12,"real full roster and 12 recorded paths");
  Check(replay.Interval==1&&replay.Frame(348.3)==348&&summary.DurationSeconds==2310,"one second sampling and correct game clock");
  int differences=0;
  foreach(var p in summary.Players){
   var d=data.Player(p);var detail=d.Detail;var last=detail.Timeline.Last();
   Check(last.Second==2310&&last.Kills.HasValue&&last.Deaths.HasValue&&last.Assists.HasValue,"measured final checkpoint exists");
   if(p.Kills!=last.Kills||p.Assists!=last.Assists||p.Deaths!=last.Deaths)differences++;
   var track=replay.Tracks.Single(t=>t.Slot==d.Slot);
   Check(track.X.Length==2311&&track.Y.Length==2311,"paths trimmed to recorded match duration");
   var spawn=track.At(0,replay.ResolutionX,replay.ResolutionY);
   Check(spawn.HasValue&&(p.Team==2?spawn.Value.Y< -9000:spawn.Value.Y>9000),"world coordinate orientation agrees with team spawn");
  }
  Check(differences==2,"source disagreements are preserved instead of overwriting scoreboard KDA");
  Check(replay.Tracks.Any(p=>{
   var a=p.At(60,replay.ResolutionX,replay.ResolutionY);var b=p.At(90,replay.ResolutionX,replay.ResolutionY);
   return a.HasValue&&b.HasValue&&a.Value!=b.Value;
  }),"authoritative coordinates move through time");
  Check(data.Moments.Any(e=>e.Kind=="death"&&e.X.HasValue)&&data.Moments.Any(e=>e.Kind=="midboss")&&data.Players.Count(p=>p.AssignedLane.HasValue)==12,"events and recorded starting assignments");
  Check(data.VerifiedDamageMatrix&&data.Damage.Any(d=>d.Amount>0),"verified damage-only source rollups loaded");
  Check(data.DamageSources.Length>10&&data.DamageSources.All(s=>new[]{"weapon","melee","ability","other"}.Contains(s.Category)),
   "healing and mitigation are excluded from damage source totals");
  var necro=data.Player(summary.Players[0]);
  Check(data.DamageSources.Single(x=>x.Slot==necro.Slot&&x.Category=="weapon").Amount==8512,"bullet rollup excludes targets outside the verified opposing roster");
  Check(data.VerifiedNamedDamageSources&&data.NamedDamageSources.Any(s=>s.Slot==necro.Slot&&s.Category=="ability_necro_hauntingskull"&&s.Amount>0),"named damage retained separately without changing aggregate rollup");
 }
 static void Review(Screen fhd,Screen qhd,MatchSummary summary,MatchSummary partial,MatchSummary secondMatch){
  var prefs=new Settings{Language="en",Scout=new ScoutOptions{Network=false,AutoOpen=false}};prefs.Validate();
  L.Language="en";
  Player opened=null;
  using(var report=new SummaryWindow(summary,null,(window,p)=>opened=p,prefs)){
   Place(report,fhd,new Size(1470,1000));report.Show();Until(()=>report.Center.Recorded!=null);
   var center=report.Center;
   Capture(report,"05-summary-normal-fhd");
   center.SetCompact(true);Capture(report,"06-summary-compact-fhd");
   var board=Get<Control>(center,"board");Get<Control>(board,"sheet");
   Call(center,"Sort",6);Check(Get<int>(center,"sortColumn")==6,"compact table changes sorting");
   center.OpenPlayer(summary.Players[0]);Capture(report,"07-player-stats-fhd");
   var catalogue=Get<ReviewAssets>(center,"catalogue");Until(()=>catalogue.CatalogueRevision>0);
   Check(catalogue.DamageAbilities(center.Recorded.Player(summary.Players[0]),center.Recorded).Any(a=>a.ClassName=="ability_necro_hauntingskull"&&a.Hero==summary.Players[0].Hero),"exact hero and catalogue class link recorded ability damage even when ability_stats is absent");
   board.GetType().GetProperty("Offset").SetValue(board,400);Capture(report,"07b-player-analytics-fhd");board.GetType().GetProperty("Offset").SetValue(board,0);
   center.SelectComparison(summary.Players[6]);center.ShowRoute("graphs");Capture(report,"10-graphs-fhd");
   var sheet=Get<Control>(board,"sheet");
   var plots=(System.Collections.IList)Get<object>(sheet,"plots");
   Check(plots.Count>=6,"linked graph panels render known samples");
   var plot=plots[0];var area=Get<RectangleF>(plot,"Area");
   float unit=sheet.DeviceDpi/96f;
   Func<int,Point> location=t=>new Point((int)((area.X+area.Width*t/2310)*unit),(int)((area.Y+area.Height*.5f)*unit));
   var from=location(360);var to=location(900);
   var tip=(string)Call(sheet,"GraphTip",new MouseEventArgs(MouseButtons.None,0,from.X,from.Y,0));
   Check(tip.Contains("06:00"),"hover snaps to an exact recorded sample");
   var gap=location(80);
   var missing=(string)Call(sheet,"GraphTip",new MouseEventArgs(MouseButtons.None,0,gap.X,gap.Y,0));
   Check(missing.Contains("No recorded sample"),"graph gap is explicit");
   Call(sheet,"GraphDown",new MouseEventArgs(MouseButtons.Left,1,from.X,from.Y,0));
   Call(sheet,"GraphTip",new MouseEventArgs(MouseButtons.Left,0,to.X,to.Y,0));
   Call(sheet,"GraphUp");
   Check((int?)sheet.GetType().GetProperty("IntervalStart").GetValue(sheet)==360&&
    (int?)sheet.GetType().GetProperty("IntervalEnd").GetValue(sheet)==900,"graph interval is shared across plots");
   Capture(report,"10b-graphs-selection-fhd");
   board.GetType().GetProperty("GraphMetric").SetValue(board,8);Capture(report,"10c-team-graphs-fhd");
   board.GetType().GetProperty("GraphMetric").SetValue(board,0);
   center.ShowRoute("mvp");Capture(report,"08-mvp-fhd");center.ShowRoute("lanes");
   Until(()=>Get<ReviewCorridorObservation[]>(center,"corridorEvidence")!=null);
   var observations=Get<ReviewCorridorObservation[]>(center,"corridorEvidence");
   Console.WriteLine("Observed "+observations.Length+" unambiguous player-minute windows near mapped routes.");
   Check(observations.Length==68&&observations.All(a=>a.Samples>=28&&a.Minute>=1&&a.Minute<8),"real recorded dwell near versioned map routes");
   Capture(report,"09-lanes-fhd");
   board.GetType().GetProperty("Offset").SetValue(board,300);Capture(report,"09b-lane-economy-fhd");board.GetType().GetProperty("Offset").SetValue(board,0);
   Place(report,qhd,new Size(1530,1050));center.ShowRoute("replay");
   object replay=Get<object>(center,"replay"),map=Get<object>(replay,"map");
   Until(()=> (int)map.GetType().GetProperty("MapBuild").GetValue(map)==6860);
   Call(replay,"SetSecond",464,true);Capture(report,"13-replay-qhd");
   var slider=Get<Control>(replay,"slider");
   Func<int> playhead=()=> (int)slider.GetType().GetProperty("Value").GetValue(slider);
   var entries=Get<ReplaySequence>(replay,"sequence").Entries;
   Check(entries.Any(e=>e.Category==ReplayCategory.Objective)&&entries.Any(e=>e.Category==ReplayCategory.Combat),"objective and combat events come from real metadata");
   Until(()=>Get<ReplaySequence>(replay,"sequence").Entries.Any(e=>e.Category==ReplayCategory.Acquisition));
   entries=Get<ReplaySequence>(replay,"sequence").Entries;
   Check(entries.Any(e=>e.Category==ReplayCategory.Sale)&&entries.Where(e=>e.Item>0).All(e=>e.Actor!=null),"catalogue confirms acquisitions and sales");
   var markers=(System.Collections.IList)Get<object>(slider,"markers");
   Check(markers.Count>0&&markers.Count<=entries.Length,"visible timeline clusters actual recorded events");
   var marker=markers[0];var markerBox=Get<RectangleF>(marker,"Box");
   int eventTime=Get<ReplayEntry[]>(marker,"Events")[0].Second;
   Call(slider,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,(int)(markerBox.Left+markerBox.Width/2),(int)(markerBox.Top+markerBox.Height/2),0));
   Check(playhead()==eventTime,"clicking a timeline marker seeks to its logged time");
   var kill=entries.First(e=>e.Kill);
   Call(replay,"SelectEvent",kill);Check(playhead()==kill.Second&&ReferenceEquals(Get<ReplayEntry>(replay,"activeEvent"),kill),"exact kill is selected at its recorded time");
   Check(ReferenceEquals(map.GetType().GetProperty("Selected").GetValue(map),kill.Actor),"kill selects recorded attacker");
   Call(slider,"SelectRange",300,600);Check(Get<ReplayEntry[]>(replay,"shown").All(e=>e.Second>=300&&e.Second<=600),"range filters journal and timeline");
   Call(replay,"ToggleRange");
   Call(map,"ShowHeat",true);Check(Get<int[,]>(map,"heat").Cast<int>().Sum()>0,"real recorded samples produce heatmap");
   Capture(report,"13f-replay-heat-qhd");Call(map,"ShowHeat",false);
   var clashes=Get<ReplayClash[]>(replay,"clashes");Check(clashes.All(c=>c.Events.Length>=2&&c.End-c.Start<=25),"clash markers use bounded verified deaths");
   Call(replay,"SetSecond",464,true);
   var filter=Get<Control>(replay,"filter");
   Call(filter,"SetSelection",1);
   Check(Get<ReplayEntry[]>(replay,"shown").All(e=>e.Category==ReplayCategory.Combat),"timeline and journal filter combat");
   Call(filter,"SetSelection",0);
   var journal=Get<Control>(replay,"journal");journal.Refresh();
   Check((int)journal.GetType().GetProperty("RenderedRows").GetValue(journal)<30,"journal renders only its viewport");
   var canvas=(Control)map;
   Call(map,"ZoomAt",new Point(canvas.Width/2,canvas.Height/2),120);
   Check((float)map.GetType().GetProperty("Zoom").GetValue(map)>1,"cursor zoom magnifies the map");
   Call(replay,"SetFollow",true);
   Capture(report,"13b-replay-follow-qhd");
   Call(replay,"SetFollow",false);Call(map,"ResetCamera");
   Call(replay,"Jump",1);Check(playhead()>464,"recorded next event advances time");
   int initial=playhead();
   var process=Process.GetCurrentProcess();
   Func<int> paints=()=> (int)map.GetType().GetProperty("PaintCount").GetValue(map);
   int firstPaint=paints();var cpu=process.TotalProcessorTime;
   Call(replay,"Toggle");Wait(15000);process.Refresh();
   Console.WriteLine("Replay playing / 15 s: CPU {0:F1} ms, working set {1} MiB, map paints {2}.",(process.TotalProcessorTime-cpu).TotalMilliseconds,process.WorkingSet64/(1024*1024),paints()-firstPaint);
   Check(playhead()>initial,"play advances from wall time");
   Call(replay,"Toggle");int paused=playhead();firstPaint=paints();cpu=process.TotalProcessorTime;Wait(3000);process.Refresh();
   Console.WriteLine("Replay paused / 3 s: CPU {0:F1} ms, working set {1} MiB, map paints {2}.",(process.TotalProcessorTime-cpu).TotalMilliseconds,process.WorkingSet64/(1024*1024),paints()-firstPaint);
   Check(playhead()==paused&&paints()==firstPaint,"pause freezes the clock and map paints");
   Call(replay,"SetSecond",1000,true);Check(playhead()==1000,"seek keeps selected timestamp");
   Call(replay,"Toggle");center.ShowRoute("graphs");center.ShowRoute("replay");Wait(200);
   Check(playhead()==1000,"tab change stops background playback and retains seek position");
   Call(replay,"Toggle");report.WindowState=FormWindowState.Minimized;Wait(100);report.WindowState=FormWindowState.Normal;
   Check(playhead()==1000,"minimize pauses playback");
   summary.Players[0].Name="Очень длинное имя игрока и универсальный ник 🔥 " + new string('W',45);
   report.Size=new Size(1280,720);center.ShowRoute("replay");Call(replay,"SetSecond",465,true);Capture(report,"13c-replay-1280");
   var railPanel=Get<Panel>(replay,"side");
   Check(railPanel.Right<=((Control)replay).Width&&railPanel.Width>200,"replay side panel remains inside 1280px window");
   var selectedMap=(Player)map.GetType().GetProperty("Selected").GetValue(map);
   var rosterFilter=Get<Control>(replay,"roster");Check((int)rosterFilter.GetType().GetProperty("SelectedIndex").GetValue(rosterFilter)==Array.IndexOf(summary.Players,selectedMap),"roster and replay card remain consistent after route changes");
   report.WindowState=FormWindowState.Maximized;Wait(160);Capture(report,"13d-replay-maximized");
   report.WindowState=FormWindowState.Normal;
   map.GetType().GetMethod("Select",new[]{typeof(Player)}).Invoke(map,new object[]{summary.Players[0]});
   center.ShowRoute("graphs");
   Check(center.SelectedPlayer==summary.Players[0]&&center.ComparedPlayer==summary.Players[6]&&center.Compact,"selected players and display mode survive navigation");
   var processHandle=process.Handle;
   int beforeHandles=GetGuiResources(processHandle,0);
   for(int i=0;i<24;i++){
    center.ShowRoute(i%2==0?"compare":"replay");
    center.ShowRoute("graphs");Application.DoEvents();
   }
   GC.Collect();GC.WaitForPendingFinalizers();
   int afterHandles=GetGuiResources(processHandle,0);
   GC.KeepAlive(process);
   Check(beforeHandles>0&&afterHandles>0&&afterHandles<=beforeHandles+24,"repeated replay, graph and compare navigation has bounded GDI usage");
   Console.WriteLine("GDI handles before/after 48 route changes: {0}/{1}.",beforeHandles,afterHandles);
   center.ShowRoute("player");
   var commands=Get<FlowLayoutPanel>(center,"actions");commands.Controls.OfType<Button>().Single(b=>b.Text=="Open profile").PerformClick();
   Check(opened==summary.Players[0],"profile action returns exact player identity");
   report.UpdateSummary(secondMatch);center.ShowRoute("replay");
   Until(()=>center.Recorded!=null&&center.Positions!=null);
   Check(center.Recorded.Match==center.Positions.Match&&center.Recorded.Match==134319322&&center.SelectedPlayer!=summary.Players[0],
    "switching real matches pairs the correct clock, roster and position cache");
   L.Language="ru";Call(report,"Localize");Call(replay,"SetSecond",480,true);Capture(report,"13e-replay-second-match-ru");
   report.UpdateSummary(partial);center.ShowRoute("summary");Capture(report,"14-review-partial-qhd-ru");
   center.ShowRoute("replay");Capture(report,"15-replay-unavailable-qhd-ru");
   Check(center.Positions==null&&center.SelectedPlayer.AccountId==partial.Players[0].AccountId,"other match clears old replay and selected identity");
  }
 }
 static void Movement(){
  var set=new ReviewPositions{Interval=1,ResolutionX=100,ResolutionY=100};
  var track=new ReviewTrack{MinX=0,MaxX=100,MinY=0,MaxY=100,
   X=new[]{20,40,-1,80,90},Y=new[]{10,10,10,10,10},Health=new[]{100,100,100,100,0}};
  Check(ReplayMovement.At(set,track,.5,true,null).Value.X==30,"tween stays between consecutive observed positions");
  Check(ReplayMovement.At(set,track,.5,true,(a,b)=>b>=1).Value.X==20,"recorded death blocks tween");
  Check(ReplayMovement.At(set,track,1.75,true,null).Value.X==40&&!ReplayMovement.At(set,track,2.5,true,null).HasValue,"missing positions cannot be bridged");
  Check(!ReplayMovement.At(set,track,.75,true,(a,b)=>b>=.6).HasValue,"observed death hides an earlier position");
  Check(ReplayMovement.At(set,track,3.5,true,null).Value.X==80&&!ReplayMovement.At(set,track,4,true,null).HasValue,"health zero is not a position");
  Check(ReplayInsights.Heat(set,track,100,0,4).Cast<int>().Sum()==3,"heat counts only observed live positions");
  Check(ReplayInsights.Heat(set,track,100,1,2).Cast<int>().Sum()==1,"heat respects analysis interval and missing coordinates");
 }
 [STAThread] static void Main(string[] args){
  try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}
  Application.EnableVisualStyles();UiReview.Active=true;evidence=Path.GetFullPath(args[0]);Directory.CreateDirectory(evidence);
  string root=Path.Combine(evidence,"isolated");Directory.CreateDirectory(root);
  typeof(SettingsManager).GetField("Folder").SetValue(null,root);
  AssetLibrary.Import(args[2]);
  Movement();
  var raw=Read(args[1]);const long match=134924960;
  var record=new ReviewMetadataStore(root);
  var data=record.Remember(match,raw,CancellationToken.None);var replay=record.Positions(match);
  var report=ArchiveMatch.FromPublic(match,raw).Summary;
  foreach(var p in report.Players)p.Name="Player "+(p.Slot+1);
  ValidateReplay(report,data,replay);
  if(args.Length>5)Check(ReplayDemoHeader.Identify(File.ReadAllBytes(args[5]))==6860,"bounded actual demo header decodes build 6860");
  Check(record.Load(match,false,CancellationToken.None).Players.Length==12&&record.Positions(match).Tracks.Length==12,"offline cached reopen");
  Check(record.Remember(match+1,raw,CancellationToken.None)==null,"metadata for different match cannot overwrite cache");

  var partialRaw=Read(args[3]);var partialInfo=Json.Obj(Json.Get(Json.Obj(partialRaw),"match_info"));long another=Json.Number(partialInfo,"match_id").Value;
  var other=record.Remember(another,partialRaw,CancellationToken.None);
  Check(other!=null&&other.Players.Length==12,"second real match accepts correct identity");
  var partial=ArchiveMatch.FromPublic(another,partialRaw).Summary;
  foreach(var p in partial.Players)p.Name="Saved player "+(p.Slot+1);
  var reduced=new MatchSummary{MatchId="900000001",Source="local-capture",DurationSeconds=250,Players=new[]{new Player{
   SteamId="12345678",Name="Test fixture",Hero=12,HeroName=LocalSnapshot.HeroName(12),Team=2,Slot=0,Kills=2}}};
  Check(reduced.Rank().All(p=>!p.Score.HasValue),"partial fixture has no fabricated score");
  var screens=Screen.AllScreens.OrderBy(s=>s.Bounds.Width).ToArray();
  var roster=report.Players.Select(p=>new ScoutRow{Account=p.AccountId,Name=p.Name,Hero=p.Hero,Team=p.Team,Slot=p.Slot}).ToArray();
  Review(screens.First(),screens.Last(),report,reduced,partial);
  Navigation(screens.First(),screens.Last(),roster,root,args.Length>4?int.Parse(args[4]):0);
  Console.WriteLine("Passed "+checks+" checks, including native WinForms captures and recorded metadata.");
 }
}
