using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace DeadlockOverlay {
 public sealed class ReplayClash {
  public int Start,End;
  public PointF Center;
  public ReplayEntry[] Events;
 }
 public static class ReplayInsights {
  // A cluster of recorded enemy kills is evidence of a combat episode,
  // not a reconstruction of everyone who participated.
  public static ReplayClash[] Clashes(IEnumerable<ReplayEntry> events){
   var kills=events.Where(e=>e.Kill&&e.X.HasValue&&e.Y.HasValue&&Math.Abs(e.X.Value)<=32768&&Math.Abs(e.Y.Value)<=32768).OrderBy(e=>e.Second).ToArray();
   var result=new List<ReplayClash>();
   int i=0;
   while(i<kills.Length){
    var seed=kills[i];var group=new List<ReplayEntry>{seed};int j=i+1;
    while(j<kills.Length&&kills[j].Second-seed.Second<=25){
     var next=kills[j];double x=next.X.Value-seed.X.Value,y=next.Y.Value-seed.Y.Value;
     if(x*x+y*y<=2200d*2200)group.Add(next);
     j++;
    }
    if(group.Select(e=>e.Target).Distinct().Count()>=2&&group.SelectMany(e=>new[]{e.Actor,e.Target}).Distinct().Count()>=3){
     result.Add(new ReplayClash{Start=seed.Second,End=group.Last().Second,Center=new PointF((float)group.Average(e=>e.X.Value),(float)group.Average(e=>e.Y.Value)),Events=group.ToArray()});
     i=j;
    }else i++;
   }
   return result.ToArray();
  }
  public const int HeatSize=32;
  public static int[,] Heat(ReviewPositions positions,ReviewTrack track,double radius,int from,int to){
   var grid=new int[HeatSize,HeatSize];
   if(positions==null||track==null||track.X==null||radius<=0||positions.Interval<=0||from>to)return grid;
   int first=Math.Max(0,(int)Math.Ceiling(from/positions.Interval));
   int last=Math.Min(track.X.Length-1,positions.Frame(to));
   for(int i=first;i<=last;i++){
    var point=track.At(i,positions.ResolutionX,positions.ResolutionY);if(!point.HasValue)continue;
    double x=.5+point.Value.X/(2*radius),y=.5-point.Value.Y/(2*radius);
    if(x<0||x>=1||y<0||y>=1)continue;
    grid[(int)(x*HeatSize),(int)(y*HeatSize)]++;
   }
   return grid;
  }
 }
}
