using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed partial class ScoutView:Control {
  public int? UserTeam;public ScoutService Service;public ScoutOptions Options;public string Phase="";
  ScoutRow[] rows=new ScoutRow[0];
  public ScoutRow[] Rows{
   get{return rows;}
   set{
    if(ReferenceEquals(rows,value))return;
    rows=value??new ScoutRow[0];
    var active=new HashSet<long>(rows.Select(r=>r.Account));
    foreach(long key in summaries.Keys.Where(k=>!active.Contains(k)).ToArray())summaries.Remove(key);
   }
  }
  public Dictionary<long,PartyInfo> Parties=new Dictionary<long,PartyInfo>();
  public Func<long,int,bool> CanOpenAntiHeal;
  public Action<long,int> OpenAntiHeal;
  readonly ScoutRankImages ranks=new ScoutRankImages();readonly HeroImages portraits=new HeroImages();readonly ToolTip tooltip=new ToolTip();readonly ScrollRail rail=new ScrollRail();
  readonly SceneBackdrop scoutBackdrop=new SceneBackdrop();
  readonly List<KeyValuePair<RectangleF,string>> tips=new List<KeyValuePair<RectangleF,string>>();readonly List<KeyValuePair<RectangleF,ScoutRow>> hits=new List<KeyValuePair<RectangleF,ScoutRow>>();
  readonly WorkspaceInput searchBox=new WorkspaceInput("Find player / Найти игрока");
  TextBox search{get{return searchBox.Field;}}
  readonly Dictionary<long,RowData> summaries=new Dictionary<long,RowData>();
  sealed class RowData {
   public ScoutProfile Profile;
   public string Key,WinRate,HeroRate;
   public ScoutMatch[] History,Recent;
   public PlayerInsight[] Tags;
   public int Main,OnHero;
   public HeroPreference Preference;
   public ProfileHero Historical;
  }
  long selected;int offset,extent;string tip="";float dpiOverride;
  // Deterministic renderer seam for offscreen DPI regression tests. Production uses DeviceDpi.
  public void SetReviewDpi(float dpi){if(!UiReview.Active)throw new InvalidOperationException();dpiOverride=dpi;Invalidate();}
  float Zoom{get{return dpiOverride>0?dpiOverride/96f:DeviceDpi/96f*(VisualSettings==null?1:VisualSettings.VisualScale/100f);}}
  int W{get{return Math.Max(200,(int)((Width-14)/Zoom));}}int H{get{return (int)(Height/Zoom);}}
  public ScoutView(){DoubleBuffered=true;BackColor=Theme.Background;ForeColor=Theme.Ink;SetStyle(ControlStyles.ResizeRedraw,true);Font=new Font("Bahnschrift",10);TabStop=true;Controls.Add(rail);Controls.Add(searchBox);search.MaxLength=160;search.TextChanged+=(a,e)=>{offset=0;HideTip();Invalidate();};search.KeyDown+=(a,e)=>{if(e.KeyCode==Keys.Enter){var row=Rows.FirstOrDefault(r=>MatchesSearch(r));if(row!=null){OpenProfile(row);Focus();}e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Escape){search.Clear();e.SuppressKeyPress=true;}};tooltip.InitialDelay=350;tooltip.ReshowDelay=100;tooltip.AutoPopDelay=6000;tooltip.ShowAlways=false;tooltip.Popup+=(a,e)=>{var cursor=PointToClient(Cursor.Position);var point=new PointF(cursor.X/Zoom,cursor.Y/Zoom);if(!Visible||tip.Length==0||!tips.Any(t=>t.Key.Contains(point)))e.Cancel=true;};rail.Seek+=v=>{HideTip();offset=v;Invalidate();};}
  protected override void OnResize(EventArgs e){base.OnResize(e);rail.Bounds=new Rectangle(Math.Max(0,Width-10),8,8,Math.Max(1,Height-16));searchBox.SetBounds(Math.Max(180,Width-(int)(210*Zoom)),(int)(10*Zoom),(int)(190*Zoom),(int)(32*Zoom));}
  string T(string en,string ru){return L.Choose(en,ru);}
  void TextAt(Graphics g,string text,float px,Color color,RectangleF box){using(var font=new Font("Bahnschrift",px,FontStyle.Regular,GraphicsUnit.Pixel))using(var brush=new SolidBrush(color))using(var format=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit})g.DrawString(text,font,brush,box,format);}
  public static string Rank(int badge){string[] names={"Unranked","Initiate","Seeker","Alchemist","Arcanist","Ritualist","Emissary","Archon","Oracle","Phantom","Ascendant","Eternus"};return ScoutProfileData.RankStep(badge).HasValue?names[badge/10]+" "+badge%10:"—";}
  RowData Data(ScoutRow row){
   var profile=Service.Get(row.Account);RowData data;var o=Options??new ScoutOptions();
   int limit=historical!=null&&historical.Account==row.Account?profileHistoryLimit:20;
   string key=row.Hero+":"+limit+":"+L.Language+":"+o.Sample+":"+o.SmurfPercent+":"+o.Leaves+":"+o.DisabledTags;
   if(summaries.TryGetValue(row.Account,out data)&&ReferenceEquals(data.Profile,profile)&&data.Key==key)return data;
   var history=ScoutStatistics.History(profile);
   var recent=history.Take(20).ToArray();
   var onHero=recent.Where(m=>row.Hero>0&&m.Hero==row.Hero).ToArray();
   var preference=HeroPreference.Measure(history,limit);
   data=new RowData{Profile=profile,Key=key,History=history,Recent=recent,Historical=ProfileHero.Leading(history),WinRate=ScoutStatistics.Rate(recent),
    Tags=PlayerInsightEngine.Ordered(PlayerInsightEngine.Analyze(profile,row.Hero,o)),Main=preference.MostPlayed.FirstOrDefault(),Preference=preference,OnHero=onHero.Length,
    HeroRate=onHero.Count(m=>m.Won.HasValue)>=5?ScoutStatistics.Rate(onHero):""};
   summaries[row.Account]=data;
   return data;
  }
  void ScrollRange(int content,int viewport){extent=Math.Max(0,content-viewport);offset=Math.Min(offset,extent);rail.SetRange(extent,viewport,offset);}
  protected override void OnPaintBackground(PaintEventArgs e){scoutBackdrop.Paint(e.Graphics,ClientRectangle,VisualSettings,"location");}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);tips.Clear();hits.Clear();if(Service==null)return;Options=Options??new ScoutOptions();var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(Zoom,Zoom);
   var focused=ActiveProfile;profileActions.Clear();searchBox.Visible=focused==null;if(focused!=null){DrawDetail(g,focused,0);return;}
   TextAt(g,focused==null?"SCOUT":T("PLAYER PROFILE","ПРОФИЛЬ ИГРОКА"),23,Theme.Gold,new RectangleF(16,10,W-32,32));int loaded=Rows.Count(r=>Service.Get(r.Account).Loaded);
   TextAt(g,Phase,13,Theme.Ink,new RectangleF(16,46,Math.Max(80,W-228),21));
   if(SearchPlayers!=null)HeaderButton(g,T("Search Steam","Поиск в Steam"),new RectangleF(W-162,42,144,25),()=>SearchPlayers(search.Text));
   if(Memory!=null)HeaderButton(g,T("Personal notes","Личные заметки"),new RectangleF(W-160,69,142,27),OpenNotes);
   if(OpenLastMatch!=null)HeaderButton(g,T("Last match","Последний матч"),new RectangleF(W-294,69,125,27),OpenLastMatch);
   TextAt(g,T("Players ","Игроки ")+Rows.Length+"/12   ·   "+T("History ","История ")+loaded+"/"+Rows.Length,12,Theme.Muted,new RectangleF(16,72,Math.Max(1,W-(OpenLastMatch!=null?310:178)),26));

   int top=rosterTop=Rows.Length==0?110:DrawMatchOverview(g);
   if(Rows.Length==0){ScrollRange(0,H);TextAt(g,T("Waiting for roster…\nValid player IDs are needed. No rank or party is guessed.","Ожидание состава…\nНужны ID участников. Ранги и пати не подставляются."),15,Theme.Muted,new RectangleF(16,top,W-32,110));return;}
   var layout=ScoutLayout.Create(W,VisualSettings!=null&&VisualSettings.VisualCompact);ScrollRange(layout.Extent,H-top);var saved=g.Save();g.SetClip(new RectangleF(0,top,W,Math.Max(1,H-top)));g.TranslateTransform(0,top-offset);
   for(int t=0;t<2;t++){int team=t==0?3:2;var roster=Rows.Where(r=>r.Team==team&&MatchesSearch(r)).OrderBy(r=>r.Slot).Take(6).ToArray();var header=layout.Headers[t];Color accent=team==3?Color.FromArgb(104,191,245):Theme.Gold;int known=roster.Count(r=>Service.Get(r.Account).Badge>0);
    Theme.Fill(g,Color.FromArgb(43,accent),header,6);
    TextAt(g,(team==3?"ARCHMOTHER":"HIDDEN KING"),14,accent,new RectangleF(header.X+9,header.Y+5,header.Width-110,20));
    TextAt(g,T("ranks ","ранги ")+known+"/"+roster.Length,11,accent,new RectangleF(header.Right-83,header.Y+7,77,18));
    for(int i=0;i<6;i++){var box=layout.Cards[t*6+i];if(box.Bottom<offset||box.Top>offset+H-top)continue;if(i>=roster.Length){Theme.Fill(g,Color.FromArgb(18,29,34),box,10);TextAt(g,(search.Text.Length>0?T("No matching player","Нет подходящего игрока"):T("Waiting for player","Ожидание игрока")),14,Theme.Muted,new RectangleF(box.X+14,box.Y+15,box.Width-28,25));continue;}
     var row=roster[i];DrawRow(g,row,box,accent);var hit=new RectangleF(box.X,box.Y+top-offset,box.Width,box.Height);hits.Add(new KeyValuePair<RectangleF,ScoutRow>(hit,row));
    }
   }g.Restore(saved);
  }
  void DrawRow(Graphics g,ScoutRow row,Rectangle box,Color accent){var data=Data(row);var p=data.Profile;int x=box.X,y=box.Y,w=box.Width;
   WorkspaceSkin.Card(g,box,VisualSettings,quickAccount==row.Account);
   Theme.Fill(g,accent,new RectangleF(x+2,y+15,3,box.Height-30),1);
   PartyInfo party;if(!Parties.TryGetValue(row.Account,out party))party=PartyInfo.Unknown();
   if(Options.HighlightParty&&ScoutDecorations.VisibleParty(party,Options)){
    bool likely=party.Confidence==PartyConfidence.Likely;
    Color tone=Color.FromArgb(100+155*Options.PartyIntensity/100,party.Color);
    using(var pen=new Pen(tone,1.4f)){if(likely)pen.DashStyle=DashStyle.Dash;g.DrawLine(pen,x+7,y+17,x+7,box.Bottom-17);}
    var marker=new RectangleF(box.Right-154,box.Bottom-26,51,20);
    ScoutGlyphs.Draw(g,"party",new RectangleF(marker.X,marker.Y+1,17,17),tone);
    TextAt(g,party.Group+(likely?"?":""),11,tone,new RectangleF(marker.X+22,marker.Y+1,29,18));
    marker.Y+=rosterTop-offset;
    tips.Add(new KeyValuePair<RectangleF,string>(marker,ScoutProfileData.Tip(likely?"likely":"party")));
   }
   ProfileVisuals.Portrait(g,portraits.Get(row.Hero),new RectangleF(x+12,y+11,40,40),LocalSnapshot.HeroName(row.Hero));
   var rank=ranks.Get(Service.RankImage(p.Badge));if(rank!=null)g.DrawImage(rank,x+w-40,y+9,28,28);
   TextAt(g,string.IsNullOrEmpty(row.Name)?"Account "+row.Account:row.Name,15,Theme.Ink,new RectangleF(x+62,y+9,Math.Max(10,w-116),22));
   float rankWidth=rank==null?103:88;
   TextAt(g,LocalSnapshot.HeroName(row.Hero),13,Theme.Muted,new RectangleF(x+62,y+32,Math.Max(1,w-72-rankWidth),19));
   TextAt(g,Rank(p.Badge),13,accent,new RectangleF(x+w-rankWidth-10,y+37,rankWidth,19));
   if(!string.IsNullOrEmpty(row.Name))tips.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x+62,y+9+rosterTop-offset,Math.Max(10,w-116),22),row.Name));
   DrawRowMemory(g,row,x,y,w,box.Height);
   if(!p.Loaded){TextAt(g,!Options.Network?T("Offline","Офлайн"):p.Error.Length>0?T("Source unavailable","Источник недоступен"):T("Loading…","Загрузка…"),13,Theme.Muted,new RectangleF(x+12,y+61,w-24,24));return;}
   var recent=data.Recent;
   string winRate="WR "+data.WinRate;
   TextAt(g,winRate,13,WorkspaceSkin.Text,new RectangleF(x+12,y+57,w*.5f-12,20));
   if(w>=400){
    using(var font=new Font("Bahnschrift",13,FontStyle.Regular,GraphicsUnit.Pixel)){
     int bx=x+20+(int)g.MeasureString(winRate,font).Width;
     int right=x+(int)(w*.48f)-7;
     foreach(var match in recent.Take(5)){
      if(bx+11>right)break;
      var chip=new RectangleF(bx,y+60,11,11);bx+=14;
      Theme.Fill(g,match.Won==true?WorkspaceSkin.Victory:match.Won==false?WorkspaceSkin.Danger:WorkspaceSkin.Border,chip,3);
      chip.Y+=rosterTop-offset;
      string outcome=match.Won==true?T("Win","Победа"):match.Won==false?T("Loss","Поражение"):T("Result unavailable","Результат недоступен");
      tips.Add(new KeyValuePair<RectangleF,string>(chip,outcome+" · "+LocalSnapshot.HeroName(match.Hero)));
     }
    }
   }
   int tagX=x+12;var ordered=data.Tags.Where(t=>t.Key=="main"?Options.HighlightMain:t.Key=="new"?Options.HighlightNew:Options.HighlightTags).ToArray();foreach(var tag in ordered.Take(5)){var rect=new RectangleF(tagX,y+box.Height-28,18,18);ScoutGlyphs.Draw(g,tag.Key,rect,tag.Key=="leaver"?Theme.Loss:Theme.Gold);tips.Add(new KeyValuePair<RectangleF,string>(new RectangleF(rect.X,rect.Y+rosterTop-offset,rect.Width,rect.Height),ScoutProfileData.Tip(tag.Key)));tagX+=23;}
   string main=data.Main==0?"—":LocalSnapshot.HeroName(data.Main);bool stale=(DateTime.UtcNow-p.Fetched).TotalMinutes>=30;
   TextAt(g,T("Most played ","Чаще всего ")+main,12,stale?Theme.Gold:Theme.Muted,new RectangleF(x+w*.48f,y+57,w*.52f-12,20));
   if(w>=230){
    var experience=new RectangleF(x+129,y+box.Height-27,Math.Max(58,w-294),17);
    TextAt(g,T("Hero ","Герой ")+data.OnHero+"/"+recent.Length,11,Theme.Muted,experience);
    if(data.HeroRate.Length>0){experience.Y+=rosterTop-offset;tips.Add(new KeyValuePair<RectangleF,string>(experience,T("Current hero WR ","Винрейт на герое ")+data.HeroRate));}
   }
  }
  static string Number(Dictionary<string,object>d,string key){var value=LocalSnapshot.Number(d,key);return value.HasValue?value.Value.ToString("0.0"):"—";}
  bool MatchesSearch(ScoutRow row){string q=search.Text.Trim();return q.Length==0||(row.Name??"").IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||LocalSnapshot.HeroName(row.Hero).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||row.Account.ToString().Contains(q);}
  protected override bool IsInputKey(Keys key){return key==Keys.PageDown||key==Keys.PageUp||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);
   if(e.KeyCode==Keys.Escape&&selected!=0){BackToTeams();e.Handled=true;}
   if(e.Control&&e.KeyCode==Keys.F&&selected==0){search.Focus();e.Handled=true;}
   if(selected!=0&&e.Control&&e.KeyCode>=Keys.D1&&e.KeyCode<=Keys.D6){
    int index=e.KeyCode-Keys.D1;
    SelectNativeProfileTab(index);Invalidate();e.Handled=true;
   }
   if(e.KeyCode==Keys.PageUp||e.KeyCode==Keys.PageDown){
    offset=Math.Max(0,Math.Min(extent,offset+(e.KeyCode==Keys.PageDown?1:-1)*Math.Max(80,H-150)));
    HideTip();Invalidate();e.Handled=true;
   }
  }
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;var point=new PointF(e.X/Zoom,e.Y/Zoom);HideTip();foreach(var action in profileActions.ToArray())if(action.Key.Contains(point)){action.Value();return;}if(selected!=0)return;foreach(var hit in hits)if(point.Y>=rosterTop&&hit.Key.Contains(point)){quickAccount=hit.Value.Account;Invalidate();return;}}
  protected override void OnMouseWheel(MouseEventArgs e){HideTip();offset=Math.Max(0,Math.Min(extent,offset-e.Delta/120*80));Invalidate();base.OnMouseWheel(e);}
  void HideTip(){tip="";tooltip.Active=false;tooltip.Hide(this);tooltip.RemoveAll();}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);var point=new PointF(e.X/Zoom,e.Y/Zoom);string next="";foreach(var item in tips.Where(t=>selected!=0||point.Y>=rosterTop))if(item.Key.Contains(point)){next=item.Value;break;}if(tip!=next){tooltip.Hide(this);tip=next;tooltip.Active=Visible&&next.Length>0;tooltip.SetToolTip(this,next);}Cursor=profileActions.Any(a=>a.Key.Contains(point))||(point.Y>=rosterTop&&hits.Any(h=>h.Key.Contains(point)))?Cursors.Hand:Cursors.Default;}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);HideTip();}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){HideTip();HideLocalProfile();if(details!=null)details.Stop();detailSignature="";if(detailHeroes!=null)detailHeroes.Clear();}else if(Service!=null&&selected!=0)RefreshProfile();}
  protected override void Dispose(bool disposing){
   if(disposing&&!analyticsDisposed){
    analyticsDisposed=true;
    DisposeLocalProfile();scoutBackdrop.Dispose();globalLifetime.Cancel();globalLifetime.Dispose();
    if(profileMenu!=null)profileMenu.Dispose();
    ranks.Dispose();portraits.Dispose();tooltip.Dispose();profileImages.Dispose();profileArt.Dispose();
    if(details!=null)details.Dispose();
   }
   base.Dispose(disposing);
  }
 }
}
