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
  Check(data.Damage.Any(d=>d.Amount>0),"recorded damage matrix loaded");
 }
 static void Review(Screen fhd,Screen qhd,MatchSummary summary,MatchSummary partial){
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
   center.SelectComparison(summary.Players[6]);center.ShowRoute("graphs");Capture(report,"10-graphs-fhd");
   center.ShowRoute("mvp");Capture(report,"08-mvp-fhd");center.ShowRoute("lanes");
   Until(()=>Get<ReviewCorridorObservation[]>(center,"corridorEvidence")!=null);
   var observations=Get<ReviewCorridorObservation[]>(center,"corridorEvidence");
   Console.WriteLine("Observed "+observations.Length+" unambiguous player-minute windows near mapped routes.");
   Check(observations.Length==68&&observations.All(a=>a.Samples>=28&&a.Minute>=1&&a.Minute<8),"real recorded dwell near versioned map routes");
   Capture(report,"09-lanes-fhd");
   Place(report,qhd,new Size(1530,1050));center.ShowRoute("replay");
   object replay=Get<object>(center,"replay"),map=Get<object>(replay,"map");
   Until(()=> (int)map.GetType().GetProperty("MapBuild").GetValue(map)==6860);
   Call(replay,"SetSecond",464,true);Capture(report,"13-replay-qhd");
   var slider=Get<RangeSlider>(replay,"slider");Call(replay,"Jump",1);Check(slider.Value>464,"recorded next event advances time");
   int initial=slider.Value;
   var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;
   Call(replay,"Toggle");Wait(1200);
   Console.WriteLine("1.2 s native replay window, process CPU "+(process.TotalProcessorTime-cpu).TotalMilliseconds+" ms, working set "+(process.WorkingSet64/(1024*1024))+" MiB.");
   Check(slider.Value>initial,"play advances from wall time");
   Call(replay,"Toggle");int paused=slider.Value;Wait(180);Check(slider.Value==paused,"pause freezes the clock");
   Call(replay,"SetSecond",1000,true);Check(slider.Value==1000,"seek keeps selected timestamp");
   Call(replay,"Toggle");center.ShowRoute("graphs");center.ShowRoute("replay");Wait(200);
   Check(slider.Value==1000,"tab change stops background playback and retains seek position");
   center.ShowRoute("graphs");
   Check(center.SelectedPlayer==summary.Players[0]&&center.ComparedPlayer==summary.Players[6]&&center.Compact,"selected players and display mode survive navigation");
   center.ShowRoute("player");
   var commands=Get<FlowLayoutPanel>(center,"actions");commands.Controls.OfType<Button>().Single(b=>b.Text=="Open profile").PerformClick();
   Check(opened==summary.Players[0],"profile action returns exact player identity");
   L.Language="ru";report.UpdateSummary(partial);center.ShowRoute("summary");Capture(report,"14-review-partial-qhd-ru");
   center.ShowRoute("replay");Capture(report,"15-replay-unavailable-qhd-ru");
   Check(center.Positions==null&&center.SelectedPlayer.AccountId==partial.Players[0].AccountId,"other match clears old replay and selected identity");
  }
 }
 [STAThread] static void Main(string[] args){
  try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}
  Application.EnableVisualStyles();UiReview.Active=true;evidence=Path.GetFullPath(args[0]);Directory.CreateDirectory(evidence);
  string root=Path.Combine(evidence,"isolated");Directory.CreateDirectory(root);
  typeof(SettingsManager).GetField("Folder").SetValue(null,root);
  AssetLibrary.Import(args[2]);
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
  Review(screens.First(),screens.Last(),report,reduced);
  Navigation(screens.First(),screens.Last(),roster,root,args.Length>4?int.Parse(args[4]):0);
  Console.WriteLine("Passed "+checks+" checks, including native WinForms captures and recorded metadata.");
 }
}
