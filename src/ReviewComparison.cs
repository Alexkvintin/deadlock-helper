using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
 public enum ReviewSort { Combat, HeroDamage, ObjectiveDamage, Healing, Economy, Impact }
 public sealed class ReviewMetric {
  public string Label,Unit;
  public double? First,Second;
  public double? Difference { get { return First-Second; } }
 }
 public sealed class ReviewLeader {
  public string Label,Unit;
  public double Value;
  public Player[] Players;
  public int Available;
 }
 public static class ReviewComparison {
  public static double? Value(ImpactRow row,ReviewSort sort){
   var p=row.Player;
   switch(sort){
    case ReviewSort.Combat:
     return p.Kills.HasValue&&p.Deaths.HasValue&&p.Assists.HasValue?(p.Kills.Value+(double)p.Assists.Value)/Math.Max(1,p.Deaths.Value):(double?)null;
    case ReviewSort.HeroDamage:return p.Damage;
    case ReviewSort.ObjectiveDamage:return p.ObjectDamage;
    case ReviewSort.Healing:return p.Healing;
    case ReviewSort.Economy:return p.Souls;
    default:return row.Score;
   }
  }
  public static ImpactRow[] Order(ImpactRow[] rows,ReviewSort sort,bool descending){
   return rows.GroupBy(r=>r.Player.Team).OrderBy(g=>g.Key).SelectMany(g=>g
    .OrderByDescending(r=>Value(r,sort).HasValue)
    .ThenBy(r=>Value(r,sort)*(descending?-1:1))
    .ThenBy(r=>r.Player.Slot)).ToArray();
  }
  public static long? TeamTotal(IEnumerable<Player> roster,int team,Func<Player,long?> field){
   var results=roster.Where(p=>p.Team==team).Select(field).ToArray();
   return results.Length==6&&results.All(v=>v.HasValue)?results.Sum(v=>v.Value):(long?)null;
  }
  public static double? TeamShare(long? value,long? total){
   return value.HasValue&&value>=0&&total>0&&value<=total?(double?)(100d*value.Value/total.Value):null;
  }
  public static ReviewLeader TeamDamageLeader(IEnumerable<Player> roster){
   var players=roster.ToArray();
   var totals=new[]{TeamTotal(players,2,p=>p.Damage),TeamTotal(players,3,p=>p.Damage)};
   if(totals.Any(v=>!(v>0)))return null;
   var scored=players.Where(p=>p.Team==2||p.Team==3).Select(p=>new{Player=p,Share=TeamShare(p.Damage,totals[p.Team-2])}).Where(v=>v.Share.HasValue).ToArray();
   if(scored.Length!=12)return null;
   double best=scored.Max(v=>v.Share.Value);
   return new ReviewLeader{Label=L.Choose("Team damage share","Доля урона команды"),Unit="%",Value=best,
    Players=scored.Where(v=>v.Share==best).Select(v=>v.Player).ToArray(),Available=scored.Length};
  }
  public static float BarWidth(double? value,double max,float width){
   if(!value.HasValue||value.Value<=0||max<=0||width<=0)return 0;
   return Math.Min(width,Math.Max(1,(float)(value.Value/max*width)));
  }
  public static string Format(double? value,bool decimalPoints,bool signed=false){
   if(!value.HasValue)return "—";
   double rounded=Math.Round(value.Value,decimalPoints?2:0,MidpointRounding.AwayFromZero);
   return (signed&&rounded>0?"+":"")+rounded.ToString(decimalPoints?"N2":"N0",ScoutProfileData.Culture);
  }
  static string[] Labels(){return new[]{L.Choose("Hero damage","Урон героям"),L.Choose("Objective damage","Урон строениям"),L.Choose("Healing","Лечение"),
    L.Choose("Net worth","Экономика"),L.Choose("Impact Score","Индекс вклада")};}
  static string[] Units(){return new[]{L.Choose(" damage"," урона"),L.Choose(" damage"," урона"),L.Choose(" HP"," ОЗ"),L.Choose(" souls"," душ"),L.Choose(" pts"," баллов")};}
  static double?[] Totals(ImpactRow row){return new double?[]{row.Player.Damage,row.Player.ObjectDamage,row.Player.Healing,row.Player.Souls,row.Score};}
  public static ReviewMetric[] Between(ImpactRow first,ImpactRow second){
   var labels=Labels();var units=Units();var a=Totals(first);var b=Totals(second);
   var metrics=new List<ReviewMetric>{
    new ReviewMetric{Label=L.Choose("Kills","Убийства"),First=first.Player.Kills,Second=second.Player.Kills,Unit=""},
    new ReviewMetric{Label=L.Choose("Deaths","Смерти"),First=first.Player.Deaths,Second=second.Player.Deaths,Unit=""},
    new ReviewMetric{Label=L.Choose("Assists","Помощь"),First=first.Player.Assists,Second=second.Player.Assists,Unit=""}
   };
   metrics.AddRange(Enumerable.Range(0,labels.Length).Select(i=>new ReviewMetric{Label=labels[i],Unit=units[i],First=i==4?DisplayImpact(a[i]):a[i],Second=i==4?DisplayImpact(b[i]):b[i]}));
   return metrics.ToArray();
  }
  static double? DisplayImpact(double? value){return value.HasValue?Math.Round(value.Value,2,MidpointRounding.AwayFromZero):(double?)null;}
  public static ReviewLeader[] Leaders(ImpactRow[] rows){
   var labels=Labels();var units=Units();var values=rows.Select(Totals).ToArray();var result=new List<ReviewLeader>();
   for(int i=0;i<labels.Length;i++){
    int column=i;var known=values.Select((v,index)=>new{Value=v[column],Index=index}).Where(v=>v.Value.HasValue).ToArray();
    if(known.Length==0)continue;
    double best=known.Max(v=>v.Value.Value);
    result.Add(new ReviewLeader{Label=labels[i],Unit=units[i],Value=best,Available=known.Length,Players=known.Where(v=>v.Value.Value==best).Select(v=>rows[v.Index].Player).ToArray()});
   }
   return result.ToArray();
  }
 }
}
