using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeadlockOverlay;
using Microsoft.Web.WebView2.WinForms;

static class Ui17Tests {
 static int checks;
 static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static readonly CancellationToken None=CancellationToken.None;
 static void Check(bool valid,string title){if(!valid)throw new InvalidOperationException(title);checks++;}
 static T Get<T>(object value,string field){return (T)value.GetType().GetField(field,Private).GetValue(value);}
 static void Set(object value,string field,object data){value.GetType().GetField(field,Private).SetValue(value,data);}
 static object Call(object value,string method,params object[] args){return value.GetType().GetMethod(method,Private).Invoke(value,args);}
 static object Read(string path){return ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path));}
 static Dictionary<string,object> Row(params object[] values){
  var result=new Dictionary<string,object>();
  for(int i=0;i<values.Length;i+=2)result.Add((string)values[i],values[i+1]);return result;
 }
 sealed class OffscreenShell:Panel {
  readonly SceneBackdrop scene=new SceneBackdrop();
  readonly Settings settings;
  public OffscreenShell(Settings settings){this.settings=settings;}
  protected override void OnPaintBackground(PaintEventArgs e){scene.Paint(e.Graphics,ClientRectangle,settings,"background");}
  protected override void Dispose(bool disposing){if(disposing)scene.Dispose();base.Dispose(disposing);}
 }
 static void Capture(Control control,string path){
  control.CreateControl();control.PerformLayout();
  using(var bitmap=new Bitmap(control.Width,control.Height)){
   control.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(path);
   int distinct=Enumerable.Range(0,160).Select(i=>bitmap.GetPixel((i*71)%bitmap.Width,(i*13)%bitmap.Height).ToArgb()).Distinct().Count();
   Check(distinct>4,"visible offscreen surface "+Path.GetFileName(path));
  }
 }
 static void PumpUntil(Func<bool> finished,int milliseconds){
  var time=System.Diagnostics.Stopwatch.StartNew();
  while(!finished()&&time.ElapsedMilliseconds<milliseconds){Application.DoEvents();Thread.Sleep(10);}
  if(!finished())throw new TimeoutException("The hidden WebView2 did not finish within the test limit.");
 }
 static void Embedded(ScoutView scout,object payload){
  var type=typeof(ScoutView).Assembly.GetType("DeadlockOverlay.ProfileWebPane");
  using(var hidden=new Form())
  using(var pane=(IDisposable)Activator.CreateInstance(type,scout)){
   hidden.Controls.Add(scout);var keepOffscreen=hidden.Handle;var child=scout.Handle;
   try{
    Call(pane,"Queue");
    PumpUntil(()=>Get<bool>(pane,"ready")||Get<bool>(pane,"failed"),12000);
    var view=Get<WebView2>(pane,"view");
    Check(Get<bool>(pane,"ready")&&view.CoreWebView2.Source=="https://profile.deadlock-helper.invalid/index.html"&&
     !view.Visible&&!hidden.Visible,"actual embedded profile loaded with its owner hidden");
    view.CoreWebView2.PostWebMessageAsJson(ArchiveTransport.Serializer().Serialize(payload));
    Task<string> name=null;
    PumpUntil(()=>{
     if(name==null){name=view.CoreWebView2.ExecuteScriptAsync("document.getElementById('player-name')?.textContent ?? null");return false;}
     if(!name.IsCompleted)return false;
     if(name.GetAwaiter().GetResult()=="\"Ranked Profile\"")return true;
     name=null;return false;
    },4000);
    Check(!view.Visible&&hidden.Visible==false,"production bridge renders real payload without a visible window");
    bool attempted=false,requested=false;
    view.CoreWebView2.NavigationStarting+=(s,e)=>{if(e.Uri=="about:blank"){attempted=true;requested=!e.Cancel;}};
    view.CoreWebView2.Navigate("about:blank");
    PumpUntil(()=>attempted,3000);
    Check(!requested,"unapproved navigation rejected by the actual WebView2 host");
   }finally{hidden.Controls.Remove(scout);}
  }
 }
 static void Menus(string output){
  using(var window=new SettingsWindow(new Settings(),()=>{},_=>{})){
   var handle=window.Handle;
   Check(!window.Visible&&handle!=IntPtr.Zero,"hidden WinForms owner");
   int called=0;
   PopupMenu first=null;
   for(int i=0;i<120;i++){
    window.SelectPage(new[]{0,3,6,8,9,10,14}[i%7]);
    var menu=window.SteamCommands();if(first==null)first=menu;
    Check(ReferenceEquals(first,menu),"same popup after route change");
    menu.Add("Steam sign-in unavailable");menu.Add("Use local profile",()=>called++).PerformClick();
    Check(called==i,"action runs after native click callback");
    menu.Close();Application.DoEvents();
    Check(called==i+1&&menu.Count==2&&!window.Visible,"command delivered once to hidden owner");
   }
   var strip=Get<ContextMenuStrip>(first,"menu");
   strip.AutoSize=false;strip.Size=new Size(263,62);
   using(var bitmap=new Bitmap(strip.Width,strip.Height)){
    strip.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(output,"steam-menu.png"));
   }
   first.Reset();
   first.Add("A stale command",()=>called++).PerformClick();first.Dispose();Application.DoEvents();
   Check(called==120,"closed owner cannot execute a queued command");
  }
 }
 static Dictionary<string,object> Verified(string credential,long account=11){
  return Row("status","verified","account",account,"expires",DateTimeOffset.UtcNow.ToUnixTimeSeconds()+3600,"credential",credential);
 }
 static void Steam(string folder){
  const string origin="https://auth.invalid/";
  string id=new string('t',43),secret=new string('s',43),credential=new string('c',43);
  string ret=Uri.EscapeDataString(origin+"callback?state="+id), realm=Uri.EscapeDataString(origin);
  string select=Uri.EscapeDataString("http://specs.openid.net/auth/2.0/identifier_select");
  string url=SteamAccountClient.SteamEndpoint+"?openid.return_to="+ret+"&openid.realm="+realm+
   "&openid.ns="+Uri.EscapeDataString("http://specs.openid.net/auth/2.0")+"&openid.mode=checkid_setup&openid.identity="+select+"&openid.claimed_id="+select;
  Directory.CreateDirectory(folder);
  bool unavailable=false,partial=false,expired=false,opened=false;
  var client=new SteamAccountClient(origin,folder,(route,form,token)=>{
   token.ThrowIfCancellationRequested();
   if(route=="start")return Row("transaction",id,"secret",secret,"browser",url,"status","pending");
   if(route=="poll")return Verified(credential);
   if(unavailable)throw new IOException("controlled HTTP failure");
   if(partial)return Row("status","verified");
   return expired?Row("status","expired"):Verified(credential);
  });
  var saved=client.SignIn(_=>{},None,1).GetAwaiter().GetResult();
  client.Remember(saved);
  string file=Path.Combine(folder,"steam-confirmed-session.json");
  Check(File.Exists(file)&&!File.ReadAllText(file).Contains(credential),"credential encrypted at rest");
  unavailable=true;try{client.Restore(None);Check(false,"expected outage");}catch(IOException){Check(File.Exists(file),"saved credential survives outage");}
  unavailable=false;partial=true;try{client.Restore(None);Check(false,"expected partial response");}catch(IOException){Check(File.Exists(file),"saved credential survives partial response");}
  partial=false;Check(client.Restore(None).Account==11,"credential restored after outage");
  using(var cancel=new CancellationTokenSource()){
   var pending=client.SignIn(_=>{opened=true;cancel.Cancel();},cancel.Token,100);
   try{pending.GetAwaiter().GetResult();Check(false,"expected cancellation");}catch(OperationCanceledException){Check(opened&&File.Exists(file),"cancelled polling preserves session");}
  }
  using(var began=new ManualResetEventSlim(false))using(var finish=new ManualResetEventSlim(false)){
   var racing=new SteamAccountClient(origin,folder,(route,form,token)=>{
    if(route=="start")return Row("transaction",id,"secret",secret,"browser",url,"status","pending");
    if(route=="poll")return Verified(new string('r',43),12);
    began.Set();finish.Wait(token);return Row("status","expired");
   });
   var stale=Task.Run(()=>racing.Restore(None));
   Check(began.Wait(2000),"restore reached controlled server");
   try{racing.Remember(racing.SignIn(_=>{},None,1).GetAwaiter().GetResult());}finally{finish.Set();}
   Check(stale.GetAwaiter().GetResult()==null&&File.Exists(file),"old expiry cannot remove a newer credential");
  }
  expired=true;Check(client.Restore(None)==null&&!File.Exists(file),"confirmed expiry removes session");
 }
 static void Analytics(ScoutMatch[] history,Dictionary<long,ScoutMatchDetail> details,object global){
  Func<long,ScoutMatchDetail> find=id=>details.ContainsKey(id)?details[id]:null;
  var ranked=HeroAnalytics.Sample(history,76,4);
  Check(ranked.Length>0&&ranked.All(m=>m.Hero==76&&m.Mode==4)&&ranked.Select(m=>m.Id).Distinct().Count()==ranked.Length,"exact ranked hero sample");
  var stats=HeroAnalytics.Metrics(ranked,find);
  Check(stats.Single(m=>m.Key=="damage").Count==2,"only two real ranked final metadata records contribute damage");
  var a=ranked.Single(m=>m.Id==134924960);
  var d=details[a.Id];
  var early=HeroAnalytics.Early(a,d);
  Check(early.Select(s=>s.Second).SequenceEqual(new[]{180,360,540}),"reads exact minute checkpoints from public metadata");
  Check(early.All(s=>s.Souls.HasValue&&s.LastHits.HasValue&&s.Denies.HasValue&&s.Damage.HasValue),"recorded early economy and combat");
  Check(d.RosterWon==a.Won&&d.OpponentHeroes.Length==6,"verified opposing team and result");
  var actual=HeroAnalytics.Against(new[]{a,a},find);
  Check(actual.Length==6&&actual.All(m=>m.Matches==1&&m.Wins==1&&m.Evidence==0),"a repeat input does not double count");
  Check(HeroAnalytics.Against(new[]{a},_=>new ScoutMatchDetail{Match=a.Id,Hero=a.Hero,Seconds=a.Duration.Value}).Length==0,"missing roster stays missing");
  var enemy=d.OpponentHeroes[0];
  var ten=Enumerable.Range(1,10).Select(i=>new ScoutMatch{Id=i,Mode=4,Hero=76,Start=i,Duration=d.Seconds,Outcome=i<8?1:2}).ToArray();
  Func<long,ScoutMatchDetail> controlled=id=>new ScoutMatchDetail{Match=id,Hero=76,Seconds=d.Seconds,GameMode=1,MatchMode=4,RosterWon=id<8,OpponentHeroes=d.OpponentHeroes};
  Check(HeroAnalytics.Against(ten.Take(5),controlled).All(m=>m.Evidence==1),"five encounters are preliminary");
  var rate=HeroAnalytics.Against(ten,controlled).Single(m=>m.Hero==enemy);
  Check(rate.Evidence==2&&rate.Matches==10&&rate.Wins==7&&rate.Losses==3&&rate.Rate==70&&rate.Last==10,"ten encounters with proper rate and date");
  Check(HeroAnalytics.Against(ten,_=>d).Length==0,"unexpected metadata identity cannot attach to another match");
  Check(HeroAnalytics.ParseGlobal(global,76).Length>10&&HeroAnalytics.ParseGlobal(global,99999).Length==0,"independent global sample scoped to hero");
  Check(HeroAnalytics.RecentForm(ten,controlled).Length==0,"comparisons need two complete windows");
  Check(HeroAnalytics.Metrics(ranked,_=>null).Single(m=>m.Key=="damage").Value==null,"no zero filler for unknown damage");
  Console.WriteLine("Real match {0}: {1} confirmed opponents; early checkpoints {2}; Graves ranked final damage n={3}.",
   a.Id,actual.Length,string.Join("/",early.Select(s=>s.Second)),stats.Single(m=>m.Key=="damage").Count);
 }
 static void Evidence(string output,string input,object raw,ScoutMatch[] history,Dictionary<long,ScoutMatchDetail> records,object global){
  var state=new Settings{Scout=new ScoutOptions{AutoOpen=false,Network=false},VisualDarkness=58,VisualBlur=2};state.Validate();
  var source=ArchiveMatch.FromPublic(134924960,raw);
  foreach(var player in source.Summary.Players)player.Name="Player "+(player.Slot+1);
  long account=records.Values.First().Account;
  using(var service=new ScoutService(Path.Combine(output,"isolated","scout")))
  using(var shell=new SettingsWindow(state,()=>{},_=>{}))
  using(var scout=shell.Scout)
  using(var surface=new OffscreenShell(state){Size=new Size(1320,884)})
  using(var review=new ReviewDashboard(source.Summary){Width=1160}){
   shell.Size=new Size(1320,884);shell.SetStatus("Match #134924960 · saved data");
   scout.Parent.Controls.Remove(scout);scout.Dock=DockStyle.None;scout.Visible=true;
   var children=shell.Controls.Cast<Control>().ToArray();
   surface.SuspendLayout();
   foreach(var child in children){shell.Controls.Remove(child);surface.Controls.Add(child);}
   surface.ResumeLayout(true);
   scout.Options=state.Scout;scout.Service=service;scout.OpenSavedMatch=_=>{};
   scout.Rows=source.Summary.Players.Select(p=>new ScoutRow{Account=p.AccountId,Name=p.Name,Hero=p.Hero,Team=p.Team,Slot=p.Slot}).ToArray();
   scout.Phase="Saved Ranked match #134924960";scout.Size=new Size(1140,930);
   var profiles=Get<Dictionary<long,ScoutProfile>>(service,"profiles");
   profiles[account]=new ScoutProfile{Account=account,Fetched=DateTime.UtcNow,Loaded=true,Badge=51,History=history};
   Capture(surface,Path.Combine(output,"main.png"));
   Capture(scout,Path.Combine(output,"scout.png"));
   Capture(review,Path.Combine(output,"match-review.png"));
   scout.OpenHistorical(account,"Ranked Profile",76,historyLimit:30);
   var detail=Get<ScoutDetailService>(scout,"details");
   Check(detail!=null,"native profile details initialized without visible windows");
   var matches=Get<Dictionary<string,ScoutMatchDetail>>(detail,"matches");
   lock(Get<object>(detail,"gate"))foreach(var record in records.Values)matches[record.Account+"-"+record.Match]=record;
   int generation=Get<int>(scout,"profileGeneration");
   Call(scout,"WebCommand",Row("action","scope","generation",generation-1,"tab","heroes","hero",76,"mode",4,"limit",30));
   Check(Get<string>(scout,"analyticsTab")=="overview","stale bridge generation ignored");
   Call(scout,"WebCommand",Row("action","scope","generation",generation,"tab","file:///","hero",76,"mode",4,"limit",30));
   Check(Get<string>(scout,"analyticsTab")=="overview","unknown bridge route ignored");
   var states=new Dictionary<string,object>();
   foreach(var tab in new[]{"overview","heroes","playstyle","matchups","laning","history"}){
    Call(scout,"WebCommand",Row("action","scope","generation",generation,"tab",tab,"hero",tab=="overview"||tab=="history"?0:76,"mode",tab=="matchups"?4:0,"limit",30));
    if(tab=="matchups"){
     var types=typeof(ScoutView).GetNestedType("GlobalResult",BindingFlags.NonPublic);
     var result=Activator.CreateInstance(types,true);
     Set(result,"Data",global);Set(result,"At",DateTime.UtcNow);
     var rows=(System.Collections.IDictionary)Get<object>(scout,"globalResults");rows[4]=result;
    }
    var wait=System.Diagnostics.Stopwatch.StartNew();
    while(detail.IsLoading(account)&&wait.ElapsedMilliseconds<1200)Thread.Sleep(15);
    states[tab]=Call(scout,"WebSnapshot");
   }
   File.WriteAllText(Path.Combine(output,"profile-states.json"),ArchiveTransport.Serializer().Serialize(states));
   Embedded(scout,states["overview"]);
   using(var archive=new ArchiveWorkspace(new MatchArchive(output),new PlayerSearchService(),null,()=>false,null,null)){
    archive.Size=new Size(1120,760);archive.Dock=DockStyle.None;archive.Select(9);
    Set(archive,"candidates",new[]{new SteamPerson{Account=account,Name="Ranked Profile",TeamBadge=51}});
    Call(archive,"RenderPeople");Capture(archive,Path.Combine(output,"player-search.png"));
    archive.SetAccount(new SteamPerson{Account=account,Name="Ranked Profile"},"Local Linked Profile");
    Set(archive,"ready",true);Call(archive,"SetHistory",new MatchArchive.HistoryCache{Account=account,Rows=history,Updated=DateTime.UtcNow},null);
    archive.Select(8);Capture(archive,Path.Combine(output,"match-history.png"));
    archive.Select(10);Capture(archive,Path.Combine(output,"my-profile.png"));
   }
   shell.SelectPage(3);Capture(surface,Path.Combine(output,"settings.png"));
  }
  var media=Path.Combine(output,"media");Directory.CreateDirectory(media);
  foreach(string asset in Directory.GetFiles(Path.Combine(input,"visual"),"*.png"))File.Copy(asset,Path.Combine(media,Path.GetFileName(asset)),true);
  int main=ProfileHero.Leading(HeroAnalytics.Sample(history,limit:int.MaxValue)).Id;
  File.Copy(Path.Combine(input,"visual","local-art","hero-"+main+".png"),Path.Combine(media,"art.png"),true);
  File.Copy(Path.Combine(input,"visual","local-art","background.png"),Path.Combine(media,"city.png"),true);
 }
 [STAThread] static void Main(string[] args){
  UiReview.Active=true;L.Language="en";Application.EnableVisualStyles();
  string output=Path.GetFullPath(args[0]),input=Path.GetFullPath(args[1]);
  Directory.CreateDirectory(output);
  typeof(SettingsManager).GetField("Folder").SetValue(null,Path.Combine(output,"isolated"));
  AssetLibrary.Import(Path.Combine(input,"visual"));
  var metadata=Read(args[2]);
  var info=Json.Obj(Json.Get(Json.Obj(metadata),"match_info"));
  long account=((object[])Json.Get(info,"players")).Select(Json.Obj)
   .Where(p=>Json.Number(p,"hero_id")==76).Select(p=>Json.Number(p,"account_id").Value).Single();
  var history=((object[])Read(Path.Combine(input,"graves-history.json"))).Select(ScoutMatch.Parse).ToArray();
  var details=new Dictionary<long,ScoutMatchDetail>{{134924960,ScoutMatchDetail.Parse(metadata,134924960,account)}};
  foreach(var id in new[]{134319322L,133693392L})details[id]=ScoutMatchDetail.Parse(Read(Path.Combine(input,id+".json")),id,account);
  var global=Read(Path.Combine(input,"global-ranked.json"));
  Analytics(history,details,global);Steam(Path.Combine(output,"mock-steam"));Menus(output);Evidence(output,input,metadata,history,details,global);
  Console.WriteLine("Passed "+checks+" checks including 120 Steam menu cycles, session faults and actual public metadata.");
 }
}
