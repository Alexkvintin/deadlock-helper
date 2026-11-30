using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
namespace DeadlockOverlay {
 public sealed class ProfileImages:IDisposable {
  sealed class Entry{public Image Image;public long Size;public DateTime Stamp,Used;}
  readonly Dictionary<string,Entry> images=new Dictionary<string,Entry>();
  public Image Get(string path){if(string.IsNullOrEmpty(path))return null;try{var file=new FileInfo(path);DateTime stamp=file.Exists?file.LastWriteTimeUtc:DateTime.MinValue;long size=file.Exists?file.Length:0;Entry entry;if(images.TryGetValue(path,out entry)){if(entry.Stamp==stamp&&entry.Size==size){entry.Used=DateTime.UtcNow;return entry.Image;}if(entry.Image!=null)entry.Image.Dispose();images.Remove(path);}if(images.Count>=160){string oldest=null;DateTime used=DateTime.MaxValue;foreach(var pair in images)if(pair.Value.Used<used){oldest=pair.Key;used=pair.Value.Used;}if(oldest!=null){if(images[oldest].Image!=null)images[oldest].Image.Dispose();images.Remove(oldest);}}entry=new Entry{Stamp=stamp,Size=size,Used=DateTime.UtcNow};images[path]=entry;if(size==0)return null;using(var raw=Image.FromFile(path))entry.Image=new Bitmap(raw);return entry.Image;}catch{return null;}}
  public void Dispose(){foreach(var entry in images.Values)if(entry.Image!=null)entry.Image.Dispose();images.Clear();}
 }
 public static class ProfileVisuals {
  public static void Portrait(Graphics g,Image image,RectangleF box,string name){
   Theme.Fill(g,Theme.Background,box,6);
   if(image!=null){var save=g.Save();using(var rounded=Theme.Round(box,6))g.SetClip(rounded,System.Drawing.Drawing2D.CombineMode.Intersect);g.DrawImage(image,box);g.Restore(save);return;}
   string initial=string.IsNullOrWhiteSpace(name)?"?":System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant();
   Design.Text(g,initial,Math.Min(19,box.Height/2),Theme.Gold,new RectangleF(box.X+box.Width*.31f,box.Y+box.Height*.23f,box.Width*.62f,box.Height*.68f),true);
  }
  public static void Empty(Graphics g,RectangleF box,string message){
   if(string.IsNullOrEmpty(message))return;
   Theme.Fill(g,Theme.Card,box,9);
   using(var font=new Font("Segoe UI",14,GraphicsUnit.Pixel))using(var brush=new SolidBrush(Theme.Muted))
    g.DrawString(message,font,brush,new RectangleF(box.X+15,box.Y+19,box.Width-30,box.Height-25));
  }
  public static void Segment(Graphics g,RectangleF box,string label,bool selected){
   if(selected){Theme.Fill(g,Theme.SurfaceRaised,box,5);Theme.Fill(g,Theme.Gold,new RectangleF(box.X+7,box.Bottom-3,box.Width-14,2),1);}
   Design.Text(g,label,13,selected?Theme.Gold:Theme.Muted,new RectangleF(box.X+8,box.Y+8,box.Width-16,21),selected);
  }
  public static void HeroBanner(Graphics g,RectangleF box,Image art,float split){
   Theme.Fill(g,Theme.Card,box,9);
   if(split<box.Width){
    var save=g.Save();
    using(var outline=Theme.Round(box,9))g.SetClip(outline,CombineMode.Intersect);
    var panel=Rectangle.Round(new RectangleF(box.X+split,box.Y,box.Width-split,box.Height));
    using(var background=new LinearGradientBrush(panel,Color.FromArgb(31,46,49),Color.FromArgb(64,53,40),20f))g.FillRectangle(background,panel);
    bool usable=art!=null&&art.Width>=160&&art.Height>=190;
    if(usable){
     if(art.Width>=art.Height*1.35f)Design.Cover(g,art,panel);
     else{
      float scale=Math.Min(panel.Height/(float)art.Height,panel.Width*.7f/art.Width);
      float artWidth=art.Width*scale;
      g.DrawImage(art,panel.Right-artWidth-9,panel.Y+2,artWidth,art.Height*scale);
     }
    }else{
     using(var ornament=new Pen(Color.FromArgb(82,Theme.Gold)))for(int i=24;i<=85;i+=13){
      float x=panel.Right-76,y=panel.Top+58;
      g.DrawPolygon(ornament,new[]{new PointF(x-i,y),new PointF(x,y-i),new PointF(x+i,y),new PointF(x,y+i)});
     }
    }
    using(var shade=new LinearGradientBrush(panel,Color.FromArgb(218,Theme.Background),Color.FromArgb(56,Theme.Background),-30f))g.FillRectangle(shade,panel);
    g.Restore(save);
   }
   using(var pen=new Pen(Color.FromArgb(120,Theme.Gold)))g.DrawLine(pen,box.X+11,box.Y+1,box.Right-11,box.Y+1);
  }
  public static void Card(Graphics g,RectangleF box,string label,string value,string source,Color accent){
   Theme.Fill(g,Theme.Card,box,8);
   Theme.Fill(g,accent,new RectangleF(box.X+9,box.Y+11,2,12),1);
   Design.Text(g,label,12,Theme.Muted,new RectangleF(box.X+16,box.Y+9,box.Width-26,18));
   Design.Text(g,value,22,accent,new RectangleF(box.X+15,box.Y+30,box.Width-22,30),true);
   Design.Text(g,source,10,Theme.Muted,new RectangleF(box.X+16,box.Y+box.Height-20,box.Width-25,18));
  }
  public static void Avatar(Graphics g,Image avatar,RectangleF box,string name){Theme.Fill(g,Color.FromArgb(35,59,63),box,12);if(avatar!=null){var save=g.Save();using(var path=Theme.Round(box,12))g.SetClip(path,System.Drawing.Drawing2D.CombineMode.Intersect);g.DrawImage(avatar,box);g.Restore(save);}else Design.Text(g,string.IsNullOrWhiteSpace(name)?"?":name.Substring(0,1).ToUpperInvariant(),32,Theme.Green,new RectangleF(box.X+20,box.Y+18,box.Width-25,50),true);}
 }
}
