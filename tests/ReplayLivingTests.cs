using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DeadlockOverlay;

static class ReplayLivingTests {
 const BindingFlags Members=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
 static int checks;
 static string root;
 static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,Members).GetValue(o);}
 static object Call(object o,string name,params object[] args){return o.GetType().GetMethod(name,Members).Invoke(o,args);}
 static void Check(bool pass,string label){if(!pass)throw new InvalidOperationException(label);checks++;}
 static void Wait(Func<bool> test,int ms=6000){var clock=Stopwatch.StartNew();while(!test()&&clock.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(15);}Check(test(),"timed out waiting for replay UI");}
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern int GetGuiResources(IntPtr process,int flag);
 sealed class ReviewWindow:Form {protected override bool ShowWithoutActivation{get{return true;}}}
 static void Capture(Form f,string name){
  Application.DoEvents();Check(GetForegroundWindow()!=f.Handle,"offscreen window remains inactive");f.Update();using(var bitmap=new Bitmap(f.Width,f.Height)){
   f.DrawToBitmap(bitmap,new Rectangle(0,0,f.Width,f.Height));
   Check(Enumerable.Range(0,320).Select(i=>bitmap.GetPixel(i*41%bitmap.Width,i*73%bitmap.Height).ToArgb()).Distinct().Count()>15,"native image "+name);
   bitmap.Save(Path.Combine(root,name+".png"));
  }
 }
 static MatchSummary Metadata(string path){
  var raw=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path));
  long id=Json.Number(Json.Obj(Json.Get(Json.Obj(raw),"match_info")),"match_id").Value;
  Check(new ReviewMetadataStore(SettingsManager.Folder).Remember(id,raw,CancellationToken.None)!=null,"metadata cached");
  var match=ArchiveMatch.FromPublic(id,raw).Summary;
  foreach(var p in match.Players)p.Name="Player "+(p.Slot+1);
  return match;
 }
 static void ExpectFailure(Action action,string expected){try{action();throw new InvalidOperationException("unexpected success");}catch(ReplayProviderException e){Check(e.Code==expected,"provider error "+e.Code+" when expecting "+expected);}}
 static void Validate(ReplayDemoData demo,MatchSummary match){
  Check(demo.Match.ToString()==match.MatchId&&demo.Build>0&&demo.Players.Length==12,"demo identity and roster");
  Check(demo.Players.All(p=>p.Samples.Length>600)&&match.Players.All(p=>demo.Find(p)!=null),"all Steam/hero/team identities linked");
  Check(demo.Objects.Any(p=>p.Layer=="neutral")&&demo.Objects.Any(p=>p.Layer=="sinner")&&demo.Objects.Any(p=>p.Layer=="objective"),"real world tracks present");
  Check(demo.Events.Any(e=>e.Kind=="kill")&&demo.Events.Any(e=>e.Kind=="assist")&&demo.Events.Any(e=>e.Kind=="purchase")&&demo.Events.Any(e=>e.Kind=="sinner_hit"&&e.Actor>0),"typed events linked");
  Check(demo.Events.Where(e=>e.Kind=="neutral_lost").All(e=>e.Evidence==1&&e.Actor==0),"no inferred neutral killer");
  Check(demo.Events.Where(e=>e.Kind=="bonus").All(e=>e.Object==""&&e.Actor>0),"stat changes have no guessed source object");
  Check(demo.Events.Where(e=>e.Kind=="breakable_broken"||e.Kind=="buff_broken").All(e=>e.Actor==0&&e.Evidence==1),"no guessed breakable killer");
  var machine=demo.Objects.First(o=>o.Layer=="sinner"&&o.Samples.Any(p=>p.Status==1)&&o.Samples.Last().Second>o.Samples[0].Second);
  Check(machine.At(machine.Samples[0].Second-1)==null&&machine.At(machine.Samples[0].Second)==machine.Samples[0],"object appears only at first observation");
  Console.WriteLine("{0}: build {1}, {2} players, {3} objects, {4} events, {5}",demo.Match,demo.Build,demo.Players.Length,demo.Objects.Length,demo.Events.Length,string.Join(", ",demo.Events.GroupBy(e=>e.Kind).OrderBy(g=>g.Key).Select(g=>g.Key+"="+g.Count())));
 }
 static void Ui(MatchSummary a,MatchSummary b){
  var options=new Settings{Language="en",Scout=new ScoutOptions{Network=false}};options.Validate();
  using(var f=new ReviewWindow{Location=new Point(-16000,-16000),StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Size=new Size(1480,930)})
  using(var review=new MatchReviewCenter(a,options,null,null)){
   try{
   var process=Process.GetCurrentProcess();var foreground=GetForegroundWindow();f.Controls.Add(review);f.Show();review.OpenReplay();
   object pane=Field<object>(review,"replay"),map=Field<object>(pane,"map"),slider=Field<object>(pane,"slider");
   Wait(()=>Field<ReplayDemoData>(pane,"demo")!=null);
   var data=Field<ReplayDemoData>(pane,"demo");
   Wait(()=> (int)map.GetType().GetProperty("MapBuild").GetValue(map)==data.Build);
   var sequence=Field<ReplaySequence>(pane,"sequence");var hit=sequence.Entries.First(e=>e.Demo!=null&&e.Demo.Kind=="sinner_hit"&&e.Actor!=null);
   review.OpenReplay(hit.Actor,hit.Second);
   Check((int)slider.GetType().GetProperty("Value").GetValue(slider)==hit.Second,"event deep link clock");
   Call(pane,"SelectEvent",hit);Capture(f,"01-sinner-action-fhd");
   int savedSecond=(int)slider.GetType().GetProperty("Value").GetValue(slider);
   var selected=map.GetType().GetProperty("Selected").GetValue(map);
   f.Hide();Application.DoEvents();f.Show();Application.DoEvents();
   Check((int)slider.GetType().GetProperty("Value").GetValue(slider)==savedSecond&&ReferenceEquals(selected,map.GetType().GetProperty("Selected").GetValue(map)),"hide/show profile return preserves time and hero");
   Check((int)Field<object>(pane,"filter").GetType().GetProperty("SelectedIndex").GetValue(Field<object>(pane,"filter"))==5,"profile return preserves hero filter");
   int count=(int)map.GetType().GetProperty("PaintCount").GetValue(map);
   var idle=Stopwatch.StartNew();while(idle.ElapsedMilliseconds<380){Application.DoEvents();Thread.Sleep(15);}
   Check((int)map.GetType().GetProperty("PaintCount").GetValue(map)==count,"no animation while paused");
   Call(pane,"Toggle");var playing=Stopwatch.StartNew();long renderAt=0;
   using(var screenFrame=new Bitmap(((Control)map).Width,((Control)map).Height))while(playing.ElapsedMilliseconds<2100){Application.DoEvents();Thread.Sleep(15);if(playing.ElapsedMilliseconds>=renderAt){((Control)map).DrawToBitmap(screenFrame,((Control)map).ClientRectangle);renderAt=playing.ElapsedMilliseconds+100;}}
   Call(pane,"Toggle");
   Check((int)slider.GetType().GetProperty("Value").GetValue(slider)>=savedSecond+1,"full replay advances in real time");process.Refresh();
   Console.WriteLine("2 s playback/offscreen sampling: {0} map paints; working set {1} MiB",(int)map.GetType().GetProperty("PaintCount").GetValue(map)-count,process.WorkingSet64/(1024*1024));
   var machine=data.Objects.Single(o=>o.Id==hit.Demo.Object);
   var reset=machine.Samples.FirstOrDefault(s=>s.Second>hit.Second&&s.Status==0&&s.Health==s.Maximum);
   f.Size=new Size(1870,1080);Call(pane,"SetSecond",hit.Second+15,true);Capture(f,"02-world-qhd");
   f.Size=new Size(1240,720);Capture(f,"03-world-compact");
   f.Size=new Size(1480,930);var spent=machine.Samples.First(s=>s.Status==1);Call(pane,"SetSecond",spent.Second,true);Capture(f,"04-sinner-spent");
   if(reset!=null){Call(pane,"SetSecond",reset.Second,true);Capture(f,"05-sinner-reset");}
   int frames=40;
   for(int i=0;i<frames;i++){Call(pane,"SetSecond",Math.Max(0,spent.Second-25)+i,true);f.Update();using(var bitmap=new Bitmap(f.Width,f.Height)){
    f.DrawToBitmap(bitmap,new Rectangle(0,0,f.Width,f.Height));bitmap.Save(Path.Combine(root,"frame-"+i.ToString("00")+".png"));}}
   Call(map,"SetLayer","locations",true);Capture(f,"07-configured-positions");Call(map,"SetLayer","locations",false);
   Call(Field<object>(pane,"filter"),"SetSelection",8);var prop=sequence.Entries.First(e=>e.Demo!=null&&e.Demo.Kind=="buff_broken");Call(pane,"SelectEvent",prop);Capture(f,"08-buff-event");
   int prior=GetGuiResources(process.Handle,0);
   for(int i=0;i<24;i++){
    review.OpenReplay(a.Players[i%12],hit.Second+i);review.ShowRoute(i%2==0?"player":"graphs");Application.DoEvents();
   }
   GC.Collect();GC.WaitForPendingFinalizers();int after=GetGuiResources(process.Handle,0);
   Check(prior>0&&after<=prior+24,"resource bound after 48 tab/hero transitions");
   Console.WriteLine("GDI objects over 48 route transitions: {0} -> {1}",prior,after);
   review.UpdateMatch(b);review.OpenReplay();Wait(()=>Field<ReplayDemoData>(pane,"demo")!=null&&Field<ReplayDemoData>(pane,"demo").Match.ToString()==b.MatchId);
   Console.WriteLine("Second full demo attached");
   Wait(()=>review.Recorded!=null&&review.Positions!=null&&Field<ReviewPositions>(pane,"metadataPositions")!=null);
   L.Language="ru";Call(review,"Localize");Call(pane,"SetSecond",520,true);Capture(f,"06-second-match-ru");
   Console.WriteLine("Second replay rendered");
   Call(pane,"SwitchToMetadata");Check(Field<ReplayDemoData>(pane,"demo")==null&&Field<ReviewPositions>(pane,"positions")!=null,"metadata fallback after demo");
   Check(GetForegroundWindow()!=f.Handle,"validation window did not take foreground");
   Console.WriteLine(GetForegroundWindow()==foreground?"Original foreground unchanged":"Foreground changed externally during validation; test window never selected");
   Console.WriteLine("Replay UI assertions passed; closing window");
   f.Hide();Application.DoEvents();
   }catch(Exception ex){Console.WriteLine("UI failure: "+ex);throw;}
  }
 }
 [STAThread]static void Main(string[] args){
  root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
  string isolated=Path.Combine(root,"isolated");Directory.CreateDirectory(isolated);
  typeof(SettingsManager).GetField("Folder").SetValue(null,isolated);
  UiReview.Active=true;L.Language="en";Application.EnableVisualStyles();
  AssetLibrary.Import(args[1]);
  var a=Metadata(args[2]);var b=Metadata(args[3]);var provider=new ReplayDataProvider(isolated);
  long idA=long.Parse(a.MatchId),idB=long.Parse(b.MatchId);
  Action<string> trace=s=>Console.WriteLine(s);
  if(args.Length>6&&args[6]=="--public"){
   var found=provider.Load(idB,null,true,CancellationToken.None,trace);Validate(found,b);
   Check(provider.Cached(idB)!=null,"public demo saved");Console.WriteLine("Passed {0} public lookup checks.",checks);return;
  }
  var first=provider.Load(idA,args[4],true,CancellationToken.None,trace);Validate(first,a);
  var second=provider.Load(idB,args[5],true,CancellationToken.None,trace);Validate(second,b);
  int stages=0;
  provider.Load(idA,args[4],false,CancellationToken.None,_=>stages++);
  Check(stages==1,"identical file uses cached parse after hash");
  Check(provider.Load(idA,null,false,CancellationToken.None,_=>{}).Build==first.Build,"offline cached replay");
  ExpectFailure(()=>provider.Load(1,args[4],false,CancellationToken.None,_=>{}),"wrong-match");
  string bad=Path.Combine(root,"invalid.dem");File.WriteAllBytes(bad,new byte[32]);
  ExpectFailure(()=>provider.Load(idA,bad,false,CancellationToken.None,_=>{}),"format");
  using(var cancel=new CancellationTokenSource()){
   cancel.Cancel();try{provider.Load(idA,args[4],false,cancel.Token,_=>{});throw new InvalidOperationException("cancel ignored");}catch(OperationCanceledException){checks++;}
  }
  Check(provider.Cached(idA)!=null,"failed import retained cached demo");
  Ui(a,b);
  Console.WriteLine("Passed {0} living replay checks.",checks);
 }
}
