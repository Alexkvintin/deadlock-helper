using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace DeadlockOverlay {
 // One bounded worker, cached public data; never polls a player per frame.
 public sealed class ScoutService:IDisposable {
  readonly object gate=new object();readonly Dictionary<long,ScoutProfile> profiles=new Dictionary<long,ScoutProfile>();
  readonly HashSet<long> queued=new HashSet<long>();readonly Queue<long> queue=new Queue<long>();readonly Dictionary<long,DateTime> retry=new Dictionary<long,DateTime>();
  readonly LinkedList<long> profileOrder=new LinkedList<long>();
  readonly Dictionary<long,DateTime> localRequests=new Dictionary<long,DateTime>();
  long[] localPending=new long[0];bool localLoading;
  const int ProfileLimit=96;
  readonly string folder;bool running,disposed,enabled;int generation,executingGeneration;DateTime backoff;HttpWebRequest request;
  public int Revision{get;private set;}
  public int Requests{get;private set;}
  public ScoutService(string cacheFolder){folder=cacheFolder;}
  public string RankImage(int badge){return Path.Combine(folder,"rank-"+badge+".png");}
  void LoadRankImage(int badge){if(badge<10||badge>116||File.Exists(RankImage(badge)))return;lock(gate){if(!enabled||disposed||DateTime.UtcNow<backoff)return;}
   var req=(HttpWebRequest)WebRequest.Create("https://api.deadlock-api.com/v1/assets/ranks/"+(badge/10)+"/"+(badge%10)+"/image");req.UserAgent="DeadlockHelper/1.0 PlayerScout";req.Timeout=8000;req.ReadWriteTimeout=8000;lock(gate){if(!enabled||disposed)return;request=req;Requests++;}
   try{using(var response=req.GetResponse())using(var stream=response.GetResponseStream())using(var bytes=new MemoryStream()){byte[] buffer=new byte[4096];int count;while((count=stream.Read(buffer,0,buffer.Length))>0){if(bytes.Length+count>2*1024*1024)throw new InvalidDataException("Rank icon too large");bytes.Write(buffer,0,count);}bytes.Position=0;using(var image=System.Drawing.Image.FromStream(bytes))using(var small=new System.Drawing.Bitmap(image,48,48)){lock(gate){if(!enabled||disposed)return;Directory.CreateDirectory(folder);small.Save(RankImage(badge),System.Drawing.Imaging.ImageFormat.Png);Revision++;}}}}
   catch(WebException e){var r=e.Response as HttpWebResponse;if(r!=null)using(r){if((int)r.StatusCode==429||(int)r.StatusCode==503||(int)r.StatusCode==504)lock(gate)backoff=RetryAt(r.Headers["Retry-After"],DateTime.UtcNow);}}
   catch(Exception e){Log.Write("Scout rank icon",e);}finally{lock(gate)if(request==req)request=null;}
  }
  public ScoutProfile Get(long id){lock(gate){ScoutProfile p;return profiles.TryGetValue(id,out p)?p:new ScoutProfile{Account=id};}}
  public void WarmLocal(IEnumerable<long> accounts){
   lock(gate){
    if(disposed||enabled)return;
    var now=DateTime.UtcNow;
    localPending=accounts.Where(id=>id>0&&!profiles.ContainsKey(id)&&(!localRequests.ContainsKey(id)||localRequests[id]<=now)).Distinct().Take(13).ToArray();
    if(!localLoading&&localPending.Length>0){localLoading=true;Task.Run((Action)LoadLocal);}
   }
  }
  void LoadLocal(){
   while(true){
    long account;
    lock(gate){
     if(disposed||enabled||localPending.Length==0){localLoading=false;localPending=new long[0];return;}
     account=localPending[0];localPending=localPending.Skip(1).ToArray();
     localRequests[account]=DateTime.UtcNow.AddMinutes(1);
     if(localRequests.Count>ProfileLimit)localRequests.Remove(localRequests.OrderBy(p=>p.Value).First().Key);
    }
    var cached=ReadCache(account);
    if(cached==null)continue;
    lock(gate){if(!disposed&&!enabled&&!profiles.ContainsKey(account))Keep(cached);}
   }
  }
  public void SetEnabled(bool value){lock(gate){if(enabled==value)return;enabled=value;if(!value){generation++;queue.Clear();queued.Clear();if(request!=null)request.Abort();}}}
  public void Enqueue(IEnumerable<long> ids){lock(gate){if(!enabled||disposed)return;foreach(long id in ids.Where(x=>x>0).Distinct()){ScoutProfile p;DateTime next;if(retry.TryGetValue(id,out next)&&DateTime.UtcNow<next)continue;if(profiles.TryGetValue(id,out p)&&p.Loaded&&p.HistoryVersion==1&&(DateTime.UtcNow-p.Fetched).TotalMinutes<30)continue;if(queued.Add(id))queue.Enqueue(id);}if(!running&&queue.Count>0){running=true;Task.Run((Action)Work);}}}
  static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=8*1024*1024,RecursionLimit=64};}
  string Fetch(string url){
   lock(gate){if(!enabled||disposed||executingGeneration!=generation)throw new OperationCanceledException();if(DateTime.UtcNow<backoff)throw new InvalidOperationException("API cooldown until "+backoff.ToLocalTime().ToString("HH:mm:ss"));}
   var req=(HttpWebRequest)WebRequest.Create(url);req.UserAgent="DeadlockHelper/1.0 PlayerScout";req.Accept="application/json";req.Timeout=12000;req.ReadWriteTimeout=12000;ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
   lock(gate){if(!enabled||disposed||executingGeneration!=generation)throw new OperationCanceledException();request=req;Requests++;}
   try{using(var response=req.GetResponse())using(var stream=response.GetResponseStream())using(var reader=new StreamReader(stream)){var buffer=new char[8192];var text=new System.Text.StringBuilder();int count;while((count=reader.Read(buffer,0,buffer.Length))>0){if(text.Length+count>8*1024*1024)throw new InvalidDataException("Response too large");text.Append(buffer,0,count);}return text.ToString();}}
   catch(WebException ex){var response=ex.Response as HttpWebResponse;if(response!=null){using(response){int code=(int)response.StatusCode;if(code==429||code==503||code==504){lock(gate)backoff=RetryAt(response.Headers["Retry-After"],DateTime.UtcNow);}}}throw;}
   finally{lock(gate)if(request==req)request=null;}
  }
  public static DateTime RetryAt(string value,DateTime now){double seconds;DateTime date;if(double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out seconds)&&seconds>=0&&seconds<864000)return now.AddSeconds(Math.Max(30,seconds));if(DateTime.TryParse(value,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AdjustToUniversal,out date)&&date>now)return date;return now.AddMinutes(2);}
  void Publish(ScoutProfile p,int gen){
   lock(gate){
    if(disposed||!enabled||generation!=gen)return;
    Keep(p);
   }
  }
  void Keep(ScoutProfile p){
   profiles[p.Account]=p;profileOrder.Remove(p.Account);profileOrder.AddLast(p.Account);
   while(profileOrder.Count>ProfileLimit){profiles.Remove(profileOrder.First.Value);profileOrder.RemoveFirst();}
   Revision++;
  }
  ScoutProfile ReadCache(long id){return ReadCachedProfile(folder,id);}
  public static ScoutProfile ReadCachedProfile(string folder,long id){try{string path=Path.Combine(folder,id+".json");if(!File.Exists(path)||new FileInfo(path).Length>8*1024*1024)return null;string text=File.ReadAllText(path);if(Json.Number(Json.Obj(Serializer().DeserializeObject(text)),"Schema")!=2)return null;var p=Serializer().Deserialize<ScoutProfile>(text);if(p==null||p.Account!=id||p.History==null||p.Heroes==null||p.Fetched>DateTime.UtcNow)return null;return p;}catch(Exception e){Log.Write("Scout cache ignored",e);return null;}}
  public void ReuseHistory(MatchArchive.HistoryCache history){
   if(history==null||history.Account<=0||history.Rows.Length==0)return;
   lock(gate){
    if(disposed)return;
    var previous=Get(history.Account);
    if(previous.Loaded&&previous.Fetched>=history.Updated)return;
    var profile=previous.Copy();profile.Loaded=true;profile.Fetched=history.Updated;profile.HistoryVersion=history.Version;
    profile.History=MergeHistory(previous.History,history.Rows);profile.RawHistoryCount=Math.Max(profile.RawHistoryCount,profile.History.Length);
    if(!ScoutProfileData.RankStep(profile.Badge).HasValue){
     var source=profile.History.FirstOrDefault(m=>ScoutProfileData.RankStep(m.Badge).HasValue);
     if(source!=null){profile.Badge=source.Badge.Value;profile.RankMatch=source.Id;profile.RankTime=source.Start;profile.RankFetched=history.Updated;}
    }
    Keep(profile);
   }
  }
  public static ScoutMatch[] MergeHistory(ScoutMatch[] known,ScoutMatch[] received){
   var history=new Dictionary<long,ScoutMatch>();
   foreach(var row in (known??new ScoutMatch[0]).Where(m=>m!=null&&m.Completed))history[row.Id]=row;
   foreach(var update in (received??new ScoutMatch[0]).Where(m=>m!=null&&m.Completed).GroupBy(m=>m.Id).Where(g=>g.Count()==1).Select(g=>g.First())){
    ScoutMatch previous;
    if(!history.TryGetValue(update.Id,out previous)){history[update.Id]=update;continue;}
    if(update.Hero>0&&previous.Hero>0&&update.Hero!=previous.Hero||update.Mode>0&&previous.Mode>0&&update.Mode!=previous.Mode)continue;
    history[update.Id]=new ScoutMatch{Id=update.Id,Start=update.Start>0?update.Start:previous.Start,
     Hero=update.Hero>0?update.Hero:previous.Hero,HeroSource=update.Hero>0?update.HeroSource??previous.HeroSource:previous.HeroSource,Mode=update.Mode>0?update.Mode:previous.Mode,GameMode=update.GameMode>0?update.GameMode:previous.GameMode,
     Outcome=update.Outcome??previous.Outcome,Duration=update.Duration??previous.Duration,Kills=update.Kills??previous.Kills,
     Deaths=update.Deaths??previous.Deaths,Assists=update.Assists??previous.Assists,Souls=update.Souls??previous.Souls,
     Badge=update.Badge??previous.Badge,Team=update.Team??previous.Team,Result=update.Result??previous.Result,
     Abandoned=update.Abandoned??previous.Abandoned,Delta=update.Delta??previous.Delta};
   }
   return history.Values.OrderByDescending(m=>m.Start).ThenByDescending(m=>m.Id).ToArray();
  }
  public static ScoutMatch[] ReadHistory(object[] rows,long account){
   return rows.Select(Json.Obj).Where(row=>Json.Number(row,"account_id")==account).Select(ScoutMatch.Parse).Where(m=>m.Completed).ToArray();
  }
  void Work(){
   long[] initial;int initialGeneration;lock(gate){initial=queue.ToArray();initialGeneration=generation;executingGeneration=generation;}
   foreach(long id in initial){var cached=ReadCache(id);if(cached!=null&&cached.Fetched>=Get(id).Fetched)Publish(cached,initialGeneration);}
   initial=initial.Where(id=>(DateTime.UtcNow-Get(id).RankFetched).TotalMinutes>=30).ToArray();
   try{if(initial.Length>1){var ranks=Serializer().DeserializeObject(Fetch("https://api.deadlock-api.com/v1/players/rank?account_ids="+string.Join(",",initial))) as object[];foreach(var raw in ranks??new object[0]){var rank=Json.Obj(raw);long id=Json.Number(rank,"account_id")??0;if(!initial.Contains(id))continue;var p=Get(id).Copy();p.Badge=(int)(Json.Number(rank,"badge")??0);p.RankFetched=DateTime.UtcNow;var last=Json.Obj(Json.Get(rank,"last_match"));p.RankMatch=Json.Number(last,"match_id")??0;p.RankTime=Json.Number(last,"start_time")??0;Publish(p,initialGeneration);}}}catch(Exception e){if(!(e is OperationCanceledException))Log.Write("Scout rank batch unavailable",e);}
   while(true){long id;int gen;lock(gate){if(disposed||!enabled||queue.Count==0){running=false;return;}id=queue.Dequeue();gen=generation;executingGeneration=gen;}
    var p=Get(id).Copy();string path=Path.Combine(folder,id+".json");
    try{
     ScoutProfile cached=ReadCache(id);
     if(cached!=null&&cached.HistoryVersion==1&&(DateTime.UtcNow-cached.Fetched).TotalMinutes<30){if(p.RankFetched>cached.RankFetched){cached=cached.Copy();cached.Badge=p.Badge;cached.RankFetched=p.RankFetched;cached.RankMatch=p.RankMatch;cached.RankTime=p.RankTime;}p=cached;Publish(p,gen);}
     else {
      try{if((DateTime.UtcNow-p.RankFetched).TotalMinutes>=30){var rank=Json.Obj(Serializer().DeserializeObject(Fetch("https://api.deadlock-api.com/v1/players/"+id+"/rank")));p.Badge=(int)(Json.Number(rank,"badge")??0);p.RankFetched=DateTime.UtcNow;var last=Json.Obj(Json.Get(rank,"last_match"));p.RankMatch=Json.Number(last,"match_id")??0;p.RankTime=Json.Number(last,"start_time")??0;Publish(p,gen);}}catch(WebException){ /* History can remain available when the rank is protected. */ }
      var history=Serializer().DeserializeObject(Fetch("https://api.deadlock-api.com/v1/players/"+id+"/match-history")) as object[];if(history==null)throw new InvalidDataException("Invalid history response");
      var incoming=ReadHistory(history,id);
      if(incoming.Length==0&&p.History.Length>0)throw new InvalidDataException("Empty update retains saved history");
      p=p.Copy();p.RawHistoryCount=Math.Max(p.RawHistoryCount,history.Length);p.History=MergeHistory(p.History,incoming);p.HistoryVersion=1;p.Loaded=true;p.Fetched=DateTime.UtcNow;Publish(p,gen);
      try{var stats=Serializer().DeserializeObject(Fetch("https://api.deadlock-api.com/v1/players/hero-stats?account_ids="+id+"&game_mode=normal&match_mode=ranked,unranked")) as object[];var heroStats=new Dictionary<string,Dictionary<string,object>>();foreach(var raw in stats??new object[0]){var d=Json.Obj(raw);heroStats[Json.Str(d,"hero_id")]=d;}p=p.Copy();p.Heroes=heroStats;Publish(p,gen);}catch(WebException){p=p.Copy();p.Error="Hero aggregates unavailable";}
      try{long from=(long)(DateTime.UtcNow.Date.AddDays(-14)-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;var mates=Serializer().DeserializeObject(Fetch("https://api.deadlock-api.com/v1/players/"+id+"/mate-stats?game_mode=normal&same_party=true&min_matches_played=3&min_unix_timestamp="+from)) as object[];if(mates!=null){p=p.Copy();p.Mates=mates.Select(Json.Obj).Select(d=>new HistoricalMate{Account=Json.Number(d,"mate_id")??0,Matches=(int)(Json.Number(d,"matches_played")??0),Wins=(int)(Json.Number(d,"wins")??0),MatchIds=(Json.Get(d,"matches") as object[]??new object[0]).Select(x=>Convert.ToInt64(x)).ToArray()}).ToArray();p.MatesFetched=DateTime.UtcNow;Publish(p,gen);}}catch(WebException){/* No evidence means Unknown, never an invented party. */}
      SaveCache(path,p,gen);
     }
    }catch(Exception e){
     if(!(e is OperationCanceledException)){p=p.Copy();p.Error=e is WebException?"API unavailable / rate limited":e.Message;Publish(p,gen);}
     lock(gate)if(gen==generation){
      retry[id]=backoff>DateTime.UtcNow?backoff:DateTime.UtcNow.AddMinutes(2);
      if(retry.Count>ProfileLimit)retry.Remove(retry.OrderBy(r=>r.Value).First().Key);
     }
    }
    finally{lock(gate){if(gen==generation)queued.Remove(id);}if(p.Loaded&&gen==generation)LoadRankImage(p.Badge);}
   }}
  void SaveCache(string path,ScoutProfile profile,int expectedGeneration){
   Directory.CreateDirectory(folder);
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(temp,Serializer().Serialize(profile));
    lock(gate){
     if(!enabled||disposed||expectedGeneration!=generation)return;
     if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  public void Dispose(){lock(gate){disposed=true;enabled=false;generation++;queue.Clear();localPending=new long[0];if(request!=null)request.Abort();}}
 }
}
