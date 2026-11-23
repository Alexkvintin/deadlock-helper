using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class PerformanceSample {
  public long Account, Match, End;
  public int Hero, RankTier, Mode, Seconds;
  public string Patch;
  public int? Kills, Deaths, Assists;
  public long? Damage, Objectives, AllyHealing, NetWorth;

  public bool Complete {
   get { return Account>0&&Match>0&&End>0&&Hero>0&&RankTier>=1&&RankTier<=11&&(Mode==1||Mode==4)&&Seconds>=600&&Seconds<=7000&&
     !string.IsNullOrWhiteSpace(Patch)&&Kills>=0&&Deaths>=0&&Assists>=0&&Damage>=0&&Objectives>=0&&AllyHealing>=0&&NetWorth>=0; }
  }
  internal bool SameCohort(PerformanceSample other) {
   return Hero==other.Hero&&RankTier==other.RankTier&&Mode==other.Mode&&Patch==other.Patch&&Seconds/600==other.Seconds/600;
  }
  internal double[] Rates() {
   double tenMinutes=600.0/Seconds;
   return new[]{(Kills.Value+Assists.Value)*tenMinutes/(1+Deaths.Value*tenMinutes),-Deaths.Value*tenMinutes,
     Damage.Value*tenMinutes,Objectives.Value*tenMinutes,AllyHealing.Value*tenMinutes,NetWorth.Value*tenMinutes};
  }
 }

 // Research only. No Scout tag consumes these estimates.
 public static class PerformanceCalibration {
  static readonly double[] Weights={.175,.175,.25,.15,.15,.10};
  public static double? Score(long account,long before,int sampleSize,IEnumerable<PerformanceSample> history,IEnumerable<PerformanceSample> baseline) {
   if(account<=0||before<=0||sampleSize<10)return null;
   var past=Eligible(history,before).Where(s=>s.Account==account).OrderByDescending(s=>s.End).ThenByDescending(s=>s.Match).Take(sampleSize).ToArray();
   if(past.Length<sampleSize||past.Any(s=>!past[0].SameCohort(s)))return null;
   var targetMatches=new HashSet<long>(past.Select(s=>s.Match));
   var reference=Eligible(baseline,before).Where(s=>s.Account!=account&&past[0].SameCohort(s)&&!targetMatches.Contains(s.Match))
    .GroupBy(s=>s.Account).Select(g=>Mean(g.OrderByDescending(s=>s.End).ThenByDescending(s=>s.Match).Take(sampleSize).Select(row=>row.Rates()).ToArray())).ToArray();
   if(reference.Length<30)return null;
   var target=Mean(past.Select(s=>s.Rates()).ToArray());
   double score=0;
   for(int i=0;i<Weights.Length;i++){
    int column=i;
    double percentile=(reference.Count(row=>row[column]<target[column])+.5*reference.Count(row=>row[column]==target[column]))/reference.Length;
    score+=percentile*Weights[i];
   }
   return score*100;
  }
  static IEnumerable<PerformanceSample> Eligible(IEnumerable<PerformanceSample> rows,long before) {
   return rows.Where(s=>s!=null&&s.Complete&&s.End<before).GroupBy(s=>new{s.Account,s.Match}).Where(g=>g.Count()==1).Select(g=>g.First());
  }
  static double[] Mean(double[][] rates) {
   return Enumerable.Range(0,Weights.Length).Select(i=>rates.Average(r=>r[i])).ToArray();
  }
  public static string Classify(double? score) {
   return !score.HasValue?"unavailable":score>=85?"high":score<=15?"low":"middle";
  }
 }
}
