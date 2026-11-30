using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed partial class ReplaySurface:Control {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly HeroImages heroes=new HeroImages();
  readonly ToolTip tooltip=new ToolTip{InitialDelay=150};
  readonly List<KeyValuePair<RectangleF,Player>> hits=new List<KeyValuePair<RectangleF,Player>>();
  ReviewPositions positions;
  ReplaySequence sequence;
  ReviewMapResource renderMap;
  Bitmap terrain,scaledTerrain,heatLayer;
  Rectangle terrainRectangle;
  ReviewMoment[] deaths=new ReviewMoment[0];
  ReplayEntry[] demoDeaths=new ReplayEntry[0],demoBonuses=new ReplayEntry[0];
  ReplayEntry activeEvent;
  ReplayEntry hoveredEvent;
  bool heatEnabled;
  int heatFrom,heatTo;
  int[,] heat;
  bool trails=true,following,smooth,moved,pressed;
  int trailScope;
  double time;
  float zoom=1;
  float targetZoom=1;
  Point zoomAnchor;
  readonly Timer zoomTimer=new Timer{Interval=20};
  public bool AnimateZoom{get;set;}
  PointF offset;
  Point down,lastDrag;
  Control wheelParent;
  Player selected;
  string lastTip="";
  public int PaintCount{get;private set;}
  public float Zoom{get{return zoom;}}
  public int MapBuild{get{return renderMap==null?0:renderMap.Build;}}
  public Player Selected{get{return selected;}}
  public event Action<Player> Changed;
  public event Action StatusChanged,ManualPan;
  public ReplaySurface(){
   DoubleBuffered=true;ResizeRedraw=true;BackColor=WorkspaceSkin.Background;TabStop=true;
   AccessibleName=T("Interactive match map","Интерактивная карта матча");
   zoomTimer.Tick+=(s,e)=>{float next=zoom+(targetZoom-zoom)*.36f;if(Math.Abs(targetZoom-next)<.012f){next=targetZoom;zoomTimer.Stop();}ApplyZoom(zoomAnchor,next);};
  }
  public void Select(Player p){
   if(selected==p)return;
   selected=p;RebuildHeat();Invalidate();if(Changed!=null)Changed(p);
  }
  public void SetMatch(MatchIntelligence info,ReviewPositions tracks,ReplaySequence events,Player p){
   bool changed=positions!=tracks||selected!=p;
   positions=tracks;sequence=events;selected=p;
   if(changed){activeEvent=null;RebuildHeat();}
   deaths=info==null?new ReviewMoment[0]:info.Moments.Where(e=>e.Kind=="death"&&e.X.HasValue&&e.Y.HasValue).ToArray();
   IndexEffects();
   Invalidate();
  }
  public void UpdateSequence(ReplaySequence value){sequence=value;IndexEffects();Invalidate();}
  void IndexEffects(){
   demoDeaths=sequence==null?new ReplayEntry[0]:sequence.Entries.Where(e=>e.Category==ReplayCategory.Combat&&e.X.HasValue&&e.Y.HasValue).ToArray();
   demoBonuses=sequence==null?new ReplayEntry[0]:sequence.Entries.Where(e=>e.Demo!=null&&e.X.HasValue&&e.Y.HasValue&&(e.Demo.Kind=="bonus"||e.Demo.Kind=="modifier"&&e.Demo.Name.EndsWith("applied",StringComparison.Ordinal))).ToArray();
  }
  public void SetMap(ReviewMapResource resource){
   if(renderMap!=null)renderMap.Dispose();if(terrain!=null){terrain.Dispose();terrain=null;}
   ClearScaledTerrain();
   renderMap=resource;PrepareLocations();RebuildHeat();Invalidate();if(StatusChanged!=null)StatusChanged();
  }
  public void SetTime(double value,bool useMotion){
   if(time==value&&smooth==useMotion)return;
   bool changedSecond=(int)time!=(int)value;time=value;smooth=useMotion;if(changedSecond)RefreshWorldSelection();Invalidate();
  }
  public void ShowTrails(bool value){trails=value;Invalidate();}
  public void SetTrailScope(int value){trailScope=value;Invalidate();}
  public void ShowHeat(bool enabled){heatEnabled=enabled;RebuildHeat();Invalidate();}
  public void SetHeatInterval(int from,int to){heatFrom=from;heatTo=to;RebuildHeat();Invalidate();}
  void RebuildHeat(){
   if(heatLayer!=null){heatLayer.Dispose();heatLayer=null;}
   heat=null;if(!heatEnabled||positions==null||sequence==null||selected==null)return;
   var track=positions.Tracks.FirstOrDefault(t=>sequence.Players.ContainsKey(t.Slot)&&sequence.Players[t.Slot]==selected);
   heat=ReplayInsights.Heat(positions,track,renderMap==null?12288:renderMap.Radius,heatFrom,heatTo);
   int maximum=0;foreach(int count in heat)maximum=Math.Max(maximum,count);if(maximum==0)return;
   heatLayer=new Bitmap(ReplayInsights.HeatSize,ReplayInsights.HeatSize,PixelFormat.Format32bppArgb);
   for(int y=0;y<heatLayer.Height;y++)for(int x=0;x<heatLayer.Width;x++){
    int count=heat[x,y];if(count==0)continue;double strength=Math.Sqrt(count/(double)maximum);
    heatLayer.SetPixel(x,y,Color.FromArgb(25+(int)(150*strength),255,(int)(191-99*strength),61));
   }
  }
  public void SelectEvent(ReplayEntry entry){
   activeEvent=entry;
   if(entry!=null){worldSelection=world==null||entry.Demo==null||string.IsNullOrEmpty(entry.Demo.Object)?null:world.Objects.FirstOrDefault(o=>o.Id==entry.Demo.Object);
    selectionStatus=worldSelection==null?null:WorldLabel(worldSelection);if(WorldSelected!=null)WorldSelected(selectionStatus);}
   Invalidate();
  }
  public void HoverEvent(ReplayEntry entry){if(hoveredEvent==entry)return;hoveredEvent=entry;Invalidate();}
  public void FocusLocation(PointF position){
   zoomTimer.Stop();following=false;zoom=Math.Max(zoom,2f);float edge=BaseSize*zoom;
   var point=Project(position.X,position.Y,new RectangleF(0,0,edge,edge));
   offset=new PointF(edge/2-point.X,edge/2-point.Y);Clamp();Invalidate();
  }
  public void Follow(bool enabled){
   zoomTimer.Stop();following=enabled;if(enabled)zoom=Math.Max(zoom,1.65f);Invalidate();
  }
  public void ResetCamera(){zoomTimer.Stop();zoom=1;offset=PointF.Empty;Invalidate();}
  float Unit{get{return DeviceDpi/96f;}}
  RectangleF Viewport{get{return new RectangleF(10*Unit,7*Unit,Math.Max(1,Width-15*Unit),Math.Max(1,Height-13*Unit));}}
  float BaseSize{get{var area=Viewport;return Math.Max(1,Math.Min(area.Width,area.Height)-12*Unit);}}
  RectangleF Square(){
   var area=Viewport;float edge=BaseSize*zoom;
   return new RectangleF(area.X+(area.Width-edge)/2+offset.X,area.Y+(area.Height-edge)/2+offset.Y,edge,edge);
  }
  PointF Project(double x,double y,RectangleF box){
   if(renderMap!=null)return renderMap.Map(x,y,box);
   const double radius=12288;
   return new PointF(box.X+(float)((.5+x/(2*radius))*box.Width),box.Y+(float)((.5-y/(2*radius))*box.Height));
  }
  PointF? PointAt(ReviewTrack track,Player player){
   if(positions==null)return null;
   return ReplayMovement.At(positions,track,time,smooth,(a,b)=>sequence!=null&&sequence.HasDeath(player,a,b));
  }
  void CenterSelected(){
   if(selected==null||positions==null||sequence==null)return;
   var track=positions.Tracks.FirstOrDefault(t=>sequence.Players.ContainsKey(t.Slot)&&sequence.Players[t.Slot]==selected);
   var position=track==null?null:PointAt(track,selected);
   if(!position.HasValue)return;
   float edge=BaseSize*zoom;
   var point=Project(position.Value.X,position.Value.Y,new RectangleF(0,0,edge,edge));
   offset=new PointF(edge/2-point.X,edge/2-point.Y);Clamp();
  }
  void Clamp(){
   float max=BaseSize*(zoom-.85f)/2;
   if(zoom<=1){offset=PointF.Empty;return;}
   offset=new PointF(Math.Max(-max,Math.Min(max,offset.X)),Math.Max(-max,Math.Min(max,offset.Y)));
  }
  void BuildTerrain(){
   const int edge=1000;
   terrain=new Bitmap(edge,edge,PixelFormat.Format32bppPArgb);
   var square=new RectangleF(0,0,edge,edge);
   using(var g=Graphics.FromImage(terrain)){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    if(renderMap!=null){
     // Preserve original geometry and transparency. Lift the map's dark walls above the slate plate.
     using(var attributes=new ImageAttributes()){
      var matrix=new ColorMatrix(new[]{
       new[]{1.06f,0f,0f,0f,0f},new[]{0f,1.20f,0f,0f,0f},new[]{0f,0f,1.28f,0f,0f},
       new[]{0f,0f,0f,.94f,0f},new[]{.19f,.25f,.29f,0f,1f}});
      attributes.SetColorMatrix(matrix);
      var image=renderMap.Image;g.DrawImage(image,new Rectangle(0,0,edge,edge),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
     }
     using(var line=new Pen(Color.FromArgb(94,WorkspaceSkin.Teal),2f))foreach(var lane in renderMap.Lanes)
      if(lane.Length>1)g.DrawLines(line,lane.Select(p=>Project(p.X,p.Y,square)).ToArray());
     if(showObjectives&&world==null)using(var pen=new Pen(Color.FromArgb(155,WorkspaceSkin.Gold),1.4f))
      foreach(var p in renderMap.Objectives){
       float x=edge*p.X,y=edge*p.Y;
       g.DrawPolygon(pen,new[]{new PointF(x,y-5),new PointF(x+5,y),new PointF(x,y+5),new PointF(x-5,y)});
      }
    }else using(var pen=new Pen(Color.FromArgb(100,WorkspaceSkin.Border)))for(int i=0;i<=8;i++){
     float d=i*edge/8f;g.DrawLine(pen,d,0,d,edge);g.DrawLine(pen,0,d,edge,d);
    }
   }
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);PaintCount++;hits.Clear();
   var area=Viewport;if(area.Width<2||area.Height<2)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var background=new LinearGradientBrush(area,WorkspaceSkin.Solid,WorkspaceSkin.Background,72f))
   using(var frame=Theme.Round(area,WorkspaceSkin.Radius*Unit))g.FillPath(background,frame);
   if(positions!=null){
    if(following)CenterSelected();else Clamp();
    var square=Square();var saved=g.Save();g.SetClip(area,CombineMode.Intersect);
    if(terrain==null)BuildTerrain();
    DrawTerrain(g,square);
    DrawHeat(g,square);
    DrawWorld(g,square,area);
    if(showCombat)DrawDeaths(g,square,area);
    DrawPlayers(g,square,area);
    if(world!=null)DrawBonusEffects(g,square,area);
    DrawEventFocus(g,square,area);
    g.Restore(saved);
   }else Design.Text(g,T("No recorded positions","Нет записанных позиций"),17*Unit,WorkspaceSkin.Muted,
    new RectangleF(area.X+16*Unit,area.Y+48*Unit,area.Width-27*Unit,30*Unit),true);
   Legend(g,area);
  }
  void DrawHeat(Graphics g,RectangleF square){
   if(heatLayer==null)return;
   g.InterpolationMode=InterpolationMode.NearestNeighbor;g.DrawImage(heatLayer,square);
  }
  void ClearScaledTerrain(){if(scaledTerrain!=null){scaledTerrain.Dispose();scaledTerrain=null;}}
  void DrawTerrain(Graphics g,RectangleF square){
   var rect=Rectangle.Round(square);
   if(following||zoom>1||rect.Width<1||rect.Width>1600){
    g.InterpolationMode=InterpolationMode.Bilinear;g.DrawImage(terrain,square);return;
   }
   if(scaledTerrain==null||terrainRectangle.Size!=rect.Size){
    ClearScaledTerrain();scaledTerrain=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb);
    using(var target=Graphics.FromImage(scaledTerrain)){
     target.InterpolationMode=InterpolationMode.HighQualityBilinear;
     target.DrawImage(terrain,new Rectangle(Point.Empty,rect.Size));
    }
   }
   terrainRectangle=rect;g.DrawImageUnscaled(scaledTerrain,rect.Location);
  }
  void Legend(Graphics g,RectangleF area){
   if(area.Width<=80*Unit)return;
   var key=new RectangleF(area.X+7*Unit,area.Y+7*Unit,Math.Min(area.Width-14*Unit,205*Unit),26*Unit);
   Theme.Fill(g,Color.FromArgb(229,WorkspaceSkin.Background),key,6*Unit);
   Design.Text(g,"● Hidden King",11*Unit,WorkspaceSkin.Gold,new RectangleF(key.X+7*Unit,key.Y+6*Unit,93*Unit,19*Unit),true);
   if(key.Width>174*Unit)Design.Text(g,"● Archmother",11*Unit,WorkspaceSkin.Blue,new RectangleF(key.X+101*Unit,key.Y+6*Unit,97*Unit,19*Unit),true);
   if(positions!=null&&area.Width>=340*Unit)
    Design.Text(g,zoom.ToString("0.0",ScoutProfileData.Culture)+"×",11*Unit,WorkspaceSkin.Muted,new RectangleF(area.Right-45*Unit,key.Y+5*Unit,40*Unit,18*Unit),true);
   if(heatEnabled&&area.Width>=270*Unit)Design.Text(g,T("Heat: recorded position samples","Теплокарта: записанные позиции"),11*Unit,WorkspaceSkin.Gold,new RectangleF(area.X+10*Unit,key.Bottom+3*Unit,area.Width-20*Unit,20*Unit),true);
  }
  void DrawDeaths(Graphics g,RectangleF square,RectangleF area){
   if(world!=null){
    for(int i=ReplaySequence.AtOrBefore(demoDeaths,time);i>=0&&time-demoDeaths[i].Second<=8;i--){
     var entry=demoDeaths[i];var point=Project(entry.X.Value,entry.Y.Value,square);if(!area.Contains(point))continue;
     float radius=(smooth?5+Math.Max(0,2-(float)(time-entry.Second))*2:5)*Unit;
     using(var pen=new Pen(WorkspaceSkin.Danger,1.5f*Unit)){g.DrawLine(pen,point.X-radius,point.Y-radius,point.X+radius,point.Y+radius);g.DrawLine(pen,point.X+radius,point.Y-radius,point.X-radius,point.Y+radius);}
    }
    return;
   }
   if(deaths.Length==0)return;
   int now=(int)time;
   using(var pen=new Pen(WorkspaceSkin.Danger,1.5f*Unit))foreach(var death in deaths){
    if(death.Second<now-8)continue;
    if(death.Second>now)break;
    var pos=Project(death.X.Value,death.Y.Value,square);
    if(!area.Contains(pos))continue;
    float r=5*Unit;
    g.DrawLine(pen,pos.X-r,pos.Y-r,pos.X+r,pos.Y+r);g.DrawLine(pen,pos.X-r,pos.Y+r,pos.X+r,pos.Y-r);
   }
  }
  void DrawBonusEffects(Graphics g,RectangleF square,RectangleF area){
   for(int i=ReplaySequence.AtOrBefore(demoBonuses,time);i>=0&&time-demoBonuses[i].Second<2;i--){
    var entry=demoBonuses[i];var point=Project(entry.X.Value,entry.Y.Value,square);if(!area.Contains(point))continue;
    float age=(float)(time-entry.Second),radius=(smooth?8+age*5:9)*Unit;
    using(var pen=new Pen(Color.FromArgb(Math.Max(30,200-(int)(age*75)),WorkspaceSkin.Gold),1.5f*Unit))g.DrawEllipse(pen,point.X-radius,point.Y-radius,2*radius,2*radius);
   }
  }
  void DrawEventFocus(Graphics g,RectangleF square,RectangleF area){
   var entry=hoveredEvent??activeEvent;
   if(entry!=null&&entry.X.HasValue&&entry.Y.HasValue){
    var point=Project(entry.X.Value,entry.Y.Value,square);if(area.Contains(point)){
     using(var pen=new Pen(entry.Color,2*Unit))g.DrawEllipse(pen,point.X-12*Unit,point.Y-12*Unit,24*Unit,24*Unit);
    }
   }
  }
  bool Trail(Player p){
   return trails&&(trailScope==0||trailScope==1&&p.Team==3||trailScope==2&&p.Team==2||trailScope==3&&p==selected);
  }
  void DrawPlayers(Graphics g,RectangleF square,RectangleF viewport){
   if(sequence==null)return;
   for(int layer=0;layer<2;layer++)foreach(var track in positions.Tracks){
    Player p;if(!sequence.Players.TryGetValue(track.Slot,out p)||(p==selected)!=(layer==1))continue;
    var at=PointAt(track,p);if(Trail(p))DrawTrail(g,square,track,p,at);
    if(!showHeroes)continue;
    if(!at.HasValue)continue;
    var pixel=Project(at.Value.X,at.Value.Y,square);
    if(!viewport.Contains(pixel))continue;
    float radius=(p==selected?17f:12.5f)*Unit;
    var circle=new RectangleF(pixel.X-radius,pixel.Y-radius,2*radius,2*radius);
    if(p==selected||activeEvent!=null&&Math.Abs(time-activeEvent.Second)<=8&&(p==activeEvent.Actor||p==activeEvent.Target)){
     var glow=circle;glow.Inflate(4*Unit,4*Unit);
     using(var ink=new SolidBrush(Color.FromArgb(72,ReplayEntry.TeamColor(p.Team))))g.FillEllipse(ink,glow);
    }
    var saved=g.Save();
    using(var clip=new GraphicsPath()){
     clip.AddEllipse(circle);g.SetClip(clip,CombineMode.Intersect);
     var image=heroes.Get(p.Hero);
     if(image!=null){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(image,circle);}
     else ProfileVisuals.Portrait(g,null,circle,p.HeroName);
     if(selected!=null&&p!=selected&&(activeEvent==null||p!=activeEvent.Actor&&p!=activeEvent.Target))using(var shade=new SolidBrush(Color.FromArgb(32,WorkspaceSkin.Background)))g.FillEllipse(shade,circle);
    }
    g.Restore(saved);
    using(var outline=new Pen(ReplayEntry.TeamColor(p.Team),(p==selected?2.4f:1.5f)*Unit))g.DrawEllipse(outline,circle);
    hits.Add(new KeyValuePair<RectangleF,Player>(circle,p));
   }
  }
  void DrawTrail(Graphics g,RectangleF square,ReviewTrack track,Player p,PointF? now){
   int current=positions.Frame(time);
   int length=(int)Math.Ceiling((p==selected?45:12)/positions.Interval),first=Math.Max(0,current-length);
   int last=Math.Min(current,track.X.Length-1);if(last<first)return;
   var pens=new Pen[4];
   try{
    for(int i=0;i<pens.Length;i++)pens[i]=new Pen(Color.FromArgb((p==selected?45:24)+(p==selected?50:28)*i,ReplayEntry.TeamColor(p.Team)),(p==selected?2.1f:1.35f)*Unit);
    PointF? previous=null;
    for(int n=first;n<=last;n++){
     var next=track.At(n,positions.ResolutionX,positions.ResolutionY);
     if(previous.HasValue&&next.HasValue&&ReplayMovement.Continuous(previous.Value,next.Value,positions.Interval)&&
       !sequence.HasDeath(p,(n-1)*positions.Interval,n*positions.Interval)){
      var a=Project(previous.Value.X,previous.Value.Y,square);var b=Project(next.Value.X,next.Value.Y,square);
      int age=Math.Min(3,Math.Max(0,3-4*(current-n)/Math.Max(1,length)));
      g.DrawLine(pens[age],a,b);
     }
     previous=next;
    }
    if(now.HasValue&&previous.HasValue&&last==current&&now.Value!=previous.Value)
     g.DrawLine(pens[3],Project(previous.Value.X,previous.Value.Y,square),Project(now.Value.X,now.Value.Y,square));
   }finally{foreach(var pen in pens)if(pen!=null)pen.Dispose();}
  }
  internal void ZoomAt(Point at,int delta){
   if(positions==null||delta==0||!Viewport.Contains(at))return;
   float next=Math.Max(1,Math.Min(4,(zoomTimer.Enabled?targetZoom:zoom)*(float)Math.Pow(1.22,delta/120d)));if(Math.Abs(next-zoom)<.001)return;
   if(following&&ManualPan!=null)ManualPan();
   zoomAnchor=at;targetZoom=next;
   if(AnimateZoom&&SystemInformation.IsMenuAnimationEnabled){ApplyZoom(at,zoom+(next-zoom)*.36f);zoomTimer.Start();}else{zoomTimer.Stop();ApplyZoom(at,next);}
  }
  void ApplyZoom(Point at,float next){
   var before=Square();float ratio=next/zoom;zoom=next;
   var after=Square();
   offset=new PointF(offset.X+at.X-after.X-(at.X-before.X)*ratio,offset.Y+at.Y-after.Y-(at.Y-before.Y)*ratio);
   Clamp();Invalidate();
  }
  Player Hit(Point point){return hits.Where(pair=>pair.Key.Contains(point)).Select(pair=>pair.Value).LastOrDefault();}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);DetachWheel();wheelParent=Parent;if(wheelParent!=null)wheelParent.MouseWheel+=OnParentWheel;}
  void DetachWheel(){if(wheelParent!=null){wheelParent.MouseWheel-=OnParentWheel;wheelParent=null;}}
  protected override void OnParentChanged(EventArgs e){DetachWheel();zoomTimer.Stop();base.OnParentChanged(e);}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible)zoomTimer.Stop();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);DetachWheel();tooltip.Hide(this);}
  void OnParentWheel(object sender,MouseEventArgs e){
   if(Parent!=null&&!Focused)ZoomAt(PointToClient(Parent.PointToScreen(e.Location)),e.Delta);
  }
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);ZoomAt(e.Location,e.Delta);}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);
   if(e.Button!=MouseButtons.Left||!Viewport.Contains(e.Location))return;
   zoomTimer.Stop();Focus();down=lastDrag=e.Location;moved=false;pressed=true;Capture=true;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(pressed&&Capture&&zoom>1){
    if(Math.Abs(e.X-down.X)+Math.Abs(e.Y-down.Y)>4)moved=true;
    if(moved){
     if(following&&ManualPan!=null)ManualPan();
     offset=new PointF(offset.X+e.X-lastDrag.X,offset.Y+e.Y-lastDrag.Y);Clamp();lastDrag=e.Location;
     Cursor=Cursors.SizeAll;Invalidate();return;
    }
   }
   var p=Hit(e.Location);
   var item=WorldHit(e.Location);
   string tip=p==null?(item==null?"":WorldLabel(item)):p.HeroName+(string.IsNullOrWhiteSpace(p.Name)?"":" · "+p.Name);
   Cursor=p==null&&item==null?(zoom>1?Cursors.SizeAll:Cursors.Default):Cursors.Hand;
   if(tip!=lastTip){lastTip=tip;tooltip.SetToolTip(this,tip);}
  }
  protected override void OnMouseUp(MouseEventArgs e){
   if(pressed&&e.Button==MouseButtons.Left&&!moved){var p=Hit(e.Location);if(p!=null)Select(p);else {worldSelection=WorldHit(e.Location);selectionStatus=worldSelection==null?null:WorldLabel(worldSelection);if(WorldSelected!=null)WorldSelected(selectionStatus);Invalidate();}}
   pressed=false;Capture=false;base.OnMouseUp(e);
  }
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)pressed=false;}
  protected override void OnMouseDoubleClick(MouseEventArgs e){
   base.OnMouseDoubleClick(e);
   var p=Hit(e.Location);if(p==null||e.Button!=MouseButtons.Left)return;
   Select(p);zoom=Math.Max(zoom,1.65f);CenterSelected();Invalidate();
  }
  protected override void Dispose(bool disposing){
   if(disposing){DetachWheel();zoomTimer.Stop();zoomTimer.Dispose();heroes.Dispose();tooltip.Dispose();if(renderMap!=null)renderMap.Dispose();if(terrain!=null)terrain.Dispose();if(heatLayer!=null)heatLayer.Dispose();ClearScaledTerrain();}
   base.Dispose(disposing);
  }
 }
 sealed class ReplayPlayerCard:Control {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly ReviewAssets assets;
  readonly ProfileImages icons=new ProfileImages();
  readonly ToolTip tool=new ToolTip{InitialDelay=160};
  readonly List<KeyValuePair<RectangleF,string>> hints=new List<KeyValuePair<RectangleF,string>>();
  Player player;
  ReviewParticipant participant;
  ReplayEntry[] events=new ReplayEntry[0];
  ReviewSample snapshot;
  ReplayDemoData demo;
  ReplayDemoData.Actor demoActor;
  ReplayActorSample observed;
  long? economyDelta;
  string location;
  long[] recordedItems;
  ReplayEntry selectedEvent;
  long[] acquired=new long[0];
  int second=-1,currentEvent=-1,purchaseIndex=-1;
  string lastTip="";
  public ReplayPlayerCard(ReviewAssets assets){
   this.assets=assets;BackColor=WorkspaceSkin.Solid;DoubleBuffered=true;ResizeRedraw=true;
   AccessibleName=T("Selected hero at playback time","Выбранный герой на текущем времени");
  }
  public void Bind(Player p,MatchIntelligence data,ReplaySequence sequence,ReplayDemoData full=null){
   player=p;participant=data==null?null:data.Player(p);
   demo=full;demoActor=demo==null?null:demo.Find(p);observed=null;recordedItems=null;location=null;economyDelta=null;
   events=p==null||sequence==null?new ReplayEntry[0]:sequence.Entries.Where(e=>e.Actor==p||e.Target==p).ToArray();
   second=-1;currentEvent=-1;purchaseIndex=-1;acquired=new long[0];snapshot=null;selectedEvent=null;Invalidate();
  }
  public void ShowEvent(ReplayEntry entry){selectedEvent=entry;Invalidate();}
  public void SetLocation(string value){if(location==value)return;location=value;Invalidate();}
  public void SetTime(int value){
   if(second==value)return;second=value;
   var measure=participant==null?null:participant.Detail.Timeline.LastOrDefault(s=>s.Second<=value);
   int latest=ReplaySequence.AtOrBefore(events,value);
   int purchase=latest;while(purchase>=0&&events[purchase].Category!=ReplayCategory.Acquisition&&events[purchase].Category!=ReplayCategory.Sale)purchase--;
   if(purchase!=purchaseIndex){
    purchaseIndex=purchase;
    acquired=events.Take(purchase+1).Where(e=>e.Actor==player&&(e.Category==ReplayCategory.Acquisition||e.Category==ReplayCategory.Sale))
     .GroupBy(e=>e.Item).Select(g=>g.Last()).Where(e=>e.Category==ReplayCategory.Acquisition).OrderByDescending(e=>e.Second).Select(e=>e.Item).Take(12).ToArray();
   }
   var demoSample=demo==null?null:demo.ExactSample(demoActor,value);
   if(!ReferenceEquals(snapshot,measure)||currentEvent!=latest||observed!=demoSample){
    snapshot=measure;currentEvent=latest;observed=demoSample;recordedItems=observed==null||observed.Items==null?null:observed.Items.Where(id=>{var item=demo.RecordedItem(id,assets);return item!=null&&item.Shop;}).ToArray();assets.RequestIcons(recordedItems??acquired,demo);Invalidate();
    var before=observed==null?null:demo.ExactSample(demoActor,observed.Second-1);
    economyDelta=before!=null&&observed.Second-before.Second==1&&observed.Worth.HasValue&&before.Worth.HasValue?observed.Worth-before.Worth:null;
   }
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);hints.Clear();
   var g=e.Graphics;float u=DeviceDpi/96f,w=Width/u;g.ScaleTransform(u,u);g.SmoothingMode=SmoothingMode.AntiAlias;
   if(player==null){Design.Text(g,T("Select a hero","Выберите героя"),16,WorkspaceSkin.Muted,new RectangleF(12,12,w-24,25),true);return;}
   Color tone=ReplayEntry.TeamColor(player.Team);
   var portrait=new RectangleF(10,10,47,47);HeroArtResolver.Draw(g,player.Hero,player.HeroName,portrait,HeroArtSize.Medium);
   Design.Text(g,player.HeroName,17,tone,new RectangleF(62,8,w-70,25),true);
   string name=string.IsNullOrWhiteSpace(player.Name)?T("Player ","Игрок ")+(player.Slot+1):player.Name;
   Design.Text(g,name,11,WorkspaceSkin.Muted,new RectangleF(62,32,w-70,20));
   var stamp=new RectangleF(62,31,w-70,21);
   if(player.RankBadge.HasValue&&ScoutProfileData.RankStep(player.RankBadge).HasValue)
    hints.Add(new KeyValuePair<RectangleF,string>(stamp,name+" · "+ScoutView.Rank(player.RankBadge.Value)));
   else hints.Add(new KeyValuePair<RectangleF,string>(stamp,name+" · "+Patrons.Name(player.Team)));
   string rank=ScoutProfileData.RankStep(player.RankBadge).HasValue?" · "+ScoutView.Rank(player.RankBadge.Value):"";
   Design.Text(g,Patrons.Name(player.Team)+rank,10,tone,new RectangleF(62,49,w-67,17));
   if(observed!=null){
    string hp=ScoutProfileData.N(observed.Health)+" / "+ScoutProfileData.N(observed.MaxHealth)+" HP";
    Design.Text(g,hp,14,WorkspaceSkin.Teal,new RectangleF(11,68,w*.49f,24),true);
    string souls=ScoutProfileData.N(observed.Worth)+T(" souls"," душ");
    if(economyDelta.HasValue&&economyDelta.Value!=0)souls+=" ("+economyDelta.Value.ToString("+0;-0;0",ScoutProfileData.Culture)+")";
    Design.Text(g,souls,13,WorkspaceSkin.Gold,new RectangleF(w*.52f,68,w*.47f,24),true);
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(w*.52f,68,w*.47f,24),T("Recorded net worth · change since previous sample; unspent ","Записанная экономика · изменение к прошлому срезу; не потрачено ")+ScoutProfileData.N(observed.Souls)));
    string xy=location!=null?" · "+location:observed.X.HasValue&&observed.Y.HasValue?" · ("+Math.Round(observed.X.Value)+", "+Math.Round(observed.Y.Value)+")":"";
    string kda=ScoutProfileData.N(observed.Kills)+" / "+ScoutProfileData.N(observed.Deaths)+" / "+ScoutProfileData.N(observed.Assists);
    Design.Text(g,ReviewReplayPane.Format(observed.Second)+" · "+kda+xy,11,WorkspaceSkin.Muted,new RectangleF(11,94,w-22,17));
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(11,94,w-22,17),ReviewReplayPane.Format(observed.Second)+" · "+kda+xy));
   }else if(snapshot==null)Design.Text(g,T("No stat sample yet","На этот момент нет среза"),12,WorkspaceSkin.Muted,new RectangleF(11,69,w-22,23));
   else{
    string souls=ScoutProfileData.N(snapshot.Souls)+" "+T("souls","душ");
    string kda=ScoutProfileData.N(snapshot.Kills)+" / "+ScoutProfileData.N(snapshot.Deaths)+" / "+ScoutProfileData.N(snapshot.Assists);
    Design.Text(g,souls,16,WorkspaceSkin.Teal,new RectangleF(11,68,w*.44f,24),true);
    Design.Text(g,kda,14,WorkspaceSkin.Text,new RectangleF(w*.49f,70,w*.48f,22),true);
    Design.Text(g,T("Sample ","Срез ")+ReviewReplayPane.Format(snapshot.Second),10,WorkspaceSkin.Muted,new RectangleF(11,94,w-22,17));
   }
   var visibleItems=recordedItems??acquired;
   for(int i=0;i<Math.Min(visibleItems.Length,(int)((w-22)/25));i++){
    long item=visibleItems[i];var box=new RectangleF(11+i*25,113,22,22);
    var icon=icons.Get(demo==null?Path.Combine(HudAdvice.IconFolder,item+".png"):demo.ItemIconPath(item,assets));
    if(icon!=null)g.DrawImage(icon,box);
    else{
     Theme.Fill(g,WorkspaceSkin.Elevated,box,4);Design.Text(g,"?",12,WorkspaceSkin.Muted,new RectangleF(box.X+5,box.Y+2,16,19),true);
    }
    var entry=demo!=null?demo.RecordedItem(item,assets):assets.Get(item);
    hints.Add(new KeyValuePair<RectangleF,string>(box,(entry==null?T("Unidentified recorded item","Неопознанный предмет в записи"):entry.Name)+" · ID "+item+(icon==null?"\n"+T("Icon unavailable in local assets","Иконка отсутствует в локальных ресурсах"):"")));
   }
   if(visibleItems.Length==0)Design.Text(g,recordedItems==null?T("No known purchases yet","Пока нет известных покупок"):T("No recognized shop items in sample","В срезе нет известных предметов"),10,WorkspaceSkin.Muted,new RectangleF(11,115,w-22,20));
   if(observed!=null&&observed.Items!=null){var unknown=observed.Items.Where(id=>demo.RecordedItem(id,assets)==null).ToArray();if(unknown.Length>0)hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(11,134,w-22,10),T("Unclassified recorded IDs: ","Неклассифицированные ID записи: ")+string.Join(", ",unknown)));}
   if(selectedEvent!=null||currentEvent>=0){
    var item=selectedEvent??events[currentEvent];string text=ReviewReplayPane.Format(item.Second)+"  "+item.Label(id=>demo==null?assets.Get(id):demo.RecordedItem(id,assets));
    Design.Text(g,text,10,item.Color,new RectangleF(11,143,w-22,21));
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(11,141,w-22,23),text));
   }
   var history=events.Take(Math.Max(0,purchaseIndex+1)).Where(item=>item.Category==ReplayCategory.Acquisition||item.Category==ReplayCategory.Sale).Reverse().Take(2).ToArray();
   for(int i=0;i<history.Length;i++){
    var item=history[i];float y=168+i*22;var image=icons.Get(demo==null?Path.Combine(HudAdvice.IconFolder,item.Item+".png"):demo.ItemIconPath(item.Item,assets));
    if(image!=null)g.DrawImage(image,11,y,18,18);else Design.Text(g,"?",11,WorkspaceSkin.Muted,new RectangleF(13,y,16,18),true);
    string label=ReviewReplayPane.Format(item.Second)+" · "+item.Label(id=>demo==null?assets.Get(id):demo.RecordedItem(id,assets));
    Design.Text(g,label,11,item.Color,new RectangleF(35,y,w-45,21));
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(10,y,w-20,21),label));
   }
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);float u=DeviceDpi/96f;
   var tip=hints.Where(h=>h.Key.Contains(e.X/u,e.Y/u)).Select(h=>h.Value).FirstOrDefault()??"";
   if(tip!=lastTip){lastTip=tip;tool.SetToolTip(this,tip);}
  }
  protected override void Dispose(bool disposing){if(disposing){icons.Dispose();tool.Dispose();}base.Dispose(disposing);}
 }
}
