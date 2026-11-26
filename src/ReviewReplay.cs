using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed class ReviewMapIdentity {public long Match;public int Build;}
 sealed class ReviewMapResource:IDisposable {
  static readonly object cacheWrite=new object();
  public Bitmap Image;
  public int Build;
  public double Radius;
  public PointF[][] Lanes;
  public PointF[] Objectives;
  public PointF Map(double x,double y,RectangleF square){
   return new PointF(square.X+(float)((.5+x/(2*Radius))*square.Width),
    square.Y+(float)((.5-y/(2*Radius))*square.Height));
  }
  public static ReviewMapResource Load(long match,int knownBuild,bool online,CancellationToken token){
   string cache=Path.Combine(SettingsManager.Folder,"match-intelligence","maps");
   string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","replay-local");
   if(knownBuild<=0){
    var record=ArchiveTransport.Read<ReviewMapIdentity>(Path.Combine(cache,"match-"+match+".json"),4096)??
     ArchiveTransport.Read<ReviewMapIdentity>(Path.Combine(local,"match-"+match+".json"),4096);
    if(record!=null&&record.Match==match)knownBuild=record.Build;
    else if(online){
     knownBuild=ReplayDemoHeader.Fetch(match,token);
     if(knownBuild>0)try{ArchiveTransport.Write(Path.Combine(cache,"match-"+match+".json"),new ReviewMapIdentity{Match=match,Build=knownBuild});}
     catch(IOException){}catch(UnauthorizedAccessException){}
    }
   }
   if(knownBuild<5000||knownBuild>20000)return null;
   string name="map-"+knownBuild;
   string cached=Path.Combine(cache,name),bundled=Path.Combine(local,name);
   var result=Read(cached,knownBuild)??Read(bundled,knownBuild);
   if(result!=null||!online)return result;
   var raw=Json.Obj(ArchiveTransport.Get("/v1/assets/map?client_version="+knownBuild,token));
   var url=Json.Str(Json.Obj(Json.Get(raw,"images")),"minimap");
   Uri image;
   if(!Uri.TryCreate(url,UriKind.Absolute,out image)||image.Scheme!="https"||image.Host!="assets-bucket.deadlock-api.com"||
    image.UserInfo.Length!=0||!image.IsDefaultPort||!image.AbsolutePath.StartsWith("/assets-api-res/images/maps/",StringComparison.Ordinal))return null;
   var bytes=ArchiveTransport.Download(image,token,3*1024*1024);
   token.ThrowIfCancellationRequested();
   using(var memory=new MemoryStream(bytes))using(var source=System.Drawing.Image.FromStream(memory,true,true)){
    if(source.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid||source.Width!=source.Height||source.Width<128||source.Width>4096)return null;
    result=Make(knownBuild,raw,new Bitmap(source));
   }
   if(result!=null)try{
    lock(cacheWrite){
     Directory.CreateDirectory(cache);
     string temp=cached+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
      File.WriteAllBytes(temp,bytes);
      if(File.Exists(cached+".png"))File.Replace(temp,cached+".png",null);else File.Move(temp,cached+".png");
      ArchiveTransport.Write(cached+".json",raw);
     }finally{if(File.Exists(temp))File.Delete(temp);}
     foreach(var file in new DirectoryInfo(cache).EnumerateFiles("map-*.png").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(12)){
      File.Delete(Path.ChangeExtension(file.FullName,".json"));file.Delete();
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   return result;
  }
  static ReviewMapResource Read(string path,int version){
   try{
    string config=path+".json";
    if(!File.Exists(config)||new FileInfo(config).Length>1024*1024||
     !File.Exists(path+".png")||new FileInfo(path+".png").Length>3*1024*1024)return null;
    var metadata=Json.Obj(ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(config)));
    using(var image=System.Drawing.Image.FromFile(path+".png")){
     if(image.Width<128||image.Width>4096||image.Width!=image.Height)return null;
     return Make(version,metadata,new Bitmap(image));
    }
   }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(IOException){return null;}
  }
  static ReviewMapResource Make(int version,Dictionary<string,object> data,Bitmap art){
   var radius=MatchIntelligence.DecimalField(data,"radius");
   if(!(radius>=4096&&radius<=32768)){art.Dispose();return null;}
   var lanes=(Json.Get(data,"zipline_paths") as object[]??new object[0]).Select(Json.Obj).Select(row=>{
    var origin=Json.Get(row,"origin") as object[]??new object[0];
    var knots=Json.Get(row,"P0_points") as object[]??new object[0];
    double ox,oy;
    if(origin.Length<2||!D(Convert.ToString(origin[0],CultureInfo.InvariantCulture),out ox)||
     !D(Convert.ToString(origin[1],CultureInfo.InvariantCulture),out oy))return new PointF[0];
    var points=new List<PointF>();
    foreach(var knot in knots.Take(160)){
     var coordinates=knot as object[];
     var words=coordinates==null?Convert.ToString(knot).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries):
      coordinates.Select(v=>Convert.ToString(v,CultureInfo.InvariantCulture)).ToArray();
     double x,y;
     if(words.Length>=2&&D(words[0],out x)&&D(words[1],out y))points.Add(new PointF((float)(x+ox),(float)(y+oy)));
    }
    return points.ToArray();
   }).Where(p=>p.Length>1).Take(4).ToArray();
   // Public objective positions are icon anchors. Offset by half the icon's supplied
   // ten-percent map footprint to use centers consistently with the minimap.
   var objectives=Json.Obj(Json.Get(data,"objective_positions")).Values.Select(Json.Obj).Select(row=>new{
    X=MatchIntelligence.DecimalField(row,"left_relative"),Y=MatchIntelligence.DecimalField(row,"top_relative")
   }).Where(p=>p.X.HasValue&&p.Y.HasValue).Take(40).Select(p=>new PointF((float)(p.X.Value+.05),(float)(p.Y.Value+.05))).ToArray();
   return new ReviewMapResource{Build=version,Radius=radius.Value,Image=art,Lanes=lanes,Objectives=objectives};
  }
  static bool D(string s,out double value){return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!double.IsNaN(value)&&!double.IsInfinity(value);}
  public void Dispose(){if(Image!=null)Image.Dispose();}
 }
 sealed class ReviewReplayPane:Panel {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly Settings settings;
  readonly ReplaySurface map;
  readonly RangeSlider slider=new RangeSlider{Dock=DockStyle.Fill,Minimum=0,Maximum=1};
  readonly Label clock=new Label{Dock=DockStyle.Right,Width=132,TextAlign=ContentAlignment.MiddleCenter,ForeColor=WorkspaceSkin.Text};
  readonly Label coverage=new Label{Dock=DockStyle.Top,Height=30,Padding=new Padding(14,6,0,0),ForeColor=WorkspaceSkin.Muted,AutoEllipsis=true};
  readonly Button play,previous,next,details;
  readonly ArchiveFilter speed=new ArchiveFilter{Width=75};
  readonly CheckBox trails=new CheckBox{AutoSize=true,Checked=true,ForeColor=WorkspaceSkin.Muted,Margin=new Padding(12)};
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=80};
  readonly Stopwatch elapsed=new Stopwatch();
  MatchSummary summary;
  MatchIntelligence data;
  ReviewPositions positions;
  CancellationTokenSource loadMap;
  bool settingClock;
  bool mapChecked;
  double anchor;
  int[] times=new int[0];
  public event Action<Player> PlayerSelected,OpenDetails;
  public ReviewReplayPane(Settings settings,ReviewAssets assets){
   this.settings=settings;DoubleBuffered=true;BackColor=WorkspaceSkin.Background;
   map=new ReplaySurface(assets){Dock=DockStyle.Fill};
   var controls=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,BackColor=WorkspaceSkin.Solid,Padding=new Padding(10,2,12,4)};
   previous=Add(controls,"◀",()=>Jump(-1));previous.AccessibleName=T("Previous event","Предыдущее событие");
   play=Add(controls,T("Play","Старт"),Toggle);
   next=Add(controls,"▶",()=>Jump(1));next.AccessibleName=T("Next event","Следующее событие");
   speed.Fill(0,new[]{"1×","2×","4×","8×"});speed.AccessibleName=T("Playback speed","Скорость воспроизведения");
   speed.SelectedIndexChanged+=(s,e)=>{if(timer.Enabled){anchor=slider.Value;elapsed.Restart();}};controls.Controls.Add(speed);
   trails.Text=T("Trails","Маршруты");trails.CheckedChanged+=(s,e)=>map.ShowTrails(trails.Checked);controls.Controls.Add(trails);
   details=Add(controls,T("Player stats","Статистика игрока"),()=>{if(map.Selected!=null&&OpenDetails!=null)OpenDetails(map.Selected);});
   var timeline=new Panel{Dock=DockStyle.Bottom,Height=42,BackColor=WorkspaceSkin.Solid};timeline.Controls.Add(slider);timeline.Controls.Add(clock);
   Controls.Add(map);Controls.Add(timeline);Controls.Add(controls);Controls.Add(coverage);
   map.Changed+=p=>{details.Enabled=p!=null;if(PlayerSelected!=null)PlayerSelected(p);};
   map.StatusChanged+=UpdateCoverage;
   timer.Tick+=(s,e)=>{
    int t=(int)(anchor+elapsed.Elapsed.TotalSeconds*(1<<speed.SelectedIndex));
    SetSecond(t,false);if(t>=slider.Maximum)Pause();
   };
   slider.ValueChanged+=(s,e)=>{
    if(!settingClock&&timer.Enabled){anchor=slider.Value;elapsed.Restart();}
    map.SetSecond(slider.Value);Clock();
   };
  }
  static Button Add(FlowLayoutPanel panel,string text,Action click){
   var button=new Button{Text=text,AutoSize=true,Margin=new Padding(3)};WorkspaceSkin.ButtonStyle(button);
   button.Click+=(s,e)=>click();panel.Controls.Add(button);return button;
  }
  public void SetMatch(MatchSummary summary,MatchIntelligence data,ReviewPositions positions,Player selected){
   bool changed=this.summary==null||this.summary.MatchId!=summary.MatchId;
   if(changed){Pause();CancelMap();map.SetMap(null);mapChecked=false;}
   this.summary=summary;this.data=data;this.positions=positions;
   slider.Maximum=(int)(summary.DurationSeconds??(data==null?0:data.Duration));
   if(changed)SetSecond(0,false);
   times=data==null?new int[0]:data.Moments.Select(e=>e.Second).Distinct().OrderBy(t=>t).ToArray();
   map.SetMatch(summary,data,positions,selected);map.SetSecond(slider.Value);
   Clock();UpdateCoverage();LoadMap();
  }
  void UpdateCoverage(){
   bool has=positions!=null&&positions.Tracks.Length>0;
   slider.Enabled=play.Enabled=has;
   previous.Enabled=next.Enabled=has&&times.Length>0;details.Enabled=map.Selected!=null;
   if(!has)coverage.Text=T("No recorded paths loaded for this match","Записи перемещений этого матча не загружены");
   else coverage.Text=positions.Tracks.Length+"/"+summary.Players.Length+T(" recorded paths · "," записанных маршрутов · ")+
    positions.Interval.ToString("0.##",ScoutProfileData.Culture)+T(" s samples"," с между замерами")+
    (map.MapBuild>0?"  ·  "+T("Map build ","Карта версии ")+map.MapBuild:"  ·  "+T("Coordinate grid · exact map unavailable","Координатная сетка · версия карты неизвестна"));
  }
  void SetSecond(int second,bool seek){
   settingClock=!seek;slider.Value=Math.Max(0,Math.Min(slider.Maximum,second));settingClock=false;
  }
  void Clock(){clock.Text=Format(slider.Value)+" / "+Format(slider.Maximum);}
  public static string Format(int t){return (t/60).ToString("00")+":"+(t%60).ToString("00");}
  void Jump(int direction){
   var choice=direction<0?times.Reverse().Where(t=>t<slider.Value):times.Where(t=>t>slider.Value);
   int? value=choice.Select(t=>(int?)t).FirstOrDefault();
   if(value.HasValue)SetSecond(value.Value,true);
  }
  void Toggle(){
   if(timer.Enabled){Pause();return;}
   if(!slider.Enabled)return;
   if(slider.Value==slider.Maximum)SetSecond(0,false);
   anchor=slider.Value;elapsed.Restart();timer.Start();play.Text=T("Pause","Пауза");
  }
  void Pause(){timer.Stop();elapsed.Stop();if(play!=null)play.Text=T("Play","Старт");}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){Pause();CancelMap();}}
  protected override void OnParentChanged(EventArgs e){base.OnParentChanged(e);if(Parent==null){Pause();CancelMap();}else LoadMap();}
  void CancelMap(){var pending=loadMap;loadMap=null;if(pending!=null)pending.Cancel();}
  async void LoadMap(){
   long id;
   if(summary==null||Parent==null||positions==null||loadMap!=null||mapChecked||map.MapBuild>0||!long.TryParse(summary.MatchId,out id))return;
   var job=new CancellationTokenSource();loadMap=job;var token=job.Token;
   ReviewMapResource result=null;
   int build=data==null?0:data.ClientBuild;
   bool online=settings!=null&&settings.Scout.Network;
   try{
    result=await Task.Run(()=>ReviewMapResource.Load(id,build,online,token),token);
    if(loadMap==job&&!IsDisposed&&!token.IsCancellationRequested){mapChecked=true;map.SetMap(result);result=null;UpdateCoverage();}
   }catch(OperationCanceledException){}catch(Exception){}
   finally{if(result!=null)result.Dispose();if(loadMap==job)loadMap=null;job.Dispose();}
  }
  protected override void Dispose(bool disposing){if(disposing){Pause();CancelMap();timer.Dispose();}base.Dispose(disposing);}
 }
 sealed class ReplaySurface:Control {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly HeroImages heroes=new HeroImages();
  readonly ProfileImages icons=new ProfileImages();
  readonly ReviewAssets assets;
  readonly ToolTip tooltip=new ToolTip{InitialDelay=150,ReshowDelay=100};
  readonly List<KeyValuePair<RectangleF,Player>> hits=new List<KeyValuePair<RectangleF,Player>>();
  MatchSummary summary;
  MatchIntelligence data;
  ReviewPositions positions;
  ReviewMapResource renderMap;
  int second;
  bool trails=true;
  Player selected;
  string lastTip;
  public int MapBuild{get{return renderMap==null?0:renderMap.Build;}}
  public Player Selected{get{return selected;}}
  public event Action<Player> Changed;
  public event Action StatusChanged;
  public ReplaySurface(ReviewAssets assets){this.assets=assets;DoubleBuffered=true;ResizeRedraw=true;BackColor=WorkspaceSkin.Background;}
  void Select(Player p){selected=p;Invalidate();if(Changed!=null)Changed(p);}
  public void SetMatch(MatchSummary summary,MatchIntelligence info,ReviewPositions paths,Player p){
   this.summary=summary;data=info;positions=paths;Select(p);
  }
  public void SetMap(ReviewMapResource resource){
   if(renderMap!=null)renderMap.Dispose();renderMap=resource;Invalidate();if(StatusChanged!=null)StatusChanged();
  }
  public void SetSecond(int t){if(second!=t){second=t;Invalidate();}}
  public void ShowTrails(bool value){trails=value;Invalidate();}
  static Color TeamColor(int team){return team==2?WorkspaceSkin.Gold:WorkspaceSkin.Blue;}
  Player PlayerAt(int slot){
   var entry=data==null?null:data.Slot(slot);
   return entry==null?null:summary.Players.FirstOrDefault(p=>p.Hero==entry.Hero&&p.Team==entry.Team&&p.AccountId==entry.Account);
  }
  string DisplayName(Player p){return p==null?T("Unknown","Неизвестно"):string.IsNullOrWhiteSpace(p.Name)?p.HeroName:p.Name;}
  PointF Project(double x,double y,RectangleF square){
   if(renderMap!=null)return renderMap.Map(x,y,square);
   const double radius=12288;
   return new PointF(square.X+(float)((.5+x/(2*radius))*square.Width),square.Y+(float)((.5-y/(2*radius))*square.Height));
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);hits.Clear();
   if(summary==null)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;float dpi=DeviceDpi/96f;
   g.ScaleTransform(dpi,dpi);float w=Width/dpi,h=Height/dpi,left=Math.Max(260,w*.63f),size=Math.Min(left-28,h-22);
   if(size<70)return;
   var square=new RectangleF(14+(left-28-size)/2,11,size,size);
   Theme.Fill(g,WorkspaceSkin.Solid,square,14);
   if(positions!=null){
    DrawMap(g,square);
    DrawMoves(g,square);
   }else{
    Design.Text(g,T("No recorded positions","Нет записанных позиций"),20,WorkspaceSkin.Muted,new RectangleF(square.X+16,square.Y+27,square.Width-32,40),true);
   }
   DrawDetails(g,new RectangleF(left+8,11,Math.Max(0,w-left-22),h-22));
  }
  void DrawMap(Graphics g,RectangleF square){
   if(renderMap!=null){
    g.DrawImage(renderMap.Image,square);
    using(var line=new Pen(Color.FromArgb(75,WorkspaceSkin.Teal),1.2f))foreach(var lane in renderMap.Lanes)
     g.DrawLines(line,lane.Select(p=>Project(p.X,p.Y,square)).ToArray());
    using(var brush=new SolidBrush(Color.FromArgb(144,WorkspaceSkin.Gold)))foreach(var p in renderMap.Objectives)
     g.FillEllipse(brush,square.Left+p.X*square.Width-2,square.Top+p.Y*square.Height-2,4,4);
   }else using(var pen=new Pen(WorkspaceSkin.Elevated))for(int i=1;i<8;i++){
    var x=square.X+square.Width*i/8;var y=square.Y+square.Height*i/8;
    g.DrawLine(pen,x,square.Top,x,square.Bottom);g.DrawLine(pen,square.Left,y,square.Right,y);
   }
   if(data!=null)using(var pen=new Pen(WorkspaceSkin.Danger,1.4f)){
    foreach(var moment in data.Moments.Where(m=>m.Kind=="death"&&m.X.HasValue&&m.Y.HasValue&&m.Second>=second-10&&m.Second<=second)){
     var p=Project(moment.X.Value,moment.Y.Value,square);if(!square.Contains(p))continue;
     g.DrawLine(pen,p.X-4,p.Y-4,p.X+4,p.Y+4);g.DrawLine(pen,p.X-4,p.Y+4,p.X+4,p.Y-4);
    }
   }
  }
  void DrawMoves(Graphics g,RectangleF square){
   int frame=positions.Frame(second);
   int count=(int)Math.Ceiling(9/positions.Interval);
   foreach(var track in positions.Tracks){
    var p=PlayerAt(track.Slot);if(p==null)continue;
    var current=track.At(frame,positions.ResolutionX,positions.ResolutionY);if(!current.HasValue)continue;
    var at=Project(current.Value.X,current.Value.Y,square);if(!square.Contains(at))continue;
    var color=TeamColor(p.Team);
    if(trails){
     PointF? last=null;
     using(var pen=new Pen(Color.FromArgb(p==selected?205:110,color),p==selected?2.3f:1.3f))
      for(int index=Math.Max(0,frame-count);index<=frame;index++){
       var v=track.At(index,positions.ResolutionX,positions.ResolutionY);
       var projected=v.HasValue?(PointF?)Project(v.Value.X,v.Value.Y,square):null;
       if(last.HasValue&&projected.HasValue&&square.Contains(last.Value)&&square.Contains(projected.Value)){
        float dx=last.Value.X-projected.Value.X,dy=last.Value.Y-projected.Value.Y;
        if(dx*dx+dy*dy<square.Width*square.Width*.04f)g.DrawLine(pen,last.Value,projected.Value);
       }
       last=projected;
      }
    }
    float radius=p==selected?16:12;
    var box=new RectangleF(at.X-radius,at.Y-radius,2*radius,2*radius);
    ProfileVisuals.Portrait(g,heroes.Get(p.Hero),box,p.HeroName);
    using(var pen=new Pen(color,p==selected?2.5f:1.6f))g.DrawRectangle(pen,Rectangle.Round(box));
    hits.Add(new KeyValuePair<RectangleF,Player>(box,p));
   }
  }
  void DrawDetails(Graphics g,RectangleF box){
   if(box.Width<108)return;
   Theme.Fill(g,WorkspaceSkin.Solid,box,WorkspaceSkin.Radius);
   float x=box.X+12,y=box.Y+12,w=box.Width-24;
   var record=data==null?null:data.Player(selected);var detail=record==null?null:record.Detail;
   Design.Text(g,selected==null?T("Select a hero","Выберите героя"):DisplayName(selected),19,WorkspaceSkin.Text,new RectangleF(x,y,w,29),true);y+=28;
   if(selected!=null)Design.Text(g,selected.HeroName+" · "+Patrons.Name(selected.Team),13,TeamColor(selected.Team),new RectangleF(x,y,w,23));
   y+=26;
   var snapshot=detail==null?null:detail.Timeline.LastOrDefault(s=>s.Second<=second);
   if(snapshot!=null){
    Design.Text(g,T("Last measured at ","Последний срез в ")+ReviewReplayPane.Format(snapshot.Second),11,WorkspaceSkin.Muted,new RectangleF(x,y,w,20));y+=20;
    Design.Text(g,ScoutProfileData.N(snapshot.Souls)+T(" souls"," душ")+"  ·  "+ScoutProfileData.N(snapshot.Kills)+" / "+
     ScoutProfileData.N(snapshot.Deaths)+" / "+ScoutProfileData.N(snapshot.Assists),14,WorkspaceSkin.Teal,new RectangleF(x,y,w,24),true);
   }else Design.Text(g,T("No earlier stat snapshot","Более раннего среза нет"),12,WorkspaceSkin.Muted,new RectangleF(x,y,w,23));
   y+=32;
   Design.Text(g,T("Recorded item events so far","Предметы в записи к этому моменту"),13,WorkspaceSkin.Text,new RectangleF(x,y,w,22),true);y+=26;
   if(detail!=null){
    var itemIds=detail.Purchases.Where(p=>p.Second<=second).OrderByDescending(p=>p.Second).Select(p=>p.Item)
     .Where(id=>{var item=assets.Get(id);return item!=null&&item.Shop;}).Distinct().Take(Math.Max(1,(int)(w/31))).ToArray();
    for(int i=0;i<itemIds.Length;i++){
     var image=icons.Get(Path.Combine(HudAdvice.IconFolder,itemIds[i]+".png"));
     if(image!=null)g.DrawImage(image,x+31*i,y,27,27);
     else Design.Text(g,assets.Get(itemIds[i]).Name,10,WorkspaceSkin.Muted,new RectangleF(x+31*i,y+7,29,20));
    }
    if(itemIds.Length==0)Design.Text(g,ScoutProfileData.Missing,12,WorkspaceSkin.Muted,new RectangleF(x,y,w,20));
   }
   y+=40;
   Design.Text(g,T("Recent events","Недавние события"),14,WorkspaceSkin.Text,new RectangleF(x,y,w,24),true);y+=26;
   if(data!=null)foreach(var ev in data.Moments.Where(m=>m.Second<=second).Reverse().Take(7)){
    if(y+22>box.Bottom-12)break;
    Player victim=PlayerAt(ev.Slot),killer=PlayerAt(ev.OtherSlot);
    string text=ev.Kind=="death"?DisplayName(victim)+(killer==null?T(" died"," погиб"):T(" defeated by "," погиб от ")+DisplayName(killer)):
     ev.Kind=="midboss"?T("Mid Boss defeated","Мид-босс повержен"):T("Structure destroyed","Строение разрушено");
    Design.Text(g,ReviewReplayPane.Format(ev.Second)+"  "+text,12,ev.Kind=="death"?WorkspaceSkin.Muted:WorkspaceSkin.Gold,new RectangleF(x,y,w,23));y+=23;
   }
  }
  Player Hit(Point location){
   float dpi=DeviceDpi/96f;var at=new PointF(location.X/dpi,location.Y/dpi);
   return hits.Where(pair=>pair.Key.Contains(at)).Select(pair=>pair.Value).LastOrDefault();
  }
  protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);var p=Hit(e.Location);if(e.Button==MouseButtons.Left&&p!=null)Select(p);}
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);var p=Hit(e.Location);var tip=p==null?"":DisplayName(p)+" · "+p.HeroName;
   if(tip==lastTip)return;lastTip=tip;Cursor=p==null?Cursors.Default:Cursors.Hand;tooltip.Hide(this);tooltip.SetToolTip(this,tip);
  }
  protected override void Dispose(bool disposing){if(disposing){heroes.Dispose();icons.Dispose();tooltip.Dispose();if(renderMap!=null)renderMap.Dispose();}base.Dispose(disposing);}
 }
}
