using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using DeadlockOverlay;

static class RealMatchReviewTests {
 static int checks;
 static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Check(bool value,string message){if(!value)throw new InvalidOperationException(message);checks++;}
 static T Field<T>(object value,string name){return (T)value.GetType().GetField(name,Private).GetValue(value);}
 static void Click(ReviewDashboard view,RectangleF box,MouseButtons button=MouseButtons.Left){
  var scale=view.Width/1160f;
  typeof(ReviewDashboard).GetMethod("OnMouseClick",Private).Invoke(view,new object[]{new MouseEventArgs(button,1,(int)((box.X+5)*scale),(int)((box.Y+7)*scale),0)});
 }
 static void Render(ReviewDashboard view,string path=null){
  using(var bitmap=new Bitmap(view.Width,view.Height)){
   view.DrawToBitmap(bitmap,new Rectangle(Point.Empty,view.Size));
   if(path!=null)bitmap.Save(path);
  }
 }
 [STAThread] static void Main(string[] args){
  Application.EnableVisualStyles();UiReview.Active=true;L.Language="en";
  string output=Path.GetFullPath(args[1]);Directory.CreateDirectory(output);
  string cache=Path.Combine(output,"isolated"),art=Path.Combine(cache,"art-library");Directory.CreateDirectory(art);
  typeof(SettingsManager).GetField("Folder").SetValue(null,cache);
  var data=new JavaScriptSerializer{MaxJsonLength=24*1024*1024,RecursionLimit=100}.DeserializeObject(File.ReadAllText(args[0]));
  var info=Json.Obj(Json.Get(Json.Obj(data),"match_info"));
  var roster=(Json.Get(info,"players") as object[]).Select(Json.Obj).ToArray();
  var local=new MatchSummary{MatchId=Json.Str(info,"match_id"),WinningTeam=(int?)Json.Number(info,"winning_team")+2,DurationSeconds=Json.Number(info,"duration_s"),
   Players=roster.Select((p,i)=>new Player{Slot=i,Team=(int)Json.Number(p,"team").Value+2,SteamId=Json.Str(p,"account_id"),
    Hero=(int)Json.Number(p,"hero_id").Value,Name="Player "+(i+1),HeroName=LocalSnapshot.HeroName((int)Json.Number(p,"hero_id").Value)}).ToArray()};
  var summary=PublicFinalReport.Create(local,data);
  Check(summary!=null&&summary.Players.Length==12&&summary.Players.Select(p=>p.Team).Distinct().Count()==2,"verified real 6x6");
  Check(summary.Players.Select(p=>p.Hero).Distinct().Count()==12&&summary.Rank().All(r=>r.Score.HasValue),"real distinct heroes and complete metrics");
  int portraits=0;
  foreach(var p in summary.Players){
   string file=p.Hero+".png",source=Path.Combine(args[2],file);
   if(File.Exists(source)){File.Copy(source,Path.Combine(art,file),true);portraits++;}
  }
  using(var images=new HeroImages())Check(summary.Players.Count(p=>images.Get(p.Hero)!=null)==portraits&&portraits==12,"12 cached hero portraits render");
  var players=summary.Players;
  var metrics=new Func<Player,long?>[]{p=>p.Damage,p=>p.ObjectDamage,p=>p.Healing,p=>p.Souls};
  foreach(var field in metrics){
   var values=players.Select(field).ToArray();long max=values.Max().Value;
   Check(values.Distinct().Count()>1&&max>0,"real variation");
   Check(ReviewComparison.BarWidth(max,max,127)==127&&values.All(v=>ReviewComparison.BarWidth(v,max,127)<=127),"bounded bars for real variation");
  }
  Check(ReviewComparison.BarWidth(null,100,127)==0&&ReviewComparison.BarWidth(0,100,127)==0&&ReviewComparison.BarWidth(2,100000,127)==1,"missing zero and small positive geometry");
  Check(ReviewComparison.Leaders(summary.Rank()).Length==5,"five verified leaders");
  string html=summary.Html();
  Check(html.Contains("Public final snapshot")&&summary.MatchStartUnix>0&&html.Contains("251,471"),"public export labels the source and contains recorded team totals");
  File.WriteAllText(Path.Combine(output,"ranked-match-review.html"),html);
  using(var view=new ReviewDashboard(summary){Width=1160}){
   Render(view,Path.Combine(output,"ranked-overview.png"));view.Metric=5;Render(view);
   for(int col=0;col<6;col++){
    var header=Field<RectangleF[]>(view,"headers")[col];Click(view,header);Render(view);
    var ordered=Field<ImpactRow[]>(view,"shown");
    Check(ordered.Take(6).All(r=>r.Player.Team==2)&&ordered.Skip(6).All(r=>r.Player.Team==3),"sorting keeps teams separate");
    var first=ordered.Take(6).Select(r=>ReviewComparison.Value(r,(ReviewSort)col)).ToArray();
    Check(first.SequenceEqual(first.OrderByDescending(v=>v)),"descending sort");
    Click(view,header);Render(view);
    first=Field<ImpactRow[]>(view,"shown").Take(6).Select(r=>ReviewComparison.Value(r,(ReviewSort)col)).ToArray();
    Check(first.SequenceEqual(first.OrderBy(v=>v)),"ascending sort");
   }
   var cards=Field<RectangleF[]>(view,"cards");
   Click(view,cards[0]);Click(view,cards[1]);Render(view,Path.Combine(output,"ranked-same-team.png"));
   var a=Field<ImpactRow>(view,"first");var b=Field<ImpactRow>(view,"second");
   Check(a.Player.Team==b.Player.Team,"same-team selection");
   Click(view,Field<RectangleF[]>(view,"headers")[1]);Render(view);
   Check(ReferenceEquals(a,Field<ImpactRow>(view,"first"))&&ReferenceEquals(b,Field<ImpactRow>(view,"second")),"selection survives reordering");
   cards=Field<RectangleF[]>(view,"cards");Click(view,cards[0]);Click(view,cards[6]);
   a=Field<ImpactRow>(view,"first");b=Field<ImpactRow>(view,"second");
   Check(a.Player.Team!=b.Player.Team,"cross-team selection");
   var pair=ReviewComparison.Between(a,b);
   Check(pair[3].Difference==a.Player.Damage-b.Player.Damage&&pair[4].Difference==a.Player.ObjectDamage-b.Player.ObjectDamage,"absolute deltas match real values");
   Check(ReviewComparison.Format(a.Score,true)==ReviewComparison.Format(pair[7].First,true),"row and pair impact precision agree");
   foreach(int width in new[]{760,1160,1480}){
    view.Width=width;
    Render(view,Path.Combine(output,"ranked-cross-team-"+width+".png"));
    Check(view.Height==(int)(1150*width/1160f),"comparison height scales with viewport");
   }
  }
  var missing=players.First(p=>p.Team==2);missing.ObjectDamage=null;
  Check(!ReviewComparison.TeamTotal(players,2,p=>p.ObjectDamage).HasValue&&ReviewComparison.TeamTotal(players,3,p=>p.ObjectDamage).HasValue,"missing team total stays unavailable");
  var gap=ReviewComparison.Order(summary.Rank(),ReviewSort.ObjectiveDamage,false).Where(r=>r.Player.Team==2).Last();
  Check(gap.Player==missing,"missing value sorts last even ascending");
  Console.WriteLine("Real match "+summary.MatchId+": "+checks+" checks; 12 players, "+portraits+" portraits, mode="+Json.Str(info,"match_mode"));
 }
}
