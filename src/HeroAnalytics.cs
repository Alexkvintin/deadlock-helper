using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DeadlockOverlay {
 public sealed class HeroMatchup {
  public int Hero,Matches,Wins;
  public long Last;
  public int Losses{get{return Matches-Wins;}}
  public double Rate{get{return 100d*Wins/Matches;}}
  public int Evidence{get{return Matches<5?0:Matches<10?1:2;}}
 }
 public sealed class HeroMetric {
  public string Key;
  public int Count;
  public double? Value;
 }
 public static class HeroAnalytics {
  public const int EarlyWindowSeconds=600;
  public static ScoutMatch[] Sample(IEnumerable<ScoutMatch> history,int hero=0,int mode=0,int limit=30){
   return history.Where(m=>m!=null&&m.Completed&&m.GameMode==1&&(m.Mode==1||m.Mode==4)&&
    (mode==0||m.Mode==mode)&&(hero==0||m.Hero==hero))
    .OrderByDescending(m=>m.Start).ThenByDescending(m=>m.Id).GroupBy(m=>m.Id).Select(g=>g.First()).Take(limit).ToArray();
  }
  public static ScoutMatchDetail Detail(ScoutMatch match,Func<long,ScoutMatchDetail> find){
   var detail=find(match.Id);
   return detail!=null&&detail.Match==match.Id&&detail.Hero==match.Hero&&
    match.Duration.HasValue&&Math.Abs((long)detail.Seconds-match.Duration.Value)<=30?detail:null;
  }
  public static HeroMetric Metric(string key,IEnumerable<double?> source){
   var values=source.Where(v=>v.HasValue&&v.Value>=0&&!double.IsInfinity(v.Value)).Select(v=>v.Value).ToArray();
   return new HeroMetric{Key=key,Count=values.Length,Value=values.Length==0?(double?)null:values.Average()};
  }
  public static double? PerMinute(long? amount,int? duration){return duration>0&&amount>=0?amount.Value*60d/duration.Value:(double?)null;}
  public static HeroMetric[] Metrics(ScoutMatch[] sample,Func<long,ScoutMatchDetail> find){
   var details=sample.Select(m=>new{Match=m,Detail=Detail(m,find)}).ToArray();
   return new[]{
    Metric("win",sample.Select(m=>m.Won.HasValue?(double?)(m.Won.Value?100:0):null)),
    Metric("ranked",sample.Where(m=>m.Mode==4).Select(m=>m.Won.HasValue?(double?)(m.Won.Value?100:0):null)),
    Metric("kda",sample.Select(ScoutProfileData.Ratio)),
    Metric("damage",details.Select(x=>PerMinute(x.Detail!=null&&x.Detail.Available?x.Detail.Damage:null,x.Match.Duration))),
    Metric("objectives",details.Select(x=>PerMinute(x.Detail!=null&&x.Detail.Available?x.Detail.Objectives:null,x.Match.Duration))),
    Metric("economy",sample.Select(m=>PerMinute(m.Souls,m.Duration))),
    Metric("healing",details.Select(x=>PerMinute(x.Detail!=null&&x.Detail.Available?x.Detail.Healing:null,x.Match.Duration))),
    Metric("deaths",sample.Select(m=>PerMinute(m.Deaths,m.Duration)*10)),
    Metric("duration",sample.Select(m=>(double?)m.Duration/60))
   };
  }
  public static HeroMetric[][] RecentForm(ScoutMatch[] sample,Func<long,ScoutMatchDetail> find){
   if(sample.Length<20)return new HeroMetric[0][];
   return new[]{Metrics(sample.Take(10).ToArray(),find),Metrics(sample.Skip(10).Take(10).ToArray(),find)};
  }
  public static HeroMatchup[] Against(IEnumerable<ScoutMatch> matches,Func<long,ScoutMatchDetail> find){
   int ignored;return Against(matches,find,out ignored);
  }
  public static HeroMatchup[] Against(IEnumerable<ScoutMatch> matches,Func<long,ScoutMatchDetail> find,out int verified){
   verified=0;
   var totals=new Dictionary<int,HeroMatchup>();
   foreach(var match in matches.GroupBy(m=>m.Id).Select(g=>g.First())){
    var detail=Detail(match,find);
    if(detail==null||!match.Won.HasValue||detail.RosterWon!=match.Won||detail.GameMode!=1||
       detail.MatchMode!=match.Mode||detail.OpponentHeroes==null||detail.OpponentHeroes.Length!=6||
       detail.OpponentHeroes.Any(h=>h<=0))continue;
    verified++;
    foreach(int hero in detail.OpponentHeroes.Distinct()){
     HeroMatchup row;
     if(!totals.TryGetValue(hero,out row))totals.Add(hero,row=new HeroMatchup{Hero=hero});
     row.Matches++;
     if(match.Won.Value)row.Wins++;
     row.Last=Math.Max(row.Last,match.Start);
    }
   }
   return totals.Values.OrderByDescending(m=>m.Matches).ThenBy(m=>m.Hero).ToArray();
  }
  public static ReviewSample[] Early(ScoutMatch match,ScoutMatchDetail detail){
   return detail!=null&&detail.Match==match.Id&&detail.Hero==match.Hero&&detail.Timeline!=null?
    detail.Timeline.Where(s=>s!=null&&s.Second>=0&&s.Second<=EarlyWindowSeconds).OrderBy(s=>s.Second).ToArray():new ReviewSample[0];
  }
  public static HeroMatchup[] ParseGlobal(object raw,int hero){
   if(!(raw is object[]))throw new System.IO.InvalidDataException("Expected a matchup array");
   return ((object[])raw).Select(Json.Obj).Where(r=>Json.Number(r,"hero_id")==hero).Select(r=>{
    var enemy=HeroCatalog.ParseId(Json.Number(r,"enemy_hero_id"));var wins=Json.Number(r,"wins");var count=Json.Number(r,"matches_played");
    return enemy>0&&count>=100&&count<=int.MaxValue&&wins>=0&&wins<=count?
     new HeroMatchup{Hero=enemy,Wins=(int)wins.Value,Matches=(int)count.Value}:null;
   }).Where(r=>r!=null).GroupBy(r=>r.Hero).Where(g=>g.Count()==1).Select(g=>g.First()).OrderByDescending(r=>r.Matches).ToArray();
  }
  public static HeroMatchup[] Global(int hero,int mode,DateTime utcNow,CancellationToken token){
   if(hero<=0)throw new ArgumentException("Select a hero");
   return ParseGlobal(GetGlobal(mode,utcNow,token),hero);
  }
  internal static object GetGlobal(int mode,DateTime utcNow,CancellationToken token,RankedSeason season=null){
   if(mode!=4&&mode!=1)throw new ArgumentException("Select an exact match mode");
   long start=(long)(utcNow.AddDays(-30)-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
   if(season!=null)start=season.Start;
   var path="/v1/analytics/hero-counter-stats?game_mode=normal&match_mode="+(mode==4?"ranked":"unranked")+
    "&min_matches=100&min_unix_timestamp="+start.ToString(System.Globalization.CultureInfo.InvariantCulture)+
    (season==null?"":"&max_unix_timestamp="+(season.End-1).ToString(System.Globalization.CultureInfo.InvariantCulture));
   return ArchiveTransport.Get(path,token);
  }
 }
}
