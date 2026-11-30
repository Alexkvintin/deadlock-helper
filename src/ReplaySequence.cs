using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public enum ReplayCategory { Combat, Objective, Acquisition, Sale, World }
 public sealed class ReplayEntry {
  public readonly ReplayCategory Category;
  public readonly int Second,Team;
  public readonly Player Actor,Target;
  public readonly long Item;
  public readonly int? Objective;
  public readonly string Kind;
  public readonly double? X,Y;
  public readonly ReplayDemoEvent Demo;
  public bool Kill{get{return Category==ReplayCategory.Combat&&(Demo==null||Demo.Kind=="kill")&&Actor!=null&&Target!=null&&Actor.Team!=Target.Team;}}
  internal ReplayEntry(ReplayCategory category,int second,int team,Player actor,Player target,long item,string kind,int? objective=null,double? x=null,double? y=null,ReplayDemoEvent demo=null){
   Category=category;Second=second;Team=team;Actor=actor;Target=target;Item=item;Kind=kind;Objective=objective;X=x;Y=y;Demo=demo;
  }
  static string T(string en,string ru){return L.Choose(en,ru);}
  public static string CategoryName(ReplayCategory category){
   switch(category){
    case ReplayCategory.Combat:return T("Combat","Бой");
    case ReplayCategory.Objective:return T("Objectives","Объекты");
    case ReplayCategory.Acquisition:return T("Acquired","Предметы");
    case ReplayCategory.Sale:return T("Sold","Продажи");default:return T("World & actions","Карта и действия");
   }
  }
  public string Label(Func<long,ReviewItem> catalogue){
   string actor=Actor==null?"":Actor.HeroName;
   if(Demo!=null&&Category==ReplayCategory.World){
    string name=Demo.Name;
    var item=Item>0?catalogue(Item):null;
    if(item!=null)name=item.Name;
    if(name.StartsWith("ability_",StringComparison.Ordinal))name=name.Substring(8).Replace('_',' ');
    string title;
    switch(Demo.Kind){
     case "assist":title=T("Assisted against","Помощь против")+" "+(Target==null?"":Target.HeroName);break;
     case "respawn":title=T("Alive again (sampled)","Снова в игре (по срезу)");break;
     case "neutral_hit":title=T("Hit a neutral","Удар по нейтралу");break;
     case "neutral_lost":title=T("Neutral lost after hit (inferred)","Нейтрал исчез после удара (вывод)");break;
     case "sinner_spawned":title=T("Sinner’s Sacrifice appeared","Появилась Жертва грешника");break;
     case "sinner_reset":title=T("Sinner’s Sacrifice reset","Жертва грешника восстановлена");break;
     case "sinner_hit":title=T("Hit Sinner’s Sacrifice","Удар по Жертве грешника");break;
     case "sinner_spent":title=T("Sinner’s Sacrifice spent (health)","Жертва грешника исчерпана (по здоровью)");break;
     case "breakable_broken":title=T("Breakable disappeared","Разрушаемый объект исчез")+(name.Length>0?" · "+name.Replace("citadel_breakable_prop_","").Replace("citadel_breakable_","").Replace('_',' '):"");break;
     case "buff_broken":title=T("Buff container disappeared","Контейнер усиления исчез");break;
     case "bonus":title=T("Stat bonus changed","Изменился бонус характеристики")+" · "+name.Replace('_',' ');break;
     case "modifier":title=T("Recorded modifier","Записанный эффект")+" · "+name.Replace('_',' ');break;
     case "ability":title=T("Ability used","Применена способность")+" · "+name;break;
     case "upgrade":title=T("Ability upgrade","Улучшение способности")+(name.Length>0?" · "+name:"");break;
     case "urn":title=T("Soul Urn","Урна душ")+" · "+name.Replace('_',' ');break;
     default:title=T("Recorded action","Действие из записи");break;
    }
    string amount="";
    if(Demo.Value.HasValue){
     string value=Demo.Value.Value.ToString("0.##",ScoutProfileData.Culture);
     if(Demo.Kind=="neutral_hit"||Demo.Kind=="sinner_hit")amount=" · "+value+" "+T("damage","урона");
     else if(Demo.Kind=="upgrade")amount=" · "+T("tier ","уровень ")+value;
     else amount=" · "+Demo.Value.Value.ToString("+0.##;-0.##;0",ScoutProfileData.Culture);
    }
    return (actor.Length>0?actor+" · ":"")+title+amount;
   }
   switch(Category){
    case ReplayCategory.Combat:
     return Kill?actor+T(" defeated "," → ")+Target.HeroName:
      Target!=null?Target.HeroName+T(" died"," погибает"):T("Recorded death","Записанная смерть");
    case ReplayCategory.Objective:
     if(Demo!=null&&Demo.Kind=="objective_zero")return T("Objective reached zero health","Здоровье цели упало до нуля")+" · "+Demo.Name.Replace('_',' ');
     string eventName=Kind=="midboss"?T("Mid Boss defeated","Мид-босс повержен"):Objective>=1&&Objective<=4?
      T("Guardian destroyed","Страж разрушен"):Objective>=5&&Objective<=8?T("Walker destroyed","Уокер разрушен"):
      T("Structure destroyed","Строение разрушено");
     return Team==2||Team==3?eventName+" · "+Patrons.Name(Team):eventName;
    default:
     var item=catalogue(Item);
     return actor+" · "+(Category==ReplayCategory.Sale?T("Sold ","Продажа "):T("Acquired ","Предмет "))+
      (item==null?T("Item #","Предмет №")+Item:item.Name);
   }
  }
  public Color Color{get{
   switch(Category){case ReplayCategory.Combat:return WorkspaceSkin.Danger;case ReplayCategory.Objective:return WorkspaceSkin.Gold;
    case ReplayCategory.Acquisition:return WorkspaceSkin.Teal;case ReplayCategory.World:return WorkspaceSkin.Blue;default:return WorkspaceSkin.Violet;}
  }}
  public static Color TeamColor(int team){return team==2?WorkspaceSkin.Gold:team==3?WorkspaceSkin.Blue:WorkspaceSkin.Muted;}
 }
 public sealed class ReplaySequence {
  public readonly ReplayEntry[] Entries;
  public readonly Dictionary<int,Player> Players;
  readonly Dictionary<Player,int[]> deathTimes;
  public ReplaySequence(MatchSummary summary,MatchIntelligence data,Func<long,ReviewItem> catalogue,ReplayDemoData demo=null){
   Players=new Dictionary<int,Player>();
   deathTimes=new Dictionary<Player,int[]>();
   if(data!=null&&summary.MatchId!=data.Match.ToString(System.Globalization.CultureInfo.InvariantCulture))data=null;
   if(demo!=null&&summary.MatchId!=demo.Match.ToString(System.Globalization.CultureInfo.InvariantCulture))demo=null;
   if(data==null&&demo==null){Entries=new ReplayEntry[0];return;}
   var metadataPlayers=new Dictionary<int,Player>();
   foreach(var player in summary.Players){
    var record=data==null?null:data.Player(player);
    if(record!=null)metadataPlayers[record.Slot]=player;
    if(demo!=null){if(demo.Find(player)!=null)Players[player.Slot]=player;}
    else if(record!=null)Players[record.Slot]=player;
   }
   var events=new List<ReplayEntry>();
   foreach(var moment in data==null?new ReviewMoment[0]:data.Moments){
    if(moment.Second<0||moment.Second>data.Duration)continue;
    Player target,actor;metadataPlayers.TryGetValue(moment.Slot,out target);metadataPlayers.TryGetValue(moment.OtherSlot,out actor);
    if(moment.Kind=="death"){
     // Respect the recorded victim even when the killer cannot be linked to a participant.
     if(target!=null)events.Add(new ReplayEntry(ReplayCategory.Combat,moment.Second,target.Team,actor,target,0,moment.Kind,null,moment.X,moment.Y));
    }else if(moment.Kind=="objective"||moment.Kind=="midboss")
     events.Add(new ReplayEntry(ReplayCategory.Objective,moment.Second,moment.Team,null,null,0,moment.Kind,moment.ObjectiveId));
   }
   foreach(var pair in Players){
    var record=data==null?null:data.Player(pair.Value);if(record==null)continue;
    var detail=record.Detail;
    foreach(var item in ReviewInventoryAnalysis.Build(detail,catalogue).Events.Where(e=>e.Item!=null&&e.Item.Shop))
     events.Add(new ReplayEntry(item.Sale?ReplayCategory.Sale:ReplayCategory.Acquisition,item.Second,pair.Value.Team,pair.Value,null,item.Record.Item,"item"));
   }
   if(demo!=null){
    int metadataCount=events.Count;
    var identities=summary.Players.Where(p=>demo.Find(p)!=null).GroupBy(p=>p.Hero).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single());
    foreach(var ev in demo.Events){
     Player actor,target;identities.TryGetValue(ev.Actor,out actor);identities.TryGetValue(ev.Target,out target);
     var category=ev.Kind=="purchase"?ReplayCategory.Acquisition:ev.Kind=="sale"?ReplayCategory.Sale:ev.Kind=="kill"?ReplayCategory.Combat:ev.Kind=="objective_zero"?ReplayCategory.Objective:ReplayCategory.World;
     if(category==ReplayCategory.Combat&&target==null)continue;
     if((category==ReplayCategory.Acquisition||category==ReplayCategory.Sale)&&(actor==null||ev.Item==0))continue;
     if(category==ReplayCategory.Combat&&(actor==null||actor.Team==target.Team))actor=null;
     double? x=ev.X,y=ev.Y;
     if(!x.HasValue){var sample=demo.Sample(demo.Find(target??actor),ev.Second);if(sample!=null){x=sample.X;y=sample.Y;}}
     events.Add(new ReplayEntry(category,ev.Second,actor==null?0:actor.Team,actor,target,ev.Item,ev.Kind,null,x,y,ev));
    }
    var exact=events.Skip(metadataCount).Where(e=>e.Category!=ReplayCategory.World).ToLookup(e=>Tuple.Create(e.Category,e.Actor,e.Target,e.Item));
    events.RemoveAll(e=>e.Demo==null&&e.Category!=ReplayCategory.Objective&&exact[Tuple.Create(e.Category,e.Actor,e.Target,e.Item)].Any(d=>Math.Abs(d.Second-e.Second)<=2));
   }
   Entries=events.Where(e=>e.Demo==null).GroupBy(e=>Tuple.Create(e.Second,e.Category,e.Actor,e.Target,e.Item,e.Kind,e.Team,e.Objective)).Select(g=>g.First()).Concat(events.Where(e=>e.Demo!=null))
    .OrderBy(e=>e.Second).ThenBy(e=>e.Category).ToArray();
   foreach(var group in Entries.Where(e=>e.Category==ReplayCategory.Combat&&e.Target!=null).GroupBy(e=>e.Target))
    deathTimes[group.Key]=group.Select(e=>e.Second).Distinct().OrderBy(t=>t).ToArray();
  }
  public bool HasDeath(Player player,double from,double to){
   int[] seconds;if(!deathTimes.TryGetValue(player,out seconds))return false;
   int at=Array.BinarySearch(seconds,(int)Math.Floor(from)+1);if(at<0)at=~at;
   return at<seconds.Length&&seconds[at]<=to;
  }
  public static int AtOrBefore(ReplayEntry[] list,double seconds){
   int first=0,end=list.Length;
   while(first<end){
    int middle=(first+end)/2;
    if(list[middle].Second<=seconds)first=middle+1;else end=middle;
   }
   return first-1;
  }
 }
 public static class ReplayMovement {
  // Keep an observed point on screen for its sample period. A visual tween is limited
  // to two adjacent, live positions with plausible displacement and no recorded death.
  public static PointF? At(ReviewPositions positions,ReviewTrack track,double time,bool smooth,Func<double,double,bool> death){
   int frame=positions.Frame(time);
   var start=track.At(frame,positions.ResolutionX,positions.ResolutionY);
   if(!start.HasValue)return null;
   double from=frame*positions.Interval,to=(frame+1)*positions.Interval;
   if(death!=null&&death(from,time))return null;
   if(!smooth)return start;
   var finish=track.At(frame+1,positions.ResolutionX,positions.ResolutionY);
   if(!finish.HasValue||!Continuous(start.Value,finish.Value,positions.Interval)||death!=null&&death(from,to))return start;
   var fraction=Math.Max(0,Math.Min(1,(time-from)/positions.Interval));
   return new PointF(start.Value.X+(float)((finish.Value.X-start.Value.X)*fraction),start.Value.Y+(float)((finish.Value.Y-start.Value.Y)*fraction));
  }
  public static bool Continuous(PointF a,PointF b,double interval){
   double x=b.X-a.X,y=b.Y-a.Y,limit=Math.Min(1800,1250*interval);
   return x*x+y*y<=limit*limit;
  }
 }
}
