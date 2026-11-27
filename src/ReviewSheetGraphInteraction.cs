using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed partial class ReviewSheet {
  sealed class GraphPoint {
   public int Second,Series;
   public long Value;
   public PointF Location;
  }
  sealed class GraphPlot {
   public RectangleF Area;
   public string Label;
   public Color First,Second;
   public bool Teams,Difference;
   public readonly List<GraphPoint> Points=new List<GraphPoint>();
  }
  readonly List<GraphPlot> plots=new List<GraphPlot>();
  Bitmap graphLayer;
  int? graphTime,rangeAnchor,rangeEnd;
  bool graphDragging,pinned;
  string graphMatch;
  public int? GraphTime{get{return graphTime;}}
  public int? IntervalStart{get{return rangeAnchor.HasValue&&rangeEnd.HasValue?Math.Min(rangeAnchor.Value,rangeEnd.Value):(int?)null;}}
  public int? IntervalEnd{get{return rangeAnchor.HasValue&&rangeEnd.HasValue?Math.Max(rangeAnchor.Value,rangeEnd.Value):(int?)null;}}

  void ResetGraphLayer(bool resetWindow){
   if(graphLayer!=null){graphLayer.Dispose();graphLayer=null;}
   plots.Clear();
   if(resetWindow){graphTime=null;rangeAnchor=null;rangeEnd=null;pinned=false;graphDragging=false;}
  }
  void PaintGraphPage(Graphics target){
   if(graphLayer==null||graphLayer.Width!=Width||graphLayer.Height!=Height){
    ResetGraphLayer(false);
    if((long)Width*Height<=8000000&&Width>0&&Height>0){
     graphLayer=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
     using(var g=Graphics.FromImage(graphLayer)){
      g.ScaleTransform(Unit,Unit);g.SmoothingMode=SmoothingMode.AntiAlias;DrawGraphs(g);
     }
    }
   }
   if(graphLayer!=null)target.DrawImageUnscaled(graphLayer,0,0);
   else{
    plots.Clear();
    var save=target.Save();target.ScaleTransform(Unit,Unit);DrawGraphs(target);target.Restore(save);
   }
   PaintGraphSelection(target);
  }
  void PaintGraphSelection(Graphics target){
   if(data==null||data.Duration<=0)return;
   var state=target.Save();target.ScaleTransform(Unit,Unit);
   using(var shade=new SolidBrush(Color.FromArgb(40,WorkspaceSkin.Teal)))
   using(var cursor=new Pen(Color.FromArgb(205,WorkspaceSkin.Text),1)){
    foreach(var plot in plots){
     var rect=plot.Area;
     if(IntervalStart.HasValue){
      float a=Coordinate(rect,data.Duration,IntervalStart.Value),b=Coordinate(rect,data.Duration,IntervalEnd.Value);
      if(b>a)target.FillRectangle(shade,a,rect.Top,b-a,rect.Height);
     }
     if(!graphTime.HasValue)continue;
     float x=Coordinate(rect,data.Duration,graphTime.Value);
     target.DrawLine(cursor,x,rect.Top,x,rect.Bottom);
     foreach(var point in plot.Points.Where(p=>p.Second==graphTime.Value)){
      using(var fill=new SolidBrush(point.Series==0?plot.First:plot.Second))
       target.FillEllipse(fill,point.Location.X-5,point.Location.Y-5,10,10);
      target.DrawEllipse(cursor,point.Location.X-5,point.Location.Y-5,10,10);
     }
    }
   }
   string summaryTime=IntervalStart.HasValue?Clock(IntervalStart.Value)+" – "+Clock(IntervalEnd.Value):
    graphTime.HasValue?Clock(graphTime.Value):T("Hover to inspect · drag to select time","Наведение показывает время · потяните для выбора интервала");
   WriteText(target,summaryTime,11,WorkspaceSkin.Teal,W*.57f,46,W*.42f-21,22,true);
   target.Restore(state);
  }
  static float Coordinate(RectangleF plot,int length,int second){return plot.Left+plot.Width*second/length;}
  PointF GraphPointAt(Point p){return new PointF(p.X/Unit,p.Y/Unit);}
  GraphPlot PlotAt(PointF p){return plots.FirstOrDefault(r=>r.Area.Contains(p));}
  int TimeAt(GraphPlot plot,float x){
   return Math.Max(0,Math.Min(data.Duration,(int)Math.Round((x-plot.Area.Left)/plot.Area.Width*data.Duration)));
  }
  int SnapTime(GraphPlot plot,float x){
   var nearest=plot.Points.OrderBy(p=>Math.Abs(p.Location.X-x)).FirstOrDefault();
   return nearest!=null&&Math.Abs(nearest.Location.X-x)<=6?nearest.Second:TimeAt(plot,x);
  }
  void SetGraphCursor(int? value){
   if(graphTime==value)return;
   int? old=graphTime;graphTime=value;
   if(graphLayer==null||data==null||data.Duration<=0){Invalidate();return;}
   foreach(var plot in plots)foreach(var t in new[]{old,value})if(t.HasValue){
    float x=Coordinate(plot.Area,data.Duration,t.Value);
    Invalidate(Rectangle.Ceiling(new RectangleF((x-7)*Unit,(plot.Area.Top-7)*Unit,15*Unit,(plot.Area.Height+14)*Unit)));
   }
   Invalidate(Rectangle.Ceiling(new RectangleF(W*.57f*Unit,45*Unit,(W*.43f)*Unit,25*Unit)));
  }
  GraphPlot dragPlot;
  void GraphDown(MouseEventArgs e){
   if(route!="graphs"||data==null)return;
   if(e.Button==MouseButtons.Right){
    graphTime=rangeAnchor=rangeEnd=null;pinned=false;Invalidate();return;
   }
   var p=GraphPointAt(e.Location);var plot=PlotAt(p);
   if(e.Button!=MouseButtons.Left||plot==null)return;
   Focus();Capture=true;graphDragging=true;dragPlot=plot;
   graphTime=SnapTime(plot,p.X);rangeAnchor=rangeEnd=graphTime;
   Invalidate();
  }
  string GraphTip(MouseEventArgs e){
   if(route!="graphs"||data==null)return null;
   var p=GraphPointAt(e.Location);var plot=PlotAt(p);
   if(graphDragging&&dragPlot!=null){
    int next=SnapTime(dragPlot,p.X);
    if(rangeEnd!=next){rangeEnd=next;graphTime=next;Invalidate();}
    return "";
   }
   if(plot==null){
    if(!pinned&&!IntervalStart.HasValue&&graphTime.HasValue)SetGraphCursor(null);
    return "";
   }
   int value=SnapTime(plot,p.X);
   if(!pinned&&graphTime!=value)SetGraphCursor(value);
   var points=plot.Points.Where(r=>r.Second==value).OrderBy(r=>r.Series).ToArray();
   Func<int,string> name=series=>plot.Difference?"Hidden King − Archmother":plot.Teams?Patrons.Name(series==0?2:3):series==0?DisplayName(primary):DisplayName(secondary);
   string result=points.Length==0?Clock(value)+" · "+T("No recorded sample","Нет записанного среза"):
    Clock(value)+"  ·  "+plot.Label+"\n"+string.Join("\n",points.Select(s=>name(s.Series)+" · "+N(s.Value)));
   if(IntervalStart.HasValue&&IntervalStart!=IntervalEnd){
    foreach(var series in plot.Points.GroupBy(s=>s.Series)){
     var start=series.FirstOrDefault(s=>s.Second==IntervalStart);var end=series.FirstOrDefault(s=>s.Second==IntervalEnd);
     if(start!=null&&end!=null)result+="\n"+name(series.Key)+" Δ "+ReviewComparison.Format((double)end.Value-start.Value,false,true);
    }
   }
   return result;
  }
  void GraphUp(){
   if(!graphDragging)return;
   graphDragging=false;dragPlot=null;Capture=false;pinned=true;
   if(rangeAnchor==rangeEnd){rangeAnchor=null;rangeEnd=null;}
   Invalidate();
  }
 }
}
