using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using DeadlockOverlay;

class LiveIntelligenceTests {
 static int count;static void C(bool valid,string label){if(!valid)throw new Exception(label);count++;}
 static Dictionary<string,object> Row(int id,int hero,int team,int lane,bool confirmed=true){return new Dictionary<string,object>{{"slot",id},{"team",team},{"steam_id",id.ToString()},{"name","Player "+id},{"hero_id",hero},{"is_local",id==1},{"lane",lane},{"original_lane",lane},{"confirmed_lane",confirmed?(object)lane:null},{"unspent_souls",id==1?(object)1600:null}};}
 static Dictionary<string,object> Snapshot(int seq,string phase,params Dictionary<string,object>[] rows){return new Dictionary<string,object>{{"kind","snapshot"},{"session","fixture"},{"sequence",seq},{"match_id",500},{"phase",phase},{"players",rows.Cast<object>().ToArray()}};}
 static HelperSource Source(){var json=Json.Serializer();return HelperSource.Parse(json.DeserializeObject("{\"persona\":{\"caps\":{},\"req\":{}}}"),json.DeserializeObject("{\"heroes\":{\"Bebop\":{\"top\":[\"Cleanse\",\"Armor\"],\"stages\":{\"Cleanse\":\"early\",\"Armor\":\"early\"},\"sits\":[[\"Bomb attached\",\"Cleanse\",\"Remove the attached debuff.\"]]},\"Lash\":{\"top\":[\"Armor\"],\"stages\":{\"Armor\":\"early\"}},\"Ivy\":{\"top\":[\"Armor\"],\"stages\":{\"Armor\":\"early\"}}},\"items\":{\"Cleanse\":{\"short\":\"Removes a debuff.\",\"avg\":5},\"Armor\":{\"short\":\"Adds protection.\",\"avg\":5}}}"),json.DeserializeObject("[{\"type\":\"upgrade\",\"shopable\":true,\"name\":\"Cleanse\",\"id\":100,\"cost\":800},{\"type\":\"upgrade\",\"shopable\":true,\"name\":\"Armor\",\"id\":200,\"cost\":3200}]"));}
 [STAThread]static void Main(){Application.EnableVisualStyles();UiReview.Active=true;L.Language="en";var now=DateTime.UtcNow;var state=new MatchState();var map=new MapSnapshot{Fresh=true,Seconds=100};var settings=new Settings{ShowItems=true};settings.Validate();
  var a=Row(1,7,2,1);var b=Row(2,15,3,1);var c=Row(3,31,3,2);var d=Row(4,20,2,2);
  C(state.Apply(LocalSnapshot.Packet(Snapshot(1,"PreGameWait",a,b,c,d)),now)&&!state.Active&&state.Players.Count==0&&state.KnownRoster.Length==4,"pregame roster without live stats");
  var x=CounterContext.Create(state,map,"");C(x.Focus.AccountId==1&&x.LaneEnemies.Single().AccountId==2,"confirmed initial lane resolves opposing account");
  b["hero_id"]=31;c["hero_id"]=15;C(state.Apply(LocalSnapshot.Packet(Snapshot(2,"PreGameWait",a,b,c,d)),now),"confirmed hero swap accepted");C(state.KnownRoster.Single(p=>p.AccountId==2).Hero==31&&state.KnownRoster.Single(p=>p.AccountId==3).Hero==15,"same accounts swap heroes without mixing identities");
  b["confirmed_lane"]=2;c["confirmed_lane"]=1;state.Apply(LocalSnapshot.Packet(Snapshot(3,"GameInProgress",a,b,c,d)),now);x=CounterContext.Create(state,map,"");C(x.LaneEnemies.Single().AccountId==3&&x.LaneEnemies[0].Hero==15,"confirmed lane swap replaces former opponent");C(state.KnownRoster.Single(p=>p.AccountId==2).OriginalLane==1,"original lane retained separately");
  b["hero_id"]=0;c["confirmed_lane"]=null;state.Apply(LocalSnapshot.Packet(Snapshot(4,"GameInProgress",a,b,c)),now);x=CounterContext.Create(state,map,"");C(state.KnownRoster.Single(p=>p.AccountId==2).Hero==31&&state.KnownRoster.Length==4,"missing hero and partial roster do not erase identity");C(x.LaneEnemies.Length==0&&x.Enemies.Length==2,"lost lane evidence retains team context but no confirmed lane");
  C(!state.Apply(LocalSnapshot.Packet(Snapshot(3,"GameInProgress",a,b,c,d)),now),"older sequence rejected");
  var ranked=new MatchState();var noLocal=Row(1,7,3,1);noLocal["is_local"]=false;var rawRanked=Snapshot(1,"GameInProgress",noLocal,Row(2,15,2,1));rawRanked["spectator"]=false;ranked.Apply(LocalSnapshot.Packet(rawRanked),now);ranked.ResolveLocalPerspective(1,false);C(!ranked.Spectator&&ranked.LocalTeam==3&&CounterContext.Create(ranked,map,"").Focus.AccountId==1&&HudOverlay.LeftTeam(ranked)==3,"ranked fallback identifies own account even without local flag");var spectating=new MatchState();rawRanked["spectator"]=true;spectating.Apply(LocalSnapshot.Packet(rawRanked),now);spectating.ResolveLocalPerspective(1,true);C(spectating.Spectator&&!spectating.LocalTeam.HasValue,"explicit spectator perspective never overwritten by account membership");
  C(!LiveRoster.NewerPacket(Snapshot(9,"GameInProgress",a),Snapshot(8,"GameInProgress",b)),"older asynchronous packet cannot replace pending latest packet");
  using(var broadcast=new LiveBroadcastConnector(500)){C(broadcast.ApplyRow("{\"tick\":10,\"entity_index\":1,\"team_id\":2,\"hero_id\":7,\"lane\":2}",now),"public broadcast initial row");C(!broadcast.ApplyRow("{\"tick\":10,\"entity_index\":1,\"team_id\":2,\"hero_id\":15}",now),"ambiguous same-tick hero conflict rejected");C(broadcast.ApplyRow("{\"tick\":11,\"entity_index\":1,\"team_id\":2,\"hero_id\":15,\"lane\":2}",now),"newer broadcast hero accepted");var publicState=new MatchState();publicState.Apply(broadcast.PacketData(now),now);C(publicState.KnownRoster.Single().Hero==15&&publicState.KnownRoster.Single().OriginalLane==2&&!publicState.KnownRoster.Single().ConfirmedLane.HasValue,"public source original assignment remains unconfirmed");}
  using(var advice=new HudAdvice(Source())){
   advice.Update(state,map,settings);C(advice.GetCategory(CounterMode.Team).Length==2&&advice.GetCategory(CounterMode.Lane).Length==0,"team items available without lane evidence");C(advice.GetCategory(CounterMode.Team).Any(p=>p.Id==100&&p.Cost==800&&p.Affordable==true&&p.Why.Contains("debuff")),"specific reason, current catalogue price and affordability");
   advice.SelectLane("a:3");advice.Update(state,map,settings);C(advice.CurrentContext.Manual&&advice.CurrentContext.LaneEnemies.Single().AccountId==3&&advice.GetCategory(CounterMode.Lane).Any(p=>p.Id==100),"manual choice yields real lane counter");
   advice.ToggleLane("a:2");advice.Update(state,map,settings);C(advice.ManualLanes.Length==2&&advice.CurrentContext.LaneEnemies.Length==2&&advice.GetCategory(CounterMode.Team).Length==2,"multi-opponent choice preserves team counters");
   state.Healthy=false;advice.Update(state,map,settings);C(advice.ManualLanes.Length==2&&advice.GetCategory(CounterMode.Team).Length==0,"temporary outage retains explicit choice but hides stale advice");
   state.Healthy=true;advice.Update(state,map,settings);C(advice.CurrentContext.LaneEnemies.Length==2,"restored source restores selected lanes");
   advice.ToggleLane("a:2");advice.Update(state,map,settings);C(advice.CurrentContext.LaneEnemies.Single().AccountId==3,"second click removes only specified account");
   C(advice.GetCategory(CounterMode.Situational).Any(p=>p.Id==100&&p.Condition=="Bomb attached"),"situational advice remains conditional");
   advice.SetOwned(100,true);advice.Update(state,map,settings);C(advice.GetCategory(CounterMode.Team).All(p=>p.Id!=100)&&advice.GetCategory(CounterMode.Situational).All(p=>p.Id!=100),"explicitly marked ownership excludes item from every category");C(advice.OwnedName(100)=="Cleanse","mark retains display name");advice.SetOwned(100,false);advice.Update(state,map,settings);C(advice.GetCategory(CounterMode.Team).Any(p=>p.Id==100),"individual undo restores recommendations");advice.ClearOwned();advice.Update(state,map,settings);
   int revision=advice.Revision;advice.Update(state,map,settings);C(advice.Revision==revision,"identical context not recalculated");
   map.Seconds=500;advice.Update(state,map,settings);C(advice.Get(state.KnownRoster.Single(p=>p.AccountId==2)).Length>0,"automatic mode returns to team suggestions after lane phase");
   c["hero_id"]=31;b["hero_id"]=20;state.Apply(LocalSnapshot.Packet(Snapshot(5,"GameInProgress",a,b,c,d)),now);C(advice.Get(state.KnownRoster.Single(p=>p.AccountId==3)).Length==0,"stale result cannot display under a changed hero before recalculation");advice.Update(state,map,settings);C(advice.CurrentContext.LaneEnemies.Single().Hero==31&&advice.GetCategory(CounterMode.Team).All(p=>p.Id!=100),"manual account follows hero swap; stale Bebop recommendations removed");
   state.Spectator=true;state.ViewedHeroId=31;advice.Update(state,map,settings);C(advice.CurrentContext.Focus.AccountId==3&&!advice.CurrentContext.Manual,"spectator perspective separated from player hero changes");
   foreach(var size in new[]{new Size(960,530),new Size(1500,810),new Size(2160,1130)})foreach(float dpi in new[]{1f,1.25f,1.5f,2f})using(var panel=new CounterAdvicePanel(advice,settings,()=>{})){
    panel.Scale(new SizeF(dpi,dpi));panel.Size=size;panel.CreateControl();panel.RefreshAdvice();
    using(var bmp=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(bmp,new Rectangle(Point.Empty,panel.Size));
    var cards=(FlowLayoutPanel)typeof(CounterAdvicePanel).GetField("cards",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(panel);
    C(cards.Height>0&&cards.Bottom<=panel.ClientSize.Height&&cards.Controls.Count<=4,"counter card viewport at "+size+" DPI simulation "+dpi);
   }
   var observer=new MatchState();a["items"]=new object[]{100L};a["free_item_slots"]=0;
   observer.Apply(LocalSnapshot.Packet(Snapshot(1,"GameInProgress",a,b,c,d)),now);advice.Update(observer,map,settings);
   C(advice.CurrentContext.InventoryKnown&&advice.CurrentContext.OwnedItems.SequenceEqual(new[]{100L})&&advice.CurrentContext.FreeItemSlots==0,"local snapshot verifies purchased items and explicit capacity");
   C(advice.GetCategory(CounterMode.Auto).All(p=>p.Id!=100),"auto does not suggest observed owned item");
   a["items"]=null;observer.Apply(LocalSnapshot.Packet(Snapshot(2,"GameInProgress",a,b,c,d)),now);advice.Update(observer,map,settings);
   C(!advice.CurrentContext.InventoryKnown,"absent observation is not an empty inventory");
   a.Remove("items");a.Remove("free_item_slots");advice.Update(state,map,settings);
   advice.ToggleLane("a:1");advice.SetOwned(200,true);var next=Snapshot(6,"PreGameWait",a,b,c,d);next["match_id"]=501;state.Apply(LocalSnapshot.Packet(next),now);advice.Update(state,map,settings);C(advice.ManualLanes.Length==0&&advice.MarkedOwned.Length==0,"new match clears manual lane and ownership context");
  }
  using(var form=new SettingsWindow(new Settings{Scout=new ScoutOptions{Network=false,AutoOpen=false}},()=>{},v=>{}))using(var controller=new ScoutController(new Settings{Scout=new ScoutOptions{Network=false,AutoOpen=false}},form)){
   var tick=typeof(ScoutController).GetMethod("Tick",BindingFlags.NonPublic|BindingFlags.Instance);b["hero_id"]=15;controller.Observe(Snapshot(1,"PreGameWait",a,b,c,d));tick.Invoke(controller,null);C(form.Scout.Rows.Single(r=>r.Account==2).Hero==15,"Scout accepts pregame hero");b["hero_id"]=31;controller.Observe(Snapshot(2,"PreGameWait",a,b,c,d));tick.Invoke(controller,null);C(form.Scout.Rows.Single(r=>r.Account==2).Hero==31,"Scout updates same account after hero swap");b["hero_id"]=15;controller.Observe(Snapshot(1,"PreGameWait",a,b,c,d));tick.Invoke(controller,null);C(form.Scout.Rows.Single(r=>r.Account==2).Hero==31,"old Scout source sequence rejected");C(!form.Visible,"no auto popup with auto-open disabled");
  }
  var history=Enumerable.Range(1,10).Select(i=>new ScoutMatch{Id=i,Hero=15,Mode=4,Duration=1800,Outcome=1,Kills=4,Assists=8,Deaths=2,Souls=20000}).ToArray();string tactics=ScoutProfileData.Tactics(history,15,id=>new ScoutMatchDetail{Available=true,Hero=15,Seconds=1800,Objectives=id<=5?5000:1000},false);C(tactics.Contains("KDA")&&tactics.Contains("watch objective pressure"),"same-hero tactical comparison explains objective pressure");C(!ScoutProfileData.Tactics(history,31,id=>null).Contains("KDA"),"off-hero stats never borrowed");
  var itemDetail=ScoutMatchDetail.Parse(Json.Serializer().DeserializeObject("{\"match_info\":{\"match_id\":500,\"duration_s\":1800,\"players\":[{\"account_id\":1,\"hero_id\":7,\"items\":[{\"item_id\":100,\"game_time_s\":50,\"upgrade_id\":0,\"sold_time_s\":200,\"flags\":1,\"upgrade_info\":65536},{\"item_id\":100,\"game_time_s\":100,\"upgrade_id\":221},{\"item_id\":200,\"game_time_s\":120},{\"item_id\":300,\"game_time_s\":140}]}]}}"),500,1);
  var inventor=ReviewInventoryAnalysis.Build(itemDetail,id=>id==100?new ReviewItem{Id=id,Shop=true,Kind="weapon"}:id==200?new ReviewItem{Id=id,Shop=false}:null);
  C(itemDetail.Purchases[0].Flags==1&&itemDetail.Purchases[0].UpgradeInfo==65536,"raw inventory evidence retained without interpreting flags");C(inventor.Events.Select(e=>e.Second).SequenceEqual(new[]{50,100,140,200})&&inventor.Events.Last().Sale,"sale interleaved chronologically and known non-shop record excluded");C(inventor.UniqueShopItems==1&&inventor.KnownSales==1&&inventor.Unclassified==1&&!inventor.FinalInventoryVerified,"unique shop categories do not invent equipped inventory");
  C(inventor.Filter("weapon").Length==3&&inventor.Filter("unknown").Length==1&&inventor.Filter("spirit").Length==0,"filter preserves purchases and sales of matching categories");C(inventor.DominantCategory()=="","single observed item does not establish build direction");
  string brief=ScoutProfileData.TacticalBrief(history,15,id=>new ScoutMatchDetail{Available=true,Hero=15,Seconds=1800,Objectives=2000},true);C(brief.Contains("Coordinate objective attempts")&&brief.Split('\n').Length<=4,"compact ally notes limited to three observations");C(!ScoutProfileData.TacticalBrief(history,31,id=>null,false).Contains("objective"),"no off-hero tactical observations");
  var finalState=new MatchState();var finalRows=Enumerable.Range(1,12).Select(i=>Row(i,i+6,i<=6?2:3,1,false)).ToArray();
  foreach(var p in finalRows){p["hero_damage"]=15000;p["objective_damage"]=2000;p["healing"]=500;p["kills"]=5;p["deaths"]=4;p["assists"]=8;p["net_worth"]=30000;}
  finalRows[8]["name"]=new string('W',64);
  var integratedSettings=new Settings{Scout=new ScoutOptions{Network=false,AutoOpen=false}};var joined=new MatchState();map.Seconds=100;
  using(var joinedForm=new SettingsWindow(integratedSettings,()=>{},v=>{}))using(var joinedScout=new ScoutController(integratedSettings,joinedForm))using(var joinedAdvice=new HudAdvice(Source())){
   var tick=typeof(ScoutController).GetMethod("Tick",BindingFlags.NonPublic|BindingFlags.Instance);
   Action<Dictionary<string,object>> deliver=raw=>{joinedScout.Observe(raw);tick.Invoke(joinedScout,null);joined.Apply(LocalSnapshot.Packet(raw),now);joinedAdvice.Update(joined,map,integratedSettings);};
   deliver(Snapshot(1,"PreGameWait",finalRows));C(joinedForm.Scout.Rows.Length==12&&joinedAdvice.CurrentContext.Enemies.Length==6&&joinedAdvice.GetCategory(CounterMode.Team).Any(p=>p.Id==100),"same pregame snapshot drives Scout and counter advice");
   using(var chooser=new CounterAdvicePanel(joinedAdvice,integratedSettings,()=>{})){
    chooser.Size=new Size(940,640);chooser.CreateControl();chooser.RefreshAdvice();
    const BindingFlags members=BindingFlags.NonPublic|BindingFlags.Instance;
    var buttons=(FlowLayoutPanel)typeof(CounterAdvicePanel).GetField("lane",members).GetValue(chooser);
    var options=(Button)typeof(CounterAdvicePanel).GetField("options",members).GetValue(chooser);
    var click=typeof(Button).GetMethod("OnClick",members);
    C(!buttons.Visible,"manual picker hidden by default");click.Invoke(options,new object[]{EventArgs.Empty});
    C(buttons.Controls.Count==6,"six current opponents in expanded picker");
    click.Invoke(buttons.Controls[4],new object[]{EventArgs.Empty});click.Invoke(buttons.Controls[5],new object[]{EventArgs.Empty});
    joinedAdvice.Update(joined,map,integratedSettings);chooser.RefreshAdvice();
    C(joinedAdvice.ManualLanes.Length==2&&buttons.Controls.Cast<Button>().Count(btn=>btn.Text.StartsWith("✓"))==2,"two portrait clicks and visible marks");
   }
   var unchanged=ScoutDecorations.Get(1);finalRows[8]["hero_id"]=31;deliver(Snapshot(2,"GameInProgress",finalRows));C(joinedForm.Scout.Rows.Single(r=>r.Account==9).Hero==31&&ScoutDecorations.Get(9).Hero==31&&joinedAdvice.CurrentContext.LaneEnemies.Any(p=>p.AccountId==9&&p.Hero==31)&&joinedAdvice.GetCategory(CounterMode.Team).All(p=>p.Id!=100),"same hero swap updates Scout portrait, decoration and counter category");C(object.ReferenceEquals(unchanged,ScoutDecorations.Get(1)),"unchanged player decoration reused through another player's hero swap");
   finalRows[8]["hero_id"]=15;deliver(Snapshot(1,"GameInProgress",finalRows));C(joined.KnownRoster.Single(p=>p.AccountId==9).Hero==31&&joinedForm.Scout.Rows.Single(r=>r.Account==9).Hero==31,"stale shared response cannot restore previous hero");finalRows[8]["hero_id"]=31;
  }
  finalState.Apply(LocalSnapshot.Packet(Snapshot(1,"PreGameWait",finalRows)),now);C(finalState.KnownRoster.Length==12&&finalState.Players.Count==0,"full pregame lifecycle waits for gameplay statistics");
  finalState.Apply(LocalSnapshot.Packet(Snapshot(2,"GameInProgress",finalRows)),now);C(finalState.Active&&finalState.Players.Count==12,"full roster enters live game");
  finalRows[0]["hero_damage"]=20000;var terminal=Snapshot(3,"PostGame",finalRows);terminal["winner"]=2;terminal["seconds"]=1800;finalState.Apply(LocalSnapshot.Packet(terminal),now);finalState.WinningTeam=(int?)Json.Number(terminal,"winner");finalState.DurationSeconds=1800;C(LocalSnapshot.Map(terminal).Ended,"terminal phase signals review, not pause");
  var summary=MatchSummary.Capture(finalState,"fixture final");C(summary.Players.Length==12&&summary.Players.Single(p=>p.AccountId==1).Damage==20000&&summary.Rank().All(r=>r.Score.HasValue),"review receives recorded final stats and valid impact scores");using(var dash=new ReviewDashboard(summary){Width=1160,Metric=5})using(var bitmap=new Bitmap(1160,760)){dash.DrawToBitmap(bitmap,new Rectangle(0,0,1160,760));C(dash.Metric==5,"comparison view renders without replacing scoring");}
  C(!new Settings().LiveValidationDiagnostics,"live diagnostics disabled by default");C(LiveDiagnostics.Match("not-a-match-secret")=="unknown","diagnostic match field sanitized");
  Console.WriteLine("Live intelligence checks passed: "+count);
 }
}
