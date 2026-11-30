using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.IO;

namespace DeadlockOverlay {
 sealed partial class ReviewSheet {
  string[] HumanMetrics{get{return new[]{T("Net worth","Ценность героя"),T("Hero damage","Урон героям"),T("Structure damage","Урон строениям"),T("Ally healing","Лечение союзников"),T("Kills","Убийства"),T("Deaths","Смерти")};}}
  ReviewParticipant Entry(Player p){return data==null?null:data.Player(p);}
  ImpactRow ScoreFor(Player p){return rows.FirstOrDefault(r=>r.Player==p);}
  Player AtSlot(int slot){var identity=data==null?null:data.Slot(slot);return identity==null?null:summary.Players.FirstOrDefault(p=>p.AccountId==identity.Account&&p.Hero==identity.Hero&&p.Team==identity.Team);}
  void DrawPlayer(Graphics g){
   var p=primary;if(p==null){Empty(g,T("Player details unavailable","Нет данных об игроке"));return;}
   float a=Math.Min(325,W*.37f),b=W-a-53;
   var heroBox=new RectangleF(16,16,a,391);Plate(g,heroBox,true);
   var banner=new Rectangle((int)heroBox.X+2,(int)heroBox.Y+2,(int)heroBox.Width-4,223);
   if(HeroArtResolver.HasArt(p.Hero)){
    HeroArtResolver.Draw(g,p.Hero,p.HeroName,banner,HeroArtSize.Featured);
    using(var fade=new System.Drawing.Drawing2D.LinearGradientBrush(banner,Color.FromArgb(0,WorkspaceSkin.Solid),WorkspaceSkin.Solid,90f)){
     fade.InterpolationColors=new System.Drawing.Drawing2D.ColorBlend{Positions=new[]{0f,.72f,1f},Colors=new[]{Color.FromArgb(0,WorkspaceSkin.Solid),Color.FromArgb(0,WorkspaceSkin.Solid),WorkspaceSkin.Solid}};g.FillRectangle(fade,banner);
    }
   }else Portrait(g,p,new RectangleF(heroBox.X+30,45,123,123));
   WriteText(g,p.HeroName,27,Team(p.Team),31,202,a-29,36,true);
   WriteText(g,DisplayName(p),20,WorkspaceSkin.Text,31,237,a-29,31,true);
   WriteText(g,Patrons.Name(p.Team)+"  ·  "+Rank(p),12,WorkspaceSkin.Muted,31,273,a-29,22);
   var score=ScoreFor(p);
   WriteText(g,score!=null&&score.Score.HasValue?N(score.Score,true)+" "+score.Grade:"—",31,WorkspaceSkin.Teal,31,307,a*.52f-12,39,true);
   WriteText(g,Triplet(p),15,WorkspaceSkin.Text,20+a*.55f,319,a*.45f-22,32,true);
   WriteText(g,T("Impact Score","Индекс вклада"),11,WorkspaceSkin.Muted,32,352,a*.52f-12,18);
   WriteText(g,"K / D / A",11,WorkspaceSkin.Muted,20+a*.55f,352,a*.45f-22,18);
   float x=16+a+16;
   var entry=Entry(p);var record=entry==null?null:entry.Detail;
   var counters=new[]{p.Damage,p.ObjectDamage,p.Healing,p.Souls};
   Color[] colors={Theme.HeroDamage,Theme.StructureDamage,Theme.Healing,WorkspaceSkin.Blue};
   string[] labels={T("Hero damage","Урон героям"),T("Structures","Строения"),T("Healing","Лечение"),T("Souls","Души")};
   Plate(g,new RectangleF(x,16,b,119));
   float block=(b-24)/4;
   for(int i=0;i<4;i++){
    float bx=x+12+block*i;
    WriteText(g,labels[i],12,WorkspaceSkin.Muted,bx,40,block-5,21);
    WriteText(g,ScoutProfileData.N(counters[i]),22,colors[i],bx,66,block-4,37,true);
    if(counters[i].HasValue)hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(bx,65,block,36),labels[i]+" · "+N(counters[i])));
   }
   Plate(g,new RectangleF(x,149,b,169));
   WriteText(g,T("Team contribution","Вклад в команду"),19,WorkspaceSkin.Text,x+14,165,b-28,28,true);
   for(int i=0;i<4;i++){
    long? amount=counters[i];var all=i==0?ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Damage):
     i==1?ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.ObjectDamage):i==2?ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Healing):ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Souls);
    var share=ReviewComparison.TeamShare(amount,all);float y=195+i*27;
    WriteText(g,labels[i],12,WorkspaceSkin.Muted,x+14,y,b*.30f,19);
    Meter(g,x+b*.33f,y+7,b*.46f,share/100,colors[i]);
    WriteText(g,share.HasValue?share.Value.ToString("0.#",ScoutProfileData.Culture)+"%":"—",14,colors[i],x+b*.81f,y,b*.18f,22,true);
   }
   float bottom=332;
   Plate(g,new RectangleF(x,bottom,b,75));var allies=summary.Players.Where(m=>m.Team==p.Team&&m.Souls.HasValue).ToArray();
   float split=b*.52f;
   WriteText(g,T("Souls vs team average","Души к среднему по команде"),12,WorkspaceSkin.Muted,x+14,bottom+10,split-22,22);
   double? delta=allies.Length==6&&p.Souls.HasValue?p.Souls.Value-allies.Average(m=>m.Souls.Value):(double?)null;
   WriteText(g,ReviewComparison.Format(delta,false,true),18,WorkspaceSkin.Blue,x+14,bottom+34,split-20,30,true);
   long? teamKills=ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Kills);
   var participation=ReviewComparison.TeamShare(p.Kills+p.Assists,teamKills);
   WriteText(g,T("Kill participation","Участие в убийствах"),12,WorkspaceSkin.Muted,x+split,bottom+10,b-split-12,22);
   WriteText(g,participation.HasValue?participation.Value.ToString("0.#",ScoutProfileData.Culture)+"%":"—",18,WorkspaceSkin.Gold,x+split,bottom+34,b-split-12,30,true);
   hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x+split,bottom+34,b-split-12,30),
    T("Kills + assists ÷ team kills","(Убийства + помощь) ÷ убийства команды")));
   float half=(W-50)/2,y0=422;
   var edges=data==null||entry==null||!data.VerifiedDamageMatrix?new ReviewDamage[0]:data.Damage;
   var dealt=edges.Where(e=>entry!=null&&e.Dealer==entry.Slot).OrderByDescending(e=>e.Amount).ToArray();
   var received=edges.Where(e=>entry!=null&&e.Target==entry.Slot).OrderByDescending(e=>e.Amount).ToArray();
   DrawRival(g,T("Most damage dealt to","Больше всего урона нанесено"),dealt,true,new RectangleF(16,y0,half,120));
   DrawRival(g,T("Most damage taken from","Больше всего урона получено"),received,false,new RectangleF(32+half,y0,half,120));
   Plate(g,new RectangleF(16,555,half,143));
   WriteText(g,T("Recorded items","Предметы в записи"),18,WorkspaceSkin.Text,30,569,half-27,25,true);
   DrawItems(g,p,30,605,half-28,false);
   var known=ReviewInventoryAnalysis.Build(record,catalogue.Get);
   var counts=known.UniqueShopCategories.OrderByDescending(v=>v.Value)
    .Select(v=>(v.Key=="weapon"?T("Weapon","Оружие"):v.Key=="spirit"?T("Spirit","Дух"):v.Key=="vitality"?T("Vitality","Живучесть"):T("Other","Другое"))+
     " "+(100d*v.Value/known.UniqueShopItems).ToString("0",ScoutProfileData.Culture)+"%");
      var lastEvents=known.Events.Reverse().Where(v=>v.Item!=null).Take(2).ToArray();
   for(int i=0;i<lastEvents.Length;i++){
    var ev=lastEvents[i];
    WriteText(g,Clock(ev.Second)+" · "+(ev.Sale?T("Sold ","Продан "):"")+ev.Item.Name,
     11,ev.Sale?WorkspaceSkin.Violet:WorkspaceSkin.Muted,30,642+i*18,half-28,18);
   }
   if(lastEvents.Length==0)WriteText(g,string.Join(" · ",counts),12,WorkspaceSkin.Muted,30,661,half-28,24);
   Plate(g,new RectangleF(32+half,555,half,143));
   WriteText(g,T("Match highlights","Достижения в матче"),18,WorkspaceSkin.Text,46+half,569,half-26,25,true);
   var highlights=ReviewComparison.Leaders(rows).Where(l=>l.Available==summary.Players.Length&&l.Value>0&&l.Players.Contains(p)).ToArray();
   for(int i=0;i<highlights.Length&&i<4;i++)WriteText(g,highlights[i].Label+" · "+N(highlights[i].Value),13,WorkspaceSkin.Teal,46+half,599+i*20,half-28,20);
   if(highlights.Length==0)WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,46+half,599,half-28,22);
   bool columns=W>=760;
   DrawIncrements(g,record,new RectangleF(16,710,columns?half:W-32,181));
   DrawDamageSources(g,entry,new RectangleF(columns?32+half:16,columns?710:905,columns?half:W-32,158));
   DrawAbilityDamage(g,entry,new RectangleF(16,columns?905:1075,W-32,170));
   DrawReplayLinks(g,p,new RectangleF(16,columns?1087:1257,W-32,148));
  }
  void DrawReplayLinks(Graphics g,Player player,RectangleF box){
   Plate(g,box,true);
   WriteText(g,T("Actions on the map","Действия на карте"),17,WorkspaceSkin.Text,box.X+14,box.Y+9,box.Width-28,25,true);
   if(data==null||Entry(player)==null){WriteText(g,T("Event data unavailable","Данные событий недоступны"),12,WorkspaceSkin.Muted,box.X+14,box.Y+42,box.Width-28,24);return;}
   if(replayLinkData!=data||replayLinkPlayer!=player||replayCatalogueRevision!=catalogue.CatalogueRevision){
    replayLinkData=data;replayLinkPlayer=player;replayCatalogueRevision=catalogue.CatalogueRevision;
    var events=new ReplaySequence(summary,data,catalogue.Get).Entries.Where(e=>e.Actor==player||e.Target==player).ToArray();
    playerReplayLinks=new[]{events.FirstOrDefault(e=>e.Kill&&e.Actor==player),events.FirstOrDefault(e=>e.Target==player&&e.Category==ReplayCategory.Combat),events.FirstOrDefault(e=>e.Category==ReplayCategory.Acquisition),events.FirstOrDefault(e=>e.Category==ReplayCategory.Sale)}.Where(e=>e!=null).OrderBy(e=>e.Second).ToArray();
   }
   if(playerReplayLinks.Length==0){WriteText(g,T("No linked actions recorded","Нет записанных действий игрока"),12,WorkspaceSkin.Muted,box.X+14,box.Y+42,box.Width-28,24);return;}
   for(int i=0;i<playerReplayLinks.Length;i++){
    var ev=playerReplayLinks[i];var row=new RectangleF(box.X+10,box.Y+36+i*25,box.Width-20,22);
    WriteText(g,"↗  "+Clock(ev.Second)+"  ·  "+ev.Label(catalogue.Get),12,ev.Color,row.X+5,row.Y,row.Width-10,row.Height);
    replayLinks.Add(new KeyValuePair<RectangleF,ReplayEntry>(row,ev));hints.Add(new KeyValuePair<RectangleF,string>(row,T("Open this action in 2D Replay","Открыть это действие в 2D-повторе")));
   }
  }
  MatchIntelligence replayLinkData;
  Player replayLinkPlayer;
  int replayCatalogueRevision;
  ReplayEntry[] playerReplayLinks=new ReplayEntry[0];
  void DrawAbilityDamage(Graphics g,ReviewParticipant entry,RectangleF box){
   Plate(g,box,true);WriteText(g,T("Recorded ability damage","Урон записанных способностей"),17,WorkspaceSkin.Text,box.X+14,box.Y+9,box.Width-28,26,true);
   WriteText(g,T("Exact source names + hero identity · separate from aggregate totals","Точные имена источников и герой · отдельно от общих итогов"),11,WorkspaceSkin.Muted,box.X+14,box.Y+37,box.Width-28,20);
   var abilities=catalogue.DamageAbilities(entry,data);
   var sources=entry==null||data==null||data.NamedDamageSources==null?new ReviewDamageSource[0]:data.NamedDamageSources.Where(s=>s.Slot==entry.Slot&&s.Amount>0).ToArray();
   var confirmed=abilities.Select(a=>new{Item=a,Source=sources.FirstOrDefault(s=>s.Category==a.ClassName)}).Where(a=>a.Source!=null).OrderByDescending(a=>a.Source.Amount).Take(4).ToArray();
   if(confirmed.Length==0){WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,box.X+14,box.Y+70,box.Width-28,24);return;}
   float width=(box.Width-28)/2;
   for(int i=0;i<confirmed.Length;i++){
    var row=confirmed[i];float x=box.X+14+(i%2)*width,y=box.Y+65+(i/2)*43;
    var image=pictures.Get(Path.Combine(HudAdvice.IconFolder,row.Item.Id+".png"));if(image!=null)g.DrawImage(image,new RectangleF(x,y,29,29));
    WriteText(g,row.Item.Name,12,WorkspaceSkin.Text,x+35,y,width-43,18,true);
    WriteText(g,N(row.Source.Amount),13,WorkspaceSkin.Violet,x+35,y+17,width-43,21,true);
   }
  }
  void DrawDamageSources(Graphics g,ReviewParticipant entry,RectangleF box){
   Plate(g,box,true);
   WriteText(g,T("Damage by source","Урон по источникам"),16,WorkspaceSkin.Text,box.X+13,box.Y+11,box.Width-27,25,true);
   WriteText(g,T("Damage matrix · linked opponents","Матрица урона · подтверждённые соперники команды"),10,WorkspaceSkin.Muted,box.X+13,box.Y+37,box.Width-27,18);
   var source=entry==null||data==null||!data.VerifiedDamageMatrix||data.DamageSources==null?new ReviewDamageSource[0]:
    data.DamageSources.Where(s=>s.Slot==entry.Slot).OrderByDescending(s=>s.Amount).ToArray();
   if(source.Length==0){WriteText(g,ScoutProfileData.Missing,12,WorkspaceSkin.Muted,box.X+13,box.Y+68,box.Width-28,22);return;}
   long maximum=source.Max(s=>s.Amount);
   for(int i=0;i<source.Length&&i<4;i++){
    var row=source[i];
    string label=row.Category=="weapon"?T("Bullets","Пули"):row.Category=="melee"?T("Melee","Ближний бой"):
     row.Category=="ability"?T("Abilities","Способности"):T("Miscellaneous","Прочее");
    float y=box.Y+60+i*21;
    Color color=row.Category=="ability"?WorkspaceSkin.Violet:row.Category=="weapon"?WorkspaceSkin.Gold:WorkspaceSkin.Teal;
    WriteText(g,label,11,WorkspaceSkin.Muted,box.X+13,y,box.Width*.29f,19);
    Meter(g,box.X+box.Width*.33f,y+7,box.Width*.43f,maximum>0?(double?)row.Amount/maximum:null,color);
    WriteText(g,N(row.Amount),11,color,box.X+box.Width*.80f,y,box.Width*.20f-8,19,true);
   }
  }
  void DrawRival(Graphics g,string label,ReviewDamage[] links,bool dealt,RectangleF box){
   Plate(g,box);
   WriteText(g,label,17,WorkspaceSkin.Text,box.Left+14,box.Top+11,box.Width-28,24,true);
   var top=links.FirstOrDefault();var p=top==null?null:AtSlot(dealt?top.Target:top.Dealer);
   if(p==null){WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,box.Left+14,box.Top+56,box.Width-28,22);return;}
   Portrait(g,p,new RectangleF(box.Left+14,box.Top+48,48,48));
   WriteText(g,DisplayName(p),15,WorkspaceSkin.Text,box.Left+73,box.Top+48,box.Width-87,23,true);
   var total=links.Sum(x=>x.Amount);double share=total==0?0:100d*top.Amount/total;
   WriteText(g,N(top.Amount)+"  ·  "+share.ToString("0.#",ScoutProfileData.Culture)+"% "+T("of recorded matrix","в записанной матрице"),
    14,Theme.HeroDamage,box.Left+73,box.Top+76,box.Width-87,24);
  }
  void DrawIncrements(Graphics g,ScoutMatchDetail record,RectangleF box){
   Plate(g,box);
   WriteText(g,T("Damage between recorded checkpoints","Урон между записанными срезами"),17,WorkspaceSkin.Text,box.X+14,box.Y+11,box.Width-28,27,true);
   var intervals=record==null?new Tuple<int,int,long>[0]:record.Timeline.Zip(record.Timeline.Skip(1),(a,b)=>
    a.Damage.HasValue&&b.Damage>=a.Damage?Tuple.Create(a.Second,b.Second,b.Damage.Value-a.Damage.Value):null)
    .Where(pair=>pair!=null&&pair.Item1>=0&&pair.Item2<=record.Seconds).ToArray();
   if(intervals.Length==0){WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,box.X+15,box.Y+55,box.Width-28,25);return;}
   float width=(box.Width-39)/Math.Max(1,intervals.Length);long max=Math.Max(1,intervals.Max(p=>p.Item3));
   var peak=intervals.OrderByDescending(p=>p.Item3).First();
   WriteText(g,Clock(peak.Item1)+" – "+Clock(peak.Item2)+" · "+N(peak.Item3),11,WorkspaceSkin.Gold,box.X+14,box.Y+37,box.Width-28,18);
   for(int i=0;i<intervals.Length;i++){
    var interval=intervals[i];float x=box.X+18+i*width,bar=(float)(interval.Item3*80d/max);
    if(bar>0)Theme.Fill(g,interval.Item3==max?WorkspaceSkin.Gold:WorkspaceSkin.Teal,new RectangleF(x,box.Bottom-35-bar,Math.Max(1,width-7),bar),2);
    if(width>=32)WriteText(g,Clock(interval.Item2),9,WorkspaceSkin.Muted,x,box.Bottom-27,width-3,19);
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x,box.Bottom-116,width,90),Clock(interval.Item1)+" – "+Clock(interval.Item2)+" · "+N(interval.Item3)));
   }
  }
  void Empty(Graphics g,string label){
   Plate(g,new RectangleF(16,16,W-32,130));
   WriteText(g,label,18,WorkspaceSkin.Muted,34,54,W-68,55,true);
  }
  void DrawMvp(Graphics g){
   var best=rows.FirstOrDefault(r=>r.Score.HasValue);if(best==null){
    Empty(g,T("Impact Score requires all 12 complete stat lines.","Для индекса вклада нужны полные показатели всех 12 игроков."));
   }else{
    var p=best.Player;Plate(g,new RectangleF(16,16,W-32,185),true);
    Portrait(g,p,new RectangleF(32,28,142,150));
    WriteText(g,T("MATCH MVP · DEADLOCK HELPER","MVP МАТЧА · DEADLOCK HELPER"),13,WorkspaceSkin.Gold,190,40,W-222,26,true);
    WriteText(g,DisplayName(p),28,WorkspaceSkin.Text,190,68,W-404,40,true);
    WriteText(g,p.HeroName+" · "+Patrons.Name(p.Team),14,WorkspaceSkin.Muted,191,111,W-223,22);
    WriteText(g,SummaryView.Strength(best),14,WorkspaceSkin.Teal,191,139,W-223,28);
    WriteText(g,N(best.Score,true)+" "+best.Grade,34,WorkspaceSkin.Victory,W-198,58,168,54,true);
    hits.Add(new KeyValuePair<RectangleF,Player>(new RectangleF(16,16,W-32,185),p));
   }
   var cards=new List<Tuple<string,Player,string,Color,string>>();
   foreach(int team in new[]{2,3}){
    var top=rows.FirstOrDefault(r=>r.Player.Team==team&&r.Score.HasValue);
    if(top!=null)cards.Add(Tuple.Create(Patrons.Name(team)+" · "+T("Team MVP","MVP команды"),top.Player,N(top.Score,true),Team(team),
      SummaryView.Strength(top)));
   }
   foreach(var leader in ReviewComparison.Leaders(rows).Where(r=>r.Unit!=" pts"&&r.Unit!=" баллов").Concat(
    new[]{ReviewComparison.TeamDamageLeader(summary.Players)}.Where(r=>r!=null))){
    if(leader.Value<=0)continue;
    string reason=leader.Players.Length>1?T("Joint lead","Совместное лидерство")+" · "+string.Join(", ",leader.Players.Select(DisplayName)):
     leader.Available==summary.Players.Length?T("Highest recorded value","Наибольшее записанное значение"):
      leader.Available+"/"+summary.Players.Length+" "+T("stat lines available","строк с данными");
    cards.Add(Tuple.Create(leader.Label,leader.Players[0],N(leader.Value,leader.Unit=="%")+leader.Unit,WorkspaceSkin.Teal,reason));
   }
   float y=218,w=(W-48)/2;
   var tops=new[]{2,3}.Select(team=>rows.FirstOrDefault(r=>r.Player.Team==team&&r.Score.HasValue)).ToArray();
   if(tops.All(t=>t!=null)){
    Plate(g,new RectangleF(16,y,W-32,171),true);
    WriteText(g,T("Team MVP comparison · normalized metrics","Сравнение MVP команд · нормализованные показатели"),16,WorkspaceSkin.Text,30,y+8,W-60,24,true);
    string[] labels={T("Damage","Урон"),T("Structures","Строения"),T("Healing","Лечение"),T("Combat","Бой"),T("Economy","Экономика")};
    var a=tops[0];var b=tops[1];double[] av={a.Damage,a.Objectives,a.Support,a.Combat,a.Economy},bv={b.Damage,b.Objectives,b.Support,b.Combat,b.Economy};
    WriteText(g,Patrons.Name(2),12,Team(2),35,y+35,W*.33f,20,true);
    WriteText(g,Patrons.Name(3),12,Team(3),W*.63f,y+35,W*.33f,20,true);
    for(int i=0;i<5;i++){
     float line=y+60+i*20;
     WriteText(g,labels[i],11,WorkspaceSkin.Muted,W*.41f,line,W*.20f,19);
     Meter(g,35,line+7,W*.29f,av[i],Team(2));Meter(g,W*.63f,line+7,W*.25f,bv[i],Team(3));
     WriteText(g,(100*av[i]).ToString("0",ScoutProfileData.Culture)+"%",11,Team(2),W*.34f,line,W*.06f,19,true);
     WriteText(g,(100*bv[i]).ToString("0",ScoutProfileData.Culture)+"%",11,Team(3),W*.89f,line,W*.07f,19,true);
    }
    y+=187;
   }
   for(int i=0;i<cards.Count;i++){
    var c=cards[i];var box=new RectangleF(16+(i%2)*(w+16),y+(i/2)*85,w,75);
    DrawLeader(g,c.Item1,c.Item2,c.Item3,c.Item4,c.Item5,box);
   }
   y+=((cards.Count+1)/2)*85;
   Plate(g,new RectangleF(16,y,W-32,145));
   WriteText(g,T("Deadlock Helper impact methodology","Методика индекса Deadlock Helper"),16,WorkspaceSkin.Muted,30,y+9,W-60,27,true);
   using(var brush=new SolidBrush(WorkspaceSkin.Muted))using(var font=new Font("Segoe UI",12,GraphicsUnit.Pixel))
    g.DrawString(ImpactProcessor.Explanation,font,brush,new RectangleF(30,y+42,W-60,98));
  }
  void DrawLeader(Graphics g,string title,Player player,string amount,Color tone,string reason,RectangleF box){
   Plate(g,box,true);
   Portrait(g,player,new RectangleF(box.X+11,box.Y+11,40,40));
   WriteText(g,title,10,WorkspaceSkin.Muted,box.X+60,box.Y+7,box.Width-70,20);
   WriteText(g,DisplayName(player),14,WorkspaceSkin.Text,box.X+60,box.Y+26,Math.Max(20,box.Width*.60f-66),22,true);
   WriteText(g,amount,14,tone,box.X+box.Width*.61f,box.Y+26,box.Width*.39f-8,23,true);
   WriteText(g,reason,10,WorkspaceSkin.Muted,box.X+60,box.Y+51,box.Width-70,19);
   hits.Add(new KeyValuePair<RectangleF,Player>(box,player));
   hints.Add(new KeyValuePair<RectangleF,string>(box,title+" · "+amount+"\n"+reason));
  }
  IGrouping<int,ReviewParticipant>[] Lanes(){return data==null?new IGrouping<int,ReviewParticipant>[0]:data.Players.Where(p=>p.AssignedLane.HasValue)
   .GroupBy(p=>p.AssignedLane.Value).OrderBy(p=>p.Key).ToArray();}
  static string LaneName(int lane){
   switch(lane){
    case 1:return T("Yellow lane","Жёлтая линия");case 3:return T("Green lane","Зелёная линия");
    case 4:return T("Blue lane","Синяя линия");case 6:return T("Purple lane","Фиолетовая линия");
    default:return T("Recorded lane assignment","Стартовое назначение");
   }
  }
  void DrawLanes(Graphics g){
   var lanes=Lanes();if(lanes.Length==0){Empty(g,T("No starting lane assignments were recorded.","Стартовое распределение линий не записано."));return;}
   WriteText(g,T("Starting assignments · first measured checkpoint", "Стартовое распределение · первый записанный срез"),
    20,WorkspaceSkin.Text,18,15,W-36,34,true);
   WriteText(g,T("Totals below refer to the assigned players. Rotations and lane winners cannot be inferred from assignments.",
    "Ниже показатели назначенных игроков. Ротации и победители линий по назначению не определяются."),12,WorkspaceSkin.Muted,18,51,W-36,24);
   float top=83+DrawObservedRoutes(g,83);
   foreach(var lane in lanes){
    var first=lane.Where(p=>p.Team==2).ToArray();var second=lane.Where(p=>p.Team==3).ToArray();
    Plate(g,new RectangleF(16,top,W-32,475));
    WriteText(g,LaneName(lane.Key),18,WorkspaceSkin.Text,31,top+12,W-62,29,true);
    for(int side=0;side<2;side++){
     float left=side==0?32:W*.60f;
     WriteText(g,Patrons.Name(side+2),13,Team(side+2),left,top+51,W*.36f,22,true);
     var sidePlayers=side==0?first:second;
     for(int j=0;j<sidePlayers.Length&&j<6;j++){
      var p=AtSlot(sidePlayers[j].Slot);float x=left+j*43;
      var rect=new RectangleF(x,top+77,35,35);Portrait(g,p,rect);
      if(p!=null){hits.Add(new KeyValuePair<RectangleF,Player>(rect,p));hints.Add(new KeyValuePair<RectangleF,string>(rect,DisplayName(p)+" · "+p.HeroName));}
     }
    }
    var cohort=lane.ToArray();
    int? time=cohort.SelectMany(p=>p.Detail.Timeline).Select(s=>s.Second).Where(s=>s>=60&&s<=600).Distinct().OrderBy(s=>s)
     .Where(s=>cohort.All(p=>p.Detail.Timeline.Any(m=>m.Second==s))).Select(s=>(int?)s).FirstOrDefault();
    if(!time.HasValue||first.Length==0||second.Length==0){
     WriteText(g,T("No shared early checkpoint","Нет общего раннего среза"),14,WorkspaceSkin.Muted,32,top+137,W-65,30);
     top+=500;continue;
    }
    WriteText(g,Clock(time.Value),16,WorkspaceSkin.Gold,32,top+125,W-64,24,true);
    Func<ReviewSample,long?>[] counters={s=>s.Souls,s=>s.Kills,s=>s.Deaths,s=>s.Damage,s=>s.Objectives,s=>s.LastHits,s=>s.Denies};
    string[] labels={T("Souls","Души"),T("Kills","Убийства"),T("Deaths","Смерти"),T("Hero damage","Урон героям"),
     T("Structures","Строения"),T("Last hits","Добивания"),T("Denies","Денаи")};
    for(int i=0;i<counters.Length;i++){
     Func<ReviewSample,long?> metric=counters[i];
     Func<ReviewParticipant[],double?> sum=team=>{
      var values=team.Select(p=>metric(p.Detail.Timeline.Single(s=>s.Second==time.Value))).ToArray();
      return values.All(v=>v.HasValue)?(double?)values.Sum(v=>v.Value):null;
     };
     var a=sum(first);var b=sum(second);float y=top+156+i*25;
     WriteText(g,N(a),12,Team(2),32,y,78,18,true);WriteText(g,N(b),12,Team(3),W-96,y,64,18,true);
     WriteText(g,labels[i],12,WorkspaceSkin.Muted,W*.41f,y,W*.23f,18);
     var max=Math.Max(a??0,b??0);
     Meter(g,114,y+7,W*.39f-127,max>0?a/max:null,Team(2));Meter(g,W*.65f,y+7,W*.35f-99,max>0?b/max:null,Team(3));
    }
    DrawLaneEconomy(g,first,second,new RectangleF(30,top+343,W-60,116));
    top+=500;
   }
  }
  void DrawLaneEconomy(Graphics g,ReviewParticipant[] first,ReviewParticipant[] second,RectangleF box){
   WriteText(g,T("Assigned cohort · recorded early souls","Назначенные игроки · души в ранней игре"),13,WorkspaceSkin.Muted,box.X,box.Y,box.Width,20,true);
   Func<ReviewParticipant[],Dictionary<int,long>> totals=players=>players.SelectMany(p=>p.Detail.Timeline.Where(s=>s.Second>=0&&s.Second<=600))
    .GroupBy(s=>s.Second).Where(group=>group.Count()==players.Length&&group.All(s=>s.Souls.HasValue)).ToDictionary(group=>group.Key,group=>group.Sum(s=>s.Souls.Value));
   var a=totals(first);var b=totals(second);var times=a.Keys.Intersect(b.Keys).OrderBy(t=>t).ToArray();
   if(times.Length==0){WriteText(g,ScoutProfileData.Missing,12,WorkspaceSkin.Muted,box.X,box.Y+36,box.Width,20);return;}
   long max=Math.Max(1,times.Max(t=>Math.Max(a[t],b[t])));float left=box.X+50,width=box.Width-70,y=box.Y+24,h=65;
   using(var ink=new Pen(WorkspaceSkin.Border))for(int i=0;i<=2;i++)g.DrawLine(ink,left,y+i*h/2,left+width,y+i*h/2);
   WriteText(g,ScoutProfileData.N(max),10,WorkspaceSkin.Muted,box.X,y-3,48,16);
   foreach(int t in times){float x=left+width*t/600f;for(int side=0;side<2;side++){
    long value=(side==0?a:b)[t];float py=y+h*(1-value/(float)max);
    using(var ink=new SolidBrush(Team(side+2)))g.FillEllipse(ink,x-3,py-3,6,6);
    hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x-5,py-5,10,10),Patrons.Name(side+2)+" · "+Clock(t)+" · "+N(value)));
   }}
   for(int i=0;i<=2;i++)WriteText(g,Clock(i*300),10,WorkspaceSkin.Muted,left+width*i/2-10,y+h+5,46,17);
  }
  int ObservationHeight(){return observations==null||observations.Length==0?0:170;}
  int DrawObservedRoutes(Graphics g,float y){
   int height=ObservationHeight();if(height==0)return 0;
   Plate(g,new RectangleF(16,y,W-32,height-12));
   WriteText(g,T("Observed near map routes · 01:00–08:00","Рядом с маршрутами на карте · 01:00–08:00"),17,WorkspaceSkin.Text,30,y+10,W-60,27,true);
   WriteText(g,T("Sustained position samples. Map proximity alone cannot establish lane opponents.",
    "Устойчивые наблюдения по координатам. Близость к маршруту не подтверждает соперников по линии."),12,WorkspaceSkin.Muted,30,y+39,W-64,24);
   var routes=observations.GroupBy(v=>v.Route).OrderBy(v=>v.Key).Take(3).ToArray();
   float width=(W-66)/routes.Length;
   for(int i=0;i<routes.Length;i++){
    var route=routes[i];float x=30+i*width;
    WriteText(g,T("Map route ","Маршрут на карте ")+route.Key,13,WorkspaceSkin.Teal,x,y+66,width-8,20,true);
    var groups=route.GroupBy(v=>v.Slot).OrderByDescending(gp=>gp.Count()).Take(Math.Max(1,(int)((width-8)/35))).ToArray();
    for(int j=0;j<groups.Length;j++){
     var p=AtSlot(groups[j].Key);var rect=new RectangleF(x+35*j,y+90,29,32);
     if(p==null)continue;
     Portrait(g,p,rect);
     var minutes=new HashSet<int>(groups[j].Select(v=>v.Minute));
     using(var ink=new SolidBrush(Team(p.Team)))foreach(int minute in minutes)g.FillRectangle(ink,rect.X+(minute-1)*4,rect.Bottom+6,3,4);
     var target=rect;target.Height+=15;
     hints.Add(new KeyValuePair<RectangleF,string>(target,DisplayName(p)+" · "+string.Join(", ",minutes.OrderBy(m=>m).Select(m=>Clock(m*60)))));
    }
   }
   return height;
  }
  void DrawGraphs(Graphics g){
   var selected=Entry(primary);var compare=Entry(secondary);
   if(selected==null||selected.Detail.Timeline.Length==0){
    Empty(g,T("No measured checkpoints for this player.","У этого игрока нет записанных срезов."));return;
   }
   string heading=graphMetric==8?T("Team totals · recorded checkpoints","Командные итоги · записанные срезы"):
    graphMetric==7?T("Team economy · recorded checkpoints","Экономика команд · записанные срезы"):
    T("Measured checkpoints","Записанные срезы")+"  ·  "+DisplayName(primary)+(secondary==null?"":" / "+DisplayName(secondary));
   WriteText(g,heading,19,WorkspaceSkin.Text,18,10,W-36,35,true);
   DrawLegend(g,primary,secondary,47);
   if(graphMetric!=7&&graphMetric!=8&&(DifferentScoreboard(primary,selected)||DifferentScoreboard(secondary,compare)))
    WriteText(g,T("Last recorded K/D/A differs from the final scoreboard for a selected player.",
     "Последний записанный K/D/A выбранного игрока отличается от итоговой таблицы."),12,WorkspaceSkin.Warning,18,73,W-40,23);
   var metrics=new Func<ReviewSample,long?>[]{s=>s.Souls,s=>s.Damage,s=>s.Objectives,s=>s.Healing,s=>s.Kills,s=>s.Deaths};
   if(graphMetric>0){
    var full=new RectangleF(16,99,W-32,325);
    if(graphMetric==8){
     Func<ReviewSample,long?>[] values={v=>v.Souls,v=>v.Damage,v=>v.Objectives,v=>v.Healing};
     bool sideBySide=W>=760;float gw=sideBySide?(W-46)/2:W-32;
     var left=SumTeam(2);var right=SumTeam(3);
     for(int i=0;i<values.Length;i++){
      var box=new RectangleF(16+(sideBySide?i%2*(gw+14):0),99+(sideBySide?i/2:i)*196,gw,184);
      DrawGraph(g,HumanMetrics[i],box,left,right,values[i],data.Duration,true);
     }
    }
    else if(graphMetric==7)DrawGraph(g,T("Team economy difference","Разница экономики команд"),full,TeamEconomy(),null,s=>s.Souls,data.Duration);
    else {int i=graphMetric-1;DrawGraph(g,HumanMetrics[i],full,selected.Detail.Timeline,compare==null?null:compare.Detail.Timeline,metrics[i],data.Duration);}
    return;
   }
   bool split=W>=760;float w=split?(W-46)/2:W-32;
   for(int i=0;i<metrics.Length;i++){
    var box=new RectangleF(16+(split?i%2*(w+14):0),99+(split?i/2:i)*205,w,190);
    var value=metrics[i];
    DrawGraph(g,HumanMetrics[i],box,selected.Detail.Timeline,compare==null?null:compare.Detail.Timeline,value,Math.Max(1,data.Duration));
   }
   float y=99+(split?3:6)*205;
   var economy=TeamEconomy();
   DrawGraph(g,T("Team economy difference · Hidden King minus Archmother","Разница экономики · Hidden King минус Archmother"),
    new RectangleF(16,y,W-32,196),economy,null,s=>s.Souls,Math.Max(1,data.Duration));
  }
  static bool DifferentScoreboard(Player p,ReviewParticipant entry){
   if(p==null||entry==null)return false;
   var last=entry.Detail.Timeline.LastOrDefault(s=>s.Second==entry.Detail.Seconds);
   return last!=null&&(p.Kills.HasValue&&last.Kills.HasValue&&p.Kills!=last.Kills||
    p.Deaths.HasValue&&last.Deaths.HasValue&&p.Deaths!=last.Deaths||p.Assists.HasValue&&last.Assists.HasValue&&p.Assists!=last.Assists);
  }
  ReviewSample[] SumTeam(int team){
   var teamPlayers=data.Players.Where(p=>p.Team==team).ToArray();
   if(teamPlayers.Length!=6)return new ReviewSample[0];
   return teamPlayers.SelectMany(p=>p.Detail.Timeline.Where(s=>s.Second<=data.Duration))
    .GroupBy(s=>s.Second).Where(group=>group.Count()==6).OrderBy(group=>group.Key).Select(group=>{
     var sample=group.ToArray();
     return new ReviewSample{Second=group.Key,Souls=SumRecorded(sample,s=>s.Souls),Damage=SumRecorded(sample,s=>s.Damage),
      Objectives=SumRecorded(sample,s=>s.Objectives),Healing=SumRecorded(sample,s=>s.Healing)};
    }).ToArray();
  }
  static long? SumRecorded(ReviewSample[] source,Func<ReviewSample,long?> value){
   return source.All(s=>value(s).HasValue)?(long?)source.Sum(s=>value(s).Value):null;
  }
  ReviewSample[] TeamEconomy(){
   var second=SumTeam(3).Where(t=>t.Souls.HasValue).ToDictionary(t=>t.Second,t=>t.Souls);
   return SumTeam(2).Where(t=>t.Souls.HasValue&&second.ContainsKey(t.Second)).
    Select(t=>new ReviewSample{Second=t.Second,Souls=t.Souls-second[t.Second]}).ToArray();
  }
  void DrawLegend(Graphics g,Player first,Player second,float y){
   if(graphMetric==7){WriteText(g,"● Hidden King − Archmother",13,WorkspaceSkin.Teal,18,y,W*.53f,21);}
   else if(graphMetric==8){
    WriteText(g,"● Hidden King",13,WorkspaceSkin.Gold,18,y,W*.25f,21);
    WriteText(g,"◆ Archmother",13,WorkspaceSkin.Blue,W*.28f,y,W*.25f,21);
   }else{
    WriteText(g,"●  "+DisplayName(first),13,WorkspaceSkin.Teal,18,y,W*.29f-16,21);
    if(second!=null)WriteText(g,"◆  "+DisplayName(second),13,WorkspaceSkin.Blue,W*.30f,y,W*.26f-10,21);
   }
  }
  void DrawGraph(Graphics g,string label,RectangleF box,ReviewSample[] first,ReviewSample[] second,Func<ReviewSample,long?> value,int duration,bool teams=false){
   Plate(g,box,true);
   WriteText(g,label,15,WorkspaceSkin.Text,box.X+13,box.Y+11,box.Width-26,24,true);
   Func<ReviewSample[],ReviewSample[]> known=src=>(src??new ReviewSample[0]).Where(s=>s.Second>=0&&s.Second<=duration&&value(s).HasValue).ToArray();
   var a=known(first);var b=known(second);var points=a.Concat(b).ToArray();
   if(points.Length==0){WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,box.X+14,box.Y+65,box.Width-28,24);return;}
   long lo=Math.Min(0,points.Min(s=>value(s).Value)),hi=Math.Max(1,points.Max(s=>value(s).Value));
   float left=box.X+63,top=box.Y+44,w=box.Width-89,h=box.Height-78;
   var plot=new GraphPlot{Area=new RectangleF(left,top,w,h),Label=label,First=teams?WorkspaceSkin.Gold:WorkspaceSkin.Teal,Second=WorkspaceSkin.Blue,Teams=teams,Difference=second==null&&label.Contains("Hidden King")||graphMetric==7};
   plots.Add(plot);
   using(var pen=new Pen(WorkspaceSkin.Elevated))for(int i=0;i<=3;i++){
    float y=top+h*i/3f;
    g.DrawLine(pen,left,y,left+w,y);
    WriteText(g,ScoutProfileData.N(hi-(hi-lo)*i/3d),10,WorkspaceSkin.Muted,box.X+9,y-6,51,16);
   }
   for(int i=0;i<=4;i++)WriteText(g,Clock(duration*i/4),10,WorkspaceSkin.Muted,left+w*i/4-12,top+h+9,46,16);
   for(int pass=0;pass<2;pass++){
    var source=pass==0?a:b;
    using(var brush=new SolidBrush(pass==0?plot.First:plot.Second))foreach(var sample in source){
     float px=left+w*sample.Second/duration,py=top+h*(float)((hi-value(sample).Value)/(double)(hi-lo));
     if(pass==0)g.FillEllipse(brush,px-3.5f,py-3.5f,7,7);
     else g.FillPolygon(brush,new[]{new PointF(px,py-4),new PointF(px+4,py),new PointF(px,py+4),new PointF(px-4,py)});
     plot.Points.Add(new GraphPoint{Second=sample.Second,Series=pass,Value=value(sample).Value,Location=new PointF(px,py)});
    }
   }
  }
 }
}
