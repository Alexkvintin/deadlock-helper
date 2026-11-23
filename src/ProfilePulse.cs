using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ProfilePulse:Control {
  readonly HeroImages portraits=new HeroImages();
  ArchiveEntry[] games=new ArchiveEntry[0];
  int[] favorites=new int[0];
  double?[] rank=new double?[0];
  public ProfilePulse(){Dock=DockStyle.Top;Height=111;BackColor=Theme.Background;DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);}
  public void UpdateGames(ArchiveEntry[] entries){
   games=entries.Take(30).Reverse().ToArray();
   rank=games.Select(m=>ScoutProfileData.RankStep((int?)m.Value(4))).ToArray();
   favorites=games.Where(m=>HeroCatalog.Known(m.Hero)).GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).Take(3).Select(g=>g.Key).ToArray();
   Visible=games.Length>0;Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   float unit=DeviceDpi/96f,width=Width/unit;
   if(width<330||Height/unit<60)return;
   var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;g.ScaleTransform(unit,unit);
   float left=14, split=width*.48f,right=width*.76f;
   if(width<620){split=width*.55f;right=width-7;}
   Design.Text(g,L.Choose("Recent results","Последние результаты"),13,Theme.Gold,new RectangleF(left,4,split-left-8,22),true);
   float step=Math.Min(17,(split-left-10)/Math.Max(1,games.Length));
   for(int i=0;i<games.Length;i++)Theme.Fill(g,games[i].Won==true?Theme.Green:games[i].Won==false?Theme.Loss:Theme.Muted,new RectangleF(left+i*step,33,Math.Max(2,step-3),14),2);
   Design.Text(g,games.Count(m=>m.Won==true)+L.Choose(" wins"," побед")+"  /  "+games.Count(m=>m.Won==false)+L.Choose(" losses"," поражений"),
    11,Theme.Muted,new RectangleF(left,55,split-left-8,20));
   Design.Text(g,L.Choose("Recorded ranks","Записанные ранги"),13,Theme.SoulsBlue,new RectangleF(split,4,right-split-6,22),true);
   if(rank.Count(r=>r.HasValue)>=2){
    double min=rank.Where(n=>n.HasValue).Min().Value,max=Math.Max(min+1,rank.Where(n=>n.HasValue).Max().Value);
    PointF? prev=null;
    using(var pen=new Pen(Theme.SoulsBlue,1.4f))using(var brush=new SolidBrush(Theme.SoulsBlue))
     for(int i=0;i<rank.Length;i++){
      if(!rank[i].HasValue){prev=null;continue;}
      var point=new PointF(split+4+(right-split-13)*i/Math.Max(1,rank.Length-1),66-(float)((rank[i].Value-min)/(max-min))*33);
      if(prev.HasValue)g.DrawLine(pen,prev.Value,point);
      g.FillEllipse(brush,point.X-2,point.Y-2,4,4);prev=point;
     }
   }else Design.Text(g,ScoutProfileData.Missing,12,Theme.Muted,new RectangleF(split,34,right-split-11,25));
   if(right>=width-7)return;
   Design.Text(g,L.Choose("Most played","Популярные герои"),13,Theme.Gold,new RectangleF(right,4,width-right-3,22),true);
   for(int i=0;i<favorites.Length;i++){
    int hero=favorites[i];var box=new RectangleF(right+i*46,26,36,36);
    ProfileVisuals.Portrait(g,portraits.Get(hero),box,LocalSnapshot.HeroName(hero));
    Design.Text(g,games.Count(m=>m.Hero==hero).ToString(),11,Theme.Muted,new RectangleF(box.X+6,box.Bottom+3,25,19));
   }
  }
  protected override void Dispose(bool disposing){if(disposing)portraits.Dispose();base.Dispose(disposing);}
 }
}
