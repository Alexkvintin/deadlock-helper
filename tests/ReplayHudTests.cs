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
static class ReplayHudTests {
 const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static int checks;static string root;
 static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,Members).GetValue(o);}
 static object Call(object o,string name,params object[] args){return o.GetType().GetMethod(name,Members).Invoke(o,args);}
 static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);checks++;}
 static void Wait(Func<bool> predicate){var sw=Stopwatch.StartNew();while(!predicate()&&sw.ElapsedMilliseconds<15000){Application.DoEvents();Thread.Sleep(20);}Check(predicate(),"UI load timeout");}
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern int GetGuiResources(IntPtr p,int flag);
 sealed class TestWindow:Form{protected override bool ShowWithoutActivation{get{return true;}}}
 static void Capture(Form f,string filename){Application.DoEvents();f.Update();Check(GetForegroundWindow()!=f.Handle,"no focus capture");using(var bitmap=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bitmap,new Rectangle(0,0,f.Width,f.Height));bitmap.Save(Path.Combine(root,filename+".png"));}}
 static MatchSummary Metadata(string path){var raw=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path));long id=Json.Number(Json.Obj(Json.Get(Json.Obj(raw),"match_info")),"match_id").Value;new ReviewMetadataStore(SettingsManager.Folder).Remember(id,raw,CancellationToken.None);var match=ArchiveMatch.FromPublic(id,raw).Summary;foreach(var p in match.Players)p.Name="Player "+(p.Slot+1);return match;}
 static void Validate(ReplayDemoData full,MatchSummary match,ReviewAssets assets){
  Check(full.ItemCatalogue!=null&&full.ItemCatalogue.Count>100,"exact build catalog");
  var ids=full.Players.SelectMany(p=>p.Samples.Where(s=>s.Items!=null).SelectMany(s=>s.Items)).Distinct().ToArray();
  int shops=0,images=0,other=0,unknown=0;foreach(var id in ids){var item=full.RecordedItem(id,assets);if(item==null){unknown++;continue;}if(!item.Shop){other++;continue;}shops++;if(File.Exists(full.ItemIconPath(id,assets)))images++;}
  Check(shops>0&&images==shops&&unknown==0,"actual recorded item icons");
  int samples=0,deaths=0,damage=0,heal=0;foreach(var p in match.Players){var actor=full.Find(p);Check(actor!=null,"matching identity");foreach(var s in actor.Samples){var h=ReplayHealthState.At(full,actor,s.Second);if(h.Dead)deaths++;if(h.Health.HasValue)samples++;if(h.Health<h.Previous)damage++;if(h.Health>h.Previous)heal++;if(h.Dead)Check(s.Alive==false&&h.Health==s.Health,"death evidence without synthetic zero");}}
  Check(samples>10000&&damage>0&&heal>0&&deaths>0,"recorded health, deltas and deaths");
  Console.WriteLine("Match {0}, build {1}: shop icons {2}/{3}, other IDs {4}, unknown {5}; HP samples {6}, dead samples {7}, losses {8}, gains {9}",full.Match,full.Build,images,shops,other,unknown,samples,deaths,damage,heal);
 }
 [STAThread]static void Main(string[] args){
  root=Path.GetFullPath(args[0]);typeof(SettingsManager).GetField("Folder").SetValue(null,Path.Combine(root,"isolated"));typeof(SettingsManager).GetField("FilePath").SetValue(null,Path.Combine(SettingsManager.Folder,"settings.json"));UiReview.Active=true;Application.EnableVisualStyles();AssetLibrary.Import(args[1]);
  var settings=new Settings{Language="ru",Scout=new ScoutOptions{Network=false}};settings.Validate();L.Language="ru";ItemPresentation.Configure(settings);
  const long itemId=3633614685;Wait(()=>ItemPresentation.Name(itemId,"fallback")!="fallback");Wait(()=>ItemPresentation.Name(itemId,"fallback")!="Extra Health");string ru=ItemPresentation.Name(itemId,"fallback");settings.EnglishItemNames=true;ItemPresentation.Configure(settings);Check(ItemPresentation.Name(itemId,"fallback")=="Extra Health"&&L.Language=="ru","English official item name only");SettingsManager.Save(settings);Check(SettingsManager.Load().EnglishItemNames&&SettingsManager.Load().ReplayHealthPanels,"settings persisted");
  using(var window=new SettingsWindow(settings,()=>{},_=>{})){window.Text="Deadlock Helper by kvintin · v"+FileVersionInfo.GetVersionInfo(typeof(Settings).Assembly.Location).ProductVersion;window.StartPosition=FormStartPosition.Manual;window.Location=new Point(-16000,-16000);window.ShowInTaskbar=false;window.Show();window.SelectPage(0);Capture(window,"07-language-setting");window.Hide();}
  settings.EnglishItemNames=false;ItemPresentation.Configure(settings);Check(ItemPresentation.Name(itemId,"fallback")==ru,"Russian item name restored");
  var sampleDemo=new ReplayDemoData();var actor=new ReplayDemoData.Actor{Samples=new[]{new ReplayActorSample{Second=1,Health=100,MaxHealth=200,Alive=true},new ReplayActorSample{Second=2,Health=0,MaxHealth=200,Alive=false},new ReplayActorSample{Second=4,Health=0,MaxHealth=200,Alive=null}}};Check(!ReplayHealthState.At(sampleDemo,actor,0).Health.HasValue&&!ReplayHealthState.At(sampleDemo,actor,3).Health.HasValue&&!ReplayHealthState.At(sampleDemo,actor,4).Dead&&ReplayHealthState.At(sampleDemo,actor,2).Dead,"gaps and unconfirmed zero do not imply death");
  var a=Metadata(args[2]);var b=Metadata(args[3]);
  using(var f=new TestWindow{Location=new Point(-16000,-16000),StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Size=new Size(1480,930)})using(var review=new MatchReviewCenter(a,settings,null,null)){
   f.Controls.Add(review);f.Show();review.OpenReplay();var pane=Field<object>(review,"replay");var map=Field<object>(pane,"map");var assets=Field<ReviewAssets>(review,"catalogue");Wait(()=>Field<ReplayDemoData>(pane,"demo")!=null&&assets.CatalogueRevision>0);var full=Field<ReplayDemoData>(pane,"demo");Validate(full,a,assets);
   var left=Field<Control>(pane,"leftHealth");var right=Field<Control>(pane,"rightHealth");Check(Field<Player[]>(left,"players").Length==6&&Field<Player[]>(left,"players").All(p=>p.Team==2)&&Field<Player[]>(right,"players").All(p=>p.Team==3)&&Field<Player[]>(right,"players").Length==6,"6 x 6 ordered teams");
   Wait(()=>(int)map.GetType().GetProperty("MapBuild").GetValue(map)==full.Build);
   Call(pane,"SetSecond",650,true);Capture(f,"01-hud-fhd");
   var priorHealth=Field<ReplayHealthState[]>(left,"health").Select(h=>h.Health).ToArray();Call(pane,"SetSecond",660,true);Call(pane,"SetSecond",650,true);Check(Field<ReplayHealthState[]>(left,"health").Select(h=>h.Health).SequenceEqual(priorHealth),"rewind restores recorded HP");
   foreach(var panel in new[]{left,right}){var players=Field<Player[]>(panel,"players");var health=Field<ReplayHealthState[]>(panel,"health");Check(players.Select((p,i)=>health[i].Health==ReplayHealthState.At(full,full.Find(p),650).Health).All(x=>x),"panel HP matches selected second");}
   int beforePaint=(int)map.GetType().GetProperty("PaintCount").GetValue(map);Call(pane,"Toggle");var playback=Stopwatch.StartNew();var mapControl=(Control)map;using(var buffer=new Bitmap(mapControl.Width,mapControl.Height)){while(playback.ElapsedMilliseconds<2000){Application.DoEvents();mapControl.DrawToBitmap(buffer,new Rectangle(Point.Empty,buffer.Size));Thread.Sleep(65);}}Call(pane,"Pause");int afterPaint=(int)map.GetType().GetProperty("PaintCount").GetValue(map),at=(int)Field<object>(pane,"slider").GetType().GetProperty("Value").GetValue(Field<object>(pane,"slider"));Console.WriteLine("Map redraws in 2s: {0}; time {1}; working set {2} MiB",afterPaint-beforePaint,at,Process.GetCurrentProcess().WorkingSet64/(1024*1024));Check(at>=651&&afterPaint>beforePaint,"actual timer playback advances and redraws map");Call(pane,"SetSecond",650,true);
   var slider=Field<object>(pane,"slider");Call(pane,"ChooseHealth",a.Players[7],false);Check((int)slider.GetType().GetProperty("Value").GetValue(slider)==650,"select preserves time");Call(pane,"ChooseHealth",a.Players[7],true);Check(Field<bool>(pane,"following"),"double click follows selected player");Call(pane,"SetFollow",false);
   int start=GetGuiResources(Process.GetCurrentProcess().Handle,0);for(int i=0;i<48;i++){Call(pane,"ChooseHealth",a.Players[i%12],false);Call(pane,"SetSecond",650+i,true);Application.DoEvents();}GC.Collect();GC.WaitForPendingFinalizers();int end=GetGuiResources(Process.GetCurrentProcess().Handle,0);Check(end<=start+25,"GDI bounded");Console.WriteLine("GDI: {0} -> {1}",start,end);
   for(int i=0;i<30;i++){int second=650+i/3;Call(pane,"SetSecond",second,true);Call(left,"SetTime",second+(i%3)*.14,true);Call(right,"SetTime",second+(i%3)*.14,true);Capture(f,"frame-"+i.ToString("00"));}
   Call(pane,"ChooseHealth",a.Players[0],false);Call(pane,"SetSecond",650,true);var current=full.Sample(full.Find(a.Players[0]),650);var missing=current.Items.First(id=>File.Exists(full.ItemIconPath(id,assets)));string iconPath=full.ItemIconPath(missing,assets),saved=iconPath+".saved";File.Move(iconPath,saved);try{Field<Control>(pane,"card").Invalidate();Capture(f,"08-missing-icon");using(var images=new ProfileImages()){Check(images.Get(iconPath)==null,"offline missing icon");File.Copy(saved,iconPath);Check(images.Get(iconPath)!=null,"same path invalidates when image arrives");}File.Delete(iconPath);}finally{if(!File.Exists(iconPath))File.Move(saved,iconPath);else File.Delete(saved);}Field<Control>(pane,"card").Invalidate();Capture(f,"09-restored-icon");
   f.Size=new Size(1870,1080);Capture(f,"02-hud-qhd");f.Size=new Size(1240,720);Capture(f,"03-hud-compact");
   settings.ReplayJournalVisible=false;Call(pane,"ApplyHudSettings");Check(!Field<Control>(pane,"journal").Visible,"journal collapses");Capture(f,"04-journal-collapsed");settings.ReplayJournalVisible=true;Call(pane,"ApplyHudSettings");
   review.UpdateMatch(b);review.OpenReplay();Wait(()=>Field<ReplayDemoData>(pane,"demo")!=null&&Field<ReplayDemoData>(pane,"demo").Match.ToString()==b.MatchId);Validate(Field<ReplayDemoData>(pane,"demo"),b,assets);Call(pane,"SetSecond",520,true);f.Size=new Size(1480,930);Capture(f,"05-second-match");
   Call(pane,"SwitchToMetadata");Check(Field<ReplayDemoData>(pane,"demo")==null&&Field<ReplayHealthState[]>(left,"health").All(h=>!h.Health.HasValue),"metadata HP unknown");Capture(f,"06-metadata-unknown");f.Hide();
  }
  // Exercise the production downloader, not only the pre-populated public fixture.
  using(var online=new ReviewAssets()){online.Load(new long[0],true);Wait(()=>online.CatalogueRevision>0);string path=Path.Combine(HudAdvice.IconFolder,itemId+".png"),saved=path+".saved";File.Move(path,saved);try{online.RequestIcons(new[]{itemId,itemId});Wait(()=>File.Exists(path));using(var images=new ProfileImages())Check(images.Get(path)!=null,"official icon downloaded and decoded");}finally{if(!File.Exists(path))File.Move(saved,path);else File.Delete(saved);}}
  Console.WriteLine("Passed {0} Replay HUD checks.",checks);
 }
}
