/* Adapted from Genshin-Helper (https://github.com/tuanminh26596/Genshin-helper)
 * revision 6957c5df206f7ad00f8d2d6a5ca72913233dc978. See README for the individual modules.
MIT License

Copyright (c) 2026 Genshin-Helper Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
*/
// Optional Atlas desktop companion. No game handles, input synthesis or stored screenshots.
using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

internal sealed partial class AtlasLive:Form {
 [StructLayout(LayoutKind.Sequential)] struct RECT {public int left,top,right,bottom;}
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
 static bool dpiSet;
 static void InitDpi(){
  if(dpiSet)return;
  dpiSet=true;
  try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}catch(EntryPointNotFoundException){}
  SetProcessDPIAware();
 }
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
 static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=540000};
 static Stream output=Console.OpenStandardOutput();
 static void Send(object o){
  try{var data=Encoding.UTF8.GetBytes(json.Serialize(o)+"\n");output.Write(data,0,data.Length);output.Flush();}catch{Application.Exit();}
 }
 internal sealed class Cmd {
  public bool wgc {get;set;}public int hz {get;set;}
  public int[] pieces {get;set;}
  public bool sameRadar {get;set;}public bool samePhoto {get;set;}
  public string kind {get;set;}public string radar {get;set;}public string photo {get;set;}
  public bool discreet {get;set;}public string[] padKeys {get;set;}public bool wheel {get;set;}public int[] dock {get;set;}public bool controller {get;set;}public bool hdr {get;set;}
  public string[] keys {get;set;} public double[] crop {get;set;}
  public string layout {get;set;}public bool autoMap {get;set;}public bool quest {get;set;}public bool loot {get;set;}public string hud {get;set;} public double? turn {get;set;}public int range {get;set;}
  public double[][] route {get;set;} public bool map {get;set;}public int seq {get;set;}public int world {get;set;}
 }
 
 
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder sb,int size);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback,IntPtr data);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
 delegate bool EnumWindowsProc(IntPtr w,IntPtr data);
 [StructLayout(LayoutKind.Sequential)] struct RawDevice { public ushort page,usage;public uint flags;public IntPtr target; }
 [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(RawDevice[] list,uint count,uint size);
 [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr data,uint cmd,IntPtr buf,ref uint size,uint header);
 [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
 NotifyIcon tray; ContextMenuStrip menu; Icon compassIcon;
 string[] padKeys={"mark","next","undo","floor"};
 static Icon MakeIcon(){
  using(var bmp=new Bitmap(32,32)){
   using(var g=Graphics.FromImage(bmp)){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.FillEllipse(Brushes.MidnightBlue,1,1,30,30);
    g.DrawEllipse(Pens.Wheat,3,3,26,26);
    g.FillPolygon(Brushes.Wheat,new Point[]{new Point(16,0),new Point(20,12),new Point(32,16),new Point(20,20),new Point(16,32),new Point(12,20),new Point(0,16),new Point(12,12)});
    g.FillEllipse(Brushes.MidnightBlue,12,12,8,8);
   }
   IntPtr h=bmp.GetHicon();try{using(var i=Icon.FromHandle(h))return (Icon)i.Clone();}finally{DestroyIcon(h);}
  }
 }
 sealed class NightColors:ProfessionalColorTable {
  public override Color MenuItemSelected{get{return Color.FromArgb(69,63,103);}}
  public override Color MenuItemBorder{get{return Color.FromArgb(106,91,144);}}
  public override Color MenuBorder{get{return Color.FromArgb(92,81,120);}}
  public override Color ToolStripDropDownBackground{get{return Color.FromArgb(26,28,54);}}
 }
 void TrayAction(string title,string command){
  var item=menu.Items.Add(title);item.ForeColor=Color.Cornsilk;
  item.Click+=delegate{if(command=="swap")SwitchToAtlas();else Send(new {action=command,map=big});};
 }
 void StartTray(){
  if(tray!=null)return;
  compassIcon=MakeIcon();
  menu=new ContextMenuStrip{ShowImageMargin=false,Padding=new Padding(5),Renderer=new ToolStripProfessionalRenderer(new NightColors())};
  TrayAction("Otevřít Teyvat Atlas","swap");TrayAction("Zobrazit / skrýt radar","radar");TrayAction("Zobrazit / skrýt navigaci","hud");
  TrayAction("Fotografie cíle","photo");TrayAction("Pozastavit / obnovit trasu","pauseRoute");
  TrayAction("Zastavit LIVE","stop");
  tray=new NotifyIcon{Icon=compassIcon,Text="Teyvat Atlas · LIVE",ContextMenuStrip=menu,Visible=true};
  tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)menu.Show(Cursor.Position);};
 }
 bool wheel,adjusting,dragging;int[] original;Point anchor;
 IntPtr atlas=IntPtr.Zero,previousGame=IntPtr.Zero;
 long lastDock; 
 void SwitchToAtlas(){
  IntPtr target=IntPtr.Zero;
  EnumWindows(delegate(IntPtr w,IntPtr data){
   if(!IsWindowVisible(w))return true;
   var sb=new StringBuilder(240);GetWindowText(w,sb,240);
   if(sb.ToString().StartsWith("Mapa · Teyvat Atlas",StringComparison.Ordinal)){target=w;return false;}
   return true;
  },IntPtr.Zero);
  if(target!=IntPtr.Zero){previousGame=game;atlas=target;SetForegroundWindow(target);}
 }
 void ZoomWheel(IntPtr input){
  if(!wheel||big||!active||!Visible||!InGame())return;
  Point m;if(!GetCursorPos(out m)||!RadarBox().Contains(PointToClient(m)))return;
  uint size=128,header=(uint)(8+2*IntPtr.Size);IntPtr buf=Marshal.AllocHGlobal((int)size);
  try{
   uint got=GetRawInputData(input,0x10000003,buf,ref size,header);
   if(got!=0xffffffff&&got>=header+8&&Marshal.ReadInt32(buf)==0&&(Marshal.ReadInt16(buf,(int)header+4)&0x400)!=0)
    Send(new {action=Marshal.ReadInt16(buf,(int)header+6)>0?"enlarge":"reduce"});
  }finally{Marshal.FreeHGlobal(buf);}
 }
 void CompleteDock(bool cancel){
  if(!adjusting)return;
  if(cancel&&original!=null)dock=original;
  dragging=adjusting=false;
  Send(new {dock=dock});Invalidate();
 }
 static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
 void MoveDock(long t){
  if(!adjusting||t-lastDock<36)return;
  lastDock=t;
  if(Down(27)){CompleteDock(true);return;}
  int dx=(Down(39)?1:0)-(Down(37)?1:0),dy=(Down(40)?1:0)-(Down(38)?1:0);
  int dz=(Down(187)||Down(107)?1:0)-(Down(189)||Down(109)?1:0);
  if(Down(1)){
   Point m;if(GetCursorPos(out m)){
    var p=PointToClient(m);var box=RadarBox();
    if(!dragging&&box.Contains(p)){anchor=new Point(p.X-box.X,p.Y-box.Y);dragging=true;}
    if(dragging){dx=(p.X-anchor.X)*100/Math.Max(1,Width-box.Width)-dock[0];dy=(p.Y-anchor.Y)*100/Math.Max(1,Height-box.Height-70)-dock[1];}
   }
  }else dragging=false;
  if(dx==0&&dy==0&&dz==0)return;
  dock[0]=Math.Min(100,Math.Max(0,dock[0]+dx));dock[1]=Math.Min(100,Math.Max(0,dock[1]+dy));dock[2]=Math.Min(60,Math.Max(18,dock[2]+dz));Invalidate();
 }
 readonly Dictionary<int,string> alternate221=new Dictionary<int,string>();
 void RegisterBinding(int i,List<string> bad){
  string[] p=keys[i].Split('+');if(p.Length!=2)return;
  uint mods=p[0]=="Ctrl"?2u:p[0]=="Shift"?4u:1u;
  int fn;uint code;
  if(p[1].Length==1)code=(uint)p[1][0];
  else if(p[1].StartsWith("F")&&int.TryParse(p[1].Substring(1),out fn)&&fn>=1&&fn<=12)code=(uint)(111+fn);
  else return;
  if(RegisterHotKey(Handle,310+i,mods|0x4000,code))return;
  // Only for the lifetime of this focus session. Never overwrite another app's binding.
  if(RegisterHotKey(Handle,310+i,0x4006,code))alternate221[i]="Ctrl+Shift+"+p[1];
  else if(bad!=null)bad.Add(keys[i]);
 }

 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("winmm.dll")] static extern uint joyGetPosEx(uint id,ref Joy state);
 [StructLayout(LayoutKind.Sequential)] struct Joy { public uint Size,Flags,X,Y,Z,R,U,V,Buttons,Button,Pov,Reserved1,Reserved2; }
 [StructLayout(LayoutKind.Sequential)] struct Pad {public uint packet;public ushort buttons;public byte lt,rt;public short lx,ly,rx,ry;}
 [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint id,out Pad state);
 readonly System.Windows.Forms.Timer motion=new System.Windows.Forms.Timer{Interval=16};
 int[] dock={98,96,33};bool hdr,controller,clicked;long lastPad,lastClick;int chord;
 double rendered,initialTurn;long motionAt;Bitmap previous;
 static int ReadPad(){
  try{
   for(uint n=0;n<4;n++){
    Pad pad;
    if(XInputGetState(n,out pad)==0&&(pad.buttons&128)!=0){
     if((pad.buttons&4)!=0)return 5;if((pad.buttons&8)!=0)return 6;
     if((pad.buttons&512)!=0)return 7;if((pad.buttons&64)!=0)return 8;
     if((pad.buttons&32)!=0)return 9;
     if((pad.buttons&4096)!=0)return 1;if((pad.buttons&8192)!=0)return 2;
     if((pad.buttons&16384)!=0)return 3;if((pad.buttons&32768)!=0)return 4;
    }
   }
  }catch(DllNotFoundException){}
  // Windows legacy HID (DualSense / DualShock in USB mode).
  for(uint n=0;n<8;n++){
   Joy j=new Joy{Size=52,Flags=128};
   if(joyGetPosEx(n,ref j)!=0||(j.Buttons&2048)==0)continue;
   if((j.Buttons&1024)!=0)return 8;if((j.Buttons&256)!=0)return 9;if((j.Buttons&32)!=0)return 7;
   if((j.Buttons&2)!=0)return 1;if((j.Buttons&4)!=0)return 2;
   if((j.Buttons&1)!=0)return 3;if((j.Buttons&8)!=0)return 4;
  }
  return 0;
 }
 static void Contrast(byte[] pix){
  int[] count=new int[256];foreach(byte b in pix)count[b]++;
  int low=0,hi=255,n=0;
  while(low<255&&(n+=count[low])<pix.Length/50)low++;
  n=0;while(hi>0&&(n+=count[hi])<pix.Length/50)hi--;
  if(hi-low<24)return;
  for(int i=0;i<pix.Length;i++)pix[i]=(byte)Math.Max(0,Math.Min(255,(pix[i]-low)*235/(hi-low)+10));
 }
 void Animate(object o,EventArgs e){
  long t=clock.ElapsedMilliseconds;
  if(!active||!InGame()){chord=0;clicked=false;return;}
  MoveDock(t);
  if(controller&&t-lastPad>=45){
   lastPad=t;int p=ReadPad();
   if(p!=0&&chord==0&&!big){
    if(p==9)SwitchToAtlas();
    else if(p<=4)Send(new {action=padKeys[p-1]});
    else Send(new {action=new[]{"backSection","nextSection","next","release"}[p-5]});
   }
   chord=p;
  }
  if(big){
   bool down=(GetAsyncKeyState(1)&0x8000)!=0;
   if(down&&!clicked&&t-lastClick>200){
    Point m;var a=Area(Bounds,crop,true,layout);
    if(GetCursorPos(out m)&&a.Contains(m)){
     double dx=2.0*(m.X-a.Left)/a.Width-1,dy=2.0*(m.Y-a.Top)/a.Height-1;
     Send(new {mapClick=true,dx=dx,dy=dy});lastClick=t;
    }
   }
   clicked=down;return;
  }
  if(!Visible)return;
  var dt=t-motionAt;
  if(dt>195)return;
  double u=Math.Min(1,dt/Math.Max(16.0,frameMs*1.05));
  if(turn.HasValue){
   rendered=initialTurn+(((turn.Value-initialTurn)%360+540)%360-180)*u*(2-u);
   if(layers[2]!=null&&layers[2].Visible)layers[2].Invalidate();
   Invalidate(new Rectangle(Width/2-110,(int)(Height*.18)-36,220,108));
  }
  if(previous!=null&&radar!=null){
   Invalidate(RadarBox());
   if(u>=1){previous.Dispose();previous=null;}
  }
 }
 Rectangle RadarBox(){
  int size=Math.Max(132,Math.Min(700,Math.Min(Height-82,Height*Math.Min(60,Math.Max(18,dock[2]))/100)));
  int x=(Width-size)*dock[0]/100,y=Math.Max(0,Height-size-70)*dock[1]/100;
  return new Rectangle(x,y,size,size);
 }
 void PaintRadar(Graphics g,Rectangle dest){
  double dt=clock.ElapsedMilliseconds-motionAt;
  if(previous==null||dt>=Math.Max(16,frameMs)){g.DrawImage(radar,dest);return;}
  g.DrawImage(previous,dest);
  using(var attr=new ImageAttributes()){
   var m=new ColorMatrix();m.Matrix33=Math.Min(1f,(float)dt/Math.Max(16,frameMs));
   attr.SetColorMatrix(m);
   g.DrawImage(radar,dest,0,0,radar.Width,radar.Height,GraphicsUnit.Pixel,attr);
  }
 }

 Bitmap radar,photo;double[][] route;
 string layout="custom";bool automatic;double? turn;int distance;
 readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer{Interval=120};
 Native16 directionOnly;
 long priorStamp=-1000, retryDirection;
 double lastCone=-1;
 Native16 graphics; long retryGraphics;int emptyFrames,frameMs=16;bool wantedGraphics;string source16="";
 [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
 [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
 bool preciseClock;
 void TrackingClock(bool on){
  if(on&&!preciseClock&&frameMs<=33)preciseClock=timeBeginPeriod(1)==0;
  if(!on&&preciseClock){timeEndPeriod(1);preciseClock=false;}
 }
 void Report16(string backend){
  if(source16==backend)return;source16=backend;Send(new {backend=backend});
 }
 bool Screen16(Bitmap src,Rectangle rect,Rectangle a,long now){
  if(wantedGraphics&&now>=retryGraphics){
   try{
    if(graphics==null)graphics=new Native16(false);
    int status=graphics.Read(game,rect,a,src);
    if(status>0&&Empty22(src))status=0;
    if(status>0){emptyFrames=0;Report16(status==2?"WGC HDR":"WGC");return true;}
    if(status==0&&++emptyFrames<7)return false;
    graphics.Reset();retryGraphics=now+(status==-2?1200:10000);
   }catch{if(graphics!=null)graphics.Dispose();graphics=null;retryGraphics=now+30000;}
   emptyFrames=0;
  }
  if(!InGame())return false;
  using(var g=Graphics.FromImage(src))g.CopyFromScreen(a.Location,Point.Empty,a.Size,CopyPixelOperation.SourceCopy);
  Report16("GDI");return true;
 }
 readonly Stopwatch clock=Stopwatch.StartNew();
 int motionSeq=-2,motionWidth,viewWorld=2;
 double scaleHint;long scaleStamp=-1000;
 // A Windows Forms timer alone loses a whole period whenever an ACK arrives
 // just after its tick. Wake once at the absolute deadline, after the ACK.
 // Keep pulse as a low-frequency watchdog. No work queues up behind the matcher.
 System.Threading.Timer nextCapture;
 double nextDue;
 void ScheduleCapture(){
  if(!active||frameMs>33||IsDisposed||Disposing)return;
  if(nextCapture==null)nextCapture=new System.Threading.Timer(delegate(object state){
   try{BeginInvoke((Action)delegate{if(active&&!waiting&&!Disposing&&!IsDisposed)Tick(null,EventArgs.Empty);});}
   catch(InvalidOperationException){}
  },null,System.Threading.Timeout.Infinite,System.Threading.Timeout.Infinite);
  int due=(int)Math.Ceiling(nextDue-clock.Elapsed.TotalMilliseconds);
  nextCapture.Change(Math.Max(1,Math.Min(120,due)),System.Threading.Timeout.Infinite);
 }
 long lastInput,lastDraw,lastShot;int seq;bool waiting=false,big=false,active=false,alarm=false;
 string[] keys;double[] crop;IntPtr game=IntPtr.Zero;
 static readonly string[] actions={"mark","undo","radar","photo","map","next","stop","floor","detour","backSection","nextSection","pauseRoute","focus","enlarge","reduce","lockFloor","release","leave","hud","swap","diagnosis","guideNext","layoutEdit"};
 bool demo,booting;
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
 AtlasLive(){
  Text="Atlas LIVE";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  BackColor=Color.Magenta;TransparencyKey=Color.Magenta;DoubleBuffered=true;TopMost=true;
  Bounds=new Rectangle(-5000,-5000,2,2);
  Shown+=delegate{if(demo)return;Hide();pulse.Tick+=Tick;pulse.Start();motion.Tick+=Animate;motion.Start();
   var reader=new Thread(Read){IsBackground=true};reader.Start();Send(new {ready=true,mode="radar13"});};
  FormClosing+=delegate{if(nextCapture!=null){nextCapture.Dispose();nextCapture=null;}TrackingClock(false);if(graphics!=null)graphics.Dispose();if(directionOnly!=null)directionOnly.Dispose();Unbind();pulse.Stop();motion.Stop();if(radar!=null)radar.Dispose();if(previous!=null)previous.Dispose();if(photo!=null)photo.Dispose();
   if(tray!=null){tray.Visible=false;tray.Dispose();}if(menu!=null)menu.Dispose();if(compassIcon!=null)compassIcon.Dispose();};
 }
 void Read(){
  try{var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
   for(string s;(s=input.ReadLine())!=null;){
    if(s.Length>530000)break;
    var line=s;BeginInvoke(new Action(delegate{try{Receive(json.Deserialize<Cmd>(line));}catch{Close();}}));
   }
  }catch{}
  try{BeginInvoke(new Action(Close));}catch{}
 }
 static Bitmap Decode(string data){
  if(String.IsNullOrEmpty(data)||data.Length>280000)return null;
  using(var stream=new MemoryStream(Convert.FromBase64String(data)))
  using(var im=Image.FromStream(stream,true,true)){
   if(im.Width>800||im.Height>800)return null;return new Bitmap(im);
  }
 }
 void Receive(Cmd c){
  lastInput=clock.ElapsedMilliseconds;
  if(c.kind=="stop"){Close();return;}
  if(c.kind=="start"){
   if(c.keys==null||(c.keys.Length!=actions.Length&&c.keys.Length!=7)||c.crop==null||c.crop.Length!=3){Close();return;}
   controller=c.controller;hdr=c.hdr;wantedGraphics=c.wgc;frameMs=c.hz==30?33:c.hz==60?16:140;
   if(c.padKeys!=null&&c.padKeys.Length==4)padKeys=c.padKeys;
   discreet14=c.discreet;if(c.discreet&&!SetWindowDisplayAffinity(Handle,17))Send(new {captureFailed=true});
   try{StartTray();}catch{Send(new {trayFailed=true});}
   if(c.wheel)wheel=RegisterRawInputDevices(new RawDevice[]{new RawDevice{page=1,usage=2,flags=0x100,target=Handle}},1,(uint)Marshal.SizeOf(typeof(RawDevice)));keys=c.keys;crop=c.crop;layout=c.layout;automatic=c.autoMap;loot=c.loot;quest22=c.quest;return;
  }
  if(c.kind=="draw"&&c.map==big&&active&&c.seq==seq){
   waiting=false;booting=false;lastDraw=lastInput;
   if(c.world>0&&c.world!=viewWorld){motionSeq=-2;viewWorld=c.world;scaleStamp=-1000;}
   pieces=c.pieces!=null&&c.pieces.Length==16?c.pieces:null;
   if(!adjusting&&c.dock!=null&&c.dock.Length==3)dock=c.dock;
   if(previous!=null){previous.Dispose();previous=null;}
   if(!c.sameRadar){
    previous=radar;radar=Decode(c.radar);
    if(radar==null&&previous!=null){previous.Dispose();previous=null;}
   }
   initialTurn=turn.HasValue?rendered:(c.turn??0);motionAt=clock.ElapsedMilliseconds;
   if(!c.samePhoto){if(photo!=null)photo.Dispose();photo=Decode(c.photo);}
   route=c.route;hud=c.hud;turn=c.turn;distance=c.range;ShowFrame();ScheduleCapture();
  }
 }
 bool HasContent(){return big?(route!=null&&route.Length>0)||!String.IsNullOrEmpty(hud):radar!=null||photo!=null||turn.HasValue||!String.IsNullOrWhiteSpace(hud);}
 long reassert22;bool blocked27;
 bool Raise27(IntPtr window){
  return SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x0013)&&IsWindowVisible(window)&&CardPanel.AheadOf(window,game);
 }
 void ShowFrame(){
  if(!active||!InGame()||!HasContent()){Hide();return;}
  bool opening=!Visible;
  if(opening){Show();reassert22=0;}
  DrawLayers();
  if(clock.ElapsedMilliseconds>=reassert22){
   reassert22=clock.ElapsedMilliseconds+1100;
   bool above=Raise27(Handle);
   foreach(var panel in layers)if(panel!=null&&panel.Visible)above=Raise27(panel.Handle)&&above;
   if(!above){if(!blocked27||opening)Send(new {overlayBlocked=true});reassert22=clock.ElapsedMilliseconds+350;}
   else if(blocked27||opening)Send(new {overlay=true});
   blocked27=!above;
  }
  Invalidate();
 }
 void Unbind(){for(int i=0;i<actions.Length;i++)UnregisterHotKey(Handle,310+i);}
 void Bind(){
  var bad=new List<string>();
  alternate221.Clear();
  for(int i=0;i<keys.Length;i++)RegisterBinding(i,bad);
  var activeKeys=(string[])keys.Clone();
  foreach(var entry in alternate221)activeKeys[entry.Key]=entry.Value;
  Send(new {conflict=bad,activeKeys=activeKeys});
 }
 bool InGame(){return game!=IntPtr.Zero&&game==GetForegroundWindow();}
 protected override void WndProc(ref Message m){
  if(m.Msg==0xff)ZoomWheel(m.LParam);
  if(m.Msg==0x312&&m.WParam.ToInt32()==329&&atlas!=IntPtr.Zero&&atlas==GetForegroundWindow()&&GameWindow(previousGame)){SetForegroundWindow(previousGame);return;}
  if(m.Msg==0x312&&active&&InGame()){
   int i=m.WParam.ToInt32()-310;
   if(i>=0&&i<actions.Length){
    if(actions[i]=="swap"){SwitchToAtlas();return;}
    if(actions[i]=="layoutEdit"){if(adjusting)CompleteDock(false);else if(!big){original=(int[])dock.Clone();adjusting=true;Invalidate();}return;}
    if(actions[i]=="map"){manualMap=true;positives=negatives=0;SetMap(!big);return;}
    Send(new {action=actions[i],map=big});if(actions[i]=="stop")Close();
   }
   return;
  }
  base.WndProc(ref m);
 }
 static bool GameWindow(IntPtr w){
  if(w==IntPtr.Zero)return false;
  try{uint id;GetWindowThreadProcessId(w,out id);
   using(var p=Process.GetProcessById((int)id)){
    return String.Equals(p.ProcessName,"GenshinImpact",StringComparison.OrdinalIgnoreCase)||String.Equals(p.ProcessName,"YuanShen",StringComparison.OrdinalIgnoreCase);
   }
  }catch{return false;}
 }
 // Genshin-Helper gh-core/ui_layout.rs, CanvasScaler Expand including ultrawide safe area.
 static double Inset(Rectangle b,double scale){
  return Math.Round(Math.Min(72,Math.Max(0,b.Width/scale-1920)*72/640));
 }
 static Rectangle Area(Rectangle b,double[] c,bool map,string layout="custom"){
  if(!map&&(layout=="desktop"||layout=="gamepad")){
   bool gamepad=layout=="gamepad";
   double scale=Math.Min(b.Width/1920.0,b.Height/1080.0);
   int side=(int)Math.Round((gamepad?182:218)*scale);
   return new Rectangle(b.Left+(int)Math.Round(((gamepad?117:59)+Inset(b,scale))*scale),
    b.Top+(int)Math.Round((gamepad?45:15)*scale),side,side);
  }
  int size=(int)Math.Round(b.Height*(map?.52:c[2]/1000.0));
  int x=b.Left+(map?b.Width/2:(int)Math.Round(b.Height*c[0]/1000.0)),y=b.Top+(map?b.Height/2:(int)Math.Round(b.Height*c[1]/1000.0));
  return new Rectangle(x-size/2,y-size/2,size,size);
 }
 // Genshin-Helper zoom_slider.rs / map_state.rs. The slider template stays in this executable.
 // Match only the small left-side control. Do not send images of this region to the renderer.
 const string Thumb="iVBORw0KGgoAAAANSUhEUgAAAB8AAAAfCAIAAACQzIFuAAAF00lEQVRIDZXBb0zc9R0H8Pfn8/3d8cfj4Lijdxx3iFCLPbr+eQBsqVmc2Z9qYkx8YIyxuhkSnrWm8MAHbokmF6hrF4yDumFm23EmfWDtA6eJi27G1j1ZaYBqAWst9w8Oeoyjf7iD+30/uyOpgd4Po68Xhf8cASAiWpt6nYjOpFP+aorFEpPXkm0PbX/i1z8PtTaXl9mx7s5KdnRi6oN/fh6Nz2kz39rkCwQbkstU4/ZyETErVoqIKTwYgUBEtDb1OhGdSaf81ZRMzELZnzjwSFtrS5ndhg1WsrnRiclzH/47lpxrvd8bCDYkl6nG7WUmLlKsFBFTeDACQES0aep1IjqTTgVqWDHt3b1r547mMrsNJVayudHxybP/+MRRrgIBf3KZatxeZuIixUoRMYUHIwBERJumXgfo5cWFfds9rdub7g802O02bGElm7s0MXnx0lhlZWVimVweHyBcpFgpKggPRgCIiDZNvQ4Qp938ZedOn9djMwx8r2xu9eo3169cvTaZuONyewXCzIoVK0UF4cEIABHRpqm1hojP7di3w9fUUGcohc26egbePv4SNltdW4sn5z48/xXsDhEwk2LFSlFBeDACQES0aULEW+voaAv665yGUtgsmph/5ejpU2/0EuEe+Xx+eib136nZzO2cImZWrBQVhAcjBGgRiPZUV3buamzwOJVilHg5/E4yld7fHuo++DhKrOXNWGrp/Nj1O9k1YsVKAaDw4AiBBPA4yzvbgv46p2KGlecPHQPATCcHemAlb+ro3P8ujM+s5ExWSgAKD44o4trqis5QoN5TpZhRQgQffzYaOfsp1r3a+9wDjT5YMU0dTS2dH4/m1rQA1DcU8dTc99O2oLfWoZhgRUReOHwcdzHTyYEebMHUOpbKnJ+IreTy9Nbf33t4d5O31sFMsCKC3teGF9IZbLAn1Hyk+ykiWNJaEjeWPx+L0uXxi95aBxPBigj+8MfTM/F5lHj04T2/ffpX2IIWSSws0434FBHBitby4pE/aS3Ygt1mDB87TESwIiKUTkxjAxEUzMRTA8PnFpdu4gdobQl0H3zM7aomwj0onZjGXSLoe/PM5NUYfjxm2t/e1vXsASJ8h9KJadwlgr43z0xejeHHY6b97W1dzx4gwnconZjGBiIomImnBobPLS7dxA/Q2hLoPviY21VNhHvQjfgUEcFK3jS7ega0FmzBbjP+8vohpRhWRIS+unyxrsbBRLAigt+/fiqaWECJR372k9898xsiWNJaZtO36G9n3u8MNW5zOZgIVkTQ+9rwQjqDDfaEmo90P0UES1pLfGH5wniMjv31XZezomNn0FdbxUywIiIvHD6Ou5jp5EAPtmBqHZvPXJiI5VZNOvrWuwS4qso724I+d5ViRgkRfPzZaOTsp1j3au9zDzT6YMU0dWx+6cJYNJfXIKL+ExERANrtrOgINfrrnIoZVp4/dAwAM50c6IGVvKnjqaUvJmZuZ9eIFTNT31AEkAKI9lTf19HW6Pc4lWKUeDn8TjKV3t8e6j74OEqs5c1Yauk/E9dvrawSKVaKmalvaASAiJAWDV1X42gPBf11TkMpbBZNzL9y9PSpN3qJcI98Pv/1TOri9OzNOzkiZlbKMKigb2gEBQIRXQCRbbWOfQ/6Gv0eQyls1tUz8Pbxl7DZ6tpaIpn66IsvyeYQgIuUMgwq6B8aAUgg2jS11iICiMPIP9qx0+f12AwD3yubW/3m25krX1+bStyucW8jIi5QShkGFfQPRUAQEW2aWmsp0pnFhb3N7h0tTY3BhjK7DVtYyeZGx69cGrtcUVk+u0wuj5eIWDGzUoZBBf0nIiCIiDZNrbUUaJ1ZnK+vIoLs3b0r1NpSZrehRDabG52YfO+DT6oqjECgfu4mu+q8RMRFShkGFfSfiIAgIto0tdZSpJfS8/VViMWTbJQ9eeAXDz3YVGa3Y4NsNjd6eercR/+KxWd3NNUHg/65W+zyeImIi5QyDCL6P7nH1HXZLNUIAAAAAElFTkSuQmCC";
 static Bitmap Pattern(int n){
  using(var input=new MemoryStream(Convert.FromBase64String(Thumb)))
  using(var img=Image.FromStream(input)){return new Bitmap(img,n,n);}
 }
 sealed class ZoomProbe {
  readonly int n,w;
  readonly int[] offsets,values;
  readonly double sum,squares;
  public ZoomProbe(int size,int width){
   n=size;w=width;var delta=new List<int>();var samples=new List<int>();
   using(var thumb=Pattern(n)){
    double h=(n-1)*.5;
    for(int y=0;y<n;y+=Math.Max(1,n/14))for(int x=0;x<n;x+=Math.Max(1,n/14)){
     if(Math.Abs(x-h)+Math.Abs(y-h)>h)continue;
     var p=thumb.GetPixel(x,y);int v=(p.R*3+p.G*6+p.B)/10;
     delta.Add(x+y*w);samples.Add(v);sum+=v;squares+=v*v;
    }
   }
   offsets=delta.ToArray();values=samples.ToArray();
  }
  public bool Matches(Bitmap src){
   if(src.Width!=w||src.Height<n)return false;
   int count=w*src.Height;
   byte[] luma=new byte[count],line=new byte[w*4];
   var data=src.LockBits(new Rectangle(0,0,w,src.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{for(int j=0;j<src.Height;j++){
    Marshal.Copy(IntPtr.Add(data.Scan0,j*data.Stride),line,0,line.Length);
    for(int i=0;i<w;i++){int k=4*i;luma[j*w+i]=(byte)((line[k]+6*line[k+1]+3*line[k+2])/10);}
   }}finally{src.UnlockBits(data);}
   int len=offsets.Length;
   double vtpl=squares-sum*sum/len;
   for(int y=0;y<=src.Height-n;y++)for(int x=0;x<=w-n;x++){
    int j=y*w+x,total=0,sq=0,dot=0;
    for(int i=0;i<len;i++){int t=luma[j+offsets[i]];total+=t;sq+=t*t;dot+=values[i]*t;}
    double variance=sq-total*(double)total/len;
    if(variance<20*len||dot<.975*Math.Sqrt(squares*sq))continue;
    if(dot-sum*total/len>=.65*Math.Sqrt(vtpl*variance))return true;
   }
   return false;
  }
 }
 ZoomProbe probe;int lastW,lastN,positives,negatives;
 long probeAt;bool manualMap;
 void SetMap(bool on){
  big=on;waiting=false;seq++;nextDue=0;Hide();Send(new {action="map",map=big});ScheduleCapture();
 }
 bool ProbePixels22(Rectangle rect,Rectangle area,Bitmap b){
  if(!InGame()||!rect.Contains(area))return false;
  if(wantedGraphics&&graphics!=null&&clock.ElapsedMilliseconds>=retryGraphics){
   try{if(graphics.Read(game,rect,area,b)>0&&!Empty22(b))return InGame();}catch{}
  }
  if(!InGame()||!SystemInformation.VirtualScreen.Contains(area))return false;
  using(var g=Graphics.FromImage(b))g.CopyFromScreen(area.Location,Point.Empty,b.Size);
  return InGame()&&!Empty22(b);
 }
 void ProbeMap(Rectangle rect,long now){
  if((!automatic&&!big)||now<probeAt)return;
  probeAt=now+(big?115:190);
  double s=Math.Min(rect.Width/2560.0,rect.Height/1440.0);
  int n=Math.Max(15,(int)Math.Round(s*31));
  int width=(int)Math.Ceiling(141*s),height=(int)Math.Ceiling(286*s);
  if(width<n||height<n||width>600||height>1300)return;
  int left=rect.X+(int)Math.Round(s*24+Inset(rect,s*4/3)*s*4/3);
  int top=rect.Y+(rect.Height-height)/2;
  if(probe==null||lastW!=width||lastN!=n){probe=new ZoomProbe(n,width);lastW=width;lastN=n;}
  bool hit;
  using(var b=new Bitmap(width,height)){
   if(!InGame())return;
   if(!ProbePixels22(rect,new Rectangle(left,top,width,height),b))return;
   if(!InGame())return;
   if(big){
    try{
     if(graphics==null&&directionOnly==null)directionOnly=new Native16(true);
     scaleHint=(graphics??directionOnly).ReadSlider(b,rect,left,top,viewWorld);scaleStamp=now;
    }catch{scaleHint=0;}
   }
   if(!automatic)return;
   hit=big&&scaleHint>0||probe.Matches(b);
  }
  positives=hit?Math.Min(2,positives+1):0;negatives=hit?0:Math.Min(3,negatives+1);
  if(manualMap){if(big?positives>=2:negatives>=3)manualMap=false;return;}
  if(!big&&positives>=2)SetMap(true);else if(big&&negatives>=3)SetMap(false);
 }
 // Polar white-veil detector adapted from gh-cv/heading360.rs. Sample the full
 // resolution crop before downscaling. Only an angle is added to the outgoing frame.
 sealed class CameraCone {
  const int Bins=512, Rays=76, Mask=Bins-1;
  readonly byte[] pixels;
  readonly int[] index=new int[Bins*Rays];
  readonly double[] weights=new double[Rays],enter=new double[Bins],exit=new double[Bins],edges=new double[Bins],peaks=new double[Bins];
  readonly double total;
  public readonly int Size;
  public CameraCone(int side){
   Size=side;pixels=new byte[side*side*4];
   for(int r=0;r<Rays;r++){
    double t=r/(Rays-1.0);
    weights[r]=t<=.65?1.60-1.05*t/.65:.55-.43*(t-.65)/.35;
    total+=weights[r];
   }
   for(int i=0;i<Bins;i++){
    double a=i*(Math.PI*2/Bins),dx=Math.Sin(a),dy=-Math.Cos(a);
    for(int r=0;r<Rays;r++){
     double rho=(r+26)*side/256.0;
     int x=(int)(side*.5+dx*rho),y=(int)(side*.5+dy*rho);
     index[i*Rays+r]=(y*side+x)*4;
    }
   }
  }
  bool IsVeil(int from,int to){
   double min=1,max=0,sum=0;
   for(int k=0;k<3;k++){
    int channel=pixels[from+k],d=pixels[to+k]-channel;
    if(d<3)return false;
    double a=(double)d/Math.Max(28,255-channel);
    min=Math.Min(min,a);max=Math.Max(max,a);sum+=a;
   }
   return min>=.045&&sum>=.225&&sum<=1.26&&max-min<=.055;
  }
  void EdgePass(int shift,double[] result){
   for(int i=0;i<Bins;i++){
    int a=i*Rays,b=((i+shift)&Mask)*Rays;
    double score=0;int run=0;
    for(int r=0;r<Rays;r++){
     if(!IsVeil(index[a+r],index[b+r])){run=0;continue;}
     run++;if(run==2)score+=weights[r-1];if(run>=2)score+=weights[r];
    }
    edges[i]=score/total;
   }
   for(int i=0;i<Bins;i++)result[i]=(edges[(i-2)&Mask]+edges[(i-1)&Mask]+edges[i]+edges[(i+1)&Mask]+edges[(i+2)&Mask])*.2;
  }
  struct Band {
   public double brightness,saturation;int count;
   public void Add(double v,double s){brightness+=v;saturation+=s;count++;}
   public double V{get{return brightness/count;}}
   public double S{get{return saturation/count;}}
  }
  bool Wedge(int peak,double snr){
   Band inside=new Band(),outside=new Band(),inner=new Band(),outer=new Band();
   for(int d=-112;d<=112;d++){
    int a=((peak+d)&Mask)*Rays,j=Math.Abs(d);
    for(int r=0;r<50;r++){
     int p=index[a+r];
     int hi=Math.Max(pixels[p],Math.Max(pixels[p+1],pixels[p+2]));
     int lo=Math.Min(pixels[p],Math.Min(pixels[p+1],pixels[p+2]));
     double v=hi/255.0,s=hi==0?0:(double)(hi-lo)/hi;
     if(j<=56)inside.Add(v,s);else if(j>=72)outside.Add(v,s);
     if(j>=48&&j<=62)inner.Add(v,s);else if(j>=70&&j<=84)outer.Add(v,s);
    }
   }
   double dv=inside.V-outside.V,ds=outside.S-inside.S;
   return dv>.005||(ds>.015&&dv>=-.03)||(ds>.08&&dv>=-.07)||
    (inner.V>outer.V+.015&&outer.S>=inner.S-.01&&dv>=-.08)||
    (snr>=12&&peaks[peak]>=.22&&(dv>=-.08||snr>=15));
  }
  public double? Read(Bitmap b){
   var src=b.LockBits(new Rectangle(0,0,Size,Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    if(src.Stride!=Size*4)return null;
    Marshal.Copy(src.Scan0,pixels,0,pixels.Length);
   }finally{b.UnlockBits(src);}
   try{
    EdgePass(5,enter);EdgePass(-5,exit);
    int peak=0;
    for(int i=0;i<Bins;i++){
     double best=0;
     for(int half=60;half<=72;half+=3)best=Math.Max(best,enter[(i-half)&Mask]*exit[(i+half)&Mask]);
     peaks[i]=Math.Sqrt(best);
     if(peaks[i]>peaks[peak])peak=i;
    }
    double pk=peaks[peak];if(pk<.065)return null;
    double bg=0,other=0;
    for(int i=29;i<Bins-28;i++){double v=peaks[(peak+i)&Mask];bg+=v;other=Math.Max(other,v);}
    double snr=pk/(bg/(Bins-57)+.0001);
    if(snr<3.2||other>pk*.90||!Wedge(peak,snr))return null;
    double left=peaks[(peak-1)&Mask],right=peaks[(peak+1)&Mask],den=2*pk-left-right;
    double fine=den>1e-8?.5*(right-left)/den:0;
    return (360+(peak+fine)*360.0/Bins)%360;
   }finally{Array.Clear(pixels,0,pixels.Length);}
  }
 }
 CameraCone camera;
 static byte[] Gray(Bitmap bmp,byte[] features=null,byte[] bgr=null){
  var pixels=new byte[112*112];var data=bmp.LockBits(new Rectangle(0,0,112,112),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{
   var line=new byte[448];
   for(int y=0;y<112;y++){Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),line,0,line.Length);
    for(int x=0;x<112;x++){int i=x*4,k=y*112+x,r=line[i+2],g=line[i+1],b=line[i];
     pixels[k]=(byte)((b+g*6+r*3)/10);
     if(bgr!=null){bgr[k*3]=(byte)b;bgr[k*3+1]=(byte)g;bgr[k*3+2]=(byte)r;}
     if(features!=null){
      // gh-cv/minimap_clean.rs. Mask for Atlas. The 112 px crop goes only to the local matcher.
      int hi=Math.Max(b,Math.Max(g,r)),lo=Math.Min(b,Math.Min(g,r));
      if((hi>=210&&hi-lo<=38)||(b>=175&&g>=175&&r<=125&&Math.Max(b,g)-r>=75))features[k]|=1;
      if(lo>217&&hi-lo<32)features[k]|=4;
      if(g>185&&b>195&&r<135&&b-r>=85&&g-r>=75)features[k]|=8;
      if(b>=140&&b<=220&&g>=150&&g<=225&&r>=40&&r<=120&&b-r>=40&&g-r>=50)features[k]|=2;
     }
    }
   }
  }finally{bmp.UnlockBits(data);}
  return pixels;
 }
 bool loot,quest22;long lastQuest22;string hud;
 volatile bool reading;
 long nextRead;
 void CheckLoot(Rectangle rect,long now){
  if((!loot&&!quest22)||big||reading||now<nextRead||!InGame())return;
  bool questFrame=quest22&&(!loot||now-lastQuest22>1150);
  if(questFrame)lastQuest22=now;
  nextRead=now+(quest22&&loot?610:800);
  int width=(int)Math.Min(rect.Width*.34,rect.Height*.54),height=(int)(rect.Height*.39);
  if(questFrame){width=Math.Min(2400,(int)(rect.Width*.78));height=Math.Min(1700,(int)(rect.Height*.44));}
  if(width>2400||height>2100)return;
  var area=new Bitmap(width,height);
  try{
   var region=new Rectangle(rect.Left,rect.Top+(int)(rect.Height*(questFrame?.06:.30)),width,height);
   if(!ProbePixels22(rect,region,area)){area.Dispose();return;}
   if(!InGame()){area.Dispose();return;}
  }catch{area.Dispose();loot=quest22=false;Send(new {ocrFailed=true});return;}
  reading=true;int anchor=seq;
  ThreadPool.QueueUserWorkItem(delegate{
   string result=null;
   try{using(area)result=Recognize(area);}
   catch{}finally{reading=false;}
   try{BeginInvoke(new Action(delegate{
    if(!InGame()||!active||big||seq<anchor||seq-anchor>(questFrame?100:24))return;
    if(questFrame){if(result==null){quest22=false;Send(new {ocrFailed=true});}else if(result.Length<=3500)Send(new {questText=result});return;}
    if(result==null){loot=false;Send(new {ocrFailed=true});}
    else Send(new {pickup=result.Length<2500?result:"",anchor=anchor});
   }));}catch{}
  });
 }
 // Circle detection on a small left corner, independent of pixel density.
 // The centre marker is saturated cyan, including on the HDR capture path.
 // Require a compact glyph, not a piece of blue sky, sea, or a Wish tab.
 static bool Player221(Bitmap b,int x,int y,int diameter){
  int r=Math.Max(4,(int)Math.Round(diameter*.071));
  if(x-r<0||y-r<0||x+r>=b.Width||y+r>=b.Height)return false;
  int fill=0,core=0,border=0;
  for(int j=-r;j<=r;j++)for(int i=-r;i<=r;i++){
   var c=b.GetPixel(x+i,y+j);
   if(c.G<130||c.B<145||c.G-c.R<61||c.B-c.R<72||Math.Abs(c.G-c.B)>74)continue;
   fill++;
   if(Math.Abs(i)<=r/3&&Math.Abs(j)<=r/3)core++;
   if(Math.Abs(i)==r||Math.Abs(j)==r)border++;
  }
  return core>=r*r*.10&&fill>=r*r*.38&&fill<r*r*2.9&&border<r*3;
 }
 static Rectangle LocateCircle(Bitmap thumb){
  int w=thumb.Width,h=thumb.Height;
  var pixels=new int[w*h];
  var data=thumb.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{
   var row=new byte[w*4];
   for(int y=0;y<h;y++){
    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
    for(int x=0;x<w;x++){int i=x*4;pixels[y*w+x]=(row[i+2]*3+row[i+1]*6+row[i])/10;}
   }
  }finally{thumb.UnlockBits(data);}
  var offsets=new int[32,3];int best=0;Rectangle winner=Rectangle.Empty;
  for(int r=36;r<=63;r++){
   for(int k=0;k<32;k++){
    double a=k*Math.PI/16;
    for(int q=0;q<3;q++){int radius=r+(q-1)*2;offsets[k,q]=(int)Math.Round(radius*Math.Cos(a))+w*(int)Math.Round(radius*Math.Sin(a));}
   }
   for(int y=Math.Max(43,r+3);y<Math.Min(h-r-3,93);y+=2)
   for(int x=Math.Max(60,r+3);x<Math.Min(w-r-3,175);x+=2){
    int score=0,baseAt=y*w+x,quadrants=0,hits=0;
    for(int k=0;k<32;k++){
     int p=pixels[baseAt+offsets[k,0]],q=pixels[baseAt+offsets[k,1]],t=pixels[baseAt+offsets[k,2]];
     int strength=Math.Max(Math.Abs(p-t),Math.Min(Math.Abs(q-p),Math.Abs(q-t)));
     if(strength>=46){score+=Math.Min(110,strength);hits++;}
     if(k%8==7){if(hits>=4)quadrants++;hits=0;}
    }
    if(quadrants==4&&score>best&&score>=1700){best=score;winner=new Rectangle(x-r,y-r,r*2,r*2);}
   }
  }
  return winner;
 }
 long nextCal;Size lastSize;Rectangle lockCrop,lastGuess;int repeats,misses;
 Rectangle FindMini(Rectangle win,long now){
  if(lastSize!=win.Size){lastSize=win.Size;lockCrop=lastGuess=Rectangle.Empty;repeats=misses=0;nextCal=0;}
  if(now>=nextCal&&InGame()){
   nextCal=now+(lockCrop.IsEmpty?580:misses>0?1400:7000);
   double k=Math.Min(win.Width/1920.0,win.Height/1080.0)*2;
   int inset=(int)Math.Round(Inset(win,k*.5)*k*.5);
   var region=new Rectangle(win.X+inset,win.Y,(int)Math.Round(244*k),(int)Math.Round(160*k));
   Rectangle guess=Rectangle.Empty;
   try{
    using(var bitmap=new Bitmap(region.Width,region.Height))using(var thumb=new Bitmap(244,160)){
     if(ProbePixels22(win,region,bitmap)){
      using(var g=Graphics.FromImage(thumb)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(bitmap,0,0,244,160);}
      var c=LocateCircle(thumb);
      // UI geometry is fixed relative to the shorter game dimension. Icons
      // inside a menu can also have strong, perfectly circular edges.
      if(!c.IsEmpty&&Player221(thumb,c.X+c.Width/2,c.Y+c.Height/2,c.Width))guess=c;
      foreach(var preset in new[]{new Rectangle(30,8,108,108),new Rectangle(59,22,92,92)}){
       int x=preset.X+preset.Width/2,y=preset.Y+preset.Height/2;
       if(!Player221(thumb,x,y,preset.Width))continue;
       if(guess.IsEmpty||Math.Abs(c.Width-preset.Width)>6||Math.Abs(c.X+c.Width/2-x)>1||Math.Abs(c.Y+c.Height/2-y)>1)guess=preset;
       break;
      }
     }
    }
   }catch{}
   if(!guess.IsEmpty){
    repeats=(!lastGuess.IsEmpty&&Math.Abs(guess.Left-lastGuess.Left)<=5&&Math.Abs(guess.Top-lastGuess.Top)<=5&&Math.Abs(guess.Width-lastGuess.Width)<=6)?repeats+1:1;
    lastGuess=guess;misses=0;
    if(repeats>=2){
     var candidate=new Rectangle(inset+(int)Math.Round(guess.X*k),(int)Math.Round(guess.Y*k),(int)Math.Round(guess.Width*k),(int)Math.Round(guess.Width*k));
     if(lockCrop.IsEmpty||Math.Abs(candidate.X-lockCrop.X)>k*2||Math.Abs(candidate.Y-lockCrop.Y)>k*2||Math.Abs(candidate.Width-lockCrop.Width)>k*3)lockCrop=candidate;
    }else nextCal=now+520;
   }else{repeats=0;if(++misses>=3)lockCrop=Rectangle.Empty;}
   Send(new {calibrated=!lockCrop.IsEmpty,screenW=win.Width,screenH=win.Height,mx=lockCrop.X,my=lockCrop.Y,diameter=lockCrop.Width});
  }
  if(lockCrop.IsEmpty)return Area(win,crop,false,controller?"gamepad":"desktop");
  return new Rectangle(win.Left+lockCrop.Left,win.Top+lockCrop.Top,lockCrop.Width,lockCrop.Height);
 }
 bool menu221;
 static int CheckCircle(){
  using(var b=new Bitmap(244,160))using(var g=Graphics.FromImage(b)){
   g.Clear(Color.Gray);if(!LocateCircle(b).IsEmpty)return 35;
   foreach(var r in new[]{new Rectangle(30,8,108,108),new Rectangle(59,22,92,92),new Rectangle(67,9,108,108)}){
    g.Clear(Color.FromArgb(70,80,85));g.FillEllipse(Brushes.ForestGreen,r);using(var p=new Pen(Color.Ivory,3))g.DrawEllipse(p,r);
    var a=LocateCircle(b);
    if(a.IsEmpty||Math.Abs(a.X-r.X)>5||Math.Abs(a.Y-r.Y)>5||Math.Abs(a.Width-r.Width)>8)return 36;
   }
  }
  return 0;
 }
 // Independent transparent, click-through windows let each layer keep its own opacity.
 sealed class Widget:Form{
  readonly AtlasLive owner;readonly int index;
  public Widget(AtlasLive o,int i){
   owner=o;index=i;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
   BackColor=TransparencyKey=Color.Magenta;DoubleBuffered=true;TopMost=true;
  }
  protected override bool ShowWithoutActivation {get{return true;}}
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);owner.PaintWidget(e.Graphics,index,ClientSize);}
 }
 int[] pieces;bool discreet14;
 readonly Widget[] layers=new Widget[4];
 static Rectangle LayerBounds(Size client,int i,int[] a){
  int w=Math.Min(client.Width,(int)Math.Round(client.Height*a[4*i+2]/100.0));
  int h=Math.Min(client.Height,(int)Math.Round(w*(i==1?.22:i==2?.92:9.0/16)));
  return new Rectangle((client.Width-w)*a[i*4]/100,(client.Height-h)*a[i*4+1]/100,w,h);
 }
 void PaintWidget(Graphics g,int index,Size box){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  if(index==3){if(photo!=null)g.DrawImage(photo,0,0,box.Width,box.Height);return;}
  if(index==1){
   g.ScaleTransform(box.Width/340f,box.Height/75f);g.FillRectangle(Brushes.MidnightBlue,0,0,340,75);
   using(var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
    int y=4;foreach(var line in (hud??"").Split('\n')){
     g.DrawString(line,font,y==4?Brushes.Wheat:Brushes.White,new RectangleF(9,y,322,22),fmt);y+=22;if(y>54)break;
    }
   }
  }else if(index==2){
   g.ScaleTransform(box.Width/108f,box.Height/100f);g.TranslateTransform(54,34);
   g.FillEllipse(Brushes.MidnightBlue,-30,-30,60,60);g.DrawEllipse(Pens.Wheat,-30,-30,60,60);
   var saved=g.Save();g.RotateTransform((float)rendered);
   g.FillPolygon(Brushes.PaleTurquoise,new[]{new Point(0,-22),new Point(15,15),new Point(0,7),new Point(-15,15)});g.Restore(saved);
   using(var f=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel)){
    string text=distance+" j.";float span=g.MeasureString(text,f).Width;
    g.FillRectangle(Brushes.MidnightBlue,-span/2-4,33,span+8,26);g.DrawString(text,f,Brushes.White,-span/2,36);
   }
  }
 }
 protected override void OnVisibleChanged(EventArgs e){
  base.OnVisibleChanged(e);if(!Visible&&layers!=null)foreach(var layer in layers)if(layer!=null&&!layer.IsDisposed)layer.Hide();
 }
 void DrawLayers(){
  if(!Visible)return;
  double opacity=big||pieces==null?1:pieces[3]/100.0;if(Opacity!=opacity)Opacity=opacity;
  for(int i=1;i<=3;i++){
   var layer=layers[i];
   if(big||pieces==null||(i==1?String.IsNullOrEmpty(hud):i==2?!turn.HasValue:photo==null)){if(layer!=null)layer.Hide();continue;}
   if(layer==null){
    layer=layers[i]=new Widget(this,i);if(discreet14&&!SetWindowDisplayAffinity(layer.Handle,17))Send(new {captureFailed=true});
   }
   var box=LayerBounds(ClientSize,i,pieces);box.Offset(Left,Top);
   if(layer.Bounds!=box)layer.Bounds=box;
   if(layer.Opacity!=pieces[i*4+3]/100.0)layer.Opacity=pieces[i*4+3]/100.0;
   if(!layer.Visible)layer.Show(this);layer.Invalidate();
  }
 }
 void Tick(object sender,EventArgs args){
  long now=clock.ElapsedMilliseconds;if(now-lastInput>12000){Close();return;}
  if(keys==null)return;
  var w=GetForegroundWindow();if(atlas!=IntPtr.Zero&&w!=atlas){UnregisterHotKey(Handle,329);atlas=IntPtr.Zero;}RECT r;var loc=new Point();
  if((game!=w&&!GameWindow(w))||w==IntPtr.Zero||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.bottom<400||r.right<640){
   if(active){menu221=false;priorStamp=-1000;TrackingClock(false);if(graphics!=null)graphics.Reset();pulse.Interval=120;source16="";emptyFrames=0;CompleteDock(false);Hide();Unbind();if(w==atlas&&keys.Length>19)RegisterBinding(19,null);active=false;waiting=false;game=IntPtr.Zero;big=false;seq++;Send(new {idle=true});}
   return;
  }
  if(game!=w||!active){
   game=w;active=true;TrackingClock(true);pulse.Interval=frameMs<=33?120:frameMs;nextDue=0;lastDraw=0;lastShot=-1000;retryGraphics=0;booting=false;alarm=false;nextCal=0;reassert22=0;manualMap=false;positives=negatives=0;probeAt=0;Unbind();Bind();Send(new {idle=false});
  }
  var rect=new Rectangle(loc.X,loc.Y,r.right,r.bottom);
  if(Bounds!=rect){
   if(ClientSize!=rect.Size){
    // Invalidate in-flight results in the old coordinate space, including manual crops.
    seq++;waiting=false;nextDue=0;lastShot=-1000;lastDraw=0;priorStamp=scaleStamp=-1000;
    motionSeq=-2;nextCal=0;repeats=misses=0;lockCrop=lastGuess=Rectangle.Empty;
    if(graphics!=null)graphics.Reset();
    booting=false;Hide();Send(new {resize27=true,screenW=rect.Width,screenH=rect.Height});
   }
   reassert22=0;Bounds=rect;
   if(Visible){SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0013);DrawLayers();Invalidate();}
  }
  if(!menu221&&(lastDraw==0||now-lastDraw>2200)){
   if(!booting){booting=true;turn=null;route=null;if(radar!=null){radar.Dispose();radar=null;}if(photo!=null){photo.Dispose();photo=null;}}
   hud=big?"Atlas LIVE · Hledám herní mapu":"Atlas LIVE · Hledám polohu";ShowFrame();
  }
  try{ProbeMap(rect,now);}catch{probeAt=now+1800;Send(new {probeFailed=true});}
  if(waiting&&now-lastShot<6000)return;
  // Limit capture even if a redraw or a short timer quantum wakes us early.
  if(frameMs<=33&&clock.Elapsed.TotalMilliseconds+.5<nextDue){ScheduleCapture();return;}
  if(big&&now-lastShot<75){nextDue=lastShot+75;ScheduleCapture();return;}
  var a=!big&&layout=="auto"?FindMini(rect,now):Area(rect,crop,big,layout);
  if(!rect.Contains(a)||a.Height<40||a.Width>2400){if(!alarm)Send(new {error="crop"});alarm=true;return;}
  try{
   using(var src=new Bitmap(a.Width,a.Height))
   using(var thumb=new Bitmap(112,112,PixelFormat.Format32bppArgb)){
    if(!InGame())return;
    if(!Screen16(src,rect,a,now)||!InGame())return;
    using(var g=Graphics.FromImage(thumb)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,112,112));}
    if(!big&&!Player221(thumb,56,56,112)){
     if(!menu221){
      menu221=true;seq++;priorStamp=-1000;lastDraw=0;booting=false;Hide();
      nextCal=now;lastGuess=lockCrop=Rectangle.Empty;repeats=0;
      Send(new {noHud=true});
     }
     if(Visible)Hide();nextDue=now+180;ScheduleCapture();return;
    }
    if(menu221){menu221=false;booting=true;Send(new {noHud=false});}
    CheckLoot(rect,now);
    waiting=true;lastShot=now;
    double period=big?80.0:frameMs==16?1000.0/60:frameMs==33?1000.0/30:frameMs;
    nextDue=Math.Max(now+period*.85,Math.Min(now+period,nextDue+period));
    var flags=new byte[112*112];var bgr=big?null:new byte[112*112*3];var gray=Gray(thumb,flags,bgr);if(hdr&&source16!="WGC HDR")Contrast(gray);
    double? cone=null;double quality=0,body=-1,bodyQuality=0;int method=0;
    if(!big&&src.Width<=1024){
     if(now>=retryDirection){
      try{
       if(graphics==null&&directionOnly==null)directionOnly=new Native16(true);
       double deg;
       method=(graphics??directionOnly).Direction(src,now-priorStamp<350?lastCone:-1,out deg,out quality,out body,out bodyQuality);
       if(method>0)cone=deg;
       if(method==2){priorStamp=now;lastCone=deg;}
      }catch{retryDirection=now+30000;priorStamp=-1000;}
     }
     if(now<retryDirection){
      if(camera==null||camera.Size!=src.Width)camera=new CameraCone(src.Width);
      cone=camera.Read(src);method=cone.HasValue?1:0;quality=cone.HasValue?.65:0;
     }
    }else priorStamp=-1000;
    double[] mapMotion=null;
    if(big){
     try{
      if(graphics==null&&directionOnly==null)directionOnly=new Native16(true);
      var cur=Cursor.Position;
      mapMotion=(graphics??directionOnly).MapMotion(src,motionSeq!=seq||motionWidth!=src.Width,cur.X-a.X,cur.Y-a.Y,viewWorld,now-scaleStamp<160?scaleHint:0);
      motionSeq=seq+1;motionWidth=src.Width;
     }catch{motionSeq=-2;}
    }
    Send(new {delta15=true,needImage=booting,mapMotion=mapMotion,frame=Convert.ToBase64String(gray),features=Convert.ToBase64String(flags),bgr=bgr==null?null:Convert.ToBase64String(bgr),cone=cone,coneQuality=quality,coneMethod=method,body=body,bodyQuality=bodyQuality,seq=++seq,map=big});
   }
  }catch{if(!alarm)Send(new {error="capture"});alarm=true;Hide();}
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  if(big&&(route==null||route.Length==0)&&!String.IsNullOrEmpty(hud)){
   using(var f=new Font("Segoe UI",11,FontStyle.Bold)){
    g.FillRectangle(Brushes.MidnightBlue,Width/2-210,Height-72,420,39);
    g.DrawString(hud,f,Brushes.Wheat,Width/2-197,Height-64);
   }
  }else if(big&&route!=null){
   float unit=(float)Area(Bounds,crop,true).Width/2;PointF? prev=null;
   using(var edge=new Pen(Color.FromArgb(34,30,58),6))
   using(var line=new Pen(Color.FromArgb(255,217,124),3))
   using(var font=new Font("Segoe UI",10,FontStyle.Bold)){
    foreach(var item in route){
     if(item==null||item.Length!=3)continue;
     var p=new PointF(Width/2+(float)item[0]*unit,Height/2+(float)item[1]*unit);
     if(item[2]<0){
      g.FillEllipse(Brushes.MidnightBlue,p.X-12,p.Y-12,24,24);
      g.DrawEllipse(line,p.X-12,p.Y-12,24,24);
      if(item[2]==-1)g.FillEllipse(Brushes.Cyan,p.X-6,p.Y-6,12,12);
      else g.DrawString("Q",font,Brushes.Gold,p.X-8,p.Y-9);
      continue;
     }
     if(prev.HasValue){g.DrawLine(edge,prev.Value,p);g.DrawLine(line,prev.Value,p);}
     g.FillEllipse(Brushes.MidnightBlue,p.X-12,p.Y-12,24,24);g.DrawEllipse(line,p.X-12,p.Y-12,24,24);
     string number=((int)item[2]).ToString();g.DrawString(number,font,Brushes.White,p.X-g.MeasureString(number,font).Width/2,p.Y-9);
     prev=p;
    }
   }
  }else if(!big){
   var docked=RadarBox();int size=docked.Width;
   if(radar!=null){
    PaintRadar(g,docked);
    if(adjusting){
     g.DrawRectangle(Pens.Gold,docked);
     using(var f=new Font("Segoe UI",10,FontStyle.Bold)){
      g.FillRectangle(Brushes.MidnightBlue,docked.X,docked.Y,docked.Width,27);
      g.DrawString(keys[22]+" · Uložit   Esc · Zpět",f,Brushes.Wheat,docked.X+5,docked.Y+3);
     }
    }
   }
   if(pieces!=null)return;
   if(!String.IsNullOrEmpty(hud)){
     int x=docked.Left;
     using(var back=new SolidBrush(Color.FromArgb(25,27,51)))
     using(var font=new Font("Segoe UI",size<230?8:10,FontStyle.Bold))
     using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
      g.FillRectangle(back,x,docked.Bottom-2,size,64);
      int y=docked.Bottom;
      foreach(var s in hud.Split('\n')){
       g.DrawString(s,font,y==docked.Bottom?Brushes.Wheat:Brushes.White,new RectangleF(x+7,y,size-12,20),fmt);y+=20;if(y>=docked.Bottom+60)break;
      }
     }
   }
   if(turn.HasValue){
    // Separate camera-relative direction indicator. Positive angles turn clockwise.
    var saved=g.Save();g.TranslateTransform(Width/2,Height*.18f);
    using(var brush=new SolidBrush(Color.FromArgb(30,34,58)))
    using(var pen=new Pen(Color.FromArgb(235,204,147),2))
    using(var font=new Font("Segoe UI",10,FontStyle.Bold)){
     g.FillEllipse(brush,-22,-22,44,44);g.DrawEllipse(pen,-22,-22,44,44);
     var rotate=g.Save();g.RotateTransform((float)rendered);
     g.FillPolygon(Brushes.PaleTurquoise,new Point[]{new Point(0,-16),new Point(11,11),new Point(0,5),new Point(-11,11)});g.Restore(rotate);
     string label=distance+" j.";float span=g.MeasureString(label,font).Width;
     g.FillRectangle(brush,-span/2-5,24,span+10,20);g.DrawString(label,font,Brushes.White,-span/2,25);
    }
    g.Restore(saved);
   }
   if(photo!=null){
    int ph=size*9/16,px=docked.Left,py=docked.Top-ph-9;
    if(py<0){py=docked.Top;px=px>Width/2?Math.Max(0,px-size-8):Math.Min(Width-size,px+size+8);}
    g.DrawImage(photo,px,py,size,ph);
   }
  }
 }
 // Windows OCR works locally. No screenshots are stored.
 sealed class Word{public string t;public int x,y,w,h;}
 [ThreadStatic] static Windows.Media.Ocr.OcrEngine engine;
 static string Recognize(Bitmap b,List<Word> words=null){
  var o=engine??Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))??Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
  if(o==null)throw new InvalidOperationException();engine=o;
  using(var stream=new MemoryStream()){
   b.Save(stream,ImageFormat.Png);stream.Position=0;
   using(var ra=System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(stream)){
    var dec=System.WindowsRuntimeSystemExtensions.AsTask(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ra)).Result;
    using(var pix=System.WindowsRuntimeSystemExtensions.AsTask(dec.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,Windows.Graphics.Imaging.BitmapAlphaMode.Ignore)).Result){
     var result=System.WindowsRuntimeSystemExtensions.AsTask(o.RecognizeAsync(pix)).Result;
     var lines=new List<string>();
     foreach(var line in result.Lines){
      lines.Add(line.Text);
      if(words!=null)foreach(var word in line.Words){
       var a=word.BoundingRect;
       if(words.Count<800)words.Add(new Word{t=word.Text,x=(int)a.X,y=(int)a.Y,w=(int)a.Width,h=(int)a.Height});
      }
     }
     return String.Join("\n",lines);
    }
   }
  }
 }
 static int ReadOCR(bool archive=false){
  try{
   var data=Console.ReadLine();if(data==null||data.Length>460000)return 2;
   using(var stream=new MemoryStream(Convert.FromBase64String(data)))
   using(var im=new Bitmap(stream)){
    if(im.Width>2200||im.Height>2200)return 3;
    if(archive){if(im.Width<600||im.Height<320)return 3;return ArchivePage23(im,IntPtr.Zero);}
    Send(new {text=Recognize(im)});return 0;
   }
  }catch{Send(new {error="OCR"});return 4;}
 }
 // Only the matching foreground game can be paged, and only after the client validates
 // each row. Re-check the exact table and next control immediately before input.
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern uint SendInput(uint count,MouseInput[] inputs,int size);
 // INPUT contains a pointer-aligned union. On x64 MOUSEINPUT starts at offset 8.
 [StructLayout(LayoutKind.Sequential)] struct MouseData{public int x,y;public uint data,flags,time;public IntPtr extra;}
 [StructLayout(LayoutKind.Sequential)] struct MouseInput{public uint type;public MouseData mouse;}
 static MouseInput MouseButton(uint flags){return new MouseInput{mouse=new MouseData{flags=flags}};}
 // Use an absolute mouse move in virtual desktop coordinates. This has no button flags.
 // Windows can refuse it. A click is never sent unless we confirm the pointer and the arrow again.
 static int InputCoord(int pos,int start,int pixels){
  return (int)(((long)(pos-start)*65536+32768)/pixels);
 }
 static bool MoveForPage(Point target){
  Rectangle screen=SystemInformation.VirtualScreen;
  if(!screen.Contains(target)||screen.Width<=0||screen.Height<=0)return false;
  MouseInput move=MouseButton(0x8000|0x4000|1);
  move.mouse.x=InputCoord(target.X,screen.Left,screen.Width);
  move.mouse.y=InputCoord(target.Y,screen.Top,screen.Height);
  return SendInput(1,new[]{move},Marshal.SizeOf(typeof(MouseInput)))==1;
 }
 static bool OnArrow(Point cursor,Point hit){return Math.Abs(cursor.X-hit.X)<=2&&Math.Abs(cursor.Y-hit.Y)<=2;}
 static Native16 wishGraphics;
 static void EndWishCapture(){
  if(wishGraphics!=null){wishGraphics.Dispose();wishGraphics=null;}
 }
 // Each read starts from a fresh frame, including the final before-click check.
 static bool WishPixels(IntPtr w,Rectangle client,Rectangle a,Bitmap b,out bool graphicsUsed){
  graphicsUsed=false;
  if(GetForegroundWindow()!=w||!GameWindow(w)||!client.Contains(a))return false;
  try{
   if(wishGraphics==null)wishGraphics=new Native16(false,true);
   var elapsed=Stopwatch.StartNew();
   do{
    int code=wishGraphics.Read(w,client,a,b);
    if(code>0){graphicsUsed=true;return GetForegroundWindow()==w;}
    if(code<0)break;
    Thread.Sleep(15);
   }while(elapsed.ElapsedMilliseconds<650&&GetForegroundWindow()==w&&!Down(27));
  }catch{EndWishCapture();}
  finally{if(wishGraphics!=null)wishGraphics.Reset();}
  if(GetForegroundWindow()!=w||!SystemInformation.VirtualScreen.Contains(a))return false;
  using(var g=Graphics.FromImage(b))g.CopyFromScreen(a.Location,Point.Empty,a.Size,CopyPixelOperation.SourceCopy);
  return GetForegroundWindow()==w;
 }
 static Point BareNextButton(Bitmap b,bool hover=false){
  int w=b.Width,h=b.Height;
  // Only an isolated, right-facing chevron in the next-page position.
  // Left arrows, disabled low-contrast controls, numbers and borders are rejected.
  int left=(int)(w*.523),right=(int)(w*.62),top=(int)(h*.798),bottom=(int)(h*.934);
  var dark=new bool[right-left,bottom-top];
  for(int y=top;y<bottom;y++)for(int x=left;x<right;x++){
   var col=b.GetPixel(x,y);dark[x-left,y-top]=Light(col)<176||(hover&&col.R-col.B>48&&col.G-col.B>20&&col.B<166);
  }
  Point answer=Point.Empty;
  for(int y=1;y<bottom-top-1;y++)for(int x=1;x<right-left-1;x++){
   if(!dark[x,y])continue;
   var pixels=new List<Point>();int l=x,r=x,t=y,d=y;
   pixels.Add(new Point(x,y));dark[x,y]=false;
   for(int i=0;i<pixels.Count;i++){
    Point p=pixels[i];l=Math.Min(l,p.X);r=Math.Max(r,p.X);t=Math.Min(t,p.Y);d=Math.Max(d,p.Y);
    for(int j=Math.Max(0,p.Y-1);j<=Math.Min(bottom-top-1,p.Y+1);j++)
    for(int k=Math.Max(0,p.X-1);k<=Math.Min(right-left-1,p.X+1);k++)
     if(dark[k,j]){dark[k,j]=false;pixels.Add(new Point(k,j));}
   }
   int hh=d-t+1,ww=r-l+1;
   if(hh<Math.Max(9,h*.018)||hh>h*.049||ww<hh*.35||ww>hh*.75||pixels.Count<ww*hh*.18||pixels.Count>ww*hh*.64)continue;
   if(l<2||t<2||r>=right-left-2||d>=bottom-top-2)continue;
   int fit=0;bool[] slices=new bool[5];
   foreach(var p in pixels){
    double fy=(p.Y-t)/(hh-1.0),fx=(p.X-l)/(ww-1.0);
    if(Math.Abs(fx-(.80-.68*Math.Abs(2*fy-1)))<.30){fit++;slices[(int)(fy*4.99)]=true;}
   }
   if(fit<pixels.Count*.87||Array.IndexOf(slices,false)>=0)continue;
   int cx=left+(l+r)/2,cy=top+(d+t)/2,light=0;
   for(int i=0;i<16;i++){
    double angle=i*Math.PI/8;
    if(Light(b.GetPixel(cx+(int)(hh*.74*Math.Cos(angle)),cy+(int)(hh*.74*Math.Sin(angle))))>190)light++;
   }
   if(light<15)continue;
   if(!answer.IsEmpty)return Point.Empty;
   answer=new Point(cx,cy);
  }
  return answer;
 }
 static int Light(Color c){return (c.R*3+c.G*6+c.B)/10;}
 static Point NextButton(Bitmap b){
  int w=b.Width,h=b.Height;
  if(w<300||h<200)return Point.Empty;
  // Look for the round dark next button on the light footer, with a bright right chevron.
  int best=0;Point found=Point.Empty;
  for(int y=h*72/100;y<h*977/1000;y+=Math.Max(2,h/160)){
   int first=-1;
   for(int x=w/2+w/32;x<w*70/100;x++){
    if(Light(b.GetPixel(x,y))<145){if(first<0)first=x;continue;}
    if(first<0)continue;
    int width=x-first,cx=(x+first)/2;first=-1;
    if(width<h*.043||width>h*.118)continue;
    int probe=cx-width/3,up=y,down=y;
    while(up>0&&Light(b.GetPixel(probe,up))<145&&y-up<width)up--;
    while(down<h-1&&Light(b.GetPixel(probe,down))<145&&down-y<width)down++;
    int cy=(up+down)/2,r=(int)Math.Round((down-up)*.66);
    if(r<8||r>h*.065||cy+r*1.35>=h||cx+r*1.4>=w||Math.Abs(r*2-width)>width*.52)continue;
    int ring=0,outer=0,chevron=0;
    for(int k=0;k<16;k++){
     double a=k*Math.PI/8;
     if(Light(b.GetPixel(cx+(int)(r*.73*Math.Cos(a)),cy+(int)(r*.73*Math.Sin(a))))<160)ring++;
     if(Light(b.GetPixel(cx+(int)(r*1.26*Math.Cos(a)),cy+(int)(r*1.26*Math.Sin(a))))>175)outer++;
    }
    if(ring<13||outer<12)continue;
    for(int j=-4;j<=4;j++){
     int yy=cy+(int)(r*j*.085),xx=cx+(int)(r*(.18-Math.Abs(j)*.085));
     for(int off=-r/6;off<=r/6;off++)if(Light(b.GetPixel(xx+off,yy))>175){chevron++;break;}
    }
    if(chevron<6)continue;
    if(ring+outer+chevron>best){best=ring+outer+chevron;found=new Point(cx,cy);}
   }
  }
  return found.IsEmpty?BareNextButton(b):found;
 }
 static string TableSignature(Bitmap b,IntPtr game,Point origin){
  using(var table=b.Clone(new Rectangle(b.Width/4,b.Height*31/100,b.Width/2,b.Height*39/100),PixelFormat.Format24bppRgb))
  using(var mem=new MemoryStream())using(var hash=System.Security.Cryptography.SHA256.Create()){
   table.Save(mem,ImageFormat.Bmp);
   return game.ToInt64()+"_"+origin.X+"_"+origin.Y+"_"+BitConverter.ToString(hash.ComputeHash(mem.ToArray())).Replace("-","");
  }
 }
 // Bind the one-use page request to this window, origin, dimensions and table.
 // HDR dithering can change individual color values between consecutive captures.
 // Compare the table (including its heading and dates) and page number, excluding the moving cursor.
 sealed class PageFrame{
  readonly IntPtr game;
  readonly Point origin;
  readonly Size size;
  readonly byte[] pixels;
  readonly long expires;
  public readonly string token;
  static byte[] Sample(Bitmap b){
   int l=b.Width*18/100,r=b.Width*81/100,t=b.Height*18/100,d=b.Height*76/100;
   int l2=b.Width*45/100,r2=b.Width*52/100,t2=b.Height*81/100,d2=b.Height*89/100;
   var pixels=new byte[(r-l)*(d-t)+(r2-l2)*(d2-t2)];
   int i=0;
   var bits=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    byte[] row=new byte[(r-l)*4];
    for(int y=t;y<d2;y++){
     if(y>=d&&y<t2)continue;
     int x=y<d?l:l2,bytes=((y<d?r:r2)-x)*4;
     Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride+x*4),row,0,bytes);
     for(int j=0;j<bytes;j+=4)pixels[i++]=(byte)((row[j+2]*3+row[j+1]*6+row[j])/10);
    }
   }finally{b.UnlockBits(bits);}
   return pixels;
  }
  public PageFrame(Bitmap b,IntPtr w,Point p){
   game=w;origin=p;size=b.Size;token=TableSignature(b,w,p);pixels=Sample(b);
   expires=Stopwatch.GetTimestamp()+Stopwatch.Frequency*6;
  }
  public bool Matches(Bitmap b,IntPtr w,Point p,string expected){
   if(game!=w||origin!=p||size!=b.Size||expected!=token||Stopwatch.GetTimestamp()>expires)return false;
   byte[] now=Sample(b);
   int high=0,mid=0;
   for(int i=0;i<now.Length;i++){
    int delta=Math.Abs(now[i]-pixels[i]);
    if(delta>42&&++high>4)return false;
    if(delta>14&&++mid>now.Length/2000)return false;
   }
   return true;
  }
 }
 static PageFrame pendingPage;
 static string NextPage(IntPtr w,Rectangle client,Rectangle area,Bitmap current,string expected){
  var frame=pendingPage;pendingPage=null;
  if(String.IsNullOrEmpty(expected)||frame==null)return "expired";
  if(!frame.Matches(current,w,area.Location,expected))return "table";
  Point arrow=NextButton(current);if(arrow.IsEmpty||GetForegroundWindow()!=w||!GameWindow(w))return "arrow";
  Point hit=new Point(area.Left+arrow.X,area.Top+arrow.Y),old;
  if(Down(27)||Down(1)||Down(2)||WindowFromPoint(hit)!=w)return "focus";
  if(!GetCursorPos(out old))return "readcursor";
  if(!OnArrow(old,hit)&&!MoveForPage(hit))return "move";
  try{
   Thread.Sleep(65);
   Point cursor;
   using(var latest=new Bitmap(area.Width,area.Height)){
    bool used;
    if(!WishPixels(w,client,area,latest,out used))return "focus";
    if(!frame.Matches(latest,w,area.Location,expected))return "changed";
    Point check=NextButton(latest);
    if(check.IsEmpty)check=BareNextButton(latest,true);
    if(check.IsEmpty||Math.Abs(check.X-arrow.X)>3||Math.Abs(check.Y-arrow.Y)>3)return "hover";
   }
   if(!GetCursorPos(out cursor))return "readcursor";
   if(!OnArrow(cursor,hit))return cursor==old?"fixed":"cursor";
   if(Down(27)||Down(1)||Down(2)||WindowFromPoint(hit)!=w||GetForegroundWindow()!=w||!GameWindow(w))return "focus";
   var pair=new[]{MouseButton(2),MouseButton(4)};
   uint sent=SendInput(2,pair,Marshal.SizeOf(typeof(MouseInput)));
   if(sent==1)SendInput(1,new[]{pair[1]},Marshal.SizeOf(typeof(MouseInput)));
   return sent==2?"":"input";
  }finally{Thread.Sleep(60);Point at;if(GetCursorPos(out at)&&OnArrow(at,hit)&&GetForegroundWindow()==w&&at!=old)SetCursorPos(old.X,old.Y);}
 }
 static bool Empty22(Bitmap b){
  int lo=255,hi=0;
  for(int y=1;y<b.Height;y+=Math.Max(1,b.Height/26))for(int x=1;x<b.Width;x+=Math.Max(1,b.Width/90)){
   int p=Light(b.GetPixel(x,y));lo=Math.Min(lo,p);hi=Math.Max(hi,p);
  }
  return hi-lo<10;
 }
 static bool WalletPair22(Bitmap strip,out int gems,out int fate){
  gems=fate=-1;
  var words=new List<Word>();Recognize(strip,words);
  var nums=words.FindAll(a=>a.h>=12&&a.y+a.h/2>strip.Height*.09&&a.y+a.h/2<strip.Height*.91);
  nums.Sort((a,c)=>a.x.CompareTo(c.x));
  Word prev=null;
  foreach(var a in nums){
   var token=a.t.Trim(' ','|','(',')','[',']','+','.',':');
   if(token=="O"||token=="o")token="0";
   if(!Regex.IsMatch(token,@"^(?:[0-9]{1,9}|[0-9]{1,3}(?:[,.][0-9]{3}){1,2})$"))continue;
   token=token.Replace(",","").Replace(".","");
   if(prev!=null&&token.Length<=6&&Math.Abs(prev.y+prev.h/2-a.y-a.h/2)<=Math.Max(prev.h,a.h)*.7){
    double span=(a.x+(a.w-prev.w)/2.0-prev.x)/strip.Width;
    if(span>=.125&&span<=.67&&prev.x+prev.w/2<strip.Width*.64&&a.x+a.w/2>strip.Width*.46){
     if(gems>=0)return false;
     gems=Int32.Parse(prev.t);fate=Int32.Parse(token);
    }
   }
   a.t=token;prev=a;
  }
  return gems>=0;
 }
 // A single digit can be a valid balance. Require the number of printed glyphs
 // and their alignment to agree with OCR, including when OCR repeats the same error.
 static bool Balance221(Bitmap b,Rectangle r,double scale,double center,out int result){
  result=-1;
  int w=r.Width,h=r.Height;
  var values=new int[w*h];var hist=new int[256];
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   var c=b.GetPixel(x+r.X,y+r.Y);
   int light=Math.Min(c.R,Math.Min(c.G,c.B));
   values[y*w+x]=light;hist[light]++;
  }
  int low=0,high=255,n=0;
  while(low<255&&(n+=hist[low])<w*h*.38)low++;
  n=0;while(high>low&&(n+=hist[high])<w*h*.018)high--;
  if(high-low<21||high<145)return false;
  int accepted=-1,agree=0,acceptedSize=0;
  foreach(double threshold in new[]{.57,.42,.71,.32,.82}){
   var cols=new int[w];int top=h,bottom=-1;
   using(var letters=new Bitmap(w,h)){
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
     double ink=(values[y*w+x]-low)/(double)(high-low);
     if(ink>=threshold)cols[x]++;
     int v=Math.Max(0,Math.Min(255,(int)(128+930*(threshold-ink))));
     letters.SetPixel(x,y,Color.FromArgb(v,v,v));
    }
    int start=-1,end=-1,count=0,span=0;
    for(int x=0;x<=w;x++){
     if(x<w&&cols[x]>=1){span++;continue;}
     if(span>=Math.Max(2,scale*4)){
      if(start<0)start=x-span;
      end=x-1;count++;
     }
     span=0;
    }
    if(count==0||start<=0||end==w-1||Math.Abs((start+end)*.5+r.X-center)>scale*6)continue;
    for(int y=0;y<h;y++)for(int x=start;x<=end;x++)if(values[y*w+x]>=low+(high-low)*threshold){
     top=Math.Min(top,y);bottom=Math.Max(bottom,y);
    }
    int width=end-start+1,height=bottom-top+1;
    if(width<height*1.19&&count==2)count=1;
    if(top<=0||bottom>=h-1||height<scale*13||height>scale*30||width>count*height*1.35||width<count*height*.31)continue;
    // OCR benefits from context for an isolated zero. Keep the label separate.
    foreach(int target in new[]{52,39,68}){
     int tw=(int)Math.Round(width*target/(double)height);
     using(var label=new Bitmap(150+tw,target+44))using(var g=Graphics.FromImage(label))
     using(var font=new Font("Segoe UI",target*.87f,FontStyle.Bold,GraphicsUnit.Pixel)){
      g.Clear(Color.White);g.DrawString("No.",font,Brushes.Black,2,16);
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.DrawImage(letters,new Rectangle(94,22,tw,target),new Rectangle(start,top,width,height),GraphicsUnit.Pixel);
      var text=Regex.Replace(Recognize(label),@"[\s\.:,]","").TrimStart('N','n').Replace('o','0').Replace('O','0').Replace('I','1').Replace('l','1');
      if(text.Length==count+1&&text.StartsWith("0"))text=text.Substring(1);
      if(text=="()")text="0";
      int number;
      if(text.Length!=count||!Regex.IsMatch(text,@"^(0|[1-9][0-9]*)$")||!Int32.TryParse(text,out number))continue;
      if(accepted>=0&&accepted!=number)return false;
      if(acceptedSize==target)continue;
      acceptedSize=target;accepted=number;if(++agree>=2){result=accepted;return true;}
     }
    }
   }
  }
  return false;
 }
 static bool Counters22(Bitmap b,out int gems,out int fate){
  gems=fate=-1;
  double s=b.Width/696.0;
  if(b.Height/s<100||b.Height/s>128)return false;
  return Balance221(b,new Rectangle((int)Math.Round(279*s),(int)Math.Round(33*s),(int)Math.Round(89*s),(int)Math.Round(35*s)),s,322*s,out gems)
      &&Balance221(b,new Rectangle((int)Math.Round(484*s),(int)Math.Round(33*s),(int)Math.Round(52*s),(int)Math.Round(35*s)),s,509*s,out fate);
 }
 static void Wallet(Bitmap b,bool sampled=false){
  if(Empty22(b)){Send(new {waiting=true,reason="blank"});return;}
  double s=b.Width/696.0;
  int gems,fate;
  if(!sampled&&b.Height/s>=100&&b.Height/s<=128){
   if(Counters22(b,out gems,out fate)){
    string preview=TimePreview(b,new Rectangle((int)(243*s),(int)(26*s),(int)(306*s),(int)(51*s)));
    Send(new {gems=gems,fate=fate,preview=preview});return;
   }
   // Never retry a failed, known-layout capture on the entire toolbar.
   Send(new {waiting=true,reason="digits"});return;
  }
  using(var strip=new Bitmap(1500,Math.Max(105,Math.Min(420,1500*b.Height/b.Width)))){
   using(var g=Graphics.FromImage(strip)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,new Rectangle(Point.Empty,strip.Size));}
   if(WalletPair22(strip,out gems,out fate)){Send(new {gems=gems,fate=fate});return;}
   // Light text over the dark pills. Leave a margin so OCR can read a lone zero.
   using(var copy=new Bitmap(strip.Width,strip.Height+50))using(var g=Graphics.FromImage(copy)){
    g.Clear(Color.White);
    using(var attr=new ImageAttributes()){
     var m=new ColorMatrix(new float[][]{
      new float[]{-1.2f,-1.2f,-1.2f,0,0},new float[]{-1.8f,-1.8f,-1.8f,0,0},new float[]{-1,-1,-1,0,0},
      new float[]{0,0,0,1,0},new float[]{3.35f,3.35f,3.35f,0,1}});
     attr.SetColorMatrix(m);
     g.DrawImage(strip,new Rectangle(0,25,strip.Width,strip.Height),0,0,strip.Width,strip.Height,GraphicsUnit.Pixel,attr);
    }
    if(WalletPair22(copy,out gems,out fate)){Send(new {gems=gems,fate=fate});return;}
   }
  }
  Send(new {waiting=true,reason="digits"});
 }
 static int Check14(){
  using(var b=new Bitmap(1920,1015)){
   var a=new Point(1251,48);
   if(ArchiveTarget231("T",b,a)||!ArchiveTarget231("R",b,new Point(1250,350))||ArchiveTarget231("R",b,a))return 78;
   using(var g=Graphics.FromImage(b)){g.FillPolygon(Brushes.White,new Point[]{new Point(1244,36),new Point(1261,48),new Point(1244,60)});}
   if(!ArchiveTarget231("T",b,a)||ArchiveTarget231("T",b,new Point(1840,48)))return 79;
   var words=new List<Word>{new Word{t="Travel Log",x=135,y=41},new Word{t="Mondstadt",x=970,y=42}};
   if(Page231(words,1920,1015)!="Tmondstadt")return 80;
   words[0].t="Story Quests";if(Page231(words,1920,1015)!="")return 81;
   words[0].t="21/25 Completion Progress";words.Add(new Word{t="Claimed",x=1600,y=350});
   if(!Page231(words,1920,1015).StartsWith("R"))return 82;
  }
  foreach(var width in new[]{1280,1920,2560,3840,5120,7680})
   foreach(var x in new[]{0,1,width/3,width-1})
    if((long)InputCoord(x-1920,-1920,width)*width/65536!=x)return 41;
  if(OnArrow(new Point(99,76),new Point(96,76))||!OnArrow(new Point(96,76),new Point(96,77)))return 42;
  if(Marshal.SizeOf(typeof(MouseInput))!=(IntPtr.Size==8?40:28)||Marshal.OffsetOf(typeof(MouseInput),"mouse").ToInt32()!=IntPtr.Size)return 35;
  using(var b=new Bitmap(2275,1120))using(var g=Graphics.FromImage(b)){
   g.Clear(Color.White);
   using(var p=new Pen(Color.FromArgb(132,125,126),5)){
    g.DrawLines(p,new[]{new Point(1238,934),new Point(1250,948),new Point(1238,963)});
    var hit=NextButton(b);
    if(Math.Abs(hit.X-1244)>3||Math.Abs(hit.Y-948)>3)return 36;
    g.Clear(Color.White);g.DrawLines(p,new[]{new Point(1250,934),new Point(1238,948),new Point(1250,963)});
    if(!NextButton(b).IsEmpty)return 37;
    g.Clear(Color.White);p.Color=Color.LightGray;
    g.DrawLines(p,new[]{new Point(1238,934),new Point(1250,948),new Point(1238,963)});
    if(!NextButton(b).IsEmpty)return 38;
   }
  }
  using(var b=new Bitmap(1400,800))using(var g=Graphics.FromImage(b)){
   g.Clear(Color.Linen);if(!NextButton(b).IsEmpty)return 31;
   g.FillEllipse(Brushes.MidnightBlue,798,684,64,64);
   using(var p=new Pen(Color.White,7))g.DrawLines(p,new[]{new Point(825,705),new Point(836,716),new Point(825,727)});
   var pt=NextButton(b);
   if(Math.Abs(pt.X-830)>4||Math.Abs(pt.Y-716)>6)return 32;
   var a=TableSignature(b,IntPtr.Zero,Point.Empty);
   var frame=new PageFrame(b,IntPtr.Zero,Point.Empty);
   using(var tint=new SolidBrush(Color.FromArgb(248,238,229)))g.FillRectangle(tint,450,400,120,40);
   if(!frame.Matches(b,IntPtr.Zero,Point.Empty,a)||frame.Matches(b,IntPtr.Zero,new Point(1,0),a)||frame.Matches(b,IntPtr.Zero,Point.Empty,a+"0"))return 39;
   g.FillRectangle(Brushes.Black,450,400,120,40);
   if(frame.Matches(b,IntPtr.Zero,Point.Empty,a))return 40;
   if(a==TableSignature(b,IntPtr.Zero,Point.Empty))return 33;
  }
  using(var form=new AtlasLive())using(var bitmap=new Bitmap(330,120))using(var g=Graphics.FromImage(bitmap)){
   var a=new[]{98,86,33,90,98,97,33,96,50,16,10,90,98,40,30,95};
   form.hud="Atlas";form.turn=20;form.photo=new Bitmap(32,32);
   for(int i=1;i<=3;i++){
    var s=new Size(1920,1080);var box=LayerBounds(s,i,a);
    if(!new Rectangle(Point.Empty,s).Contains(box))return 34;
    var state=g.Save();form.PaintWidget(g,i,box.Size);g.Restore(state);
   }
   form.photo.Dispose();form.photo=null;
  }
  return 0;
 }
 // Keep a small, in-memory crop for manual verification if Windows OCR omits the clock.
 static string TimePreview(Bitmap b,Rectangle r){
  // Budget 8,000 base64 characters for each of the eight possible rows.
  // Keep the entire cell and shrink it only when the encoded crop is large.
  using(var cell=b.Clone(r,PixelFormat.Format32bppArgb)){
   int width=cell.Width,height=cell.Height;
   for(int step=0;step<12;step++){
    using(var stream=new MemoryStream()){
     if(step==0)cell.Save(stream,ImageFormat.Jpeg);
     else using(var scaled=new Bitmap(cell,width,height))scaled.Save(stream,ImageFormat.Jpeg);
     if(stream.Length<=6000)return Convert.ToBase64String(stream.ToArray());
    }
    width=Math.Max(1,width*4/5);height=Math.Max(1,height*4/5);
   }
  }
  return "";
 }
 static string ClockDigits(string raw){
  // This is used only on six isolated glyphs from the time column.
  string digits=Regex.Replace(raw,@"\s+","").Replace('O','0').Replace('o','0').Replace('I','1').Replace('l','1');
  if(!Regex.IsMatch(digits,@"^(?:[01][0-9]|2[0-3])[0-5][0-9][0-5][0-9]$"))return "";
  return digits.Substring(0,2)+":"+digits.Substring(2,2)+":"+digits.Substring(4);
 }
 static string ReadClock(Bitmap b,Rectangle r,Word word){
  int top=Math.Max(r.Y,word.y-word.h/3),bottom=Math.Min(r.Bottom,word.y+word.h*4/3);
  int x0=Math.Max(r.X,word.x-3),x1=r.Right;
  if(bottom-top<8||x1-x0<40)return "";
  var region=new Rectangle(x0,top,x1-x0,bottom-top);
  int min=255,max=0;
  var values=new int[region.Width,region.Height];
  for(int x=0;x<region.Width;x++)for(int y=0;y<region.Height;y++){
   int v=Light(b.GetPixel(x0+x,top+y));
   min=Math.Min(min,v);max=Math.Max(max,v);values[x,y]=v;
  }
  if(max-min<15)return "";
  // The crop can extend across the table's outer rule and scrollbar. A full
  // height vertical rule after the date is not a digit. Exclude it and the
  // darker background beyond it before calculating the text threshold.
  for(int x=Math.Max(30,word.h*5);x<region.Width;x++){
   int hi=0;
   for(int y=0;y<region.Height;y++)hi=Math.Max(hi,values[x,y]);
   if(hi>max-14)continue;
   region.Width=x;
   min=255;max=0;
   for(int u=0;u<x;u++)for(int y=0;y<region.Height;y++){
    min=Math.Min(min,values[u,y]);max=Math.Max(max,values[u,y]);
   }
   break;
  }
  if(max-min<15||region.Width<40)return "";
  foreach(int pct in new[]{52,35,67,44,60}){
   var spans=new List<Rectangle>();
   int start=-1,y0=region.Height,y1=0;
   int cut=min+(max-min)*pct/100;
   for(int x=0;x<=region.Width;x++){
    int ink=0;
    if(x<region.Width)for(int y=0;y<region.Height;y++)if(values[x,y]<cut){
     ink++;y0=Math.Min(y0,y);y1=Math.Max(y1,y);
    }
    if(ink>0){
     if(start<0)start=x;
    }else if(start>=0){
     if(y1-y0>=2)spans.Add(new Rectangle(start,y0,x-start,y1-y0+1));
     start=-1;y0=region.Height;y1=0;
    }
   }
   // The date itself was already verified by OCR. A thin dash in that date may disappear,
   // so derive the clock from the final glyphs, requiring two separate colon shapes.
   if(spans.Count<13||spans.Count>23)continue;
   var chars=spans.GetRange(spans.Count-8,8);
   int high=0;foreach(var c in chars)high=Math.Max(high,c.Height);
   if(high<7||chars[0].X<high*4)continue;
   bool colons=true;
   foreach(int index in new[]{2,5}){
    var colon=chars[index];
    if(colon.Height>high*.94||colon.Width>high*.48){colons=false;break;}
    int groups=0;bool on=false;
    for(int y=colon.Top;y<colon.Bottom;y++){
     bool ink=false;
     for(int x=colon.Left;x<colon.Right;x++)if(values[x,y]<cut){ink=true;break;}
     if(ink&&!on)groups++;
     on=ink;
    }
    if(groups!=2){colons=false;break;}
   }
   if(!colons)continue;
   chars.RemoveAt(5);chars.RemoveAt(2);
   if(chars.Exists(c=>c.Height<high*.68||c.Width>high*1.12))continue;
   // A degraded glyph can be a different valid number at one scale.
   // Require two matching reads of this cell before accepting a time.
   string first="",second="";
   for(int attempt=0;attempt<3;attempt++){
    int size=attempt==0?48:attempt==1?34:52;
    int pitch=attempt==0?41:attempt==1?26:42;
    using(var strip=new Bitmap(6*pitch+36,size+32,PixelFormat.Format32bppArgb)){
     using(var g=Graphics.FromImage(strip)){
      g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      for(int i=0;i<6;i++){
       var c=chars[i];
       int dw=Math.Min(pitch-3,Math.Max(size/4,c.Width*size/c.Height));
       int left=18+i*pitch+(pitch-dw)/2;
       g.DrawImage(b,new Rectangle(left,16,dw,size),x0+c.X,top+c.Y,c.Width,c.Height,GraphicsUnit.Pixel);
      }
     }
     if(attempt>0){
      int lo=min+(max-min)*18/100,span=Math.Max(1,(max-min)*65/100);
      for(int x=0;x<strip.Width;x++)for(int y=0;y<strip.Height;y++){
       int shade=Math.Min(255,Math.Max(0,(Light(strip.GetPixel(x,y))-lo)*255/span));
       strip.SetPixel(x,y,Color.FromArgb(shade,shade,shade));
      }
     }
     var clock=ClockDigits(Recognize(strip).Normalize(System.Text.NormalizationForm.FormKC));
     if(clock=="")continue;
     if(clock==first||clock==second)return clock;
     if(first=="")first=clock;else second=clock;
    }
   }
  }
  return "";
 }
 static string ReadCell(Bitmap b,Rectangle region,int maxWidth){
  var box=Rectangle.Intersect(new Rectangle(0,0,b.Width,b.Height),region);
  if(box.Width<12||box.Height<8)return "";
  using(var cell=b.Clone(box,PixelFormat.Format32bppArgb)){
   int wide=Math.Min(maxWidth,cell.Width*2);
   using(var scaled=new Bitmap(cell,wide,Math.Max(1,cell.Height*wide/cell.Width))){
    return Recognize(scaled).Replace("\n"," ").Trim();
   }
  }
 }
 static void ReadHistory(Bitmap src,IntPtr game=default(IntPtr),Point origin=default(Point),bool graphicsUsed=false){
  double factor=Math.Min(2.4,Math.Min(2140.0/src.Width,2100.0/src.Height));
  int w=(int)Math.Round(src.Width*factor),h=(int)Math.Round(src.Height*factor);
  using(var b=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(b)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(src,new Rectangle(0,0,w,h));}
   var words=new List<Word>();Recognize(b,words);
   // Windows can split "2026 - 12 - 23" across boxes. Re-read just the
   // timestamp column at higher contrast when repeated dates were skipped.
   Predicate<Word> dateStart=wd=>wd.x>=w*.45&&Regex.IsMatch(wd.t,@"^20[0-9]{2}(?:[-./–—]|$)");
   var anchors=words.FindAll(dateStart);
   if(anchors.Count<5&&words.Exists(wd=>Regex.IsMatch(wd.t,@"wish\b",RegexOptions.IgnoreCase))){
    int cut=w*55/100;
    using(var tail=new Bitmap(w-cut,h,PixelFormat.Format32bppArgb)){
     using(var g=Graphics.FromImage(tail))using(var attr=new ImageAttributes()){
      var matrix=new ColorMatrix();
      matrix.Matrix00=matrix.Matrix11=matrix.Matrix22=2.1f;
      matrix.Matrix40=matrix.Matrix41=matrix.Matrix42=-1.05f;
      attr.SetColorMatrix(matrix);
      g.DrawImage(b,new Rectangle(0,0,w-cut,h),cut,0,w-cut,h,GraphicsUnit.Pixel,attr);
     }
     var extra=new List<Word>();Recognize(tail,extra);
     foreach(var word in extra){
      word.x+=cut;
      if(!dateStart(word)||anchors.Exists(p=>Math.Abs(p.y-word.y)<Math.Max(9,word.h)))continue;
      anchors.Add(word);words.Add(word);
     }
    }
   }
   if(!words.Exists(wd=>Regex.IsMatch(wd.t,@"wish\b",RegexOptions.IgnoreCase))){Send(new {waiting=true,reason="table"});return;}
   // Read each date row separately. Repeated timestamps in ten-pulls often disappear from full-page OCR.
   var lines=new List<object>();
   anchors.Sort((a,c)=>a.y.CompareTo(c.y));
   int previous=-100;
   // Locate the four column centres in the grid, independently of the row OCR.
   Word nameHead=words.Find(wd=>Regex.IsMatch(wd.t,@"^Name$",RegexOptions.IgnoreCase)&&wd.x<w*.51&&wd.y<h*.51);
   Word timeHead=words.Find(wd=>Regex.IsMatch(wd.t,@"^Time$",RegexOptions.IgnoreCase)&&wd.x>w*.51&&wd.y<h*.51);
   Word wishHead=nameHead==null?null:words.Find(wd=>Regex.IsMatch(wd.t,@"^Wish$",RegexOptions.IgnoreCase)&&wd.x>nameHead.x+nameHead.w&&Math.Abs(wd.y-nameHead.y)<nameHead.h);
   Word itemHead=nameHead==null?null:words.Find(wd=>Regex.IsMatch(wd.t,@"^Item$",RegexOptions.IgnoreCase)&&wd.x<nameHead.x&&wd.x>nameHead.x-w*.095&&Math.Abs(wd.y-nameHead.y)<nameHead.h);
   int nameCentre=itemHead==null?0:(itemHead.x+nameHead.x+nameHead.w)/2;
   int nameRadius=wishHead==null?0:(int)((wishHead.x+wishHead.w-nameCentre)*.47);
   bool grid=timeHead!=null&&itemHead!=null&&wishHead!=null&&nameRadius>w*.044&&nameRadius<w*.112;
   int rowStep=(int)(h*.091);
   for(int k=1;k<anchors.Count;k++){
    int delta=anchors[k].y-anchors[k-1].y;
    if(delta>=h*.047&&delta<rowStep)rowStep=delta;
   }
   foreach(var word in anchors){
    if(lines.Count>=8||word.y-previous<Math.Max(9,word.h/2))continue;
    previous=word.y;
    int pad=Math.Max(8,(int)(word.h*.8));
    var part=Rectangle.Intersect(new Rectangle(0,0,w,h),new Rectangle(0,word.y-pad,w,word.h+pad*2));
    if(part.IsEmpty)continue;
    using(var crop=b.Clone(part,PixelFormat.Format32bppArgb)){
     var value=Recognize(crop).Replace("\n"," ");
     if(!Regex.IsMatch(value,@"\d\s*:\s*\d\d\s*:\s*\d\d")){
      var right=Rectangle.Intersect(new Rectangle(0,0,w,h),new Rectangle(Math.Max(0,word.x-9),part.Y,w,part.Height));
      using(var tail=b.Clone(right,PixelFormat.Format32bppArgb))
      using(var resized=new Bitmap(tail,Math.Max(1,tail.Width*3/4),Math.Max(1,tail.Height*3/4))){
       const string pattern=@"\b(?:[01]?\d|2[0-3])\s*:\s*[0-5]\d\s*:\s*[0-5]\d\b";
       var time=Regex.Match(Recognize(resized),pattern);
       // Isolate the time without the repeated date. Never copy a neighbouring pull's timestamp.
       if(!time.Success){
        int x=Math.Max(0,word.x+word.w-2);
        var box=Rectangle.Intersect(new Rectangle(0,0,w,h),new Rectangle(x,word.y-pad*2,word.w*2,word.h+pad*4));
        if(box.Width>10&&box.Height>10)using(var stamp=b.Clone(box,PixelFormat.Format32bppArgb)){
         time=Regex.Match(Recognize(stamp),pattern);
         if(!time.Success)using(var large=new Bitmap(stamp,Math.Min(1200,stamp.Width*2),Math.Min(800,stamp.Height*2)))
          time=Regex.Match(Recognize(large),pattern);
        }
       }
       if(time.Success){
        var day=Regex.Match(value,@"\b20\d\d\s*[-./–—]\s*\d{1,2}\s*[-./–—]\s*\d{1,2}\b");
        if(day.Success)value=value.Substring(0,day.Index+day.Length)+" "+time.Value;
       }
      }
     }
     // A wrapped Character Event Wish can end up between the name and the date.
     // Re-read the name and timestamp separately without borrowing adjacent pixels.
     string item="",stampText="",preview="",clock="";
     if(grid&&word.x>nameCentre+nameRadius*2&&word.y>nameHead.y+nameHead.h){
      int anchorY=word.y+word.h/2,cy=anchorY,half=Math.Max(word.h/2+3,(int)(rowStep*.49));
      // The date can sit ABOVE the clock. Item Type is a single, vertically centred word.
      var typeCell=words.Find(t=>t.x+t.w<nameCentre-nameRadius&&
       Math.Abs(t.y+t.h/2-anchorY)<rowStep*.37&&Regex.IsMatch(t.t,@"^(Weapon|Character)$",RegexOptions.IgnoreCase));
      if(typeCell!=null)cy=typeCell.y+typeCell.h/2;
      item=ReadCell(b,new Rectangle(nameCentre-nameRadius,cy-half,2*nameRadius,2*half),760);
      var received=words.Find(t=>t.x>timeHead.x&&Math.Abs(t.y-timeHead.y)<timeHead.h&&Regex.IsMatch(t.t,@"^Received$",RegexOptions.IgnoreCase));
      int tx=received==null?word.x:(timeHead.x+received.x+received.w)/2;
      int x=Math.Max(0,Math.Min(word.x-Math.Max(9,word.h),tx-(int)(w*.103)));
      int end=Math.Min(w,received==null?word.x+(int)(w*.25):tx+(int)(w*.107));
      stampText=ReadCell(b,new Rectangle(x,cy-half,end-x,2*half),1000);
      // A separate line is sometimes centred further left than the date itself.
      if(!Regex.IsMatch(stampText,@"\d\s*:\s*\d\d\s*:\s*\d\d")){
       int cut=word.y+word.h, bottom=Math.Min(cy+half,anchorY+(int)(rowStep*.73));
       if(typeCell==null)bottom=anchorY+(int)(rowStep*.71);
       if(bottom-cut>word.h*.85){
        string second=ReadCell(b,new Rectangle(x,cut,end-x,bottom-cut),880);
        if(Regex.IsMatch(second,@"^\s*\d{1,2}\s*:\s*\d\s*\d\s*:\s*\d\s*\d\s*$"))
         stampText=word.t+" "+second;
       }
      }
      var r=Rectangle.Intersect(new Rectangle(0,0,w,h),new Rectangle(x,cy-half,end-x,2*half));
      if(r.Width>0&&r.Height>0){
       // The parser can reject a seemingly complete OCR result. Keep this
       // row's own crop available even when native OCR saw a clock.
       preview=TimePreview(b,r);
       if(!Regex.IsMatch(stampText,@"\b20\d\d[-./]\d\d[-./]\d\d\s+(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d\b"))
        clock=ReadClock(b,r,word);
      }
     }
     lines.Add(new {y=word.y,text=value,item=item,stamp=stampText,clock=clock,preview=preview});
    }
   }
   string next=null;
   pendingPage=null;
   if(game!=IntPtr.Zero&&lines.Count>0&&GetForegroundWindow()==game&&!NextButton(src).IsEmpty){
    pendingPage=new PageFrame(src,game,origin);next=pendingPage.token;
   }
   int page=0;
   foreach(var item in words){
    if(item.y<h*.81||Math.Abs(item.x+item.w/2-w/2)>w*.055||!Regex.IsMatch(item.t,"^[1-9][0-9]{0,3}$"))continue;
    if(page!=0){page=0;break;}page=Int32.Parse(item.t);
   }
   Send(new {width=w,height=h,words=words,lines=lines,page=page,next=next,reason=lines.Count==0?"dates":null,capture=graphicsUsed?"WGC":"GDI"});
  }
 }
 static int ReadWish(string mode){
  try{
   if(mode=="--wish-window"||mode=="--wish-next"||mode=="--wallet"){
    var expected=mode=="--wish-next"?Console.ReadLine():null;
    if(Down(27)){Send(new {cancelled=true});return 0;}
    InitDpi();
    IntPtr w=GetForegroundWindow();RECT r;var loc=new Point();
    if(!GameWindow(w)||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.right<640||r.bottom<360||r.right>10000||r.bottom>6000){Send(new {waiting=true,reason="focus"});return 0;}
    int width=Math.Min(r.right,(int)(r.bottom*1.82));
    // Read only the central table area of the game chosen by the user. Exclude the UID and outer desktop.
    var a=new Rectangle(loc.X+(r.right-width)/2+width/18,loc.Y+r.bottom/9,width*8/9,r.bottom*7/9);
    if(mode=="--wallet")a=new Rectangle(loc.X+r.right-width*34/100,loc.Y,width*34/100,Math.Max(40,r.bottom/10));
    if(!SystemInformation.VirtualScreen.Contains(a)||GetForegroundWindow()!=w){Send(new {waiting=true});return 0;}
    using(var b=new Bitmap(a.Width,a.Height)){
     var client=new Rectangle(loc.X,loc.Y,r.right,r.bottom);bool used=false;
     if(!WishPixels(w,client,a,b,out used)){Send(new {waiting=true,reason="focus"});return 0;}
     if(GetForegroundWindow()!=w){Send(new {waiting=true,reason="focus"});return 0;}
     if(mode=="--wallet"){
      if(used&&Empty22(b)&&GetForegroundWindow()==w&&SystemInformation.VirtualScreen.Contains(a)){
       using(var g=Graphics.FromImage(b))g.CopyFromScreen(a.Location,Point.Empty,a.Size,CopyPixelOperation.SourceCopy);
       if(GetForegroundWindow()!=w){Send(new {waiting=true,reason="focus"});return 0;}
      }
      Wallet(b);
     }
     else if(mode=="--wish-next"){string why=NextPage(w,client,a,b,expected);Send(new {advanced=why=="",reason=why});}
     else ReadHistory(b,w,a.Location,used);
    }
   }else if(mode=="--wallet-sample"){
    using(var b=new Bitmap(680,108))using(var g=Graphics.FromImage(b))using(var f=new Font("Segoe UI",30,FontStyle.Bold,GraphicsUnit.Pixel)){
     g.Clear(Color.FromArgb(30,34,56));g.DrawString("12530",f,Brushes.White,150,30);g.DrawString("27",f,Brushes.White,410,30);
     Wallet(b,true);
    }
   }else if(mode=="--wish-sample"){
    using(var b=new Bitmap(1500,790))using(var g=Graphics.FromImage(b))using(var f=new Font("Segoe UI",22,FontStyle.Bold,GraphicsUnit.Pixel)){
     g.Clear(Color.FromArgb(247,243,235));
     var names=new[]{"Slingshot","Debate Club","Debate Club","Fischl (4-Star)","Eula (5-Star)"};
     for(int i=-1;i<5;i++){
      int y=125+i*90;
      g.DrawString(i<0?"Item Type":i<3?"Weapon":"Character",f,Brushes.DimGray,40,y);
      g.DrawString(i<0?"Item Name":names[i],f,i==3?Brushes.DarkOrchid:i==4?Brushes.DarkGoldenrod:Brushes.DimGray,300,y);
      g.DrawString(i<0?"Wish Type":"Character Event Wish",f,Brushes.DimGray,680,y);
      g.DrawString(i<0?"Time Received":"2026-10-28 15:23:1"+(i<3?"7":"6"),f,Brushes.DimGray,1080,y);
     }
     ReadHistory(b);
    }
   }else{
    var data=Console.ReadLine();if(data==null||data.Length>460000)return 2;
    using(var ms=new MemoryStream(Convert.FromBase64String(data)))using(var b=new Bitmap(ms)){
     if(b.Width>2200||b.Height>2200||b.Width<160||b.Height<24)return 3;
     if(mode!="--wallet-image"&&(b.Width<250||b.Height<160))return 3;
     if(mode=="--wallet-image"){
      int span=Math.Min(b.Width,(int)(b.Height*1.82));
      var area=(mode=="--wallet-image"&&b.Width>b.Height*2.35)?new Rectangle(0,0,b.Width,b.Height):new Rectangle(b.Width-span*34/100,0,span*34/100,b.Height/10);
      using(var band=b.Clone(area,PixelFormat.Format32bppArgb))Wallet(band);
     }else ReadHistory(b);
    }
   }
   return 0;
  }catch{Send(new {error="OCR"});return 4;}
 }
 static int TestOverlay(bool display){
  InitDpi();Application.EnableVisualStyles();
  using(var form=new AtlasLive()){
   form.demo=true;form.Bounds=new Rectangle(0,0,800,540);
   form.hud="Teyvat Atlas · Test překrytí\nRadar a navigace jsou aktivní";
   form.dock=new int[]{50,50,53};
   if(!form.HasContent())return 21;
   using(var sample=new Bitmap(800,540))using(var g=Graphics.FromImage(sample)){
    form.OnPaint(new PaintEventArgs(g,form.ClientRectangle));
    var at=form.RadarBox();
    if(sample.GetPixel(at.X+1,at.Bottom+3).A==0)return 22;
   }
   form.radar=new Bitmap(336,336);
   using(var g=Graphics.FromImage(form.radar))using(var f=new Font("Segoe UI",21,FontStyle.Bold)){
    g.Clear(Color.FromArgb(21,27,51));g.SmoothingMode=SmoothingMode.AntiAlias;
    for(int r=36;r<=144;r+=36)g.DrawEllipse(Pens.CadetBlue,168-r,168-r,r*2,r*2);
    g.DrawLine(Pens.Wheat,168,24,168,312);g.DrawLine(Pens.Wheat,24,168,312,168);
    g.FillPolygon(Brushes.PaleTurquoise,new[]{new Point(168,117),new Point(194,204),new Point(168,188),new Point(142,204)});
    g.DrawString("LIVE",f,Brushes.Wheat,132,54);
   }
   if(display){
    var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
    form.Bounds=new Rectangle(screen.Right-365,screen.Bottom-440,360,430);
    var timer=new System.Windows.Forms.Timer{Interval=4200};
    timer.Tick+=delegate{timer.Stop();form.Close();};
    form.Shown+=delegate{timer.Start();};
    Application.Run(form);timer.Dispose();
   }
   Send(new {ok=true,mode="overlay131"});return 0;
  }
 }
 // One local stdin channel per scanning session. Frames never persist on disk.
 // Archive scans never send input. Discard the UID strip before OCR.
 static IntPtr archiveWindow231;
 static string archiveKey231;
 static readonly Stopwatch archiveAge231=new Stopwatch();
 static string Page231(List<Word> words,int width,int h){
  StringBuilder top=new StringBuilder(),region=new StringBuilder(),body=new StringBuilder();
  foreach(Word word in words){
   string t=Regex.Replace(word.t.ToLowerInvariant(),"[^a-z0-9]","");
   if(word.y<h*.10){
    top.Append(t);
    if(word.x>width*.42&&word.x<width*.64)region.Append(t);
   }else if(word.x>width*.52&&word.y<h*.90)body.Append(t);
  }
  string head=top.ToString();
  if(head.Contains("travel"+"log")&&Regex.IsMatch(region.ToString(),"^(mondstadt|liyue|inazuma|sumeru|fontaine|natlan|nodkrai|snezhnaya)$"))return "T"+region.ToString();
  if(head.Contains("completionprogress")&&Regex.IsMatch(body.ToString(),"claimed|notachieved|completed"))return "R"+body.ToString();
  return "";
 }
 static bool OverArrow231(Bitmap b,Point at){
  double h=b.Height/.94;
  int x=(int)Math.Round(b.Width*.5+.2694*h),y=(int)Math.Round(h*.044),r=(int)Math.Max(6,h*.014);
  if(x+r>=b.Width||x<r||Math.Abs(x-at.X)>r||Math.Abs(y-at.Y)>r)return false;
  int lit=0,edge=0;
  for(int j=-r;j<=r;j++)for(int i=-r;i<=r;i++){
   Color c=b.GetPixel(x+i,y+j);
   if(Math.Min(c.R,Math.Min(c.G,c.B))<218)continue;
   if(i*i+j*j<=r*r)lit++;else edge++;
  }
  return lit>r*r*.18&&lit<r*r*2.7&&edge<r*r*.46;
 }
 static bool ArchiveTarget231(string key,Bitmap b,Point pt){
  if(key.StartsWith("T"))return OverArrow231(b,pt);
  return key.StartsWith("R")&&pt.X>b.Width*.55&&pt.X<b.Width*.94&&pt.Y>b.Height*.15&&pt.Y<b.Height*.87;
 }
 static int ReadArchive23(bool advance=false){
  try{
   InitDpi();var w=GetForegroundWindow();RECT r;var loc=new Point();
   if(Down(27)){archiveKey231=null;Send(new {cancelled=true});return 0;}
   if(!GameWindow(w)||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.right<640||r.bottom<360||r.right>10000||r.bottom>6000){Send(new {waiting=true,reason="focus"});return 0;}
   var client=new Rectangle(loc.X,loc.Y,r.right,r.bottom);
   var crop=new Rectangle(loc.X,loc.Y,r.right,(int)(r.bottom*.94));
   Point before=Point.Empty;
   if(advance&&(w!=archiveWindow231||String.IsNullOrEmpty(archiveKey231)||archiveAge231.ElapsedMilliseconds>3500||!GetCursorPos(out before)||WindowFromPoint(before)!=w)){
    archiveKey231=null;Send(new {advanced=false,reason="focus"});return 0;
   }
   using(var b=new Bitmap(crop.Width,crop.Height)){
    bool used;
    if(!WishPixels(w,client,crop,b,out used)||Empty22(b)||GetForegroundWindow()!=w){Send(new {waiting=true,reason="blank"});return 0;}
    return ArchivePage23(b,w,advance,loc,before);
   }
  }catch{Send(new {error="OCR"});return 4;}
 }
 // A broken green ring and a check on a pale caption. Test both the
 // positive strokes and their empty spaces, independently of zoom and HDR.
 static List<int[]> ArchiveMarks23(Bitmap b){
  int w=b.Width,h=b.Height;
  var result=new List<int[]>();var bits=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  var raw=new byte[bits.Stride*h];try{Marshal.Copy(bits.Scan0,raw,0,raw.Length);}finally{b.UnlockBits(bits);}
  var mask=new byte[w*h];int min=Math.Max(10,h/76),max=Math.Min(95,h/16);
  for(int y=1;y<h-1;y++)for(int x=1,p=y*bits.Stride+4;x<w-1;x++,p+=4){
   int g=raw[p+1],r=raw[p+2],blue=raw[p];
   if(g>=147&&g-r>=-5&&g-blue>=47&&r-blue>=8&&g-r<(g-blue)*.82)mask[y*w+x]=1;
  }
  var queue=new int[w*h];var boxes=new List<Rectangle>();
  for(int pos=w;pos<mask.Length-w&&result.Count<250;pos++){
   if(mask[pos]!=1)continue;
   queue[0]=pos;mask[pos]=2;int count=1,x0=w,x1=0,y0=h,y1=0;
   for(int i=0;i<count;i++){
    int p=queue[i],x=p%w,y=p/w;x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
    for(int row=p-w;row<=p+w;row+=w)for(int j=row-1;j<=row+1;j++)if(mask[j]==1){mask[j]=2;queue[count++]=j;}
   }
   int d=y1-y0+1;
   if(y0<h/10||d<min||d>max||x1-x0<d*.69||x1-x0>d*1.14||count<d*d*.11||count>d*d*.62||x0+d>=w)continue;
   int light=0;for(int y=y0;y<=y1;y++)for(int x=x0;x<x0+d;x++){
    int p=y*bits.Stride+x*4;if(raw[p+1]>189&&raw[p+2]>175&&raw[p]>175)light++;
   }
   if(light<d*d*.43)continue;
   int ring=0,stroke=0,clear=0;
   for(int i=0;i<12;i++){
    double ang=(i+2)*Math.PI*2/15;
    if(Ink23(mask,w,x0,y0,d,.50+.426*Math.Cos(ang),.50+.426*Math.Sin(ang)))ring++;
   }
   for(int i=0;i<=6;i++){
    if(Ink23(mask,w,x0,y0,d,.54+i*.063,.64-i*.061))stroke++;
    if(!Ink23(mask,w,x0,y0,d,.28+i*.056,.28))clear++;
   }
   if(ring>=8&&stroke>=5&&clear>=3&&Ink23(mask,w,x0,y0,d,.38,.48)&&!Ink23(mask,w,x0,y0,d,.31,.67)){
    result.Add(new int[]{x0+d/2,y0+d/2,1});
    boxes.Add(new Rectangle(x0-1,y0-1,d+2,d+2));
   }
  }
  // The icon can touch the final word and OCR may turn it into a letter.
  if(boxes.Count>0)using(var g=Graphics.FromImage(b))g.FillRectangles(Brushes.White,boxes.ToArray());
  return result;
 }
 static bool Ink23(byte[] mask,int w,int x,int y,int d,double fx,double fy){
  int a=x+(int)(fx*d),b=y+(int)(fy*d),r=Math.Max(1,d/25);
  for(int i=Math.Max(y,b-r);i<=Math.Min(y+d-1,b+r);i++)
   for(int j=Math.Max(x,a-r);j<=Math.Min(x+d-1,a+r);j++)if(mask[i*w+j]!=0)return true;
  return false;
 }
 static int ArchivePage23(Bitmap b,IntPtr w,bool advance=false,Point origin=default(Point),Point before=default(Point)){
  double k=Math.Min(2,Math.Min(2560.0/b.Width,1500.0/b.Height));
  using(var scaled=new Bitmap((int)Math.Round(b.Width*k),(int)Math.Round(b.Height*k))){
   using(var g=Graphics.FromImage(scaled)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,new Rectangle(Point.Empty,scaled.Size));}
   var words=new List<Word>();var marks=advance?new List<int[]>():ArchiveMarks23(scaled);
   Recognize(scaled,words);
   if(w!=IntPtr.Zero&&(GetForegroundWindow()!=w||Down(27))){Send(new {cancelled=true});return 0;}
   string key=w==IntPtr.Zero?"":Page231(words,scaled.Width,scaled.Height);
   if(advance){
    string previous=archiveKey231;archiveKey231=null;
    var pt=new Point(before.X-origin.X,before.Y-origin.Y);
    Point now,check=new Point();
    if(key==""||key!=previous||!ArchiveTarget231(key,b,pt)||archiveAge231.ElapsedMilliseconds>4500||
      !ClientToScreen(w,ref check)||check!=origin||!GetCursorPos(out now)||now!=before||WindowFromPoint(now)!=w||
      Down(1)||Down(2)||Down(16)||Down(17)||Down(18)||Down(27)||!GameWindow(w)||GetForegroundWindow()!=w){
     Send(new {advanced=false,reason="changed"});return 0;
    }
    MouseInput wheel=MouseButton(0x0800);wheel.mouse.data=unchecked((uint)-240);
    MouseInput[] events=key[0]=='T'?new[]{MouseButton(2),MouseButton(4)}:new[]{wheel};
    bool sent=SendInput((uint)events.Length,events,Marshal.SizeOf(typeof(MouseInput)))==events.Length;
    Send(new {advanced=sent,reason=sent?"":"input"});return 0;
   }
   bool stable=key!=""&&key==archiveKey231&&w==archiveWindow231&&archiveAge231.ElapsedMilliseconds<4400;
   archiveKey231=key;archiveWindow231=w;archiveAge231.Restart();
   Send(new {width=scaled.Width,height=scaled.Height,words=words,marks=marks,nav=stable?key.Substring(0,1):""});
   return 0;
  }
 }
 static IntPtr lastQuestWin22;
 static string lastPage22;
 static readonly Stopwatch pageAge22=new Stopwatch();
 static int ReadQuest22(bool scroll){
  string previous=lastPage22;lastPage22=null;
  try{
   InitDpi();
   if(Down(27)){Send(new {cancelled=true});return 0;}
   var w=GetForegroundWindow();RECT r;var loc=new Point();
   if(!GameWindow(w)||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.right<640||r.bottom<360||r.right>10000||r.bottom>6000){Send(new {waiting=true,reason="focus"});return 0;}
   var client=new Rectangle(loc.X,loc.Y,r.right,r.bottom);
   // Include the bottom-left Quest Overview button. Exclude the UID on the right.
   var a=new Rectangle(loc.X,loc.Y,(int)(r.right*.83),r.bottom);
   var list=new Rectangle(loc.X+r.right/35,loc.Y+r.bottom/6,(int)(r.right*.31),(int)(r.bottom*.66));
   Point before=Point.Empty;
   if(scroll&&(previous==null||w!=lastQuestWin22||pageAge22.ElapsedMilliseconds>3500||!GetCursorPos(out before)||!list.Contains(before)||WindowFromPoint(before)!=w)){
    Send(new {advanced=false,reason="cursor"});return 0;
   }
   using(var b=new Bitmap(a.Width,a.Height)){
    bool used;
    if(!WishPixels(w,client,a,b,out used)||Empty22(b)){Send(new {waiting=true,reason="blank"});return 0;}
    double k=Math.Min(1.7,2100.0/b.Width);
    using(var scaled=new Bitmap((int)(b.Width*k),(int)(b.Height*k))){
     using(var g=Graphics.FromImage(scaled)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,new Rectangle(Point.Empty,scaled.Size));}
     string page=Recognize(scaled);
     // Never use a generic "Navigation" label as permission to scroll.
     bool ready=Regex.IsMatch(page,@"(?im)^\W*(?:in\s+progress|quests|archon quests?|world quests?|story quests?|travel log|commission quests?|quest overview)\b",RegexOptions.IgnoreCase);
     if(Down(27)||w!=GetForegroundWindow()){Send(new {cancelled=true});return 0;}
     if(!scroll){
      if(ready){lastPage22=page;lastQuestWin22=w;pageAge22.Restart();}
      Send(new {page=page.Length<12000?page:"",ready=ready});return 0;
     }
     Point at;
     if(!ready||previous!=page||pageAge22.ElapsedMilliseconds>5000||!GetCursorPos(out at)||!list.Contains(at)||Math.Abs(at.X-before.X)>5||Math.Abs(at.Y-before.Y)>5||WindowFromPoint(at)!=w||!GameWindow(w)||Down(1)||Down(2)||Down(17)||Down(18)||Down(27)||w!=GetForegroundWindow()){
      Send(new {advanced=false,reason="changed"});return 0;
     }
     MouseInput wheelEvent=MouseButton(0x0800);wheelEvent.mouse.data=unchecked((uint)-240);
     bool sent=SendInput(1,new[]{wheelEvent},Marshal.SizeOf(typeof(MouseInput)))==1;
     Send(new {advanced=sent});return 0;
    }
   }
  }catch{Send(new {error="OCR"});return 4;}
 }
 static int ScanLoop(){
  var original=Console.In;
  try{
   using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)){
    for(string line;(line=input.ReadLine())!=null;){
     int k=line.IndexOf('|');if(k<1||k>24||line.Length>460030){Send(new {error="OCR"});continue;}
     string mode=line.Substring(0,k);
     if(mode!="--quest-advance"&&mode!="--quest-photo"&&mode!="--quest-archive"&&mode!="--quest-window"&&mode!="--quest-scroll"&&mode!="--ocr"&&mode!="--wish-window"&&mode!="--wish-image"&&mode!="--wish-next"&&mode!="--wallet"&&mode!="--wallet-image"&&mode!="--wish-sample"&&mode!="--wallet-sample"){
      Send(new {error="OCR"});continue;
     }
     using(var body=new StringReader(line.Substring(k+1)+"\n")){
      Console.SetIn(body);
      int status=mode=="--quest-photo"?ReadOCR(true):mode=="--quest-advance"?ReadArchive23(true):mode=="--quest-archive"?ReadArchive23():mode.StartsWith("--quest-")?ReadQuest22(mode=="--quest-scroll"):mode=="--ocr"?ReadOCR():ReadWish(mode);
      if(status==2||status==3)Send(new {error="OCR"});
      if(status!=0)engine=null;
      Console.SetIn(original);
     }
    }
   }
  }finally{EndWishCapture();Console.SetIn(original);engine=null;}
  return 0;
 }
 [STAThread] static int Main(string[] args){
  if(args.Length==1&&args[0]=="--tcg-image")return InspectDuel();
  if(args.Length==1&&args[0]=="--tcg-check")return CardPanel.Check();
  if(args.Length==1&&args[0]=="--tcg-preview"){
   try{InitDpi();return CardPanel.Preview();}catch{return 4;}
  }
  if(args.Length==1&&args[0]=="--tcg"){
   InitDpi();using(var panel=new CardPanel())panel.Run();return 0;
  }
  if(args.Length==1&&args[0]=="--match16"){try{using(var match=new Native16(true))return match.Run();}catch{return 16;}}
  if(args.Length==1&&args[0]=="--check16"){
   try{using(var match=new Native16(true))using(var cap=new Native16(false)){cap.Reset();if(!cap.CheckHDR())return 17;Send(new {native=true,hdrCurve=true,mode="atlas160",helper="gh514-fsm",hybrid="gh-cv-514",worldCV="gh-world-514"});return 0;}}
   catch(Exception e){Console.Error.WriteLine(e.Message);return 16;}
  }
  if(args.Length==1&&args[0]=="--scan-session")return ScanLoop();
  if(args.Length==1&&args[0]=="--check14"){int code=Check14();if(code==0)code=CheckCircle();Send(new {mode="atlas140",code=code});return code;}
  if(args.Length==1&&(args[0]=="--wallet"||args[0]=="--wallet-image"||args[0]=="--wallet-sample"||args[0]=="--wish-next"||args[0]=="--wish-window"||args[0]=="--wish-image"||args[0]=="--wish-sample")){try{return ReadWish(args[0]);}finally{EndWishCapture();}}
  if(args.Length==1&&(args[0]=="--overlay-check"||args[0]=="--overlay-demo"))return TestOverlay(args[0]=="--overlay-demo");
  if(args.Length==1&&args[0]=="--ocr")return ReadOCR();
  if(args.Length==1&&args[0]=="--ocr-test"){
   using(var b=new Bitmap(700,96))using(var g=Graphics.FromImage(b))using(var font=new Font("Arial",32,FontStyle.Bold)){
    g.Clear(Color.White);g.DrawString("Mora 12345",font,Brushes.Black,12,12);
    Send(new {text=Recognize(b)});return 0;
   }
  }
  if(args.Length==1&&args[0]=="--check"){
   if(Area(new Rectangle(0,0,1920,1080),new double[]{156,135,190},true).Width!=562)return 2;
   using(var b=new Bitmap(112,112)){using(var g=Graphics.FromImage(b))g.Clear(Color.White);if(Gray(b)[13]!=255)return 3;}
   if(Area(new Rectangle(0,0,1920,1080),null,false,"desktop")!=new Rectangle(59,15,218,218))return 4;
   if(Area(new Rectangle(0,0,2560,1080),null,false,"gamepad")!=new Rectangle(189,45,182,182))return 5;
   if(Area(new Rectangle(0,0,1440,1080),null,false,"desktop").Width!=164)return 6;
   foreach(int n in new int[]{15,23,31,46}){
    var finder=new ZoomProbe(n,92);
    using(var b=new Bitmap(92,118)){
     using(var g=Graphics.FromImage(b))g.Clear(Color.White);
     if(finder.Matches(b))return 7;
     using(var g=Graphics.FromImage(b))using(var t=Pattern(n))g.DrawImageUnscaled(t,17,40);
     if(!finder.Matches(b))return 8;
    }
   }
   using(var b=new Bitmap(112,112)){
    var bits=new byte[112*112];
    b.SetPixel(0,0,Color.White);b.SetPixel(1,0,Color.FromArgb(78,159,156));Gray(b,bits);
    if(bits[0]!=5||bits[1]!=2)return 9;
   }
   using(var probeCV=new Native16(true))
   using(var strip=new Bitmap(141,286)){
    var rect=new Rectangle(0,0,2560,1440);
    using(var g=Graphics.FromImage(strip))g.Clear(Color.White);
    if(probeCV.ReadSlider(strip,rect,24,577,2)!=0)return 21;
    using(var g=Graphics.FromImage(strip))using(var t=Pattern(31))g.DrawImageUnscaled(t,40,127);
    double scale=probeCV.ReadSlider(strip,rect,24,577,2);
    if(!(scale>1.0&&scale<1.24))return 22;
   }
   using(var nativeCone=new Native16(true))
   foreach(int n in new int[]{110,146,218,292}){
    double hdg,confidence,body,bodyQuality;
    var cone=new CameraCone(n);
    using(var b=new Bitmap(n,n)){
     using(var g=Graphics.FromImage(b))g.Clear(Color.DarkSeaGreen);
     if(cone.Read(b).HasValue||nativeCone.Direction(b,-1,out hdg,out confidence,out body,out bodyQuality)!=0)return 10;
     foreach(int yaw in new int[]{0,90,183,277,353}){
      for(int y=0;y<n;y++)for(int x=0;x<n;x++){
       double dx=x+.5-n*.5,dy=y+.5-n*.5;
       double d=(Math.Atan2(dx,-dy)*180/Math.PI-yaw+540)%360-180;
       double alpha=Math.Abs(d)<45?Math.Max(0,.32-.46*Math.Sqrt(dx*dx+dy*dy)/n):0;
       b.SetPixel(x,y,Color.FromArgb(65+(int)(190*alpha),130+(int)(125*alpha),94+(int)(161*alpha)));
      }
      if(nativeCone.Direction(b,-1,out hdg,out confidence,out body,out bodyQuality)==0||Math.Abs((hdg-yaw+540)%360-180)>4||confidence<=0||confidence>1)return 18;
      double? angle=cone.Read(b);
      if(!angle.HasValue||Math.Abs((angle.Value-yaw+540)%360-180)>4)return 11;
     }
    }
   }
   var hdrTest=new byte[112*112];for(int i=0;i<hdrTest.Length;i++)hdrTest[i]=(byte)(80+i%80);
   Contrast(hdrTest);if(hdrTest[0]>20||hdrTest[79]<230||actions.Length!=23)return 13;
   Send(new {ok=true,mode="radar13"});return 0;
  }
  if(args.Length!=1||args[0]!="--live")return 1;
  InitDpi();Application.EnableVisualStyles();Application.Run(new AtlasLive());return 0;
 }
}
