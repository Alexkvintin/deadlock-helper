using System;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace DeadlockOverlay {
 public static class PublicFinalReport {
  public static MatchSummary Create(MatchSummary early,object metadata) {
   if(early==null||early.Players==null||early.Players.Length!=12||early.Players.Count(p=>p.Team==2)!=6||early.Players.Count(p=>p.Team==3)!=6)return null;
   var info=Json.Obj(Json.Get(Json.Obj(metadata),"match_info"));
   if(!FinalMatchMonitor.IsFinal(info,early.MatchId))return null;
   var winner=(int)Json.Number(info,"winning_team").Value+2;
   var duration=Json.Number(info,"duration_s").Value;
   if(early.WinningTeam.HasValue&&early.WinningTeam!=winner||early.DurationSeconds.HasValue&&Math.Abs(duration-early.DurationSeconds.Value)>30)return null;
   var roster=(Json.Get(info,"players") as object[]??new object[0]).Select(Json.Obj).ToArray();
   if(roster.Length!=12||early.Players.Any(p=>p.AccountId<=0||p.Hero<=0)||early.Players.Select(p=>p.AccountId).Distinct().Count()!=12)return null;
   var corrected=new List<Player>();
   var snapshotSeconds=new List<long>();
   var captured=DateTime.UtcNow;
   foreach(var original in early.Players) {
    var identity=roster.Where(p=>Json.Number(p,"account_id")==original.AccountId).ToArray();
    if(identity.Length!=1)return null;
    var row=identity[0];
    if(Json.Number(row,"hero_id")!=original.Hero||Json.Number(row,"team")!=original.Team-2)return null;
    var snapshots=(Json.Get(row,"stats") as object[]??new object[0]).Select(Json.Obj)
     .Select(p=>new{Data=p,Time=Json.Number(p,"time_stamp_s")}).Where(p=>p.Time>=duration-3&&p.Time<=duration+3)
     .OrderByDescending(p=>p.Time).ToArray();
    if(snapshots.Length==0)return null;
    var stats=snapshots[0].Data;
    if(snapshots.Skip(1).TakeWhile(s=>s.Time==snapshots[0].Time).Any(s=>Different(s.Data,stats)))return null;
    var player=new Player{SteamId=original.SteamId,Slot=original.Slot,Team=original.Team,Hero=original.Hero,HeroName=original.HeroName,Name=original.Name,
     HeroSource="public-final",HeroObserved=captured,RankBadge=original.RankBadge,
     Damage=Json.Number(stats,"player_damage"),ObjectDamage=Json.Number(stats,"boss_damage"),Healing=Json.Number(stats,"player_healing"),
     Kills=Json.Number(row,"kills"),Deaths=Json.Number(row,"deaths"),Assists=Json.Number(row,"assists"),Souls=Json.Number(row,"net_worth"),Updated=captured};
    if(!player.Damage.HasValue||!player.ObjectDamage.HasValue||!player.Healing.HasValue||!player.Kills.HasValue||!player.Deaths.HasValue||!player.Assists.HasValue||!player.Souls.HasValue)return null;
    corrected.Add(player);
    snapshotSeconds.Add(snapshots[0].Time.Value);
   }
   return new MatchSummary{MatchId=early.MatchId,Reason=L.Choose("Match completed · verified public final snapshot","Матч завершён · подтверждённый публичный итог"),
    Players=corrected.ToArray(),Captured=captured,DurationSeconds=duration,WinningTeam=winner,Fresh=true,Source="public-final",
    OriginalCapture=early.Captured,Mode=(int)(Json.Number(info,"match_mode")??early.Mode),OwnerAccount=early.OwnerAccount,MatchStartUnix=Json.Number(info,"start_time")??early.MatchStartUnix,PublicSnapshotSeconds=snapshotSeconds.ToArray()};
  }
  static bool Different(Dictionary<string,object> left,Dictionary<string,object> right) {
   return Json.Number(left,"player_damage")!=Json.Number(right,"player_damage")||Json.Number(left,"boss_damage")!=Json.Number(right,"boss_damage")||
    Json.Number(left,"player_healing")!=Json.Number(right,"player_healing");
  }
 }
 public sealed class LateReportLookup {
  readonly Func<string,object> fetch;
  MatchSummary target;
  Task<MatchSummary> work;
  DateTime next,expires;
  int attempts;
  long retryAfterTicks;
  public LateReportLookup(Func<string,object> fetch=null){this.fetch=fetch??ItemAdvisor.Fetch;}
  public void Queue(MatchSummary initial,DateTime now) {
   long id;
   if(initial==null||!long.TryParse(initial.MatchId,out id)||id<=0||initial.Players.Length!=12)return;
   target=initial;next=now.AddSeconds(15);expires=now.AddMinutes(5);attempts=0;
  }
  public MatchSummary Poll(DateTime now,bool enabled) {
   if(!enabled||now>expires)target=null;
   if(work!=null){
    if(!work.IsCompleted)return null;
    var completed=work.Result;work=null;
    if(completed!=null&&target!=null&&completed.MatchId==target.MatchId&&completed.OriginalCapture==target.Captured){target=null;return completed;}
   }
   if(target==null||attempts>=3||now<next||now.Ticks<Interlocked.Read(ref retryAfterTicks))return null;
   var initial=target;attempts++;next=now.AddSeconds(attempts==1?45:90);
   work=Task.Run(()=>{
    try{
     var raw=fetch("https://api.deadlock-api.com/v1/matches/"+initial.MatchId+"/metadata");
     var result=PublicFinalReport.Create(initial,raw);
     if(result!=null&&!UiReview.Active){
      long id;
      if(long.TryParse(result.MatchId,out id))new ReviewMetadataStore(SettingsManager.Folder).Remember(id,raw,CancellationToken.None);
     }
     return result;
    }
    catch(WebException e){
     using(var response=e.Response as HttpWebResponse){
      if(response!=null&&((int)response.StatusCode==429||(int)response.StatusCode==503||(int)response.StatusCode==504))
       Interlocked.Exchange(ref retryAfterTicks,ScoutService.RetryAt(response.Headers["Retry-After"],DateTime.UtcNow).Ticks);
     }
     return null;
    }
    catch(Exception e){Log.Write("Public final metadata lookup",e);return null;}
   });
   return null;
  }
 }
}
