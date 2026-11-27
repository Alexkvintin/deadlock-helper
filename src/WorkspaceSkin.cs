using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DeadlockOverlay {
 // Companion surfaces. The gaming HUD has its own palette in Theme.
 public static class WorkspaceSkin {
  static readonly string tokens=ReadTokens();
  public static readonly Color Background=ColorToken("background",0x0d1319),Solid=ColorToken("solid",0x17232c),
   Glass=ColorToken("glass",0x1b2b34),Elevated=ColorToken("raised",0x233742),Border=ColorToken("border",0x54616a),
   Text=ColorToken("text",0xf4ecdd),Muted=ColorToken("muted",0xb2bec4),Gold=ColorToken("gold",0xe4ba7a),
   Teal=ColorToken("teal",0x7edacb),Danger=ColorToken("danger",0xf49b9b),Warning=ColorToken("warning",0xebc482),
   Victory=ColorToken("victory",0x8addae),Copper=ColorToken("copper",0xbc865d),Blue=ColorToken("blue",0xa7c9ee),
   Violet=ColorToken("violet",0xc6b4fb),
   Shadow=Color.FromArgb(51,0,0,0);
  public static readonly int Radius=SizeToken("corner-card",12),ControlRadius=SizeToken("corner-control",9),
   Gap=SizeToken("space-2",8),ControlHeight=SizeToken("control-height",38);
  public const int DefaultBlur=3;
  static string ReadTokens(){
   try{return File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","profile-web","tokens.css"));}
   catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}
  }
  static int SizeToken(string key,int fallback){
   var match=Regex.Match(tokens,"--"+key+@":\s*(\d{1,2})px;");
   return match.Success?int.Parse(match.Groups[1].Value):fallback;
  }
  static Color ColorToken(string key,int fallback){
   var match=Regex.Match(tokens,"--"+key+@":\s*#([a-fA-F0-9]{6});");
   return Color.FromArgb(unchecked((int)0xff000000)|(match.Success?Convert.ToInt32(match.Groups[1].Value,16):fallback));
  }
  public static Color Translucent(Settings settings){return Color.FromArgb((settings==null?87:settings.VisualOpacity)*255/100,Glass);}
  public static void Card(Graphics g,RectangleF rect,Settings settings,bool selected=false){
   Theme.Fill(g,Shadow,new RectangleF(rect.X,rect.Y+2,rect.Width,rect.Height),Radius);
   Theme.Fill(g,selected?Elevated:Translucent(settings),rect,Radius);
   using(var path=Theme.Round(rect,Radius))using(var pen=new Pen(Color.FromArgb(selected?210:100,selected?Gold:Border)))g.DrawPath(pen,path);
  }
  internal static void ReviewPanel(Graphics g,RectangleF box,bool dense){
   Theme.Fill(g,dense?Solid:Color.FromArgb(229,Background),box,Radius);
   using(var shape=Theme.Round(box,Radius))using(var edge=new Pen(Color.FromArgb(dense?56:36,Border)))g.DrawPath(edge,shape);
  }
  public static void ButtonStyle(Button button,bool primary=false){
   button.UseVisualStyleBackColor=false;button.FlatStyle=FlatStyle.Flat;
   button.BackColor=primary?Teal:Elevated;button.ForeColor=primary?Background:Text;
   button.FlatAppearance.BorderColor=Border;button.FlatAppearance.BorderSize=0;
   button.FlatAppearance.MouseOverBackColor=primary?Victory:Color.FromArgb(57,73,81);
   button.FlatAppearance.MouseDownBackColor=primary?Victory:Glass;
   button.Font=new Font("Segoe UI Semibold",9.5f);
   button.Height=ControlHeight;button.Cursor=Cursors.Hand;
   EventHandler shape=(s,e)=>{
    var old=button.Region;
    using(var path=Theme.Round(new RectangleF(0,0,button.Width,button.Height),ControlRadius))button.Region=new Region(path);
    if(old!=null)old.Dispose();
   };
   shape(button,EventArgs.Empty);button.SizeChanged+=shape;
  }
 }
 public sealed class WorkspaceNavigation:FlowLayoutPanel {
  public WorkspaceNavigation(){
   BackColor=WorkspaceSkin.Background;
   SetStyle(ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
  }
  protected override void OnPaint(PaintEventArgs e){
   using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);
   if(Width>0){using(var border=new Pen(WorkspaceSkin.Solid))e.Graphics.DrawLine(border,Width-1,0,Width-1,Height);}
   base.OnPaint(e);
  }
 }
 internal sealed class WorkspaceNavButton:Button {
  readonly string glyph;
  bool hovering,active;
  internal bool Active {
   get{return active;}
   set{if(active!=value){active=value;Invalidate();}}
  }
  internal WorkspaceNavButton(int target){
   glyph=target==6?"scout":target==8?"history":target==9?"search":target==10?"person":target==7?"settings":
    target==4?"keys":target==2?"chart":target==1?"overlay":target==5?"info":"home";
   FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseMnemonic=false;Cursor=Cursors.Hand;
   SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
    ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   BackColor=WorkspaceSkin.Background;Font=new Font("Segoe UI Semibold",9.5f);
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hovering=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovering=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   // A child owns all its pixels. Keep native text within the WinForms update region.
   using(var brush=new SolidBrush(BackColor))g.FillRectangle(brush,e.ClipRectangle);
   if(Width<2||Height<4)return;
   g.SmoothingMode=SmoothingMode.AntiAlias;float dpi=DeviceDpi/96f;
   var box=new RectangleF(0,1,Width,Height-2);
   if(Active||hovering||Focused)Theme.Fill(g,Active?WorkspaceSkin.Elevated:WorkspaceSkin.Glass,box,WorkspaceSkin.ControlRadius*dpi);
   if(Active)Theme.Fill(g,WorkspaceSkin.Teal,new RectangleF(2,Height*.27f,2*dpi,Height*.46f),1);
   float size=Math.Min(17*dpi,Height-4);
   ScoutGlyphs.Draw(g,glyph,new RectangleF(12*dpi,(Height-size)/2,size,size),Active?WorkspaceSkin.Teal:WorkspaceSkin.Muted);
   TextRenderer.DrawText(g,Text,Font,new Rectangle((int)(37*dpi),0,Math.Max(1,Width-(int)(42*dpi)),Height),
    Active?WorkspaceSkin.Text:WorkspaceSkin.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
    TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform);
   if(Focused&&ShowFocusCues){using(var pen=new Pen(WorkspaceSkin.Teal))using(var path=Theme.Round(box,WorkspaceSkin.ControlRadius*dpi))g.DrawPath(pen,path);}
  }
 }
 public sealed class WorkspaceInput:Panel {
  public readonly TextBox Field;
  public WorkspaceInput(string name,bool multiline=false){
   Padding=new Padding(11,multiline?9:7,11,multiline?9:6);Height=WorkspaceSkin.ControlHeight;
   BackColor=WorkspaceSkin.Solid;DoubleBuffered=true;
   Field=new TextBox{Dock=DockStyle.Fill,Multiline=multiline,BorderStyle=BorderStyle.None,BackColor=WorkspaceSkin.Solid,
    ForeColor=WorkspaceSkin.Text,AccessibleName=name,Font=new Font("Segoe UI",11f),
    ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None};
   Controls.Add(Field);Field.GotFocus+=(s,e)=>Invalidate();Field.LostFocus+=(s,e)=>Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
   using(var path=Theme.Round(new RectangleF(.5f,.5f,Width-1,Height-1),WorkspaceSkin.ControlRadius))
   using(var pen=new Pen(Field.Focused?WorkspaceSkin.Teal:WorkspaceSkin.Border))e.Graphics.DrawPath(pen,path);
  }
  [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
  static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr show,string messageText);
  public void Placeholder(string text){
   Action show=()=>SendMessage(Field.Handle,0x1501,new IntPtr(1),text);
   if(Field.IsHandleCreated)show();else Field.HandleCreated+=(s,e)=>show();
  }
 }
 public class WorkspaceDialog:Form {
  public WorkspaceDialog(string caption,int width,int height){
   Text=caption;ClientSize=new Size(width,height);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
   BackColor=WorkspaceSkin.Background;ForeColor=WorkspaceSkin.Text;Font=new Font("Segoe UI",10);
   StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;
   Padding=new Padding(24);Shown+=(s,e)=>Design.Fit(this);
   AccessibleName=caption;
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   if(Width<2||Height<2)return;
   using(var border=new Pen(WorkspaceSkin.Border))e.Graphics.DrawRectangle(border,0,0,Width-1,Height-1);
   using(var accent=new Pen(WorkspaceSkin.Gold,2))e.Graphics.DrawLine(accent,24,1,102,1);
  }
  public static bool Confirm(IWin32Window owner,string title,string body,string confirm,bool dangerous=false){
   using(var dialog=new WorkspaceDialog(title,460,176)){
    var caption=new Label{Text=title,Font=new Font("Segoe UI Semibold",13),Dock=DockStyle.Top,Height=31,ForeColor=WorkspaceSkin.Gold};
    var text=new Label{Text=body,Dock=DockStyle.Fill,ForeColor=WorkspaceSkin.Text};
    var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=41,FlowDirection=FlowDirection.RightToLeft};
    var yes=new Button{Text=confirm,DialogResult=DialogResult.OK,AutoSize=true};
    var no=new Button{Text=L.Choose("Cancel","Отмена"),DialogResult=DialogResult.Cancel,AutoSize=true};
    WorkspaceSkin.ButtonStyle(yes,!dangerous);WorkspaceSkin.ButtonStyle(no);
    if(dangerous)yes.ForeColor=WorkspaceSkin.Danger;
    actions.Controls.AddRange(new Control[]{yes,no});
    dialog.Controls.Add(text);dialog.Controls.Add(actions);dialog.Controls.Add(caption);
    dialog.CancelButton=no;dialog.ActiveControl=no;
    return dialog.ShowDialog(owner)==DialogResult.OK;
   }
  }
 }
}
