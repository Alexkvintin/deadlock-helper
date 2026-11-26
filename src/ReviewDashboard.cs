using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed class ReviewDashboard : Control {
  readonly MatchSummary summary;readonly ImpactRow[] rows;readonly HeroImages portraits=new HeroImages();readonly ArtCache art=new ArtCache();
  readonly SceneBackdrop scene=new SceneBackdrop();
  internal Settings VisualSettings;
  readonly ReviewLeader[] leaders;
  readonly ToolTip tooltip=new ToolTip();
  readonly RectangleF[] headers=new RectangleF[6];
  RectangleF[] cards=new RectangleF[0];
  ImpactRow[] shown;
  ImpactRow first,second;
  ReviewSort sort=ReviewSort.Impact;
  bool descending=true;
  bool pairExpanded,showShare;
  RectangleF pairToggle,pairFirst,pairSecond,shareToggle;
  int metric,hover=-1;
  float factor=1;
  public event Action<Player> PlayerSelected;
  public static string[] Tabs{get{return new[]{L.Choose("Overview","Обзор"),L.Choose("Economy","Экономика"),L.Choose("Damage","Урон"),L.Choose("Healing","Лечение"),L.Choose("Structures","Строения"),L.Choose("Compare","Сравнить"),L.Choose("Teams","Команды")};}}
  public int Metric{get{return metric;}set{metric=Math.Max(0,Math.Min(6,value));hover=-1;FitHeight();Invalidate();}}
  public ReviewDashboard(MatchSummary s){summary=s;rows=s.Rank().OrderBy(x=>x.Player.Team).ThenByDescending(x=>x.Score??-1).ToArray();leaders=ReviewComparison.Leaders(rows);var share=ReviewComparison.TeamDamageLeader(s.Players);if(share!=null)leaders=leaders.Concat(new[]{share}).ToArray();DoubleBuffered=true;BackColor=Theme.Background;Cursor=Cursors.Hand;Height=760;Resize+=(a,e)=>{FitHeight();Invalidate();};AccessibleName=L.Choose("Match player cards. Select a player for details.","Карточки игроков. Выберите игрока для подробностей.");}
  internal void KeepSelection(ReviewDashboard previous){
   first=FindPrevious(previous.first);second=first==null?null:FindPrevious(previous.second);
   sort=previous.sort;descending=previous.descending;pairExpanded=previous.pairExpanded;showShare=previous.showShare;Metric=previous.Metric;
  }
  internal void SelectPlayers(Player primary,Player secondary){
   if(secondary==null)return;
   first=rows.FirstOrDefault(r=>r.Player==primary);second=rows.FirstOrDefault(r=>r.Player==secondary);
   FitHeight();Invalidate();
  }
  ImpactRow FindPrevious(ImpactRow prior){return prior==null?null:rows.FirstOrDefault(r=>r.Player.Slot==prior.Player.Slot&&r.Player.Team==prior.Player.Team&&r.Player.AccountId==prior.Player.AccountId&&r.Player.Hero==prior.Player.Hero);}
  void FitHeight(){int height=(int)((metric==5?(second!=null?(pairExpanded?1450:1150):800):760)*Width/1160f);if(height>0&&Height!=height)Height=height;}
  long? Value(Player p){return metric==1?p.Souls:metric==3?p.Healing:metric==4?p.ObjectDamage:p.Damage;}
  Color Accent{get{return metric==1?Theme.SoulsBlue:metric==3?Theme.Healing:metric==4?Theme.StructureDamage:Theme.HeroDamage;}}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;factor=Width/1160f;g.ScaleTransform(factor,factor);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   scene.Paint(g,new Rectangle(0,0,1160,Math.Max(760,(int)(Height/Math.Max(.01f,factor)))),VisualSettings,"location");
   Design.Text(g,"DEADLOCK / MATCH REVIEW",12,Theme.Gold,new RectangleF(24,20,600,22),true);
   string winner=summary.WinningTeam.HasValue?Patrons.Name(summary.WinningTeam.Value)+L.Choose(" · VICTORY"," · ПОБЕДА"):L.Choose("MATCH REVIEW","РАЗБОР МАТЧА");
   Design.Text(g,winner,30,Theme.Ink,new RectangleF(24,43,850,44),true);
   string duration=summary.DurationSeconds.HasValue?(summary.DurationSeconds.Value/60).ToString("00")+":"+(summary.DurationSeconds.Value%60).ToString("00"):"—";
   string date=summary.Captured==default(DateTime)?"—":L.Choose("Saved ","Сохранён ")+summary.Captured.ToLocalTime().ToString("dd MMM yyyy",ScoutProfileData.Culture);
   if(summary.MatchStartUnix>0&&summary.MatchStartUnix<=253402300799L)
    date=DateTimeOffset.FromUnixTimeSeconds(summary.MatchStartUnix.Value).ToLocalTime().ToString("dd MMM yyyy",ScoutProfileData.Culture);
   Design.Text(g,"#"+summary.MatchId+"   ·   "+L.Choose("Duration ","Длительность ")+duration+"   ·   "+date,13,Theme.Muted,new RectangleF(24,87,1000,24));
   Design.Text(g,L.ToLanguage(summary.Reason),12,Theme.Muted,new RectangleF(24,111,1100,24));
   if(metric==5){DrawComparison(g);return;}
   if(metric==6){DrawTeams(g);return;}
   for(int team=0;team<2;team++){float x=24+team*568;var logo=art.Get("patron-"+(team+2));if(logo!=null)g.DrawImage(logo,x,143,30,30);Design.Text(g,Patrons.Name(team+2).ToUpperInvariant(),16,team==0?Theme.Gold:Theme.SoulsBlue,new RectangleF(x+40,148,480,26),true);}
   shown=rows;cards=new RectangleF[rows.Length];var best=rows.Where(x=>x.Score.HasValue).OrderByDescending(x=>x.Score).FirstOrDefault();
   for(int i=0;i<rows.Length;i++){var r=rows[i];var p=r.Player;int team=p.Team==2?0:1;int position=rows.Take(i).Count(candidate=>candidate.Player.Team==p.Team);float x=24+team*568+position%6*91,y=190;var box=new RectangleF(x,y,86,222);cards[i]=box;
    WorkspaceSkin.Card(g,box,null,i==hover||r==best);var image=portraits.Get(p.Hero);if(image!=null)g.DrawImage(image,x+13,y+13,60,60);else Design.Text(g,p.HeroName,12,Theme.Muted,new RectangleF(x+7,y+16,72,45));
    Design.Text(g,p.Name,12,Theme.Ink,new RectangleF(x+7,y+82,72,20),true);Design.Text(g,p.HeroName,11,Theme.Muted,new RectangleF(x+7,y+102,72,20));
    Design.Text(g,r.Score.HasValue?ReviewComparison.Format(r.Score,true)+" "+r.Grade:"—",19,r==best?Theme.Green:Theme.Gold,new RectangleF(x+7,y+128,77,30),true);
    Design.Text(g,MatchSummary.N(p.Kills)+" / "+MatchSummary.N(p.Deaths)+" / "+MatchSummary.N(p.Assists),11,Theme.Ink,new RectangleF(x+7,y+164,77,19));
    Design.Text(g,Compact(p.Damage)+"  /  "+Compact(p.Healing),11,Theme.HeroDamage,new RectangleF(x+7,y+187,77,19));
   }
   Design.Text(g,L.Choose("K / D / A · damage / healing   |   Click a player to explore","K / D / A · урон / лечение   |   Нажмите на игрока для подробностей"),12,Theme.Muted,new RectangleF(24,426,1100,24));
   WorkspaceSkin.Card(g,new RectangleF(24,464,550,266),null);
   Design.Text(g,Tabs[metric].ToUpperInvariant()+L.Choose(" / TEAM COMPARISON"," / СРАВНЕНИЕ КОМАНД"),14,Theme.Gold,new RectangleF(42,482,515,24),true);
   Func<Player,long?>[] values=metric==0?new Func<Player,long?>[]{p=>p.Damage,p=>p.ObjectDamage,p=>p.Healing,p=>p.Souls}:new Func<Player,long?>[]{Value};
   string[] labels=metric==0?new[]{L.Choose("Hero damage","Урон героям"),L.Choose("Objective damage","Урон строениям"),L.Choose("Healing","Лечение"),L.Choose("Economy","Экономика")}:new[]{Tabs[metric]};
   Design.Text(g,"Hidden King",11,Theme.Gold,new RectangleF(199,510,116,17),true);
   Design.Text(g,"Archmother",11,Theme.SoulsBlue,new RectangleF(316,510,116,17),true);
   Design.Text(g,L.Choose("Delta HK − AM","Разница СК − АМ"),10,Theme.Muted,new RectangleF(433,510,114,17));
   for(int m=0;m<values.Length;m++){
    long? a=ReviewComparison.TeamTotal(summary.Players,2,values[m]),b=ReviewComparison.TeamTotal(summary.Players,3,values[m]);
    float y=532+m*45;
    Design.Text(g,labels[m],12,Theme.Muted,new RectangleF(42,y,150,20));
    Design.Text(g,ReviewComparison.Format(a,false),14,a.HasValue?Theme.Gold:Theme.Muted,new RectangleF(199,y,116,20),true);
    Design.Text(g,ReviewComparison.Format(b,false),14,b.HasValue?Theme.SoulsBlue:Theme.Muted,new RectangleF(316,y,116,20),true);
    Design.Text(g,ReviewComparison.Format(a-b,false,true),13,Theme.Ink,new RectangleF(433,y,114,20));
    if(a.HasValue&&b.HasValue&&a.Value+b.Value>0){
     float split=508f*a.Value/(a.Value+b.Value);
     DrawBar(g,42,y+24,split,Theme.Gold);
     DrawBar(g,42+split,y+24,508-split,Theme.SoulsBlue);
    }
   }
   WorkspaceSkin.Card(g,new RectangleF(592,464,544,266),null);Design.Text(g,L.Choose("STANDOUT PERFORMANCE","ЛИДЕР ВКЛАДА"),14,Theme.Gold,new RectangleF(612,482,504,24),true);
   for(int i=0;i<leaders.Length;i++){
    var leader=leaders[i];float y=513+i*33;
    string name=leader.Players[0].Name+(leader.Players.Length>1?" +"+(leader.Players.Length-1):"");
    string coverage=leader.Available<rows.Length?" ("+leader.Available+"/"+rows.Length+")":"";
    Design.Text(g,leader.Label+coverage,13,Theme.Muted,new RectangleF(612,y,160,24));
    Design.Text(g,name,14,Theme.Ink,new RectangleF(775,y,195,24),true);
    Design.Text(g,ReviewComparison.Format(leader.Value,leader.Unit=="%"||leader.Unit==L.Choose(" pts"," баллов"))+leader.Unit,14,Theme.Green,new RectangleF(975,y,145,24),true);
   }
   if(leaders.Length==0)Design.Text(g,L.Choose("No recorded totals available","Итоговые данные недоступны"),16,Theme.Muted,new RectangleF(612,540,500,35));
  }
  void DrawComparison(Graphics g){
   string[] names={"K / D / A",L.Choose("Hero damage","Урон героям"),L.Choose("Objectives","Строения"),L.Choose("Healing","Лечение"),L.Choose("Net worth","Экономика"),L.Choose("Impact","Вклад")};
   Color[] colors={Theme.Ink,Theme.HeroDamage,Theme.StructureDamage,Theme.Healing,Theme.SoulsBlue,Theme.Green};
   var maximum=Enumerable.Range(0,6).Select(m=>rows.Select(r=>ReviewComparison.Value(r,(ReviewSort)m)??0).DefaultIfEmpty(0).Max()).ToArray();
   float left=260,cw=145;
   for(int i=0;i<6;i++){
    headers[i]=new RectangleF(left+i*cw,141,cw-8,25);
    bool active=(int)sort==i;
    if(active)Theme.Fill(g,Theme.Card,headers[i],5);
    Design.Text(g,names[i]+(active?(descending?" ↓":" ↑"):""),14,colors[i],headers[i],true);
   }
   shown=ReviewComparison.Order(rows,sort,descending);
   cards=new RectangleF[shown.Length];
   float y=170;
   int team=-1;
   for(int i=0;i<shown.Length;i++){
    var r=shown[i];var p=r.Player;
    Color teamColor=p.Team==2?Theme.Gold:Theme.SoulsBlue;
    if(team!=p.Team){
     team=p.Team;
     Theme.Fill(g,Color.FromArgb(38,teamColor),new RectangleF(24,y,1112,20),4);
     Design.Text(g,Patrons.Name(team),12,teamColor,new RectangleF(35,y+2,500,19),true);
     y+=24;
    }
    var box=new RectangleF(24,y,1112,41);cards[i]=box;
    bool picked=ReferenceEquals(r,first)||ReferenceEquals(r,second);
    Theme.Fill(g,i==hover||picked?Color.FromArgb(29,54,56):Theme.Card,box,6);
    if(picked)Design.Frame(g,box,Theme.Green);
    var portrait=portraits.Get(p.Hero);
    if(portrait!=null)g.DrawImage(portrait,32,y+4,34,34);
    Design.Text(g,p.Name,13,teamColor,new RectangleF(74,y+1,174,19),true);
    Design.Text(g,p.HeroName,11,Theme.Muted,new RectangleF(74,y+20,174,18));
    Design.Text(g,MatchSummary.N(p.Kills)+" / "+MatchSummary.N(p.Deaths)+" / "+MatchSummary.N(p.Assists),14,Theme.Ink,new RectangleF(left,y+9,cw-8,24));
    for(int m=1;m<6;m++){
     float x=left+m*cw;var v=ReviewComparison.Value(r,(ReviewSort)m);
     Design.Text(g,ReviewComparison.Format(v,m==5),14,v.HasValue?colors[m]:Theme.Muted,new RectangleF(x,y+2,cw-12,22),true);
     if(v.HasValue&&maximum[m]>0){
      DrawBar(g,x,y+30,cw-18,Color.FromArgb(44,60,64));
      DrawBar(g,x,y+30,ReviewComparison.BarWidth(v,maximum[m],cw-18),colors[m]);
     }
    }
    y+=45;
   }
   Design.Text(g,L.Choose("Select two players. Click a heading to sort each team. Impact measures contribution in this match.","Выберите двух игроков. Нажмите заголовок для сортировки команды. Индекс измеряет вклад в этом матче."),12,Theme.Muted,new RectangleF(24,768,1112,22));
   if(second!=null)DrawPair(g,first,second);
  }
  static void DrawBar(Graphics g,float x,float y,float width,Color color){
   if(width>0)Theme.Fill(g,color,new RectangleF(x,y,width,4),Math.Min(width/2,2));
  }
  void DrawPair(Graphics g,ImpactRow a,ImpactRow b){
   Theme.Fill(g,Theme.Card,new RectangleF(24,800,1112,pairExpanded?626:327),9);
   pairFirst=new RectangleF(42,813,412,49);pairSecond=new RectangleF(594,813,412,49);
   DrawPairPlayer(g,a,pairFirst,Theme.Gold);DrawPairPlayer(g,b,pairSecond,Theme.SoulsBlue);
   var metrics=ReviewComparison.Between(a,b);
   string combatA=Combat(a.Player),combatB=Combat(b.Player);
   string combatDelta=string.Join(" / ",metrics.Take(3).Select(m=>Exact(m.Difference,"",true,false)));
   PairCard(g,new RectangleF(42,872,350,106),"K / D / A",combatA,combatB,combatDelta,null,null,Theme.Ink);
   Color[] colors={Theme.HeroDamage,Theme.StructureDamage,Theme.Healing,Theme.SoulsBlue,Theme.Green};
   for(int i=0;i<colors.Length;i++){
    int n=i+1;var m=metrics[i+3];bool impact=i==4;
    PairCard(g,new RectangleF(42+(n%3)*362,872+n/3*111,350,106),m.Label,
     Exact(m.First,m.Unit,false,impact),Exact(m.Second,m.Unit,false,impact),Exact(m.Difference,m.Unit,true,impact),m.First,m.Second,colors[i]);
   }
   pairToggle=new RectangleF(42,1099,322,25);
   Design.Text(g,pairExpanded?L.Choose("Hide exact breakdown ↑","Скрыть подробности ↑"):L.Choose("Show exact breakdown ↓","Показать подробности ↓"),13,Theme.Green,pairToggle,true);
   if(!pairExpanded)return;
   string[] headings={L.Choose("Match totals","Итоги матча"),a.Player.Name,b.Player.Name,L.Choose("Difference (first minus second)","Разница (первый минус второй)")};
   float[] x={42,330,595,845};
   for(int i=0;i<headings.Length;i++)Design.Text(g,headings[i],15,Theme.Gold,new RectangleF(x[i],1134,245,24),true);
   for(int i=0;i<metrics.Length;i++){
    var m=metrics[i];float y=1164+i*31;
    Design.Text(g,m.Label,14,Theme.Muted,new RectangleF(x[0],y,245,24));
    Design.Text(g,Exact(m.First,m.Unit,false,i==7),14,Theme.Ink,new RectangleF(x[1],y,245,24));
    Design.Text(g,Exact(m.Second,m.Unit,false,i==7),14,Theme.Ink,new RectangleF(x[2],y,245,24));
    Design.Text(g,Exact(m.Difference,m.Unit,true,i==7),14,Theme.Ink,new RectangleF(x[3],y,245,24),true);
   }
  }
  static string Combat(Player p){return MatchSummary.N(p.Kills)+" / "+MatchSummary.N(p.Deaths)+" / "+MatchSummary.N(p.Assists);}
  void DrawPairPlayer(Graphics g,ImpactRow row,RectangleF box,Color color){
   var image=portraits.Get(row.Player.Hero);if(image!=null)g.DrawImage(image,box.X,box.Y,43,43);
   Design.Text(g,row.Player.Name,17,color,new RectangleF(box.X+54,box.Y,box.Width-60,24),true);
   Design.Text(g,row.Player.HeroName+"  ·  "+L.Choose("Player details ↗","Подробности ↗"),12,Theme.Muted,new RectangleF(box.X+54,box.Y+25,box.Width-60,20));
  }
  static void PairCard(Graphics g,RectangleF box,string title,string a,string b,string delta,double? av,double? bv,Color color){
   Theme.Fill(g,Theme.Background,box,7);
   Design.Text(g,title,13,color,new RectangleF(box.X+10,box.Y+7,box.Width-20,20),true);
   Design.Text(g,a,13,Theme.Gold,new RectangleF(box.X+10,box.Y+30,163,20),true);
   Design.Text(g,b,13,Theme.SoulsBlue,new RectangleF(box.X+173,box.Y+30,167,20),true);
   Design.Text(g,"Δ  "+delta,12,Theme.Ink,new RectangleF(box.X+10,box.Y+76,box.Width-20,20));
   if(!av.HasValue||!bv.HasValue)return;
   double max=Math.Max(av.Value,bv.Value);
   DrawBar(g,box.X+10,box.Y+54,ReviewComparison.BarWidth(av,max,box.Width-20),Theme.Gold);
   DrawBar(g,box.X+10,box.Y+65,ReviewComparison.BarWidth(bv,max,box.Width-20),Theme.SoulsBlue);
  }
  void DrawTeams(Graphics g){
   string[] names={L.Choose("Hero damage","Урон героям"),L.Choose("Objectives","Строения"),L.Choose("Healing","Лечение"),L.Choose("Net worth","Экономика")};
   var colors=new[]{Theme.HeroDamage,Theme.StructureDamage,Theme.Healing,Theme.SoulsBlue};
   Func<Player,long?>[] fields={p=>p.Damage,p=>p.ObjectDamage,p=>p.Healing,p=>p.Souls};
   shareToggle=new RectangleF(24,143,318,34);
   Theme.Fill(g,Theme.Card,shareToggle,5);
   Design.Text(g,showShare?L.Choose("Team share  ·  Show totals","Доля команды  ·  Показать числа"):L.Choose("Absolute values  ·  Show team shares","Абсолютные числа  ·  Показать доли"),12,Theme.Green,new RectangleF(34,151,303,20),true);
   shown=rows;cards=new RectangleF[rows.Length];
   for(int team=2;team<=3;team++){
    float x=24+(team-2)*565;
    Theme.Fill(g,Theme.Card,new RectangleF(x,195,547,511),9);
    var totals=fields.Select(f=>ReviewComparison.TeamTotal(summary.Players,team,f)).ToArray();
    var logo=art.Get("patron-"+team);if(logo!=null)g.DrawImage(logo,x+12,204,32,32);
    Design.Text(g,Patrons.Name(team),19,team==2?Theme.Gold:Theme.SoulsBlue,new RectangleF(x+52,207,478,25),true);
    string kda=string.Join(" / ",new Func<Player,long?>[]{p=>p.Kills,p=>p.Deaths,p=>p.Assists}.Select(f=>ReviewComparison.Format(ReviewComparison.TeamTotal(summary.Players,team,f),false)));
    Design.Text(g,"K / D / A   "+kda,13,Theme.Ink,new RectangleF(x+12,245,515,22));
    for(int m=0;m<fields.Length;m++){
     float col=x+154+m*96;
     Design.Text(g,names[m],11,colors[m],new RectangleF(col,281,93,18),true);
     Design.Text(g,ReviewComparison.Format(totals[m],false),13,Theme.Ink,new RectangleF(col,305,93,22));
    }
    float y=341;
    foreach(int n in Enumerable.Range(0,rows.Length).Where(i=>rows[i].Player.Team==team)){
     var player=rows[n].Player;var box=new RectangleF(x+8,y,531,49);cards[n]=box;
     if(hover==n)Theme.Fill(g,Color.FromArgb(29,54,56),box,5);
     var portrait=portraits.Get(player.Hero);if(portrait!=null)g.DrawImage(portrait,x+14,y+7,32,32);
     Design.Text(g,player.Name,12,Theme.Ink,new RectangleF(x+50,y+5,101,18),true);
     Design.Text(g,player.HeroName,11,Theme.Muted,new RectangleF(x+50,y+24,101,18));
     for(int m=0;m<fields.Length;m++){
      float col=x+154+m*96;long? value=fields[m](player);double? share=ReviewComparison.TeamShare(value,totals[m]);
      Design.Text(g,showShare?Exact(share,"%",false,true):ReviewComparison.Format(value,false),12,colors[m],new RectangleF(col,y+7,93,22));
      if(share.HasValue)DrawBar(g,col,y+31,ReviewComparison.BarWidth(share,100,86),colors[m]);
     }
     y+=54;
    }
   }
   Design.Text(g,L.Choose("Shares require a recorded value for all six players and a positive team total.","Доля рассчитывается, если известны значения всех шести игроков и итог команды больше нуля."),13,Theme.Muted,new RectangleF(24,720,1112,27));
  }
  static string Exact(double? value,string unit,bool signed,bool impact){return value.HasValue?ReviewComparison.Format(value,impact,signed)+unit:"—";}
  static string Compact(long? value){return value.HasValue?OverlayRenderer.Format(value.Value,true):"—";}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int hit=Array.FindIndex(cards,r=>r.Contains(e.X/factor,e.Y/factor));if(hit==hover)return;hover=hit;var player=hit<0?null:shown[hit].Player;tooltip.SetToolTip(this,player==null?"":player.Name+" · "+player.HeroName+"\n"+(metric==5?L.Choose("Select for comparison","Выбрать для сравнения"):L.Choose("Click for player details","Нажмите для подробностей")));Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
  protected override void OnMouseClick(MouseEventArgs e){
   base.OnMouseClick(e);
   var point=new PointF(e.X/factor,e.Y/factor);
   if(metric==6&&shareToggle.Contains(point)){showShare=!showShare;Invalidate();return;}
   if(metric==5){
    if(second!=null&&pairToggle.Contains(point)){pairExpanded=!pairExpanded;FitHeight();Invalidate();return;}
    if(second!=null&&(pairFirst.Contains(point)||pairSecond.Contains(point))){if(PlayerSelected!=null)PlayerSelected((pairFirst.Contains(point)?first:second).Player);return;}
    int column=Array.FindIndex(headers,r=>r.Contains(e.X/factor,e.Y/factor));
    if(column>=0){var selected=(ReviewSort)column;descending=selected!=sort||!descending;sort=selected;hover=-1;Invalidate();return;}
   }
   int hit=Array.FindIndex(cards,r=>r.Contains(e.X/factor,e.Y/factor));if(hit<0)return;
   var row=shown[hit];
   if(metric!=5||e.Button==MouseButtons.Right){if(PlayerSelected!=null)PlayerSelected(row.Player);return;}
   if(first==null||second!=null){first=row;second=null;pairExpanded=false;}else if(ReferenceEquals(first,row))first=null;else second=row;
   FitHeight();Invalidate();
   if(second!=null&&Parent is ReviewScroll)((ReviewScroll)Parent).ScrollTo((int)(788*factor));
   else if(second!=null&&Parent is ScrollableControl)((ScrollableControl)Parent).AutoScrollPosition=new Point(0,(int)(788*factor));
  }
  protected override void Dispose(bool disposing){if(disposing){scene.Dispose();portraits.Dispose();art.Dispose();tooltip.Dispose();}base.Dispose(disposing);}
 }
 public sealed class PlayerDetailWindow : Form {
  protected override bool ShowWithoutActivation{get{return true;}}
  public PlayerDetailWindow(MatchSummary summary,Player player){Text=player.Name+" · "+player.HeroName;Icon=Design.AppIcon;AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Size=new Size(1120,800);MinimumSize=new Size(800,550);StartPosition=FormStartPosition.CenterParent;BackColor=Theme.Background;TopMost=true;
   var canvas=new PlayerDetailCanvas(summary,player){Dock=DockStyle.Fill};Controls.Add(canvas);Shown+=(a,e)=>Design.Fit(this);
  }
 }
}
