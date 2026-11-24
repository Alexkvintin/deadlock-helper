using System;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace DeadlockOverlay {
 public static class ScoutGlyphs {
  public static void Draw(Graphics graphics,string key,RectangleF bounds,Color color){var saved=graphics.Save();graphics.TranslateTransform(bounds.X,bounds.Y);graphics.ScaleTransform(bounds.Width/24f,bounds.Height/24f);graphics.SmoothingMode=SmoothingMode.AntiAlias;
   using(var p=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})using(var b=new SolidBrush(color)){
    if(key=="main"){graphics.DrawPolygon(p,new[]{new PointF(3,7),new PointF(7,11),new PointF(12,3),new PointF(17,11),new PointF(21,7),new PointF(19,19),new PointF(5,19)});graphics.DrawLine(p,6,15,18,15);}
    else if(key=="smurf"){using(var path=new GraphicsPath()){path.AddBezier(2,7,7,3,17,3,22,7);path.AddBezier(22,7,22,20,16,20,12,15);path.AddBezier(12,15,8,20,2,20,2,7);graphics.DrawPath(p,path);}graphics.DrawLine(p,6,10,9,11);graphics.DrawLine(p,15,11,18,10);}
    else if(key=="note"){graphics.DrawLines(p,new[]{new PointF(5,3),new PointF(16,3),new PointF(20,7),new PointF(20,21),new PointF(5,21),new PointF(5,3)});graphics.DrawLine(p,8,10,16,10);graphics.DrawLine(p,8,15,15,15);}
    else if(key=="history"){graphics.DrawEllipse(p,3,3,18,18);graphics.DrawLines(p,new[]{new PointF(12,7),new PointF(12,12),new PointF(16,14)});}
    else if(key=="search"){graphics.DrawEllipse(p,3,3,12,12);graphics.DrawLine(p,13,13,21,21);}
    else if(key=="person"){graphics.DrawEllipse(p,8,3,8,8);graphics.DrawArc(p,4,12,16,14,180,180);}
    else if(key=="chart"){graphics.DrawLines(p,new[]{new PointF(4,4),new PointF(4,20),new PointF(21,20)});graphics.DrawLines(p,new[]{new PointF(7,16),new PointF(11,12),new PointF(15,14),new PointF(20,7)});}
    else if(key=="overlay"){graphics.DrawRectangle(p,3,5,18,14);graphics.DrawRectangle(p,6,8,5,8);graphics.DrawLine(p,14,8,18,8);}
    else if(key=="keys"){graphics.DrawRectangle(p,2,6,20,12);graphics.DrawLine(p,6,10,18,10);graphics.DrawLine(p,8,14,16,14);}
    else if(key=="settings"){graphics.DrawLine(p,4,7,20,7);graphics.DrawLine(p,4,17,20,17);graphics.FillEllipse(b,8,4,6,6);graphics.FillEllipse(b,14,14,6,6);}
    else if(key=="info"){graphics.DrawEllipse(p,3,3,18,18);graphics.FillEllipse(b,11,7,2,2);graphics.DrawLine(p,12,11,12,17);}
    else if(key=="home"){graphics.DrawLines(p,new[]{new PointF(3,10),new PointF(12,3),new PointF(21,10)});graphics.DrawLines(p,new[]{new PointF(6,10),new PointF(6,20),new PointF(18,20),new PointF(18,10)});}
    else if(key=="leaver"){graphics.DrawLines(p,new[]{new PointF(12,3),new PointF(4,3),new PointF(4,21),new PointF(12,21)});graphics.DrawLine(p,10,12,22,12);graphics.DrawLines(p,new[]{new PointF(18,8),new PointF(22,12),new PointF(18,16)});}
    else if(key=="low"||key=="high"){float a=key=="high"?4:20,other=24-a;graphics.DrawLine(p,12,a,12,other);graphics.DrawLines(p,new[]{new PointF(6,12),new PointF(12,a),new PointF(18,12)});}
    else if(key=="new"){graphics.DrawLine(p,12,21,12,10);graphics.DrawEllipse(p,3,6,9,6);graphics.DrawEllipse(p,12,3,9,7);}
    else if(key=="streak"){using(var path=new GraphicsPath()){path.AddBezier(12,2,14,9,22,10,19,17);path.AddBezier(19,17,14,25,5,22,4,16);path.AddBezier(4,16,3,10,9,8,12,2);graphics.DrawPath(p,path);graphics.DrawLine(p,12,14,12,19);}}
    else {graphics.DrawEllipse(p,8,3,8,8);graphics.DrawArc(p,4,12,16,12,180,180);graphics.DrawArc(p,0,6,7,7,80,240);graphics.DrawArc(p,17,6,7,7,220,240);}
   }graphics.Restore(saved);
  }
 }
 public sealed class ScoutLayout {
  public int Columns,Width,Extent;public Rectangle[] Cards;public Rectangle[] Headers;
  public static ScoutLayout Create(int width){return Create(width,false);}
  public static ScoutLayout Create(int width,bool compact){int pad=16,gap=14,step=compact?108:124;bool split=width>=760;int cardWidth=split?(width-2*pad-gap)/2:width-2*pad;var result=new ScoutLayout{Columns=split?2:1,Width=width,Cards=new Rectangle[12],Headers=new Rectangle[2]};
   for(int team=0;team<2;team++){int x=split?pad+team*(cardWidth+gap):pad,y=split?0:team*(36+6*step+20);result.Headers[team]=new Rectangle(x,y,cardWidth,30);for(int i=0;i<6;i++)result.Cards[team*6+i]=new Rectangle(x,y+36+i*step,cardWidth,step-8);}
   result.Extent=split?36+6*step:2*(36+6*step+20);return result;
  }
 }
}
