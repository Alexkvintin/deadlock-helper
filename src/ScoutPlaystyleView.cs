using System;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  int styleMode;
  bool styleAll;
  PlayerPlaystyle style;
  RowData styleRow;
  int styleKey;
  int DrawPlaystyle(Graphics g,ScoutRow row,RowData data,int y,float width){
   int hero=styleAll?0:row.Hero;
   string name=hero>0?LocalSnapshot.HeroName(hero):T("All heroes","Все герои");
   Segments(g,new[]{T("Hero focus","Текущий герой"),T("All heroes","Все герои")},styleAll?1:0,y,width/2-4,i=>styleAll=i==1);
   Segments(g,new[]{T("All","Все"),"Ranked","Unranked"},styleMode==4?1:styleMode==1?2:0,y,width/2-4,i=>styleMode=i==1?4:i==2?1:0,24+width/2);
   y+=46;
   int key=hero*10+styleMode;
   if(style==null||styleRow!=data||styleKey!=key){
    style=PlayerPlaystyle.Measure(new PlaystyleScope{Rows=data.History,Hero=hero,Mode=styleMode},Detail);
    styleRow=data;styleKey=key;
   }
   y=Paragraph(g,name+"  ·  "+style.Matches+T(" matches"," матчей"),style.Description(),y,width);
   int cols=width>=720?3:width>=370?2:1;
   float cw=(width-(cols-1)*8)/cols;
   var colors=new[]{Theme.HeroDamage,Theme.SoulsBlue,Theme.StructureDamage,Theme.Healing,Theme.Loss,Theme.Gold};
   for(int i=0;i<style.Metrics.Length;i++){
    var m=style.Metrics[i];
    var box=new RectangleF(16+i%cols*(cw+8),y+i/cols*104,cw,96);
    ProfileVisuals.Card(g,box,m.Label,ScoutProfileData.N(m.Value),m.Value.HasValue?m.Unit+"  ·  n="+m.Count:ScoutProfileData.Missing,colors[i]);
    if(m.Low.HasValue&&m.High>m.Low){
     float ratio=(float)((m.Value.Value-m.Low.Value)/(m.High.Value-m.Low.Value));
     Theme.Fill(g,Theme.Background,new RectangleF(box.X+16,box.Bottom-29,box.Width-32,3),1);
     using(var marker=new SolidBrush(colors[i]))g.FillEllipse(marker,box.X+13+ratio*(box.Width-32),box.Bottom-32,8,8);
     TipBox(box,T("Recorded range ","Диапазон в матчах ")+ScoutProfileData.N(m.Low)+"–"+ScoutProfileData.N(m.High)+" "+m.Unit);
    }
   }
   y+=((style.Metrics.Length+cols-1)/cols)*104+8;
   string measured=style.Contributions.Length>0?string.Join("\n",style.Contributions):T("Too few recorded games for a recurring pattern.","Мало записей, чтобы выделить устойчивую закономерность.");
   y=Paragraph(g,T("RECORDED CONTRIBUTIONS","ЗАФИКСИРОВАННЫЙ ВКЛАД"),measured,y,width);
   y=Paragraph(g,T("STRENGTHS & WEAKNESSES","СИЛЬНЫЕ И СЛАБЫЕ СТОРОНЫ"),
    T("A hero-, rank-, mode- and patch-matched baseline is unavailable.","Нет сопоставимой выборки по герою, рангу, режиму и патчу."),y,width);
   return y;
  }
 }
}
