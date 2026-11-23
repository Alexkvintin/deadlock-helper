using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class ScoutAssessment {
  public int Hero,HeroGames,RecentGames;
  public string[] Observations=new string[0];
  public string[] Evidence=new string[0];
  public bool CheckAntiHeal;
  public string Coverage {
   get { return LocalSnapshot.HeroName(Hero)+" · "+HeroGames+"/"+RecentGames+
     L.Choose(" recent matches on this hero"," недавних матчей на герое"); }
  }
  public static ScoutAssessment Create(IEnumerable<ScoutMatch> history,int hero,Func<long,ScoutMatchDetail> detail,bool? ally) {
   var recent=history.Where(m=>m!=null&&m.Completed&&m.GameMode==1&&(m.Mode==1||m.Mode==4)).OrderByDescending(m=>m.Start).ThenByDescending(m=>m.Id).GroupBy(m=>m.Id).Select(g=>g.First()).Take(20).ToArray();
   var onHero=recent.Where(m=>hero>0&&m.Hero==hero).ToArray();
   var result=new ScoutAssessment{Hero=hero,HeroGames=onHero.Length,RecentGames=recent.Length};
   if(onHero.Length<5){
    result.Observations=new[]{L.Choose("Too few recent games on this hero for tactical conclusions.","Слишком мало недавних игр на этом герое для тактических выводов.")};
    return result;
   }
   // Keep modes separate so a combined average cannot hide a mismatch in the sample.
   var matches=onHero.GroupBy(m=>m.Mode).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key==4?0:1).First().ToArray();
   if(matches.Length<5){
    result.Observations=new[]{L.Choose("Too few games in a single mode to compare.","Мало игр в одном режиме для сравнения.")};
    return result;
   }
   var samples=matches.Select(m=>new{Match=m,Detail=detail(m.Id)}).Where(x=>x.Detail!=null&&x.Detail.Available&&x.Detail.Hero==hero&&
    (x.Detail.Match==0||x.Detail.Match==x.Match.Id)&&x.Detail.Seconds>=600&&Math.Abs(x.Detail.Seconds-x.Match.Duration.Value)<=30).Select(x=>x.Detail).ToArray();
   var lines=new List<string>();
   var facts=new List<string>();
   string mode=matches[0].Mode==4?L.Choose("ranked","рейтинговых"):L.Choose("unranked","обычных");
   Action<string,double,int,string> add=(label,value,count,action)=>{
    string text=label+" "+ScoutProfileData.N(value)+" ("+count+" "+mode+")";
    facts.Add(text);
    lines.Add(text+(action.Length>0?". "+action:""));
   };
   var support=samples.Where(d=>d.TeamHealing.HasValue).ToArray();
   if(support.Length>=5&&support.Count(d=>d.TeamHealing.Value*60.0/d.Seconds>=100)>=Math.Ceiling(support.Length*.6)){
    result.CheckAntiHeal=ally==false;
    add(L.Choose("Ally healing/min","Лечение союзников/мин"),support.Sum(d=>d.TeamHealing.Value)*60.0/support.Sum(d=>d.Seconds),support.Length,
     ally==true?L.Choose("Coordinate within healing range.","Учитывайте радиус лечения."):ally==false?L.Choose("Check the current build for healing before buying a counter.","Проверьте текущую сборку на лечение перед покупкой контрпредмета."):"");
   }
   var objectives=samples.Where(d=>d.Objectives.HasValue).ToArray();
   if(objectives.Length>=5&&objectives.Count(d=>d.Objectives>0)>=Math.Ceiling(objectives.Length*.6)){
    add(L.Choose("Objective damage/min","Урон строениям/мин"),objectives.Sum(d=>d.Objectives.Value)*60.0/objectives.Sum(d=>d.Seconds),objectives.Length,
     ally==true?L.Choose("Coordinate objective attempts.","Согласуйте атаки строений."):ally==false?L.Choose("Watch objective pressure.","Следите за давлением на строения."):"");
   }
   var combat=matches.Where(m=>m.Duration>=600&&m.Deaths.HasValue).ToArray();
   if(combat.Length>=5){
    add(L.Choose("Deaths per 10 min","Смертей за 10 мин"),combat.Sum(m=>m.Deaths.Value)*600.0/combat.Sum(m=>m.Duration.Value),combat.Length,
     ally==false?L.Choose("Look for openings after a pick.","Используйте окно после убийства."):L.Choose("Coordinate before committing.","Согласуйте вход в бой."));
   }
   var contribution=matches.Where(m=>m.Duration>=600&&m.Kills.HasValue&&m.Assists.HasValue).ToArray();
   if(contribution.Length>=5)add(L.Choose("Kills + assists per 10 min","Убийства + помощь за 10 мин"),
    contribution.Sum(m=>m.Kills.Value+(long)m.Assists.Value)*600.0/contribution.Sum(m=>m.Duration.Value),contribution.Length,"");
   var damage=samples.Where(d=>d.Damage.HasValue).ToArray();
   if(damage.Length>=5)add(L.Choose("Hero damage/min","Урон героям/мин"),damage.Sum(d=>d.Damage.Value)*60.0/damage.Sum(d=>d.Seconds),damage.Length,
    ally==true?L.Choose("Time your engage with their damage window.","Согласуйте атаку с моментом их урона."):L.Choose("Respect their damage during trades.","Учитывайте их урон при разменах."));
   var economy=matches.Where(m=>m.Duration>=600&&m.Souls.HasValue).ToArray();
   if(economy.Length>=5)add(L.Choose("Net worth/min","Ценность героя/мин"),economy.Sum(m=>m.Souls.Value)*60.0/economy.Sum(m=>m.Duration.Value),economy.Length,
    L.Choose("Check their current items before a fight.","Проверьте текущие предметы перед боем."));
   var scored=matches.Where(m=>m.Won.HasValue).ToArray();
   if(scored.Length>=5){
    string outcomes=L.Choose("Recent results ","Недавние результаты ")+scored.Count(m=>m.Won==true)+"/"+scored.Length+L.Choose(" wins"," побед")+" ("+mode+")";
    lines.Add(outcomes);facts.Add(outcomes);
   }
   if(recent.Length>=10&&onHero.Length>=recent.Length*.7)lines.Insert(0,ally==true?
    L.Choose("Familiar pick. Coordinate around their hero abilities.","Привычный герой. Согласуйте действия вокруг его способностей."):
    L.Choose("Familiar pick. Account for their experience on this hero.","Привычный герой. Учитывайте их опыт на нём."));
   if(lines.Count==0)lines.Add(L.Choose("The available history shows hero experience. Detailed performance is unavailable.","История показывает опыт на герое. Подробная статистика недоступна."));
   // Let an ally's economy and form surface when support/objective evidence is sparse.
   if(ally==true&&objectives.Length<5&&support.Length<5&&lines.Count>3){
    string economyNote=lines.FirstOrDefault(s=>s.StartsWith(L.Choose("Net worth/min","Ценность героя/мин"),StringComparison.Ordinal));
    if(economyNote!=null){lines.Remove(economyNote);lines.Insert(1,economyNote);}
   }
   result.Observations=lines.Take(3).ToArray();
   result.Evidence=facts.ToArray();
   return result;
  }
  public static double[] CompareWindows(IEnumerable<ScoutMatch> matches,int metric,Func<long,ScoutMatchDetail> details){
   var rows=matches.Where(m=>m!=null&&m.Completed&&m.GameMode==1&&(m.Mode==1||m.Mode==4)&&m.Duration>=600)
    .OrderByDescending(m=>m.Start).ThenByDescending(m=>m.Id).GroupBy(m=>m.Id).Select(g=>g.First()).Take(20).ToArray();
   if(rows.Length!=20||rows[0].Hero<=0||rows.Any(m=>m.Hero!=rows[0].Hero||m.Mode!=rows[0].Mode))return null;
   var measured=rows.Select(m=>{
    var detail=metric>=4?details(m.Id):null;
    if(metric>=4&&(detail==null||detail.Hero!=m.Hero||detail.Seconds<600||Math.Abs(detail.Seconds-m.Duration.Value)>30))return (double?)null;
    double? value=ScoutProfileData.Metric(m,detail,metric);
    return metric==1?value*60/m.Duration.Value:metric>=4?value*60/detail.Seconds:value;
   }).ToArray();
   if(measured.Any(v=>!v.HasValue))return null;
   double scale=metric==2?100:1;
   return new[]{measured.Take(10).Average(v=>v.Value)*scale,measured.Skip(10).Average(v=>v.Value)*scale};
  }
  public static ScoutMatch[] Filter(ScoutMatch[] history,int selection,int currentHero){
   switch(selection){
    case 1:return history.Where(m=>m.Mode==4).ToArray();
    case 2:return history.Where(m=>m.Mode==1).ToArray();
    case 3:return history.Where(m=>currentHero>0&&m.Hero==currentHero).ToArray();
    default:return history;
   }
  }
 }
}
