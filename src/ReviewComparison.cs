using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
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
   metrics.AddRange(Enumerable.Range(0,labels.Length).Select(i=>new ReviewMetric{Label=labels[i],Unit=units[i],First=a[i],Second=b[i]}));
   return metrics.ToArray();
  }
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
