using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed class ReviewDashboard : Control {
  readonly MatchSummary summary;readonly ImpactRow[] rows;readonly HeroImages portraits=new HeroImages();readonly ArtCache art=new ArtCache();
  readonly ReviewLeader[] leaders;
  readonly ToolTip tooltip=new ToolTip();
  readonly RectangleF[] headers=new RectangleF[6];
  RectangleF[] cards=new RectangleF[0];
  ImpactRow[] shown;
  ImpactRow first,second;
  ReviewSort sort=ReviewSort.Impact;
  bool descending=true;
  int metric,hover=-1;
  float factor=1;
  public event Action<Player> PlayerSelected;
  public static string[] Tabs{get{return new[]{L.Choose("Overview","Обзор"),L.Choose("Economy","Экономика"),L.Choose("Damage","Урон"),L.Choose("Healing","Лечение"),L.Choose("Structures","Строения"),L.Choose("Compare","Сравнить")};}}
  public int Metric{get{return metric;}set{metric=Math.Max(0,Math.Min(5,value));hover=-1;FitHeight();Invalidate();}}
  public ReviewDashboard(MatchSummary s){summary=s;rows=s.Rank().OrderBy(x=>x.Player.Team).ThenByDescending(x=>x.Score??-1).ToArray();leaders=ReviewComparison.Leaders(rows);DoubleBuffered=true;BackColor=Theme.Background;Cursor=Cursors.Hand;Height=760;Resize+=(a,e)=>{FitHeight();Invalidate();};AccessibleName=L.Choose("Match player cards. Select a player for details.","Карточки игроков. Выберите игрока для подробностей.");}
  void FitHeight(){int height=(int)((metric==5?(second!=null?1150:800):760)*Width/1160f);if(height>0&&Height!=height)Height=height;}
  long? Value(Player p){return metric==1?p.Souls:metric==3?p.Healing:metric==4?p.ObjectDamage:p.Damage;}
  Color Accent{get{return metric==1?Theme.SoulsBlue:metric==3?Theme.Healing:metric==4?Theme.StructureDamage:Theme.HeroDamage;}}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;factor=Width/1160f;g.ScaleTransform(factor,factor);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   var background=art.Get("background");Design.Cover(g,background,new Rectangle(0,0,1160,760));using(var shade=new SolidBrush(Color.FromArgb(225,Theme.Background)))g.FillRectangle(shade,0,0,1160,760);
   Design.Text(g,"DEADLOCK / MATCH REVIEW",12,Theme.Gold,new RectangleF(24,20,600,22),true);
   string winner=summary.WinningTeam.HasValue?Patrons.Name(summary.WinningTeam.Value)+L.Choose(" · VICTORY"," · ПОБЕДА"):L.Choose("MATCH REVIEW","РАЗБОР МАТЧА");
   Design.Text(g,winner,30,Theme.Ink,new RectangleF(24,43,850,44),true);
   string duration=summary.DurationSeconds.HasValue?(summary.DurationSeconds.Value/60).ToString("00")+":"+(summary.DurationSeconds.Value%60).ToString("00"):"—";
   string date=L.Choose("Saved ","Сохранён ")+summary.Captured.ToLocalTime().ToString("dd MMM yyyy",ScoutProfileData.Culture);
   if(summary.MatchStartUnix>0&&summary.MatchStartUnix<=253402300799L)
    date=DateTimeOffset.FromUnixTimeSeconds(summary.MatchStartUnix.Value).ToLocalTime().ToString("dd MMM yyyy",ScoutProfileData.Culture);
   Design.Text(g,"#"+summary.MatchId+"   ·   "+L.Choose("Duration ","Длительность ")+duration+"   ·   "+date,13,Theme.Muted,new RectangleF(24,87,1000,24));
   Design.Text(g,L.ToLanguage(summary.Reason),12,Theme.Muted,new RectangleF(24,111,1100,24));
   if(metric==5){DrawComparison(g);return;}
   for(int team=0;team<2;team++){float x=24+team*568;var logo=art.Get("patron-"+(team+2));if(logo!=null)g.DrawImage(logo,x,143,30,30);Design.Text(g,Patrons.Name(team+2).ToUpperInvariant(),16,team==0?Theme.Gold:Theme.SoulsBlue,new RectangleF(x+40,148,480,26),true);}
   shown=rows;cards=new RectangleF[rows.Length];var best=rows.Where(x=>x.Score.HasValue).OrderByDescending(x=>x.Score).FirstOrDefault();
   for(int i=0;i<rows.Length;i++){var r=rows[i];var p=r.Player;int team=p.Team==2?0:1;int position=rows.Take(i).Count(candidate=>candidate.Player.Team==p.Team);float x=24+team*568+position%6*91,y=190;var box=new RectangleF(x,y,86,222);cards[i]=box;
    Theme.Fill(g,i==hover?Color.FromArgb(29,54,56):Theme.Card,box,7);Design.Frame(g,box,r==best?Theme.Green:Design.Line);var image=portraits.Get(p.Hero);if(image!=null)g.DrawImage(image,x+13,y+13,60,60);else Design.Text(g,p.HeroName,12,Theme.Muted,new RectangleF(x+7,y+16,72,45));
    Design.Text(g,p.Name,12,Theme.Ink,new RectangleF(x+7,y+82,72,20),true);Design.Text(g,p.HeroName,11,Theme.Muted,new RectangleF(x+7,y+102,72,20));
    Design.Text(g,r.Score.HasValue?ReviewComparison.Format(r.Score,true)+" "+r.Grade:"—",19,r==best?Theme.Green:Theme.Gold,new RectangleF(x+7,y+128,77,30),true);
    Design.Text(g,MatchSummary.N(p.Kills)+" / "+MatchSummary.N(p.Deaths)+" / "+MatchSummary.N(p.Assists),11,Theme.Ink,new RectangleF(x+7,y+164,77,19));
    Design.Text(g,Compact(p.Damage)+"  /  "+Compact(p.Healing),11,Theme.HeroDamage,new RectangleF(x+7,y+187,77,19));
   }
   Design.Text(g,L.Choose("K / D / A · damage / healing   |   Click a player to explore","K / D / A · урон / лечение   |   Нажмите на игрока для подробностей"),12,Theme.Muted,new RectangleF(24,426,1100,24));
   Theme.Fill(g,Theme.Card,new RectangleF(24,464,550,266),9);Design.Frame(g,new RectangleF(24,464,550,266),Design.Line);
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
   Theme.Fill(g,Theme.Card,new RectangleF(592,464,544,266),9);Design.Frame(g,new RectangleF(592,464,544,266),Design.Line);Design.Text(g,L.Choose("STANDOUT PERFORMANCE","ЛИДЕР ВКЛАДА"),14,Theme.Gold,new RectangleF(612,482,504,24),true);
   for(int i=0;i<leaders.Length;i++){
    var leader=leaders[i];float y=525+i*37;
    string name=leader.Players[0].Name+(leader.Players.Length>1?" +"+(leader.Players.Length-1):"");
    string coverage=leader.Available<rows.Length?" ("+leader.Available+"/"+rows.Length+")":"";
    Design.Text(g,leader.Label+coverage,13,Theme.Muted,new RectangleF(612,y,160,24));
    Design.Text(g,name,14,Theme.Ink,new RectangleF(775,y,195,24),true);
    Design.Text(g,ReviewComparison.Format(leader.Value,leader.Unit==L.Choose(" pts"," баллов"))+leader.Unit,14,Theme.Green,new RectangleF(975,y,145,24),true);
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
   Theme.Fill(g,Theme.Card,new RectangleF(24,800,1112,327),9);
   string[] headings={L.Choose("Match totals","Итоги матча"),a.Player.Name,b.Player.Name,L.Choose("Difference (first minus second)","Разница (первый минус второй)")};
   float[] x={42,330,595,845};
   for(int i=0;i<headings.Length;i++)Design.Text(g,headings[i],15,Theme.Gold,new RectangleF(x[i],815,245,24),true);
   var metrics=ReviewComparison.Between(a,b);
   for(int i=0;i<metrics.Length;i++){
    var m=metrics[i];float y=849+i*32;
    Design.Text(g,m.Label,14,Theme.Muted,new RectangleF(x[0],y,245,24));
    Design.Text(g,Exact(m.First,m.Unit,false,i==7),14,Theme.Ink,new RectangleF(x[1],y,245,24));
    Design.Text(g,Exact(m.Second,m.Unit,false,i==7),14,Theme.Ink,new RectangleF(x[2],y,245,24));
    Design.Text(g,Exact(m.Difference,m.Unit,true,i==7),14,Theme.Ink,new RectangleF(x[3],y,245,24),true);
   }
  }
  static string Exact(double? value,string unit,bool signed,bool impact){return value.HasValue?ReviewComparison.Format(value,impact,signed)+unit:"—";}
  static string Compact(long? value){return value.HasValue?OverlayRenderer.Format(value.Value,true):"—";}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int hit=Array.FindIndex(cards,r=>r.Contains(e.X/factor,e.Y/factor));if(hit==hover)return;hover=hit;var player=hit<0?null:shown[hit].Player;tooltip.SetToolTip(this,player==null?"":player.Name+" · "+player.HeroName+"\n"+(metric==5?L.Choose("Select for comparison","Выбрать для сравнения"):L.Choose("Click for player details","Нажмите для подробностей")));Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
  protected override void OnMouseClick(MouseEventArgs e){
   base.OnMouseClick(e);
   if(metric==5){
    int column=Array.FindIndex(headers,r=>r.Contains(e.X/factor,e.Y/factor));
    if(column>=0){var selected=(ReviewSort)column;descending=selected!=sort||!descending;sort=selected;hover=-1;Invalidate();return;}
   }
   int hit=Array.FindIndex(cards,r=>r.Contains(e.X/factor,e.Y/factor));if(hit<0)return;
   var row=shown[hit];
   if(metric!=5||e.Button==MouseButtons.Right){if(PlayerSelected!=null)PlayerSelected(row.Player);return;}
   if(first==null||second!=null){first=row;second=null;}else if(ReferenceEquals(first,row))first=null;else second=row;
   FitHeight();Invalidate();
   if(second!=null&&Parent is ScrollableControl)((ScrollableControl)Parent).AutoScrollPosition=new Point(0,(int)(788*factor));
  }
  protected override void Dispose(bool disposing){if(disposing){portraits.Dispose();art.Dispose();tooltip.Dispose();}base.Dispose(disposing);}
 }
 public sealed class PlayerDetailWindow : Form {
  protected override bool ShowWithoutActivation{get{return true;}}
  public PlayerDetailWindow(MatchSummary summary,Player player){Text=player.Name+" · "+player.HeroName;Icon=Design.AppIcon;AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Size=new Size(1120,800);MinimumSize=new Size(800,550);StartPosition=FormStartPosition.CenterParent;BackColor=Theme.Background;TopMost=true;
   var canvas=new PlayerDetailCanvas(summary,player){Dock=DockStyle.Fill};Controls.Add(canvas);Shown+=(a,e)=>Design.Fit(this);
  }
 }
}
