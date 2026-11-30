using System;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  public PlayerMemory Memory;
  public Action<long> OpenSavedMatch;
  public Action<long> OpenSavedReplay;
  public Action<string> SearchPlayers;
  public Action OpenLastMatch;
  public long CurrentMatch;
  ScoutRow historical;
  ScoutRow historicalFocus;
  ScoutProfile historicalFocusSource;
  Action historicalBack;
  string historicalLabel;
  int profileHistoryLimit=20;
  long quickAccount;
  int rosterTop=110;
  public long HistoricalAccount{get{return Visible&&historical!=null?historical.Account:0;}}
  ScoutRow ActiveProfile{
   get{
    if(historical==null)return Rows.FirstOrDefault(r=>r.Account==selected);
    if(historical.Hero>0||Service==null)return historical;
    var p=Service.Get(historical.Account);
    if(!p.Loaded)return historical;
    if(!ReferenceEquals(p,historicalFocusSource)||historicalFocus==null||historicalFocus.Account!=historical.Account||historicalFocus.Name!=historical.Name){
     int main=ProfileHero.Leading(ScoutStatistics.History(p)).Id;
     historicalFocus=main<=0?historical:new ScoutRow{Account=historical.Account,Name=historical.Name,Hero=main};
     historicalFocusSource=p;
    }
    return historicalFocus;
   }
  }
  public void OpenHistorical(long account,string name,int hero,Action back=null,string backLabel=null,int historyLimit=20){
   if(account<=0||account>uint.MaxValue)return;
   var previous=ActiveProfile;
   var previousHistorical=historical;var previousBack=historicalBack;
   var previousLabel=historicalLabel;int previousLimit=profileHistoryLimit;
   var priorFilter=advancedFilter;
   int oldOffset=offset,oldTeams=teamOffset,tab=profileTab,filter=historyFilter,oldMatchesOffset=matchesOffset,oldChart=chartMetric;
   long chosenMatch=matchSelected;
   int priorHero=analyticsHero,priorMode=analyticsMode,priorScope=analyticsLimit;
   string priorTab=analyticsTab;long priorAnalyticsMatch=analyticsMatch;
   bool oldCurrentHero=currentHeroOnly,oldSources=showSources,oldStyleAll=styleAll;
   historical=new ScoutRow{Account=account,Name=string.IsNullOrWhiteSpace(name)?"Account "+account:name,Hero=hero};
   historicalLabel=backLabel;profileHistoryLimit=historyLimit;
   historicalBack=back==null?null:(Action)(()=>{
    if(previous!=null&&(previousHistorical!=null||Rows.Any(r=>r.Account==previous.Account))){
     historical=previousHistorical;historicalBack=previousBack;OpenProfile(previous);
     historicalLabel=previousLabel;profileHistoryLimit=previousLimit;
     offset=oldOffset;teamOffset=oldTeams;profileTab=tab;historyFilter=filter;advancedFilter=priorFilter;
     matchSelected=chosenMatch;matchesOffset=oldMatchesOffset;currentHeroOnly=oldCurrentHero;showSources=oldSources;
     styleAll=oldStyleAll;chartMetric=oldChart;
     analyticsHero=priorHero;analyticsMode=priorMode;analyticsLimit=priorScope;analyticsTab=priorTab;analyticsMatch=priorAnalyticsMatch;
     RefreshProfile();ProfileSelectionChanged();
    }
    back();
   });
   OpenProfile(historical);
  }
  void EditNote(ScoutRow row){
   var rank=Service==null?null:Rank(Service.Get(row.Account).Badge);
   string avatar=System.IO.Path.Combine(SettingsManager.Folder,"scout-cache","profiles","avatar-"+row.Account+".png");
   PlayerMemoryWindow.Edit(FindForm(),Memory,row.Account,row.Name,rank,avatar,OpenSavedMatch);Invalidate();
  }
  void OpenNotes(){
   if(Memory==null)return;
   PlayerMemoryWindow.Library(FindForm(),Memory,n=>{
    var row=Rows.FirstOrDefault(r=>r.Account==n.Account);
    if(row!=null)OpenProfile(row);
    else OpenHistorical(n.Account,n.Name,Memory.Encounters(n.Account).Select(e=>e.Hero).FirstOrDefault());
   });Invalidate();
  }
  public void ShowNotes(){OpenNotes();}
  void HeaderButton(Graphics g,string label,RectangleF box,Action action){
   Theme.Fill(g,Theme.Card,box,6);
   TextAt(g,label,13,Theme.Green,new RectangleF(box.X+8,box.Y+5,box.Width-14,21));ActionBox(box,action,false);
  }
  int DrawMatchOverview(Graphics g){
   var quick=Rows.FirstOrDefault(r=>r.Account==quickAccount&&MatchesSearch(r));
   if(quick!=null&&H<440)return DrawQuick(g,quick,103);
   int y=103;
   TextAt(g,T("MATCH OVERVIEW","ОБЗОР МАТЧА"),12,Theme.Gold,new RectangleF(16,y,W-32,20));
   foreach(int team in new[]{3,2}){
    var roster=Rows.Where(r=>r.Team==team).ToArray();
    var people=roster.Select(Data).ToArray();
    var likely=roster.Select(r=>{PartyInfo p;return Parties.TryGetValue(r.Account,out p)?p:null;})
     .Where(p=>p!=null&&p.Confidence==PartyConfidence.Likely).Select(p=>p.Group).Distinct().Count();
    string line=T("Rank ","Ранг ")+people.Count(p=>ScoutProfileData.RankStep(p.Profile.Badge).HasValue)+"/"+roster.Length+
     "  ·  "+T("History ","История ")+people.Count(p=>p.Profile.Loaded)+"/"+roster.Length+
     "  ·  MAIN "+people.Count(p=>p.Tags.Any(t=>t.Key=="main"))+
     "  ·  "+T("Tagged ","Отмечены ")+people.Count(p=>p.Tags.Length>0);
    string extra=T("Likely parties ","Вероятные пати ")+likely+"  ·  "+T("Notes ","Заметки ")+roster.Count(r=>Memory!=null&&Memory.HasNote(r.Account));
    y+=21;TextAt(g,Patrons.Name(team),13,team==3?Theme.SoulsBlue:Theme.Gold,new RectangleF(16,y,124,22));
    TextAt(g,line+(W>=720?"  ·  "+extra:""),12,Theme.Ink,new RectangleF(140,y,W-154,22));
    if(W<720){y+=19;TextAt(g,extra,11,Theme.Muted,new RectangleF(140,y,W-154,20));}
   }
   return quick==null?y+29:DrawQuick(g,quick,y+28);
  }
  RowData quickData;
  ScoutAssessment quickAssessment;
  bool? quickAlly;
  int DrawQuick(Graphics g,ScoutRow row,int y){
   var data=Data(row);var ally=IsAlly(row);
   if(quickData!=data||quickAlly!=ally){quickData=data;quickAlly=ally;quickAssessment=ScoutAssessment.Create(data.Recent,row.Hero,_=>null,ally);}
   var note=Memory==null?null:Memory.Note(row.Account);
   Theme.Fill(g,Color.FromArgb(26,43,49),new RectangleF(16,y,W-32,167),9);
   var portrait=portraits.Get(row.Hero);if(portrait!=null)g.DrawImage(portrait,27,y+10,30,30);
   TextAt(g,row.Name,15,Theme.Ink,new RectangleF(67,y+7,W-126,24));
   TextAt(g,LocalSnapshot.HeroName(row.Hero)+"  ·  "+Rank(data.Profile.Badge)+"  ·  "+data.OnHero+"/"+data.Recent.Length+
    (data.HeroRate.Length>0?"  ·  WR "+data.HeroRate:""),12,Theme.Muted,new RectangleF(67,y+30,W-105,22));
   HeaderButton(g,"×",new RectangleF(W-52,y+8,25,26),()=>{quickAccount=0;Invalidate();});
   TextAt(g,string.Join("  ·  ",data.Tags.Select(t=>t.Label)),12,Theme.Green,new RectangleF(25,y+52,W-50,19));
   var lines=quickAssessment.Observations.Take(2).ToArray();
   for(int i=0;i<lines.Length;i++)TextAt(g,lines[i],11,Theme.Ink,new RectangleF(25,y+72+i*18,W-50,18));
   TextAt(g,note==null?"":T("Personal note  ","Личная заметка  ")+note.Text.Replace('\n',' ').Replace('\r',' '),12,Theme.Gold,new RectangleF(25,y+111,W-50,20));
   HeaderButton(g,T("Open profile","Открыть профиль"),new RectangleF(25,y+135,150,25),()=>OpenProfile(row));
   if(Memory!=null)HeaderButton(g,T("Personal note","Личная заметка"),new RectangleF(184,y+135,144,25),()=>EditNote(row));
   return y+177;
  }
  void DrawRowMemory(Graphics g,ScoutRow row,int x,int y,int width,int height){
   if(Memory==null||!Options.HighlightNotes)return;
   var note=Memory.Note(row.Account);int count=Memory.Count(row.Account,CurrentMatch);
   if(note==null&&count==0)return;
   var spot=new RectangleF(x+width-95,y+height-29,85,23);
   if(note!=null){
    WorkspaceSkin.Card(g,spot,VisualSettings);
    ScoutGlyphs.Draw(g,"note",new RectangleF(spot.X+8,spot.Y+4,14,14),WorkspaceSkin.Gold);
    TextAt(g,count>0?count.ToString():"",12,WorkspaceSkin.Text,new RectangleF(spot.X+25,spot.Y+3,22,19));
    var action=spot;action.Y+=rosterTop-offset;
    action=RectangleF.Intersect(action,new RectangleF(0,rosterTop,W,Math.Max(0,H-rosterTop)));
    if(!action.IsEmpty)ActionBox(action,()=>EditNote(row),false);
   }else TextAt(g,"×"+count,11,WorkspaceSkin.Muted,spot);
   var tags=note==null?new PersonalTag[0]:note.Tags;
   for(int i=0;i<Math.Min(3,tags.Length);i++)using(var brush=new SolidBrush(Color.FromArgb(unchecked((int)0xff000000)|tags[i].Color)))
    g.FillEllipse(brush,x+width-42+i*9,spot.Y+9,6,6);
   spot.Y+=rosterTop-offset;
   tips.Add(new System.Collections.Generic.KeyValuePair<RectangleF,string>(spot,
    note==null?T("Previous encounters: ","Предыдущих встреч: ")+count:
    T("Open personal note","Открыть личную заметку")+(tags.Length>0?"\n"+string.Join(", ",tags.Take(3).Select(t=>t.Name)):"")));
  }
  int DrawMemory(Graphics g,ScoutRow row,int y,float width){
   if(Memory==null)return y;
   var note=Memory.Note(row.Account);
   var history=Memory.Encounters(row.Account).Where(e=>e.Match!=CurrentMatch||historical!=null).ToArray();
   Button(g,note==null?T("Add personal note","Добавить личную заметку"):T("Edit personal note","Редактировать заметку"),
    new RectangleF(16,y,Math.Min(width,230),38),()=>EditNote(row));y+=47;
   if(note!=null){
    string date=note.Modified==default(DateTime)?"":note.Modified.ToLocalTime().ToString("g",ScoutProfileData.Culture);
    y=Paragraph(g,T("PERSONAL NOTE","ЛИЧНАЯ ЗАМЕТКА")+"  "+date,note.Text,y,width);
    float x=16;
    foreach(var tag in note.Tags){
     float span=Math.Min(206,Math.Max(73,tag.Name.Length*7+22));
     if(x+span>W-16){x=16;y+=28;}
     Theme.Fill(g,Color.FromArgb(34,52,56),new RectangleF(x,y,span,24),5);
     using(var brush=new SolidBrush(Color.FromArgb(unchecked((int)0xff000000)|tag.Color)))g.FillEllipse(brush,x+6,y+8,8,8);
     TextAt(g,tag.Name,12,Theme.Ink,new RectangleF(x+18,y+3,span-21,20));x+=span+7;
    }
    if(note.Tags.Length>0)y+=33;
   }
   if(history.Length==0)return y;
   int allies=history.Count(e=>e.Team==e.OwnTeam);
   y=Paragraph(g,T("PREVIOUS ENCOUNTERS","ПРЕДЫДУЩИЕ ВСТРЕЧИ"),T("Met ","Встречались ")+history.Length+"  ·  "+
    T("Allies ","Союзники ")+allies+"  ·  "+T("Opponents ","Противники ")+(history.Length-allies)+"\n"+
    T("Last met ","Последняя встреча ")+history[0].Date.ToLocalTime().ToString("dd MMM yyyy",ScoutProfileData.Culture),y,width);
   foreach(var entry in history.Take(5)){
    var label=entry.Date.ToLocalTime().ToString("dd MMM",ScoutProfileData.Culture)+" · "+LocalSnapshot.HeroName(entry.Hero)+" · "+
     (entry.Team==entry.OwnTeam?T("Ally","Союзник"):T("Opponent","Противник"))+" · #"+entry.Match+
     (entry.Winner.HasValue?(entry.Winner==entry.OwnTeam?T(" · Won"," · Победа"):T(" · Lost"," · Поражение")):"");
    if(OpenSavedMatch!=null)Button(g,label,new RectangleF(16,y,width,36),()=>OpenSavedMatch(entry.Match));
    else TextAt(g,label,13,Theme.Muted,new RectangleF(16,y,width,34));
    y+=42;
   }
   return y;
  }
 }
}
