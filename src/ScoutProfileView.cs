using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  readonly ProfileImages profileImages=new ProfileImages();readonly ArtCache profileArt=new ArtCache();
  readonly List<KeyValuePair<RectangleF,Action>> profileActions=new List<KeyValuePair<RectangleF,Action>>();
  ScoutDetailService details;string detailSignature="";int teamOffset,profileTab,chartMetric,historyFilter;bool currentHeroOnly,showSources;long matchSelected;int matchesOffset;float contentTop=58;
  Dictionary<long,int> detailHeroes=new Dictionary<long,int>();int detailRepaintQueued;
  RowData assessmentRow;
  ScoutAssessment cachedAssessment;
  bool? assessmentAlly;
  int assessmentMode;
  PopupMenu profileMenu;
  static readonly int[] NativeTabIds={0,3,2,1,4,5};
  static readonly string[] NativeSections={"overview","heroes","playstyle","history","matchups","laning"};
  void SelectNativeProfileTab(int index){
   profileTab=NativeTabIds[index];analyticsTab=NativeSections[index];matchSelected=0;analyticsMatch=0;offset=0;RefreshProfile();
  }
  PopupMenu ProfileMenu(){return profileMenu??(profileMenu=new PopupMenu(this));}
  public void OpenProfile(ScoutRow row){if(row==null||row.Account<=0)return;HideTip();if(selected==0)teamOffset=offset;profileActions.Clear();hits.Clear();selected=row.Account;offset=0;profileTab=0;historyFilter=0;advancedFilter=new ScoutHistoryFilter();currentHeroOnly=false;showSources=false;styleAll=false;style=null;matchSelected=0;matchesOffset=0;detailHeroes.Clear();detailSignature="";cachedAssessment=null;ResetAnalytics();RefreshProfile();Invalidate();}
  void DetailChanged(){
   if(IsDisposed||!IsHandleCreated||System.Threading.Interlocked.Exchange(ref detailRepaintQueued,1)!=0)return;
   try{BeginInvoke((Action)(()=>{System.Threading.Interlocked.Exchange(ref detailRepaintQueued,0);cachedAssessment=null;style=null;if(!IsDisposed&&Visible&&selected!=0&&details!=null&&!string.IsNullOrEmpty(detailSignature)){ProfileSelectionChanged();Invalidate();}}));}
   catch(InvalidOperationException){System.Threading.Interlocked.Exchange(ref detailRepaintQueued,0);}
  }
  public void RefreshProfile(){
   if(selected==0||!Visible||Options==null||!Options.Enabled&&historical==null){if(details!=null&&detailSignature.Length>0)details.Stop();detailSignature="";detailHeroes.Clear();cachedAssessment=null;return;}
   var row=ActiveProfile;if(row==null){BackToTeams();return;}
   RefreshSeasons();
   var data=Data(row);var h=DetailRequests(data,row);int artHero=data.Historical.Id>0?data.Historical.Id:row.Hero;
   string signature=row.Account+":"+artHero+":"+Options.Network+":"+string.Join(",",h.Select(m=>m.Id+"/"+m.Hero));if(signature==detailSignature){ProfileInputsChanged(row,data);return;}detailSignature=signature;detailHeroes=data.History.ToDictionary(m=>m.Id,m=>m.Hero);cachedAssessment=null;
   if(details==null){details=new ScoutDetailService(Path.Combine(SettingsManager.Folder,"scout-cache","profiles"));details.Changed+=DetailChanged;}
   if(Options.Network)AssetLibrary.EnsureHeroes(h.Select(m=>m.Hero).Concat(new[]{artHero}));
   details.Open(row.Account,artHero,h,Options.Network,analyticsTab=="matchups");ProfileSelectionChanged();
  }
  ScoutMatchDetail Detail(long match){int hero;if(details==null||!detailHeroes.TryGetValue(match,out hero))return null;var detail=details.Get(selected,match);return detail!=null&&detail.Account==selected&&detail.Match==match&&detail.Hero==hero?detail:null;}
  void BackToTeams(){HideTip();profileActions.Clear();hits.Clear();selected=0;offset=teamOffset;if(details!=null)details.Stop();detailSignature="";detailHeroes.Clear();historical=null;historicalLabel=null;profileHistoryLimit=20;var back=historicalBack;historicalBack=null;ProfileSelectionChanged();Invalidate();if(back!=null)back();}
  void ActionBox(RectangleF box,Action action,bool content=true){if(content){box.Y+=contentTop-offset;var visible=RectangleF.Intersect(box,new RectangleF(0,contentTop,W,Math.Max(1,H-contentTop)));if(visible.Height<=0)return;box=visible;}profileActions.Add(new KeyValuePair<RectangleF,Action>(box,action));}
  void TipBox(RectangleF box,string text){box.Y+=contentTop-offset;box=RectangleF.Intersect(box,new RectangleF(0,contentTop,W,Math.Max(1,H-contentTop)));if(box.Height>0)tips.Add(new KeyValuePair<RectangleF,string>(box,text));}
  void Button(Graphics g,string label,RectangleF box,Action action,bool active=false){Theme.Fill(g,active?Color.FromArgb(28,66,60):Theme.Card,box,7);TextAt(g,label,14,active?Theme.Green:Theme.Ink,new RectangleF(box.X+12,box.Y+10,box.Width-24,26));ActionBox(box,()=>{HideTip();action();Invalidate();});}
  void Segments(Graphics g,string[] labels,int active,int y,float width,Action<int> choose,float x=16){
   Theme.Fill(g,Theme.Card,new RectangleF(x,y,width,34),6);
   float cell=width/labels.Length;
   for(int i=0;i<labels.Length;i++){
    int index=i;var segment=new RectangleF(x+i*cell,y,cell,34);
    ProfileVisuals.Segment(g,segment,labels[i],active==i);
    ActionBox(segment,()=>{HideTip();choose(index);Invalidate();});
   }
  }
  bool? IsAlly(ScoutRow row){return historical==null&&UserTeam.HasValue?(bool?)(row.Team==UserTeam.Value):null;}
  string TacticalTitle(ScoutRow row){return !IsAlly(row).HasValue?T("TACTICAL NOTES","ТАКТИЧЕСКИЕ ЗАМЕТКИ"):IsAlly(row)==true?T("WHAT TO EXPECT FROM YOUR ALLY","ЧЕГО ОЖИДАТЬ ОТ СОЮЗНИКА"):T("HOW TO PLAY AGAINST THEM","КАК ИГРАТЬ ПРОТИВ НЕГО");}
  void DrawDetail(Graphics g,ScoutRow row,int unused){
   var data=Data(row);var p=data.Profile;var h=PeriodHistory(data).Take(analyticsLimit).ToArray();TextAt(g,historicalBack==null?T("← Teams","← Команды"):historicalLabel??T("← Match Review","← Разбор матча"),15,Theme.Green,new RectangleF(16,14,170,30));ActionBox(new RectangleF(12,8,170,40),BackToTeams,false);
   bool loading=details!=null&&details.IsLoading(row.Account);int ready=h.Count(m=>{var d=Detail(m.Id);return d!=null&&d.Available;});
   TextAt(g,T("PLAYER PROFILE","ПРОФИЛЬ ИГРОКА"),13,Theme.Gold,new RectangleF(190,17,W>=620?W-440:W-210,25));if(W>=620){string status=details!=null&&details.StatusFor(row.Account)=="cooldown"?T("Source busy · reopen later","Источник занят · откройте позже"):loading?T("Loading details…","Загрузка деталей…"):T("Matches analyzed: ","Проанализировано матчей: ")+ready;TextAt(g,status,12,Theme.Muted,new RectangleF(W-232,17,220,25));}else if(loading)TextAt(g,T("Loading…","Загрузка…"),11,Theme.Muted,new RectangleF(190,38,W-200,18));
   float width=W-32;int headerHeight=153;int y=headerHeight+11;int displayHero=data.Historical.Id;
   Image art=profileArt.Get("hero-"+displayHero);if(art==null&&details!=null)art=profileImages.Get(details.Art(displayHero));
   var saved=g.Save();g.SetClip(new RectangleF(0,contentTop,W,Math.Max(1,H-contentTop)));g.TranslateTransform(0,contentTop-offset);
   var banner=new RectangleF(16,0,width,headerHeight);
   float split=width>=430?width*.58f:width;
   ProfileVisuals.HeroBanner(g,banner,art,split);
   ProfileVisuals.Portrait(g,details==null?null:profileImages.Get(details.Avatar(row.Account)),new RectangleF(31,16,55,55),row.Name);
   Design.Text(g,row.Name,24,Theme.Ink,new RectangleF(98,15,Math.Max(30,split-84),34),true);
   var badge=ranks.Get(Service.RankImage(p.Badge));
   if(badge!=null){g.DrawImage(badge,99,47,20,20);TipBox(new RectangleF(99,47,20,20),Rank(p.Badge));}
   TextAt(g,Rank(p.Badge),13,Theme.Gold,new RectangleF(badge==null?98:125,48,Math.Max(25,split-112),21));
   var steamLink=new RectangleF(33,76,Math.Min(145,split-23),23);
   TextAt(g,T("Steam profile ↗","Профиль Steam ↗"),12,Theme.SoulsBlue,steamLink);
   ActionBox(steamLink,()=>System.Diagnostics.Process.Start("https://steamcommunity.com/profiles/"+(row.Account+SteamQuery.Base)));
   string focus=historical==null?T("Currently  ","Сейчас  "):historical.Hero>0?T("Recorded hero  ","Герой в записи  "):T("Analysis hero  ","Герой для анализа  ");
   TextAt(g,focus+LocalSnapshot.HeroName(row.Hero),12,Theme.Muted,new RectangleF(33,99,split-29,21));
   if(split<width&&displayHero>0){
    float x=16+split+12,cw=width-split-22;
    TextAt(g,data.Historical.Main?T("MAIN HERO","ОСНОВНОЙ ГЕРОЙ"):T("MOST PLAYED","ЧАЩЕ ВСЕГО"),11,Theme.Gold,new RectangleF(x,58,cw,20));
    Design.Text(g,LocalSnapshot.HeroName(displayHero),21,Theme.Ink,new RectangleF(x,75,cw,27),true);
    TextAt(g,data.Historical.Games+T(" matches · available history"," матчей · по доступной истории"),12,Theme.Ink,new RectangleF(x,104,cw,19));
    var recent=ProfileHero.Leading(h);
    if(recent.Id>0)TextAt(g,T("Recent: ","Недавние: ")+LocalSnapshot.HeroName(recent.Id)+" · "+recent.Games,11,Theme.Muted,new RectangleF(x,123,cw,19));
   }
   else if(split==width&&displayHero>0)TextAt(g,T("Most played ","Чаще всего ")+LocalSnapshot.HeroName(displayHero)+" "+data.Historical.Games,
    11,Theme.Gold,new RectangleF(180,77,Math.Max(1,width-171),23));
   int tx=33,ty=122;foreach(var tag in data.Tags){var box=new RectangleF(tx,ty,19,19);ScoutGlyphs.Draw(g,tag.Key,box,Theme.Gold);TipBox(box,ScoutProfileData.Tip(tag.Key));tx+=26;}
   PartyInfo party;if(historical==null&&Parties.TryGetValue(row.Account,out party)&&ScoutDecorations.VisibleParty(party,Options)){var box=new RectangleF(tx,ty,24,24);ScoutGlyphs.Draw(g,"party",box,party.Color);TipBox(box,party.Reason);}
   Segments(g,new[]{T("Overview","Обзор"),T("Heroes","Герои"),T("Playstyle","Стиль игры"),T("Matches","Матчи"),T("Opponents","Противники"),T("Laning","Лайнинг")},
    Array.IndexOf(NativeTabIds,profileTab),y,width,SelectNativeProfileTab);y+=44;
   int[] periods={0,4,5,1};
   Segments(g,new[]{T("All games","Все игры"),T("Ranked · current","Рейтинг · текущий"),T("Ranked · previous","Рейтинг · прошлый"),T("Unranked","Обычные")},
    Array.IndexOf(periods,analyticsMode),y,width,i=>{analyticsMode=periods[i];matchSelected=0;analyticsMatch=0;offset=0;RefreshProfile();});y+=44;
   if(profileTab==0){
    y=DrawOverview(g,row,data,currentHeroOnly?h.Where(m=>m.Hero==row.Hero).ToArray():h,y,width);
    y=DrawMemory(g,row,y,width);
    if(historical==null&&Parties.TryGetValue(row.Account,out party)&&party.Confidence==PartyConfidence.Likely&&Options.ShowLikelyParty)
     y=Paragraph(g,T("POSSIBLE PARTY","ПРЕДПОЛАГАЕМАЯ ПАТИ"),T("Recurring group · ","Повторяющийся состав · ")+party.Members.Length+T(" players"," игроков")+"\n"+party.Reason,y,width);
    y=DrawAssessment(g,row,data,y,width);y=DrawSources(g,p,data,y,width);
   }
   else if(profileTab==1){
    string[] filters={T("All","Все"),T("Ranked","Рейтинг"),T("Unranked","Без рейтинга"),T("Current hero","Текущий герой")};
    if(matchSelected==0){Segments(g,filters,historyFilter,y,width,i=>{historyFilter=i;matchSelected=0;offset=0;});y+=42;}
    y=DrawHistoryFilter(g,row,data,y,width);
    var filtered=advancedFilter.Apply(ScoutAssessment.Filter(PeriodHistory(data),historyFilter,row.Hero),Detail,DateTime.UtcNow);
    y=DrawMatches(g,filtered.Take(historical==null?50:profileHistoryLimit).ToArray(),y,width);
   }
   else if(profileTab==3)y=DrawHeroHistory(g,data,y,width);
   else if(profileTab==4||profileTab==5)y=DrawAnalytics(g,row,data,y,width,profileTab==4?"matchups":"laning");
   else {y=DrawPlaystyle(g,row,data,y,width);y=DrawSources(g,p,data,y,width);}
   g.Restore(saved);ScrollRange(y+20,H-(int)contentTop);
  }
  int DrawOverview(Graphics g,ScoutRow row,RowData data,ScoutMatch[] h,int y,float width){
   Segments(g,new[]{T("All heroes","Все герои"),T("Current hero","Текущий герой")},currentHeroOnly?1:0,y,Math.Min(width,285),choice=>currentHeroOnly=choice==1);y+=43;
   int columns=width>=920?7:width>=710?4:width>=540?3:2;float cw=(width-(columns-1)*8)/columns;int i=0;
   Action<string,string,string,Color> card=(label,value,source,color)=>{ProfileVisuals.Card(g,new RectangleF(16+i%columns*(cw+8),y+i/columns*89,cw,82),label,value,source,color);i++;};
   var scored=h.Where(m=>m.Won.HasValue).ToArray();var ranked=h.Where(m=>m.Mode==4).ToArray();
   card(T("Win rate","Победы"),currentHeroOnly&&scored.Length<5?ScoutProfileData.Missing:ScoutProfileData.Rate(h),scored.Length+T(" scored matches"," игр с результатом"),Theme.Green);
   card(T("Ranked win rate","Победы в рейтинге"),currentHeroOnly&&ranked.Count(m=>m.Won.HasValue)<5?ScoutProfileData.Missing:ScoutProfileData.Rate(ranked),ranked.Count(m=>m.Won.HasValue)+T(" recent ranked"," последних рейтинговых"),Theme.Green);
   var kda=h.Where(m=>m.Kills.HasValue&&m.Deaths.HasValue&&m.Assists.HasValue).ToArray();
   card(T("KDA ratio","Коэффициент KDA"),kda.Length==0?ScoutProfileData.Missing:ScoutProfileData.N((double)kda.Sum(m=>m.Kills.Value+m.Assists.Value)/Math.Max(1,kda.Sum(m=>m.Deaths.Value))),T("Total (K+A) / max(1,D)","Сумма (K+A) / max(1,D)"),Theme.Ink);
   card(T("Average souls","Средние души"),ScoutProfileData.N(ScoutProfileData.Mean(h.Select(m=>(double?)m.Souls))),h.Count(m=>m.Souls.HasValue)+T(" matches · history"," матчей · история"),Theme.SoulsBlue);
   for(int metric=4;metric<=6;metric++){int m=metric;var values=h.Select(match=>ScoutProfileData.Metric(match,Detail(match.Id),m)).ToArray();card(MetricNames()[m],ScoutProfileData.N(ScoutProfileData.Mean(values)),values.Count(v=>v.HasValue)+"/"+h.Length+T(" · average, metadata"," · среднее, метаданные"),m==4?Theme.HeroDamage:m==5?Theme.StructureDamage:Theme.Healing);}
   y+=((i+columns-1)/columns)*89+5;
   y=DrawRecentResults(g,h,y,width);
   return y;
  }
  int DrawRecentResults(Graphics g,ScoutMatch[] matches,int y,float width){
   if(matches.Length==0){ProfileVisuals.Empty(g,new RectangleF(16,y,width,78),T("Public match history is unavailable.","Публичная история матчей недоступна."));return y+88;}
   int count=Math.Min(matches.Length,(int)((width-34)/25));
   TextAt(g,T("RECENT RESULTS","ПОСЛЕДНИЕ РЕЗУЛЬТАТЫ"),12,Theme.Gold,new RectangleF(16,y,width,21));y+=24;
   for(int i=0;i<count;i++){
    var match=matches[i];var box=new RectangleF(16+i*25,y,22,25);
    Theme.Fill(g,match.Won==true?Color.FromArgb(35,66,62):match.Won==false?Color.FromArgb(73,42,44):Theme.Card,box,4);
    TextAt(g,match.Won==true?T("W","В"):match.Won==false?T("L","П"):"–",12,match.Won==true?Theme.Green:match.Won==false?Theme.Loss:Theme.Muted,new RectangleF(box.X+5,box.Y+5,15,19));
    TipBox(box,LocalSnapshot.HeroName(match.Hero)+" · "+ScoutProfileData.Date(match.Start));
    ActionBox(box,()=>{profileTab=1;historyFilter=0;advancedFilter=new ScoutHistoryFilter();matchSelected=match.Id;matchesOffset=0;offset=0;Invalidate();});
   }
   return y+38;
  }
  int DrawAssessment(Graphics g,ScoutRow row,RowData data,int y,float width,int mode=0){
   bool? ally=IsAlly(row);
   if(cachedAssessment==null||assessmentRow!=data||assessmentAlly!=ally||assessmentMode!=mode){
    cachedAssessment=ScoutAssessment.Create(mode==0?data.Recent:data.History.Where(m=>m.Mode==mode).Take(20),row.Hero,Detail,ally);
    assessmentRow=data;assessmentAlly=ally;assessmentMode=mode;
   }
   var assessment=cachedAssessment;
   string tags=string.Join("\n",data.Tags.Select(t=>t.Label+" · "+t.Reason.Split(new[]{". "},StringSplitOptions.None)[0]));
   y=Paragraph(g,T("PLAYER ASSESSMENT","ОЦЕНКА ИГРОКА"),assessment.Coverage+(tags.Length==0?"":"\n"+tags),y,width);
   string tactical=assessment.Tactical.Length==0?string.Join("\n",assessment.Observations):
    string.Join("\n",assessment.Tactical.Select(item=>"• "+item.Fact+(string.IsNullOrEmpty(item.Action)?"":"\n  "+T("In game  ","В игре  ")+item.Action)));
   y=Paragraph(g,TacticalTitle(row),tactical,y,width);
   if(assessment.CheckAntiHeal&&CanOpenAntiHeal!=null&&CanOpenAntiHeal(row.Account,row.Hero)){
    Button(g,T("View situational anti-heal options","Ситуационные предметы против лечения"),new RectangleF(16,y,width,42),()=>OpenAntiHeal(row.Account,row.Hero));y+=54;
   }
   if(!showSources)return y;
   if(assessment.Evidence.Length>0)y=Paragraph(g,T("CURRENT-HERO EVIDENCE","ДАННЫЕ ПО ТЕКУЩЕМУ ГЕРОЮ"),string.Join("\n",assessment.Evidence),y,width);
   var recent=data.History.Take(20).Where(m=>m.Hero==row.Hero).ToArray();
   var changes=new List<string>();
   foreach(int metric in new[]{2,0,1,4,5,7}){
    var sample=ScoutAssessment.CompareWindows(recent,metric,Detail);
    if(sample==null||Math.Abs(sample[0]-sample[1])<=Math.Max(.01,sample[1]*.15))continue;
    changes.Add(MetricNames()[metric]+(metric==0?"":metric==2?" %":T("/min","/мин"))+" · "+sample[0].ToString("0.##")+" / "+sample[1].ToString("0.##")+
     (sample[0]>sample[1]?T(" higher"," выше"):T(" lower"," ниже")));
   }
   if(changes.Count>0)y=Paragraph(g,T("COMPARED WITH THEIR OWN RECENT GAMES","СРАВНЕНИЕ С ПРЕДЫДУЩИМИ ИГРАМИ"),string.Join("\n",changes),y,width);
   return y;
  }
  string[] MetricNames(){return new[]{"KDA",T("Souls","Души"),T("Results","Результаты"),T("Rank","Ранг"),T("Hero damage","Урон героям"),T("Objectives","Строения"),T("Healing","Лечение"),T("Ally healing","Лечение союзников")};}
  int DrawMatches(Graphics g,ScoutMatch[] h,int y,float width){
   var chosen=h.FirstOrDefault(m=>m.Id==matchSelected);
   if(chosen!=null)return DrawHistoryMatch(g,chosen,y,width);
   string[] names=MetricNames();
   var chooser=new RectangleF(16,y,Math.Min(210,width),34);
   ProfileVisuals.Segment(g,chooser,names[chartMetric]+" ▾",true);
   ActionBox(chooser,()=>{
    var menu=ProfileMenu();menu.Reset();
    for(int i=0;i<names.Length;i++){int index=i;menu.Add(names[i],()=>{chartMetric=index;Invalidate();},index==chartMetric);}
    menu.Show(this,new Point((int)(chooser.X*Zoom),(int)((chooser.Bottom+contentTop-offset)*Zoom)));
   });y+=42;
   DrawChart(g,h.Take(historical==null?20:profileHistoryLimit).Reverse().ToArray(),new RectangleF(16,y,width,220));y+=235;
   var comparisons=new List<string>();
   foreach(int metric in new[]{2,0,4,5,7,1}){
    var windows=ScoutAssessment.CompareWindows(h,metric,Detail);
    if(windows==null)continue;
    string units=metric==2?"%":metric==0?"":T("/min","/мин");
    string delta=(windows[0]-windows[1]).ToString("+0.##;-0.##;0",ScoutProfileData.Culture);
    comparisons.Add((metric==2?T("Win rate","Победы"):names[metric])+" · "+windows[0].ToString("0.##")+units+" / "+windows[1].ToString("0.##")+units+"   Δ "+delta+(metric==2?T(" pp"," п. п."):units));
   }
   if(comparisons.Count>0)y=Paragraph(g,T("LAST 10 VS PREVIOUS 10","ПОСЛЕДНИЕ 10 И ПРЕДЫДУЩИЕ 10"),
    T("Same hero and mode · recorded averages","Тот же герой и режим · средние по записям")+"\n"+string.Join("\n",comparisons),y,width);
   TextAt(g,T("LATEST MATCHES · select a match","ПОСЛЕДНИЕ МАТЧИ · нажмите на матч"),13,Theme.Gold,new RectangleF(16,y,width,25));y+=34;
   bool wide=width>=720;foreach(var m in h){int height=wide?104:154;var box=new RectangleF(16,y,width,height);Theme.Fill(g,Theme.Card,box,10);var image=portraits.Get(m.Hero);if(image!=null)g.DrawImage(image,30,y+17,48,48);Color color=m.Won==true?Theme.Green:m.Won==false?Color.FromArgb(235,122,119):Theme.Muted;using(var pen=new Pen(color,3))g.DrawLine(pen,18,y+14,18,y+height-14);
    TextAt(g,LocalSnapshot.HeroName(m.Hero),16,Theme.Ink,new RectangleF(92,y+12,wide?190:width-100,24));TextAt(g,ScoutProfileData.Date(m.Start)+(m.Badge.HasValue?" · "+Rank(m.Badge.Value):""),11,Theme.Muted,new RectangleF(92,y+40,wide?200:width-100,22));
    TextAt(g,m.Won==true?T("VICTORY","ПОБЕДА"):m.Won==false?T("DEFEAT","ПОРАЖЕНИЕ"):T("UNSCORED","БЕЗ РЕЗУЛЬТАТА"),12,color,new RectangleF(wide?300:30,wide?y+14:y+78,160,20));
    string mode=m.Mode==4?T("Ranked","Рейтинг"):T("Unranked","Без рейтинга");TextAt(g,mode+" · "+ScoutProfileData.Duration(m.Duration),12,Theme.Muted,new RectangleF(wide?300:30,wide?y+40:y+101,210,21));
    float sx=wide?Math.Max(510,width-220):Math.Max(210,width-220);float sy=wide?y+14:y+78;TextAt(g,ScoutStatistics.Value(m.Kills)+" / "+ScoutStatistics.Value(m.Deaths)+" / "+ScoutStatistics.Value(m.Assists)+"   KDA",14,Theme.Ink,new RectangleF(sx,sy,Math.Max(40,width-sx),22));TextAt(g,ScoutProfileData.N(m.Souls)+T(" souls"," душ")+" · Δ "+ScoutStatistics.Value(m.Delta),12,Theme.SoulsBlue,new RectangleF(sx,sy+26,Math.Max(40,width-sx),22));
    long id=m.Id;
    float actionY=y+height-32;
    if(OpenSavedReplay!=null){var action=new RectangleF(box.Right-116,actionY,110,25);ProfileVisuals.Segment(g,action,T("2D Replay","2D-повтор"),true);ActionBox(action,()=>OpenSavedReplay(id));}
    if(OpenSavedMatch!=null){var action=new RectangleF(box.Right-236,actionY,114,25);ProfileVisuals.Segment(g,action,T("Match Review","Разбор матча"),true);ActionBox(action,()=>OpenSavedMatch(id));}
    ActionBox(box,()=>{if(OpenSavedMatch!=null)OpenSavedMatch(id);else {matchesOffset=offset;matchSelected=id;offset=0;Invalidate();}});y+=height+10;
   }if(h.Length==0)y=Paragraph(g,T("No match history","Нет истории матчей"),T("Waiting for available public records.","Ожидание доступных публичных записей."),y,width);return y;
  }
  void DrawChart(Graphics g,ScoutMatch[] h,RectangleF box){Theme.Fill(g,Theme.Card,box,10);var values=h.Select(m=>ScoutProfileData.Metric(m,Detail(m.Id),chartMetric)).ToArray();TextAt(g,MetricNames()[chartMetric]+" · "+values.Count(v=>v.HasValue)+"/"+h.Length+T(" records · oldest → newest"," записей · старые → новые"),12,Theme.Muted,new RectangleF(box.X+16,box.Y+12,box.Width-32,24));var known=values.Where(v=>v.HasValue).Select(v=>v.Value).ToArray();if(known.Length==0){TextAt(g,ScoutProfileData.Missing,20,Theme.Muted,new RectangleF(box.X+24,box.Y+85,box.Width-48,40));return;}
   double min=chartMetric==3?known.Min():0,max=known.Max();if(max<=min)max=min+1;float left=box.X+65,right=box.Right-28,top=box.Y+50,bottom=box.Bottom-36;
   for(int i=0;i<4;i++){float yy=bottom-(bottom-top)*i/3;using(var pen=new Pen(Color.FromArgb(45,62,66)))g.DrawLine(pen,left,yy,right,yy);double v=min+(max-min)*i/3;TextAt(g,chartMetric==3?Rank(ScoutProfileData.StepBadge(v)).Substring(0,3)+" "+ScoutProfileData.StepBadge(v)%10:ScoutProfileData.N(v),10,Theme.Muted,new RectangleF(box.X+10,yy-7,52,28));}
   PointF? previous=null;for(int i=0;i<h.Length;i++){if(!values[i].HasValue){previous=null;continue;}float x=h.Length==1?(left+right)/2:left+i*(right-left)/(h.Length-1),y=bottom-(float)((values[i].Value-min)/(max-min))*(bottom-top);var point=new PointF(x,y);Color c=h[i].Won==true?Theme.Green:h[i].Won==false?Color.FromArgb(235,122,119):Theme.Muted;if(previous.HasValue)using(var pen=new Pen(Color.FromArgb(118,165,168),1.5f))g.DrawLine(pen,previous.Value,point);using(var brush=new SolidBrush(c))g.FillEllipse(brush,x-4,y-4,8,8);previous=point;long chartMatch=h[i].Id;ActionBox(new RectangleF(x-9,y-9,18,18),()=>{matchesOffset=offset;matchSelected=chartMatch;offset=0;HideTip();Invalidate();});TipBox(new RectangleF(x-9,y-9,18,18),ScoutProfileData.Date(h[i].Start)+" · "+LocalSnapshot.HeroName(h[i].Hero)+"\n"+MetricNames()[chartMetric]+": "+(chartMetric==3?Rank(h[i].Badge.Value):ScoutProfileData.N(values[i]))+" · "+(h[i].Won==true?T("Victory","Победа"):h[i].Won==false?T("Defeat","Поражение"):T("Unscored","Без результата")));}
   TextAt(g,T("Hover a point for match details","Наведите на точку для подробностей"),11,Theme.Muted,new RectangleF(left,box.Bottom-23,right-left,20));
  }
  int Paragraph(Graphics g,string title,string body,int y,float width){int height;using(var f=new Font("Bahnschrift",14,FontStyle.Regular,GraphicsUnit.Pixel))height=(int)Math.Ceiling(g.MeasureString(body,f,(int)Math.Max(80,width-36)).Height)+65;Theme.Fill(g,Theme.Card,new RectangleF(16,y,width,height),10);TextAt(g,title,13,Theme.Gold,new RectangleF(34,y+14,width-36,23));TextAt(g,body,14,Theme.Ink,new RectangleF(34,y+43,width-36,height-48));return y+height+14;}
  int DrawSources(Graphics g,ScoutProfile p,RowData data,int y,float width){Button(g,showSources?T("Hide sample & sources","Скрыть выборку и источники"):T("Show sample & sources · public data, inferred parties","Выборка и источники · публичные данные, предполагаемые пати"),new RectangleF(16,y,width,42),()=>showSources=!showSources,showSources);y+=54;if(!showSources)return y;string date=p.Fetched==DateTime.MinValue?ScoutProfileData.Missing:p.Fetched.ToLocalTime().ToString("g",ScoutProfileData.Culture);string body=T("History updated: ","История обновлена: ")+date+T(". Public normal-mode ranked and unranked matches. Healing includes the source's total; ally healing is separate. ",". Публичные обычные и рейтинговые матчи. Лечение — общий счётчик источника; лечение союзников отдельно. ");body+=T("Rank source: match #","Источник ранга: матч №")+p.RankMatch+" · "+(p.RankFetched==DateTime.MinValue?ScoutProfileData.Missing:p.RankFetched.ToLocalTime().ToString("g",ScoutProfileData.Culture))+". ";foreach(var tag in data.Tags)body+=tag.Label+": "+tag.Reason+". ";PartyInfo party;if(Parties.TryGetValue(p.Account,out party)&&party.Confidence!=PartyConfidence.Unknown)body+=party.Reason;y=Paragraph(g,T("SAMPLE & SOURCES","ВЫБОРКА И ИСТОЧНИКИ"),body,y,width);
   foreach(var mate in (p.Mates??new HistoricalMate[0]).OrderByDescending(m=>m.Matches).Take(5)){
    var known=Rows.FirstOrDefault(r=>r.Account==mate.Account);var shared=ScoutStatistics.History(p).Where(m=>mate.MatchIds.Contains(m.Id)).ToArray();
    string name=known==null?"Account "+mate.Account:known.Name;
    string evidence=mate.Matches+T(" shared matches in the API friendship sample. Historical party ID: unavailable. Last shared match in cached history: "," общих матчей в выборке дружбы API. Исторический ID пати: недоступен. Последняя общая игра в кеше: ")+(shared.Length==0?ScoutProfileData.Missing:ScoutProfileData.Date(shared.Max(m=>m.Start)));
    y=Paragraph(g,name,evidence,y,width);
   }return y;}
 }
}
