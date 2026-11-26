using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class ReviewCorridorObservation {
  public int Slot,Route,Minute,Samples;
 }
 public static class ReviewCorridors {
  // World-space proximity to a verified map route. Z level, lane opponents and player intent
  // are not implied. Report a minute only if the evidence is both sustained and unambiguous.
  public static ReviewCorridorObservation[] Observe(ReviewPositions replay,PointF[][] routes){
   if(replay==null||routes==null||routes.Length<2||replay.Interval<=0)return new ReviewCorridorObservation[0];
   var result=new List<ReviewCorridorObservation>();
   foreach(var track in replay.Tracks){
    for(int minute=1;minute<8;minute++){
     int from=(int)Math.Ceiling(minute*60/replay.Interval),until=(int)Math.Ceiling((minute+1)*60/replay.Interval);
     int[] count=new int[routes.Length];int observed=0;
     for(int n=from;n<until;n++){
      var position=track.At(n,replay.ResolutionX,replay.ResolutionY);
      if(!position.HasValue)continue;
      observed++;
      double best=double.PositiveInfinity,second=double.PositiveInfinity;int routeId=-1;
      for(int i=0;i<routes.Length;i++){
       var route=routes[i];double distance=double.PositiveInfinity;
       for(int j=1;j<route.Length;j++)distance=Math.Min(distance,Segment(position.Value,route[j-1],route[j]));
       if(distance<best){second=best;best=distance;routeId=i;}else if(distance<second)second=distance;
      }
      if(routeId>=0&&best<=900&&second-best>=380)count[routeId]++;
     }
     int top=Array.IndexOf(count,count.Max());
     if(observed*replay.Interval>=30&&count[top]*replay.Interval>=28&&count[top]>=observed*.7)
      result.Add(new ReviewCorridorObservation{Slot=track.Slot,Route=top+1,Minute=minute,Samples=count[top]});
    }
   }
   return result.ToArray();
  }
  static double Segment(PointF point,PointF a,PointF b){
   double x=b.X-a.X,y=b.Y-a.Y,length=x*x+y*y;
   double t=length<=0?0:Math.Max(0,Math.Min(1,((point.X-a.X)*x+(point.Y-a.Y)*y)/length));
   double dx=point.X-a.X-x*t,dy=point.Y-a.Y-y*t;
   return Math.Sqrt(dx*dx+dy*dy);
  }
 }
}
