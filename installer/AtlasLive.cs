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
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

// The tracker owns its buffers and live state until the LIVE session ends.
// Stdin is private to this process. No screen data is written to disk.
sealed class Position56 : IDisposable {
 readonly Process child;
 readonly object sync=new object();
 readonly JavaScriptSerializer json=new JavaScriptSerializer();
 readonly Task<bool> warm;
 volatile bool closed;
 public bool Available{get{return !closed;}}
 public bool Ready570{get{return !closed&&warm.IsCompleted&&warm.Status==TaskStatus.RanToCompletion&&warm.Result;}}
 public Position56(bool follow){
  var info=new ProcessStartInfo(Application.ExecutablePath,"--match16"){
   RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false,CreateNoWindow=true
  };
  child=Process.Start(info);
  warm=Task.Run(delegate{
   try{
    var status=Send(Header(0,0,0,0,0,0,follow?2:0,0,-1),null);
    if(status!=null&&status.ContainsKey("ok"))return true;
   }catch{}
   Dispose();return false;
  });
 }
 static int[] Header(int kind,int w,int h,int fw,int fh,long t,int flags,int world,int floor){
  return new[]{40+4*w*h,24,kind,w,h,fw,fh,(int)t,flags,world,floor};
 }
 Dictionary<string,object> Send(int[] head,byte[] pixels){
  lock(sync){
   if(closed)return null;
   var pipe=child.StandardInput.BaseStream;var bytes=new byte[44];
   Buffer.BlockCopy(head,0,bytes,0,44);pipe.Write(bytes,0,bytes.Length);
   if(pixels!=null)pipe.Write(pixels,0,pixels.Length);
   pipe.Flush();
   string line=child.StandardOutput.ReadLine();
   if(String.IsNullOrEmpty(line)||line.Length>8192)throw new IOException();
   return json.Deserialize<Dictionary<string,object>>(line);
  }
 }
 volatile int[] route570;
 int[] applied570;
 public void Route570(int world,int[] hints){
  if(hints==null||hints.Length>16)return;
  var old=route570;bool same=old!=null&&old.Length==hints.Length+1&&old[0]==world;
  if(same){for(int i=0;i<hints.Length;i++)if(hints[i]!=old[i+1]){same=false;break;}}
  if(!same){int[] ids=new int[1+hints.Length];ids[0]=world;hints.CopyTo(ids,1);route570=ids;}
 }
 public async Task<Dictionary<string,object>> Read(Bitmap bmp,int kind,Rectangle rect,long ts,int flags,int world,int floor){
  if(closed||bmp.Width*bmp.Height>6400000)return null;
  try{
   int w=bmp.Width,h=bmp.Height;
   var data=new byte[w*h*4];
   var bits=bmp.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    if(bits.Stride==w*4)Marshal.Copy(bits.Scan0,data,0,data.Length);
    else for(int i=0;i<h;i++)Marshal.Copy(IntPtr.Add(bits.Scan0,i*bits.Stride),data,i*w*4,w*4);
   }finally{bmp.UnlockBits(bits);}
   if(!warm.IsCompleted&&await Task.WhenAny(warm,Task.Delay(2600))!=warm)return null;
   if(!await warm)return null;
   var job=Task.Run(()=>{
    int[] ids=route570;
    if(ids!=null&&ids!=applied570){
     byte[] payload=new byte[4*ids.Length];Buffer.BlockCopy(ids,0,payload,0,payload.Length);
     Send(Header(4,ids.Length,1,0,0,ts,0,0,-1),payload);applied570=ids;
    }
    return Send(Header(kind,w,h,rect.Width,rect.Height,ts,flags,world,floor),data);
   });
   if(await Task.WhenAny(job,Task.Delay(2400))!=job){Dispose();return null;}
   var result=await job;
   if(result!=null&&!result.ContainsKey("error"))return result;
  }catch{Dispose();}
  return null;
 }
 public void Dispose(){
  if(closed)return;
  closed=true;
  try{child.StandardInput.Close();}catch{}
  try{if(!child.HasExited&&!child.WaitForExit(180))child.Kill();}catch{}
  try{child.Dispose();}catch{}
 }
}
internal sealed partial class AtlasLive{
 Position56 position56;
 bool resume56=true;
 int missed561;
 int floor56=-1,world56;
 internal static int ReadText56(IntPtr src,int width,int height,int stride,IntPtr output,int limit){
  if(width<1||height<1||width>4096||height>4096||stride<3*width||limit<1)return 0;
  try{
   using(var img=new Bitmap(width,height,PixelFormat.Format24bppRgb)){
    var bits=img.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
    try{
     var row=new byte[3*width];
     for(int y=0;y<height;y++){
      Marshal.Copy(IntPtr.Add(src,y*stride),row,0,row.Length);
      Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
     }
    }finally{img.UnlockBits(bits);}
    var text=System.Text.Encoding.UTF8.GetBytes(Recognize(img));
    if(text.Length>limit)return 0;
    Marshal.Copy(text,0,output,text.Length);return text.Length;
   }
  }catch{return 0;}
 }
 static Rectangle Hud56(Rectangle win,Rectangle crop){
  double s=Math.Min(win.Width/1920.0,win.Height/1080.0);
  int width=(int)Math.Ceiling((350+Inset(win,s))*s)+3,height=(int)Math.Ceiling(267*s)+3;
  return Rectangle.Intersect(win,Rectangle.Union(crop,new Rectangle(win.X,win.Y,width,height)));
 }
}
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
  public bool wgc {get;set;}public int hz {get;set;}public int floor56 {get;set;}public int world56 {get;set;}public string rotation56 {get;set;}
  public int[] pieces {get;set;}public int[] scale51 {get;set;}
  public bool hold580 {get;set;}public bool sameRadar {get;set;}public bool samePhoto {get;set;}
  public double zoom566 {get;set;}
  public double[] scene563 {get;set;}
  public double[] move565 {get;set;} public int[] hints570 {get;set;} public int source570 {get;set;}
  public double[][] pins565 {get;set;}
  public string[] icons565 {get;set;}
  public string caption563 {get;set;}
  public string kind {get;set;}public string radar {get;set;}public string photo {get;set;}
  public bool discreet {get;set;}public string[] padKeys {get;set;}public bool wheel {get;set;}public int[] dock {get;set;}public bool controller {get;set;}public bool hdr {get;set;}
  public string[] keys {get;set;} public double[] crop {get;set;}
  public string layout {get;set;}public bool autoMap {get;set;}public bool quest {get;set;}public bool loot {get;set;}public string hud {get;set;} public double? turn {get;set;}public int range {get;set;} public bool north {get;set;}
  public double[][] targets52 {get;set;} public double[][] route {get;set;} public bool map {get;set;}public int seq {get;set;}public int world {get;set;}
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
  if(chat570||!wheel||big||!active||!Visible||!InGame())return;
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
 int[] dock={98,96,33};bool hdr,controller,clicked;long lastPad;int chord;
 double rendered,initialTurn;long motionAt;Point mapPress51;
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
  if(!chat570&&controller&&t-lastPad>=45){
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
   if(down&&!clicked){
    Point m;
    mapPress51=GetCursorPos(out m)&&Bounds.Contains(m)?m:Point.Empty;
   }
   // The map crop covers only the middle square. Waypoints on either
   // side are still visible. Reject drags and the Teleport button itself.
   if(!down&&clicked&&!mapPress51.IsEmpty){
    Point m;var a=Area(Bounds,crop,true,layout);
    if(GetCursorPos(out m)&&Bounds.Contains(m)&&Math.Abs(m.X-mapPress51.X)<=6&&Math.Abs(m.Y-mapPress51.Y)<=6){
     if(m.X>Left+Width*.72&&m.Y>Top+Height*.86){Send(new {mapConfirm52=true});mapPress51=Point.Empty;clicked=false;return;}
     if(m.X>Left+Width*.68&&m.Y>Top+Height*.84){mapPress51=Point.Empty;clicked=false;return;}
     double dx=2.0*(m.X-a.Left)/a.Width-1,dy=2.0*(m.Y-a.Top)/a.Height-1;
     Send(new {mapClick=true,dx=dx,dy=dy});
    }
    mapPress51=Point.Empty;
   }
   clicked=down;return;
  }
  if(!Visible)return;
  if(!Independent580()){
   if(view580!=null&&!adjusting){
    if(fallback580.Step(view580,t)){
     rx563=fallback580.x;ry563=fallback580.y;yaw563=fallback580.yaw;body563=fallback580.body;cam563=fallback580.cam;Invalidate(RadarBox());
    }
   }else if(Advance563(t))Invalidate(RadarBox());
  }
  var dt=t-motionAt;
  if(dt>195)return;
  double u=Math.Min(1,dt/Math.Max(16.0,frameMs*1.05));
  if(turn.HasValue){
   rendered=initialTurn+(((turn.Value-initialTurn)%360+540)%360-180)*u*(2-u);
   if(layers[2]!=null&&layers[2].Visible)layers[2].Invalidate();
   Invalidate(new Rectangle(Width/2-110,(int)(Height*.18)-36,220,108));
  }

 }
 int[] scale51={85,90,90};
 static int LayerScale51(int[] values,int index){
  return values==null||index>=values.Length?100:Math.Max(65,Math.Min(125,values[index]));
 }
 Rectangle RadarBox(){
  int size=Math.Max(132,Math.Min(700,Math.Min(Height-82,Height*Math.Min(60,Math.Max(18,dock[2]))/100)));
  size=Math.Max(132,Math.Min(Math.Min(700,Math.Min(Width,Height-82)),(int)Math.Round(size*LayerScale51(scale51,0)/100.0)));
  int x=(Width-size)*dock[0]/100,y=Math.Max(0,Height-size-70)*dock[1]/100;
  return new Rectangle(x,y,size,size);
 }
 void PaintRadar(Graphics g,Rectangle dest){
  // The transport image is JPEG. Clip at paint time so the desktop shows
  // through every corner and both frames use the same circular aperture.
  var state=g.Save();
  try{
   using(var rim=new GraphicsPath()){
    float diameter=dest.Width*264f/336f;
    rim.AddEllipse(dest.Left+(dest.Width-diameter)*.5f,dest.Top+(dest.Height-diameter)*.5f,diameter,diameter);
    g.SetClip(rim,CombineMode.Intersect);
    PaintDisk51(g,dest);
   }
  }finally{g.Restore(state);}
 }
 // The terrain texture is north-up and includes an overscan margin.
 // Capture, route logic and collection always use the measured coordinates.
 // Scene fields: x, y, tile x/y, scale, rotation, body, camera, goal x/y,
 // has goal, snap. Angles missing from the detector use -1000.
 double[] scene563;
 int displaySeq566=-1;
 float zoom566=1;
 double[][] waypoints565;
 readonly Bitmap[] symbols565=new Bitmap[2];
 readonly string[] sources565=new string[2];
 void Icons565(string[] pair){
  if(pair==null||pair.Length!=2)return;
  for(int n=0;n<2;n++){
   string data=pair[n];
   if(data==sources565[n])continue;
   Bitmap replacement=null;
   if(!String.IsNullOrEmpty(data)&&data.Length<24000){
    try{
     var b=Convert.FromBase64String(data);
     if(b.Length<32||b[0]!=137||b[1]!=80||b[2]!=78||b[3]!=71||
        b[16]!=0||b[17]!=0||b[18]!=0||b[19]!=48||b[20]!=0||b[21]!=0||b[22]!=0||b[23]!=48)continue;
     using(var ms=new MemoryStream(b))
     using(var im=new Bitmap(ms)){
      if(im.Width==48&&im.Height==48)replacement=new Bitmap(im);
     }
    }catch{continue;}
   }
   if(symbols565[n]!=null)symbols565[n].Dispose();
   symbols565[n]=replacement;sources565[n]=data;
  }
 }
 // Keep the native render loop independent of map decoding and image matching.
 // The 48px sprites include the rim and shadow. Their centres are world pins.
 bool Waypoints565(Graphics g,float k){
  if(waypoints565==null)return false;
  bool selected=false;
  double[] nearest=null;double near2=44*44;
  foreach(var mark in waypoints565){
   if(mark==null||mark.Length!=6||mark[3]<=0||mark[5]>0)continue;
   double dx=(mark[0]-rx563)*k,dy=(mark[1]-ry563)*k;
   if(dx*dx+dy*dy<near2){nearest=mark;near2=dx*dx+dy*dy;}
  }
  foreach(var p in waypoints565){
   if(p==null||p.Length!=6||p[2]!=2&&p[2]!=3)continue;
   float x=(float)((p[0]-rx563)*k),y=(float)((p[1]-ry563)*k),r2=x*x+y*y;
   if(r2>144*144)continue;
   bool target=p[5]>0;
   if(target&&r2>=16*16&&r2<=114*114)selected=true;
   var save=g.Save();g.TranslateTransform(x,y);g.RotateTransform((float)yaw563);
   // The parent transform already includes the physical radar size and display DPI.
   float radius=(p[2]==2?19f:15f)*zoom566*(target?1.18f:1f);
   if(target||p==nearest){
    float halo=radius+(target?3f:1.5f);
    using(var glow=new SolidBrush(target?Color.FromArgb(110,243,178,42):Color.FromArgb(85,57,212,247)))
     g.FillEllipse(glow,-halo,-halo,halo*2,halo*2);
    using(var line=new Pen(target?Color.Gold:Color.PaleTurquoise,target?2f:1.2f))
     g.DrawEllipse(line,-halo,-halo,halo*2,halo*2);
   }
   var icon=symbols565[(int)p[2]-2];
   if(icon!=null){
    if(p[3]>0||target)g.DrawImage(icon,-radius,-radius,2*radius,2*radius);
    else using(var attr=new ImageAttributes()){
     var cm=new ColorMatrix();cm.Matrix33=.42f;attr.SetColorMatrix(cm);
     int r=(int)Math.Round(radius);
     g.DrawImage(icon,new Rectangle(-r,-r,r*2,r*2),0,0,48,48,GraphicsUnit.Pixel,attr);
    }
   }else{
    g.FillEllipse(Brushes.MidnightBlue,-8,-8,16,16);
    g.DrawEllipse(Pens.Wheat,-8,-8,16,16);
    g.DrawPolygon(Pens.Cyan,new[]{new PointF(0,-6),new PointF(4,0),new PointF(0,6),new PointF(-4,0)});
    if(p[2]==2)g.FillEllipse(Brushes.White,-2,-2,4,4);
   }
   if(p[4]>0){
    float offset=radius*.58f-7;g.TranslateTransform(offset,offset);
    g.FillEllipse(Brushes.MidnightBlue,3,3,8,8);
    g.DrawLines(Pens.White,new[]{new Point(5,6),new Point(7,8),new Point(9,6)});g.TranslateTransform(-offset,-offset);
   }
   if(target&&p[3]<=0){
    using(var font=new Font(FontFamily.GenericSansSerif,9,FontStyle.Bold,GraphicsUnit.Pixel))
    using(var bg=new SolidBrush(Color.FromArgb(218,23,34,52))){
     g.FillRectangle(bg,-23,radius+4,46,13);
     g.DrawString("Jiné patro",font,Brushes.Gold,-23,radius+5);
    }
   }
   g.Restore(save);
  }
  return selected;
 }
 // LIVE 3.0. Only a fresh capture is retained while the previous frame is matching.
 // A render acknowledgement cannot delay the independent capture timer.
 readonly long[] clocks570=new long[64];
 int base570,shown570;
 int motionSource570;bool using580;
 long paintAge570, superseded570, captureFailures570;
 static byte Quality580(Dictionary<string,object> pose){
  object o,flag;
  if(pose==null||!pose.TryGetValue("point",out o))return 0;
  var point=o as Dictionary<string,object>;
  if(point==null||!point.TryGetValue("score",out flag)||Convert.ToDouble(flag)<.75||
    point.TryGetValue("visual561",out flag)&&Object.Equals(flag,true))return 0;
  return (byte)(point.TryGetValue("headingOnly",out flag)&&Object.Equals(flag,true)?1:2);
 }
 int cadence571=16,delay571=16;
 long lastCapture571=-1;
 int epoch571;
 int PrefetchDelay571(){return Math.Max(frameMs,Math.Min(cadence571,33));}
 void Pace571(Dictionary<string,object> pose){
  object number;
  delay571=16;
  if(pose==null||!pose.TryGetValue("delay571",out number))return;
  delay571=Math.Max(16,Math.Min(300,Convert.ToInt32(number)));
  cadence571=delay571<=33?delay571:33;
 }
 static bool Fresh571(long started,long grabbed,long last,long now,int period){
  return started>last&&now>=grabbed&&grabbed>=started&&now-grabbed<=Math.Min(50,period+12)&&now-started<=Math.Min(80,2*period+14);
 }
 bool prefetchedBusy570;
 Shot51 latest570; Rectangle area570; long grabbed570,request570;
 bool Live570(){return position56!=null&&position56.Ready570;}
 void Invalidate570(){
  Reset580();epoch571++;cadence571=delay571=16;lastCapture571=-1;observed571=0;
  base570=seq+1;shown570=motionSource570=0;paintAge570=0;displaySeq566=-1;waiting=false;
  if(latest570!=null){latest570.Dispose();latest570=null;}
 }
 async void PreFetch570(Rectangle rect,Rectangle cropArea,int token,IntPtr w){
  if(prefetchedBusy570||big||!pending51||!Live570())return;
  int epoch=epoch571;prefetchedBusy570=true;
  try{
   while(pending51&&!big&&Current51(token,w,rect)){
    await Task.Delay(PrefetchDelay571());
    if(epoch!=epoch571)break;
    if(!pending51||big||!Current51(token,w,rect))break;
    var start=clock.ElapsedMilliseconds;
    var next=await Screen16(rect,cropArea,start,token);
    if(next==null){captureFailures570++;continue;}
    if(!Current51(token,w,rect)||big||epoch!=epoch571||!pending51||start<=lastCapture571){next.Dispose();superseded570++;break;}
    if(latest570!=null){latest570.Dispose();superseded570++;}
    latest570=next;area570=cropArea;grabbed570=clock.ElapsedMilliseconds;request570=start;
   }
  }catch{captureFailures570++;}finally{prefetchedBusy570=false;}
 }
 Shot51 Take570(Rectangle r,long now){
  var value=latest570;latest570=null;
  if(value==null)return null;
  if(r==area570&&Fresh571(request570,grabbed570,lastCapture571,now,PrefetchDelay571()))return value;
  superseded570++;
  value.Dispose();return null;
 }
 bool Accept570(int n,long now){
  return n>=base570&&n>shown570&&n<=seq&&seq-n<64&&now-clocks570[n%64]<=(big?750:350);
 }
 readonly object chatGuard570=new object(); Native16 chatEngine570; bool chatClosed570;
 bool chat570,chatBusy570;
 long nextChat570;
 int chatSeen570;
 readonly Lane51 chatLane570=new Lane51();
 void ClearChat570(){
  if(chat570&&active){chat570=false;Bind();}
  chat570=false;chatSeen570=0;nextChat570=0;
 }
 async void Chat570(Rectangle rect,long now){
  if(chatBusy570||big||now<nextChat570||!active||!Live570())return;
  nextChat570=now+200;chatBusy570=true;
  var w=game;int token=scene51;
  try{
   double scale=Math.Min(rect.Width/2560.0,rect.Height/1440.0);
   int wide=(int)Math.Ceiling(rect.Width*.62);
   int tall=(int)Math.Ceiling(Math.Max(340*scale,rect.Height*.22));
   var box=new Rectangle(rect.X,rect.Bottom-tall,wide,tall);
   if((long)wide*tall>6400000)return;
   using(var snap=await ProbePixels22(chatLane570,rect,box,token)){
    if(snap==null||snap.image==null||!Current51(token,w,rect)||big)return;
    int result=await Task.Run(()=>{lock(chatGuard570){
     if(chatClosed570)return -1;
     if(chatEngine570==null)chatEngine570=new Native16(true);
     return chatEngine570.Chat570(snap.image,rect.Width,rect.Height);
    }});
    if(result<0||!Current51(token,w,rect)||big)return;
    bool open=result==1;
    if(open==chat570){chatSeen570=0;return;}
    if(++chatSeen570<2)return;
    chatSeen570=0;chat570=open;
    if(open){Unbind();chord=0;}else Bind();
    Send(new {chat570=open});
   }
  }catch{nextChat570=clock.ElapsedMilliseconds+1200;}finally{chatBusy570=false;}
 }
 bool Move565(Cmd c){
  var a=c.move565;var v=scene563;
  bool displayed=Live570()?c.seq==displaySeq566&&c.seq>=base570&&c.seq<=seq:waiting?c.seq==displaySeq566&&c.seq==seq-1:c.seq==seq;
  if(v==null||a==null||a.Length!=4||!displayed||c.world!=viewWorld||!active||big||menu221||
     Math.Pow(a[0]-v[0],2)+Math.Pow(a[1]-v[1],2)>=2025||
     (Math.Pow(a[0]-v[2],2)+Math.Pow(a[1]-v[3],2))*v[4]*v[4]>=900)return false;
  if(c.source570>0){
   if(c.source570<=motionSource570||c.source570>seq||seq-c.source570>=64||c.source570<base570){
    late580++;return false;
   }
   motionSource570=c.source570;
  }else if(Live570())return false;
  Sample571(a[0],a[1],v[4],clock.ElapsedMilliseconds,false);
  v[0]=a[0];v[1]=a[1];
  if(a[2]>=0&&a[2]<360)v[6]=a[2];
  if(a[3]>=0&&a[3]<360)v[7]=a[3];
  // Update the independent compass layer from the same world point and
  // camera used by the radar. Never create a target on a preview frame.
  if(turn.HasValue&&v[7]>=0&&(compassNorth||v[10]>0)){
   double dx=v[8]-v[0],dy=v[9]-v[1];
   double desired=compassNorth?0:Math.Atan2(dx,-dy)*180/Math.PI;
   if(!compassNorth)distance=(int)Math.Floor(Math.Sqrt(dx*dx+dy*dy)+.5);
   initialTurn=rendered;motionAt=clock.ElapsedMilliseconds;
   turn=((desired-v[7])%360+540)%360-180;
  }
  hold580=false;Frame580();return true;
 }
 string caption563;
 double rx563,ry563,yaw563,body563,cam563;
 long at563;
 int paints563,tiles563;
 static double Angle563(double from,double to,double alpha){
  if(to< -720||from< -720)return to;
  double delta=((to-from)%360+540)%360-180;
  return Math.Abs(delta)<.15?to:(from+delta*alpha+360)%360;
 }
 double vx570,vy570,px571,py571,speed571;
 long observed571;
 static double Damping571(double speed){
  // Ease small movements, catch up while sprinting. Units are pixels/s on the logical radar.
  double u=Math.Max(0,Math.Min(1,(speed-3)/47));
  return 13.5+16.5*u*u*(3-2*u);
 }
 void Sample571(double x,double y,double k,long time,bool reset){
  long gap=time-observed571;
  if(reset||gap>350||observed571==0){speed571=0;}
  else if(gap<8)return;
  else{
   double d=Math.Sqrt((x-px571)*(x-px571)+(y-py571)*(y-py571))*k;
   double v=Math.Min(110,d*1000/gap);
   speed571+=(v-speed571)*(1-Math.Exp(-gap*(v>speed571?.016:.007)));
  }
  observed571=time;px571=x;py571=y;
 }
 // Exact critical damping, independent of display refresh. Reset at teleports.
 static double Spring570(double x, double target, ref double velocity,double dt,double omega=24){
  double offset=x-target,term=velocity+omega*offset,fall=Math.Exp(-omega*dt);
  double remaining=(offset+term*dt)*fall;
  if(offset*remaining<=0){velocity=0;return target;}
  velocity=(velocity-omega*term*dt)*fall;
  return target+remaining;
 }
 void Target563(double[] next,long now){
  if(next==null||next.Length!=12||next[4]<=0||radar==null){scene563=null;return;}
  if(scene563==null||next[11]>0||now-at563>350||
     Math.Abs(scene563[4]-next[4])>.08*next[4]||
     Math.Pow(rx563-next[0],2)+Math.Pow(ry563-next[1],2)>2025){
   Sample571(next[0],next[1],next[4],now,true);
   vx570=vy570=0;rx563=next[0];ry563=next[1];
   yaw563=next[5];body563=next[6];cam563=next[7];at563=now;
  }else Sample571(next[0],next[1],next[4],now,false);
  scene563=next;
 }
 bool Advance563(long now){
  var s=scene563;
  if(s==null||now<=at563)return false;
  double dt=Math.Min(.05,(now-at563)*.001);at563=now;
  double x=rx563,y=ry563,a=yaw563,b=body563,c=cam563;
  if((Math.Pow(x-s[0],2)+Math.Pow(y-s[1],2))*s[4]*s[4]<.018 && (vx570*vx570+vy570*vy570)*s[4]*s[4]<16){
   rx563=s[0];ry563=s[1];vx570=vy570=0;
  }else{
   double omega=Damping571(speed571);
   rx563=Spring570(x,s[0],ref vx570,dt,omega);
   ry563=Spring570(y,s[1],ref vy570,dt,omega);
  }
  double alpha=1-Math.Exp(-30*dt);
  yaw563=Angle563(a,s[5],alpha);body563=Angle563(b,s[6],alpha);cam563=Angle563(c,s[7],alpha);
  return x!=rx563||y!=ry563||a!=yaw563||b!=body563||c!=cam563;
 }
 void PaintScene563(Graphics g,Rectangle dest){
  var s=scene563;
  paints563++;
  int measured=Math.Max(motionSource570,displaySeq566);
  if(measured>0&&measured>=base570&&seq-measured<64)paintAge570=clock.ElapsedMilliseconds-clocks570[measured%64];
  g.TranslateTransform(dest.Left+dest.Width*.5f,dest.Top+dest.Height*.5f);
  g.ScaleTransform(dest.Width/336f,dest.Height/336f);
  var upright=g.Save();
  g.RotateTransform(-(float)yaw563);
  g.InterpolationMode=InterpolationMode.Bilinear;
  g.PixelOffsetMode=PixelOffsetMode.Half;
  float k=(float)s[4];
  float ox=(float)((s[2]-rx563)*k),oy=(float)((s[3]-ry563)*k);
  // Do not expose a texture edge during a sharp turn at city zoom.
  if(ox*ox+oy*oy>33*33){vx570=vy570=0;rx563=s[0];ry563=s[1];ox=(float)((s[2]-rx563)*k);oy=(float)((s[3]-ry563)*k);}
  g.DrawImage(radar,new RectangleF(ox-168,oy-168,336,336));
  if(cam563>=0){
   using(var fan=new GraphicsPath()){
    fan.AddEllipse(-120,-120,240,240);
    using(var brush=new PathGradientBrush(fan)){
     brush.CenterColor=Color.FromArgb(106,82,229,255);brush.SurroundColors=new[]{Color.FromArgb(0,169,253,255)};
     g.FillPie(brush,-120,-120,240,240,(float)cam563-124,68);
    }
   }
  }
  if(s[10]>0){
   double gx=(s[8]-rx563)*k,gy=(s[9]-ry563)*k,len=Math.Sqrt(gx*gx+gy*gy);
   if(len>38){
    float a=(float)(17/len),b=(float)(Math.Min(92,len-15)/len);
    using(var line=new Pen(Color.FromArgb(218,255,225,155),1.75f)){
     line.DashStyle=DashStyle.Dash;
     g.DrawLine(line,(float)gx*a,(float)gy*a,(float)gx*b,(float)gy*b);
    }
   }
  }
  bool waypointTarget=Waypoints565(g,k);
  using(var ink=new Pen(Color.FromArgb(16,27,49),3))
  using(var cyan=new SolidBrush(Color.FromArgb(100,251,255)))
  using(var gold=new SolidBrush(Color.FromArgb(255,225,155))){
   ink.LineJoin=LineJoin.Round;
   if(s[10]>0&&!waypointTarget){
    var save=g.Save();double x=(s[8]-rx563)*k,y=(s[9]-ry563)*k,d=Math.Sqrt(x*x+y*y);
    g.RotateTransform((float)(Math.Atan2(y,x)*180/Math.PI));g.TranslateTransform((float)Math.Min(105,d),0);
    if(d>114){
     PointF[] triangle={new PointF(10,0),new PointF(-7,-8),new PointF(-4,0),new PointF(-7,8)};
     g.FillPolygon(gold,triangle);g.DrawPolygon(ink,triangle);
    }else if(d>=16){g.FillEllipse(gold,-8,-8,16,16);g.DrawEllipse(ink,-8,-8,16,16);g.FillEllipse(Brushes.White,-3,-3,6,6);}
    else using(var circle=new Pen(gold,3))g.DrawEllipse(circle,-(float)d-15,-15,30,30);
    g.Restore(save);
   }
   if(body563>=0){
    g.RotateTransform((float)body563);
    PointF[] shape={new PointF(0,-10.15f),new PointF(7.35f,5.88f),new PointF(0,3.64f),new PointF(-7.35f,5.88f)};
    g.FillPolygon(cyan,shape);g.DrawPolygon(ink,shape);
   }else{g.FillEllipse(cyan,-7,-7,14,14);g.DrawEllipse(ink,-7,-7,14,14);}
   g.Restore(upright);
   using(var rim=new Pen(Color.FromArgb(214,237,251,255),2))g.DrawEllipse(rim,-130,-130,260,260);
   double yaw=yaw563*Math.PI/180;
   using(var north=new GraphicsPath()){
    north.AddString("N",FontFamily.GenericSansSerif,(int)FontStyle.Bold,15,new PointF((float)(-118*Math.Sin(yaw))-7,(float)(-118*Math.Cos(yaw))-10),StringFormat.GenericDefault);
    g.DrawPath(ink,north);g.FillPath(Brushes.White,north);
   }
   if(!string.IsNullOrEmpty(caption563)){
    using(var text=new GraphicsPath())
    using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
     text.AddString(caption563,FontFamily.GenericSansSerif,(int)FontStyle.Bold,14,new RectangleF(-92,63,184,26),format);
     if(text.PointCount>0){g.DrawPath(ink,text);g.FillPath(Brushes.White,text);}
    }
   }
  }
 }
 void PaintDisk51(Graphics g,Rectangle dest){
  if(scene563!=null){PaintScene563(g,dest);return;}
  // Blending different headings ghosts roads and icons during turns.
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  g.PixelOffsetMode=PixelOffsetMode.Half;
  g.DrawImage(radar,dest,0,0,radar.Width,radar.Height,GraphicsUnit.Pixel);
 }

 Bitmap radar,photo;double[][] route;
 string layout="custom";bool automatic;double? turn;int distance;bool compassNorth;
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
 // One worker per source at most. A timed-out driver owns its bitmap
 // until it returns, but cannot hold up paint, input or the other source.
 sealed class Shot51:IDisposable {
  public Bitmap image; public int status;
  public void Dispose(){if(image!=null){image.Dispose();image=null;}}
 }
 sealed class Lane51 {
  int busy;
  public bool Busy { get {return Volatile.Read(ref busy)!=0;} }
  public async Task<Shot51> Take(Func<Shot51> read,int budget){
   if(Interlocked.CompareExchange(ref busy,1,0)!=0)return null;
   var job=Task.Run(delegate{
    try{return read();}catch{return new Shot51{status=-1};}
    finally{Volatile.Write(ref busy,0);}
   });
   if(await Task.WhenAny(job,Task.Delay(budget)).ConfigureAwait(false)==job)
    return await job.ConfigureAwait(false);
   // No cancellation of a driver inside a native call. Dispose late
   // results here, even if the form has already closed or changed mode.
   Forget(job);return null;
  }
  static async void Forget(Task<Shot51> job){using(await job.ConfigureAwait(false)){}}
 }
 readonly Lane51 wgcLane51=new Lane51(),desktop51=new Lane51(),backup51=new Lane51();
 readonly object nativeLock51=new object();
 volatile int scene51; volatile int session51; int slow51,delayed51,recovered51,skipped51;
 bool opening51=true;
 void ResetScreen51(bool close){
  Invalidate570();ClearChat570();scene51++;session51++;pending51=false;emptyFrames=slow51=0;opening51=true;resume56=true;
  int token=session51;
  Task.Run(delegate{
   lock(nativeLock51){
    if(graphics==null||token!=session51||(!close&&graphicsSession51==token))return;
    if(close){graphics.Dispose();graphics=null;}else graphics.Reset();
   }
  });
 }
 int graphicsSession51=-1;
 // Read only the rotation flag from the game's saved Unity preferences.
 static string Rotation52(){
  foreach(var path in new[]{@"Software\Cognosphere\Genshin Impact",@"Software\miHoYo\Genshin Impact",@"Software\miHoYo\原神"}){
   try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path,false)){
    if(key==null)continue;
    foreach(var name in key.GetValueNames()){
     if(!name.StartsWith("GENERAL_DATA",StringComparison.OrdinalIgnoreCase))continue;
     var data=key.GetValue(name);
     var b=data as byte[];
     string value=b==null?data as string:b.Length<=524288?Encoding.UTF8.GetString(b):null;
     if(String.IsNullOrEmpty(value)||value.Length>524288)continue;
     var m=Regex.Match(value,"\"miniMapConfig\"\\s*:\\s*([01])(?=\\s*[,}])");
     if(m.Success)return m.Groups[1].Value=="0"?"follow":"north";
    }
   }}catch{}
  }
  return "auto";
 }
 double[][] targets52;
 long nextPanel52,nextMap52,readName52;
 int panelKey52,serial52;
 string name52="";readonly string rotationMode52=Rotation52();
 bool reading52;
 async void PanelName52(Bitmap src,int token,int serial){
  if(reading52)return;
  var scale=Math.Min(src.Width/2560.0,src.Height/1440.0);
  var r=new Rectangle(src.Width-(int)(627*scale),(int)(100*scale),(int)(607*scale),(int)(132*scale));
  using(var crop52=src.Clone(r,PixelFormat.Format32bppArgb)){
   reading52=true;
   try{
    string result=await Task.Run(()=>Recognize(crop52));
    if(token==scene51&&serial==serial52&&big&&result!=null)name52=Regex.Replace(result,@"\s+"," ").Trim().Substring(0,Math.Min(120,Regex.Replace(result,@"\s+"," ").Trim().Length));
   }catch{}finally{reading52=false;}
  }
 }
 object Inspect52(Bitmap src,Rectangle map,long now,int token){
  if(directionOnly==null)directionOnly=new Native16(true);
  var pts=new List<double>();var ids=new List<int>();
  foreach(var p in targets52??new double[0][]){
   if(p==null||p.Length!=3||ids.Count>=120)continue;
   pts.Add(src.Width*.5+p[0]*map.Width*.5);pts.Add(src.Height*.5+p[1]*map.Height*.5);ids.Add((int)p[2]);
  }
  var hit=directionOnly.ReadPanel52(src,pts.ToArray());
  if(hit==null){panelKey52=0;name52="";serial52++;return new {open=false};}
  int index=(int)hit[0]-1,pick=index>=0&&index<ids.Count?ids[index]:0;
  if(panelKey52!=pick){serial52++;panelKey52=pick;name52="";readName52=0;}
  if(now>=readName52&&!reading52){readName52=now+1200;PanelName52(src,token,serial52);}
  return new {open=true,pick=pick,under=hit[1]>0,title=name52,x=(hit[2]-src.Width*.5)*2/map.Width,y=(hit[3]-src.Height*.5)*2/map.Height};
 }
 static string Terrain52(Bitmap src){
  using(var small=new Bitmap(src,480,480)){
   var bits=small.LockBits(new Rectangle(0,0,480,480),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    byte[] gray=new byte[480*480],row=new byte[480*4];
    for(int y=0;y<480;y++){
     Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
     for(int x=0,i=0;x<480;x++,i+=4)gray[y*480+x]=(byte)((row[i]*1+row[i+1]*6+row[i+2]*3)/10);
    }
    return Convert.ToBase64String(gray);
   }finally{small.UnlockBits(bits);}
  }
 }
 static bool SameGame51(IntPtr w,Rectangle rect){
  RECT r;var p=Point.Empty;
  return w!=IntPtr.Zero&&GetForegroundWindow()==w&&GetClientRect(w,out r)&&
    ClientToScreen(w,ref p)&&rect.Location==p&&rect.Width==r.right&&rect.Height==r.bottom;
 }
 Shot51 ReadArea51(IntPtr w,Rectangle rect,Rectangle area,int scene,int session,bool gpu){
  if(scene!=scene51||!rect.Contains(area)||!SameGame51(w,rect))return new Shot51();
  Bitmap b=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb);
  try{
   int status=1;
   if(gpu){
    lock(nativeLock51){
     if(scene!=scene51)return new Shot51();
     if(graphics==null)graphics=new Native16(false);
     if(graphicsSession51!=session){graphics.Reset();graphicsSession51=session;}
     if(scene!=scene51||!SameGame51(w,rect))return new Shot51();
     status=graphics.Read(w,rect,area,b);
    }
   }else{
    if(!SystemInformation.VirtualScreen.Contains(area)||!SameGame51(w,rect))return new Shot51();
    using(var g=Graphics.FromImage(b))g.CopyFromScreen(area.Location,Point.Empty,b.Size,CopyPixelOperation.SourceCopy);
   }
   // A valid uniform HUD is how the tracker detects the loading flash
   // before a cross-world teleport. Invalid acquisition still fails closed.
   // A blank slider probe is also a negative result, so the M screen can
   // close in time to capture the loading screen in the minimap tracker.
   bool transition56=position56!=null&&position56.Available&&
       (!big&&area.Location==rect.Location||big&&area==SliderArea56(rect));
   if(status<=0||scene!=scene51||!SameGame51(w,rect)||(!transition56&&Empty22(b)))return new Shot51{status=Math.Min(0,status)};
   var result=new Shot51{image=b,status=status};b=null;return result;
  }finally{if(b!=null)b.Dispose();}
 }
 bool Current51(int token,IntPtr w,Rectangle rect){
  return token==scene51&&active&&!IsDisposed&&!Disposing&&game==w&&SameGame51(w,rect);
 }
 async Task<Shot51> Screen16(Rectangle rect,Rectangle a,long now,int token){
  IntPtr w=game;int session=session51;
  bool gpu=wantedGraphics&&now>=retryGraphics&&!wgcLane51.Busy;
  if(gpu){
   var src=await wgcLane51.Take(()=>ReadArea51(w,rect,a,token,session,true),big?78:35);
   if(!Current51(token,w,rect)){if(src!=null)src.Dispose();return null;}
   if(src!=null&&src.image!=null){
    emptyFrames=0;slow51=0;opening51=false;Report16(src.status==2?"WGC HDR":"WGC");return src;
   }
   // A render tick just before the next WGC frame is not a driver failure.
   if(src!=null&&src.status==0&&source16.StartsWith("WGC")&&now-lastShot<45){src.Dispose();return null;}
   if(src==null||src.status<0||++emptyFrames>=8){
    if(src==null)delayed51++;
    // Let a cold driver finish. Recover the HDR source after a cooldown
    // instead of permanently losing it for the rest of the session.
    if(opening51&&src==null)retryGraphics=now+800;
    else retryGraphics=now+(++slow51>=2?45000:15000);
    emptyFrames=0;opening51=false;
   }
   if(src!=null)src.Dispose();
  }
  if(!Current51(token,w,rect))return null;
  Func<Shot51> copy=()=>ReadArea51(w,rect,a,token,session,false);
  var lane=desktop51.Busy?backup51:desktop51;
  var shot=await lane.Take(copy,big?110:52);
  if(shot==null&&lane==desktop51&&Current51(token,w,rect)){
   delayed51++;shot=await backup51.Take(copy,52);
  }
  if(shot!=null&&shot.image!=null&&Current51(token,w,rect)){
   if(gpu)recovered51++;
   Report16("GDI");return shot;
  }
  if(shot!=null)shot.Dispose();
  return null;
 }
 // These independent checks must not consume the next minimap frame.
 // If desktop capture is blank, try a free WGC slot. Probes carry the
 // same epoch as the frame, so e.g. a pre-M receipt cannot be applied later.
 async Task<Shot51> ProbePixels22(Lane51 lane,Rectangle rect,Rectangle a,int token){
  IntPtr w=game;int session=session51;
  var shot=await lane.Take(()=>ReadArea51(w,rect,a,token,session,false),100);
  if(shot!=null&&shot.image!=null&&Current51(token,w,rect))return shot;
  if(shot!=null)shot.Dispose();
  if(!wantedGraphics||!Current51(token,w,rect)||clock.ElapsedMilliseconds<retryGraphics||wgcLane51.Busy)return null;
  return await wgcLane51.Take(()=>ReadArea51(w,rect,a,token,session,true),50);
 }
 bool pending51,probing51,calibrating51,readingArea51;
 readonly Lane51 slider51=new Lane51(),circle51=new Lane51(),receipt51=new Lane51();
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
   try{BeginInvoke((Action)delegate{if(active&&(!waiting||Live570())&&!Disposing&&!IsDisposed)Tick(null,EventArgs.Empty);});}
   catch(InvalidOperationException){}
  },null,System.Threading.Timeout.Infinite,System.Threading.Timeout.Infinite);
  int due=(int)Math.Ceiling(nextDue-clock.Elapsed.TotalMilliseconds);
  nextCapture.Change(Math.Max(1,Math.Min(120,due)),System.Threading.Timeout.Infinite);
 }
 long ackLatency51,drawLatency51,attemptAt51;int retryShot51;
 long lastInput,lastDraw,lastShot;int seq;bool waiting=false,big=false,active=false,alarm=false;
 string[] keys;double[] crop;IntPtr game=IntPtr.Zero;
 static readonly string[] actions={"mark","undo","radar","photo","map","next","stop","floor","detour","backSection","nextSection","pauseRoute","focus","enlarge","reduce","lockFloor","release","leave","hud","swap","diagnosis","guideNext","layoutEdit"};
 bool demo,booting;
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
 AtlasLive(){
  Text="Atlas LIVE";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  BackColor=Color.Magenta;TransparencyKey=Color.Magenta;DoubleBuffered=true;TopMost=true;
  Bounds=new Rectangle(-5000,-5000,2,2);
  FormClosed+=delegate{lock(chatGuard570){chatClosed570=true;if(chatEngine570!=null)chatEngine570.Dispose();}foreach(var symbol in symbols565)if(symbol!=null)symbol.Dispose();};
  Shown+=delegate{if(demo)return;Hide();pulse.Tick+=Tick;pulse.Start();motion.Tick+=Animate;motion.Start();
   var reader=new Thread(Read){IsBackground=true};reader.Start();Send(new {ready=true,mode="radar13",rotation52=Rotation52()});};
  FormClosing+=delegate{if(render580!=null)render580.Dispose();if(position56!=null)position56.Dispose();if(nextCapture!=null){nextCapture.Dispose();nextCapture=null;}TrackingClock(false);ResetScreen51(true);if(directionOnly!=null)directionOnly.Dispose();Unbind();pulse.Stop();motion.Stop();if(radar!=null)radar.Dispose();if(photo!=null)photo.Dispose();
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
  if(c.kind=="motion565"){if(Visible)Move565(c);return;}
  lastInput=clock.ElapsedMilliseconds;
  if(c.kind=="stop"){Close();return;}
  if(c.kind=="start"){
   if(c.keys==null||(c.keys.Length!=actions.Length&&c.keys.Length!=7)||c.crop==null||c.crop.Length!=3){Close();return;}
   controller=c.controller;hdr=c.hdr;wantedGraphics=c.wgc;target580=c.hz==0||c.hz==30||c.hz==60||c.hz==90||c.hz==120?c.hz:60;
   frameMs=target580==30?33:16;
   if(render580==null){render580=new Render580(clock);render580.Start();}
   if(position56==null&&!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ATLAS_POSITION_56"))){
    try{position56=new Position56((c.rotation56=="follow")||(c.rotation56!="north"&&rotationMode52=="follow"));}catch{}
   }
   if(c.padKeys!=null&&c.padKeys.Length==4)padKeys=c.padKeys;
   discreet14=c.discreet;if(c.discreet&&!SetWindowDisplayAffinity(Handle,17))Send(new {captureFailed=true});
   try{StartTray();}catch{Send(new {trayFailed=true});}
   if(c.wheel)wheel=RegisterRawInputDevices(new RawDevice[]{new RawDevice{page=1,usage=2,flags=0x100,target=Handle}},1,(uint)Marshal.SizeOf(typeof(RawDevice)));keys=c.keys;crop=c.crop;layout=c.layout;automatic=c.autoMap;loot=c.loot;quest22=c.quest;return;
  }
  if(c.kind=="draw"&&c.map==big&&active&&!menu221&&(Live570()&&!waiting?Accept570(c.seq,lastInput):c.seq==seq)){
   if(Live570()&&Keep580(c))return;
   hold580=c.hold580&&!big&&c.sameRadar;
   shown570=c.seq;motionSource570=Math.Max(motionSource570,c.seq);
   ackLatency51=lastInput-(Live570()?clocks570[c.seq%64]:lastShot);world56=c.world56;floor56=c.floor56;
   if(Live570())position56.Route570(c.world56,c.hints570);
   waiting=false;booting=false;lastDraw=lastInput;
   targets52=big?c.targets52:null;
   if(c.world>0&&c.world!=viewWorld){if(radar!=null){radar.Dispose();radar=null;}motionSeq=-2;viewWorld=c.world;scaleStamp=-1000;}
   pieces=c.pieces!=null&&c.pieces.Length==16?c.pieces:null;
   if(c.scale51!=null&&c.scale51.Length==3)scale51=c.scale51;
   if(!adjusting&&c.dock!=null&&c.dock.Length==3)dock=c.dock;
   if(!c.sameRadar){
    var old=radar;radar=Decode(c.radar);image580=radar==null?null:c.radar;if(old!=null)old.Dispose();
   }
   Target563(c.map?null:c.scene563,clock.ElapsedMilliseconds);
   displaySeq566=scene563==null?-1:c.seq;
   zoom566=c.zoom566>=.35&&c.zoom566<=1.6?(float)c.zoom566:1f;
   if(scene563==null)waypoints565=null;
   else if(!c.sameRadar){waypoints565=c.pins565;Icons565(c.icons565);}
   caption563=c.caption563;
   if(!c.sameRadar&&scene563!=null)tiles563++;
   initialTurn=turn.HasValue?rendered:(c.turn??0);motionAt=clock.ElapsedMilliseconds;
   if(!c.samePhoto){if(photo!=null)photo.Dispose();photo=Decode(c.photo);}
   route=c.route;hud=c.hud;turn=c.turn;distance=c.range;compassNorth=c.north;ShowFrame();drawLatency51=clock.ElapsedMilliseconds-lastInput;ScheduleCapture();
  }
 }
 bool HasContent(){return big?(route!=null&&route.Length>0)||!String.IsNullOrEmpty(hud):radar!=null||photo!=null||turn.HasValue||!String.IsNullOrWhiteSpace(hud);}
 long reassert22;bool blocked27;
 Rectangle lastBox563;
 bool Raise27(IntPtr window){
  return SetWindowPos(window,new IntPtr(-1),0,0,0,0,0x0013)&&IsWindowVisible(window)&&CardPanel.AheadOf(window,game);
 }
 void ShowFrame(){
  if(!active||!InGame()||!HasContent()){Hide();return;}
  bool opening=!Visible;
  if(opening){Show();reassert22=0;}
  Frame580();
  DrawLayers();
  if(clock.ElapsedMilliseconds>=reassert22){
   reassert22=clock.ElapsedMilliseconds+1100;
   bool above=Raise27(Handle);
   foreach(var panel in layers)if(panel!=null&&panel.Visible)above=Raise27(panel.Handle)&&above;
   if(!above){if(!blocked27||opening)Send(new {overlayBlocked=true});reassert22=clock.ElapsedMilliseconds+350;}
   else if(blocked27||opening)Send(new {overlay=true});
   blocked27=!above;
  }
  var box=RadarBox();
  if(!opening&&!big&&pieces!=null&&scene563!=null&&box==lastBox563&&!adjusting){
   // Clear the fallback surface once when independent composition takes over.
   bool on=Independent580();
   if(!on||!using580)Invalidate(box);
   using580=on;
  }else{using580=false;Invalidate();}
  lastBox563=box;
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
  if(m.Msg==0x312&&active&&!chat570&&InGame()){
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
  int size=map?Math.Min(2400,(int)Math.Round(Math.Min(b.Width,b.Height)*.88)):(int)Math.Round(b.Height*c[2]/1000.0);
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
 long exitMap565=-1;
 void SetMap(bool on){
  Invalidate570();ClearChat570();
  exitMap565=on?-1:clock.ElapsedMilliseconds;
  lastPlayer52=-1000;targets52=null;serial52++;panelKey52=0;nextPanel52=nextMap52=readName52=0;name52="";
  scene51++;pending51=false;retryShot51=0;big=on;waiting=false;attemptAt51=0;seq++;nextDue=0;Hide();Send(new {action="map",map=big});ScheduleCapture();
 }
 static Rectangle SliderArea56(Rectangle rect){
  return Rectangle.FromLTRB(rect.X+(int)(rect.Width*.012),rect.Y+(int)(rect.Height*.22),
   rect.X+(int)(rect.Width*.062),rect.Y+(int)(rect.Height*.68));
 }
 async void ProbeMap(Rectangle rect,long now){
  if(probing51||slider51.Busy)return;
  if((!automatic&&!big)||now<probeAt)return;
  probeAt=now+(big?68:165);
  double s=Math.Min(rect.Width/2560.0,rect.Height/1440.0);
  int n=Math.Max(15,(int)Math.Round(s*31));
  int width=(int)Math.Ceiling(141*s),height=(int)Math.Ceiling(286*s);
  if(width<n||height<n||width>600||height>1300)return;
  int left=rect.X+(int)Math.Round(s*24+Inset(rect,s*4/3)*s*4/3);
  int top=rect.Y+(rect.Height-height)/2;
  bool native56=position56!=null&&position56.Available&&rect.Width>=800&&rect.Width<=11000&&rect.Height>=500&&rect.Height<=4320;
  if(native56){
   var area=SliderArea56(rect);left=area.X;top=area.Y;width=area.Width;height=area.Height;
  }
  if(probe==null||lastW!=width||lastN!=n){probe=new ZoomProbe(n,width);lastW=width;lastN=n;}
  bool hit;int token=scene51;var w=game;probing51=true;
  try{
  using(var image=await ProbePixels22(slider51,rect,new Rectangle(left,top,width,height),token)){
   if(image==null||image.image==null||!Current51(token,w,rect))return;
   var b=image.image;
   if(big){
    try{
     if(directionOnly==null)directionOnly=new Native16(true);
     scaleHint=directionOnly.ReadSlider(b,rect,left,top,viewWorld);scaleStamp=now;
    }catch{scaleHint=0;}
   }
   if(!automatic)return;
   var pattern=probe;
   if(native56){
    if(directionOnly==null)directionOnly=new Native16(true);
    hit=directionOnly.ReadSlider(b,rect,left,top,-1)>0;
   }else hit=big&&scaleHint>0||await Task.Run(()=>pattern.Matches(b));
   if(!Current51(token,w,rect))return;
  }
  positives=hit?Math.Min(2,positives+1):0;negatives=hit?0:Math.Min(3,negatives+1);
  if(manualMap){if(big?positives>=2:negatives>=3)manualMap=false;return;}
  if(!big&&positives>=2)SetMap(true);else if(big&&negatives>=2)SetMap(false);
  }catch{probeAt=clock.ElapsedMilliseconds+900;Send(new {probeFailed=true});}finally{probing51=false;}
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
 // Component centres only. This extra pass is limited to a map view.
 // The player arrow is larger than a waypoint, so reject it and the centre.
 // Only emit a point, expressed in the registration square's coordinate system.
 // A rotating triangular glyph has a strong third moment. Waypoint diamonds,
 // the selection ring and solid pools of water fail the shape/size gates.
 [ThreadStatic] static int[] mapQueue551;
 static double[] MapArrow551(Bitmap scene,int side){
  const int h=640;
  int w=(int)Math.Round((double)scene.Width*h/scene.Height);
  if(w<320||w>3200||side<100)return null;
  var mask=new byte[w*h];var row=new byte[w*4];
  using(var small=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(small)){
    g.InterpolationMode=InterpolationMode.Bilinear;
    g.DrawImage(scene,new Rectangle(0,0,w,h));
   }
   var data=small.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    for(int y=32;y<h-45;y++){
     Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
     for(int x=36;x<w-36;x++){
      int j=x*4,b=row[j],g=row[j+1],r=row[j+2];
      if(r<132&&g>=162&&b>=180&&Math.Min(g,b)-r>=88&&Math.Abs(g-b)<64)mask[y*w+x]=1;
     }
    }
   }finally{small.UnlockBits(data);}
  }
  // Drain even a large continuous lake in one pass. Splitting a flood
  // fill can leave small triangular fragments that resemble a player.
  if(mapQueue551==null||mapQueue551.Length<w*h)mapQueue551=new int[w*h];
  var q=mapQueue551;double[] best=null;double rank=0,second=0;
  for(int i=w*32;i<w*(h-45);i++){
   if(mask[i]!=1)continue;
   int n=1,x0=w,x1=0,y0=h,y1=0;double sx=0,sy=0;
   mask[i]=0;q[0]=i;
   for(int a=0;a<n;a++){
    int j=q[a],x=j%w,y=j/w;
    sx+=x;sy+=y;x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
    for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
     int k=j+dy*w+dx;
     if(mask[k]==1&&n<q.Length){mask[k]=0;q[n++]=k;}
    }
   }
   int dx1=x1-x0+1,dy1=y1-y0+1;
   if(n<47||n>730||Math.Min(dx1,dy1)<10||Math.Max(dx1,dy1)>42||Math.Max(dx1,dy1)>1.65*Math.Min(dx1,dy1))continue;
   double fill=(double)n/(dx1*dy1);
   if(fill<.27||fill>.69)continue;
   double cx=sx/n,cy=sy/n,re=0,im=0,mag=0;
   // When the map is panned away the game pins an identical cyan arrow
   // in a dark badge near the viewport boundary. It has no world position.
   // Use HUD-sized insets (height based), independent of the map zoom.
   if(Math.Min(cx,w-1-cx)<h*.15||Math.Min(cy,h-1-cy)<h*.125)continue;
   for(int a=0;a<n;a++){
    double x=q[a]%w-cx,y=q[a]/w-cy,r2=x*x+y*y;
    re+=x*(x*x-3*y*y);im+=y*(3*x*x-y*y);mag+=r2*Math.Sqrt(r2);
   }
   double shape=Math.Sqrt(re*re+im*im)/Math.Max(1,mag);
   if(shape<.32)continue;
   double u=(2*cx+1-w)*scene.Width/(w*side),v=(2*cy+1-h)*scene.Height/(h*side);
   if(Math.Abs(u)>2.35||Math.Abs(v)>1.01)continue;
   double score=shape+.10*Math.Min(1,n/145.0)+(u*u+v*v<.0016?.18:0);
   if(score>rank){second=rank;rank=score;best=new[]{u,v,shape};}
   else second=Math.Max(score,second);
  }
  return rank>second+.085?best:null;
 }
 static double[][] MapPins51(Bitmap src){
  const int w=512;
  var seen=new byte[w*w];var pts=new List<double[]>();
  using(var b=new Bitmap(w,w,PixelFormat.Format32bppArgb)){
   using(var g=Graphics.FromImage(b)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,w,w));}
   var data=b.LockBits(new Rectangle(0,0,w,w),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    var line=new byte[4*w];
    for(int y=1;y<w-1;y++){
     Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),line,0,line.Length);
     for(int x=1;x<w-1;x++){
      int i=x*4,r=line[i+2],green=line[i+1],blue=line[i];
      if(r<132&&green>176&&blue>188&&Math.Min(green,blue)-r>=82)seen[x+y*w]=1;
     }
    }
   }finally{b.UnlockBits(data);}
  }
  var queue=new int[w*w];
  for(int i=w;i<seen.Length-w;i++){
   if(seen[i]==0)continue;
   int count=1,l=w,r=0,t=w,b=0;queue[0]=i;seen[i]=0;
   for(int a=0;a<count;a++){
    int j=queue[a],x=j%w,y=j/w;
    l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
    for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
     int k=j+dy*w+dx;if(seen[k]==0)continue;
     queue[count++]=k;seen[k]=0;
    }
   }
   if(count<9||count>79||r-l<3||r-l>10||b-t<3||b-t>10||Math.Abs(r-l-b+t)>3)continue;
   double u=(l+r+1.0-w)/w,v=(t+b+1.0-w)/w;
   if(u*u+v*v<.0016)continue;
   pts.Add(new[]{u,v});
   if(pts.Count>24)return null;
  }
  return pts.Count>=4?pts.ToArray():null;
 }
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
      if(b-r>44&&b-g>=-12)features[k]|=16;
      if(r>232&&b>226)features[k]|=32;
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
 long nextRead,burstUntil567;
 int burstScene567=-1;
 // Read the left-hand item feed only. A light, low-saturation text mask
 // separates the white letters from bright blue ground on HDR displays.
 // Never combine OCR passes as extra copies of the same item.
 static string LootText51(Bitmap area){
  var box=new Rectangle(0,0,area.Width,area.Height);
  using(var mask=area.Clone(box,PixelFormat.Format32bppArgb)){
   var map=mask.LockBits(box,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
   int ink=0;
   try{
    byte[] row=new byte[box.Width*4];
    for(int y=0;y<box.Height;y++){
     var ptr=IntPtr.Add(map.Scan0,y*map.Stride);
     Marshal.Copy(ptr,row,0,row.Length);
     for(int i=0;i<row.Length;i+=4){
      int b=row[i],g=row[i+1],r=row[i+2],lo=Math.Min(r,Math.Min(g,b)),hi=Math.Max(r,Math.Max(g,b));
      bool text=lo>=201&&hi-lo<36;
      if(text)ink++;
      row[i]=row[i+1]=row[i+2]=(byte)(text?0:255);row[i+3]=255;
     }
     Marshal.Copy(row,0,ptr,row.Length);
    }
   }finally{mask.UnlockBits(map);}
   if(ink>=80&&ink<box.Width*box.Height*.38){
    string clean;
    // At 720/768p the multiplication sign occupies only a few pixels.
    if(mask.Width<500){
     using(var large=new Bitmap(mask.Width*2,mask.Height*2)){
      using(var g=Graphics.FromImage(large)){
       g.InterpolationMode=InterpolationMode.HighQualityBicubic;
       g.DrawImage(mask,0,0,large.Width,large.Height);
      }
      clean=Recognize(large);
     }
    }else clean=Recognize(mask);
    if(Regex.IsMatch(clean,@"\b(Obtained|Received)\b",RegexOptions.IgnoreCase)&&
       Regex.IsMatch(clean,@"(?im)[a-z]{3}\s*[×x*]\s*1\s*$"))return clean;
    string raw=Recognize(area);
    const string oculus=@"(?im)\b[a-z]+[o0]cu[il1]us\s*[x×*х]\s*[1il|]\s*$";
    if(Regex.IsMatch(raw,oculus)&&!Regex.IsMatch(clean,oculus))return raw;
    if(Regex.IsMatch(clean,oculus)&&!Regex.IsMatch(raw,oculus))return clean;
    return Regex.IsMatch(raw,@"\b(Obtained|Received)\b",RegexOptions.IgnoreCase)?raw:clean;
   }
   return Recognize(area);
  }
 }
 async void CheckLoot(Rectangle rect,long now){
  if(readingArea51||receipt51.Busy)return;
  if((!loot&&!quest22)||big||reading||now<nextRead||!InGame())return;
  bool questFrame=quest22&&(!loot||now-lastQuest22>1150);
  if(questFrame)lastQuest22=now;
  bool burst=loot&&burstScene567==scene51&&now<burstUntil567;
  nextRead=now+(loot?(burst?155:230):800);
  int left=questFrame?0:(int)(rect.Height*.121);
  int width=(int)Math.Min(rect.Width-left,rect.Height*.56),height=(int)(rect.Height*.39);
  if(questFrame){width=Math.Min(2400,(int)(rect.Width*.78));height=Math.Min(1700,(int)(rect.Height*.44));}
  if(width>2400||height>2100)return;
  Bitmap area;int token=scene51;var win=game;readingArea51=true;
  try{
   var region=new Rectangle(rect.Left+left,rect.Top+(int)(rect.Height*(questFrame?.06:.30)),width,height);
   using(var shot=await ProbePixels22(receipt51,rect,region,token)){
    if(shot==null||shot.image==null||!Current51(token,win,rect)||big||menu221)return;
    area=shot.image;shot.image=null;
   }
  }catch{return;}finally{readingArea51=false;}
  reading=true;int anchor=seq;
  ThreadPool.QueueUserWorkItem(delegate{
   string result=null;
   try{using(area)result=questFrame?Recognize(area):LootText51(area);}
   catch{}finally{reading=false;}
   try{BeginInvoke(new Action(delegate{
    if(!Current51(token,win,rect)||menu221||big||seq<anchor||clock.ElapsedMilliseconds-now>(questFrame?2400:1250))return;
    if(questFrame){if(result==null){quest22=false;Send(new {ocrFailed=true});}else if(result.Length<=3500)Send(new {questText=result});return;}
    if(result==null){loot=false;Send(new {ocrFailed=true});}
    else{
     // Briefly sample faster for clustered materials and Oculi.
     // A single outstanding OCR request still owns the capture lane.
     long t=clock.ElapsedMilliseconds;
     if(result.Length<2500&&(burstScene567!=token||t>=burstUntil567)&&
        Regex.IsMatch(result,@"\b(?:(?:anem|ge|electr|dendr|hydr|pyr|lun|cry)[o0]cu[il1]us|[o0]bta[i1l]ned|received)\b",RegexOptions.IgnoreCase)){
      burstScene567=token;burstUntil567=t+2400;nextRead=Math.Min(nextRead,now+155);
     }
     Send(new {pickup=result.Length<2500?result:"",anchor=anchor});
    }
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
 // The central arrow is saturated cyan. The lighter cyan of the water
 // around it may pass the broad colour gate, filling its entire border.
 // Recheck only the compact central hue against the surrounding annulus.
 static bool OnWater52(Bitmap b,int x,int y,int diameter){
  int r=Math.Max(4,(int)Math.Round(diameter*.071));
  if(x-r<0||y-r<0||x+r>=b.Width||y+r>=b.Height)return false;
  int n=0,sr=0,sg=0,sb=0;
  for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){
   var c=b.GetPixel(x+i,y+j);
   if(c.G<116||c.B<134||Math.Min(c.G,c.B)-c.R<82||Math.Abs(c.G-c.B)>88)continue;
   sr+=c.R;sg+=c.G;sb+=c.B;n++;
  }
  if(n<6)return false;
  sr/=n;sg/=n;sb/=n;
  int fill=0,core=0,border=0,water=0,contrast=0;
  for(int j=-r;j<=r;j++)for(int i=-r;i<=r;i++){
   var c=b.GetPixel(x+i,y+j);
   bool edge=Math.Max(Math.Abs(i),Math.Abs(j))==r;
   int diff=Math.Max(Math.Abs(c.R-sr),Math.Max(Math.Abs(c.B-sb),Math.Abs(c.G-sg)));
   if(edge){
    if(diff>28)contrast++;
    if(c.G-c.R>=52&&c.B-c.R>=65&&diff>20)water++;
   }
   if(diff>20||Math.Min(c.G,c.B)-c.R<76)continue;
   fill++;if(edge)border++;
   if(Math.Abs(i)<=r/3&&Math.Abs(j)<=r/3)core++;
  }
  return core>=r*r*.12&&fill>=r*r*.4&&fill<r*r*2.35&&border<r*1.65&&water>=r&&contrast>=4*r;
 }
 static bool MiniPlayer52(Bitmap b,int x,int y,int d){
  return Player221(b,x,y,d)||OnWater52(b,x,y,d);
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
 // Compare in logical game coordinates so a DPI change does not switch input
 // mode. A confirmed gamepad circle is smaller and farther right.
 static bool Pad580(Rectangle logical){
  return !logical.IsEmpty&&logical.Width<=100&&logical.X+logical.Width/2>=94&&logical.Y>=14;
 }
 static Rectangle Scale580(Rectangle win,Rectangle logical){
  double s=Math.Min(win.Width/1920.0,win.Height/1080.0);
  int d=(int)Math.Round(logical.Width*2*s);
  var v=new Rectangle((int)Math.Round((Inset(win,s)+logical.X*2)*s),(int)Math.Round(logical.Y*2*s),d,d);
  return new Rectangle(Point.Empty,win.Size).Contains(v)&&d>=40?v:Rectangle.Empty;
 }
 bool Controller580(){
  return layout=="auto"&&!lockCrop.IsEmpty?pad580:layout=="gamepad"||layout!="desktop"&&controller;
 }
 bool pad580;
 int failed580;
 // Recenter only a twice-confirmed, off-preset minimap. Keep the HUD and its
 // visibility checks intact, and do not alter the evidence used for loot.
 static Bitmap Align580(Bitmap shot,Rectangle actual,Rectangle nominal){
  int tolerance=Math.Max(4,nominal.Width/35);
  var inner=new Rectangle(Point.Empty,shot.Size);
  if(!inner.Contains(actual)||!inner.Contains(nominal)||actual.Width<40||
     Math.Abs(actual.Width-nominal.Width)>nominal.Width*.20||
     Math.Max(Math.Max(Math.Abs(actual.X-nominal.X),Math.Abs(actual.Y-nominal.Y)),Math.Abs(actual.Width-nominal.Width))<=tolerance)return null;
  var b=shot.Clone(inner,PixelFormat.Format32bppArgb);
  try{
   using(var g=Graphics.FromImage(b)){
    g.InterpolationMode=InterpolationMode.Bilinear;
    g.DrawImage(shot,nominal,actual,GraphicsUnit.Pixel);
   }
   return b;
  }catch{b.Dispose();throw;}
 }
 long nextCal;Size lastSize;Rectangle lockCrop,lastGuess;int repeats,misses;
 Rectangle FindMini(Rectangle win,long now){
  if(lastSize!=win.Size){lastSize=win.Size;lockCrop=lastGuess=Rectangle.Empty;repeats=misses=0;nextCal=0;}
  if(now>=nextCal&&InGame()&&!calibrating51&&!circle51.Busy)Calibrate51(win,now);
  if(lockCrop.IsEmpty)return Area(win,crop,false,controller?"gamepad":"desktop");
  return new Rectangle(win.Left+lockCrop.Left,win.Top+lockCrop.Top,lockCrop.Width,lockCrop.Height);
 }
 async void Calibrate51(Rectangle win,long now){
  int token=scene51;var w=game;calibrating51=true;
  try{
   nextCal=now+(lockCrop.IsEmpty?350:misses>0?700:5500);
   double k=Math.Min(win.Width/1920.0,win.Height/1080.0)*2;
   int inset=(int)Math.Round(Inset(win,k*.5)*k*.5);
   var region=new Rectangle(win.X+inset,win.Y,(int)Math.Round(244*k),(int)Math.Round(160*k));
   Rectangle guess=Rectangle.Empty;
   try{
    using(var shot=await ProbePixels22(circle51,win,region,token))using(var thumb=new Bitmap(244,160)){
     if(shot==null||shot.image==null||!Current51(token,w,win))return;
     var bitmap=shot.image;
     {
      using(var g=Graphics.FromImage(thumb)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(bitmap,0,0,244,160);}
      var c=await Task.Run(()=>LocateCircle(thumb));
      if(!Current51(token,w,win))return;
      // UI geometry is fixed relative to the shorter game dimension. Icons
      // inside a menu can also have strong, perfectly circular edges.
      if(!c.IsEmpty&&MiniPlayer52(thumb,c.X+c.Width/2,c.Y+c.Height/2,c.Width))guess=c;
      foreach(var preset in new[]{new Rectangle(30,8,108,108),new Rectangle(59,22,92,92)}){
       int x=preset.X+preset.Width/2,y=preset.Y+preset.Height/2;
       if(!MiniPlayer52(thumb,x,y,preset.Width))continue;
       if(guess.IsEmpty||Math.Abs(c.Width-preset.Width)>6||Math.Abs(c.X+c.Width/2-x)>1||Math.Abs(c.Y+c.Height/2-y)>1)guess=preset;
       break;
      }
     }
    }
   }catch{return;}
   if(!guess.IsEmpty){
    repeats=(!lastGuess.IsEmpty&&Math.Abs(guess.Left-lastGuess.Left)<=5&&Math.Abs(guess.Top-lastGuess.Top)<=5&&Math.Abs(guess.Width-lastGuess.Width)<=6)?repeats+1:1;
    lastGuess=guess;misses=0;
    if(repeats>=2){
     var candidate=Scale580(win,guess);
     if(!candidate.IsEmpty&&(lockCrop.IsEmpty||Math.Abs(candidate.X-lockCrop.X)>k*2||Math.Abs(candidate.Y-lockCrop.Y)>k*2||Math.Abs(candidate.Width-lockCrop.Width)>k*3)){
      pad580=Pad580(guess);lockCrop=candidate;calibrations580++;failed580=0;
     }
    }else nextCal=now+240;
   }else{repeats=0;if(++misses>=3)lockCrop=Rectangle.Empty;}
   Send(new {calibrated=!lockCrop.IsEmpty,screenW=win.Width,screenH=win.Height,mx=lockCrop.X,my=lockCrop.Y,diameter=lockCrop.Width});
  }catch{}finally{calibrating51=false;}
 }
 bool menu221;long lastPlayer52=-1000;int rescued52;
 static int CheckCircle(){
  foreach(var sz in new[]{new Size(1280,720),new Size(1920,1080),new Size(2560,1440),new Size(3840,2160),new Size(3440,1440)}){
   var win=new Rectangle(Point.Empty,sz);
   foreach(bool pad in new[]{false,true}){
    var l=pad?new Rectangle(59,22,92,92):new Rectangle(30,8,108,108);
    var a=Scale580(win,l);var b=Area(win,null,false,pad?"gamepad":"desktop");
    if(Pad580(l)!=pad||!win.Contains(a)||Math.Abs(a.Width-b.Width)>6||Math.Abs(a.X-b.X)>4)return 114;
   }
  }
  using(var src=new Bitmap(353,270)){
   src.SetPixel(205,116,Color.Lime);
   using(var normalized=Align580(src,new Rectangle(96,7,218,218),new Rectangle(59,15,218,218)))
    if(normalized==null||normalized.GetPixel(168,124).G<200||src.GetPixel(168,124).G!=0)return 115;
  }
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
 static Rectangle LayerBounds(Size client,int i,int[] a,int[] scales=null){
  int w=Math.Min(client.Width,(int)Math.Round(client.Height*a[4*i+2]*LayerScale51(scales,i)/10000.0));
  int h=Math.Min(client.Height,(int)Math.Round(w*(i==1?.22:i==2?.92:9.0/16)));
  return new Rectangle((client.Width-w)*a[i*4]/100,(client.Height-h)*a[i*4+1]/100,w,h);
 }
 static Rectangle PhotoBounds52(Size screen,Rectangle desired,Rectangle radar,Rectangle text,Rectangle arrow){
  // Temporary layout only. Never change the user's saved offsets.
  if(!desired.IntersectsWith(radar))return desired;
  int pad=Math.Max(4,screen.Height/120),best=int.MaxValue;
  var result=desired;
  foreach(int left in new[]{desired.Left,radar.Left-pad-desired.Width,radar.Right+pad})
   foreach(int top in new[]{desired.Top,radar.Top-pad-desired.Height,radar.Bottom+pad,text.Top-pad-desired.Height,text.Bottom+pad}){
    var r=new Rectangle(Math.Max(0,Math.Min(left,screen.Width-desired.Width)),Math.Max(0,Math.Min(top,screen.Height-desired.Height)),desired.Width,desired.Height);
    if(r.IntersectsWith(radar)||r.IntersectsWith(text)||r.IntersectsWith(arrow))continue;
    int distance=Math.Abs(desired.X-r.X)+Math.Abs(desired.Y-r.Y);
    if(distance<best){result=r;best=distance;}
   }
  return result;
 }
 void PaintPointer51(Graphics g){
  // A thin dark outline keeps the arrow visible on snow and in sunlight.
  var state=g.Save();g.RotateTransform((float)rendered);
  var arrow=new[]{new Point(0,-12),new Point(8,8),new Point(0,4),new Point(-8,8)};
  using(var edge=new Pen(Color.FromArgb(22,39,55),2.6f){LineJoin=LineJoin.Round}){
   g.DrawPolygon(edge,arrow);g.FillPolygon(Brushes.PaleTurquoise,arrow);
  }
  g.Restore(state);
  using(var f=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var path=new GraphicsPath())
  using(var stroke=new Pen(Color.FromArgb(22,39,55),3.6f){LineJoin=LineJoin.Round}){
   string text=compassNorth?"Sever":distance+" j.";
   path.AddString(text,f.FontFamily,(int)FontStyle.Bold,15,new PointF(0,0),StringFormat.GenericTypographic);
   var bounds=path.GetBounds();
   using(var offset=new Matrix()){
    offset.Translate(-bounds.Left-bounds.Width*.5f,19-bounds.Top);path.Transform(offset);
   }
   g.DrawPath(stroke,path);g.FillPath(Brushes.White,path);
  }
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
   PaintPointer51(g);
  }
 }
 protected override void OnVisibleChanged(EventArgs e){
  if(!Visible){scene563=null;Reset580();}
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
   var box=LayerBounds(ClientSize,i,pieces,scale51);
   if(i==3&&radar!=null)box=PhotoBounds52(ClientSize,box,RadarBox(),
    String.IsNullOrEmpty(hud)?Rectangle.Empty:LayerBounds(ClientSize,1,pieces,scale51),
    !turn.HasValue?Rectangle.Empty:LayerBounds(ClientSize,2,pieces,scale51));
   box.Offset(Left,Top);
   if(layer.Bounds!=box)layer.Bounds=box;
   if(layer.Opacity!=pieces[i*4+3]/100.0)layer.Opacity=pieces[i*4+3]/100.0;
   if(!layer.Visible)layer.Show(this);layer.Invalidate();
  }
 }
 async void Tick(object sender,EventArgs args){
  long now=clock.ElapsedMilliseconds;if(now-lastInput>12000){Close();return;}
  if(keys==null)return;
  var w=GetForegroundWindow();if(atlas!=IntPtr.Zero&&w!=atlas){UnregisterHotKey(Handle,329);atlas=IntPtr.Zero;}RECT r;var loc=new Point();
  if((game!=w&&!GameWindow(w))||w==IntPtr.Zero||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.bottom<400||r.right<640){
   if(active){retryShot51=0;menu221=false;priorStamp=-1000;TrackingClock(false);ResetScreen51(false);pulse.Interval=120;source16="";emptyFrames=0;CompleteDock(false);Hide();Unbind();if(w==atlas&&keys.Length>19)RegisterBinding(19,null);active=false;waiting=false;attemptAt51=0;game=IntPtr.Zero;big=false;seq++;Send(new {idle=true});}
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
    ResetScreen51(false);
    booting=false;Hide();Send(new {resize27=true,screenW=rect.Width,screenH=rect.Height});
   }
   nextRefresh580=0;reassert22=0;Bounds=rect;
   if(Visible){SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0013);DrawLayers();Invalidate();}
  }
  if(!menu221&&(lastDraw==0||now-lastDraw>2200)){
   if(!booting){booting=true;turn=null;route=null;if(radar!=null){radar.Dispose();radar=null;}if(photo!=null){photo.Dispose();photo=null;}}
   hud=big?"Atlas LIVE · Hledám herní mapu":position56!=null&&position56.Available?"Atlas LIVE · Čekám na minimapu":"Atlas LIVE · Hledám polohu";ShowFrame();
  }
  Chat570(rect,now);
  try{ProbeMap(rect,now);}catch{probeAt=now+1800;Send(new {probeFailed=true});}
  if(pending51){if(!menu221&&!big&&now-lastShot>130)CheckLoot(rect,now);return;}
  // Never wait six seconds for a dropped radar update. Supersede one
  // missed frame promptly. Allow a cold world search more time, and
  // keep checking the item feed even when the map worker is busy.
  long age51=now-lastShot;
  if(waiting&&age51<(big?1200:lastDraw==0||retryShot51>0?1800:380)){
   if(age51>=360&&!big&&!menu221)CheckLoot(rect,now);
   return;
  }
  // Limit capture even if a redraw or a short timer quantum wakes us early.
  if(frameMs<=33&&clock.Elapsed.TotalMilliseconds+.5<nextDue){ScheduleCapture();return;}
  if(big&&now-lastShot<75){nextDue=lastShot+75;ScheduleCapture();return;}
  var a=!big&&layout=="auto"?FindMini(rect,now):Area(rect,crop,big,layout);
  if(!rect.Contains(a)||a.Height<40||a.Width>2400){if(!alarm)Send(new {error="crop"});alarm=true;return;}
  int token=scene51,anchor=seq;bool retry=waiting;
  pending51=true;
  try{
   bool inspect52=big&&now>=nextPanel52&&rect.Width<=8192&&rect.Height<=4320&&rect.Width*rect.Height<=17500000;
   bool native56=Live570();
   bool hud56=native56&&!big&&layout!="custom";
   var capture52=inspect52?rect:hud56?Hud56(rect,a):a;
   var ready570=Take570(capture52,now);long frameAt570=ready570==null?now:request570;
   using(var shot=ready570??await Screen16(rect,capture52,now,token)){
    if(!Current51(token,w,rect)||seq!=anchor||retry&&!waiting)return;
    if(shot==null){skipped51++;nextDue=clock.ElapsedMilliseconds+(wgcLane51.Busy||desktop51.Busy?14:5);ScheduleCapture();return;}
    lastCapture571=frameAt570;
    object panel52=null;double[] marker551=null;
    Dictionary<string,object> pose56=null;
    if(native56&&(!big||inspect52)){
     if(!big)PreFetch570(rect,capture52,token,w);
     // A real HUD gap after M starts gh-cv's loading-screen recovery once.
     // A quick open/close of the map keeps its measured anchor.
     bool load565=!big&&menu221&&exitMap565>=0&&now-exitMap565>420&&!resume56;
     if(load565||resume56)exitMap565=-1;
     int flags56=((int)Math.Min(255,Math.Max(0,ready570==null?clock.ElapsedMilliseconds-now:grabbed570-request570))<<16)|(Controller580()?1:0)|(rotationMode52=="follow"?2:0)|(resume56?4:0)|(load565?8:0);
     if(big&&shot.image.Width*shot.image.Height>6400000){
      int w56=2400,h56=Math.Min(2400,(int)Math.Round(rect.Height*2400.0/rect.Width));
      using(var scaled56=new Bitmap(shot.image,w56,h56))pose56=await position56.Read(scaled56,3,rect,now,flags56,world56,floor56);
     }else if(hud56&&layout=="auto"&&!lockCrop.IsEmpty&&!menu221){
      var nominal=Area(new Rectangle(Point.Empty,rect.Size),null,false,Controller580()?"gamepad":"desktop");
      using(var adjusted=Align580(shot.image,new Rectangle(a.X-rect.X,a.Y-rect.Y,a.Width,a.Height),nominal))
       pose56=await position56.Read(adjusted??shot.image,1,rect,frameAt570,flags56,world56,floor56);
     }else pose56=await position56.Read(shot.image,big?3:hud56?1:2,rect,frameAt570,flags56,world56,floor56);
     if(!Current51(token,w,rect)||seq!=anchor||retry&&!waiting)return;
     if(clock.ElapsedMilliseconds-frameAt570>1500){nextDue=clock.ElapsedMilliseconds;ScheduleCapture();return;}
     if(!big){
      Pace571(pose56);
      if(layout=="auto"&&!menu221){
       if(Quality580(pose56)>0)failed580=0;
       else if(++failed580>=6){
        failed580=0;nextCal=Math.Min(nextCal,now+90);
        if(misses>0){lockCrop=lastGuess=Rectangle.Empty;repeats=0;}
       }
      }
     }
     resume56=false;
    }
    if(inspect52){
     nextPanel52=now+(native56?75:150);
     using(var mapFrame=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppArgb)){
      using(var g=Graphics.FromImage(mapFrame))g.DrawImageUnscaled(shot.image,0,0);
      try{panel52=Inspect52(mapFrame,a,now,token);}catch{}
      marker551=MapArrow551(mapFrame,a.Width);
     }
    }
    using(var square52=(inspect52||hud56)?shot.image.Clone(new Rectangle(a.X-rect.X,a.Y-rect.Y,a.Width,a.Height),PixelFormat.Format32bppArgb):null){
    var src=square52??shot.image;
    string terrain52=null;
    if(big&&now>=nextMap52){terrain52=Terrain52(src);nextMap52=now+570;}
    using(var thumb=new Bitmap(112,112,PixelFormat.Format32bppArgb)){
    using(var g=Graphics.FromImage(thumb)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,112,112));}
    if(!big){
     bool seen=Player221(thumb,56,56,112);
     // Cyan snow can swamp the centre glyph. Use the independent HUD
     // detector only with a real tracking state, never on a loading frame.
     if(!seen&&hud56&&pose56!=null&&pose56.ContainsKey("hud565")&&Object.Equals(pose56["hud565"],true))seen=true;
     if(pose56!=null&&pose56.ContainsKey("point")&&Object.Equals(pose56["visible"],true))seen=true;
     if(!seen&&(OnWater52(thumb,56,56,112)||OnWater52(src,src.Width/2,src.Height/2,src.Width))){seen=true;rescued52++;}
     if(seen){lastPlayer52=now;missed561=0;exitMap565=-1;}
     else{
     // Never issue a match or a receipt for a frame without a HUD.
     // Give an isolated missed glyph a second look before hiding the radar.
     if(!menu221&&(native56?++missed561<3:now-lastPlayer52<94)){nextDue=now+20;ScheduleCapture();return;}
     if(!menu221){
      Invalidate570();menu221=true;seq++;attemptAt51=0;priorStamp=-1000;lastDraw=0;booting=false;Hide();
      nextCal=now+100;lastGuess=Rectangle.Empty;repeats=0;
      Send(new {noHud=true});
     }
     if(Visible)Hide();nextDue=now+(native56?50:95);ScheduleCapture();return;
     }
    }
    if(menu221){menu221=false;booting=true;attemptAt51=0;retryShot51=0;Send(new {noHud=false});}
    retryShot51=waiting?retryShot51+1:0;
    long gap51=attemptAt51>0?now-attemptAt51:0;attemptAt51=now;
    bool stream570=native56&&(pose56!=null||big);
    waiting=!stream570;lastShot=now;
    double period=big?80.0:frameMs==16?1000.0/60:frameMs==33?1000.0/30:frameMs;
    if(!big&&stream570)period=Math.Max(period,delay571);
    if(!big&&target580==30&&cadence571>=33)period=Math.Max(period,1000.0/15);
    // During recovery the work already consumed part of the interval.
    nextDue=period>50?now+period:Math.Max(now+period*.85,Math.Min(now+period,nextDue+period));
    var flags=new byte[112*112];var bgr=big||pose56!=null?null:new byte[112*112*3];var gray=Gray(thumb,flags,bgr);if(hdr&&source16!="WGC HDR")Contrast(gray);
    double? cone=null;double quality=0,body=-1,bodyQuality=0;int method=0;
    if(!big&&src.Width<=1024&&pose56==null){
     if(now>=retryDirection){
      try{
       if(directionOnly==null)directionOnly=new Native16(true);
       double deg;
       method=directionOnly.Direction(src,now-priorStamp<350?lastCone:-1,out deg,out quality,out body,out bodyQuality);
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
      if(directionOnly==null)directionOnly=new Native16(true);
      var cur=Cursor.Position;
      mapMotion=directionOnly.MapMotion(src,motionSeq!=seq||motionWidth!=src.Width,cur.X-a.X,cur.Y-a.Y,viewWorld,now-scaleStamp<160?scaleHint:0);
      motionSeq=seq+1;motionWidth=src.Width;
     }catch{motionSeq=-2;}
    }
    // The full-map cursor may be far from the player. A centred player marker
    // permits a narrower search, but can never count as a minimap match.
    bool playerCenter51=big&&Player221(src,src.Width/2,src.Height/2,Math.Max(60,rect.Height*31/100));
    long elapsed51=clock.ElapsedMilliseconds;
    var cost51=new long[]{gap51,elapsed51-now,ackLatency51,drawLatency51,retryShot51};
    ackLatency51=drawLatency51=0;
    clocks570[(seq+1)%64]=frameAt570;valid580[(seq+1)%64]=Quality580(pose56);
    if(pose56!=null&&pose56.ContainsKey("point")){
     var point=pose56["point"] as Dictionary<string,object>;
     if(point!=null&&point.ContainsKey("jump")&&Object.Equals(point["jump"],true))Invalidate570();
    }
    Send(new {async570=stream570,render580=Stats580(),age570=Independent580()?render580.age:paintAge570,overrun570=superseded570,missed570=captureFailures570,paints563=paints563+(render580==null?0:render580.frames),tiles563=tiles563,pose56=pose56,marker551=marker551,water52=rescued52,panel52=panel52,terrain52=terrain52,rotation52=rotationMode52,capture51=new[]{delayed51,recovered51,skipped51},cost51=cost51,pins51=big?MapPins51(src):null,playerCenter51=playerCenter51,delta15=true,needImage=booting,mapMotion=mapMotion,frame=Convert.ToBase64String(gray),features=Convert.ToBase64String(flags),bgr=bgr==null?null:Convert.ToBase64String(bgr),cone=cone,coneQuality=quality,coneMethod=method,body=body,bodyQuality=bodyQuality,seq=++seq,map=big});
    CheckLoot(rect,elapsed51);
    }
   }
   }
  }catch{if(active&&token==scene51&&!alarm)Send(new {error="capture"});alarm=true;Hide();}
  finally{if(token==scene51){pending51=false;if((Live570()&&active)||retry&&!waiting)ScheduleCapture();}}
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
    if(!Independent580())PaintRadar(g,docked);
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
    g.ScaleTransform(.8f,.8f);PaintPointer51(g);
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
 static string Recognize(Bitmap b,List<Word> words=null,List<string> hud=null,List<string> detail=null,List<Line35> menu=null){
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
      if(menu!=null&&line.Words.Count>0&&menu.Count<120)menu.Add(Row35(b,line.Text,line.Words[0].BoundingRect,line.Words[line.Words.Count-1].BoundingRect));
      if(hud!=null&&line.Words.Count>0){
       var xy=line.Words[0].BoundingRect;
       if(xy.X<b.Width*.19&&xy.Y>=b.Height*.16&&xy.Y<b.Height*.48)hud.Add(line.Text);
       if(xy.X>=b.Width*.38&&xy.Y<b.Height*.89)detail.Add(line.Text);
      }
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
 static int ReadOCR(bool archive=false,bool feed=false){
  try{
   var data=Console.ReadLine();if(data==null||data.Length>460000)return 2;
   using(var stream=new MemoryStream(Convert.FromBase64String(data)))
   using(var im=new Bitmap(stream)){
    if(im.Width>2200||im.Height>2200)return 3;
    if(archive){if(im.Width<600||im.Height<320)return 3;return ArchivePage23(im,IntPtr.Zero);}
    Send(new {text=feed?LootText51(im):Recognize(im)});return 0;
   }
  }catch(Exception ex){Send(new {error=feed?ex.GetType().Name+" "+ex.Message:"OCR"});return 4;}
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
 static bool Balance221(Bitmap b,Rectangle r,double scale,double center,out int result,double rightEdge=0){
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
      // In an expanding counter the star moves to the left of the
      // digits. Discard its separate component, not a leading thin 1.
      if(rightEdge>0&&start>=0&&x-span-end-1>=Math.Ceiling(8*scale)){count=0;start=-1;}
      if(start<0)start=x-span;
      end=x-1;count++;
     }
     span=0;
    }
    if(count==0||start<=0||end==w-1)continue;
    if(rightEdge>0){
     if(count<4||count>7||Math.Abs(end+r.X-rightEdge)>scale*5)continue;
    }else if(Math.Abs((start+end)*.5+r.X-center)>scale*6)continue;
    for(int y=0;y<h;y++)for(int x=start;x<=end;x++)if(values[y*w+x]>=low+(high-low)*threshold){
     top=Math.Min(top,y);bottom=Math.Max(bottom,y);
    }
    int width=end-start+1,height=bottom-top+1;
    if(width<height*1.19&&count==2)count=1;
    if(top<=0||bottom>=h-1||height<scale*13||height>scale*30||width>count*height*1.35||width<count*height*.31)continue;
    // OCR benefits from context for an isolated zero. Keep the label separate.
    foreach(int target in new[]{52,39,68,46,60}){
     int tw=(int)Math.Round(width*target/(double)height);
     using(var label=new Bitmap(150+tw,target+44))using(var g=Graphics.FromImage(label))
     using(var font=new Font("Segoe UI",target*.87f,FontStyle.Bold,GraphicsUnit.Pixel)){
      g.Clear(Color.White);g.DrawString("No.",font,Brushes.Black,2,16);
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.DrawImage(letters,new Rectangle(94,22,tw,target),new Rectangle(start,top,width,height),GraphicsUnit.Pixel);
      var text=Regex.Replace(Recognize(label),@"[\s\.:,]","");
      // "No." is printed context. Reading the label alone must never
      // count as a zero, even when OCR misses an isolated Fate glyph.
      if(Regex.IsMatch(text,@"^[Nn][oO0]$"))continue;
      text=text.TrimStart('N','n').Replace('o','0').Replace('O','0').Replace('I','1').Replace('l','1');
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
  // Four or more digits expand left from the same right edge. Read
  // the entire run so that a leading digit never falls outside the box.
  var expanded=new Rectangle((int)Math.Round(209*s),(int)Math.Round(33*s),(int)Math.Round(143*s),(int)Math.Round(35*s));
  if(!Balance221(b,expanded,s,0,out gems,342*s)&&
     !Balance221(b,new Rectangle((int)Math.Round(279*s),(int)Math.Round(33*s),(int)Math.Round(89*s),(int)Math.Round(35*s)),s,322*s,out gems))return false;
  return Balance221(b,new Rectangle((int)Math.Round(484*s),(int)Math.Round(33*s),(int)Math.Round(52*s),(int)Math.Round(35*s)),s,509*s,out fate);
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
   g.Clear(Color.Magenta);form.rendered=0;
   form.PaintWidget(g,2,new Size(108,100));g.ResetTransform();
   if(bitmap.GetPixel(54,14).ToArgb()!=Color.Magenta.ToArgb()||bitmap.GetPixel(30,34).ToArgb()!=Color.Magenta.ToArgb()||bitmap.GetPixel(54,34).ToArgb()==Color.Magenta.ToArgb())return 63;
   // Only the glyph shrinks. Keep the outline visible over snow, keep
   // the distance outside the rotating point and leave the corners clear.
   for(int degrees=0;degrees<360;degrees+=45){
    var bg=degrees%90==0?Color.White:Color.MidnightBlue;
    g.Clear(bg);form.rendered=degrees;form.PaintWidget(g,2,new Size(108,100));g.ResetTransform();
    int ink=0,label=0;
    for(int y=10;y<86;y++)for(int x=0;x<108;x++){
     if(bitmap.GetPixel(x,y).ToArgb()==bg.ToArgb())continue;
     if(y>=50){label++;continue;}
     if((x-53.5)*(x-53.5)+(y-33.5)*(y-33.5)>14.5*14.5)return 65;
     ink++;
    }
    if(ink<205||ink>265||label<155)return 66;
    double angle=degrees*Math.PI/180;
    if(bitmap.GetPixel((int)(54+10*Math.Sin(angle)),(int)(34-10*Math.Cos(angle))).ToArgb()==bg.ToArgb())return 67;
   }
   using(form.radar=new Bitmap(336,336)){
    using(var fill=Graphics.FromImage(form.radar))fill.Clear(Color.Green);
    g.Clear(Color.Magenta);form.PaintRadar(g,new Rectangle(0,0,120,120));
    if(bitmap.GetPixel(16,16).ToArgb()!=Color.Magenta.ToArgb()||bitmap.GetPixel(60,60).G<100||!g.IsVisible(4,4))return 64;
    var pose=new double[]{20,30,20,30,.8,0,350,10,60,78,1,0};
    form.caption563="Cíl · 100 j.";form.Target563(pose,1000);pose[0]=23;pose[6]=10;
    form.Advance563(1016);
    if(form.rx563<=20||form.rx563>=23||form.body563<350||form.body563>360)return 81;
    for(int tick=1032;tick<=2100;tick+=16){
     form.Advance563(tick);
     g.Clear(Color.Magenta);form.PaintRadar(g,new Rectangle(0,0,120,120));
     if(bitmap.GetPixel(16,16).ToArgb()!=Color.Magenta.ToArgb()||bitmap.GetPixel(60,60).G<70||!g.IsVisible(4,4))return 82;
    }
    if(Math.Abs(form.rx563-23)>.01||Math.Abs(form.body563-10)>.2)return 83;
    form.Target563(new double[]{111,30,111,30,.8,0,-1000,45,300,450,1,0},2110);
    if(form.rx563!=111)return 84;
    form.active=true;
    var update=new Cmd{world=form.viewWorld,seq=form.seq,move565=new double[]{114,32,359,1}};
    if(!form.Move565(update)||form.scene563[0]!=114||form.scene563[7]!=1)return 85;
    form.displaySeq566=form.seq;form.waiting=true;form.seq++;
    if(!form.Move565(update))return 89;
    update.seq--;if(form.Move565(update))return 86;
    form.seq--;form.waiting=false;
    update.seq++;update.move565[0]=300;if(form.Move565(update))return 87;
    form.big=true;if(form.Move565(update))return 88;
    form.active=form.big=false;
    if(Damping571(0)!=13.5||Damping571(55)!=30||Damping571(23)<=13.5||Damping571(23)>=30)return 94;
    if(!Fresh571(110,119,100,123,16)||Fresh571(110,119,110,123,16)||Fresh571(110,119,100,170,16))return 95;
    form.Pace571(new Dictionary<string,object>{{"delay571",120}});
    if(form.delay571!=120||form.PrefetchDelay571()!=33)return 96;
    int previous=form.seq;form.seq=12;form.shown570=9;form.clocks570[10]=1000;
    if(!form.Accept570(10,1100)||form.Accept570(9,1100)||form.Accept570(10,1351)||form.Accept570(13,1100))return 91;
    form.Invalidate570();if(form.Accept570(10,1100))return 92;form.seq=previous;
    for(int hz=30;hz<=120;hz*=2){
     double xx=0,speed=0,yaw=0;
     for(int n=0;n<hz/5;n++){xx=Spring570(xx,100,ref speed,1.0/hz);yaw=Angle563(yaw,90,1-Math.Exp(-30.0/hz));}
     if(xx<95||xx>96||yaw<89||yaw>90)return 93;
    }
    form.waypoints565=new[]{new double[]{150,26,2,1,0,1},new double[]{70,60,3,0,1,0}};
    using(var icon=new Bitmap(48,48))using(var stream=new MemoryStream()){
     using(var cg=Graphics.FromImage(icon))cg.Clear(Color.Cyan);
     icon.Save(stream,ImageFormat.Png);
     form.Icons565(new[]{Convert.ToBase64String(stream.ToArray()),""});
     if(form.symbols565[0]==null)return 89;
    }
    form.PaintRadar(g,new Rectangle(0,0,120,120));
    if(bitmap.GetPixel(71,59).B<160)return 90;
    form.Icons565(new[]{"",""});
    form.PaintRadar(g,new Rectangle(0,0,120,120));form.Target563(null,2111);
   }
   form.radar=null;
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
  GreenChecks51(raw,bits.Stride,w,h,mask,queue,result);
  // The icon can touch the final word and OCR may turn it into a letter.
  if(boxes.Count>0)using(var g=Graphics.FromImage(b))g.FillRectangles(Brushes.White,boxes.ToArray());
  return result;
 }
 // A reward row has a green tick (two intersecting diagonal strokes),
 // distinct from the golden circular marker used by the Travel Log.
 static void GreenChecks51(byte[] raw,int stride,int w,int h,byte[] mask,int[] queue,List<int[]> result){
  Array.Clear(mask,0,mask.Length);
  for(int y=h/8;y<h*94/100;y++)for(int x=w/2;x<w*9/10;x++){
   int i=y*stride+4*x,g=raw[i+1];
   if(g>=110&&g-raw[i+2]>=35&&g-raw[i]>=14)mask[y*w+x]=1;
  }
  for(int p=w;p<mask.Length-w&&result.Count<280;p++){
   if(mask[p]!=1)continue;
   int count=1,x0=w,x1=0,y0=h,y1=0;
   mask[p]=2;queue[0]=p;
   for(int a=0;a<count;a++){
    int idx=queue[a],x=idx%w,y=idx/w;
    x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
    for(int r=idx-w;r<=idx+w;r+=w)for(int j=r-1;j<=r+1;j++)if(mask[j]==1){queue[count++]=j;mask[j]=2;}
   }
   int dx=x1-x0+1,dy=y1-y0+1;
   if(dx<Math.Max(12,h/76)||dx>h/15||dy<dx*.46||dy>dx*1.1||count<dx*dy*.10||count>dx*dy*.62)continue;
   int l=0,m=0,rgt=0,midTop=0,leftTop=0,rightLow=0;
   for(int i=0;i<count;i++){
    int x=(queue[i]%w-x0)*100/dx,y=(queue[i]/w-y0)*100/dy;
    if(x<21&&y>=22&&y<=74)l++;
    if(x>=23&&x<=55&&y>72)m++;
    if(x>=73&&y<28)rgt++;
    if(x>=23&&x<=55&&y<30)midTop++;
    if(x<17&&y<16)leftTop++;
    if(x>=78&&y>65)rightLow++;
   }
   if(l*24>count&&m*16>count&&rgt*21>count&&(midTop+leftTop+rightLow)*20<count)
    result.Add(new int[]{(x0+x1)/2,(y0+y1)/2,2});
  }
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
 // A single, read-only snapshot for context assistance. Never send pixels to the client.
 static int Scene34(){
  try{
   request35=Console.ReadLine()??"";
   bool fallback50=request35=="read-screen50";
   if(fallback50)request35="";
   if(request35==""){prev35=null;EndWatch35();}
   if(request35!=""&&(halt35&&escape35!=null||Down(119)||Down(27))){EndWatch35();prev35=null;Send(new{waiting=true,reason="stop"});return 0;}
   InitDpi();
   var w=GetForegroundWindow();RECT r;var loc=new Point();
   if(!GameWindow(w)||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.right<640||r.bottom<360||r.right>7680||r.bottom>4320||Down(27)){
    Send(new {waiting=true,reason="focus"});return 0;
   }
   var rect=new Rectangle(loc.X,loc.Y,r.right,r.bottom);
   var area=new Rectangle(loc.X,loc.Y,r.right,r.bottom*97/100);
   using(var b=new Bitmap(area.Width,area.Height)){
    bool used;
    if(fallback50){
     // Recovery only. No input tickets on screen-capture fallback.
     if(GetForegroundWindow()!=w||!SystemInformation.VirtualScreen.Contains(area)){Send(new {waiting=true,reason="focus"});return 0;}
     using(var g=Graphics.FromImage(b))g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
    }else if(!WishPixels(w,rect,area,b,out used)){Send(new {waiting=true,reason="blank"});return 0;}
    if(GetForegroundWindow()!=w||Empty22(b)){Send(new {waiting=true,reason="blank"});return 0;}
    return Describe34(b,r.bottom,w,area);
   }
  }catch{Send(new {error="OCR"});return 4;}
 }
 static long cpuAt50,cpuTicks50;
 static int Cpu50(Process proc){
  long at=DateTime.UtcNow.Ticks,ticks=proc.TotalProcessorTime.Ticks;
  int result=cpuAt50==0||at<=cpuAt50?-1:(int)Math.Min(100,Math.Max(0,Math.Round(100.0*(ticks-cpuTicks50)/(at-cpuAt50)/Environment.ProcessorCount)));
  cpuTicks50=ticks;cpuAt50=at;return result;
 }
 // White text on the golden header and pale blue text on paper need different contrast.
 // Only sample the two stat blocks of the active inventory card. Never add to input rows.
 static string[] StatCard50(Bitmap b,int fullHeight,List<Line35> rows){
  Line35 slot=null;
  foreach(var row in rows)if(row.x>=665&&row.x<=845&&row.y>=145&&row.y<=240&&
   Regex.IsMatch(row.t,@"^(Flower of Life|Plume of Death|Sands of Eon|Goblet of Eonothem|Circlet of Logos)$",RegexOptions.IgnoreCase)){
    if(slot!=null)return null;
    slot=row;
  }
  if(slot==null)return null;
  try{
   int x=slot.x*b.Width/1000-fullHeight/80,y=slot.y*b.Height/1000;
   using(var card=new Bitmap(506,606)){
    using(var g=Graphics.FromImage(card)){
     g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
     // The same pale row can disappear at one raster scale. Read a smaller
     // second rendering in the same OCR call and merge only missing labels.
     for(int i=0;i<3;i++){
      bool top=i==0;
      var src=new Rectangle(x,y+fullHeight*(top?44:254)/1000,fullHeight*(top?216:318)/1000,fullHeight*(top?98:142)/1000);
      if(!new Rectangle(Point.Empty,b.Size).Contains(src))return null;
      var dst=top?new Rectangle(10,12,324,147):i==1?new Rectangle(10,188,477,213):new Rectangle(10,425,365,163);
      var m=new ColorMatrix();
      for(int c=0;c<3;c++){
       m[0,c]=top?0:i==1?4:3;m[1,c]=0;m[2,c]=top?-6:0;m[4,c]=top?6:i==1?-2.7f:-2;
      }
      using(var attr=new ImageAttributes()){
       attr.SetColorMatrix(m);
       g.DrawImage(b,dst,src.X,src.Y,src.Width,src.Height,GraphicsUnit.Pixel,attr);
      }
     }
    }
    var lines=new List<Line35>();Recognize(card,null,null,null,lines);
    var head=new List<string>();var subs=new List<string>();
    foreach(var line in lines)(line.y<285?head:subs).Add(line.t);
    return new[]{String.Join("\n",head),String.Join("\n",subs)};
   }
  }catch{return null;}
 }
 // Additional text is for display only. It never becomes an input ticket or a click target.
 static void ReadRegion51(Bitmap src,Rectangle crop,int width,int pass,List<Line35> extra){
  if(!new Rectangle(Point.Empty,src.Size).Contains(crop)||crop.Width<12)return;
  using(var b=new Bitmap(width,Math.Max(12,width*crop.Height/crop.Width))){
   using(var g=Graphics.FromImage(b))using(var attr=new ImageAttributes()){
    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    var m=new ColorMatrix();
    if(pass==1){m.Matrix00=m.Matrix11=m.Matrix22=3.0f;m.Matrix40=m.Matrix41=m.Matrix42=-2f;}
    if(pass==2){for(int j=0;j<3;j++){m[0,j]=-3;m[1,j]=0;m[2,j]=3;m[4,j]=1;}}
    if(pass==4){for(int j=0;j<3;j++){m[0,j]=0;m[1,j]=-3.5f;m[2,j]=0;m[4,j]=3.5f;}}
    if(pass==3){for(int j=0;j<3;j++){m[0,j]=-2.8f;m[1,j]=0;m[2,j]=0;m[4,j]=2.8f;}}
    attr.SetColorMatrix(m);
    g.DrawImage(src,new Rectangle(Point.Empty,b.Size),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attr);
   }
   var lines=new List<Line35>();Recognize(b,null,null,null,lines);
   foreach(var l in lines){
    if(extra.Count>=42)break;
    l.x=(crop.X*1000+l.x*crop.Width)/src.Width;l.r=(crop.X*1000+l.r*crop.Width)/src.Width;
    l.y=(crop.Y*1000+l.y*crop.Height)/src.Height;
    if(pass==2)l.gold=true;
    l.px=l.px*crop.Height/b.Height;
    if(l.t.Length>0&&l.t.Length<220)extra.Add(l);
   }
  }
 }
 static string ReadTimer51(Bitmap b,int h,int cx,int cy,int scale){
  int rx=(int)Math.Round(h*.0225),ry=(int)Math.Round(h*.010);
  if(cx-rx<0||cy-ry<0||cx+rx>=b.Width||cy+ry>=b.Height)return null;
  int w=2*rx+1,hh=2*ry+1;
  int count=0,x0=w,x1=0,y0=hh,y1=0;
  using(var digit=new Bitmap(w,hh)){
   for(int y=0;y<hh;y++)for(int x=0;x<w;x++){
    var c=b.GetPixel(cx+x-rx,cy+y-ry);
    int val=Math.Min(c.R,Math.Min(c.G,c.B));
    int q=Math.Min(255,Math.Max(0,(251-val)*10));
    digit.SetPixel(x,y,Color.FromArgb(q,q,q));
    if(q>105)continue;
    count++;x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
   }
   int iw=x1-x0+1,ih=y1-y0+1;
   if(count<w*hh*.06||count>w*hh*.54||iw<h*.018||ih<h*.008||ih>h*.018||iw<1.38*ih||iw>3.41*ih||Math.Abs(x0+x1-w)>h*.008)return null;
   int tw=(int)Math.Round(iw*scale/(double)ih);
   using(var label=new Bitmap(scale*8+tw,scale*2))using(var g=Graphics.FromImage(label))
   using(var font=new Font("Segoe UI",scale*1.36f,FontStyle.Bold,GraphicsUnit.Pixel)){
    g.Clear(Color.White);
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    g.DrawString("Time 6",font,Brushes.Black,scale*.05f,scale*.1f);
    g.DrawString("8",font,Brushes.Black,scale*4.64f+tw,scale*.1f);
    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    g.DrawImage(digit,new Rectangle((int)(scale*4.79),scale/2,tw,scale),x0,y0,iw,ih,GraphicsUnit.Pixel);
    var m=Regex.Match(Regex.Replace(Recognize(label),@"\s+",""),@"^Time6(\d{1,2})[.,](\d)8$",RegexOptions.IgnoreCase);
    if(!m.Success||Int32.Parse(m.Groups[1].Value)>60)return null;
    return m.Groups[1].Value+"."+m.Groups[2].Value;
   }
  }
 }
 // Read the E glyphs on their own baseline. A loose HUD pass often drops the leading 1.
 static bool Cooldown51(Bitmap b,int h,List<Line35> extra){
  int cx=b.Width-(int)Math.Round(h*.2042),cy=(int)Math.Round(h*.91875);
  string value=ReadTimer51(b,h,cx,cy,40);
  if(value==null||value!=ReadTimer51(b,h,cx,cy,52)||value=="0.0")return false;
  extra.Add(new Line35{t="E "+value,x=(cx-h/50)*1000/b.Width,r=(cx+h/50)*1000/b.Width,y=cy*1000/b.Height,px=h/80});
  return true;
 }
 // The triangular selection marker joins the last glyph of short names.
 // Read only the shifted name strip, without the marker, HP or portrait.
 // Use one padded OCR pass for the four slots. Never infer a name from
 // its slot, and don't reuse a clipped prefix of a passive label.
 static void ShiftedName55(Bitmap b,int h,List<Line35> rows,List<Line35> extra,bool player){
  int width=b.Width,known=0;
  foreach(var list in new[]{rows,extra})foreach(var l in list){
   int d=(1000-l.r)*width/h;
   if(d<129||d>185||l.y<218||l.y>548||!Regex.IsMatch(l.t,@"^[A-Za-z][A-Za-z '-]{2,38}$"))continue;
   int slot=(int)Math.Round((l.y*b.Height/(double)h-249)/85);
   if(slot<0||slot>=4||Math.Abs(l.y*b.Height/(double)h-249-85*slot)>22)continue;
   if(d<=155)known|=1<<slot;
  }
  if(known==15||(!player&&(known&(known-1))==0))return;
  int right=width-(int)Math.Round(h*.166),left=width-(int)Math.Round(h*.367);
  int rh=(int)Math.Round(h*.030),rw=right-left;
  if(left<0||rh<12||rw<50)return;
  const int w=418,pad=32,pitch=94;
  int hh=w*rh/rw;
  using(var strip=new Bitmap(w+2*pad,pitch*4)){
   using(var g=Graphics.FromImage(strip)){
    g.Clear(Color.Black);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    for(int i=0;i<4;i++){
     if((known&(1<<i))!=0)continue;
     int cy=(int)Math.Round(h*(.249+i*.0847));
     g.DrawImage(b,new Rectangle(pad,i*pitch+(pitch-hh)/2,w,hh),left,cy-rh/2,rw,rh,GraphicsUnit.Pixel);
    }
   }
   var rect=new Rectangle(Point.Empty,strip.Size);
   var data=strip.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
   try{
    var bytes=new byte[data.Stride*strip.Height];
    System.Runtime.InteropServices.Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
    for(int j=0;j<bytes.Length;j+=4){
     int light=Math.Min(bytes[j],Math.Min(bytes[j+1],bytes[j+2]));
     bytes[j]=bytes[j+1]=bytes[j+2]=(byte)Math.Min(255,(255-light)*6);
    }
    System.Runtime.InteropServices.Marshal.Copy(bytes,0,data.Scan0,bytes.Length);
   }finally{strip.UnlockBits(data);}
   var detected=new List<Line35>();Recognize(strip,null,null,null,detected);
   foreach(var l in detected){
    int slot=l.y*4/1000;
    if(slot>=4||(known&(1<<slot))!=0||Math.Abs(l.y*4%1000-500)>225||l.px<16||l.px>63)continue;
    if(!Regex.IsMatch(l.t,@"^[A-Za-z][A-Za-z '-]{2,38}$"))continue;
    int end=(l.r*strip.Width/1000-pad);
    if(end<w-31||end>w+3||extra.Count>=42)continue;
    l.x=(left+(l.x*strip.Width/1000-pad)*rw/w)*1000/width;
    l.r=(left+end*rw/w)*1000/width;
    l.px=l.px*rw/w;l.y=(int)Math.Round(h*(249+84.7*slot)/b.Height);
    extra.Add(l);
   }
  }
 }
 static List<Line35> Focus51(Bitmap b,int h,string text,List<Line35> rows){
  var extra=new List<Line35>();
  try{
   int w=b.Width;
   bool world=false,speaker=false,caption=false,ability=false;
   foreach(var l in rows){
    if(l.x>800&&l.y>135&&l.y<695&&l.r<992)world=true;
    if(l.y>=650&&l.y<880&&Math.Abs(l.x+l.r-1000)<170&&l.gold)speaker=true;
    if(l.y>742&&l.y<965&&l.x<650&&l.r>350&&l.t.Length>6)caption=true;
    if(l.x>780&&l.y>=845&&l.y<=973&&Regex.IsMatch(l.t,@"^\d{1,2}[.,]\d$"))ability=true;
   }
   var opt=RegexOptions.IgnoreCase;
   if(Regex.IsMatch(text,@"\b(wish|wish[1l]|w[1l]sh|invocation|primogems?|wanderlust|history)\b",opt)&&!Regex.IsMatch(text,@"\b(item type|time received|wish type)\b",opt)){
    if(!Regex.IsMatch(text,@"\b(character event wish|weapon event wish|standard wish|chronicled wish|wanderlust invocation|epitome invocation)\b",opt)){
     var heading=new Rectangle(w*148/1000,h*174/1000,w*225/1000,h*76/1000);
     ReadRegion51(b,heading,940,3,extra);
     ReadRegion51(b,heading,830,1,extra);
    }
    return extra;
   }
   if(Regex.IsMatch(text,@"\b(inventory|materials|billet|destroy)\b",opt)&&!Regex.IsMatch(text,@"\b(set bonus|wish history)\b",opt)){
    ReadRegion51(b,new Rectangle(w-h*561/1000,h*108/1000,h*451/1000,h*58/1000),960,4,extra);
    return extra;
   }
   int partySlots=0;
   foreach(var l in rows)if(l.x>125&&l.x<860&&l.y>255&&l.y<360&&Regex.IsMatch(l.t,@"\b(lv\.?\s*\d{1,2}|level\s*\d{1,2})",opt))partySlots++;
   if(partySlots>=2||Regex.IsMatch(text,@"\b(party setup|quick setup|team bonus|deployed)\b",opt)){
    // White names against a cyan sky retain their strongest contrast in the red channel.
    ReadRegion51(b,new Rectangle(w*17/100,h*23/100,w*67/100,h*11/100),1900,3,extra);
    return extra;
   }
   if(Regex.IsMatch(text,@"\b(floor\s*\d+|daily commission rewards|exploration progress|original resin is|map pins|galesong hill)\b",opt)){
    ReadRegion51(b,new Rectangle(w*515/1000,0,w*20/100,h*145/1000),920,1,extra);
    return extra;
   }
   if(Regex.IsMatch(text,@"\b(Inventory|Item Type|Wish History|Set Bonus|Map Pins|Exploration Progress|Base ATK|Character Event Wish|Reputation Level)\b",opt))return extra;
   bool arrow51=Player221(b,(int)Math.Round(h*.1556),(int)Math.Round(h*.1146),h/5);
   if(arrow51||world)Cooldown51(b,h,extra);
   if(!arrow51&&(speaker||caption&&Regex.IsMatch(text,@"\b(Auto|Playing)\b",opt))){
    if(!speaker)ReadRegion51(b,new Rectangle(w*29/100,h*65/100,w*42/100,h*18/100),920,2,extra);
    if(!caption)ReadRegion51(b,new Rectangle(w*12/100,h*74/100,w*76/100,h*19/100),1450,1,extra);
   }else if(arrow51||world||rows.Count<9||Regex.IsMatch(text,@"\b(Enter|ms|Talk to|Speak with)\b",opt)){
    if(world||rows.Count<9)ReadRegion51(b,new Rectangle(w-h*307/1000,h*206/1000,h*164/1000,h*34/100),475,3,extra);
    if(arrow51||world)try{ShiftedName55(b,h,rows,extra,arrow51);}catch{}
    if(!ability){
     ReadRegion51(b,new Rectangle(w-h*338/1000,h*825/1000,h*307/1000,h*14/100),800,1,extra);
     bool foundTime=false; foreach(var row in extra)if(row.y>835&&Regex.IsMatch(row.t,@"^\d{1,2}[.,]\d{1,2}$"))foundTime=true;
     if(!foundTime){
      ReadRegion51(b,new Rectangle(w-h*266/1000,h*844/1000,h*126/1000,h*104/1000),425,3,extra);
      ReadRegion51(b,new Rectangle(w-h*144/1000,h*833/1000,h*116/1000,h*109/1000),415,3,extra);
     }
    }
    if(Regex.IsMatch(text,@"\b(talk|speak)\s+(to|with)\b",opt))
     ReadRegion51(b,new Rectangle(w*52/100,h*36/100,w*38/100,h*31/100),920,1,extra);
   }
  }catch{extra.Clear();}
  return extra;
 }
 // Only accept the number on a card with a unique, bright selection frame.
 // The local inventory grid has several unlabelled quantities in the same row.
 static bool BrightBorder51(Bitmap b,int x,int y){
  if(x<=0||x>=b.Width||y<=0||y>=b.Height)return false;
  var c=b.GetPixel(x,y);return c.R>=225&&c.G>=222&&c.B>=211&&Math.Abs(c.R-c.B)<36;
 }
 static bool Marked51(Bitmap b,int h,int x,int y){
  if(y<h*.143||y>h*.87)return false;
  for(int side=-1;side<=1;side+=2){
   bool edge=false;
   for(int dx=h*56/1000;dx<=h*67/1000&&!edge;dx++){
    int sx=x+side*dx,n=0;
    for(int k=0;k<15;k++)if(BrightBorder51(b,sx,y-h*(26+7*k)/1000))n++;
    if(n>=13)edge=true;
   }
   if(!edge)return false;
  }
  for(int dy=h*129/1000;dy<=h*142/1000;dy++){
   int n=0;
   for(int k=-6;k<=6;k++)if(BrightBorder51(b,x+k*h/125,y-dy))n++;
   if(n>=12)return true;
  }
  return false;
 }
 // A mouse hover enlarges another tile. Compare the item silhouette
 // with the large illustration in the right pane before trusting a border.
 static float[] GridIcon51(Bitmap b,int x,int y,int side){
  const int d=28;
  using(var a=new Bitmap(d,d)){
   using(var g=Graphics.FromImage(a)){
    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
    g.DrawImage(b,new Rectangle(0,0,d,d),x-side/2,y-side/2,side,side,GraphicsUnit.Pixel);
   }
   var rgb=new float[d*d*3];var v=new float[(d-10)*(d-6)*2];
   for(int j=0;j<d;j++)for(int i=0;i<d;i++){
    var c=a.GetPixel(i,j);int k=3*(j*d+i);rgb[k]=c.R;rgb[k+1]=c.G;rgb[k+2]=c.B;
   }
   int p=0;double mag=0;
   // Ignore the title strip that overlaps the top of the detail thumbnail.
   for(int j=7;j<d-3;j++)for(int i=3;i<d-3;i++)for(int dir=1;dir<=d;dir+=d-1){
    int k=(j*d+i)*3;float grad=0;
    for(int z=0;z<3;z++)grad+=Math.Abs(rgb[k+z-3*dir]-rgb[k+z+3*dir]);
    grad=Math.Max(0,Math.Min(grad-22,310));v[p++]=grad;mag+=grad*grad;
   }
   if(mag<120000)return null;
   float norm=(float)(1/Math.Sqrt(mag));for(int i=0;i<v.Length;i++)v[i]*=norm;
   return v;
  }
 }
 static Point FindIcon51(Bitmap b,int h,out bool hasDetail){
  var refs=new List<float[]>();
  foreach(int size in new[]{194,206,222,238})foreach(int off in new[]{-4,4,8}){
   var v=GridIcon51(b,b.Width-h*230/1000,h*(262+off)/1000,h*size/1000);
   if(v!=null)refs.Add(v);
  }
  // A highlighted grid card is slightly larger than its neighbours.
  // Compare it to the inner thumbnail as well as the unselected scale.
  foreach(int size in new[]{182,194})foreach(int off in new[]{0,3,6}){
   var v=GridIcon51(b,b.Width-h*222/1000,h*(262+off)/1000,h*size/1000);
   if(v!=null)refs.Add(v);
  }
  hasDetail=refs.Count>0;
  if(!hasDetail)return Point.Empty;
  double best=0,second=0;Point pos=Point.Empty;
  for(int j=0;j<5;j++)for(int i=0;i<8;i++){
   int x=(int)Math.Round(h*(.1656+.1354*i)),y=(int)Math.Round(h*(.2396+.162*j));
   double score=0;
   foreach(int size in new[]{114,120}){
    var v=GridIcon51(b,x,y-h*71/1000,h*size/1000);
    if(v==null)continue;
    foreach(var r in refs){double s=0;for(int k=0;k<v.Length;k++)s+=v[k]*r[k];score=Math.Max(score,s);}
   }
   if(score>best){second=best;best=score;pos=new Point(x,y);}
   else second=Math.Max(second,score);
  }
  
  return best>.67&&best-second>.095?pos:Point.Empty;
 }
 static int SelectedCount51(Bitmap b,int h,List<Line35> rows){
  int value=-1;
  bool grid=Math.Abs((double)b.Width/h-16.0/9)<.015;
  var candidates=new List<Point>();
  if(grid){
   for(int j=0;j<5;j++)for(int i=0;i<8;i++){
    int x=(int)Math.Round(h*(.1656+.1354*i)),y=(int)Math.Round(h*(.2396+.162*j));
    if(Marked51(b,h,x,y))candidates.Add(new Point(x,y));
   }
  }else{
   foreach(var l in rows){
    if(l.x<42||l.r>664||l.y<140||l.y>935||!Regex.IsMatch(l.t,@"^\d{1,5}$"))continue;
    int x=(l.x+l.r)*b.Width/2000,y=l.y*b.Height/1000;
    if(Marked51(b,h,x,y))candidates.Add(new Point(x,y));
   }
  }
  bool hasDetail=false;
  var sel=grid?FindIcon51(b,h,out hasDetail):Point.Empty;
  if(sel.IsEmpty){
   // A hover outline alone cannot resolve conflicting detail artwork.
   if(hasDetail||candidates.Count!=1)return -1;
   sel=candidates[0];
    }
  if(grid)sel.Y+=(int)Math.Round(h*.0014);
  int half=h*48/1000,cy=h*12/1000;
  // Make a single printed number readable for Windows OCR. Crop only dark
  // ink within the selected card's pale count strip, never the source text.
  int left=half,right=-half,top=cy,bottom=-cy,low=765;
  for(int dy=-cy;dy<=cy;dy++)for(int dx=-half;dx<=half;dx++){
   var c=b.GetPixel(sel.X+dx,sel.Y+dy);
   if(c.R+c.G+c.B>515||c.R>c.B+42||c.G>c.B+42)continue;low=Math.Min(low,c.R+c.G+c.B);
   left=Math.Min(left,dx);right=Math.Max(right,dx);top=Math.Min(top,dy);bottom=Math.Max(bottom,dy);
  }
  int height=bottom-top+1,width=right-left+1;
  
  if(height<h*.008||height>h*.025||width<height*.21||width>height*5.2||Math.Abs(left+right)>h*.018||top<=-cy||bottom>=cy||left<=-half||right>=half)return -1;
  int votes=0;
  foreach(int size in new[]{40,52,64,46,58}){
   int tw=(int)Math.Round(width*size/(double)height);
   using(var label=new Bitmap(size*7+tw,size*2))using(var g=Graphics.FromImage(label))
   using(var digit=new Bitmap(width,height))
   using(var font=new Font("Segoe UI",size*1.36f,FontStyle.Bold,GraphicsUnit.Pixel)){
    // Normalise the blue-grey number separately from the warm stars above it.
    for(int y=0;y<height;y++)for(int x=0;x<width;x++){
     var rgb=b.GetPixel(sel.X+left+x,sel.Y+top+y);
     int ink=Math.Max(0,Math.Min(255,(rgb.R+rgb.G+rgb.B-low-20)*255/Math.Max(70,(700-low)*65/100)));
     if(rgb.R>rgb.B+42||rgb.G>rgb.B+42)ink=255;
     digit.SetPixel(x,y,Color.FromArgb(ink,ink,ink));
    }
    // A single digit can be discarded by the Windows line detector. Fixed
    // neighbours keep it on a baseline and must themselves be read correctly.
    g.Clear(Color.White);
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    g.DrawString("Qty 6",font,Brushes.Black,size*.05f,size*.1f);
    g.DrawString("8",font,Brushes.Black,size*3.84f+tw,size*.1f);
    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    g.DrawImage(digit,new Rectangle((int)(size*4.02),size/2,tw,size),0,0,width,height,GraphicsUnit.Pixel);
    var qtytext=Recognize(label);
    var m=Regex.Match(Regex.Replace(qtytext,@"\s+",""),@"^(?:Qty?)?6([1-9]\d{0,4})8$",RegexOptions.IgnoreCase);
    if(!m.Success)continue;
    int n=Int32.Parse(m.Groups[1].Value);
    if(value>0&&value!=n)return -1;
    value=n;if(++votes==2)return value;
   }
  }
  return -1;
 }
 static int Describe34(Bitmap b,int fullHeight,IntPtr w,Rectangle area=default(Rectangle)){
  var elapsed=Stopwatch.StartNew();
  // Mask only the UID strip, before any focused OCR pass. Do not mask the E/Q timers.
  int safeHeight=fullHeight*97/100;
  if(b.Height>safeHeight)using(var cover=Graphics.FromImage(b))cover.FillRectangle(Brushes.Black,0,safeHeight,b.Width,b.Height-safeHeight);
  int gems=-1,fate=-1;
  int width=Math.Min(b.Width,(int)(fullHeight*1.82))*34/100;
  int lights=0,all=0;
  for(int sy=0;sy<b.Height;sy+=Math.Max(1,b.Height/32))for(int sx=0;sx<b.Width;sx+=Math.Max(1,b.Width/64)){
   var c=b.GetPixel(sx,sy);all++;if(c.R>=247&&c.G>=247&&c.B>=247)lights++;
  }
  int clipping=100*lights/all;
  bool bright=clipping>14;
  var hud=new List<string>();var detail=new List<string>();
  double factor=Math.Min(1.45,Math.Min(1820.0/b.Width,1200.0/b.Height));
  using(var scaled=new Bitmap((int)(factor*b.Width),(int)(factor*b.Height))){
   using(var g=Graphics.FromImage(scaled)){
    g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(b,new Rectangle(Point.Empty,scaled.Size));
    
   }
   var rows=new List<Line35>();
   if(bright){
    // Expand highlight contrast without modifying the source image or counter strip.
    using(var g=Graphics.FromImage(scaled))using(var ia=new ImageAttributes()){
     var matrix=new ColorMatrix();matrix.Matrix00=matrix.Matrix11=matrix.Matrix22=1.28f;
     matrix.Matrix40=matrix.Matrix41=matrix.Matrix42=-.28f;
     ia.SetColorMatrix(matrix);g.InterpolationMode=InterpolationMode.HighQualityBilinear;
     g.DrawImage(b,new Rectangle(Point.Empty,scaled.Size),0,0,b.Width,b.Height,GraphicsUnit.Pixel,ia);
     
    }
   }
   string text=Recognize(scaled,null,hud,detail,rows);
   var stats50=StatCard50(b,fullHeight,rows);
   if(Regex.IsMatch(text,@"\b(w[1il]sh(?:[1l]|10)?|invocation|history|wanderlust|intertwined fate|acquaint fate|primogems?)\b",RegexOptions.IgnoreCase)){
    using(var strip=b.Clone(new Rectangle(b.Width-width,0,width,fullHeight/10),PixelFormat.Format32bppArgb)){
     // A failed Fate glyph must not erase a separately validated
     // Primogem counter. The manual scanner still requires both.
     if(!Counters22(strip,out gems,out fate))fate=-1;
    }
   }
   int fontPx=0;var heights=new List<int>();foreach(var line in rows)if(line.px>=8&&line.px<=90)heights.Add(line.px);
   if(heights.Count>0){heights.Sort();fontPx=(int)Math.Round(heights[heights.Count/2]/factor);}
   FindF35(scaled,rows,text);
   var extra51=Focus51(b,fullHeight,text,rows);
   int selected51=Regex.IsMatch(text,@"\b(inventory|materials|billet|destroy)\b",RegexOptions.IgnoreCase)?SelectedCount51(b,fullHeight,rows):-1;
   if(w!=IntPtr.Zero&&(w!=GetForegroundWindow()||Down(27))){Send(new {waiting=true,reason="focus"});return 0;}
   string ticket;var action=Input35(w,area,rows,elapsed.ElapsedMilliseconds,out ticket);
   int cpu50=-1,ram50=-1;
   using(var proc=Process.GetCurrentProcess()){cpu50=Cpu50(proc);ram50=(int)(proc.WorkingSet64/1048576);}
   Send(new {extra51=extra51,selected51=selected51,stats50=stats50,cpu50=cpu50,ram50=ram50,width40=b.Width,height40=fullHeight,clip40=clipping,font40=fontPx,ms40=elapsed.ElapsedMilliseconds,d35=rows,ticket35=ticket,status35=action,text=text.Substring(0,Math.Min(12000,text.Length)),hud=String.Join("\n",hud),detail=String.Join("\n",detail),gems=gems,fate=fate});
  }
  return 0;
 }
 // Coordinates are normalized to the captured area. No input accepts client coordinates.
 sealed class Line35 {public string t;public int x,y,r,px;public bool gold,dark;}
 static Line35 Row35(Bitmap b,string text,Windows.Foundation.Rect a,Windows.Foundation.Rect z){
  int x=Math.Max(0,(int)a.X),r=Math.Min(b.Width-1,(int)(z.X+z.Width)),y=Math.Max(0,(int)a.Y),bottom=Math.Min(b.Height-1,(int)(a.Y+a.Height));
  int gold=0,dark=0,total=0;
  if((x>=b.Width*.48||y>b.Height*.64)&&r>x){
   for(int i=x;i<=r;i+=Math.Max(1,(r-x)/80))for(int j=y;j<=bottom;j+=2){
    var c=b.GetPixel(i,j);total++;
    if(c.R>=174&&c.G>=114&&c.R>=c.G&&c.G>c.B+32)gold++;
    if(c.R<160&&c.G<160&&c.B<170)dark++;
   }
  }
  return new Line35{px=bottom-y,t=text.Trim(),x=x*1000/b.Width,r=r*1000/b.Width,y=(y+bottom)*500/b.Height,gold=gold>=4&&gold*30>total,dark=dark*2>total};
 }
 // A single F is often discarded by the line OCR. Look for its vertical and two
 // horizontal strokes on the selected row only, including a dark glyph on a pale key.
 static void FindF35(Bitmap b,List<Line35> rows,string text){
  if(rows.Count>=60||!Regex.IsMatch(text,@"\b(talk|speak) (to|with)\b",RegexOptions.IgnoreCase))return;
  Line35 label=null;
  foreach(var l in rows){
   if(l.t=="F"||l.t.StartsWith("F "))return;
   if(l.x>=525&&l.x<=800&&l.y>310&&l.y<740&&l.dark&&l.t.Length>2&&l.t.Length<50&&Regex.IsMatch(text,@"\b(talk|speak) (to|with) "+Regex.Escape(l.t)+@"(\s|$)",RegexOptions.IgnoreCase)){
    if(label!=null)return;label=l;
   }
  }
  if(label==null)return;
  int left=b.Width*Math.Max(480,label.x-155)/1000,right=b.Width*(label.x-8)/1000,cy=label.y*b.Height/1000,top=cy-b.Height*24/1000;
  int h=2*(cy-top)+1,w=right-left;
  if(w<10||h<12)return;
  var lum=new int[w*h];
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   var c=b.GetPixel(x+left,y+top);lum[y*w+x]=(c.R+2*c.G+c.B)/4;
  }
  for(int mode=0;mode<2;mode++){
   var on=new bool[w*h];for(int i=0;i<on.Length;i++)on[i]=mode==0?lum[i]>190:lum[i]<118;
   var queue=new int[w*h];
   for(int at=0;at<on.Length;at++){
    if(!on[at])continue;
    int x0=w,x1=0,y0=h,y1=0,n=1;
    queue[0]=at;on[at]=false;
    for(int q=0;q<n;q++){
     int i=queue[q],x=i%w,y=i/w;
     x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x);y1=Math.Max(y1,y);
     for(int d=0;d<4;d++){
      int j=i+(d==0?1:d==1?-1:d==2?w:-w);
      if(j>=0&&j<on.Length&&on[j]&&Math.Abs(j%w-x)<=1){on[j]=false;queue[n++]=j;}
     }
    }
    int cw=x1-x0+1,ch=y1-y0+1;
    if(x0<2||y0<1||x1>=w-2||y1>=h-1||cw<5||ch<b.Height*.011||ch>b.Height*.031||cw<ch*.43||cw>ch*.86||Math.Abs(y0+y1-h)>ch*.8)continue;
    int stem=0,bar=0,mid=0,foot=0;
    for(int q=0;q<n;q++){
     double x=(queue[q]%w-x0+.5)/cw,y=(queue[q]/w-y0+.5)/ch;
     if(x<.32)stem++;
     if(x>.42&&y<.24)bar++;
     if(x>.42&&y>.36&&y<.67)mid++;
     if(x>.46&&y>.7)foot++;
    }
    if(stem<cw*ch*.16||bar<cw*ch*.049||mid<cw*ch*.033||foot>cw*ch*.015)continue;
    var xkey=(x0+left)*1000/b.Width;
    if(xkey<480||xkey>=label.x)continue;
    rows.Add(new Line35{t="F",x=xkey,r=(x1+left)*1000/b.Width,y=label.y});return;
   }
  }
 }
 sealed class Observation35{
  public string ticket=Guid.NewGuid().ToString("N"),key,role;
  public IntPtr w;
  public Rectangle area;
  public Stopwatch age=Stopwatch.StartNew();
  public List<Line35> rows;
  public Point target;
 }
 static Observation35 prev35;
 static string request35="",sent35="";
 static Stopwatch actionAge35=Stopwatch.StartNew();
 static volatile bool halt35;
 static System.Threading.Timer escape35;
 static int generation35;
 static void EndWatch35(){
  if(escape35!=null){escape35.Dispose();escape35=null;}
  Interlocked.Increment(ref generation35);
 }
 static void Watch35(IntPtr w){
  if(escape35!=null)return;
  int watch=Interlocked.Increment(ref generation35);halt35=false;var limit=Stopwatch.StartNew();
  escape35=new System.Threading.Timer(delegate(object state){
   if(watch==generation35&&(limit.ElapsedMilliseconds>=900000||Down(27)||Down(119)||GetForegroundWindow()!=w))halt35=true;
  },null,0,35);
 }
 static bool Ready35(Observation35 a){
  RECT r;var loc=new Point();
  return !halt35&&a.w!=IntPtr.Zero&&GetForegroundWindow()==a.w&&GameWindow(a.w)&&GetClientRect(a.w,out r)&&ClientToScreen(a.w,ref loc)&&
   loc==a.area.Location&&a.area.Width==r.right&&a.area.Height==r.bottom*97/100&&a.age.ElapsedMilliseconds<1200&&
   !Down(27)&&!Down(119)&&!Down(1)&&!Down(2)&&!Down(16)&&!Down(17)&&!Down(18)&&!Down(32)&&!Down(70)&&!Down(91)&&!Down(92);
 }
 [StructLayout(LayoutKind.Explicit,Size=40)]struct Key35{
  [FieldOffset(0)]public uint type;
  [FieldOffset(8)]public ushort code;
  [FieldOffset(12)]public uint flags;
 }
 [DllImport("user32.dll",EntryPoint="SendInput")]static extern uint Press35(uint count,Key35[] pair,int size);
 static string Act35(Observation35 a){
  if(!Ready35(a))return "stop";
  if(a.role=="advance"||a.role=="talk"||a.role=="answer"){
   ushort code=(ushort)(a.role=="advance"?32:70);
   var keys=new[]{new Key35{type=1,code=code},new Key35{type=1,code=code,flags=2}};
   if(!Ready35(a))return "stop";
   uint sent=Press35(2,keys,40);if(sent==1)Press35(1,new[]{keys[1]},40);
   return sent==2?"sent":"blocked";
  }
  if(a.role!="pick"&&a.role!="skip")return "stop";
  Point old,at;var hit=a.target;
  if(!a.area.Contains(hit)||WindowFromPoint(hit)!=a.w||!GetCursorPos(out old))return "blocked";
  if(!Ready35(a)||!SetCursorPos(hit.X,hit.Y))return "blocked";
  try{
   Thread.Sleep(45);
   if(!GetCursorPos(out at)||!OnArrow(at,hit)||WindowFromPoint(hit)!=a.w||!Ready35(a))return "blocked";
   var pair=new[]{MouseButton(2),MouseButton(4)};
   uint n=SendInput(2,pair,Marshal.SizeOf(typeof(MouseInput)));
   if(n==1)SendInput(1,new[]{pair[1]},Marshal.SizeOf(typeof(MouseInput)));
   return n==2?"sent":"blocked";
  }finally{if(GetForegroundWindow()==a.w&&GetCursorPos(out at)&&OnArrow(at,hit))SetCursorPos(old.X,old.Y);}
 }
 static bool Valid35(Observation35 prev,Observation35 now,string token){
  if(prev==null||now==null||prev.ticket!=token||prev.w!=now.w||now.w==IntPtr.Zero||prev.area!=now.area||
   prev.age.ElapsedMilliseconds>=2600||now.age.ElapsedMilliseconds>=1200||prev.key!=now.key||prev.rows.Count!=now.rows.Count)return false;
  for(int i=0;i<prev.rows.Count;i++){
   var a=prev.rows[i];var b=now.rows[i];
   if(a.t!=b.t||a.gold!=b.gold||a.dark!=b.dark||Math.Abs(a.x-b.x)>6||Math.Abs(a.y-b.y)>6||Math.Abs(a.r-b.r)>6)return false;
  }
  return true;
 }
 static string Input35(IntPtr w,Rectangle area,List<Line35> rows,long cost,out string ticket){
  ticket="";var prev=prev35;prev35=null;
  if(w==IntPtr.Zero||request35==""){EndWatch35();return "";}
  Watch35(w);
  if(halt35||Down(119)||Down(27)||GetForegroundWindow()!=w){EndWatch35();return "stop";}
  if(cost>1100||rows.Count==0||rows.Count>=120)return "wait";
  bool auto=false,speaker=false,caption=false,menu=false;
  int choices=0,markers=0;var key=new StringBuilder();
  foreach(var l in rows){
   string t=l.t.ToLowerInvariant();
   if(l.x<215&&l.y<170&&Regex.IsMatch(t,@"\b(auto|playing|stop auto)\b"))auto=true;
   if(l.y>=680&&l.y<=871&&Math.Abs(l.x+l.r-1000)<160&&l.gold)speaker=true;
   if(l.y>=775&&l.y<=975&&l.x<650&&l.r>235&&t.Length>4)caption=true;
   if(l.x>=515&&l.r<=968&&l.y>210&&l.y<790&&l.dark&&t.Length>1)choices++;
   if(l.x>=480&&l.y>210&&l.y<790&&Regex.IsMatch(l.t,@"^F(\s|$)"))markers++;
   if(Regex.IsMatch(t,@"\b(wish|shop|purchase|exchange|confirm purchase|rewards?|inventory|teleport|destroy|resin|primogems?|fate|mora|sell|buy|obtain|submit|redeem|payment|battle pass|craft|enhance|consume|spend|give up|abandon|genesis crystals?|discard|delete|claim|unlock)\b"))menu=true;
   key.Append(l.t).Append('|');
  }
  if(menu)return "wait";
  var a=new Observation35{w=w,area=area,key=key.ToString(),rows=rows};
  if(!auto&&!speaker&&!caption&&rows.Count>35)return "wait";
  if(a.key!=sent35&&actionAge35.ElapsedMilliseconds>2800)sent35="";
  var p=request35.Split(',');
  if(p.Length==1){prev35=a;ticket=a.ticket;return "";}
  int i;
  if(p.Length!=3||!Int32.TryParse(p[2],out i)||i<0||i>=rows.Count||!Valid35(prev,a,p[0])||a.key==sent35||actionAge35.ElapsedMilliseconds<650)return "wait";
  var row=rows[i];a.role=p[1];
  bool dialogue=auto&&speaker&&caption;
  bool option=row.x>=515&&row.r<=968&&row.y>210&&row.y<790&&row.dark;
  bool fkey=Regex.IsMatch(row.t,@"^F\s+\S",RegexOptions.IgnoreCase);
  foreach(var l in rows)if(l.t=="F"&&Math.Abs(l.y-row.y)<16&&l.x>=480&&l.r<=row.x&&l.r>row.x-175)fkey=true;
  bool valid=(a.role=="advance"&&dialogue&&choices==0&&row.y>=775)||
   (a.role=="pick"&&dialogue&&option&&choices>0&&choices<=6)||
   (a.role=="answer"&&dialogue&&option&&choices>0&&choices<=6&&markers==1&&fkey)||
   (a.role=="talk"&&!auto&&!speaker&&!caption&&option&&choices>0&&choices<=6&&markers==1&&fkey&&Regex.IsMatch(a.key,@"\b(talk|speak) (to|with) "+Regex.Escape(Regex.Replace(row.t,@"^F\s+",""))+@"\|",RegexOptions.IgnoreCase))||
   (a.role=="skip"&&row.x>785&&row.y<155&&choices==0&&((Regex.IsMatch(row.t,@"^Skip (cutscene|cinematic)$",RegexOptions.IgnoreCase)&&rows.Count<9)||(dialogue&&row.t=="Skip")));
  if(!valid)return "wait";
  a.target=new Point(area.Left+(row.x+row.r)*area.Width/2000,area.Top+row.y*area.Height/1000);
  string status=Act35(a);sent35=a.key;actionAge35.Restart();return status;
 }
 // Independent, click-through hints. No game input or rendering hook.
 sealed class Advice40:Form{
  public string[] lines{get;set;}public int x{get;set;}public int y{get;set;}public int size{get;set;}public int opacity{get;set;}
  static readonly object gate=new object();
  static Thread thread;
  static string next="";
  static long expires;
  static IntPtr owner;
  static volatile bool disabled,painted50;
  static int generation;
  int shown=-1;
  long nextTop51;
  sealed class TipLayout {public string[] lines{get;set;}public int x{get;set;}public int y{get;set;}public int size{get;set;}public int opacity{get;set;}}
  public static int Push(string input){
   bool open=false;var w=GetForegroundWindow();
   lock(gate){
    expires=0;generation++;
    if(input.Length>1&&input.Length<3800&&GameWindow(w)){
     next=input;owner=w;expires=DateTime.UtcNow.Ticks+TimeSpan.TicksPerSecond*4;open=true;
     if(thread==null){
      thread=new Thread(delegate(){try{using(var h=new Advice40())Application.Run(h);}catch{disabled=true;}});
      thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();
     }
    }
   }
   Send(new{ok=!disabled,active=open&&!disabled,visible=painted50&&open&&!disabled});return 0;
  }
  protected override bool ShowWithoutActivation {get{return true;}}
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
  readonly System.Windows.Forms.Timer pulse40=new System.Windows.Forms.Timer();
  bool excluded;
  public Advice40(){
   FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
   BackColor=Color.FromArgb(16,23,40);DoubleBuffered=true;Opacity=0;Size=new Size(2,2);
   pulse40.Tick+=delegate{Refresh40();};pulse40.Interval=120;pulse40.Start();
  }
  protected override void OnShown(EventArgs e){base.OnShown(e);excluded=SetWindowDisplayAffinity(Handle,17);if(!excluded)disabled=true;}
  protected override void Dispose(bool disposing){if(disposing)pulse40.Dispose();base.Dispose(disposing);}
  void Refresh40(){
   string str;IntPtr target;long until;int seq;
   lock(gate){str=next;until=expires;target=owner;seq=generation;}
   var p=new Point();RECT r;
   if(!excluded||DateTime.UtcNow.Ticks>=until||target!=GetForegroundWindow()||!GetClientRect(target,out r)||!ClientToScreen(target,ref p)||r.right<640||r.bottom<360){painted50=false;if(Visible)Hide();return;}
   if(seq!=shown){
    try{
     var cfg=new JavaScriptSerializer().Deserialize<TipLayout>(str);
     if(cfg.lines==null||cfg.lines.Length==0||cfg.lines.Length>4){painted50=false;Hide();return;}
     lines=cfg.lines;x=cfg.x;y=cfg.y;size=cfg.size;opacity=cfg.opacity;shown=seq;
    }catch{Hide();return;}
    Invalidate();
   }
   double k=Math.Max(.73,Math.Min(2.5,r.bottom/1080.0*Math.Min(155,Math.Max(65,size))/100));
   int width=Math.Min(r.right,(int)(ClipWidth50()*k)),height=Math.Min(r.bottom,(int)((24+lines.Length*25)*k));
   var box=new Rectangle(p.X+(r.right-width)*Math.Min(100,Math.Max(0,x))/100,p.Y+(r.bottom-height)*Math.Min(100,Math.Max(0,y))/100,width,height);
   if(Bounds!=box)Bounds=box;
   double alpha=Math.Max(30,Math.Min(100,opacity))/100.0;
   if(Opacity!=alpha)Opacity=alpha;
   if(!Visible){Show();nextTop51=0;}
   long now=DateTime.UtcNow.Ticks;
   if(now>=nextTop51){
    bool above=SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0013)&&IsWindowVisible(Handle)&&CardPanel.AheadOf(Handle,target);
    nextTop51=now+(above?850:220)*TimeSpan.TicksPerMillisecond;
    painted50=above&&Visible&&Opacity>0;
   }
  }
  int ClipWidth50(){int n=0;if(lines!=null)foreach(var s in lines)n=Math.Max(n,(s??"").Length);return Math.Max(418,Math.Min(700,30+n*8));}
  protected override void OnPaint(PaintEventArgs e){
   if(lines==null)return;
   var g=e.Graphics;g.ScaleTransform(ClientSize.Width/(float)ClipWidth50(),ClientSize.Height/(24f+lines.Length*25f));
   g.FillRectangle(Brushes.MediumAquamarine,0,0,4,150);
   using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
   for(int i=0;i<lines.Length;i++)using(var f=new Font("Segoe UI",i==0?17:15,i==0?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
    g.DrawString(lines[i]??"",f,i==0?Brushes.Aquamarine:Brushes.White,new RectangleF(15,9+i*25,ClipWidth50()-26,25),fmt);
  }
 }
 static int ScanLoop(){
  var original=Console.In;
  try{
   using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8)){
    for(string line;(line=input.ReadLine())!=null;){
     int k=line.IndexOf('|');if(k<1||k>24||line.Length>460030){Send(new {error="OCR"});continue;}
     string mode=line.Substring(0,k);
     if(mode=="--tip40"){Advice40.Push(line.Substring(k+1));continue;}
     if(mode!="--scene34"){prev35=null;EndWatch35();}
     if(mode!="--scene34"&&mode!="--quest-advance"&&mode!="--quest-photo"&&mode!="--quest-archive"&&mode!="--quest-window"&&mode!="--quest-scroll"&&mode!="--ocr"&&mode!="--wish-window"&&mode!="--wish-image"&&mode!="--wish-next"&&mode!="--wallet"&&mode!="--wallet-image"&&mode!="--wish-sample"&&mode!="--wallet-sample"){
      Send(new {error="OCR"});continue;
     }
     using(var body=new StringReader(line.Substring(k+1)+"\n")){
      Console.SetIn(body);
      int status=mode=="--scene34"?Scene34():mode=="--quest-photo"?ReadOCR(true):mode=="--quest-advance"?ReadArchive23(true):mode=="--quest-archive"?ReadArchive23():mode.StartsWith("--quest-")?ReadQuest22(mode=="--quest-scroll"):mode=="--ocr"?ReadOCR():ReadWish(mode);
      if(status==2||status==3)Send(new {error="OCR"});
      if(status!=0)engine=null;
      Console.SetIn(original);
     }
    }
   }
  }finally{EndWatch35();EndWishCapture();Console.SetIn(original);engine=null;}
  return 0;
 }
 // Optional, session-only watcher. Never opens a game or requests elevated privileges.
 static bool Running50(string name){
  int session;using(var self=Process.GetCurrentProcess())session=self.SessionId;bool found=false;foreach(var p in Process.GetProcessesByName(name))using(p){try{if(p.SessionId==session)found=true;}catch{}}
  return found;
 }
 static int Watch50(){
  bool unique;
  using(var guard=new Mutex(true,@"Local\TeyvatAtlasWatcher50",out unique)){
   if(!unique)return 0;
   string marker=Path.Combine(Directory.GetCurrentDirectory(),"session-watch50.flag");
   string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Teyvat Atlas","TeyvatAtlas.exe");
   bool was=true;
   while(File.Exists(marker)&&File.Exists(exe)){
    bool playing=Running50("GenshinImpact")||Running50("YuanShen");
    if(playing&&!was&&!Running50("TeyvatAtlas")){
     try{using(Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)})){} }catch{return 3;}
    }
    was=playing;Thread.Sleep(4000);
   }
  }
  return 0;
 }
 [STAThread] static int Main(string[] args){
  if(args.Length==1&&args[0]=="--watch50")return Watch50();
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
   try{using(var match=new Native16(true))using(var cap=new Native16(false)){cap.Reset();if(!cap.CheckHDR())return 17;if(!match.CheckPanel52())return 18;Send(new {position56="gh-position-515",panel52=true,native=true,hdrCurve=true,mode="atlas160",helper="gh514-fsm",hybrid="gh-cv-514",worldCV="gh-world-514",engine52="gh-cv-515",rotation52=Rotation52()});return 0;}}
   catch(Exception e){Console.Error.WriteLine(e.Message);return 16;}
  }
  if(args.Length==1&&args[0]=="--scene-photo"){
   using(var stream=new MemoryStream(Convert.FromBase64String(Console.ReadLine())))
   using(var b=new Bitmap(stream))return Describe34(b,b.Height,IntPtr.Zero);
  }
  if(args.Length==1&&args[0]=="--scan-session")return ScanLoop();
  if(args.Length==1&&args[0]=="--compare580")return Compare580();
  if(args.Length==1&&args[0]=="--bench580")return Bench580();
  if(args.Length==1&&args[0]=="--check580")return Check580();
  if(args.Length==1&&args[0]=="--check14"){int code=Check14();if(code==0)code=CheckCircle();Send(new {mode="atlas140",code=code});return code;}
  if(args.Length==1&&(args[0]=="--wallet"||args[0]=="--wallet-image"||args[0]=="--wallet-sample"||args[0]=="--wish-next"||args[0]=="--wish-window"||args[0]=="--wish-image"||args[0]=="--wish-sample")){try{return ReadWish(args[0]);}finally{EndWishCapture();}}
  if(args.Length==1&&(args[0]=="--overlay-check"||args[0]=="--overlay-demo"))return TestOverlay(args[0]=="--overlay-demo");
  if(args.Length==1&&args[0]=="--loot-test51")return ReadOCR(false,true);
  if(args.Length==1&&args[0]=="--ocr")return ReadOCR();
  if(args.Length==1&&args[0]=="--ocr-test"){
   using(var b=new Bitmap(700,96))using(var g=Graphics.FromImage(b))using(var font=new Font("Arial",32,FontStyle.Bold)){
    g.Clear(Color.White);g.DrawString("Mora 12345",font,Brushes.Black,12,12);
    Send(new {text=Recognize(b)});return 0;
   }
  }
  if(args.Length==1&&args[0]=="--check"){
   if(Area(new Rectangle(0,0,1920,1080),new double[]{156,135,190},true).Width!=950)return 2;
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
    if(bits[0]!=(1|4|32)||bits[1]!=(2|16))return 9;
   }
   using(var probeCV=new Native16(true))
   using(var strip=new Bitmap(141,286)){
    var rect=new Rectangle(0,0,2560,1440);
    using(var g=Graphics.FromImage(strip))g.Clear(Color.White);
    if(probeCV.ReadSlider(strip,rect,24,577,2)!=0)return 21;
    using(var g=Graphics.FromImage(strip))using(var t=Pattern(31))g.DrawImageUnscaled(t,40,127);
    double scale=probeCV.ReadSlider(strip,rect,24,577,2);
    if(!(scale>1.0&&scale<1.24))return 22;
     var area=SliderArea56(rect);
     using(var probe56=new Bitmap(area.Width,area.Height)){
      using(var g=Graphics.FromImage(probe56))g.Clear(Color.White);
      if(probeCV.ReadSlider(probe56,rect,area.Left,area.Top,-1)!=0)return 23;
      using(var g=Graphics.FromImage(probe56))using(var t=Pattern(31))g.DrawImageUnscaled(t,64-area.Left,704-area.Top);
      if(probeCV.ReadSlider(probe56,rect,area.Left,area.Top,-1)!=1)return 24;
     }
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
   using(var pins=new Bitmap(512,512)){
    using(var g=Graphics.FromImage(pins)){
     g.Clear(Color.White);
     for(int i=1;i<=5;i++)g.FillPolygon(Brushes.Cyan,new[]{new Point(80*i,99),new Point(80*i-4,104),new Point(80*i,109),new Point(80*i+4,104)});
     g.FillEllipse(Brushes.Cyan,244,244,24,24);g.FillRectangle(Brushes.Cyan,0,100,2,150);
    }
    var pass=MapPins51(pins);if(pass==null||pass.Length!=5||Math.Abs(pass[0][0]+.6875)>.01)return 24;
   }
   var hdrTest=new byte[112*112];for(int i=0;i<hdrTest.Length;i++)hdrTest[i]=(byte)(80+i%80);
   Contrast(hdrTest);if(hdrTest[0]>20||hdrTest[79]<230||actions.Length!=23)return 13;
   Send(new {ok=true,mode="radar13"});return 0;
  }
  if(args.Length!=1||args[0]!="--live")return 1;
  InitDpi();Application.EnableVisualStyles();Application.Run(new AtlasLive());return 0;
 }
}
