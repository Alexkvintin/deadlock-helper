using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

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
   var illustration=art.Get("hero-"+p.Hero);
   if(illustration!=null){
    Design.Cover(g,illustration,banner);
    using(var fade=new System.Drawing.Drawing2D.LinearGradientBrush(banner,Color.Transparent,WorkspaceSkin.Solid,90f))g.FillRectangle(fade,banner);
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
   for(int i=0;i<3;i++){
    long? amount=counters[i];var all=i==0?ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Damage):
     i==1?ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.ObjectDamage):ReviewComparison.TeamTotal(summary.Players,p.Team,m=>m.Healing);
    var share=ReviewComparison.TeamShare(amount,all);float y=201+i*31;
    WriteText(g,labels[i],12,WorkspaceSkin.Muted,x+14,y,b*.30f,19);
    Meter(g,x+b*.33f,y+7,b*.46f,share/100,colors[i]);
    WriteText(g,share.HasValue?share.Value.ToString("0.#",ScoutProfileData.Culture)+"%":"—",14,colors[i],x+b*.81f,y,b*.18f,22,true);
   }
   float bottom=332;
   Plate(g,new RectangleF(x,bottom,b,75));var allies=summary.Players.Where(m=>m.Team==p.Team&&m.Souls.HasValue).ToArray();
   WriteText(g,T("Compared with team mean","Относительно среднего по команде"),14,WorkspaceSkin.Muted,x+14,bottom+10,b-28,22);
   double? delta=allies.Length==6&&p.Souls.HasValue?p.Souls.Value-allies.Average(m=>m.Souls.Value):(double?)null;
   WriteText(g,T("Economy ","Экономика ")+ReviewComparison.Format(delta,false,true),18,WorkspaceSkin.Blue,x+14,bottom+34,b-28,30,true);
   float half=(W-50)/2,y0=422;
   var edges=data==null||entry==null?new ReviewDamage[0]:data.Damage;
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
   WriteText(g,string.Join(" · ",counts),12,WorkspaceSkin.Muted,30,661,half-28,24);
   Plate(g,new RectangleF(32+half,555,half,143));
   WriteText(g,T("Match highlights","Достижения в матче"),18,WorkspaceSkin.Text,46+half,569,half-26,25,true);
   var highlights=ReviewComparison.Leaders(rows).Where(l=>l.Available==summary.Players.Length&&l.Value>0&&l.Players.Contains(p)).ToArray();
   for(int i=0;i<highlights.Length&&i<4;i++)WriteText(g,highlights[i].Label+" · "+N(highlights[i].Value),13,WorkspaceSkin.Teal,46+half,599+i*20,half-28,20);
   if(highlights.Length==0)WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,46+half,599,half-28,22);
   DrawIncrements(g,record,new RectangleF(16,710,W-32,177));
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
   for(int i=0;i<intervals.Length;i++){
    var interval=intervals[i];float x=box.X+18+i*width,bar=(float)(interval.Item3*80d/max);
    if(bar>0)Theme.Fill(g,interval.Item3==max?WorkspaceSkin.Gold:WorkspaceSkin.Teal,new RectangleF(x,box.Bottom-35-bar,Math.Max(1,width-7),bar),2);
    if(width>=44)WriteText(g,Clock(interval.Item2),10,WorkspaceSkin.Muted,x,box.Bottom-27,width-5,19);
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
    Portrait(g,p,new RectangleF(34,36,118,118));
    WriteText(g,T("MATCH MVP · DEADLOCK HELPER","MVP МАТЧА · DEADLOCK HELPER"),13,WorkspaceSkin.Gold,172,40,W-204,26,true);
    WriteText(g,DisplayName(p),28,WorkspaceSkin.Text,172,68,W-386,40,true);
    WriteText(g,p.HeroName+" · "+Patrons.Name(p.Team),14,WorkspaceSkin.Muted,173,111,W-205,22);
    WriteText(g,SummaryView.Strength(best),14,WorkspaceSkin.Teal,173,139,W-205,28);
    WriteText(g,N(best.Score,true)+" "+best.Grade,34,WorkspaceSkin.Victory,W-198,58,168,54,true);
    hits.Add(new KeyValuePair<RectangleF,Player>(new RectangleF(16,16,W-32,185),p));
   }
   float y=218;
   foreach(int team in new[]{2,3}){
    var top=rows.FirstOrDefault(r=>r.Player.Team==team&&r.Score.HasValue);
    if(top!=null)DrawLeader(g,Patrons.Name(team)+" · "+T("Team MVP","MVP команды"),top.Player,N(top.Score,true),y,Team(team));
    y+=66;
   }
   foreach(var leader in ReviewComparison.Leaders(rows).Where(r=>r.Unit!=" pts"&&r.Unit!=" баллов").Concat(
    new[]{ReviewComparison.TeamDamageLeader(summary.Players)}.Where(r=>r!=null))){
    if(leader.Value<=0)continue;
    string count=leader.Available==summary.Players.Length?"":T(" · known "," · известны ")+leader.Available+"/"+summary.Players.Length;
    DrawLeader(g,leader.Label+count,leader.Players[0],N(leader.Value,leader.Unit=="%")+leader.Unit,y,WorkspaceSkin.Teal,
     leader.Players.Length>1?string.Join(T(", ",", "),leader.Players.Select(DisplayName)):null);
    y+=66;
   }
   Plate(g,new RectangleF(16,y,W-32,141));
   WriteText(g,T("Score methodology","Методика индекса"),16,WorkspaceSkin.Muted,30,y+9,W-60,27,true);
   using(var brush=new SolidBrush(WorkspaceSkin.Muted))using(var font=new Font("Segoe UI",12,GraphicsUnit.Pixel))
    g.DrawString(ImpactProcessor.Explanation,font,brush,new RectangleF(30,y+42,W-60,95));
  }
  void DrawLeader(Graphics g,string title,Player p,string amount,float y,Color tone,string shared=null){
   float width=W-32;Plate(g,new RectangleF(16,y,width,59));
   Portrait(g,p,new RectangleF(30,y+9,40,40));
   WriteText(g,title,11,WorkspaceSkin.Muted,81,y+8,width*.50f,19);
   WriteText(g,shared??DisplayName(p)+" · "+p.HeroName,15,WorkspaceSkin.Text,81,y+27,width*.66f,25,true);
   WriteText(g,amount,17,tone,W-210,y+19,181,28,true);
   hits.Add(new KeyValuePair<RectangleF,Player>(new RectangleF(16,y,width,59),p));
  }
  IGrouping<int,ReviewParticipant>[] Lanes(){return data==null?new IGrouping<int,ReviewParticipant>[0]:data.Players.Where(p=>p.AssignedLane.HasValue)
   .GroupBy(p=>p.AssignedLane.Value).OrderBy(p=>p.Key).ToArray();}
  void DrawLanes(Graphics g){
   var lanes=Lanes();if(lanes.Length==0){Empty(g,T("No starting lane assignments were recorded.","Стартовое распределение линий не записано."));return;}
   WriteText(g,T("Starting assignments · first measured checkpoint", "Стартовое распределение · первый записанный срез"),
    20,WorkspaceSkin.Text,18,15,W-36,34,true);
   WriteText(g,T("Totals below refer to the assigned players. Rotations and lane winners cannot be inferred from assignments.",
    "Ниже показатели назначенных игроков. Ротации и победители линий по назначению не определяются."),12,WorkspaceSkin.Muted,18,51,W-36,24);
   float top=83+DrawObservedRoutes(g,83);
   foreach(var lane in lanes){
    var first=lane.Where(p=>p.Team==2).ToArray();var second=lane.Where(p=>p.Team==3).ToArray();
    Plate(g,new RectangleF(16,top,W-32,350));
    WriteText(g,T("Assignment ","Назначение ")+lane.Key,18,WorkspaceSkin.Text,31,top+12,W-62,29,true);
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
     top+=375;continue;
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
    top+=375;
   }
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
     hints.Add(new KeyValuePair<RectangleF,string>(rect,DisplayName(p)+" · "+string.Join(", ",groups[j].Select(v=>Clock(v.Minute*60)))));
    }
   }
   return height;
  }
  void DrawGraphs(Graphics g){
   var selected=Entry(primary);var compare=Entry(secondary);
   if(selected==null||selected.Detail.Timeline.Length==0){
    Empty(g,T("No measured checkpoints for this player.","У этого игрока нет записанных срезов."));return;
   }
   WriteText(g,T("Measured checkpoints","Записанные срезы")+"  ·  "+DisplayName(primary)+(secondary==null?"":" / "+DisplayName(secondary)),
    19,WorkspaceSkin.Text,18,10,W-36,35,true);
   DrawLegend(g,primary,secondary,47);
   if(DifferentScoreboard(primary,selected)||DifferentScoreboard(secondary,compare))
    WriteText(g,T("Last recorded K/D/A differs from the final scoreboard for a selected player.",
     "Последний записанный K/D/A выбранного игрока отличается от итоговой таблицы."),12,WorkspaceSkin.Warning,18,73,W-40,23);
   var metrics=new Func<ReviewSample,long?>[]{s=>s.Souls,s=>s.Damage,s=>s.Objectives,s=>s.Healing,s=>s.Kills,s=>s.Deaths};
   if(graphMetric>0){
    var full=new RectangleF(16,99,W-32,325);
    if(graphMetric==7)DrawGraph(g,T("Team economy difference","Разница экономики команд"),full,TeamEconomy(),null,s=>s.Souls,data.Duration);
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
  ReviewSample[] TeamEconomy(){
   if(data.Players.Length!=12||data.Players.Count(p=>p.Team==2)!=6)return new ReviewSample[0];
   var groups=data.Players.SelectMany(p=>p.Detail.Timeline.Where(s=>s.Souls.HasValue&&s.Second<=data.Duration)
    .Select(s=>new{p.Team,Sample=s})).GroupBy(e=>e.Sample.Second);
   return groups.Where(ts=>ts.Count()==12&&ts.Count(p=>p.Team==2)==6)
    .Select(ts=>new ReviewSample{Second=ts.Key,Souls=ts.Sum(e=>(e.Team==2?1:-1)*e.Sample.Souls.Value)}).OrderBy(ts=>ts.Second).ToArray();
  }
  void DrawLegend(Graphics g,Player first,Player second,float y){
   WriteText(g,"●  "+DisplayName(first),13,WorkspaceSkin.Teal,18,y,W/2-28,21);
   if(second!=null)WriteText(g,"●  "+DisplayName(second),13,WorkspaceSkin.Blue,W/2+8,y,W/2-26,21);
  }
  void DrawGraph(Graphics g,string label,RectangleF box,ReviewSample[] first,ReviewSample[] second,Func<ReviewSample,long?> value,int duration){
   Plate(g,box,true);
   WriteText(g,label,15,WorkspaceSkin.Text,box.X+13,box.Y+11,box.Width-26,24,true);
   Func<ReviewSample[],ReviewSample[]> known=src=>(src??new ReviewSample[0]).Where(s=>s.Second>=0&&s.Second<=duration&&value(s).HasValue).ToArray();
   var a=known(first);var b=known(second);var points=a.Concat(b).ToArray();
   if(points.Length==0){WriteText(g,ScoutProfileData.Missing,13,WorkspaceSkin.Muted,box.X+14,box.Y+65,box.Width-28,24);return;}
   long lo=Math.Min(0,points.Min(s=>value(s).Value)),hi=Math.Max(1,points.Max(s=>value(s).Value));
   float left=box.X+63,top=box.Y+44,w=box.Width-89,h=box.Height-78;
   using(var pen=new Pen(WorkspaceSkin.Elevated))for(int i=0;i<=3;i++){
    float y=top+h*i/3f;
    g.DrawLine(pen,left,y,left+w,y);
    WriteText(g,ScoutProfileData.N(hi-(hi-lo)*i/3d),10,WorkspaceSkin.Muted,box.X+9,y-6,51,16);
   }
   for(int i=0;i<=4;i++)WriteText(g,Clock(duration*i/4),10,WorkspaceSkin.Muted,left+w*i/4-12,top+h+9,46,16);
   for(int pass=0;pass<2;pass++){
    var source=pass==0?a:b;
    using(var brush=new SolidBrush(pass==0?WorkspaceSkin.Teal:WorkspaceSkin.Blue))foreach(var sample in source){
     float px=left+w*sample.Second/duration,py=top+h*(float)((hi-value(sample).Value)/(double)(hi-lo));
     g.FillEllipse(brush,px-3.5f,py-3.5f,7,7);
     hints.Add(new KeyValuePair<RectangleF,string>(new RectangleF(px-7,py-7,14,14),Clock(sample.Second)+" · "+label+" · "+N(value(sample))));
    }
   }
  }
 }
}
