using System;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  ScoutHistoryFilter advancedFilter=new ScoutHistoryFilter();
  int DrawHistoryFilter(Graphics g,ScoutRow row,RowData data,int y,float width){
   if(matchSelected!=0)return y;
   Button(g,advancedFilter.Active?T("Filters · active","Фильтры · включены"):T("Match filters","Фильтры матчей"),
    new RectangleF(16,y,Math.Min(width,230),39),()=>{
     var filter=ScoutHistoryDialog.Edit(FindForm(),advancedFilter,data.History);
     if(filter!=null){advancedFilter=filter;offset=0;matchSelected=0;}
    },advancedFilter.Active);
   if(width>=463&&Memory!=null)Button(g,T("Personal note","Личная заметка"),new RectangleF(254,y,190,39),()=>EditNote(row));
   return y+50;
  }
  int DrawHistoryMatch(Graphics g,ScoutMatch match,int y,float width){
   float half=(width-8)/2;
   Button(g,T("← Matches","← Матчи"),new RectangleF(16,y,half,39),()=>{matchSelected=0;offset=matchesOffset;});
   if(OpenSavedMatch!=null)Button(g,T("Saved Match Review","Сохранённый разбор"),new RectangleF(24+half,y,half,39),()=>OpenSavedMatch(match.Id));y+=52;
   var detail=Detail(match.Id);
   var mode=match.Mode==4?T("Ranked","Рейтинговый"):match.Mode==1?T("Unranked","Обычный"):ScoutProfileData.Missing;
   var result=match.Won==true?T("Victory","Победа"):match.Won==false?T("Defeat","Поражение"):T("Unscored","Без результата");
   y=Paragraph(g,LocalSnapshot.HeroName(match.Hero)+" · "+result,mode+" · "+ScoutProfileData.Date(match.Start)+" · "+ScoutProfileData.Duration(match.Duration)+" · #"+match.Id,y,width);
   int cols=width>=650?3:2;float cw=(width-(cols-1)*12)/cols;
   string[] labels={"K / D / A",T("Souls","Души"),T("Hero damage","Урон героям"),T("Objectives","Строения"),T("Healing","Лечение"),T("Ally healing","Лечение союзников")};
   string[] values={ScoutStatistics.Value(match.Kills)+" / "+ScoutStatistics.Value(match.Deaths)+" / "+ScoutStatistics.Value(match.Assists),
    ScoutProfileData.N(match.Souls),ScoutProfileData.N(ScoutProfileData.Metric(match,detail,4)),ScoutProfileData.N(ScoutProfileData.Metric(match,detail,5)),
    ScoutProfileData.N(ScoutProfileData.Metric(match,detail,6)),ScoutProfileData.N(ScoutProfileData.Metric(match,detail,7))};
   for(int i=0;i<labels.Length;i++)ProfileVisuals.Card(g,new RectangleF(16+i%cols*(cw+12),y+i/cols*120,cw,108),
    labels[i],values[i],i<2?T("Public match history","Публичная история"):T("Recorded match metadata","Метаданные матча"),
    i==2?Theme.HeroDamage:i==3?Theme.StructureDamage:i>=4?Theme.Healing:Theme.Ink);
   y+=((labels.Length+cols-1)/cols)*120;
   return Paragraph(g,T("DATA COVERAGE","ПОЛНОТА ДАННЫХ"),detail!=null&&detail.Available?T("Last recorded sample  ","Последний снимок  ")+ScoutProfileData.Duration(detail.LastSecond)+
    T(". Total healing can include self-healing.",". Общее лечение может включать самолечение."):
    T("Detailed statistics are loading or unavailable.","Подробные показатели загружаются или недоступны."),y,width);
  }
  int DrawHeroHistory(Graphics g,RowData data,int y,float width){
   var heroes=PeriodHistory(data).Where(m=>m.Hero>0).GroupBy(m=>m.Hero).OrderByDescending(gp=>gp.Count()).ToArray();
   if(heroes.Length==0)return Paragraph(g,T("HERO PERFORMANCE","ИГРА НА ГЕРОЯХ"),T("No available history.","Доступной истории нет."),y,width);
   y=Paragraph(g,T("HERO PERFORMANCE","ИГРА НА ГЕРОЯХ"),T("Public match sample · each metric shows its coverage. Select a hero to see their matches.","Публичная выборка · у каждого показателя свой охват. Нажмите на героя, чтобы открыть его матчи."),y,width);
   string[] names=MetricNames();
   foreach(var hero in heroes){
    var matches=hero.ToArray();int heroId=hero.Key;
    var box=new RectangleF(16,y,width,119);
    Theme.Fill(g,Theme.Card,box,8);
    var image=portraits.Get(heroId);if(image!=null)g.DrawImage(image,27,y+10,40,40);
    TextAt(g,LocalSnapshot.HeroName(heroId)+"  ·  "+matches.Length+T(" matches"," матчей")+"  ·  "+ScoutProfileData.Date(matches[0].Start),15,Theme.Ink,new RectangleF(76,y+10,width-69,25));
    int scored=matches.Count(m=>m.Won.HasValue);
    TextAt(g,"WR "+(scored>=5?ScoutProfileData.Rate(matches):ScoutProfileData.Missing)+" ("+scored+"/"+matches.Length+")",13,Theme.Green,new RectangleF(76,y+35,width-69,21));
    int[] metrics={0,4,5,6,1};
    int cols=width>=630?5:3;float cell=(width-20)/cols;
    for(int i=0;i<metrics.Length;i++){
     int metric=metrics[i];var values=matches.Select(m=>ScoutProfileData.Metric(m,Detail(m.Id),metric)).Where(v=>v.HasValue).ToArray();
     TextAt(g,names[metric]+" "+ScoutProfileData.N(ScoutProfileData.Mean(values))+" ("+values.Length+")",12,Theme.Muted,
      new RectangleF(26+i%cols*cell,y+63+i/cols*22,cell-5,21));
    }
    ActionBox(box,()=>{profileTab=1;historyFilter=0;advancedFilter=new ScoutHistoryFilter{Hero=heroId};matchSelected=0;offset=0;Invalidate();});
    y+=128;
   }
   return y;
  }
 }
}
