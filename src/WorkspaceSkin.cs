using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeadlockOverlay {
 // Companion surfaces. The gaming HUD has its own palette in Theme.
 public static class WorkspaceSkin {
  public static readonly Color Background=Color.FromArgb(14,20,25),Solid=Color.FromArgb(21,31,37),
   Glass=Color.FromArgb(29,44,51),Elevated=Color.FromArgb(37,55,61),Border=Color.FromArgb(87,80,65),
   Text=Color.FromArgb(249,239,220),Muted=Color.FromArgb(185,193,194),Gold=Color.FromArgb(230,187,121),
   Teal=Color.FromArgb(129,226,199),Danger=Color.FromArgb(255,163,154),Warning=Color.FromArgb(246,204,128),
   Shadow=Color.FromArgb(51,0,0,0);
  public const float Radius=9;
  public const int Gap=8,DefaultBlur=3;
  public static Color Translucent(Settings settings){return Color.FromArgb((settings==null?87:settings.VisualOpacity)*255/100,Solid);}
  public static void Card(Graphics g,RectangleF rect,Settings settings,bool selected=false){
   Theme.Fill(g,Shadow,new RectangleF(rect.X,rect.Y+2,rect.Width,rect.Height),Radius);
   Theme.Fill(g,selected?Elevated:Translucent(settings),rect,Radius);
   using(var path=Theme.Round(rect,Radius))using(var pen=new Pen(Color.FromArgb(132,Border)))g.DrawPath(pen,path);
  }
 }
 public sealed class WorkspaceNavigation:FlowLayoutPanel {
  readonly SceneBackdrop scene=new SceneBackdrop();
  internal Settings VisualSettings;
  public WorkspaceNavigation(){DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);}
  protected override void OnPaintBackground(PaintEventArgs e){
   if(Width<1||Height<1)return;
   scene.Paint(e.Graphics,ClientRectangle,VisualSettings,"background");
   using(var gradient=new LinearGradientBrush(ClientRectangle,Color.FromArgb(172,WorkspaceSkin.Background),Color.FromArgb(232,WorkspaceSkin.Background),90))
    e.Graphics.FillRectangle(gradient,ClientRectangle);
  }
  protected override void Dispose(bool disposing){if(disposing)scene.Dispose();base.Dispose(disposing);}
 }
}
