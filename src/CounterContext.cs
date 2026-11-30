using System;
using System.Linq;
using System.Collections.Generic;

namespace DeadlockOverlay {
 public enum CounterMode { Auto,Team,Lane,Situational }
 public sealed class CounterContext {
  public Player Focus;
  public Player[] Enemies=new Player[0],LaneEnemies=new Player[0];
  public string Identity="",Phase="",LaneStatus="";
  public bool Manual,InventoryKnown,LanePhase;
  public long? Souls;
  public long[] OwnedItems=new long[0];
  public int? FreeItemSlots;
  public readonly Dictionary<string,Player> LiveOpponents=new Dictionary<string,Player>();
  public static string Key(Player p){return p.AccountId>0?"a:"+p.AccountId:"s:"+p.Team+":"+p.Slot+":"+p.Hero;}
  public static CounterContext Create(MatchState state,MapSnapshot map,string manual){return CreateSelected(state,map,string.IsNullOrEmpty(manual)?new string[0]:new[]{manual});}
  public static CounterContext CreateSelected(MatchState state,MapSnapshot map,IEnumerable<string> manual){
   var result=new CounterContext();if(state==null||string.IsNullOrEmpty(state.MatchId)||!state.Healthy)return result;
   var roster=state.KnownRoster;var candidates=!state.Spectator?state.Players.Values.Where(p=>p.Local).ToArray():roster.Where(p=>p.Hero>0&&p.Hero==state.ViewedHeroId).ToArray();if(!state.Spectator&&candidates.Length==0)candidates=roster.Where(p=>p.Local).ToArray();
   // Viewing a hero is a perspective change, not a change to the roster's player identity.
   if(candidates.Length!=1&&state.ViewedHeroId>0)candidates=roster.Where(p=>p.Hero==state.ViewedHeroId).ToArray();
   if(candidates.Length!=1||candidates[0].Hero<=0)return result;
   var focus=candidates[0];result.Focus=focus;result.Identity=state.MatchId+":"+Key(focus);result.Enemies=roster.Where(p=>p.Team!=focus.Team&&p.Hero>0).OrderBy(Key).ToArray();
   var seen=state.Players.Values.Where(p=>p.Hero>0&&(state.Received-p.Updated).TotalSeconds<=8).GroupBy(Key).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single());
   Player observed;
   if(seen.TryGetValue(Key(focus),out observed)&&observed.Hero==focus.Hero&&observed.Team==focus.Team){
    result.Souls=observed.UnspentSouls;result.InventoryKnown=observed.LiveItems!=null;result.OwnedItems=observed.LiveItems??new long[0];result.FreeItemSlots=observed.FreeItemSlots;
   }
   foreach(var enemy in result.Enemies)if(seen.TryGetValue(Key(enemy),out observed)&&observed.Hero==enemy.Hero&&observed.Team==enemy.Team)result.LiveOpponents.Add(Key(enemy),observed);
   result.Phase=map!=null&&map.Fresh&&map.Seconds.HasValue?HelperSource.Phase(map.Seconds.Value):"";
   result.LanePhase=LocalSnapshot.Pregame(state.Phase)||map!=null&&map.Fresh&&map.Seconds.HasValue&&map.Seconds.Value<480;
   var chosen=new HashSet<string>(manual);var selected=result.Enemies.Where(p=>chosen.Contains(Key(p))).ToArray();
   if(chosen.Count>0){result.Manual=true;result.LaneEnemies=selected;result.LaneStatus=L.Choose("Manual lane: ","Ручной выбор линии: ")+selected.Length+"/"+chosen.Count;}
   else if(focus.ConfirmedLane.HasValue){result.LaneEnemies=result.Enemies.Where(p=>p.ConfirmedLane==focus.ConfirmedLane).ToArray();result.LaneStatus=result.LaneEnemies.Length>0?L.Choose("Confirmed lane","Подтверждённая линия"):L.Choose("Lane opponents unknown","Противники линии неизвестны");}
   else result.LaneStatus=L.Choose("Lane unconfirmed · using enemy team","Линия не подтверждена · подбор против команды");
   return result;
  }
  public string Signature(string affordability,string owned,CounterMode mode){return Identity+":"+(Focus==null?0:Focus.Hero)+":"+Phase+":"+LanePhase+":"+mode+":"+affordability+":"+owned+":"+InventoryKnown+":"+FreeItemSlots+":"+string.Join(",",Enemies.Select(p=>Key(p)+"/"+p.Hero))+":"+string.Join(",",LaneEnemies.Select(Key))+":"+Manual;}
 }
}
