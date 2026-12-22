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
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

internal sealed class AtlasLive:Form {
 [StructLayout(LayoutKind.Sequential)] struct RECT {public int left,top,right,bottom;}
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
 static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=540000};
 static Stream output=Console.OpenStandardOutput();
 static void Send(object o){
  try{var data=Encoding.UTF8.GetBytes(json.Serialize(o)+"\n");output.Write(data,0,data.Length);output.Flush();}catch{Application.Exit();}
 }
 internal sealed class Cmd {
  public string kind {get;set;}public string radar {get;set;}public string photo {get;set;}
  public string[] keys {get;set;} public double[] crop {get;set;}
  public string layout {get;set;}public bool autoMap {get;set;}public bool loot {get;set;}public string hud {get;set;} public double? turn {get;set;}public int range {get;set;}
  public double[][] route {get;set;} public bool map {get;set;}public int seq {get;set;}
 }
 Bitmap radar,photo;double[][] route;
 string layout="custom";bool automatic;double? turn;int distance;
 readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer{Interval=140};
 readonly Stopwatch clock=Stopwatch.StartNew();
 long lastInput,lastDraw,lastShot;int seq;bool waiting=false,big=false,active=false,alarm=false;
 string[] keys;double[] crop;IntPtr game=IntPtr.Zero;
 static readonly string[] actions={"mark","undo","radar","photo","map","next","stop"};
 AtlasLive(){
  Text="Atlas LIVE";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  BackColor=Color.Magenta;TransparencyKey=Color.Magenta;DoubleBuffered=true;TopMost=true;
  Bounds=new Rectangle(-5000,-5000,2,2);
  Shown+=delegate{Hide();pulse.Tick+=Tick;pulse.Start();
   var reader=new Thread(Read){IsBackground=true};reader.Start();Send(new {ready=true});};
  FormClosing+=delegate{Unbind();pulse.Stop();if(radar!=null)radar.Dispose();if(photo!=null)photo.Dispose();};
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
   if(c.keys==null||c.keys.Length!=actions.Length||c.crop==null||c.crop.Length!=3){Close();return;}
   keys=c.keys;crop=c.crop;layout=c.layout;automatic=c.autoMap;loot=c.loot;return;
  }
  if(c.kind=="draw"&&c.map==big&&active&&c.seq==seq){
   waiting=false;lastDraw=lastInput;
   if(radar!=null)radar.Dispose();radar=Decode(c.radar);
   if(photo!=null)photo.Dispose();photo=Decode(c.photo);
   route=c.route;hud=c.hud;turn=c.turn;distance=c.range;ShowFrame();
  }
 }
 void ShowFrame(){
  if(!active||!InGame()||(!big&&radar==null&&photo==null&&!turn.HasValue)||(big&&(route==null||route.Length==0))){Hide();return;}
  if(!Visible)Show();Invalidate();
 }
 void Unbind(){for(int i=0;i<actions.Length;i++)UnregisterHotKey(Handle,310+i);}
 void Bind(){
  var bad=new List<string>();
  for(int i=0;i<keys.Length;i++){
   string[] p=keys[i].Split('+');if(p.Length!=2||p[1].Length!=1)continue;
   uint mods=p[0]=="Ctrl"?2u:p[0]=="Shift"?4u:1u;
   if(!RegisterHotKey(Handle,310+i,mods|0x4000,(uint)p[1][0]))bad.Add(keys[i]);
  }
  Send(new {conflict=bad});
 }
 bool InGame(){return game!=IntPtr.Zero&&game==GetForegroundWindow();}
 protected override void WndProc(ref Message m){
  if(m.Msg==0x312&&active&&InGame()){
   int i=m.WParam.ToInt32()-310;
   if(i>=0&&i<actions.Length){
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
 const string Thumb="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";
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
  big=on;waiting=false;seq++;Hide();Send(new {action="map",map=big});
 }
 void ProbeMap(Rectangle rect,long now){
  if(!automatic||now<probeAt)return;
  probeAt=now+230;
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
   using(var g=Graphics.FromImage(b))g.CopyFromScreen(left,top,0,0,b.Size,CopyPixelOperation.SourceCopy);
   if(!InGame())return;
   hit=probe.Matches(b);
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
 static byte[] Gray(Bitmap bmp,byte[] features=null){
  var pixels=new byte[112*112];var data=bmp.LockBits(new Rectangle(0,0,112,112),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{
   var line=new byte[448];
   for(int y=0;y<112;y++){Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),line,0,line.Length);
    for(int x=0;x<112;x++){int i=x*4,k=y*112+x,r=line[i+2],g=line[i+1],b=line[i];
     pixels[k]=(byte)((b+g*6+r*3)/10);
     if(features!=null){
      // gh-cv/minimap_clean.rs. Only two classification bits leave the capture process.
      int hi=Math.Max(b,Math.Max(g,r)),lo=Math.Min(b,Math.Min(g,r));
      if((hi>=210&&hi-lo<=38)||(b>=175&&g>=175&&r<=125&&Math.Max(b,g)-r>=75))features[k]|=1;
      if(lo>217&&hi-lo<32)features[k]|=4;
      if(b>=140&&b<=220&&g>=150&&g<=225&&r>=40&&r<=120&&b-r>=40&&g-r>=50)features[k]|=2;
     }
    }
   }
  }finally{bmp.UnlockBits(data);}
  return pixels;
 }
 bool loot;string hud;
 volatile bool reading;
 long nextRead;
 void CheckLoot(Rectangle rect,long now){
  if(!loot||big||reading||now<nextRead||!InGame())return;
  nextRead=now+800;
  int width=(int)Math.Min(rect.Width*.34,rect.Height*.54),height=(int)(rect.Height*.39);
  if(width>2100||height>2100)return;
  var area=new Bitmap(width,height);
  try{
   using(var g=Graphics.FromImage(area))g.CopyFromScreen(rect.Left,rect.Top+(int)(rect.Height*.30),0,0,area.Size,CopyPixelOperation.SourceCopy);
   if(!InGame()){area.Dispose();return;}
  }catch{area.Dispose();loot=false;Send(new {ocrFailed=true});return;}
  reading=true;int anchor=seq;
  ThreadPool.QueueUserWorkItem(delegate{
   string result=null;
   try{using(area)result=Recognize(area);}
   catch{}finally{reading=false;}
   try{BeginInvoke(new Action(delegate{
    if(!InGame()||!active||big||seq<anchor||seq-anchor>12)return;
    if(result==null){loot=false;Send(new {ocrFailed=true});}
    else Send(new {pickup=result.Length<2500?result:"",anchor=anchor});
   }));}catch{}
  });
 }
 void Tick(object sender,EventArgs args){
  long now=clock.ElapsedMilliseconds;if(now-lastInput>12000){Close();return;}
  if(keys==null)return;
  var w=GetForegroundWindow();RECT r;var loc=new Point();
  if((game!=w&&!GameWindow(w))||w==IntPtr.Zero||!GetClientRect(w,out r)||!ClientToScreen(w,ref loc)||r.bottom<400||r.right<640){
   if(active){Hide();Unbind();active=false;waiting=false;game=IntPtr.Zero;big=false;seq++;Send(new {idle=true});}
   return;
  }
  if(game!=w||!active){
   game=w;active=true;alarm=false;manualMap=false;positives=negatives=0;probeAt=0;Unbind();Bind();Send(new {idle=false});
  }
  var rect=new Rectangle(loc.X,loc.Y,r.right,r.bottom);
  if(Bounds!=rect)Bounds=rect;
  if(now-lastDraw>1800&&Visible)Hide();
  try{ProbeMap(rect,now);}catch{automatic=false;Send(new {probeFailed=true});}
  if(waiting&&now-lastShot<6500)return;
  CheckLoot(rect,now);
  var a=Area(rect,crop,big,layout);
  if(!rect.Contains(a)||a.Height<40||a.Width>2400){if(!alarm)Send(new {error="crop"});alarm=true;return;}
  try{
   using(var src=new Bitmap(a.Width,a.Height))
   using(var thumb=new Bitmap(112,112,PixelFormat.Format32bppArgb)){
    if(!InGame())return;
    using(var g=Graphics.FromImage(src))g.CopyFromScreen(a.Location,Point.Empty,a.Size,CopyPixelOperation.SourceCopy);
    if(!InGame())return;
    using(var g=Graphics.FromImage(thumb)){g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(src,new Rectangle(0,0,112,112));}
    waiting=true;lastShot=now;
    var flags=new byte[112*112];var gray=Gray(thumb,flags);
    double? cone=null;
    if(!big&&src.Width<=1024){
     if(camera==null||camera.Size!=src.Width)camera=new CameraCone(src.Width);
     cone=camera.Read(src);
    }
    Send(new {frame=Convert.ToBase64String(gray),features=Convert.ToBase64String(flags),cone=cone,seq=++seq,map=big});
   }
  }catch{if(!alarm)Send(new {error="capture"});alarm=true;Hide();}
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  if(big&&route!=null){
   float unit=(float)Area(Bounds,crop,true).Width/2;PointF? prev=null;
   using(var edge=new Pen(Color.FromArgb(34,30,58),6))
   using(var line=new Pen(Color.FromArgb(255,217,124),3))
   using(var font=new Font("Segoe UI",10,FontStyle.Bold)){
    foreach(var item in route){
     if(item==null||item.Length!=3)continue;
     var p=new PointF(Width/2+(float)item[0]*unit,Height/2+(float)item[1]*unit);
     if(prev.HasValue){g.DrawLine(edge,prev.Value,p);g.DrawLine(line,prev.Value,p);}
     g.FillEllipse(Brushes.MidnightBlue,p.X-12,p.Y-12,24,24);g.DrawEllipse(line,p.X-12,p.Y-12,24,24);
     string number=((int)item[2]).ToString();g.DrawString(number,font,Brushes.White,p.X-g.MeasureString(number,font).Width/2,p.Y-9);
     prev=p;
    }
   }
  }else if(!big){
   int size=Math.Min(360,Height/3);
   if(radar!=null){
    g.DrawImage(radar,Width-size-32,Height-size-65,size,size);
    if(!String.IsNullOrEmpty(hud)){
     int x=Width-size-32;
     using(var back=new SolidBrush(Color.FromArgb(25,27,51)))
     using(var font=new Font("Segoe UI",size<230?8:10,FontStyle.Bold))
     using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
      g.FillRectangle(back,x,Height-69,size,64);
      int y=Height-67;
      foreach(var s in hud.Split('\n')){
       g.DrawString(s,font,y==Height-67?Brushes.Wheat:Brushes.White,new RectangleF(x+7,y,size-12,20),fmt);y+=20;if(y>=Height-8)break;
      }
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
     var rotate=g.Save();g.RotateTransform((float)turn.Value);
     g.FillPolygon(Brushes.PaleTurquoise,new Point[]{new Point(0,-16),new Point(11,11),new Point(0,5),new Point(-11,11)});g.Restore(rotate);
     string label=distance+" j.";float span=g.MeasureString(label,font).Width;
     g.FillRectangle(brush,-span/2-5,24,span+10,20);g.DrawString(label,font,Brushes.White,-span/2,25);
    }
    g.Restore(saved);
   }
   if(photo!=null)g.DrawImage(photo,Width-size-32,Height-size-82-size*9/16,size,size*9/16);
  }
 }
 // Windows OCR works locally. No screenshots are stored.
 static string Recognize(Bitmap b){
  var o=Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))??Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
  if(o==null)throw new InvalidOperationException();
  using(var stream=new MemoryStream()){
   b.Save(stream,ImageFormat.Png);stream.Position=0;
   using(var ra=System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(stream)){
    var dec=System.WindowsRuntimeSystemExtensions.AsTask(Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ra)).Result;
    using(var pix=System.WindowsRuntimeSystemExtensions.AsTask(dec.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,Windows.Graphics.Imaging.BitmapAlphaMode.Ignore)).Result){
     var result=System.WindowsRuntimeSystemExtensions.AsTask(o.RecognizeAsync(pix)).Result;
     var lines=new List<string>();
     foreach(var line in result.Lines)lines.Add(line.Text);
     return String.Join("\n",lines);
    }
   }
  }
 }
 static int ReadOCR(){
  try{
   var data=Console.ReadLine();if(data==null||data.Length>460000)return 2;
   using(var stream=new MemoryStream(Convert.FromBase64String(data)))
   using(var im=new Bitmap(stream)){
    if(im.Width>2200||im.Height>2200)return 3;
    Send(new {text=Recognize(im)});return 0;
   }
  }catch{Send(new {error="OCR"});return 4;}
 }
 [STAThread] static int Main(string[] args){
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
   foreach(int n in new int[]{146,218,292}){
    var cone=new CameraCone(n);
    using(var b=new Bitmap(n,n)){
     using(var g=Graphics.FromImage(b))g.Clear(Color.DarkSeaGreen);
     if(cone.Read(b).HasValue)return 10;
     foreach(int yaw in new int[]{0,90,183,277,353}){
      for(int y=0;y<n;y++)for(int x=0;x<n;x++){
       double dx=x+.5-n*.5,dy=y+.5-n*.5;
       double d=(Math.Atan2(dx,-dy)*180/Math.PI-yaw+540)%360-180;
       double alpha=Math.Abs(d)<45?Math.Max(0,.32-.46*Math.Sqrt(dx*dx+dy*dy)/n):0;
       b.SetPixel(x,y,Color.FromArgb(65+(int)(190*alpha),130+(int)(125*alpha),94+(int)(161*alpha)));
      }
      double? angle=cone.Read(b);
      if(!angle.HasValue||Math.Abs((angle.Value-yaw+540)%360-180)>4)return 11;
     }
    }
   }
   Send(new {ok=true});return 0;
  }
  if(args.Length!=1||args[0]!="--live")return 1;
  SetProcessDPIAware();Application.EnableVisualStyles();Application.Run(new AtlasLive());return 0;
 }
}
