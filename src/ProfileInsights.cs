using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class LanePoint {
  public int Second;
  public HeroMetric[] Metrics;
 }
 public sealed class LaneGroup {
  public int Mode,Games,Recorded;
  public LanePoint[] Points;
  public double[] Distribution;
 }
 public sealed class ItemPreference {
  public long Id;
  public int Games,Total;
  public double FirstPurchase;
 }
 public sealed class HeroEventCount {
  public int Hero,Count,Total;
 }
 public static class ProfileInsights {
  static readonly int[] Checkpoints={180,300,360,540,600};
  public static LaneGroup[] Laning(ScoutMatch[] sample,Func<long,ScoutMatchDetail> lookup){
   return sample.GroupBy(m=>m.Mode).OrderByDescending(g=>g.Key).Select(mode=>{
    var matches=mode.Select(m=>HeroAnalytics.Early(m,HeroAnalytics.Detail(m,lookup))).ToArray();
    return new LaneGroup{Mode=mode.Key,Games=matches.Length,Recorded=matches.Count(m=>m.Length>0),
     Points=Checkpoints.Select(second=>{
      var exact=matches.Select(r=>r.FirstOrDefault(p=>p.Second==second)).Where(p=>p!=null).ToArray();
      return new LanePoint{Second=second,Metrics=new[]{
       Measure("souls",exact,p=>p.Souls),Measure("hits",exact,p=>p.LastHits),Measure("denies",exact,p=>p.Denies),
       Measure("damage",exact,p=>p.Damage),Measure("kills",exact,p=>p.Kills),Measure("deaths",exact,p=>p.Deaths),Measure("assists",exact,p=>p.Assists)
      }};
     }).ToArray(),
     Distribution=matches.SelectMany(r=>r.Where(p=>p.Second==600&&p.Souls.HasValue)).Select(p=>(double)p.Souls.Value).OrderBy(n=>n).ToArray()
    };
   }).ToArray();
  }
  static HeroMetric Measure(string key,IEnumerable<ReviewSample> points,Func<ReviewSample,long?> select){return HeroAnalytics.Metric(key,points.Select(p=>(double?)select(p)));}
  public static ItemPreference[] Items(ScoutMatchDetail[] details,Func<long,bool> shop){
   var records=details.Where(d=>d.Available&&d.Purchases!=null&&d.Purchases.Any(p=>p!=null&&shop(p.Item))).ToArray();
   return records.SelectMany(d=>d.Purchases.Where(p=>p!=null&&shop(p.Item)).GroupBy(p=>p.Item).Select(g=>g.OrderBy(p=>p.Second).First()))
    .GroupBy(p=>p.Item).Select(g=>new ItemPreference{Id=g.Key,Games=g.Count(),Total=records.Length,FirstPurchase=g.Average(p=>p.Second)})
    .OrderByDescending(p=>p.Games).ThenBy(p=>p.FirstPurchase).ThenBy(p=>p.Id).ToArray();
  }
  public static HeroEventCount[] Encounters(ScoutMatchDetail[] details,string kind){
   var events=details.Where(d=>d.PayloadVersion>=6).SelectMany(d=>(d.Events??new ReviewEvent[0]).Where(e=>e!=null&&(e.Enemy||d.PayloadVersion==6)))
    .Where(e=>e!=null&&e.Kind==kind&&e.Hero>0).ToArray();
   return events.GroupBy(e=>e.Hero).Select(g=>new HeroEventCount{Hero=g.Key,Count=g.Count(),Total=events.Length})
    .OrderByDescending(e=>e.Count).ThenBy(e=>e.Hero).ToArray();
  }
 }
}
