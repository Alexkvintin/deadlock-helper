using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DeadlockOverlay {
 sealed partial class ReplaySurface {
  ReplayDemoData world;
  ReplayObjectTrack worldSelection;
  string selectionStatus;
  readonly Dictionary<string,bool> layers=new Dictionary<string,bool>();
  readonly Dictionary<ReplayObjectTrack,int> firstRemoval=new Dictionary<ReplayObjectTrack,int>();
  int frameSecond=-1;
  KeyValuePair<ReplayObjectTrack,ReplayObjectSample>[] worldFrame=new KeyValuePair<ReplayObjectTrack,ReplayObjectSample>[0];
  readonly List<KeyValuePair<RectangleF,ReplayObjectTrack>> worldHits=new List<KeyValuePair<RectangleF,ReplayObjectTrack>>();
  bool showHeroes=true,showObjectives=true,showCombat=true;
  public event Action<string> WorldSelected;
  public void SetWorld(ReplayDemoData data){if(world==data)return;world=data;worldSelection=null;frameSecond=-1;worldFrame=new KeyValuePair<ReplayObjectTrack,ReplayObjectSample>[0];PrepareLocations();ClearWorldTerrain();Invalidate();}
  public string HeroLocation(Player p,int second){
   if(world==null||renderMap==null||renderMap.Build!=world.Build||renderMap.Locations==null)return null;
   var sample=world.ExactSample(world.Find(p),second);if(sample==null||!sample.X.HasValue||!sample.Y.HasValue)return null;
   var nearby=renderMap.Locations.Where(l=>l.Layer=="camp").Select(l=>new{Location=l,Distance=Math.Pow(l.Samples[0].X-sample.X.Value,2)+Math.Pow(l.Samples[0].Y-sample.Y.Value,2)}).OrderBy(l=>l.Distance).FirstOrDefault();
   return nearby!=null&&nearby.Distance<=550*550?T("Near ","Рядом с ")+nearby.Location.Name.Replace('_',' '):null;
  }
  void RefreshWorldSelection(){
   if(worldSelection==null)return;
   string label=WorldLabel(worldSelection);if(label==selectionStatus)return;selectionStatus=label;if(WorldSelected!=null)WorldSelected(label);
  }
  void PrepareLocations(){
   firstRemoval.Clear();if(world==null||renderMap==null||renderMap.Build!=world.Build||renderMap.Locations==null)return;
   foreach(var track in world.Objects.Where(o=>o.Layer=="buff"||o.Layer=="breakable")){
    var sample=track.Samples[0];var matches=renderMap.Locations.Where(l=>l.Layer==track.Layer&&Math.Abs(l.Samples[0].X-sample.X)<20&&Math.Abs(l.Samples[0].Y-sample.Y)<20).Take(2).ToArray();
    if(matches.Length!=1)continue;int prior;if(!firstRemoval.TryGetValue(matches[0],out prior)||sample.Second<prior)firstRemoval[matches[0]]=sample.Second;
   }
  }
  void ClearWorldTerrain(){if(terrain!=null){terrain.Dispose();terrain=null;}ClearScaledTerrain();}
  public bool LayerVisible(string key){bool value;return layers.TryGetValue(key,out value)?value:key!="locations";}
  public void SetLayer(string key,bool visible){
   layers[key]=visible;
   if(key=="heroes")showHeroes=visible;
   if(key=="objective"){showObjectives=visible;ClearWorldTerrain();}
   if(key=="combat")showCombat=visible;
   Invalidate();
  }
  ReplayObjectTrack WorldHit(Point at){return worldHits.Where(p=>p.Key.Contains(at)).Select(p=>p.Value).LastOrDefault();}
  string LayerName(string key){switch(key){
   case "neutral":return T("Neutral creep","Нейтральное существо");case "camp":return T("Camp location","Место лагеря");case "sinner":return T("Sinner’s Sacrifice","Жертва грешника");
   case "buff":return T("Buff container","Контейнер усиления");case "breakable":return T("Breakable prop","Разрушаемый объект");
   default:return T("Objective","Цель");}}
  string WorldLabel(ReplayObjectTrack track){
   var state=track.At((int)time);if(state==null)return LayerName(track.Layer);
   if(state.Status==3)return LayerName(track.Layer)+" · "+track.Name.Replace('_',' ')+" · "+T("Configured location · state unknown","Место по карте · состояние неизвестно");
   string detail=track.Layer=="breakable"||track.Layer=="buff"?T("Disappearance inferred","Исчезновение вычислено"):
    state.Status==1?track.Layer=="sinner"?T("Spent · reset unconfirmed","Исчерпана · сброс не подтверждён"):T("Defeated","Уничтожен"):
    state.Status==2?T("Disappearance inferred · killer unknown","Исчезновение вычислено · убийца неизвестен"):
    track.Layer=="neutral"&&(int)time-state.Second>20?T("Last seen · current state unknown","Последнее наблюдение · текущее состояние неизвестно"):T("Observed","Наблюдался");
   string type=track.Name.Length==0?"":" · "+track.Name.Replace("citadel_breakable_prop_","").Replace("citadel_breakable_","").Replace('_',' ');
   return LayerName(track.Layer)+type+" · "+detail+" · "+ReviewReplayPane.Format(state.Second)+(state.Health.HasValue?" · "+state.Health+" / "+state.Maximum:"");
  }
  sealed class MapMark {public ReplayObjectTrack Track;public ReplayObjectSample State;public PointF Pixel;}
  void DrawWorld(Graphics g,RectangleF square,RectangleF viewport){
   worldHits.Clear();if(world==null)return;
   int second=(int)time;var marks=new List<MapMark>();
   if(frameSecond!=second){frameSecond=second;worldFrame=world.Objects.Select(o=>new KeyValuePair<ReplayObjectTrack,ReplayObjectSample>(o,o.At(second))).Where(p=>p.Value!=null).ToArray();}
   foreach(var record in worldFrame){
    var track=record.Key;var sample=record.Value;if(!LayerVisible(track.Layer))continue;
    // Removed entities leave a short event marker, then disappear. No future spawn time is inferred.
    if(sample.Status!=0&&second-sample.Second>5&&track!=worldSelection)continue;
    var pixel=Project(sample.X,sample.Y,square);if(!viewport.Contains(pixel))continue;
    marks.Add(new MapMark{Track=track,State=sample,Pixel=pixel});
   }
   if(renderMap!=null&&renderMap.Build==world.Build&&renderMap.Locations!=null)foreach(var track in renderMap.Locations){
    string layer=track.Layer=="camp"?"neutral":track.Layer;if(!LayerVisible(layer)||track.Layer!="camp"&&(!LayerVisible("locations")||zoom<1.45f))continue;
    int removal;if(firstRemoval.TryGetValue(track,out removal)&&second>=removal)continue;
    var sample=track.Samples[0];var pixel=Project(sample.X,sample.Y,square);if(viewport.Contains(pixel))marks.Add(new MapMark{Track=track,State=sample,Pixel=pixel});
   }
   float cell=(zoom<1.25f?26:16)*Unit;
   if(zoom<1.65f)foreach(var group in marks.GroupBy(m=>Tuple.Create(m.Track.Layer,(int)(m.Pixel.X/cell),(int)(m.Pixel.Y/cell)))){
    var chosen=group.FirstOrDefault(p=>p.Track==worldSelection)??group.First();DrawWorldMark(g,chosen,group.Count());
   }else foreach(var mark in marks)DrawWorldMark(g,mark,1);
  }
  void DrawWorldMark(Graphics g,MapMark mark,int count){
   var state=mark.State;var track=mark.Track;var p=mark.Pixel;
   Color color=track.Layer=="neutral"||track.Layer=="camp"?WorkspaceSkin.Teal:track.Layer=="sinner"?WorkspaceSkin.Violet:track.Layer=="breakable"?WorkspaceSkin.Blue:WorkspaceSkin.Gold;
   bool unknown=state.Status==3||track.Layer=="neutral"&&(int)time-state.Second>20;
   if(state.Status==1)color=WorkspaceSkin.Danger;
   if(state.Status==2)color=WorkspaceSkin.Muted;
   float r=(track==worldSelection?8:5)*Unit;var box=new RectangleF(p.X-r,p.Y-r,2*r,2*r);
   using(var fill=new SolidBrush(Color.FromArgb(unknown?65:150,color)))using(var ink=new Pen(color,track==worldSelection?2:1)){
    if(state.Status==3){using(var faint=new Pen(Color.FromArgb(95,color),1))g.DrawRectangle(faint,Rectangle.Round(box));}
    else if(state.Status!=0){g.DrawLine(ink,box.Left,box.Top,box.Right,box.Bottom);g.DrawLine(ink,box.Right,box.Top,box.Left,box.Bottom);}
    else if(track.Layer=="neutral"){if(!unknown)g.FillEllipse(fill,box);g.DrawEllipse(ink,box);}
    else if(track.Layer=="breakable"){g.FillRectangle(fill,box);g.DrawRectangle(ink,Rectangle.Round(box));}
    else if(track.Layer=="sinner"){g.FillEllipse(fill,box);g.DrawEllipse(ink,box);g.DrawLine(ink,box.Left,p.Y,box.Right,p.Y);g.DrawLine(ink,p.X,box.Top,p.X,box.Bottom);}
    else {var corners=new[]{new PointF(p.X,box.Top),new PointF(box.Right,p.Y),new PointF(p.X,box.Bottom),new PointF(box.Left,p.Y)};g.FillPolygon(fill,corners);g.DrawPolygon(ink,corners);}
   }
   if(count>1)Design.Text(g,count.ToString(),9*Unit,WorkspaceSkin.Text,new RectangleF(box.Right+1,box.Top-3,22*Unit,15*Unit),true);
   box.Inflate(4*Unit,4*Unit);worldHits.Add(new KeyValuePair<RectangleF,ReplayObjectTrack>(box,track));
  }
 }
}
