using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ReplayTimeline:Control {
  sealed class Marker {public RectangleF Box;public ReplayEntry[] Events;}
  readonly ToolTip tool=new ToolTip{InitialDelay=170};
  readonly Func<long,ReviewItem> catalogue;
  readonly List<Marker> markers=new List<Marker>();
  ReplayEntry[] events=new ReplayEntry[0];
  Bitmap backdrop;
  int duration,second,focusMarker=-1;
  bool drag;
  bool selecting;
  int? rangeStart,rangeEnd;
  ReplayClash[] clashes=new ReplayClash[0];
  string hover="";
  float ScaleUnit{get{return DeviceDpi/96f;}}
  float LeftAxis{get{return 102*ScaleUnit;}}
  float RightAxis{get{return Math.Max(LeftAxis+1,Width-15*ScaleUnit);}}
  public int Value{get{return second;}}
  public int Maximum{get{return duration;}}
  public event Action<int> Seek;
  public event Action<ReplayEntry> EventSelected;
  public event Action<ReplayEntry> EventHovered;
  public event Action<int?,int?> RangeChanged;
  public int? RangeStart{get{return rangeStart.HasValue&&rangeEnd.HasValue?Math.Min(rangeStart.Value,rangeEnd.Value):(int?)null;}}
  public int? RangeEnd{get{return rangeStart.HasValue&&rangeEnd.HasValue?Math.Max(rangeStart.Value,rangeEnd.Value):(int?)null;}}
  public ReplayTimeline(Func<long,ReviewItem> catalogue){
   this.catalogue=catalogue;Dock=DockStyle.Bottom;Height=138;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;
   AccessibleName=L.Choose("Replay time and event markers","Время повтора и события");
  }
  public void Bind(int length,ReplayEntry[] filtered){
   if(duration==length&&ReferenceEquals(events,filtered))return;
   duration=Math.Max(0,length);events=filtered;second=Math.Min(second,duration);focusMarker=-1;InvalidateLayer();
  }
  public void SetValue(int value){
   value=Math.Max(0,Math.Min(duration,value));
   if(value==second)return;
   float before=X(second);second=value;float after=X(second);
   Invalidate(new Rectangle((int)before-4,0,9,Height));
   Invalidate(new Rectangle((int)after-4,0,9,Height));
  }
  float X(double time){return LeftAxis+(RightAxis-LeftAxis)*(float)(time/Math.Max(1,duration));}
  int Time(int x){return Math.Max(0,Math.Min(duration,(int)Math.Round((x-LeftAxis)/(RightAxis-LeftAxis)*duration)));}
  public void RefreshLabels(){InvalidateLayer();}
  public void SetClashes(ReplayClash[] value){clashes=value??new ReplayClash[0];InvalidateLayer();}
  public void ClearRange(){rangeStart=rangeEnd=null;Invalidate();if(RangeChanged!=null)RangeChanged(null,null);}
  public void SelectRange(int from,int to){rangeStart=Math.Max(0,Math.Min(duration,from));rangeEnd=Math.Max(0,Math.Min(duration,to));Invalidate();if(RangeChanged!=null)RangeChanged(RangeStart,RangeEnd);}
  void InvalidateLayer(){if(backdrop!=null){backdrop.Dispose();backdrop=null;}Invalidate();}
  protected override void OnResize(EventArgs e){base.OnResize(e);InvalidateLayer();}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   if(Width<1||Height<1)return;
   if(backdrop==null)Build();
   e.Graphics.DrawImageUnscaled(backdrop,0,0);
   if(duration<=0)return;
   if(RangeStart.HasValue){using(var shade=new SolidBrush(Color.FromArgb(50,WorkspaceSkin.Teal)))e.Graphics.FillRectangle(shade,X(RangeStart.Value),0,Math.Max(1,X(RangeEnd.Value)-X(RangeStart.Value)),Height-22*ScaleUnit);}
   float x=X(second);
   using(var pen=new Pen(WorkspaceSkin.Text,1.3f))e.Graphics.DrawLine(pen,x,5*ScaleUnit,x,Height-22*ScaleUnit);
   using(var b=new SolidBrush(WorkspaceSkin.Text))e.Graphics.FillEllipse(b,x-3,5*ScaleUnit,6,6);
  }
  void Build(){
   markers.Clear();backdrop=new Bitmap(Width,Height);
   using(var g=Graphics.FromImage(backdrop)){
    g.Clear(WorkspaceSkin.Solid);g.SmoothingMode=SmoothingMode.AntiAlias;
    bool world=events.Any(e=>e.Category==ReplayCategory.World);
    int bands=world?6:5;float unit=ScaleUnit,row=(Height-25*unit)/bands;
    foreach(var clash in clashes){using(var ink=new SolidBrush(Color.FromArgb(40,WorkspaceSkin.Gold)))g.FillRectangle(ink,X(clash.Start),0,Math.Max(2,X(clash.End)-X(clash.Start)),Height-24*unit);}
    string[] names={L.Choose("Enemy kills","Убийства"),L.Choose("Other deaths","Прочие смерти"),ReplayEntry.CategoryName(ReplayCategory.Objective),ReplayEntry.CategoryName(ReplayCategory.Acquisition),ReplayEntry.CategoryName(ReplayCategory.Sale),ReplayEntry.CategoryName(ReplayCategory.World)};
    for(int i=0;i<bands;i++){
     float y=5*unit+i*row;
     using(var pen=new Pen(WorkspaceSkin.Elevated))g.DrawLine(pen,LeftAxis,y+row/2,RightAxis,y+row/2);
     Design.Text(g,names[i],11*unit,WorkspaceSkin.Muted,new RectangleF(8*unit,y+2*unit,LeftAxis-12*unit,row));
    }
    var groups=events.GroupBy(e=>new{Band=e.Category==ReplayCategory.Combat?(e.Kill?0:1):(int)e.Category+1,Cell=(int)((X(e.Second)-LeftAxis)/(13*unit))});
    foreach(var group in groups){
     var members=group.ToArray();float x=Math.Min(RightAxis,LeftAxis+(group.Key.Cell+.5f)*13*unit),y=5*unit+group.Key.Band*row+row/2;
     var rect=new RectangleF(x-5*unit,y-6*unit,10*unit,12*unit);
     using(var b=new SolidBrush(members[0].Color)){
      if(group.Key.Band==0)g.FillEllipse(b,rect.X+2*unit,rect.Y+3*unit,6*unit,6*unit);
      else if(group.Key.Band==1){g.FillRectangle(b,x-4*unit,y-unit,8*unit,2*unit);g.FillRectangle(b,x-unit,y-4*unit,2*unit,8*unit);}
      else if(group.Key.Band==2)g.FillPolygon(b,new[]{new PointF(x,y-4*unit),new PointF(x+4*unit,y),new PointF(x,y+4*unit),new PointF(x-4*unit,y)});
      else g.FillRectangle(b,x-2*unit,y-3*unit,4*unit,6*unit);
      if(members.Length>1)g.FillRectangle(b,x-4*unit,y+5*unit,8*unit,1*unit);
     }
     markers.Add(new Marker{Box=rect,Events=members});
    }
    int tickWidth=(int)(RightAxis-LeftAxis);
    int ticks=Math.Max(2,Math.Min(8,tickWidth/(int)(70*unit)));
    for(int i=0;i<=ticks;i++){
     int t=duration*i/ticks;float x=X(t);
     float left=Math.Min(Width-40*unit,Math.Max(LeftAxis-10*unit,x-16*unit));
     Design.Text(g,ReviewReplayPane.Format(t),10*unit,WorkspaceSkin.Muted,new RectangleF(left,Height-19*unit,40*unit,18*unit));
    }
   }
  }
  Marker Hit(Point at){return markers.FirstOrDefault(m=>m.Box.Contains(at));}
  void Choose(int value){if(Seek!=null)Seek(value);}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);if(e.Button==MouseButtons.Right){ClearRange();return;}if(e.Button!=MouseButtons.Left||duration<=0||e.X<LeftAxis-6*ScaleUnit)return;
   if((ModifierKeys&Keys.Shift)!=0){selecting=true;Capture=true;rangeStart=rangeEnd=Time(e.X);Invalidate();return;}
   Focus();var hit=Hit(e.Location);
   if(hit==null){drag=true;Capture=true;Choose(Time(e.X));}
   else{
    int index=markers.IndexOf(hit);
    var after=focusMarker==index?hit.Events.FirstOrDefault(item=>item.Second>second):null;
    focusMarker=index;var selected=after??hit.Events[0];if(EventSelected!=null)EventSelected(selected);else Choose(selected.Second);
   }
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(selecting&&Capture){rangeEnd=Time(e.X);Invalidate();return;}
   if(drag&&Capture){Choose(Time(e.X));return;}
   var hit=Hit(e.Location);Cursor=hit!=null||e.X>=LeftAxis?Cursors.Hand:Cursors.Default;
   string text=hit==null?"":string.Join("\n",hit.Events.Take(3).Select(x=>ReviewReplayPane.Format(x.Second)+" · "+x.Label(catalogue)));
   if(hit!=null&&hit.Events.Length>3)text+="\n"+L.Choose("More events in journal","Другие события в журнале");
   if(hover!=text){hover=text;tool.SetToolTip(this,text);if(EventHovered!=null)EventHovered(hit==null?null:hit.Events[0]);}
  }
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover="";tool.Hide(this);if(EventHovered!=null)EventHovered(null);}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(selecting){selecting=false;if(RangeChanged!=null)RangeChanged(RangeStart,RangeEnd);}drag=false;Capture=false;}
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){drag=false;selecting=false;}}
  protected override bool IsInputKey(Keys key){return key==Keys.Left||key==Keys.Right||key==Keys.Home||key==Keys.End||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);
   switch(e.KeyCode){case Keys.Left:Choose(second-5);break;case Keys.Right:Choose(second+5);break;
    case Keys.Home:Choose(0);break;case Keys.End:Choose(duration);break;default:return;}
   e.Handled=true;
  }
  protected override void Dispose(bool disposing){if(disposing){if(backdrop!=null)backdrop.Dispose();tool.Dispose();}base.Dispose(disposing);}
 }
 sealed class ReplayJournal:Control {
  readonly ReviewAssets assets;
  public ReplayDemoData Demo;
  readonly HeroImages images=new HeroImages();
  readonly ProfileImages icons=new ProfileImages();
  readonly ToolTip tool=new ToolTip{InitialDelay=180};
  readonly ScrollRail rail=new ScrollRail();
  ReplayEntry[] events=new ReplayEntry[0];
  int first,current=-1,cursor=-1;
  string lastTip="";
  float Unit{get{return DeviceDpi/96f;}}
  int Row{get{return (int)(38*Unit);}}
  int Heading{get{return (int)(33*Unit);}}
  int Count{get{return Math.Max(1,(Height-Heading)/Math.Max(1,Row));}}
  public int RenderedRows{get;private set;}
  public event Action<int> Seek;
  public event Action<ReplayEntry> EventSelected;
  public ReplayJournal(ReviewAssets assets){
   this.assets=assets;BackColor=WorkspaceSkin.Solid;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;
   AccessibleName=L.Choose("Replay event journal","Журнал событий повтора");
   Controls.Add(rail);rail.Seek+=n=>{first=n;RefreshView();};
  }
  public void Bind(ReplayEntry[] filtered,int second){
   events=filtered;lastTip="";tool.Hide(this);cursor=-1;current=-1;first=0;SetTime(second,true);RefreshView();
  }
  public void SetTime(int second,bool reveal){
   int next=ReplaySequence.AtOrBefore(events,second);
   if(current==next&&!reveal)return;
   current=next;
   if(reveal||current>=0&&current>=first+Count)first=Math.Max(0,current-Count/2);
   RefreshView();
  }
  void RefreshView(){
   int maximum=Math.Max(0,events.Length-Count);
   first=Math.Max(0,Math.Min(first,maximum));
   rail.SetRange(maximum,Count,first);Invalidate();
  }
  protected override void OnResize(EventArgs e){
   base.OnResize(e);
   if(rail==null)return;
   rail.SetBounds(Math.Max(0,Width-9),Heading,7,Math.Max(1,Height-Heading-4));RefreshView();
  }
  string Label(ReplayEntry entry){return entry.Label(id=>Demo==null?assets.Get(id):Demo.RecordedItem(id,assets));}
  string Identity(Player p){return p==null?"":p.HeroName+" · "+(string.IsNullOrWhiteSpace(p.Name)?
   L.Choose("Player ","Игрок ")+(p.Slot+1):p.Name);}
  string Tip(ReplayEntry entry){
   string source=entry.Demo==null?L.Choose("Match metadata","Метаданные матча"):entry.Demo.Evidence==0?L.Choose("Recorded in demo","Записано в демо"):L.Choose("Derived from recorded observations","Вычислено из наблюдений записи");
   return string.Join("\n",new[]{Label(entry),Identity(entry.Actor),Identity(entry.Target),source}.Where(v=>v.Length>0).Distinct());
  }
  void Icon(Graphics g,Player p,long item,float x,float y){
   if(p==null&&item==0)return;
   var box=new RectangleF(x,y,23*Unit,23*Unit);
   if(item!=0){
    var img=icons.Get(Demo==null?Path.Combine(HudAdvice.IconFolder,item+".png"):Demo.ItemIconPath(item,assets));
    if(img!=null)g.DrawImage(img,box);else{Theme.Fill(g,WorkspaceSkin.Elevated,box,3);Design.Text(g,"?",12*Unit,WorkspaceSkin.Muted,new RectangleF(box.X+5*Unit,box.Y+2*Unit,box.Width-6*Unit,box.Height),true);}
    return;
   }
   ProfileVisuals.Portrait(g,images.Get(p.Hero),box,p.HeroName);
   using(var pen=new Pen(ReplayEntry.TeamColor(p.Team)))g.DrawRectangle(pen,Rectangle.Round(box));
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   Design.Text(g,L.Choose("Event journal","Журнал событий"),14*Unit,WorkspaceSkin.Text,new RectangleF(10*Unit,8*Unit,Width-18*Unit,23*Unit),true);
   if(events.Length==0)Design.Text(g,L.Choose("No events in this view","Нет событий в этой выборке"),11*Unit,WorkspaceSkin.Muted,new RectangleF(10*Unit,Heading+8*Unit,Width-20*Unit,21*Unit));
   RenderedRows=0;
   for(int i=first;i<Math.Min(events.Length,first+Count+1);i++){
    var entry=events[i];float y=Heading+(i-first)*Row;
    if(y>=Height)break;
    RenderedRows++;
    var box=new RectangleF(4*Unit,y+1,Width-14*Unit,Row-2);
    if(i==cursor||i==current)Theme.Fill(g,WorkspaceSkin.Elevated,box,5*Unit);
    using(var brush=new SolidBrush(entry.Color))g.FillRectangle(brush,box.X,box.Y+6*Unit,2*Unit,box.Height-12*Unit);
    Design.Text(g,ReviewReplayPane.Format(entry.Second),10*Unit,entry.Color,new RectangleF(10*Unit,y+11*Unit,36*Unit,18*Unit),true);
    float x=52*Unit;
    if(entry.Actor!=null){Icon(g,entry.Actor,0,x,y+6*Unit);x+=27*Unit;}
    if(entry.Item!=0&&Width>=280*Unit){Icon(g,null,entry.Item,x,y+6*Unit);x+=27*Unit;}
    if(entry.Target!=null&&Width>=302*Unit){Icon(g,entry.Target,0,x,y+6*Unit);x+=27*Unit;}
    Design.Text(g,Label(entry),11*Unit,WorkspaceSkin.Text,new RectangleF(x,y+10*Unit,Math.Max(1,Width-x-14*Unit),22*Unit));
   }
  }
  int RowAt(int y){int row=y<Heading?-1:first+(y-Heading)/Math.Max(1,Row);return row>=0&&row<events.Length?row:-1;}
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);int at=RowAt(e.Y);
   if(cursor==at)return;cursor=at;Cursor=at<0?Cursors.Default:Cursors.Hand;Invalidate();
   string text=at<0?"":Tip(events[at]);if(lastTip!=text){lastTip=text;tool.SetToolTip(this,text);}
  }
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);cursor=-1;Invalidate();}
  protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);int at=RowAt(e.Y);if(at>=0&&e.Button==MouseButtons.Left){Focus();Choose(events[at]);}}
  void Choose(ReplayEntry entry){if(EventSelected!=null)EventSelected(entry);else if(Seek!=null)Seek(entry.Second);}
  protected override bool IsInputKey(Keys key){return key==Keys.Up||key==Keys.Down||key==Keys.Enter||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);if(events.Length==0)return;
   if(e.KeyCode==Keys.Enter){
    if(cursor>=0)Choose(events[cursor]);
   }else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){
    cursor=cursor<0?Math.Max(first,current):Math.Max(0,Math.Min(events.Length-1,cursor+(e.KeyCode==Keys.Up?-1:1)));
    if(cursor<first)first=cursor;
    if(cursor>=first+Count)first=cursor-Count+1;
    RefreshView();
   }else return;
   e.Handled=true;
  }
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);first-=e.Delta/120*3;RefreshView();}
  protected override void Dispose(bool disposing){if(disposing){images.Dispose();icons.Dispose();tool.Dispose();}base.Dispose(disposing);}
 }
}
