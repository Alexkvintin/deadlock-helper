using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed class ReplayHealthState {
  public long? Health,Maximum,Previous;
  public bool Dead;public bool? Alive;
  public static ReplayHealthState At(ReplayDemoData demo,ReplayDemoData.Actor actor,int second){
   var result=new ReplayHealthState();if(demo==null||actor==null)return result;
   var current=demo.Sample(actor,second);if(current==null||current.Second!=second)return result;
   result.Maximum=current.MaxHealth>0?current.MaxHealth:null;result.Alive=current.Alive;result.Dead=current.Alive==false;
   result.Health=current.Health>=0&&(current.Health!=0||result.Dead)?current.Health:null;
   if(second>0&&current.Alive==true){var before=demo.Sample(actor,second-1);if(before!=null&&before.Second==second-1&&before.Health>0&&before.Alive==true&&before.MaxHealth==current.MaxHealth)result.Previous=before.Health;}
   return result;
  }
 }
 sealed class ReplayHealthPanel:Control {
  readonly Settings settings;readonly int team;readonly ToolTip tooltip=new ToolTip{InitialDelay=150};
  Player[] players=new Player[0];ReplayDemoData.Actor[] actors=new ReplayDemoData.Actor[0];ReplayHealthState[] health=new ReplayHealthState[0];
  ReplayDemoData demo;Player selected;int second=-1,hover=-1;double phase=1;bool motion;
  public event Action<Player,bool> Choose;
  public ReplayHealthPanel(Settings settings,int team){this.settings=settings;this.team=team;DoubleBuffered=true;ResizeRedraw=true;BackColor=WorkspaceSkin.Solid;AccessibleName=Patrons.Name(team)+" HP";}
  public void Bind(MatchSummary summary,ReplayDemoData full,Player focus){players=summary==null?new Player[0]:summary.Players.Where(p=>p.Team==team).OrderBy(p=>p.Slot).Take(6).ToArray();demo=full;actors=players.Select(p=>demo==null?null:demo.Find(p)).ToArray();health=players.Select(p=>new ReplayHealthState()).ToArray();second=-1;hover=-1;tooltip.Hide(this);SelectPlayer(focus);Invalidate();}
  public void SelectPlayer(Player player){if(selected==player)return;selected=player;Invalidate();}
  public void SetTime(double time,bool animate){int now=(int)time;double nextPhase=animate?Math.Min(1,(time-now)*2.8):1;bool changes=now!=second;if(changes){second=now;health=actors.Select(a=>ReplayHealthState.At(demo,a,now)).ToArray();}bool delta=health.Any(h=>h.Health.HasValue&&h.Previous.HasValue&&h.Health!=h.Previous);if(changes||motion!=animate||delta&&Math.Abs(nextPhase-phase)>.08){phase=nextPhase;motion=animate;Invalidate();}}
  float Unit{get{return DeviceDpi/96f;}}
  float Row{get{return Math.Max(1,Math.Min(64,(Height/Unit-27)/6f));}}
  int Index(Point point){int i=(int)Math.Floor((point.Y/Unit-25)/Row);return i>=0&&i<players.Length?i:-1;}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(Unit,Unit);g.SmoothingMode=SmoothingMode.AntiAlias;float w=Width/Unit,row=Row;Color tone=ReplayEntry.TeamColor(team);
   Design.Text(g,Patrons.Name(team),11,tone,new RectangleF(6,4,w-12,19),true);
   for(int i=0;i<players.Length;i++){var p=players[i];var hp=health[i];float y=25+i*row;var box=new RectangleF(4,y,w-8,Math.Max(1,row-3));Theme.Fill(g,p==selected?WorkspaceSkin.Elevated:WorkspaceSkin.Background,box,5);
    if(p==selected)using(var pen=new Pen(tone,1.5f))using(var outline=Theme.Round(box,5))g.DrawPath(pen,outline);
    float size=Math.Max(12,Math.Min(32,row-10)),x=8+size+5;var portrait=new RectangleF(7,y+3,size,size);HeroArtResolver.Draw(g,p.Hero,p.HeroName,portrait,HeroArtSize.Medium);if(hp.Dead)Theme.Fill(g,Color.FromArgb(135,WorkspaceSkin.Background),portrait,3);
    bool tiny=row<35;string label=settings!=null&&settings.ReplayPlayerNames?p.Name:p.HeroName;if(!tiny)Design.Text(g,string.IsNullOrWhiteSpace(label)?p.HeroName:label,Math.Min(12,Math.Max(8,row*.28f)),WorkspaceSkin.Text,new RectangleF(x,y+3,w-x-5,Math.Min(19,row*.40f)),true);
    string value=hp.Dead?L.Choose("DEAD","МЁРТВ"):hp.Health.HasValue?(hp.Health.Value.ToString()+" / "+(hp.Maximum.HasValue?hp.Maximum.Value.ToString():"?")):"?";
    if(hp.Dead||settings==null||settings.ReplayNumericHealth)Design.Text(g,value,Math.Min(11,Math.Max(8,row*.23f)),hp.Dead?Color.IndianRed:WorkspaceSkin.Text,new RectangleF(x,tiny?y+2:y+row*.40f,w-x-5,Math.Max(8,row*.28f)));
    var bar=new RectangleF(8,y+row-10,w-16,5);Theme.Fill(g,WorkspaceSkin.Elevated,bar,2);
    if(hp.Health.HasValue&&hp.Maximum.HasValue){double actual=hp.Health.Value/(double)hp.Maximum.Value,from=hp.Previous.HasValue?hp.Previous.Value/(double)hp.Maximum.Value:actual;double ratio=Math.Max(0,Math.Min(1,motion?from+(actual-from)*phase:actual));
     if(ratio>0)Theme.Fill(g,hp.Dead?WorkspaceSkin.Muted:WorkspaceSkin.Teal,new RectangleF(bar.X,bar.Y,(float)(bar.Width*ratio),bar.Height),2);
     if(motion&&phase<1&&from!=actual){float start=(float)Math.Max(0,Math.Min(1,Math.Min(from,actual))),end=(float)Math.Max(0,Math.Min(1,Math.Max(from,actual)));if(end>start)Theme.Fill(g,Color.FromArgb((int)(90+150*(1-phase)),actual<from?Color.IndianRed:Color.LightGreen),new RectangleF(bar.X+bar.Width*start,bar.Y,bar.Width*(end-start),bar.Height),2);}
    }
   }
  }
  protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);int i=Index(e.Location);if(e.Button==MouseButtons.Left&&i>=0&&Choose!=null)Choose(players[i],false);}
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);int i=Index(e.Location);if(e.Button==MouseButtons.Left&&i>=0&&Choose!=null)Choose(players[i],true);}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int i=Index(e.Location);if(i!=hover){hover=i;if(i<0)tooltip.SetToolTip(this,"");else{var h=health[i];tooltip.SetToolTip(this,players[i].HeroName+" · HP "+(h.Health.HasValue?h.Health.Value.ToString():"?")+"/"+(h.Maximum.HasValue?h.Maximum.Value.ToString():"?")+" · "+(h.Dead?L.Choose("Dead","Мёртв"):h.Alive==true?L.Choose("Alive","Жив"):L.Choose("Unknown","Неизвестно"))+"\n"+L.Choose("Click to select · double-click to follow","Клик - выбор · двойной клик - слежение"));}}}
  protected override void OnMouseLeave(EventArgs e){hover=-1;base.OnMouseLeave(e);}
  protected override void Dispose(bool disposing){if(disposing)tooltip.Dispose();base.Dispose(disposing);}
 }
}
