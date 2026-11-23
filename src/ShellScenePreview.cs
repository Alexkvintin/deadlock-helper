using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ShellScenePreview:Control {
  readonly Settings settings;
  readonly SceneBackdrop scene=new SceneBackdrop();
  public bool ShowSample;
  public ShellScenePreview(Settings settings){
   this.settings=settings;
   Dock=DockStyle.Right;Width=330;DoubleBuffered=true;TabStop=false;
   SetStyle(ControlStyles.ResizeRedraw,true);
  }
  protected override void OnPaintBackground(PaintEventArgs e){scene.Paint(e.Graphics,ClientRectangle,settings,"background");}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var pen=new Pen(Design.Line))g.DrawLine(pen,0,0,0,Height);
   float scale=DeviceDpi/96f;
   g.ScaleTransform(scale,scale);
   float width=Width/scale-34;
   if(width<80)return;
   if(ShowSample){
    var pane=new RectangleF(17,22,width,152);
    Theme.Fill(g,Color.FromArgb(settings.VisualOpacity*255/100,Theme.Card),pane,10);
    Design.Frame(g,pane,Design.Line);
    Design.Text(g,L.Choose("APPEARANCE PREVIEW","ПРЕДПРОСМОТР"),12,Theme.Gold,new RectangleF(32,41,width-30,21),true);
    Design.Text(g,L.Choose("Hero damage","Урон героям"),14,Theme.Ink,new RectangleF(32,80,width-30,25),true);
    using(var font=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel))
    using(var color=new SolidBrush(Theme.HeroDamage))g.DrawString("24,860",font,color,28,108);
    Theme.Fill(g,Color.FromArgb(155,Theme.HeroDamage),new RectangleF(32,150,(width-30)*.76f,3),1);
   }
  }
  protected override void Dispose(bool disposing){if(disposing)scene.Dispose();base.Dispose(disposing);}
 }
}
