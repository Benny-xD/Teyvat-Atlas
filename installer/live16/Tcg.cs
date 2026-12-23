using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed partial class AtlasLive {
 // TCG owns its capture lifetime. Hotkeys apply only to the foreground game.
 internal sealed class DuelView {
  public bool otherDisplay {get;set;} public bool auto {get;set;} public bool hints {get;set;} public int epoch {get;set;}
  public Coach coach {get;set;} public int[][] places {get;set;}
  public int round {get;set;} public int dice {get;set;}
  public int hand {get;set;} public int deck {get;set;}
  public int[] costs {get;set;} public int corner {get;set;}
  public int scale {get;set;} public int alpha {get;set;}
  public bool shortcuts {get;set;} public bool hidden {get;set;}
  public string notice {get;set;} public string[] keys {get;set;}
 }
 sealed partial class CardPanel:Form {
  const int WidthBase=316, HeightBase=154, KeyStart=640;
  readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=220};
  readonly List<int> bound=new List<int>();
  DuelView view;
  bool running,linked,registered;
  string failed="",lastPanel="";
  [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
  [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int StyleOf(IntPtr h,int index);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT bounds);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint relation);
  long nextRaise;
  internal static bool AheadOf(IntPtr panel,IntPtr game){
   // Walk from this window towards the top. Do not query titles or pixels.
   if(game==IntPtr.Zero||game==panel)return true;
   for(int i=0;i<256;i++){
    panel=GetWindow(panel,3);
    if(panel==IntPtr.Zero)return true;
    if(panel==game)return false;
   }
   return true;
  }
  bool Present(Rectangle rect,IntPtr game){
   bool changed=Bounds!=rect||!Visible;
   if(Bounds!=rect)Bounds=rect;
   if(!Visible)Show();
   long now=visionClock.ElapsedMilliseconds;
   if(changed||now>=nextRaise||!IsWindowVisible(Handle)||!AheadOf(Handle,game)){
    // Even at alpha 255 a layered window must have initialized attributes.
    byte opacity=(byte)Math.Round(Math.Min(100,Math.Max(40,view.alpha))*255.0/100.0);
    if(!SetLayeredWindowAttributes(Handle,0,opacity,2))return false;
    if(!SetWindowPos(Handle,new IntPtr(-1),rect.X,rect.Y,rect.Width,rect.Height,0x0050))return false;
    nextRaise=now+1200;
    if(changed){Invalidate();Update();}
   }
   RECT r;
   return IsWindowVisible(Handle)&&(StyleOf(Handle,-20)&8)!=0&&GetWindowRect(Handle,out r)&&
    r.right>r.left&&r.bottom>r.top&&rect.Contains(new Point((r.left+r.right)/2,(r.top+r.bottom)/2))&&AheadOf(Handle,game);
  }
  static Rectangle PanelArea(Rectangle client,bool requested,out bool other,out bool full){
   var primary=Screen.FromRectangle(client);
   full=client.Contains(primary.Bounds);other=false;
   if(requested)foreach(var display in Screen.AllScreens){
    if(display.DeviceName==primary.DeviceName||display.Bounds.IntersectsWith(client))continue;
    other=true;return display.WorkingArea;
   }
   return client;
  }
  void ReportPanel(bool shown,bool other,bool full,Rectangle client){
   string stamp=shown+"-"+other+"-"+full+"-"+client.Width+"-"+client.Height;
   if(lastPanel==stamp)return;
   lastPanel=stamp;
   Send(new {panel=new {shown=shown,other=other,full=full,width=client.Width,height=client.Height}});
  }
  // Separate short-lived process. It never binds keys, scans or starts the duel.
  public static int Preview(){
   var v=json.Deserialize<DuelView>(Console.ReadLine());
   if(v==null||v.costs==null||v.costs.Length!=3||v.scale<70||v.scale>160)return 2;
   v.round=1;v.dice=8;v.hand=5;v.deck=25;v.shortcuts=false;v.auto=false;
   v.notice="Test překrytí · za 5 sekund zmizí";
   using(var panel=new CardPanel())using(var timer=new System.Windows.Forms.Timer{Interval=5000}){
    var display=Screen.FromHandle(GetForegroundWindow());bool other,full;
    var area=PanelArea(display.WorkingArea,v.otherDisplay,out other,out full);
    var rect=Place(area.Location,area.Width,area.Height,v);
    panel.view=v;
    if(!panel.Present(rect,IntPtr.Zero))return 3;
    timer.Tick+=delegate{timer.Stop();panel.Hide();Application.ExitThread();};
    timer.Start();Application.Run();
    Send(new {ok=true,other=other});return 0;
   }
  }
  DateTime clearAt;
  public CardPanel(){
   StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
   ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
   BackColor=Color.FromArgb(22,27,51);
   tick.Tick+=delegate{RefreshWindow();};
  }
  protected override bool ShowWithoutActivation {get{return true;}}
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
  static Rectangle Place(Point p,int width,int height,DuelView v){
   double scale=Math.Max(.75,Math.Min(2.0,height/1080.0))*v.scale/100.0;
   scale=Math.Min(scale,Math.Min((width-30.0)/WidthBase,(height-30.0)/HeightBase));
   int w=(int)Math.Round(WidthBase*scale),h=(int)Math.Round(HeightBase*scale);
   int pad=Math.Min(24,Math.Max(8,height/65));
   var bounds=new Rectangle(p.X+((v.corner&1)!=0?width-w-pad:pad),p.Y+((v.corner&2)!=0?height-h-pad:pad),w,h);
   // Keep the configured corner unless it covers the proposed click.
   if(v.auto&&v.hints&&v.coach!=null&&v.coach.target!=null&&v.coach.target.Length==2){
    var aim=At(new Size(width,height),v.coach.target);aim.Offset(p);
    int radius=Math.Max(27,(int)Math.Ceiling(Math.Min(height,width/1.7778)*.065));
    var marker=new Rectangle(aim.X-radius,aim.Y-radius,2*radius,2*radius);
    if(bounds.IntersectsWith(marker)){
     bounds.Y=p.Y+((v.corner&2)!=0?pad:height-h-pad);
     if(bounds.IntersectsWith(marker))bounds.X=p.X+((v.corner&1)!=0?pad:width-w-pad);
    }
   }
   return bounds;
  }
  void ReleaseKeys(){
   foreach(int i in bound)UnregisterHotKey(Handle,KeyStart+i);
   bound.Clear();registered=false;failed="";
  }
  void BindKeys(){
   var conflicts=new List<string>();
   for(int i=0;i<view.keys.Length;i++){
    if(view.hidden&&i<6)continue; // keep only show and stop while hidden
    string key=view.keys[i];
    if(key.Length==1&&RegisterHotKey(Handle,KeyStart+i,0x4006,(uint)key[0]))bound.Add(i);
    else conflicts.Add(key);
   }
   registered=true;failed=String.Join(", ",conflicts);
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x312){
    int i=m.WParam.ToInt32()-KeyStart;
    if(running&&registered&&bound.Contains(i)&&GameWindow(GetForegroundWindow()))Send(new {key=i});
    return;
   }
   base.WndProc(ref m);
  }
  void RefreshWindow(){
   if(!running||view==null)return;
   var w=GetForegroundWindow();Point p=Point.Empty;RECT r=new RECT();
   bool game=GameWindow(w)&&GetClientRect(w,out r)&&ClientToScreen(w,ref p)&&r.right>=480&&r.bottom>=320;
   bool need=game&&view.shortcuts,report=game!=linked||need!=registered;
   if(need!=registered){if(need)BindKeys();else ReleaseKeys();}
   linked=game;
   if(report)Send(new {game=game,conflicts=failed});
   if(!String.IsNullOrEmpty(view.notice)&&DateTime.UtcNow>=clearAt){view.notice="";Invalidate();}
   if(!game||view.hidden){ClearScan();if(Visible)Hide();lastPanel="";nextRaise=0;return;}
   var clientArea=new Rectangle(p.X,p.Y,r.right,r.bottom);
   bool other,full;
   var area=PanelArea(clientArea,view.otherDisplay,out other,out full);
   var rect=Place(area.Location,area.Width,area.Height,view);
   bool shown=Present(rect,w);
   ReportPanel(shown,other,full,clientArea);
   if(shown)VisionTick(w,new Rectangle(p.X,p.Y,r.right,r.bottom));
   else ClearScan();
  }
  void Apply(DuelView next){
   if(next==null||next.costs==null||next.costs.Length!=3||next.keys==null||next.keys.Length!=8){Quit();return;}
   if(registered&&view!=null&&view.hidden!=next.hidden)ReleaseKeys();
   if(view==null||next.notice!=view.notice)clearAt=DateTime.UtcNow.AddSeconds(3);
   if(view==null||view.alpha!=next.alpha||view.otherDisplay!=next.otherDisplay)nextRaise=0;
   view=next;
   RefreshWindow();Invalidate();
  }
  void Quit(){
   if(!running)return;
   running=false;tick.Stop();ClearScan();if(pointer!=null)pointer.Dispose();ReleaseKeys();Hide();Application.ExitThread();
  }
  void ReadPipe(){
   try{
    var parser=new JavaScriptSerializer{MaxJsonLength=4096};
    using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)){
     string line;
     while((line=reader.ReadLine())!=null&&line.Length>0){
      var v=parser.Deserialize<DuelView>(line);
      BeginInvoke(new Action<DuelView>(Apply),v);
     }
    }
   }catch{}
   try{BeginInvoke(new Action(Quit));}catch{}
  }
  public void Run(){
   IntPtr window=Handle;running=true;
   var thread=new Thread(ReadPipe){IsBackground=true};
   thread.Start();tick.Start();Send(new {ready=true});
   try{Application.Run();}finally{ReleaseKeys();tick.Dispose();}
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(view!=null)PaintDuel(e.Graphics,ClientSize,view,failed);
  }
  static void PaintDuel(Graphics g,Size s,DuelView v,string conflicts){
   g.ScaleTransform(s.Width/(float)WidthBase,s.Height/(float)HeightBase);
   g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   var box=new Rectangle(0,0,WidthBase,HeightBase);
   using(var fill=new LinearGradientBrush(box,Color.FromArgb(20,25,48),Color.FromArgb(45,42,76),20f))
   using(var gold=new SolidBrush(Color.FromArgb(255,220,154)))
   using(var mint=new SolidBrush(Color.FromArgb(130,236,215)))
   using(var grey=new SolidBrush(Color.FromArgb(203,206,230)))
   using(var red=new SolidBrush(Color.FromArgb(255,156,143)))
   using(var border=new Pen(Color.FromArgb(174,151,108),1))
   using(var line=new Pen(Color.FromArgb(70,206,207,230),1))
   using(var title=new Font("Georgia",15,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var body=new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var strong=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var count=new Font("Segoe UI",23,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var mid=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap}){
    g.FillRectangle(fill,box);g.DrawRectangle(border,1,1,WidthBase-2,HeightBase-2);
    g.FillPolygon(gold,new[]{new Point(19,9),new Point(25,18),new Point(19,27),new Point(13,18)});
    g.DrawString("TCG Helper",title,gold,32,9);
    g.DrawString("Kolo "+v.round,strong,mint,new RectangleF(218,5,92,25),mid);
    g.DrawLine(line,12,34,304,34);
    string[] labels={"Kostky","V ruce","Balíček"},fields={"dice","hand","deck"},moves={"Výměna","Schopnost","Karta"};
    int[] values={v.dice,v.hand,v.deck};
    for(int i=0;i<3;i++){
     int x=5+i*102;
     if(i>0)g.DrawLine(line,x,44,x,83);
     bool estimated=v.auto&&(v.coach==null||v.coach.seen==null||Array.IndexOf(v.coach.seen,fields[i])<0);
     g.DrawString((estimated?"~":"")+values[i].ToString(),count,i==0?mint:Brushes.White,new RectangleF(x,36,102,31),mid);
     g.DrawString(labels[i],body,grey,new RectangleF(x,66,102,18),mid);
     string move=(v.shortcuts?(i+1)+"  ":"")+moves[i]+"  "+v.costs[i];
     bool ok=v.dice>=v.costs[i]&&(i!=2||v.hand>0);
     g.DrawString(move,body,ok?gold:red,new RectangleF(x,87,102,23),mid);
    }
    g.DrawLine(line,12,112,304,112);
    bool warning=!String.IsNullOrEmpty(v.notice)||conflicts.Length>0;
    string tip=!String.IsNullOrEmpty(v.notice)?v.notice:conflicts.Length>0?"Obsazené zkratky · "+conflicts:
     v.shortcuts?"Ctrl + Shift   ·   N  další kolo    D  dobrat    Z  zpět":"Ruční počítání v Atlasu";
    if(v.auto&&!warning)tip=v.coach==null?"Hledám obraz duelu…":v.coach.label;
    g.DrawString(tip,body,warning?red:(v.auto?mint:grey),new RectangleF(4,113,308,20),mid);
    string detail=v.auto?(v.shortcuts?"Ctrl + Shift   ·   H skrýt   X vypnout   ~ odhad":"Automaticky    ·    ~ odhad"):
     v.shortcuts?"1–3  akce     H  skrýt / ukázat     X  vypnout":"Zkratky jsou vypnuté";
    g.DrawString(detail,body,grey,new RectangleF(4,130,308,19),mid);
   }
  }
  public static int Check(){
   var v=new DuelView{scale=100,round=1,dice=8,hand=5,deck=25,costs=new[]{1,3,2},shortcuts=true};
   for(int i=0;i<4;i++){
    v.corner=i;
    foreach(int scale in new[]{70,100,160}){
     v.scale=scale;
     var bounds=new Rectangle(-1920,70,1920,1080);
     var a=Place(bounds.Location,bounds.Width,bounds.Height,v);
     if(!bounds.Contains(a)||((i&1)==0)!=(a.Left< -960)||((i&2)==0)!=(a.Top<540))return 2;
    }
   }
   v.auto=v.hints=true;v.corner=3;v.scale=100;v.coach=new Coach{target=new[]{8960,8890}};
   var moved=Place(Point.Empty,1920,1080,v);
   if(moved.Bottom>=960||moved.X<960)return 3;
   v.auto=v.hints=false;v.coach=null;
   using(var b=new Bitmap(WidthBase,HeightBase))using(var g=Graphics.FromImage(b))using(var stream=new MemoryStream()){
    PaintDuel(g,b.Size,v,"");b.Save(stream,ImageFormat.Png);
    Send(new {ok=true,preview=Convert.ToBase64String(stream.ToArray())});
   }
   return 0;
  }
 }
}
