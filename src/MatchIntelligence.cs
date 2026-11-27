using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace DeadlockOverlay {
 public sealed class ReviewParticipant {
  public long Account;
  public int Hero,Team,Slot;
  public int? AssignedLane;
  public long? DamageTaken;
  public long[] AbilityIds;
  public ScoutMatchDetail Detail;
 }
 public sealed class ReviewDamage {
  public int Dealer,Target;
  public long Amount;
 }
 public sealed class ReviewDamageSource {
  public int Slot;
  public string Category;
  public long Amount;
 }
 public sealed class ReviewMoment {
  public int Second,Slot,OtherSlot,Team;
  public string Kind;
  public double? X,Y;
  public int? ObjectiveId;
 }
 public sealed class ReviewTrack {
  public int Slot;
  public double MinX,MinY,MaxX,MaxY;
  public int[] X,Y,Health;
  public PointF? At(int frame,int resolutionX,int resolutionY){
   if(frame<0||X==null||Y==null||frame>=X.Length||frame>=Y.Length||resolutionX<=0||resolutionY<=0)return null;
   int x=X[frame],y=Y[frame];
   if(x<0||x>resolutionX||y<0||y>resolutionY||Health!=null&&frame<Health.Length&&Health[frame]==0)return null;
   return new PointF((float)(MinX+(MaxX-MinX)*x/resolutionX),(float)(MinY+(MaxY-MinY)*y/resolutionY));
  }
 }
 public sealed class ReviewPositions {
  public long Match;
  public int ResolutionX,ResolutionY;
  public double Interval;
  public ReviewTrack[] Tracks=new ReviewTrack[0];
  public int Frame(double seconds){return Interval>0?(int)Math.Floor(seconds/Interval):-1;}
 }
 public sealed class MatchIntelligence {
  public const int Schema=1;
  public int Version=Schema,Duration,ClientBuild;
  public long Match;
  public int? HiddenKingBadge,ArchmotherBadge;
  public ReviewParticipant[] Players=new ReviewParticipant[0];
  public ReviewDamage[] Damage=new ReviewDamage[0];
  public bool VerifiedDamageMatrix;
  public bool VerifiedNamedDamageSources;
  public ReviewDamageSource[] DamageSources=new ReviewDamageSource[0];
  public ReviewDamageSource[] NamedDamageSources=new ReviewDamageSource[0];
  public ReviewMoment[] Moments=new ReviewMoment[0];
  public ReviewParticipant Player(Player player){
   return player==null||player.AccountId<=0?null:Players.FirstOrDefault(p=>p.Account==player.AccountId&&p.Team==player.Team&&p.Hero==player.Hero);
  }
  public ReviewParticipant Slot(int slot){return Players.SingleOrDefault(p=>p.Slot==slot);}
  public static double? DecimalField(Dictionary<string,object> row,string key){
   double value;
   return double.TryParse(Json.Str(row,key),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!double.IsNaN(value)&&!double.IsInfinity(value)?(double?)value:null;
  }
  static object[] ArrayField(Dictionary<string,object> row,string key){return Json.Get(row,key) as object[]??new object[0];}
  static int Int(Dictionary<string,object> row,string key,int fallback=-1){
   var result=Json.Number(row,key);return result<=int.MaxValue?(int)result.Value:fallback;
  }
  static string DamageCategory(string value){
   switch(value){case "Bullet":return "weapon";case "Melee":return "melee";case "Ability":return "ability";case "Misc":return "other";default:return null;}
  }
  static long Tick(object value){long result;return long.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),out result)&&result>=0?result:-1;}
  static int[] Values(Dictionary<string,object> row,string key,int limit){
   return ArrayField(row,key).Take(limit).Select(v=>{long n=Tick(v);return n>int.MaxValue?-1:(int)n;}).ToArray();
  }
  public static MatchIntelligence Parse(long id,object raw,out ReviewPositions positions){
   positions=null;
   var info=Json.Obj(Json.Get(Json.Obj(raw),"match_info"));int duration=Int(info,"duration_s");
   if(id<=0||Json.Number(info,"match_id")!=id||duration<=0||duration>14400)return null;
   var roster=ArrayField(info,"players").Select(Json.Obj).Where(p=>Int(p,"team")>=0&&Int(p,"team")<=1&&
    Int(p,"player_slot")>=0&&Int(p,"player_slot")<=63&&HeroCatalog.ParseId(Json.Number(p,"hero_id"))>0&&
    Json.Number(p,"account_id")>0&&Json.Number(p,"account_id")<=uint.MaxValue).Take(13).ToArray();
   if(roster.Length==0||roster.Length>12||roster.Select(p=>Int(p,"player_slot")).Distinct().Count()!=roster.Length||
    roster.Select(p=>Json.Number(p,"account_id")).Distinct().Count()!=roster.Length)return null;
   var records=roster.Select(p=>{
    long account=Json.Number(p,"account_id").Value;
    var final=ArrayField(p,"stats").Select(Json.Obj).Where(s=>Int(s,"time_stamp_s")>=duration-3&&Int(s,"time_stamp_s")<=duration+3)
     .OrderByDescending(s=>Int(s,"time_stamp_s")).FirstOrDefault();
    int assigned=Int(p,"assigned_lane");
    return new ReviewParticipant{Account=account,Hero=Int(p,"hero_id"),Team=Int(p,"team")+2,Slot=Int(p,"player_slot"),
     AssignedLane=assigned>0&&assigned<10?(int?)assigned:null,DamageTaken=final==null?null:Json.Number(final,"player_damage_taken"),
     AbilityIds=ArrayField(p,"ability_stats").Select(Json.Obj).Select(a=>Json.Number(a,"ability_id")??0).Where(a=>a>0&&a<=uint.MaxValue).Distinct().Take(12).ToArray(),
     Detail=ScoutMatchDetail.Parse(raw,id,account)};
   }).ToArray();
   var participants=records.ToDictionary(p=>p.Slot);
   var deaths=new List<ReviewMoment>();
   foreach(var p in roster)foreach(var d in ArrayField(p,"death_details").Select(Json.Obj).Take(256)){
    int t=Int(d,"game_time_s"),killer=Int(d,"killer_player_slot");if(t<0||t>duration)continue;
    var xy=Json.Obj(Json.Get(d,"death_pos"));
    deaths.Add(new ReviewMoment{Kind="death",Second=t,Slot=Int(p,"player_slot"),OtherSlot=participants.ContainsKey(killer)?killer:-1,
     Team=Int(p,"team")+2,X=DecimalField(xy,"x"),Y=DecimalField(xy,"y")});
   }
   foreach(var e in ArrayField(info,"objectives").Select(Json.Obj).Take(96)){
    int t=Int(e,"destroyed_time_s");if(t>0&&t<=duration)deaths.Add(new ReviewMoment{Kind="objective",Second=t,Slot=-1,OtherSlot=-1,Team=Int(e,"team")+2,ObjectiveId=(int?)Json.Number(e,"team_objective_id")});
   }
   foreach(var e in ArrayField(info,"mid_boss").Select(Json.Obj).Take(32)){
    int t=Int(e,"destroyed_time_s");if(t>0&&t<=duration)deaths.Add(new ReviewMoment{Kind="midboss",Second=t,Slot=-1,OtherSlot=-1,Team=Int(e,"team_killed")+2});
   }
   var matrix=Json.Obj(Json.Get(info,"damage_matrix"));
   var times=Values(matrix,"sample_time_s",512);
   var damage=new List<ReviewDamage>();var bySource=new List<ReviewDamageSource>();var named=new List<ReviewDamageSource>();
   var sourceDetails=Json.Obj(Json.Get(matrix,"source_details"));
   var sourceTypes=Values(sourceDetails,"stat_type",4096);
   var sourceNames=ArrayField(sourceDetails,"source_name").Take(4096).Select(o=>o as string).ToArray();
   bool validTimes=times.Length>0&&Math.Abs(times.Last()-duration)<=3&&times.All(t=>t>=0)&&times.SequenceEqual(times.Distinct().OrderBy(t=>t));
   if(validTimes){
    foreach(var dealer in ArrayField(matrix,"damage_dealers").Select(Json.Obj).Take(12)){
     int from=Int(dealer,"dealer_player_slot");if(!participants.ContainsKey(from))continue;
     foreach(var source in ArrayField(dealer,"damage_sources").Select(Json.Obj).Take(256)){
      int index=Int(source,"source_details_index");
      // CMsgMatchPlayerDamageMatrix also carries healing, mitigations and CC.
      // Use the emitted aggregate labels without adding their named children again.
      if(index<0||index>=sourceTypes.Length||index>=sourceNames.Length||sourceTypes[index]!=0)continue;
      string category=DamageCategory(sourceNames[index]);string name=sourceNames[index];if(category==null&&(string.IsNullOrEmpty(name)||name.Length>128))continue;
      foreach(var target in ArrayField(source,"damage_to_players").Select(Json.Obj).Take(12)){
       int to=Int(target,"target_player_slot");ReviewParticipant defender;
       if(!participants.TryGetValue(to,out defender)||defender.Team==participants[from].Team)continue;
       // The public matrix is cumulative. A source that stops contributing may have a shorter tail.
       var samples=ArrayField(target,"damage").Select(Tick).Take(times.Length+1).ToArray();
       if(samples.Length>0&&samples.Length<=times.Length&&samples.All(n=>n>=0&&n<=100000000)&&samples.SequenceEqual(samples.OrderBy(n=>n))){
        if(category!=null){damage.Add(new ReviewDamage{Dealer=from,Target=to,Amount=samples.Last()});
        bySource.Add(new ReviewDamageSource{Slot=from,Category=category,Amount=samples.Last()});}
        else named.Add(new ReviewDamageSource{Slot=from,Category=name,Amount=samples.Last()});
       }
      }
     }
    }
   }
   positions=ParsePaths(info,participants,id,duration);
   return new MatchIntelligence{Match=id,Duration=duration,ClientBuild=Int(info,"client_version",0),Players=records,
    HiddenKingBadge=(int?)Json.Number(info,"average_badge_team0"),ArchmotherBadge=(int?)Json.Number(info,"average_badge_team1"),
    VerifiedDamageMatrix=true,
    VerifiedNamedDamageSources=validTimes&&sourceNames.Length>0,
    NamedDamageSources=named.GroupBy(d=>Tuple.Create(d.Slot,d.Category)).Select(g=>new ReviewDamageSource{Slot=g.Key.Item1,Category=g.Key.Item2,Amount=g.Sum(d=>d.Amount)}).ToArray(),
    DamageSources=bySource.GroupBy(d=>Tuple.Create(d.Slot,d.Category)).Select(g=>
     new ReviewDamageSource{Slot=g.Key.Item1,Category=g.Key.Item2,Amount=g.Sum(d=>d.Amount)}).ToArray(),
    Damage=damage.GroupBy(d=>Tuple.Create(d.Dealer,d.Target)).Select(g=>new ReviewDamage{Dealer=g.Key.Item1,Target=g.Key.Item2,Amount=g.Sum(d=>d.Amount)}).ToArray(),
    Moments=deaths.GroupBy(m=>new{m.Kind,m.Second,m.Slot,m.OtherSlot,m.Team,m.ObjectiveId}).Select(g=>g.First()).OrderBy(m=>m.Second).ToArray()};
  }
  static ReviewPositions ParsePaths(Dictionary<string,object> info,Dictionary<int,ReviewParticipant> roster,long id,int duration){
   var paths=Json.Obj(Json.Get(info,"match_paths"));
   double interval=DecimalField(paths,"interval_s")??0;
   int rx=Int(paths,"x_resolution"),ry=Int(paths,"y_resolution");
   if(Int(paths,"version")!=1||interval<.25||interval>10||rx<=0||ry<=0||rx>65535||ry>65535)return null;
   int count=(int)Math.Floor(duration/interval)+1;
   var tracks=new List<ReviewTrack>();
   foreach(var group in ArrayField(paths,"paths").Select(Json.Obj).GroupBy(p=>Int(p,"player_slot")).Take(12)){
    if(group.Count()!=1||!roster.ContainsKey(group.Key))continue;
    var row=group.First();var x=Values(row,"x_pos",count);var y=Values(row,"y_pos",count);
    var minX=DecimalField(row,"x_min");var minY=DecimalField(row,"y_min");var maxX=DecimalField(row,"x_max");var maxY=DecimalField(row,"y_max");
    if(x.Length==0||x.Length!=y.Length||!minX.HasValue||!minY.HasValue||!maxX.HasValue||!maxY.HasValue||
     minX>maxX||minY>maxY||new[]{minX.Value,minY.Value,maxX.Value,maxY.Value}.Any(v=>Math.Abs(v)>65536))continue;
    tracks.Add(new ReviewTrack{Slot=group.Key,X=x,Y=y,Health=Values(row,"health",count),MinX=minX.Value,MinY=minY.Value,MaxX=maxX.Value,MaxY=maxY.Value});
   }
   return tracks.Count==0?null:new ReviewPositions{Match=id,Interval=interval,ResolutionX=rx,ResolutionY=ry,Tracks=tracks.ToArray()};
  }
 }

 // Replay samples have a separate compressed and bounded disk cache. Reports stay small.
 public sealed class ReviewMetadataStore {
  const int MaxJson=12*1024*1024;
  static readonly object writeGate=new object();
  readonly string folder;
  readonly Func<string,CancellationToken,object> fetch;
  public ReviewMetadataStore(string root,Func<string,CancellationToken,object> fetch=null){
   folder=Path.Combine(root,"match-intelligence");this.fetch=fetch??ArchiveTransport.Get;
  }
  string FileFor(string prefix,long id){return Path.Combine(folder,prefix+id.ToString(CultureInfo.InvariantCulture)+".json.gz");}
  public MatchIntelligence Cached(long id){
   var data=Read<MatchIntelligence>(FileFor("review-",id));
   return data!=null&&data.Version==MatchIntelligence.Schema&&data.Match==id&&data.Players!=null&&data.Players.Length>0&&data.Players.Length<=12&&data.Players.All(p=>p!=null&&p.Account>0&&p.Detail!=null&&p.Detail.Timeline!=null&&p.Detail.Purchases!=null&&p.AbilityIds!=null)&&
    data.Players.Select(p=>p.Slot).Distinct().Count()==data.Players.Length&&data.Moments!=null&&data.Damage!=null?data:null;
  }
  public ReviewPositions Positions(long id){
   var data=Read<ReviewPositions>(FileFor("replay-",id));
   return data!=null&&data.Match==id&&data.Interval>=.25&&data.Interval<=10&&data.Tracks!=null&&data.Tracks.Length<=12&&data.ResolutionX>0&&data.ResolutionY>0&&
    data.Tracks.All(t=>t!=null&&t.X!=null&&t.Y!=null&&t.X.Length==t.Y.Length&&t.X.Length<=57601)?data:null;
  }
  public MatchIntelligence Load(long id,bool online,CancellationToken token,bool refresh=false){
   var cached=Cached(id);
   if(cached!=null&&!refresh||!online)return cached;
   return Remember(id,fetch("/v1/matches/"+id+"/metadata",token),token);
  }
  public MatchIntelligence Remember(long id,object raw,CancellationToken token){
   token.ThrowIfCancellationRequested();
   ReviewPositions tracks;
   var data=MatchIntelligence.Parse(id,raw,out tracks);
   if(data==null)return null;
   lock(writeGate){
    token.ThrowIfCancellationRequested();
    var previous=Cached(id);
    if(previous!=null&&(previous.Players.Length>data.Players.Length||
     previous.Players.Sum(p=>p.Detail.Timeline.Length)>data.Players.Sum(p=>p.Detail.Timeline.Length)||
     previous.VerifiedNamedDamageSources&&!data.VerifiedNamedDamageSources))return previous;
    try{
     if(tracks!=null)Write(FileFor("replay-",id),tracks,"replay-",12,40L*1024*1024);
     Write(FileFor("review-",id),data,"review-",48,20L*1024*1024);
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return data;
  }
  static T Read<T>(string path) where T:class {
   try{
    if(!File.Exists(path)||new FileInfo(path).Length>MaxJson)return null;
    using(var file=File.OpenRead(path))using(var unzip=new GZipStream(file,CompressionMode.Decompress))using(var bytes=new MemoryStream()){
     byte[] buffer=new byte[16384];int n;
     while((n=unzip.Read(buffer,0,buffer.Length))>0){if(bytes.Length+n>MaxJson)return null;bytes.Write(buffer,0,n);}
     return ArchiveTransport.Serializer().Deserialize<T>(System.Text.Encoding.UTF8.GetString(bytes.ToArray()));
    }
   }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
   catch(InvalidOperationException){return null;}catch(ArgumentException){return null;}
  }
  void Write<T>(string path,T data,string prefix,int count,long budget){
   Directory.CreateDirectory(folder);
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    var json=System.Text.Encoding.UTF8.GetBytes(ArchiveTransport.Serializer().Serialize(data));if(json.Length>MaxJson)return;
    using(var file=File.Create(temp))using(var zip=new GZipStream(file,CompressionLevel.Fastest))zip.Write(json,0,json.Length);
    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    long used=0;int files=0;
    foreach(var info in new DirectoryInfo(folder).EnumerateFiles(prefix+"*.json.gz").OrderByDescending(f=>f.LastWriteTimeUtc)){
     used+=info.Length;if(++files>count||used>budget)info.Delete();
    }
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
 }
}
