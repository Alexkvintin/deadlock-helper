using System;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class PlaystyleMetric {
  public string Key,Label,Unit;
  public double? Value,Low,High;
  public int Count;
 }
 public sealed class PlayerPlaystyle {
  public int Matches,Hero,Mode;
  public PlaystyleMetric[] Metrics;
  public string[] Contributions;
  static string T(string en,string ru){return L.Choose(en,ru);}
  public static PlayerPlaystyle Measure(PlaystyleScope scope,Func<long,ScoutMatchDetail> lookup){
   var rows=scope.Rows.Where(m=>m!=null&&m.Completed&&m.GameMode==1&&(m.Mode==1||m.Mode==4)&&
    (scope.Hero<=0||m.Hero==scope.Hero)&&(scope.Mode==0||m.Mode==scope.Mode)&&m.Duration>=600)
    .OrderByDescending(m=>m.Start).ThenByDescending(m=>m.Id).GroupBy(m=>m.Id).Select(g=>g.First()).Take(30).ToArray();
   var details=rows.Select(m=>{
    var d=lookup(m.Id);
    return d!=null&&d.Match==m.Id&&d.Hero==m.Hero&&d.Seconds>=600&&Math.Abs(d.Seconds-m.Duration.Value)<=30?d:null;
   }).ToArray();
   Func<ScoutMatchDetail,Func<ScoutMatchDetail,long?>,double?> per=(d,value)=>d!=null&&d.Available?value(d)*60d/d.Seconds:null;
   var metrics=new[]{
    Metric("combat",T("Combat","Бой"),T("hero damage/min","урон героям/мин"),details.Select(d=>per(d,m=>m.Damage)).ToArray()),
    Metric("economy",T("Economy","Экономика"),T("net worth/min","душ/мин"),rows.Select(m=>m.Souls*60d/m.Duration.Value).ToArray()),
    Metric("objectives",T("Objectives","Строения"),T("objective damage/min","урон строениям/мин"),details.Select(d=>per(d,m=>m.Objectives)).ToArray()),
    Metric("support",T("Support","Поддержка"),T("ally healing/min","лечение союзников/мин"),details.Select(d=>per(d,m=>m.TeamHealing)).ToArray()),
    Metric("survival",T("Survivability","Выживаемость"),T("deaths/10 min","смертей/10 мин"),rows.Select(m=>m.Deaths*600d/m.Duration.Value).ToArray()),
    Metric("tempo",T("Early economy","Ранняя экономика"),T("souls at 10:00","души в 10:00"),details.Select(d=>(double?)(d==null?null:
     (d.Timeline??new ReviewSample[0]).Where(s=>s!=null&&s.Second==600&&s.Souls.HasValue).Select(s=>s.Souls).LastOrDefault())).ToArray())
   };
   var positive=new[]{
    Frequent(details.Select(d=>d!=null&&d.Available?d.Objectives:null).ToArray(),T("Dealt objective damage in {0}/{1} recorded games.","Наносил урон строениям в {0}/{1} матчей с данными.")),
    Frequent(details.Select(d=>d!=null&&d.Available?d.TeamHealing:null).ToArray(),T("Healed teammates in {0}/{1} recorded games.","Лечил союзников в {0}/{1} матчей с данными.")),
    Frequent(rows.Select(m=>m.Assists.HasValue?(long?)m.Assists.Value:null).ToArray(),T("Recorded assists in {0}/{1} games.","Записаны ассисты в {0}/{1} матчей."))
   }.Where(s=>s!=null).ToArray();
   return new PlayerPlaystyle{Matches=rows.Length,Hero=scope.Hero,Mode=scope.Mode,Metrics=metrics,Contributions=positive};
  }
  static string Frequent(long?[] values,string caption){
   int total=values.Count(v=>v.HasValue),count=values.Count(v=>v>0);
   return total>=5&&count>total/2?string.Format(caption,count,total):null;
  }
  static PlaystyleMetric Metric(string key,string name,string unit,double?[] values){
   var known=values.Where(v=>v.HasValue&&v>=0).Select(v=>v.Value).ToArray();
   return new PlaystyleMetric{Key=key,Label=name,Unit=unit,Count=known.Length,Value=known.Length>0?(double?)known.Average():null,
    Low=known.Length>1?(double?)known.Min():null,High=known.Length>1?(double?)known.Max():null};
  }
  public string Description(){
   if(Matches==0)return T("No matching completed games in the selected sample.","В выбранной выборке нет завершённых матчей.");
   var combat=Metrics[0];var economy=Metrics[1];var survival=Metrics[4];
   string first=combat.Count>0?
    T("Recorded hero damage averaged ","Средний урон героям составил ")+ScoutProfileData.N(combat.Value)+" "+combat.Unit+
    (survival.Count>0?T(", with ",", зафиксировано ")+ScoutProfileData.N(survival.Value)+" "+survival.Unit+".":"."):
    economy.Count>0?T("The available games show an average economy of ","Средняя экономика в доступных матчах составила ")+ScoutProfileData.N(economy.Value)+" "+economy.Unit+".":
    T("Detailed match totals are unavailable.","Подробные итоги матчей недоступны.");
   return first+(Matches<10?T(" Preliminary sample."," Предварительная выборка."):"");
  }
 }
 public sealed class PlaystyleScope {
  public ScoutMatch[] Rows;
  public int Hero,Mode;
 }
}
