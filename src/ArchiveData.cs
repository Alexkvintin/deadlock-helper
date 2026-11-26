using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DeadlockOverlay {
 public sealed class ArchiveTransport {
  static readonly SemaphoreSlim gate=new SemaphoreSlim(1);
  static DateTime retry;
  static bool rateLimited;
  public sealed class CooldownException:IOException { public CooldownException():base("Public API rate limit"){} }
  public static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=24*1024*1024,RecursionLimit=100};}
  public static object Get(string path,CancellationToken token){
   gate.Wait(token);
   try{
    if(DateTime.UtcNow<retry){if(rateLimited)throw new CooldownException();throw new IOException("Public API temporarily unavailable");}
    return Serializer().DeserializeObject(System.Text.Encoding.UTF8.GetString(Download(new Uri("https://api.deadlock-api.com"+path),token,24*1024*1024,true)));
   }finally{gate.Release();}
  }
  public static byte[] Download(Uri uri,CancellationToken token,int limit,bool api=false,string body=null){
   token.ThrowIfCancellationRequested();
   ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
   var request=(HttpWebRequest)WebRequest.Create(uri);
   request.AllowAutoRedirect=false;request.Timeout=10000;request.ReadWriteTimeout=10000;request.UserAgent="DeadlockHelper/1.5";
   using(token.Register(()=>request.Abort()))try{
    if(body!=null){request.Method="POST";request.ContentType="application/x-www-form-urlencoded";var data=System.Text.Encoding.UTF8.GetBytes(body);request.ContentLength=data.Length;using(var output=request.GetRequestStream())output.Write(data,0,data.Length);}
    using(var response=(HttpWebResponse)request.GetResponse())using(var stream=response.GetResponseStream())using(var data=new MemoryStream()){
     if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Unexpected response");
     byte[] buffer=new byte[8192];int size;
     while((size=stream.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();if(data.Length+size>limit)throw new IOException("Response too large");data.Write(buffer,0,size);}
     return data.ToArray();
    }
   }catch(WebException e){
    using(var response=e.Response as HttpWebResponse)if(response!=null&&api){
     int code=(int)response.StatusCode;
     if(code==429||code==503||code==504){
      rateLimited=code==429;retry=ScoutService.RetryAt(response.Headers["Retry-After"],DateTime.UtcNow);
     }
     token.ThrowIfCancellationRequested();
     if(code==429)throw new CooldownException();
     if(code==404&&uri.AbsolutePath=="/v1/players/steam-search"){
      using(var stream=response.GetResponseStream())if(stream!=null){
       var buffer=new byte[4096];int length=0,count;
       while(length<buffer.Length&&(count=stream.Read(buffer,length,buffer.Length-length))>0)length+=count;
       try{
        var result=Json.Obj(Serializer().DeserializeObject(System.Text.Encoding.UTF8.GetString(buffer,0,length)));
        if(Json.Number(result,"status")==404&&Json.Str(result,"error")=="No Steam profiles found.")return System.Text.Encoding.UTF8.GetBytes("[]");
       }catch(ArgumentException){}catch(InvalidOperationException){}
      }
     }
    }
    token.ThrowIfCancellationRequested();throw;
   }
  }
  public static T Read<T>(string path,int limit) where T:class{
   try{return File.Exists(path)&&new FileInfo(path).Length<=limit?Serializer().Deserialize<T>(File.ReadAllText(path)):null;}
   catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
   catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
  }
  public static void Write<T>(string path,T value){
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllText(temp,Serializer().Serialize(value));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
   finally{if(File.Exists(temp))File.Delete(temp);}
  }
 }

 public sealed class ArchiveMatch {
  public long Id,Owner,Start;
  public int Mode;
  public MatchSummary Summary;
  public DateTime Updated;
  public bool FullRoster{get{return Summary!=null&&Summary.Players.Count(p=>p.Team==2)==6&&Summary.Players.Count(p=>p.Team==3)==6;}}
  public int KnownTotals{get{return Summary==null?0:Summary.Players.Count(p=>p.Damage.HasValue&&p.ObjectDamage.HasValue&&p.Healing.HasValue&&p.Souls.HasValue&&p.Kills.HasValue&&p.Deaths.HasValue&&p.Assists.HasValue);}}
  public static ArchiveMatch FromPublic(long id,object value,MatchIntelligence reviewed=null){
   var header=Json.Obj(Json.Get(Json.Obj(value),"match_info"));
   if(id<=0||Json.Number(header,"match_id")!=id)return null;
   var duration=Json.Number(header,"duration_s");
   var winning=Json.Number(header,"winning_team");
   var candidates=(Json.Get(header,"players") as object[]??new object[0]).Select(Json.Obj).Where(p=>Json.Number(p,"team")<=1&&Json.Number(p,"hero_id")>0&&Json.Number(p,"hero_id")<=100000).ToArray();
   if(candidates.Length>12)return null;
   var players=new List<Player>();
   foreach(var row in candidates){
    long account=Json.Number(row,"account_id")??0;
    if(account>uint.MaxValue||account>0&&candidates.Count(p=>Json.Number(p,"account_id")==account)>1)continue;
    int hero=(int)Json.Number(row,"hero_id").Value;
    var cached=reviewed==null?null:reviewed.Players.FirstOrDefault(p=>p.Account==account&&p.Hero==hero&&p.Team==Json.Number(row,"team")+2);
    var detail=account>0?(cached==null?ScoutMatchDetail.Parse(value,id,account):cached.Detail):null;
    var rank=Json.Obj(Json.Get(row,"player_rank_data"));
    var player=new Player{Slot=players.Count,SteamId=account>0?account.ToString(CultureInfo.InvariantCulture):"",
     Team=(int)Json.Number(row,"team").Value+2,Hero=hero,HeroName=LocalSnapshot.HeroName(hero),HeroSource="public-metadata",HeroObserved=DateTime.UtcNow,
     Name=Json.Str(row,"player_name"),RankBadge=(int?)(Json.Number(rank,"initial_display_rank")??Json.Number(rank,"ranked_display_badge")),
     HistoricalWinStreak=(int?)Json.Number(rank,"initial_win_streak"),
     Damage=detail!=null&&detail.Available?detail.Damage:null,ObjectDamage=detail!=null&&detail.Available?detail.Objectives:null,
     Healing=detail!=null&&detail.Available?detail.Healing:null,Kills=Json.Number(row,"kills"),Deaths=Json.Number(row,"deaths"),
     Assists=Json.Number(row,"assists"),Souls=Json.Number(row,"net_worth")};
    players.Add(player);
   }
   var now=DateTime.UtcNow;
   return new ArchiveMatch{Id=id,Start=Json.Number(header,"start_time")??0,Mode=(int)(Json.Number(header,"match_mode")??0),Updated=now,
    Summary=new MatchSummary{MatchId=id.ToString(CultureInfo.InvariantCulture),Players=players.ToArray(),Source="archive-public",
     WinningTeam=winning<=1?(int?)winning+2:null,DurationSeconds=duration>0&&duration<=14400?duration:null,Captured=now,
     MatchStartUnix=Json.Number(header,"start_time"),Mode=(int)(Json.Number(header,"match_mode")??0),Reason="Public match metadata"}};
  }
 }

 public sealed class ArchiveEntry {
  public readonly long Id;
  public readonly ScoutMatch Online;
  public readonly ArchiveMatch Local;
  public readonly Player Own;
  public readonly double? LocalImpact;
  public ArchiveEntry(long id,ScoutMatch online,ArchiveMatch local,long account){
   Id=id;Online=online;Local=local;
   Own=local==null?null:local.Summary.Players.SingleOrDefault(p=>p.AccountId==account);
   if(Own!=null)LocalImpact=local.Summary.Rank().FirstOrDefault(p=>ReferenceEquals(p.Player,Own)).Score;
  }
  bool Compatible{get{return Own!=null&&(Online==null||Online.Hero==0||Own.Hero==0||Online.Hero==Own.Hero);}}
  public int Hero{get{return Own!=null&&Own.Hero>0?Own.Hero:Online==null?0:Online.Hero;}}
  public int Mode{get{return Local!=null&&(Local.Mode==1||Local.Mode==4)?Local.Mode:Online==null?0:Online.Mode;}}
  public long Start{get{return Local!=null&&Local.Start>0?Local.Start:Online!=null&&Online.Start>0?Online.Start:Local==null?0:new DateTimeOffset(Local.Summary.Captured.ToUniversalTime()).ToUnixTimeSeconds();}}
  public long? Duration{get{return Local!=null&&Local.Summary.DurationSeconds.HasValue?Local.Summary.DurationSeconds:Online==null?null:(long?)Online.Duration;}}
  public bool? Won{get{return Own!=null&&Local.Summary.WinningTeam.HasValue?(bool?)(Own.Team==Local.Summary.WinningTeam):Online==null?null:Online.Won;}}
  public int? RankDelta{get{return Online!=null&&(Own==null||Compatible)?Online.Delta:null;}}
  public long? Value(int metric){
   long? local=Own==null?null:metric==0?Own.Kills:metric==1?Own.Deaths:metric==2?Own.Assists:metric==3?Own.Souls:Own.RankBadge;
   return local??(Online==null||Own!=null&&!Compatible?null:metric==0?Online.Kills:metric==1?Online.Deaths:metric==2?Online.Assists:metric==3?Online.Souls:Online.Badge);
  }
  public string ValueSource(int metric){
   if(!Value(metric).HasValue)return ScoutProfileData.Missing;
   long? local=Own==null?null:metric==0?Own.Kills:metric==1?Own.Deaths:metric==2?Own.Assists:metric==3?Own.Souls:Own.RankBadge;
   return local.HasValue?L.Choose("Local report","Локальный отчёт"):L.Choose("Online history","Публичная история");
  }
  public string Sources{get{return Local!=null&&Online!=null?L.Choose("Local + online","Локально + онлайн"):Local!=null?L.Choose("Local","Локально"):L.Choose("Online","Онлайн");}}
 }

 public sealed class MatchArchive {
  public sealed class HistoryCache {public long Account;public int Version;public DateTime Updated;public ScoutMatch[] Rows;}
  public sealed class LocalIndex {public long Id,Owner;public string Report;public DateTime Updated;}
  readonly string folder,summaries,scoutCache;
  readonly object disk=new object();
  readonly Func<string,CancellationToken,object> get;
  readonly ReviewMetadataStore intelligence;
  public MatchArchive(string root,Func<string,CancellationToken,object> fetch=null){
   folder=Path.Combine(root,"match-archive");summaries=Path.Combine(root,"summaries");scoutCache=Path.Combine(root,"scout-cache");get=fetch??ArchiveTransport.Get;intelligence=new ReviewMetadataStore(root,get);
  }
  string FileFor(string prefix,long id){return Path.Combine(folder,prefix+id.ToString(CultureInfo.InvariantCulture)+".json");}
  public ArchiveMatch[] LoadLocal(CancellationToken token){
   var byId=new Dictionary<long,ArchiveMatch>();
   if(Directory.Exists(folder))foreach(var file in new DirectoryInfo(folder).EnumerateFiles("local-*.json").OrderByDescending(f=>f.LastWriteTimeUtc).Take(300)){
    token.ThrowIfCancellationRequested();
    var entry=ArchiveTransport.Read<LocalIndex>(file.FullName,4096);
    if(entry==null||entry.Id<=0||entry.Owner<=0||entry.Report==null||
     entry.Report!=Path.GetFileName(entry.Report)||!entry.Report.StartsWith(entry.Id+"-",StringComparison.Ordinal)||!entry.Report.EndsWith(".json",StringComparison.Ordinal))continue;
    var match=ReadLocal(Path.Combine(summaries,entry.Report));
    if(match!=null&&match.Id==entry.Id&&match.Owner==entry.Owner)byId[match.Id]=match;
   }
   if(Directory.Exists(summaries))foreach(var file in new DirectoryInfo(summaries).EnumerateFiles("*.json").OrderByDescending(f=>f.LastWriteTimeUtc).Take(300)){
    token.ThrowIfCancellationRequested();
    long id;int separator=file.Name.IndexOf('-');
    if(separator<=0||!long.TryParse(file.Name.Substring(0,separator),out id)||byId.ContainsKey(id))continue;
    var match=ReadLocal(file.FullName);
    if(match!=null&&match.Id==id)byId[id]=match;
   }
   return byId.Values.OrderByDescending(m=>m.Summary.Captured).Take(300).ToArray();
  }
  public void Record(MatchSummary summary){
   long id;if(summary==null||summary.Source!="local-capture"||summary.OwnerAccount<=0||summary.ResultIsAbandoned||!long.TryParse(summary.MatchId,out id))return;
   var name=string.IsNullOrWhiteSpace(summary.SavedPath)?null:Path.GetFileNameWithoutExtension(summary.SavedPath)+".json";
   if(name!=null&&name.StartsWith(id+"-",StringComparison.Ordinal)&&File.Exists(Path.Combine(summaries,name)))
    Store(FileFor("local-",id),new LocalIndex{Id=id,Owner=summary.OwnerAccount,Report=name,Updated=DateTime.UtcNow},"local-",300);
  }
  static ArchiveMatch ReadLocal(string path){
   var summary=ArchiveTransport.Read<MatchSummary>(path,256*1024);long id;
   if(summary==null||summary.Source!="local-capture"||summary.ResultIsAbandoned||!long.TryParse(summary.MatchId,out id))return null;
   if(!summary.WinningTeam.HasValue&&!LocalSnapshot.Ended(summary.RecordedPhase)&&
    (summary.Reason==null||summary.Reason.IndexOf("completed",StringComparison.OrdinalIgnoreCase)<0&&summary.Reason.IndexOf("заверш",StringComparison.OrdinalIgnoreCase)<0))return null;
   var html=Path.ChangeExtension(path,".html");summary.SavedPath=File.Exists(html)?html:null;
   var match=new ArchiveMatch{Id=id,Start=summary.MatchStartUnix??0,Mode=summary.Mode,Owner=summary.OwnerAccount,Summary=summary,Updated=summary.Captured};
   return Valid(match)?match:null;
  }
  static bool Valid(ArchiveMatch match){
   return match!=null&&match.Id>0&&match.Summary!=null&&match.Summary.MatchId==match.Id.ToString(CultureInfo.InvariantCulture)&&
    match.Summary.Players!=null&&match.Summary.Players.Length>0&&match.Summary.Players.Length<=12&&
    match.Summary.Players.All(p=>p!=null&&(p.Team==2||p.Team==3))&&match.Summary.Players.GroupBy(p=>p.Team).All(g=>g.Count()<=6)&&match.Summary.Players.Select(p=>p.Slot).Distinct().Count()==match.Summary.Players.Length&&
    (match.Owner==0||match.Summary.Players.Count(p=>p.AccountId==match.Owner)==1)&&
    !match.Summary.Players.Where(p=>p.AccountId>0).GroupBy(p=>p.AccountId).Any(g=>g.Count()>1);
  }
  void Store<T>(string path,T value,string prefix,int max){
   lock(disk)try{
    ArchiveTransport.Write(path,value);
    foreach(var old in new DirectoryInfo(folder).EnumerateFiles(prefix+"*.json").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(max))old.Delete();
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  public HistoryCache CachedHistory(long account){
   var value=ArchiveTransport.Read<HistoryCache>(FileFor("history-",account),8*1024*1024);
   var scout=ScoutService.ReadCachedProfile(scoutCache,account);
   if(value!=null&&value.Account==account&&value.Rows!=null&&value.Updated<=DateTime.UtcNow){
    if(scout!=null&&scout.Loaded&&scout.Fetched>value.Updated)return new HistoryCache{Account=account,Version=Math.Max(value.Version,scout.HistoryVersion),Updated=scout.Fetched,Rows=ScoutService.MergeHistory(value.Rows,scout.History)};
    return value;
   }
   return scout!=null&&scout.Loaded?new HistoryCache{Account=account,Version=scout.HistoryVersion,Updated=scout.Fetched,Rows=scout.History}:new HistoryCache{Account=account,Rows=new ScoutMatch[0]};
  }
  public HistoryCache History(long account,bool refresh,CancellationToken token){
   var cached=CachedHistory(account);
   if(!refresh&&cached.Version==1&&(DateTime.UtcNow-cached.Updated).TotalMinutes<15)return cached;
   var reply=get("/v1/players/"+account+"/match-history",token) as object[];
   if(reply==null)throw new IOException("History unavailable");
   var verified=ScoutService.ReadHistory(reply,account);
   if(verified.Length==0&&cached.Rows.Length>0)return cached;
   token.ThrowIfCancellationRequested();
   cached=new HistoryCache{Account=account,Version=1,Updated=DateTime.UtcNow,Rows=ScoutService.MergeHistory(cached.Rows,verified)};
   Store(FileFor("history-",account),cached,"history-",16);
   return cached;
  }
  public ArchiveMatch Details(long match,CancellationToken token){
   var file=FileFor("public-",match);
   var cached=CachedDetails(match);
   if(Valid(cached)&&(DateTime.UtcNow-cached.Updated).TotalMinutes<(cached.FullRoster?1440:5))return cached;
   try{
    var raw=get("/v1/matches/"+match+"/metadata",token);
    var details=intelligence.Remember(match,raw,token);
    var parsed=ArchiveMatch.FromPublic(match,raw,details);token.ThrowIfCancellationRequested();
    if(!Valid(parsed)||Valid(cached)&&(cached.FullRoster&&!parsed.FullRoster||cached.KnownTotals>parsed.KnownTotals))return Valid(cached)?cached:null;
    Store(file,parsed,"public-",80);return parsed;
   }catch(IOException){token.ThrowIfCancellationRequested();if(Valid(cached))return cached;throw;}
    catch(WebException){token.ThrowIfCancellationRequested();if(Valid(cached))return cached;throw;}
  }
  public ArchiveMatch CachedDetails(long match){
   var cached=ArchiveTransport.Read<ArchiveMatch>(FileFor("public-",match),256*1024);
   if(!Valid(cached)||cached.Id!=match||cached.Summary.Source!="archive-public")return null;
   cached.Summary.SavedPath=null;
   return cached;
  }
  public static ArchiveEntry[] Merge(long account,IEnumerable<ArchiveMatch> local,IEnumerable<ScoutMatch> online){
   if(account<=0)return new ArchiveEntry[0];
   var direct=local.Where(m=>m.Owner==account||m.Owner==0&&m.Summary.Players.Any(p=>p.AccountId==account)).GroupBy(m=>m.Id).ToDictionary(g=>g.Key,g=>g.First());
   var publicRows=online.Where(m=>m.Completed).GroupBy(m=>m.Id).ToDictionary(g=>g.Key,g=>g.First());
   return direct.Keys.Union(publicRows.Keys).Select(id=>{
    ArchiveMatch disk;ScoutMatch web;direct.TryGetValue(id,out disk);publicRows.TryGetValue(id,out web);return new ArchiveEntry(id,web,disk,account);
   }).OrderByDescending(e=>e.Start).ThenByDescending(e=>e.Id).ToArray();
  }
  public static ArchiveMatch BestRoster(ArchiveMatch saved,ArchiveMatch publicMatch){
   if(saved==null)return publicMatch;
   if(publicMatch==null||saved.Id!=publicMatch.Id)return saved;
   var known=publicMatch.Summary.Players.Where(p=>p.AccountId>0).ToDictionary(p=>p.AccountId);
   bool compatible=saved.Summary.Players.Where(p=>p.AccountId>0).All(p=>known.ContainsKey(p.AccountId)&&known[p.AccountId].Hero==p.Hero&&known[p.AccountId].Team==p.Team);
   if(!compatible||publicMatch.Summary.Players.Length<saved.Summary.Players.Length||
    saved.Summary.WinningTeam.HasValue&&publicMatch.Summary.WinningTeam.HasValue&&saved.Summary.WinningTeam!=publicMatch.Summary.WinningTeam)return saved;
   bool better=publicMatch.Summary.Players.Length>saved.Summary.Players.Length||
    publicMatch.Mode>0&&saved.Mode==0||publicMatch.Start>0&&saved.Start==0||
    publicMatch.Summary.WinningTeam.HasValue&&!saved.Summary.WinningTeam.HasValue;
   foreach(var player in publicMatch.Summary.Players){
    var local=saved.Summary.Players.FirstOrDefault(p=>p.AccountId>0&&p.AccountId==player.AccountId);
    if(local==null)continue;
    better|=!local.Damage.HasValue&&player.Damage.HasValue||!local.ObjectDamage.HasValue&&player.ObjectDamage.HasValue||
     !local.Healing.HasValue&&player.Healing.HasValue||!local.Kills.HasValue&&player.Kills.HasValue||!local.Deaths.HasValue&&player.Deaths.HasValue||
     !local.Assists.HasValue&&player.Assists.HasValue||!local.Souls.HasValue&&player.Souls.HasValue||!local.RankBadge.HasValue&&player.RankBadge.HasValue||
     player.HistoricalWinStreak.HasValue&&!local.HistoricalWinStreak.HasValue;
    player.Name=string.IsNullOrWhiteSpace(local.Name)?player.Name:local.Name;
    player.Damage=local.Damage??player.Damage;player.ObjectDamage=local.ObjectDamage??player.ObjectDamage;
    player.Healing=local.Healing??player.Healing;player.Kills=local.Kills??player.Kills;player.Deaths=local.Deaths??player.Deaths;
    player.Assists=local.Assists??player.Assists;player.Souls=local.Souls??player.Souls;player.RankBadge=local.RankBadge??player.RankBadge;
   }
   if(!better)return saved;
   publicMatch.Summary.WinningTeam=publicMatch.Summary.WinningTeam??saved.Summary.WinningTeam;
   publicMatch.Summary.DurationSeconds=publicMatch.Summary.DurationSeconds??saved.Summary.DurationSeconds;
   publicMatch.Summary.Mode=publicMatch.Mode==0?saved.Mode:publicMatch.Mode;
   publicMatch.Summary.Source="archive-merged";
   publicMatch.Summary.SavedPath=null;
   return publicMatch;
  }
 }
}
