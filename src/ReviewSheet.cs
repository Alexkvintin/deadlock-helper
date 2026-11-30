using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class MatchReviewBoard:Panel {
  readonly ScrollRail rail=new ScrollRail();
  readonly ReviewSheet sheet;
  readonly HScrollBar horizontal=new HScrollBar{Dock=DockStyle.Bottom,Visible=false};
  int offset;
  public event Action<Player> Chosen,Compare;
  public event Action<Player,ReplayEntry> ReplayAt {add{sheet.ReplayAt+=value;}remove{sheet.ReplayAt-=value;}}
  public event Action<int> Sort;
  public int Offset{get{return offset;}set{offset=Math.Max(0,value);Fit();}}
  public MatchReviewBoard(Settings settings,ReviewAssets catalogue){
   BackColor=WorkspaceSkin.Background;DoubleBuffered=true;
   sheet=new ReviewSheet(settings,catalogue);
   Controls.Add(sheet);Controls.Add(rail);Controls.Add(horizontal);
   rail.Seek+=v=>Offset=v;
   horizontal.Scroll+=(s,e)=>Fit();
   sheet.MouseWheel+=(s,e)=>Offset-=e.Delta/120*72;
   sheet.Chosen+=p=>{if(Chosen!=null)Chosen(p);};
   sheet.Compare+=p=>{if(Compare!=null)Compare(p);};
   sheet.Sort+=i=>{if(Sort!=null)Sort(i);};
  }
  public void Bind(MatchSummary summary,ImpactRow[] rows,MatchIntelligence data,Player selected,Player comparison,string route,bool compact,int sort,bool descending,ReviewCorridorObservation[] observations){
   sheet.Bind(summary,rows,data,selected,comparison,route,compact,sort,descending,observations);Fit();
  }
  public void RefreshCatalogue(){sheet.Invalidate();}
  public int GraphMetric{set{sheet.GraphMetric=value;Fit();}}
  protected override void OnResize(EventArgs e){base.OnResize(e);Fit();}
  protected override void OnMouseWheel(MouseEventArgs e){Offset-=e.Delta/120*72;base.OnMouseWheel(e);}
  void Fit(){
   if(sheet==null||Width<=18||Height<=0)return;
   int width=Math.Max(Width-13,sheet.MinimumContentWidth);
   bool wide=width>Width-13;
   horizontal.Visible=wide;
   int viewHeight=Math.Max(1,Height-(wide?horizontal.Height:0));
   int max=Math.Max(0,width-Width+13);
   horizontal.LargeChange=Math.Max(1,Width/2);horizontal.Maximum=max+horizontal.LargeChange-1;
   horizontal.Value=Math.Min(horizontal.Value,max);
   sheet.Width=width;sheet.Height=sheet.ContentHeight;
   offset=Math.Min(offset,Math.Max(0,sheet.Height-viewHeight));
   sheet.Location=new Point(wide?-horizontal.Value:0,-offset);
   rail.SetBounds(Width-10,7,8,Math.Max(1,viewHeight-14));rail.SetRange(Math.Max(0,sheet.Height-viewHeight),viewHeight,offset);
  }
 }
 sealed partial class ReviewSheet:Control {
  static string T(string en,string ru){return L.Choose(en,ru);}
  static readonly Color[] teamColors={WorkspaceSkin.Gold,WorkspaceSkin.Blue};
  readonly Settings settings;
  readonly ReviewAssets catalogue;
  readonly ProfileImages pictures=new ProfileImages();
  readonly ArtCache art=new ArtCache();
  readonly SceneBackdrop background=new SceneBackdrop();
  readonly ToolTip tips=new ToolTip{InitialDelay=180,ReshowDelay=80,AutoPopDelay=6500};
  readonly List<KeyValuePair<RectangleF,string>> hints=new List<KeyValuePair<RectangleF,string>>();
  readonly List<KeyValuePair<RectangleF,Player>> hits=new List<KeyValuePair<RectangleF,Player>>();
  readonly List<KeyValuePair<RectangleF,int>> columns=new List<KeyValuePair<RectangleF,int>>();
  readonly List<KeyValuePair<RectangleF,ReplayEntry>> replayLinks=new List<KeyValuePair<RectangleF,ReplayEntry>>();
  MatchSummary summary;
  MatchIntelligence data;
  ReviewCorridorObservation[] observations;
  ImpactRow[] rows=new ImpactRow[0];
  Player primary,secondary,hovered;
  string route="",lastTip="";
  bool compact,descending;
  int sort;
  int graphMetric;
  public int GraphMetric{get{return graphMetric;}set{graphMetric=value;ResetGraphLayer(false);Invalidate();}}
  public event Action<Player> Chosen,Compare;
  public event Action<Player,ReplayEntry> ReplayAt;
  public event Action<int> Sort;
  public ReviewSheet(Settings settings,ReviewAssets catalogue){
   this.settings=settings;this.catalogue=catalogue;DoubleBuffered=true;ResizeRedraw=true;BackColor=WorkspaceSkin.Background;
   AccessibleName=T("Interactive match statistics","Интерактивная статистика матча");
  }
  float Unit{get{return DeviceDpi/96f;}}
  float W{get{return Width/Unit;}}
  public int MinimumContentWidth{get{return route=="summary"&&compact?(int)(1050*Unit):0;}}
  public int ContentHeight{
   get{
    float logical=route=="summary"?(compact?675:W>=1010?655:895):
     route=="player"?(W>=760?1260:1430):route=="mvp"?970:route=="graphs"?(graphMetric==8?940:graphMetric>0?445:W>=760?940:1550):
     route=="lanes"?Math.Max(260,84+Lanes().Length*500+ObservationHeight()):640;
    return (int)(logical*Unit);
   }
  }
  public void Bind(MatchSummary summary,ImpactRow[] rows,MatchIntelligence data,Player primary,Player secondary,string route,bool compact,int sort,bool descending,ReviewCorridorObservation[] observations){
   ResetGraphLayer(graphMatch!=summary.MatchId);graphMatch=summary.MatchId;
   this.summary=summary;this.rows=rows;this.data=data;this.primary=primary;this.secondary=secondary;this.route=route;hovered=null;
   this.compact=compact;this.sort=sort;this.descending=descending;this.observations=observations;Invalidate();
  }
  protected override void OnPaintBackground(PaintEventArgs e){
   // Anchor the cached scene to the viewport so a long statistics page does not magnify the artwork.
   int origin=Parent==null?0:-Top;int height=Parent==null?Height:Parent.Height;
   background.Paint(e.Graphics,new Rectangle(0,origin,Width,Math.Max(1,height)),settings,"location");
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   hints.Clear();hits.Clear();columns.Clear();replayLinks.Clear();
   if(route=="graphs"&&summary!=null&&W>=340){PaintGraphPage(e.Graphics);return;}
   if(summary==null||W<340)return;
   var g=e.Graphics;g.ScaleTransform(Unit,Unit);g.SmoothingMode=SmoothingMode.AntiAlias;
   switch(route){
    case "summary":if(compact)DrawCompact(g);else DrawNormal(g);break;
    case "player":DrawPlayer(g);break;
    case "mvp":DrawMvp(g);break;
    case "lanes":DrawLanes(g);break;
   }
  }
  static string N(double? value,bool score=false){return ReviewComparison.Format(value,score);}
  static string Clock(int t){return (t/60).ToString("00")+":"+(t%60).ToString("00");}
  static string DisplayName(Player p){return p==null?T("Unknown","Неизвестно"):string.IsNullOrWhiteSpace(p.Name)?p.HeroName:p.Name;}
  static string Triplet(Player p){return N(p.Kills)+" / "+N(p.Deaths)+" / "+N(p.Assists);}
  static Color Team(int team){return team==2||team==3?teamColors[team-2]:WorkspaceSkin.Muted;}
  static void WriteText(Graphics g,string s,float size,Color color,float x,float y,float w,float h,bool strong=false){
   if(w>0&&h>0)Design.Text(g,s,size,color,new RectangleF(x,y,w,h),strong);
  }
  static void Plate(Graphics g,RectangleF box,bool solid=false){
   WorkspaceSkin.ReviewPanel(g,box,solid);
  }
  void Portrait(Graphics g,Player p,RectangleF box){HeroArtResolver.Draw(g,p==null?0:p.Hero,p==null?"":p.HeroName,box,box.Width>=90?HeroArtSize.Featured:box.Width>=40?HeroArtSize.Medium:HeroArtSize.Icon);}
  static void Meter(Graphics g,float x,float y,float w,double? part,Color color){
   if(w<=2)return;Theme.Fill(g,WorkspaceSkin.Elevated,new RectangleF(x,y,w,5),2);
   if(part.HasValue&&part.Value>0)using(var brush=new SolidBrush(color))g.FillRectangle(brush,x,y,(float)(w*Math.Min(1,part.Value)),5);
  }
  string Outcome(int team){return summary.WinningTeam==team?T("Victory","Победа"):summary.WinningTeam.HasValue?T("Defeat","Поражение"):T("Result unavailable","Результат недоступен");}
  string Rank(Player p){return ScoutView.Rank(p.RankBadge??0);}
  double? Value(ImpactRow row,int index){
   var p=row.Player;
   switch(index){case 2:return ScoutProfileData.RankStep(p.RankBadge);case 3:return row.Score;case 4:return p.Souls;
    case 5:return ReviewComparison.Value(row,ReviewSort.Combat);case 6:return p.Damage;case 7:return p.ObjectDamage;case 8:return p.Healing;default:return null;}
  }
  IEnumerable<ImpactRow> Ordered(int team){
   var set=rows.Where(r=>r.Player.Team==team);
   if(sort==0)return descending?set.OrderByDescending(r=>r.Player.HeroName):set.OrderBy(r=>r.Player.HeroName);
   if(sort==1)return descending?set.OrderByDescending(r=>DisplayName(r.Player)):set.OrderBy(r=>DisplayName(r.Player));
   if(sort>8)return descending?set.OrderByDescending(r=>InventoryCount(r.Player,sort)):set.OrderBy(r=>InventoryCount(r.Player,sort));
   return set.OrderByDescending(r=>Value(r,sort).HasValue).ThenBy(r=>Value(r,sort)*(descending?-1:1)).ThenBy(r=>r.Player.Slot);
  }
  int InventoryCount(Player player,int index){
   var record=data==null?null:data.Player(player);
   return record==null?0:index==9?record.Detail.Purchases.Count(p=>catalogue.Get(p.Item)!=null&&catalogue.Get(p.Item).Shop):record.AbilityIds.Length;
  }
  void DrawNormal(Graphics g){
   int perLine=W>=1010?6:3;float groupWidth=(W-46)/2;
   for(int side=0;side<2;side++){
    int team=side+2;float x=16+side*(groupWidth+14);
    var teamRows=Ordered(team).ToArray();
    Plate(g,new RectangleF(x,16,groupWidth,perLine==6?431:681));
    WriteText(g,Patrons.Name(team),24,Team(team),x+13,30,groupWidth-26,37,true);
    var badge=data==null?null:(team==2?data.HiddenKingBadge:data.ArchmotherBadge);
    string rank=ScoutProfileData.RankStep(badge).HasValue?"  ·  "+ScoutView.Rank(badge.Value):"";
    WriteText(g,Outcome(team)+"  ·  "+teamRows.Length+"/6"+rank,13,summary.WinningTeam==team?WorkspaceSkin.Victory:WorkspaceSkin.Muted,x+14,68,groupWidth-25,20);
    var souls=ReviewComparison.TeamTotal(summary.Players,team,p=>p.Souls);
    var damage=ReviewComparison.TeamTotal(summary.Players,team,p=>p.Damage);
    WriteText(g,T("Souls ","Души ")+N(souls)+"  ·  "+T("Damage ","Урон ")+N(damage),13,WorkspaceSkin.Text,x+14,93,groupWidth-25,21,true);
    float item=(groupWidth-24-(perLine-1)*5)/perLine;
    for(int i=0;i<teamRows.Length;i++){
     var b=new RectangleF(x+12+i%perLine*(item+5),126+i/perLine*278,item,266);
     DrawNormalPlayer(g,teamRows[i],b);
    }
   }
   DrawTeamTotals(g,perLine==6?459:710);
  }
  void DrawTeamTotals(Graphics g,float y){
   Plate(g,new RectangleF(16,y,W-32,170));
   WriteText(g,T("Team totals","Сравнение команд"),19,WorkspaceSkin.Text,30,y+11,W-60,29,true);
   Func<Player,long?>[] counters={p=>p.Souls,p=>p.Damage,p=>p.ObjectDamage,p=>p.Healing};
   var labels=new[]{T("Souls","Души"),T("Hero damage","Урон героям"),T("Structures","Строения"),T("Healing","Лечение")};
   for(int i=0;i<counters.Length;i++){
    float line=y+50+i*25;
    var hidden=ReviewComparison.TeamTotal(summary.Players,2,counters[i]);
    var arch=ReviewComparison.TeamTotal(summary.Players,3,counters[i]);
    WriteText(g,N(hidden),13,Team(2),31,line,100,20,true);
    WriteText(g,labels[i],12,WorkspaceSkin.Muted,W*.43f,line,W*.21f,20);
    WriteText(g,N(arch),13,Team(3),W-105,line,92,20,true);
    double max=Math.Max(hidden??0,arch??0);
    Meter(g,132,line+7,W*.42f-143,max>0?hidden/max:null,Team(2));
    Meter(g,W*.64f,line+7,W*.36f-111,max>0?arch/max:null,Team(3));
   }
  }
  void DrawNormalPlayer(Graphics g,ImpactRow row,RectangleF box){
   var p=row.Player;
   Theme.Fill(g,p==primary||p==hovered?WorkspaceSkin.Elevated:WorkspaceSkin.Solid,box,WorkspaceSkin.ControlRadius);
   if(p==primary||p==secondary)using(var pen=new Pen(p==primary?WorkspaceSkin.Teal:WorkspaceSkin.Blue))g.DrawRectangle(pen,Rectangle.Round(box));
   float x=box.X+6,w=box.Width-12;
   float edge=Math.Min(50,box.Width-14);
   Portrait(g,p,new RectangleF(box.X+(box.Width-edge)/2,box.Y+9,edge,edge));
   WriteText(g,p.HeroName,13,WorkspaceSkin.Text,x,box.Y+65,w,20,true);
   WriteText(g,DisplayName(p),10,WorkspaceSkin.Muted,x,box.Y+86,w,18);
   WriteText(g,Rank(p),10,WorkspaceSkin.Muted,x,box.Y+104,w,16);
   int place=row.Score.HasValue?Array.IndexOf(rows,row)+1:0;
   WriteText(g,(place>0?"#"+place+" ":"")+(row.Score.HasValue?N(row.Score,true)+" "+row.Grade:"—"),13,WorkspaceSkin.Teal,x,box.Y+124,w,19,true);
   WriteText(g,Triplet(p),11,WorkspaceSkin.Text,x,box.Y+150,w,18);
   var values=new[]{p.Souls,p.Damage,p.ObjectDamage,p.Healing};
   string[] labels={T("Souls","Души"),T("Damage","Урон"),T("Structures","Строения"),T("Healing","Лечение")};
   var colors=new[]{WorkspaceSkin.Blue,Theme.HeroDamage,Theme.StructureDamage,Theme.Healing};
   for(int i=0;i<values.Length;i++){
    int y=(int)box.Y+172+i*22;var n=values[i];var top=summary.Players.Max(other=>i==0?other.Souls:i==1?other.Damage:i==2?other.ObjectDamage:other.Healing);
    string display=n.HasValue?ScoutProfileData.N(n):"—";
    WriteText(g,display,13,colors[i],x,y,w-7,18,n.HasValue&&n>0&&n==top);
    float sw=Math.Max(1,w-5);
    Meter(g,x,y+17,sw,n.HasValue&&top>0?(double?)n.Value/top.Value:null,colors[i]);
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x,y,w,20),labels[i]+" · "+N(n)));
   }
   hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(box.X,box.Y,box.Width,120),DisplayName(p)+" · "+p.HeroName+" · "+Rank(p)));
   hits.Add(new KeyValuePair<RectangleF,Player>(box,p));
  }
  void DrawCompact(Graphics g){
   string[] titles={T("Hero","Герой"),T("Player","Игрок"),T("Rank","Ранг"),T("Impact","Вклад"),T("Souls","Души"),"K/D/A",T("Damage","Урон"),T("Structures","Строения"),T("Healing","Лечение"),T("Items","Предметы"),T("Abilities","Способности")};
   float[] widths={92,137,85,75,79,88,76,83,76,128,85};
   widths[1]+=Math.Max(0,W-1050);
   Plate(g,new RectangleF(16,16,W-32,640));
   float x=24;
   for(int i=0;i<titles.Length;i++){
    var box=new RectangleF(x,28,widths[i],29);
    WriteText(g,titles[i]+(sort==i?(descending?" ▾":" ▴"):""),12,sort==i?WorkspaceSkin.Teal:WorkspaceSkin.Muted,x+3,32,widths[i]-6,19,true);
    columns.Add(new KeyValuePair<RectangleF,int>(box,i));x+=widths[i];
   }
   float y=62;
   foreach(int team in new[]{2,3}){
    WriteText(g,Patrons.Name(team)+"  ·  "+Outcome(team),15,Team(team),25,y,W-50,24,true);y+=26;
    foreach(var row in Ordered(team)){
     var p=row.Player;var line=new RectangleF(22,y,W-44,37);
     if(p==primary||p==secondary||p==hovered)Theme.Fill(g,WorkspaceSkin.Elevated,line,6);
     Portrait(g,p,new RectangleF(26,y+4,30,30));
     string[] labels={p.HeroName,DisplayName(p),Rank(p),row.Score.HasValue?N(row.Score,true)+" "+row.Grade:"—",N(p.Souls),Triplet(p),N(p.Damage),N(p.ObjectDamage),N(p.Healing)};
     Color[] colors={WorkspaceSkin.Text,WorkspaceSkin.Text,WorkspaceSkin.Muted,WorkspaceSkin.Teal,WorkspaceSkin.Blue,WorkspaceSkin.Text,Theme.HeroDamage,Theme.StructureDamage,Theme.Healing};
     x=24;
     for(int i=0;i<labels.Length;i++){
      int skip=i==0?35:0;
      WriteText(g,labels[i],12,colors[i],x+skip+3,y+11,widths[i]-skip-6,20,i==3);
      x+=widths[i];
     }
     DrawItems(g,p,x+4,y+4,widths[9]-4,false);x+=widths[9];
     DrawItems(g,p,x+4,y+4,widths[10]-4,true);
     hits.Add(new KeyValuePair<RectangleF,Player>(line,p));
     using(var pen=new Pen(Color.FromArgb(55,WorkspaceSkin.Border)))g.DrawLine(pen,25,y+37,W-27,y+37);
     y+=39;
    }
    y+=9;
   }
   WriteText(g,T("Items and abilities reflect recorded entries. Right-click a player to compare.","Предметы и способности по записям. Правая кнопка выбирает игрока для сравнения."),
    12,WorkspaceSkin.Muted,25,y+4,W-52,24);
  }
  void DrawItems(Graphics g,Player p,float x,float y,float w,bool abilities){
   var record=data==null?null:data.Player(p);
   var ids=record==null?new long[0]:abilities?record.AbilityIds:record.Detail.Purchases.Reverse().Select(a=>a.Item).Distinct()
    .Where(id=>{var item=catalogue.Get(id);return item!=null&&item.Shop;}).ToArray();
   int columns=Math.Max(1,(int)(w/25));
   foreach(long id in ids.Take(columns)){
    var item=catalogue.Get(id);
    var box=new RectangleF(x,y,23,27);
    var image=pictures.Get(Path.Combine(HudAdvice.IconFolder,id+".png"));
    if(image!=null)g.DrawImage(image,box);else{
     Theme.Fill(g,WorkspaceSkin.Elevated,box,3);
     WriteText(g,"?",11,WorkspaceSkin.Muted,x+5,y+7,18,16);
    }
    hints.Add(new KeyValuePair<RectangleF,string>(box,(item==null?T("Unidentified recorded ID ","Неопознанный ID записи ")+id:item.Name+" · ID "+id)+(image==null?"\n"+T("Icon unavailable","Иконка недоступна"):"")));x+=25;
   }
   if(ids.Length==0)WriteText(g,"—",13,WorkspaceSkin.Muted,x+2,y+8,w,18);
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);var p=new PointF(e.X/Unit,e.Y/Unit);
   HoverPlayer(p);
   string tip=GraphTip(e)??hints.Where(h=>h.Key.Contains(p)).Select(h=>h.Value).FirstOrDefault()??"";
   if(tip!=lastTip){lastTip=tip;tips.Hide(this);tips.SetToolTip(this,tip);}
   Cursor=route=="graphs"?Cursors.Cross:hovered!=null||columns.Any(h=>h.Key.Contains(p))||replayLinks.Any(h=>h.Key.Contains(p))?Cursors.Hand:Cursors.Default;
  }
  void HoverPlayer(PointF at){
   if(route!="summary"||hits.Count==0)return;
   var next=hits.FirstOrDefault(p=>p.Key.Contains(at)).Value;
   if(next==hovered)return;
   var prior=hovered;hovered=next;
   foreach(var row in hits.Where(p=>p.Value==prior||p.Value==next)){
    var box=row.Key;box.Inflate(2,2);
    Invalidate(Rectangle.Ceiling(new RectangleF(box.X*Unit,box.Y*Unit,box.Width*Unit,box.Height*Unit)));
   }
  }
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);HoverPlayer(new PointF(-1,-1));lastTip="";tips.Hide(this);if(route=="graphs"&&!pinned&&!graphDragging){SetGraphCursor(null);}}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);GraphDown(e);}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);GraphUp();}
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture&&graphDragging)GraphUp();}
  protected override void OnMouseClick(MouseEventArgs e){
   base.OnMouseClick(e);var p=new PointF(e.X/Unit,e.Y/Unit);
   if(e.Button==MouseButtons.Left&&ReplayAt!=null)foreach(var link in replayLinks)if(link.Key.Contains(p)){ReplayAt(primary,link.Value);return;}
   foreach(var header in columns)if(header.Key.Contains(p)&&e.Button==MouseButtons.Left){if(Sort!=null)Sort(header.Value);return;}
   foreach(var pair in hits)if(pair.Key.Contains(p)){
    if(e.Button==MouseButtons.Right){if(Compare!=null)Compare(pair.Value);}
    else if(e.Button==MouseButtons.Left&&Chosen!=null)Chosen(pair.Value);
    return;
   }
  }
  protected override void Dispose(bool disposing){if(disposing){ResetGraphLayer(true);pictures.Dispose();art.Dispose();background.Dispose();tips.Dispose();}base.Dispose(disposing);}
 }
}
