// Load a fixed embedded component only. Hold the file read-only until unload.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
sealed class Native16 : IDisposable {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryExW(string file,IntPtr h,uint flags);
 [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]static extern IntPtr GetProcAddress(IntPtr library,string function);
 [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr library);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Match();
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Grab(IntPtr hwnd,int x,int y,int w,int h,int stride,IntPtr buffer,IntPtr fill);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Check(IntPtr fill);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Cone(IntPtr buffer,int size,int stride,double prior,out double deg,out double confidence,out double body,out double bodyQuality);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Motion(IntPtr src,int width,int stride,int reset,double x,double y,int map,double scale,[Out] double[] transform);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate double Slider(IntPtr src,int width,int height,int stride,int fw,int fh,int x,int y,int map);
 Native16 colors;IntPtr fill;Cone cone;Motion motion;Slider slider;
 string path;IntPtr library;FileStream file;Grab grab;
 // Keep the existing size bound for embedded resources. Decompress only
 // the two fixed names, cap output and re-check the DLL after writing it.
 static MemoryStream Embedded(bool tracking){
  using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(tracking?"Atlas.Engine":"Atlas.Capture")){
   if(data==null||data.Length>(tracking?3900000:1900000))throw new BadImageFormatException();
   using(var zip=new System.IO.Compression.GZipStream(data,System.IO.Compression.CompressionMode.Decompress)){
    var unpacked=new MemoryStream();var buf=new byte[65536];int n;
    while((n=zip.Read(buf,0,buf.Length))>0){
     if(unpacked.Length+n>(tracking?8*1024*1024:1900000))throw new BadImageFormatException();
     unpacked.Write(buf,0,n);
    }
    unpacked.Position=0;return unpacked;
   }
  }
 }
 public Native16(bool tracking,bool wishes=false){
  path=Path.Combine(Path.GetTempPath(),"Atlas16-"+Guid.NewGuid().ToString("N")+".dll");
  try{
   using(var data=Embedded(tracking)){
    using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))data.CopyTo(dest);
    file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
    data.Position=0;
    using(var hash=System.Security.Cryptography.SHA256.Create()){
     if(!String.Equals(Convert.ToBase64String(hash.ComputeHash(data)),Convert.ToBase64String(hash.ComputeHash(file))))throw new BadImageFormatException();
    }
   }
   library=LoadLibraryExW(path,IntPtr.Zero,0x800);
   if(library==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
   if(tracking){
    cone=(Cone)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_cone"),typeof(Cone));
    slider=(Slider)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_read_slider"),typeof(Slider));
    motion=(Motion)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_map_motion"),typeof(Motion));
   }
   else{
    colors=new Native16(true);
    fill=GetProcAddress(colors.library,"atlas_hdr");
    if(fill==IntPtr.Zero)throw new EntryPointNotFoundException("atlas_hdr");
    grab=(Grab)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,wishes?"grab_wish":"grab"),typeof(Grab));
   }
  }catch{Dispose();throw;}
 }
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Panel52(IntPtr src,UIntPtr width,UIntPtr height,[In] double[] pts,UIntPtr count,[Out] double[] result);
 Panel52 panel52;
 public bool CheckPanel52(){
  using(var image=new Bitmap(1280,720,PixelFormat.Format32bppArgb)){
   var pins=new double[]{423,361,721,280};
   using(var g=Graphics.FromImage(image))g.Clear(Color.FromArgb(95,99,97));
   if(ReadPanel52(image,pins)!=null)return false;
   using(var g=Graphics.FromImage(image))
   using(var header=new SolidBrush(Color.FromArgb(61,70,85)))
   using(var body=new SolidBrush(Color.FromArgb(218,214,202)))
   using(var edge=new Pen(Color.White,3f)){
    g.FillRectangle(header,956,0,324,48);g.FillRectangle(body,956,48,324,672);
    g.DrawEllipse(edge,700,259,42,42);
   }
   var result=ReadPanel52(image,pins);
   if(result==null||result[0]!=2||Math.Abs(result[2]-721)>5||Math.Abs(result[3]-280)>5)return false;
   using(var g=Graphics.FromImage(image))g.FillRectangle(Brushes.White,956,48,324,672);
   result=ReadPanel52(image,pins);
   return result!=null&&result[0]==2;
  }
 }
 public double[] ReadPanel52(Bitmap src,double[] points){
  if(colors!=null)return colors.ReadPanel52(src,points);
  if(panel52==null)panel52=(Panel52)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_panel52"),typeof(Panel52));
  var result=new double[4];
  int count=points.Length/2;
  var bits=src.LockBits(new Rectangle(Point.Empty,src.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{
   return bits.Stride==4*src.Width&&panel52(bits.Scan0,(UIntPtr)src.Width,(UIntPtr)src.Height,count==0?new double[2]:points,(UIntPtr)count,result)>0?result:null;
  }finally{src.UnlockBits(bits);}
 }
 public int Direction(Bitmap src,double prior,out double angle,out double quality,out double body,out double bodyQuality){
  if(colors!=null)return colors.Direction(src,prior,out angle,out quality,out body,out bodyQuality);
  angle=-1;quality=0;body=-1;bodyQuality=0;
  if(src.Width!=src.Height||src.Width<40||src.Width>1024)return 0;
  var bits=src.LockBits(new Rectangle(Point.Empty,src.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{return cone(bits.Scan0,src.Width,bits.Stride,prior,out angle,out quality,out body,out bodyQuality);}
  finally{src.UnlockBits(bits);}
 }
 public double ReadSlider(Bitmap src,Rectangle client,int left,int top,int map){
  if(colors!=null)return colors.ReadSlider(src,client,left,top,map);
  var bits=src.LockBits(new Rectangle(Point.Empty,src.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{return slider(bits.Scan0,src.Width,src.Height,bits.Stride,client.Width,client.Height,left-client.X,top-client.Y,map);}
  finally{src.UnlockBits(bits);}
 }
 public double[] MapMotion(Bitmap src,bool reset,int cx,int cy,int map,double scale){
  if(colors!=null)return colors.MapMotion(src,reset,cx,cy,map,scale);
  if(src.Width<640){
   using(var scaled=new Bitmap(src,640,640))return MapMotion(scaled,reset,cx*640/src.Width,cy*640/src.Height,map,scale);
  }
  var result=new double[3];
  var bits=src.LockBits(new Rectangle(Point.Empty,src.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{return motion(bits.Scan0,src.Width,bits.Stride,reset?1:0,cx,cy,map,scale,result)==1?result:null;}
  finally{src.UnlockBits(bits);}
 }
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int ChatProbe(IntPtr p,int width,int height,int stride,int fw,int fh);
 ChatProbe chatDetector;
 public int Chat570(Bitmap image,int fw,int fh){
  if(chatDetector==null)chatDetector=(ChatProbe)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_chat570"),typeof(ChatProbe));
  var bits=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{return chatDetector(bits.Scan0,image.Width,image.Height,bits.Stride,fw,fh);}
  finally{image.UnlockBits(bits);}
 }
 public bool CheckHDR(){return ((Check)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"check_hdr"),typeof(Check)))(fill)==1;}
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int ReadText(IntPtr src,int w,int h,int stride,IntPtr output,int limit);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate void SetText(ReadText reader);
 static readonly ReadText readText=AtlasLive.ReadText56;
 public int Run(){
  if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ATLAS_POSITION_56"))){
   var setText=(SetText)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_ocr56"),typeof(SetText));
   setText(readText);
  }
  return ((Match)Marshal.GetDelegateForFunctionPointer(GetProcAddress(library,"atlas_engine"),typeof(Match)))();
 }
 public int Read(IntPtr window,Rectangle client,Rectangle crop,Bitmap target){
  if(window==IntPtr.Zero||!client.Contains(crop)||target.Size!=crop.Size)return -1;
  var bits=target.LockBits(new Rectangle(Point.Empty,crop.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
  try{return grab(window,crop.Left-client.Left,crop.Top-client.Top,crop.Width,crop.Height,bits.Stride,bits.Scan0,fill);}
  finally{target.UnlockBits(bits);}
 }
 public void Reset(){if(grab!=null)grab(IntPtr.Zero,0,0,0,0,0,IntPtr.Zero,fill);}
 public void Dispose(){
  if(library!=IntPtr.Zero){Reset();grab=null;FreeLibrary(library);library=IntPtr.Zero;}
  if(colors!=null){colors.Dispose();colors=null;fill=IntPtr.Zero;}
  if(file!=null){file.Dispose();file=null;}
  if(path!=null){try{File.Delete(path);}catch{}path=null;}
 }
}
