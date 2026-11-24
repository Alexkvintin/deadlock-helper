using System;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  bool styleAll;
  PlayerPlaystyle style;
  RowData styleRow;
  int styleKey;
  int DrawPlaystyle(Graphics g,ScoutRow row,RowData data,int y,float width){
   int hero=styleAll?0:row.Hero;
   string name=hero>0?LocalSnapshot.HeroName(hero):T("All heroes","Все герои");
   Segments(g,new[]{T("Hero focus","Текущий герой"),T("All heroes","Все герои")},styleAll?1:0,y,width/2-4,i=>styleAll=i==1);
   y+=46;
   int key=hero*10+analyticsMode;
   if(style==null||styleRow!=data||styleKey!=key){
    style=PlayerPlaystyle.Measure(PeriodHistory(data,hero),hero,0,Detail,analyticsLimit);
    styleRow=data;styleKey=key;
   }
   y=Paragraph(g,name+" · "+ScoutProfileData.MatchCount(style.Matches),style.Description(),y,width);
   int cols=width>=720?3:width>=370?2:1;
   float cw=(width-(cols-1)*8)/cols;
   var colors=new[]{Theme.HeroDamage,Theme.SoulsBlue,Theme.StructureDamage,Theme.Healing,Theme.Loss,Theme.Gold};
   for(int i=0;i<style.Metrics.Length;i++){
    var m=style.Metrics[i];
    var box=new RectangleF(16+i%cols*(cw+8),y+i/cols*104,cw,96);
    ProfileVisuals.Card(g,box,m.Label,ScoutProfileData.N(m.Value),m.Value.HasValue?m.Unit+" · "+ScoutProfileData.MatchCount(m.Count):ScoutProfileData.Missing,colors[i]);
    if(m.Low.HasValue&&m.High>m.Low){
     float ratio=(float)((m.Value.Value-m.Low.Value)/(m.High.Value-m.Low.Value));
     Theme.Fill(g,Theme.Background,new RectangleF(box.X+16,box.Bottom-29,box.Width-32,3),1);
     using(var marker=new SolidBrush(colors[i]))g.FillEllipse(marker,box.X+13+ratio*(box.Width-32),box.Bottom-32,8,8);
     TipBox(box,T("Recorded range ","Диапазон в матчах ")+ScoutProfileData.N(m.Low)+"–"+ScoutProfileData.N(m.High)+" "+m.Unit);
    }
   }
   y+=((style.Metrics.Length+cols-1)/cols)*104+8;
   var recent=PeriodHistory(data,hero).Take(analyticsLimit).ToArray();
   if(recent.Length==0)return y;
   DrawChart(g,recent.Reverse().ToArray(),new RectangleF(16,y,width,220));
   return DrawRecentResults(g,recent,y+232,width);
  }
 }
}
