using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ProfileHeader:Control {
  readonly ArtCache artwork=new ArtCache();
  SteamPerson account;
  Image avatar;
  int hero;
  string statistics="";
  public ProfileHeader(){Dock=DockStyle.Top;Height=118;BackColor=Theme.Card;DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);}
  public void UpdateIdentity(SteamPerson player,int main,string line){
   if(account!=null&&(player==null||player.Account!=account.Account))SetAvatar(null);
   account=player;hero=main;statistics=line;Invalidate();
  }
  public void SetAvatar(Image image){
   if(avatar!=null)avatar.Dispose();avatar=image==null?null:new Bitmap(image);Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;float scale=DeviceDpi/96f;g.ScaleTransform(scale,scale);
   float width=ClientSize.Width/scale,height=ClientSize.Height/scale;
   if(width<120||height<75)return;
   var image=hero>0?artwork.Get("hero-"+hero):null;
   int offset=(int)(width*.56f);
   if(image!=null&&image.Width>=256){
    var region=new Rectangle(offset,0,(int)width-offset,(int)height);
    Design.Cover(g,image,region);
    using(var shade=new LinearGradientBrush(region,Theme.Card,Color.FromArgb(36,Theme.Card),0f))g.FillRectangle(shade,region);
   }
   string name=account==null?L.Choose("My Profile","Мой профиль"):account.Name;
   ProfileVisuals.Avatar(g,avatar,new RectangleF(14,13,72,72),name);
   Design.Text(g,name,21,Theme.Gold,new RectangleF(101,15,width-121,32),true);
   Design.Text(g,statistics,13,Theme.Ink,new RectangleF(101,53,width-121,48));
  }
  protected override void Dispose(bool disposing){if(disposing){artwork.Dispose();if(avatar!=null)avatar.Dispose();}base.Dispose(disposing);}
 }
}
