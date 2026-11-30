using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace DeadlockOverlay {
 public sealed class ReplayActorSample {
  public int Second;
  public double? X,Y;
  public long? Health,MaxHealth,Souls,Worth,Kills,Deaths,Assists;
  public bool? Alive;
  public long[] Items;
 }
 public sealed class ReplayObjectSample {
  public int Second,Status;
  public double X,Y;
  public long? Health,Maximum;
 }
 public sealed class ReplayObjectTrack {
  public string Id,Layer,Name;
  public ReplayObjectSample[] Samples;
  public ReplayObjectSample At(int second){int i=ReplayDemoData.Last(Samples,second,s=>s.Second);return i<0?null:Samples[i];}
 }
 public sealed class ReplayDemoEvent {
  public int Second,Actor,Target,Evidence;
  public string Kind,Name,Object;
  public long Item;
  public double? X,Y,Value;
 }
 public sealed class ReplayDemoData {
  public long Match;
  public int Build,Duration;
  public string[] Coverage;
  public ReplayObjectTrack[] Objects;
  public ReplayDemoEvent[] Events;
  public sealed class Actor {public long Account;public int Hero,Team;public ReplayActorSample[] Samples;}
  public Actor[] Players;
  public Dictionary<long,ReviewItem> ItemCatalogue;
  public void LoadItemCatalogue(string root){
   try{string path=Path.Combine(root,"match-intelligence","full-demo","catalog",Build.ToString(),Build.ToString(),"abilities.json");if(!File.Exists(path)||new FileInfo(path).Length>32*1024*1024)return;
    var json=Json.Serializer();json.MaxJsonLength=32*1024*1024;var source=Json.Obj(json.DeserializeObject(File.ReadAllText(path)));if(Json.Str(source,"client_version")!=Build.ToString())return;
    var map=new Dictionary<long,ReviewItem>();foreach(var row in Json.Get(source,"records") as object[]??new object[0]){var r=Json.Obj(row);long id=Json.Number(r,"ability_id")??0;if(id<=0)continue;var d=Json.Obj(Json.Get(r,"definition"));string kind=Json.Str(d,"m_eAbilityType");string image=Json.Str(Json.Obj(Json.Get(d,"m_strShopIconLarge")),"$value");bool shop=kind=="EAbilityType_Item"&&image.StartsWith("file://{images}/items/",StringComparison.Ordinal);
     map[id]=new ReviewItem{Id=id,Name=Json.Str(r,"display_name"),ClassName=Json.Str(r,"ability_name"),Kind=kind,Shop=shop,Ability=kind=="EAbilityType_Signature"||kind=="EAbilityType_Ultimate",Image=shop?"https://assets-bucket.deadlock-api.com/assets-api-res/images/"+image.Substring("file://{images}/".Length).Replace(".psd",".png"):null};}
    if(map.Count>0)ItemCatalogue=map;
   }catch(Exception e){Log.Write("Replay item catalogue",e);}
  }
  public ReviewItem RecordedItem(long id,ReviewAssets assets){ReviewItem historical;if(ItemCatalogue==null)return assets.Get(id);if(!ItemCatalogue.TryGetValue(id,out historical))return null;var current=assets.Get(id);return current!=null&&current.ClassName==historical.ClassName&&current.Shop==historical.Shop&&(!historical.Shop||current.Image==historical.Image)?current:historical;}
  public string ItemIconPath(long id,ReviewAssets assets){var item=RecordedItem(id,assets);if(item==null)return null;return ReferenceEquals(item,assets.Get(id))?Path.Combine(HudAdvice.IconFolder,id+".png"):Path.Combine(HudAdvice.IconFolder,"replay-"+Build,id+".png");}
  public Actor Find(Player p){return p==null?null:Players.FirstOrDefault(a=>a.Account==p.AccountId&&a.Hero==p.Hero&&a.Team==p.Team);}
  public static int Last<T>(T[] source,int second,Func<T,int> time){
   int lo=0,hi=source.Length;
   while(lo<hi){int mid=lo+(hi-lo)/2;if(time(source[mid])<=second)lo=mid+1;else hi=mid;}
   return lo-1;
  }
  public ReplayActorSample Sample(Actor actor,int second){
   if(actor==null)return null;int i=Last(actor.Samples,second,s=>s.Second);
   return i<0||second-actor.Samples[i].Second>2?null:actor.Samples[i];
  }
  public ReplayActorSample ExactSample(Actor actor,int second){
   var sample=Sample(actor,second);
   return sample!=null&&sample.Second==second?sample:null;
  }
  static object[] List(object value){var array=value as object[];if(array!=null)return array;var rows=value as System.Collections.IList;return rows==null?new object[0]:rows.Cast<object>().ToArray();}
  static object V(object[] row,int index){return index<row.Length?row[index]:null;}
  static long? I(object value){long n;return value!=null&&long.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out n)?n:(long?)null;}
  static int Index(object[] row,int i){return (int)(I(V(row,i))??0);}
  static string S(object[] row,int i){return V(row,i) as string??"";}
  static double? D(object value){double n;return value!=null&&double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!double.IsNaN(n)&&!double.IsInfinity(n)?n:(double?)null;}
  static double? Point(object[] row,int index){var d=D(V(row,index));return d>=-65536&&d<=65536?d:null;}
  public static ReplayDemoData Read(string path,long match){
   var raw=ArchiveTransport.Read<Dictionary<string,object>>(path,24*1024*1024);
   if(raw==null||Json.Number(raw,"Version")!=2||Json.Number(raw,"Match")!=match)return null;
   var n=Json.Number(raw,"Duration");if(n<1||n>14400||!n.HasValue)return null;int duration=(int)n.Value;
   var players=List(Json.Get(raw,"Players")).Take(12).Select(List).Where(r=>I(V(r,0))>0&&Index(r,1)>0&&(Index(r,2)==2||Index(r,2)==3)).Select(r=>new Actor{
    Account=I(r[0]).Value,Hero=Index(r,1),Team=Index(r,2),Samples=List(V(r,3)).Take(14401).Select(List).Where(s=>s.Length==12&&Index(s,0)>=0&&Index(s,0)<=duration).Select(s=>new ReplayActorSample{
     Second=Index(s,0),X=Point(s,1),Y=Point(s,2),Health=I(s[3]),MaxHealth=I(s[4]),Souls=I(s[5]),Worth=I(s[6]),Alive=s[7] as bool?,Kills=I(s[8]),Deaths=I(s[9]),Assists=I(s[10]),
     Items=s[11]==null?null:List(s[11]).Select(I).Where(id=>id>0&&id<=uint.MaxValue).Select(id=>id.Value).Distinct().Take(64).ToArray()}).OrderBy(s=>s.Second).ToArray()}).ToArray();
   if(players.Length==0||players.Select(p=>p.Account).Distinct().Count()!=players.Length)return null;
   var objects=List(Json.Get(raw,"Objects")).Take(4096).Select(List).Where(r=>r.Length==4&&new[]{"neutral","breakable","buff","sinner","objective"}.Contains(S(r,1))).Select(r=>new ReplayObjectTrack{
    Id=S(r,0),Layer=S(r,1),Name=S(r,2),Samples=List(r[3]).Take(14401).Select(List).Where(s=>s.Length==6&&Point(s,1).HasValue&&Point(s,2).HasValue&&Index(s,0)>=0&&Index(s,0)<=duration).Select(s=>new ReplayObjectSample{
     Second=Index(s,0),X=Point(s,1).Value,Y=Point(s,2).Value,Health=I(s[3]),Maximum=I(s[4]),Status=Index(s,5)}).OrderBy(s=>s.Second).ToArray()}).Where(o=>o.Samples.Length>0).ToArray();
   var events=List(Json.Get(raw,"Events")).Take(50000).Select(List).Where(r=>r.Length==11&&Index(r,0)>=0&&Index(r,0)<=duration).Select(r=>new ReplayDemoEvent{
    Second=Index(r,0),Kind=S(r,1),Actor=Index(r,2),Target=Index(r,3),X=Point(r,4),Y=Point(r,5),Item=I(r[6])??0,Value=D(r[7]),Name=S(r,8),Object=S(r,9),Evidence=Index(r,10)}).OrderBy(r=>r.Second).ToArray();
   return new ReplayDemoData{Match=match,Build=(int)(Json.Number(raw,"Build")??0),Duration=duration,Players=players,Objects=objects,Events=events,Coverage=List(Json.Get(raw,"Coverage")).OfType<string>().ToArray()};
  }
  public ReviewPositions Positions(MatchIntelligence meta,MatchSummary summary){
   const int radius=65536;var tracks=new List<ReviewTrack>();
   foreach(var p in summary.Players){var actor=Find(p);if(actor==null)continue;
    var x=Enumerable.Repeat(-1,Duration+1).ToArray();var y=(int[])x.Clone();var hp=new int[x.Length];
    foreach(var s in actor.Samples)if(s.X.HasValue&&s.Y.HasValue&&s.Alive==true){x[s.Second]=(int)Math.Round(s.X.Value+radius);y[s.Second]=(int)Math.Round(s.Y.Value+radius);hp[s.Second]=(int)Math.Min(int.MaxValue,s.Health??1);}
    tracks.Add(new ReviewTrack{Slot=p.Slot,X=x,Y=y,Health=hp,MinX=-radius,MaxX=radius,MinY=-radius,MaxY=radius});
   }
   return new ReviewPositions{Match=Match,Interval=1,ResolutionX=radius*2,ResolutionY=radius*2,Tracks=tracks.ToArray()};
  }
 }
 public sealed class ReplayProviderException:IOException {public readonly string Code;public ReplayProviderException(string code):base(code){Code=code;}}
 public sealed class ReplayDataProvider {
  const long MaxDemo=768L*1024*1024;
  static readonly SemaphoreSlim worker=new SemaphoreSlim(1,1);
  readonly string cache;
  public ReplayDataProvider(string root){cache=Path.Combine(root,"match-intelligence","full-demo");}
  public static string Runtime{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"replay-parser");}}
  string Index(long match){return Path.Combine(cache,match+".json");}
  public ReplayDemoData Cached(long match){return ReplayDemoData.Read(Index(match),match);}
  sealed class Fingerprint {public string Hash;}
  public ReplayDemoData Load(long match,string source,bool online,CancellationToken token,Action<string> progress){
   if(match<=0)throw new ReplayProviderException("wrong-match");
   worker.Wait(token);
   try{
    if(source==null){var prior=Cached(match);if(prior!=null)return prior;if(!online)throw new ReplayProviderException("offline");}
    string exe=Path.Combine(Runtime,"python.exe"),script=Path.Combine(Runtime,"parse_replay.py");
    if(!File.Exists(exe)||!File.Exists(script))throw new ReplayProviderException("runtime");
    Directory.CreateDirectory(cache);string job=Path.Combine(cache,"job-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(job);
    try{
     string input=source;
     if(input==null){Uri demo=ReplayDemoHeader.Resolve(match,token);if(demo==null)throw new ReplayProviderException("unavailable");input=Path.Combine(job,"recording.dem");Download(demo,input,token,progress);}
     if(!File.Exists(input))throw new ReplayProviderException("missing");
     if(new FileInfo(input).Length>MaxDemo)throw new ReplayProviderException("size");
     progress("verify");string hash=Hash(input,token);
     var stamp=ArchiveTransport.Read<Fingerprint>(Index(match)+".source",4096);
     var saved=stamp!=null&&stamp.Hash==hash?Cached(match):null;if(saved!=null)return saved;
     string result=Path.Combine(job,"parsed.json");Run(exe,script,input,match,result,online,token,progress);
     var data=ReplayDemoData.Read(result,match);if(data==null)throw new ReplayProviderException("invalid");
     token.ThrowIfCancellationRequested();string index=Index(match);
     if(File.Exists(index))File.Replace(result,index,null);else File.Move(result,index);
     ArchiveTransport.Write(index+".source",new Fingerprint{Hash=hash});Trim();return data;
    }finally{try{Directory.Delete(job,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }finally{worker.Release();}
  }
  string Hash(string path,CancellationToken token){
   using(var file=File.OpenRead(path))using(var hash=SHA256.Create()){
    var buffer=new byte[1024*1024];int count;while((count=file.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();hash.TransformBlock(buffer,0,count,null,0);}
    hash.TransformFinalBlock(buffer,0,0);return Convert.ToBase64String(hash.Hash);
   }
  }
  static string Quote(string path){return "\""+path+"\"";}
  void Run(string exe,string script,string source,long match,string result,bool online,CancellationToken token,Action<string> progress){
   var start=new ProcessStartInfo(exe,"-I -B "+Quote(script)+" "+Quote(source)+" "+match+" "+Quote(result)+(online?" online":" offline")){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Runtime};
   start.EnvironmentVariables["BOON_DATA_DIR"]=Path.Combine(cache,"catalog");
   start.EnvironmentVariables["POLARS_MAX_THREADS"]="3";
   using(var process=new Process{StartInfo=start}){
    string last="invalid",error=null;
    process.OutputDataReceived+=(s,e)=>{if(!string.IsNullOrEmpty(e.Data)){last=e.Data;progress(last);}};
    process.ErrorDataReceived+=(s,e)=>{if(!string.IsNullOrEmpty(e.Data))error=e.Data;};
    token.ThrowIfCancellationRequested();process.Start();
    try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    process.BeginOutputReadLine();process.BeginErrorReadLine();
    var deadline=Stopwatch.StartNew();
    try{while(!process.WaitForExit(200)){token.ThrowIfCancellationRequested();if(deadline.Elapsed.TotalMinutes>=8)throw new ReplayProviderException("timeout");}process.WaitForExit();}
    finally{if(!process.HasExited){try{process.Kill();process.WaitForExit();}catch(InvalidOperationException){}}}
    token.ThrowIfCancellationRequested();
    if(process.ExitCode!=0){if(error!=null)Log.Write("Replay parser",new IOException(error));throw new ReplayProviderException(process.ExitCode==3?"wrong-match":process.ExitCode==4?"unfinished":last=="unpack"?"format":"invalid");}
   }
  }
  static void Download(Uri uri,string path,CancellationToken token,Action<string> progress){
   var request=(HttpWebRequest)WebRequest.Create(uri);request.AllowAutoRedirect=false;request.Timeout=10000;request.ReadWriteTimeout=12000;
   using(token.Register(()=>request.Abort()))try{using(var response=(HttpWebResponse)request.GetResponse()){
    if(response.StatusCode!=HttpStatusCode.OK)throw new ReplayProviderException("unavailable");
    if(response.ContentLength>MaxDemo)throw new ReplayProviderException("size");
    using(var source=response.GetResponseStream())using(var target=File.Create(path)){
     var buffer=new byte[128*1024];long total=0,next=0;int count;
     while((count=source.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();total+=count;if(total>MaxDemo)throw new ReplayProviderException("size");target.Write(buffer,0,count);
      if(total>=next){progress("download:"+(total/(1024*1024)));next=total+4*1024*1024;}}
     if(response.ContentLength>0&&total!=response.ContentLength)throw new ReplayProviderException("unavailable");
    }
   }}catch(WebException e){token.ThrowIfCancellationRequested();using(var response=e.Response as HttpWebResponse)throw new ReplayProviderException(response!=null&&(int)response.StatusCode==429?"rate":"unavailable");}
  }
  void Trim(){try{long bytes=0;int count=0;foreach(var file in new DirectoryInfo(cache).EnumerateFiles("*.json").OrderByDescending(f=>f.LastWriteTimeUtc)){
    bytes+=file.Length;if(++count>8||bytes>90L*1024*1024){file.Delete();File.Delete(file.FullName+".source");}
   }
   var catalogs=new DirectoryInfo(Path.Combine(cache,"catalog"));
   if(catalogs.Exists)foreach(var dir in catalogs.EnumerateDirectories().Where(d=>d.Name.All(char.IsDigit)).OrderByDescending(d=>d.LastWriteTimeUtc).Skip(4))dir.Delete(true);
   }catch(IOException){}catch(UnauthorizedAccessException){}}
 }
}
