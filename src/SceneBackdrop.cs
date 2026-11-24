using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DeadlockOverlay {
 // A small backing bitmap provides a stable surface under translucent custom controls.
 public sealed class SceneBackdrop:IDisposable {
  readonly ArtCache art=new ArtCache();
  Bitmap image;
  string key;
  static readonly Rectangle Frame=new Rectangle(0,0,880,500);
  public void Paint(Graphics g,Rectangle bounds,Settings settings,string scene){
   if(bounds.Width<=0||bounds.Height<=0)return;
   int dark=settings==null?65:settings.VisualDarkness;
   int blur=settings==null?6:settings.VisualBlur;
   bool enabled=settings==null||settings.VisualBackground;
   if(settings!=null&&settings.VisualScene==1)scene="location";
   if(settings!=null&&settings.VisualScene==2)scene="";
   string next=scene+":"+AssetLibrary.Revision+":"+dark+":"+blur+":"+enabled;
   if(image==null||next!=key){DisposeBitmap();image=Create(scene,enabled,dark,blur);key=next;}
   Design.Cover(g,image,bounds);
  }
  Bitmap Create(string scene,bool enabled,int darkness,int blur){
   var bitmap=new Bitmap(Frame.Width,Frame.Height);
   using(var g=Graphics.FromImage(bitmap)){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    using(var sky=new LinearGradientBrush(Frame,Color.FromArgb(14,28,34),Color.FromArgb(34,26,28),28))
     g.FillRectangle(sky,Frame);
    var picture=enabled&&scene.Length>0?art.Get(scene):null;
    if(picture!=null){
     if(blur<=0)Design.Cover(g,picture,Frame);
     else{
      int divisor=1+(blur+1)/2;
      using(var low=new Bitmap(Frame.Width/divisor,Frame.Height/divisor)){
       using(var sub=Graphics.FromImage(low)){sub.InterpolationMode=InterpolationMode.HighQualityBicubic;Design.Cover(sub,picture,new Rectangle(Point.Empty,low.Size));}
       g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(low,Frame);
      }
     }
     using(var shade=new SolidBrush(Color.FromArgb(darkness*255/100,Theme.Background)))g.FillRectangle(shade,Frame);
    }
    else if(enabled){
     using(var shapes=new SolidBrush(Color.FromArgb(58,5,13,17)))using(var trim=new Pen(Color.FromArgb(34,218,179,112))){
      for(int i=0;i<8;i++){
       int x=i*128-36,top=88+(i*73)%217,w=88+i%3*11;
       var outline=new[]{new Point(x,500),new Point(x,top+36),new Point(x+15,top+36),new Point(x+15,top+16),new Point(x+w/2,top),new Point(x+w-15,top+16),new Point(x+w-15,top+36),new Point(x+w,top+36),new Point(x+w,500)};
       g.FillPolygon(shapes,outline);g.DrawLines(trim,outline);
       for(int j=1;j<=4;j++)g.DrawLine(trim,x+18+j*12,top+57,x+18+j*12,489);
      }
      g.DrawEllipse(trim,560,33,212,212);g.DrawEllipse(trim,574,47,184,184);
     }
     using(var shade=new SolidBrush(Color.FromArgb(Math.Max(0,darkness-40)*3,Theme.Background)))g.FillRectangle(shade,Frame);
    }
    using(var light=new LinearGradientBrush(Frame,Color.FromArgb(32,239,185,115),Color.FromArgb(9,66,186,155),14))
     g.FillRectangle(light,Frame);
   }
   return bitmap;
  }
  void DisposeBitmap(){if(image!=null){image.Dispose();image=null;}}
  public void Dispose(){DisposeBitmap();art.Dispose();}
 }
}
