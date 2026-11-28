using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DeadlockOverlay;

static class HeroArtReviewTests {
 sealed class TestWindow:Form {protected override bool ShowWithoutActivation{get{return true;}}}
 static int checks;static string output;
 static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);checks++;}
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 static void Capture(Form form,string name){
  form.Refresh();Application.DoEvents();using(var b=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(b)){
   var dc=g.GetHdc();bool success;try{success=PrintWindow(form.Handle,dc,2);}finally{g.ReleaseHdc(dc);}
   if(!success||Enumerable.Range(0,350).Select(i=>b.GetPixel(i*37%b.Width,i*97%b.Height).ToArgb()).Distinct().Count()<=15){
    // PrintWindow can omit a freshly created off-screen child; render the same native control tree without activating it.
    form.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
   }
   Check(Enumerable.Range(0,350).Select(i=>b.GetPixel(i*37%b.Width,i*97%b.Height).ToArgb()).Distinct().Count()>15,"native capture "+name);
   b.Save(Path.Combine(output,name+".png"),ImageFormat.Png);
  }
 }
 static void Wait(Func<bool> ready){var limit=DateTime.UtcNow.AddSeconds(8);while(!ready()&&DateTime.UtcNow<limit){Application.DoEvents();Thread.Sleep(15);}Check(ready(),"cached metadata ready");}
 static MatchSummary Load(string file,string root){
  var raw=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(file));var info=Json.Obj(Json.Get(Json.Obj(raw),"match_info"));long id=Json.Number(info,"match_id").Value;
  Check(new ReviewMetadataStore(root).Remember(id,raw,CancellationToken.None)!=null,"real metadata");
  var summary=ArchiveMatch.FromPublic(id,raw).Summary;foreach(var p in summary.Players)p.Name="Player "+(p.Slot+1);return summary;
 }
 static void View(MatchSummary summary,string prefix){
  var settings=new Settings{Language="en",Scout=new ScoutOptions{Network=false,AutoOpen=false}};settings.Validate();
  using(var f=new TestWindow{Text="Deadlock Helper Match Review "+summary.MatchId,StartPosition=FormStartPosition.Manual,Location=new Point(-16000,-16000),Size=new Size(1480,980),ShowInTaskbar=false,TopMost=false})
  using(var center=new MatchReviewCenter(summary,settings,null,null)){
   f.Controls.Add(center);f.Show();Wait(()=>center.Recorded!=null);
   center.ShowRoute("summary");Capture(f,prefix+"-summary-fhd");center.ShowRoute("mvp");Capture(f,prefix+"-mvp-fhd");
   var heroes=summary.Players.OrderBy(p=>p.Team).ThenBy(p=>p.Hero).ToArray();
   #if !BASELINE
   Check(heroes.All(p=>HeroArtResolver.HasArt(p.Hero)),"every real participant has valid art");
   #endif
   foreach(var hero in heroes){center.OpenPlayer(hero);Capture(f,prefix+"-hero-"+hero.Hero+"-fhd");}
   var first=heroes.FirstOrDefault(p=>p.Hero==27)??heroes[0];var second=heroes.First(p=>p.Team!=first.Team);
   center.OpenPlayer(first);center.SelectComparison(second);center.ShowRoute("compare");Capture(f,prefix+"-compare-fhd");
   center.ShowRoute("replay");Wait(()=>center.Positions!=null);Capture(f,prefix+"-replay-fhd");
   f.Size=new Size(1920,1120);center.ShowRoute("mvp");Capture(f,prefix+"-mvp-qhd");center.OpenPlayer(first);Capture(f,prefix+"-player-qhd");center.ShowRoute("compare");Capture(f,prefix+"-compare-qhd");center.ShowRoute("replay");Capture(f,prefix+"-replay-qhd");center.ShowRoute("summary");Capture(f,prefix+"-summary-qhd");
   center.Hide();using(var detail=new PlayerDetailCanvas(summary,first){Dock=DockStyle.Fill}){f.Controls.Add(detail);detail.BringToFront();Capture(f,prefix+"-detail-qhd");
    #if !BASELINE
    foreach(float dpi in new[]{96f,120f,144f,192f}){detail.SetReviewDpi(dpi);Capture(f,prefix+"-detail-dpi-"+dpi);}
    #endif
   }
  }
 }
 #if !BASELINE
 static void Fallback(){
  int id=9999;using(var raw=new Bitmap(48,48)){using(var g=Graphics.FromImage(raw))g.Clear(Color.Red);raw.Save(Path.Combine(AssetLibrary.Folder,id+".png"));}
  Check(!HeroArtResolver.HasArt(id),"tiny icon is not large art");Check(HeroCatalog.IdForName("Yamato")==27,"canonical name fallback resolves ID");
  foreach(float ratio in new[]{1f,1.25f,1.5f,2f})using(var bm=new Bitmap((int)(180*ratio),(int)(180*ratio)))using(var g=Graphics.FromImage(bm)){
   g.ScaleTransform(ratio,ratio);HeroArtResolver.Draw(g,id,"Test",new RectangleF(0,0,180,180),HeroArtSize.Featured);
   int red=0;for(int x=0;x<bm.Width;x++){var c=bm.GetPixel(x,bm.Height/2);if(c.R>200&&c.G<30&&c.B<30)red++;}
   Check(red>=44&&red<=49,"fallback never inflated at DPI "+ratio);
   bm.Save(Path.Combine(output,"fallback-dpi-"+ratio+".png"));
  }
 }
 #endif
 [STAThread]static void Main(string[] args){UiReview.Active=true;L.Language="en";Application.EnableVisualStyles();output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);string root=Path.Combine(output,"isolated");Directory.CreateDirectory(root);typeof(SettingsManager).GetField("Folder").SetValue(null,root);AssetLibrary.Import(args[1]);
  var foreground=GetForegroundWindow();View(Load(args[2],root),"134924960");View(Load(args[3],root),"134319322");
  #if !BASELINE
  Fallback();
  if(args.Length>4&&args[4]=="--online"){
   int hero=10;if(!HeroArtResolver.HasArt(hero)){HeroArtResolver.Request(new[]{hero},false);Check(!File.Exists(HeroArtResolver.CardPath(hero)),"offline request does not download");UiReview.Active=false;HeroArtResolver.Request(new[]{hero,hero},true);Wait(()=>File.Exists(HeroArtResolver.CardPath(hero)));Check(HeroArtResolver.HasArt(hero),"worker saved and promoted actual public card");UiReview.Active=true;}
  }
  #endif
  Check(GetForegroundWindow()==foreground,"original foreground window unchanged");Console.WriteLine("Passed "+checks+" checks: nonactivating real WinForms windows, two matches, 100/125/150/200% card scale.");
 }
}
