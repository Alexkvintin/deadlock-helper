using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Web;
using DeadlockOverlay;

static class MatchArchiveTests {
 static int checks;
 static readonly BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
 static void Check(bool value,string label){if(!value)throw new InvalidOperationException(label);checks++;}
 static Control CardList(ArchiveWorkspace view,string name){return (Control)typeof(ArchiveWorkspace).GetField(name,Hidden).GetValue(view);}
 static IList CardRows(Control view,string name){return (IList)view.GetType().GetField(name).GetValue(view);}
 static Dictionary<string,object> D(params object[] pairs){
  var result=new Dictionary<string,object>();for(int i=0;i<pairs.Length;i+=2)result[(string)pairs[i]]=pairs[i+1];return result;
 }
 static MatchSummary Local(long match,long owner,DateTime when){
  return new MatchSummary{MatchId=match.ToString(),Players=Enumerable.Range(1,12).Select(i=>new Player{SteamId=i.ToString(),Local=i==owner,
    Slot=i-1,Team=i<=6?2:3,Hero=i+1,HeroName=LocalSnapshot.HeroName(i+1),Name=i==1?new string('M',65):"Player "+i,Damage=1000+i,
    Kills=i,Assists=2}).ToArray(),Captured=when,OwnerAccount=owner,RecordedPhase="PostGame",Source="local-capture",DurationSeconds=1800,WinningTeam=2};
 }
 static Dictionary<string,object> HistoryLine(long id,long account,int mode=4){
  return D("match_id",id,"account_id",account,"hero_id",2,"start_time",DateTimeOffset.UtcNow.ToUnixTimeSeconds()-id,
   "match_duration_s",1800,"match_mode",mode,"game_mode",1,"player_kills",17,"player_deaths",0,"player_assists",4,"net_worth",26000,
   "ranked_display_badge",71,"ranked_delta",-12,"player_match_outcome",1);
 }
 static void Archive(string root,string fixture){
  var source=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(fixture));
  var id=Json.Number(Json.Obj(Json.Get(Json.Obj(source),"match_info")),"match_id").Value;
  int fetches=0;
  var publicRows=Enumerable.Range(1,62).Select(i=>HistoryLine(i,1)).Concat(new[]{HistoryLine(63,6)}).ToArray();
  Func<string,CancellationToken,object> transport=(path,token)=>{
   token.ThrowIfCancellationRequested();fetches++;
   return path.Contains("/metadata")?source:publicRows;
  };
  var library=new MatchArchive(root,transport);
  var first=Local(1,1,DateTime.UtcNow.AddDays(-1));first.Save();library.Record(first);
  var next=Local(2,6,DateTime.UtcNow);next.Save();library.Record(next);
  var ended=Local(9,1,DateTime.UtcNow);ended.ResultIsAbandoned=true;ended.Save();library.Record(ended);
  var distinct=new MatchArchive(root,transport).LoadLocal(CancellationToken.None);
  Check(distinct.Length==2&&distinct.Any(r=>r.Id==1)&&Path.IsPathRooted(distinct[0].Summary.SavedPath),"old completed match survives another match and restart");
  Check(distinct.All(r=>r.Id!=9),"abandoned match is excluded");
  var cached=library.History(1,false,CancellationToken.None);
  Check(cached.Rows.Length==62&&cached.Rows.All(r=>r.Id!=63),"history rejects other accounts");
  var pages=MatchArchive.Merge(1,distinct,cached.Rows);
  Check(pages.Length==62&&pages.Take(30).Count()==30&&pages.Skip(30).Take(30).Count()==30,"30-row pagination and deduplication");
  var combined=pages.Single(r=>r.Id==1);
  Check(combined.Own.AccountId==1&&combined.Value(0)==1&&combined.Value(1)==0&&combined.Value(3)==26000,"field provenance merges own identity, zero and missing metrics");
  Check(combined.ValueSource(0)=="Local report"&&combined.ValueSource(1)=="Online history","source of each total");
  Check(MatchArchive.Merge(0,distinct,cached.Rows).Length==0&&MatchArchive.Merge(6,distinct,new ScoutMatch[0]).Single().Id==2,"guest and account ownership isolation");
  library.History(1,false,CancellationToken.None);Check(fetches==1,"fresh history avoids additional network calls");
  var stored=library.Details(id,CancellationToken.None);Check(fetches==2,"one selected metadata request");
  Check(stored.Id==id&&stored.FullRoster&&stored.KnownTotals==12&&stored.Mode==4&&stored.Summary.Players.Any(p=>p.RankBadge>0),"verified real Ranked roster and totals");
  var restarted=new MatchArchive(root,(path,token)=>{throw new IOException("fixture network failure");});
  Check(restarted.CachedHistory(1).Rows.Length==62&&restarted.Details(id,CancellationToken.None).Summary.Players.Length==12,"online cache usable offline");
  try{restarted.History(1,true,CancellationToken.None);throw new InvalidOperationException("Expected no connection");}catch(IOException){}
  Check(restarted.CachedHistory(1).Rows.Length==62,"provider failure retains valid history");
  var partial=ArchiveMatch.FromPublic(4,D("match_info",D("match_id",4,"players",new[]{D("account_id",1,"team",0,"hero_id",2)})));
  Check(partial.Summary.Players.Length==1&&!partial.FullRoster&&partial.KnownTotals==0,"no placeholder players or statistics");
  Check(ArchiveMatch.FromPublic(123,source)==null,"metadata belonging to a different match ignored");
  var notes=new PlayerMemory(Path.Combine(root,"player-memory.json"));
  var selected=stored.Summary.Players.First(p=>p.AccountId>0);
  notes.SaveNote(new PersonalNote{Account=selected.AccountId,Name="fixture player",Text="Historical note",Tags=new[]{new PersonalTag{Name="Lane",Color=0x1666cc}}});
  Check(new PlayerMemory(Path.Combine(root,"player-memory.json")).Note(selected.AccountId).Text=="Historical note","note on historical participant is persisted");
 }
 static void Search(){
  int calls=0;string request="";
  var service=new PlayerSearchService((path,token)=>{
   calls++;request=path;token.ThrowIfCancellationRequested();
   if(path.Contains("search_query=unknown"))return new object[0];
   return new object[]{D("account_id",19,"personaname","misa","profileurl","https://steamcommunity.com/id/actualalias/","matches_played_last_30d",0),
    D("account_id",17,"personaname","misa","profileurl","https://steamcommunity.com/id/misa/","last_team_avg_badge",71)};
  });
  Func<string,SteamPerson[]> lookup=raw=>service.Search(SteamQuery.Parse(raw),true,CancellationToken.None);
  Check(lookup("misa").Length==2&&request.Contains("min_matches_played_last_30d=0"),"ambiguous nickname supports inactive players");
  Check(lookup("misa")[0].Account==19&&calls==1,"search cache");
  Check(lookup("17").Single().Account==17&&request.Contains("account_ids=17"),"Account ID direct lookup");
  Check(lookup((SteamQuery.Base+19).ToString()).Single().Account==19,"SteamID64 direct lookup");
  Check(lookup("https://steamcommunity.com/profiles/"+(SteamQuery.Base+17)+"/").Single().Account==17,"canonical profile URL");
  Check(lookup("https://steamcommunity.com/id/actualalias/").Single().Account==19,"vanity is checked separately from nickname");
  Check(lookup("https://steamcommunity.com/id/otheralias/").Length==0&&lookup("unknown").Length==0,"no guesses for missing profiles");
  Check(SteamQuery.Parse("https://steamcommunity.com@example.org/id/misa")==null&&SteamQuery.Parse("https://steamcommunity.com/profiles/17/")==null&&SteamQuery.Parse("0")==null,"invalid links and IDs");
  Check(lookup("17").Single().RecentGames==null&&lookup("17").Single().TeamBadge==71,"partial activity remains unavailable");
  using(var cancel=new CancellationTokenSource()){
   cancel.Cancel();try{service.Search(SteamQuery.Parse("misa"),true,cancel.Token);throw new InvalidOperationException("Canceled result");}
   catch(OperationCanceledException){Check(true,"cancelled search never publishes a cached result");}
  }
  var decorated=string.Concat(Enumerable.Repeat("e\u0301",18))+"x";
  Check(SteamPerson.ShortName(decorated)==string.Concat(Enumerable.Repeat("e\u0301",17))+"…","trim preserves combining marks");
  var emoji="\U0001F469\u200D\U0001F4BB";
  Check(SteamPerson.ShortName(string.Concat(Enumerable.Repeat(emoji,19)))==string.Concat(Enumerable.Repeat(emoji,17))+"…","trim preserves joined emoji");
 }
 static void Steam(string root){
  const string origin="https://login.example.org/";
  var id=new string('a',43);var secret=new string('b',43);var key=new string('c',43);
  long expiry=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+3600;
  string callback=origin+"callback?state="+id;
  string ns="http://specs.openid.net/auth/2.0";
  string url=SteamAccountClient.SteamEndpoint+"?openid.ns="+Uri.EscapeDataString(ns)+"&openid.mode=checkid_setup&openid.return_to="+Uri.EscapeDataString(callback)+
   "&openid.realm="+Uri.EscapeDataString(origin)+"&openid.identity="+Uri.EscapeDataString(ns+"/identifier_select")+"&openid.claimed_id="+Uri.EscapeDataString(ns+"/identifier_select");
  bool revoked=false,failing=false;
  string state="verified";
  Func<string,string,CancellationToken,Dictionary<string,object>> dispatch=(route,body,token)=>{
   token.ThrowIfCancellationRequested();
   if(failing)throw new IOException("fixture backend offline");
   if(route=="start")return D("status","pending","transaction",id,"secret",secret,"browser",url);
   var p=HttpUtility.ParseQueryString(body);
   if(route=="poll"&&p["secret"]==secret&&p["transaction"]==id)return D("status",state,"credential",key,"account",17,"expires",expiry);
   if(route=="session"&&p["credential"]==key&&!revoked)return D("status","verified","account",17,"expires",expiry);
   if(route=="logout"&&p["credential"]==key)revoked=true;
   return D("status","expired");
  };
  var client=new SteamAccountClient(origin,root,dispatch);
  int browsers=0;Action<string> show=address=>{if(address==url)browsers++;};
  var confirmed=client.SignIn(show,CancellationToken.None,0).GetAwaiter().GetResult();
  Check(confirmed.Account==17&&browsers==1,"confirmation received only from configured service");
  client.Remember(confirmed);
  Check(!File.ReadAllText(Path.Combine(root,"steam-confirmed-session.json")).Contains(key),"session encrypted at rest");
  var relaunched=new SteamAccountClient(origin,root,dispatch);
  Check(relaunched.Restore(CancellationToken.None).Account==17,"relaunch validates session with backend");
  failing=true;try{relaunched.Restore(CancellationToken.None);throw new InvalidOperationException("Expected unavailable backend");}catch(IOException){}
  Check(File.Exists(Path.Combine(root,"steam-confirmed-session.json")),"unavailable backend does not discard protected session");
  failing=false;
  relaunched.Revoke(confirmed,CancellationToken.None);Check(revoked&&relaunched.Restore(CancellationToken.None)==null,"revocation and local removal");
  state="cancelled";Check(client.SignIn(show,CancellationToken.None,0).GetAwaiter().GetResult()==null,"cancelled browser flow");
  url=url.Replace("https://steamcommunity.com","https://evil.example");
  try{client.SignIn(show,CancellationToken.None,0).GetAwaiter().GetResult();throw new InvalidOperationException("Expected malicious URL rejection");}catch(IOException){}
  Check(browsers==2&&!new SteamAccountClient("http://localhost",root,dispatch).Ready,"no unverified browser origin or localhost flow");
 }
 static void Headless(string root,string fixture){
  UiReview.Active=true;L.Language="en";Application.EnableVisualStyles();
  var settings=new Settings{Scout=new ScoutOptions{Network=false,AutoOpen=false}};
  using(var form=new SettingsWindow(settings,()=>{},_=>{})){
   var archive=new MatchArchive(root,(path,token)=>{throw new InvalidOperationException("Unexpected network");});
   var notes=new PlayerMemory(Path.Combine(root,"player-memory.json"));
   var browser=new ArchiveWorkspace(archive,new PlayerSearchService(),notes,()=>false,null,null);
   form.AttachArchive(browser);
   typeof(ArchiveWorkspace).GetField("ready",Hidden).SetValue(browser,true);
   var cache=archive.CachedHistory(1);var roster=archive.LoadLocal(CancellationToken.None);
   typeof(ArchiveWorkspace).GetField("local",Hidden).SetValue(browser,roster);
   browser.SetAccount(new SteamPerson{Account=1,Name=new string('A',45)},"Local Linked Profile");
   typeof(ArchiveWorkspace).GetField("ready",Hidden).SetValue(browser,true);
   typeof(ArchiveWorkspace).GetMethod("SetHistory",Hidden).Invoke(browser,new object[]{cache,null});
   var list=CardList(browser,"historyList");
   var self=CardList(browser,"ownList");
   Check(CardRows(list,"Items").Count==30&&CardRows(self,"Items").Count==30,"headless personal/archived history page sizes");
   long opened=0;bool replay=false;
   typeof(ArchiveWorkspace).GetField("DirectMatch",Hidden).SetValue(browser,(Action<long,bool>)((idValue,replayValue)=>{opened=idValue;replay=replayValue;}));
   var row=(ListViewItem)CardRows(list,"Items")[0];
   list.GetType().GetMethod("SelectItem").Invoke(list,new object[]{row});
   typeof(ArchiveWorkspace).GetMethod("OpenChosen",Hidden).Invoke(browser,new object[]{list,true});
   Check(opened==((ArchiveEntry)row.Tag).Id&&replay,"history route opens exact match directly in replay");
   typeof(ArchiveWorkspace).GetMethod("OpenChosen",Hidden).Invoke(browser,new object[]{list,false});
   Check(opened==((ArchiveEntry)row.Tag).Id&&!replay,"history route opens exact match review directly");
   var raw=ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(fixture));
   long id=Json.Number(Json.Obj(Json.Get(Json.Obj(raw),"match_info")),"match_id").Value;
   typeof(ArchiveWorkspace).GetMethod("RenderRoster",Hidden).Invoke(browser,new object[]{ArchiveMatch.FromPublic(id,raw)});
   var rosterList=CardList(browser,"rosterList");
   Check(CardRows(rosterList,"Items").Count==12&&CardRows(rosterList,"Groups").Count==2,"headless view shows both historical teams");
   browser.Parent.Controls.Remove(browser);browser.Dock=DockStyle.None;
   using(browser){
   float previousScale=1f;
   foreach(var size in new[]{new Size(1280,720),new Size(1920,1080),new Size(2560,1440)})foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
    browser.Scale(new SizeF(scale/previousScale,scale/previousScale));previousScale=scale;
    browser.Size=new Size(size.Width-(int)(185*scale),size.Height-(int)(148*scale));browser.CreateControl();
    browser.Select(scale<1.5f?8:10);
    browser.PerformLayout();
    using(var bmp=new Bitmap(browser.Width,browser.Height)){
     browser.DrawToBitmap(bmp,new Rectangle(Point.Empty,browser.Size));
     if(size.Width==1280&&scale==1f)bmp.Save(Path.Combine(root,"archive-fhd.png"));
     if(size.Width==1280&&scale==2f)bmp.Save(Path.Combine(root,"personal-profile-compact.png"));
     Check(bmp.GetPixel(10,10).ToArgb()!=bmp.GetPixel(10,bmp.Height-5).ToArgb(),"headless viewport renders populated child surfaces");
    }
    Check(browser.Width>0&&browser.Height>0&&!form.Visible,"offscreen rendering stays within display viewport");
   }
   }
  }
 }
 static void SearchSwitch(string root){
  using(var entered=new ManualResetEventSlim(false))using(var release=new ManualResetEventSlim(false)){
   var fake=new PlayerSearchService((path,token)=>{
    if(path.Contains("search_query=older")){entered.Set();release.Wait(TimeSpan.FromSeconds(3));return new object[]{D("account_id",19,"personaname","older")};}
    return new object[]{D("account_id",17,"personaname","current")};
   });
   using(var browser=new ArchiveWorkspace(new MatchArchive(root),fake,null,()=>true,null,null)){
    browser.Select(9);browser.CreateControl();
    var method=typeof(ArchiveWorkspace).GetMethod("SearchNow",Hidden);
    browser.SetQuery("older");method.Invoke(browser,null);
    Check(entered.Wait(TimeSpan.FromSeconds(2)),"earlier query started");
    browser.SetQuery("current");method.Invoke(browser,null);
    var results=CardRows(CardList(browser,"peopleList"),"Items");
    var clock=DateTime.UtcNow.AddSeconds(2);
    while(results.Count==0&&DateTime.UtcNow<clock){Application.DoEvents();Thread.Sleep(10);}
    Check(results.Count==1&&((SteamPerson)((ListViewItem)results[0]).Tag).Account==17,"latest query results appear");
    release.Set();
    for(int i=0;i<10;i++){Thread.Sleep(10);Application.DoEvents();}
    Check(results.Count==1&&((SteamPerson)((ListViewItem)results[0]).Tag).Account==17,"late result does not replace selection");
   }
  }
 }
 [STAThread] static void Main(string[] args){
  string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
  typeof(SettingsManager).GetField("Folder").SetValue(null,root);
  L.Language="en";
  Steam(root);Search();Archive(root,args[1]);Headless(root,args[1]);SearchSwitch(root);
  Console.WriteLine("Archive, Search, My Profile and Steam checks passed: "+checks);
 }
}
