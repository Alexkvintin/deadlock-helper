using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public enum ReplayCategory { Combat, Objective, Acquisition, Sale }
 public sealed class ReplayEntry {
  public readonly ReplayCategory Category;
  public readonly int Second,Team;
  public readonly Player Actor,Target;
  public readonly long Item;
  public readonly int? Objective;
  public readonly string Kind;
  public readonly double? X,Y;
  public bool Kill{get{return Category==ReplayCategory.Combat&&Actor!=null&&Target!=null&&Actor.Team!=Target.Team;}}
  internal ReplayEntry(ReplayCategory category,int second,int team,Player actor,Player target,long item,string kind,int? objective=null,double? x=null,double? y=null){
   Category=category;Second=second;Team=team;Actor=actor;Target=target;Item=item;Kind=kind;Objective=objective;X=x;Y=y;
  }
  static string T(string en,string ru){return L.Choose(en,ru);}
  public static string CategoryName(ReplayCategory category){
   switch(category){
    case ReplayCategory.Combat:return T("Combat","Бой");
    case ReplayCategory.Objective:return T("Objectives","Объекты");
    case ReplayCategory.Acquisition:return T("Acquired","Предметы");
    default:return T("Sold","Продажи");
   }
  }
  public string Label(Func<long,ReviewItem> catalogue){
   string actor=Actor==null?"":Actor.HeroName;
   switch(Category){
    case ReplayCategory.Combat:
     return Kill?actor+T(" defeated "," → ")+Target.HeroName:
      Target!=null?Target.HeroName+T(" died"," погибает"):T("Recorded death","Записанная смерть");
    case ReplayCategory.Objective:
     string eventName=Kind=="midboss"?T("Mid Boss defeated","Мид-босс повержен"):Objective>=1&&Objective<=4?
      T("Guardian destroyed","Страж разрушен"):Objective>=5&&Objective<=8?T("Walker destroyed","Уокер разрушен"):
      T("Structure destroyed","Строение разрушено");
     return Team==2||Team==3?eventName+" · "+Patrons.Name(Team):eventName;
    default:
     var item=catalogue(Item);
     return actor+" · "+(Category==ReplayCategory.Sale?T("Sold ","Продажа "):T("Acquired ","Предмет "))+
      (item==null?T("Unknown item","Неизвестный предмет"):item.Name);
   }
  }
  public Color Color{get{
   switch(Category){case ReplayCategory.Combat:return WorkspaceSkin.Danger;case ReplayCategory.Objective:return WorkspaceSkin.Gold;
    case ReplayCategory.Acquisition:return WorkspaceSkin.Teal;default:return WorkspaceSkin.Violet;}
  }}
  public static Color TeamColor(int team){return team==2?WorkspaceSkin.Gold:team==3?WorkspaceSkin.Blue:WorkspaceSkin.Muted;}
 }
 public sealed class ReplaySequence {
  public readonly ReplayEntry[] Entries;
  public readonly Dictionary<int,Player> Players;
  readonly Dictionary<Player,int[]> deathTimes;
  public ReplaySequence(MatchSummary summary,MatchIntelligence data,Func<long,ReviewItem> catalogue){
   Players=new Dictionary<int,Player>();
   deathTimes=new Dictionary<Player,int[]>();
   if(data==null||summary.MatchId!=data.Match.ToString(System.Globalization.CultureInfo.InvariantCulture)){Entries=new ReplayEntry[0];return;}
   foreach(var player in summary.Players){
    var record=data.Player(player);
    if(record!=null)Players[record.Slot]=player;
   }
   var events=new List<ReplayEntry>();
   foreach(var moment in data.Moments){
    if(moment.Second<0||moment.Second>data.Duration)continue;
    Player target,actor;Players.TryGetValue(moment.Slot,out target);Players.TryGetValue(moment.OtherSlot,out actor);
    if(moment.Kind=="death"){
     // Respect the recorded victim even when the killer cannot be linked to a participant.
     if(target!=null)events.Add(new ReplayEntry(ReplayCategory.Combat,moment.Second,target.Team,actor,target,0,moment.Kind,null,moment.X,moment.Y));
    }else if(moment.Kind=="objective"||moment.Kind=="midboss")
     events.Add(new ReplayEntry(ReplayCategory.Objective,moment.Second,moment.Team,null,null,0,moment.Kind,moment.ObjectiveId));
   }
   foreach(var pair in Players){
    var detail=data.Slot(pair.Key).Detail;
    foreach(var item in ReviewInventoryAnalysis.Build(detail,catalogue).Events.Where(e=>e.Item!=null&&e.Item.Shop))
     events.Add(new ReplayEntry(item.Sale?ReplayCategory.Sale:ReplayCategory.Acquisition,item.Second,pair.Value.Team,pair.Value,null,item.Record.Item,"item"));
   }
   Entries=events.GroupBy(e=>Tuple.Create(e.Second,e.Category,e.Actor,e.Target,e.Item,e.Kind,e.Team,e.Objective)).Select(g=>g.First())
    .OrderBy(e=>e.Second).ThenBy(e=>e.Category).ToArray();
   foreach(var group in Entries.Where(e=>e.Category==ReplayCategory.Combat).GroupBy(e=>e.Target))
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
