// Window-only WGC. CPU readback is restricted to the requested crop.
// All entry points run on the Windows Forms UI thread.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>
#include <dxgi1_6.h>
#include <d3d11.h>
#include <DirectXPackedVector.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <algorithm>
#include <vector>
#include <cstring>
#pragma comment(lib,"windowsapp.lib")
#pragma comment(lib,"d3d11.lib")
#pragma comment(lib,"dxgi.lib")
#pragma comment(lib,"dwmapi.lib")
using namespace winrt;
namespace cap=winrt::Windows::Graphics::Capture;
namespace dx=winrt::Windows::Graphics::DirectX;
using interop=::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess;
using namespace DirectX::PackedVector;
static bool hdr_monitor(HWND w){
    HMONITOR display=MonitorFromWindow(w,MONITOR_DEFAULTTONEAREST);
    com_ptr<IDXGIFactory1> factory;
    if(FAILED(CreateDXGIFactory1(__uuidof(IDXGIFactory1),factory.put_void())))return false;
    for(UINT a=0;;a++){
        com_ptr<IDXGIAdapter1> ad;
        if(FAILED(factory->EnumAdapters1(a,ad.put())))break;
        for(UINT b=0;;b++){
            com_ptr<IDXGIOutput> out;
            if(FAILED(ad->EnumOutputs(b,out.put())))break;
            auto out6=out.try_as<IDXGIOutput6>();DXGI_OUTPUT_DESC1 desc{};
            if(out6&&SUCCEEDED(out6->GetDesc1(&desc))&&desc.Monitor==display)
                return desc.ColorSpace==DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020;
        }
    }
    return false;
}
// Ask Windows for the SDR reference of this output (1000 means 80 nits).
// Keep capture functional if the display changes while paths are enumerated.
static UINT32 white_level(HMONITOR display){
    MONITORINFOEXW info{};info.cbSize=sizeof(info);
    if(!GetMonitorInfoW(display,&info))return 0;
    UINT32 pc=0,mc=0;
    if(GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS,&pc,&mc)!=ERROR_SUCCESS||!pc||!mc)return 0;
    std::vector<DISPLAYCONFIG_PATH_INFO> paths(pc);
    std::vector<DISPLAYCONFIG_MODE_INFO> modes(mc);
    if(QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS,&pc,paths.data(),&mc,modes.data(),nullptr)!=ERROR_SUCCESS)return 0;
    for(UINT32 i=0;i<pc;i++){
        auto& p=paths[i];
        DISPLAYCONFIG_SOURCE_DEVICE_NAME name{};
        name.header.type=DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;name.header.size=sizeof(name);
        name.header.adapterId=p.sourceInfo.adapterId;name.header.id=p.sourceInfo.id;
        if(DisplayConfigGetDeviceInfo(&name.header)!=ERROR_SUCCESS||_wcsicmp(name.viewGdiDeviceName,info.szDevice))continue;
        DISPLAYCONFIG_SDR_WHITE_LEVEL s{};
        s.header.type=DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL;s.header.size=sizeof(s);
        s.header.adapterId=p.targetInfo.adapterId;s.header.id=p.targetInfo.id;
        if(DisplayConfigGetDeviceInfo(&s.header)==ERROR_SUCCESS)return s.SDRWhiteLevel;
    }
    return 0;
}
using FillLut=int(__cdecl*)(UINT32,unsigned char*,size_t);
extern "C" __declspec(dllexport) int check_hdr(FillLut fn){
    unsigned char a[65536],b[65536];
    if(!fn||fn(1000,a,sizeof(a))!=1||fn(2000,b,sizeof(b))!=1)return 0;
    return a[0]==0&&a[0x3800]>170&&a[0x3c00]>a[0x3800]&&b[0x4000]==a[0x3c00]&&b[0x3c00]==a[0x3800];
}
struct Session {
    HWND window{};
    HMONITOR monitor{};
    bool hdr=false,history=false;
    UINT32 white=0;
    void refreshWhite(FillLut fn,bool first=false){
        if(!hdr||history)return;
        UINT32 current=white_level(monitor);
        if(first||white!=current){
            if(!fn||fn(current,lut,sizeof(lut))!=1)throw hresult_invalid_argument();
            white=current;
        }
    }
    int w=0,h=0,rw=0,rh=0;
    ULONGLONG probe=0;
    com_ptr<ID3D11Device> device;
    com_ptr<ID3D11DeviceContext> ctx;
    com_ptr<ID3D11Texture2D> staging;
    dx::Direct3D11::IDirect3DDevice direct{nullptr};
    cap::GraphicsCaptureItem item{nullptr};
    cap::Direct3D11CaptureFramePool pool{nullptr};
    cap::GraphicsCaptureSession session{nullptr};
    unsigned char lut[65536]{};
    void start(HWND target,bool high,FillLut fn,bool wishes){
        history=wishes;
        window=target;monitor=MonitorFromWindow(target,MONITOR_DEFAULTTONEAREST);hdr=high;probe=GetTickCount64();
        check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,device.put(),nullptr,ctx.put()));
        auto d=device.as<IDXGIDevice>();com_ptr<::IInspectable> inspect;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(d.get(),inspect.put()));
        direct=inspect.as<dx::Direct3D11::IDirect3DDevice>();
        auto factory=get_activation_factory<cap::GraphicsCaptureItem,IGraphicsCaptureItemInterop>();
        check_hresult(factory->CreateForWindow(target,guid_of<cap::GraphicsCaptureItem>(),put_abi(item)));
        auto size=item.Size();w=size.Width;h=size.Height;
        if(w<=0||h<=0||w>10000||h>6000)throw hresult_invalid_argument();
        auto fmt=hdr?dx::DirectXPixelFormat::R16G16B16A16Float:dx::DirectXPixelFormat::B8G8R8A8UIntNormalized;
        pool=cap::Direct3D11CaptureFramePool::CreateFreeThreaded(direct,fmt,2,size);
        session=pool.CreateCaptureSession(item);
        try{session.IsCursorCaptureEnabled(false);}catch(...){}
        refreshWhite(fn,true);
        session.StartCapture();
    }
    ~Session(){
        try{if(session)session.Close();}catch(...){}
        try{if(pool)pool.Close();}catch(...){}
    }
    int read(int x,int y,int cw,int ch,int stride,unsigned char* dest,FillLut fn){
        auto frame=pool.TryGetNextFrame();
        if(!frame)return 0;
        if(auto newer=pool.TryGetNextFrame())frame=std::move(newer);
        auto s=frame.ContentSize();
        if(s.Width!=w||s.Height!=h)return -2;
        RECT client{},bounds{};POINT origin{};
        if(!GetClientRect(window,&client)||!ClientToScreen(window,&origin))return -2;
        if(w!=client.right||h!=client.bottom){
            if(FAILED(DwmGetWindowAttribute(window,DWMWA_EXTENDED_FRAME_BOUNDS,&bounds,sizeof(bounds)))||
                abs(bounds.right-bounds.left-w)>2||abs(bounds.bottom-bounds.top-h)>2){
                if(!GetWindowRect(window,&bounds)||abs(bounds.right-bounds.left-w)>2||abs(bounds.bottom-bounds.top-h)>2)return -2;
            }
            x+=origin.x-bounds.left;y+=origin.y-bounds.top;
        }
        if(x<0||y<0||x>w-cw||y>h-ch)return -2;
        auto surface=frame.Surface().as<interop>();com_ptr<ID3D11Texture2D> texture;
        check_hresult(surface->GetInterface(__uuidof(ID3D11Texture2D),texture.put_void()));
        D3D11_TEXTURE2D_DESC desc{};texture->GetDesc(&desc);
        if(desc.Width<UINT(x+cw)||desc.Height<UINT(y+ch)||desc.Format!=(hdr?DXGI_FORMAT_R16G16B16A16_FLOAT:DXGI_FORMAT_B8G8R8A8_UNORM))return -2;
        if(!staging||rw!=cw||rh!=ch){
            staging=nullptr;desc.Width=rw=cw;desc.Height=rh=ch;desc.Usage=D3D11_USAGE_STAGING;
            desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;desc.BindFlags=desc.MiscFlags=0;
            check_hresult(device->CreateTexture2D(&desc,nullptr,staging.put()));
        }
        D3D11_BOX box{UINT(x),UINT(y),0,UINT(x+cw),UINT(y+ch),1};
        ctx->CopySubresourceRegion(staging.get(),0,0,0,0,texture.get(),0,&box);
        D3D11_MAPPED_SUBRESOURCE map{};
        // A busy GPU must not stall the UI thread after a fullscreen switch.
        HRESULT hr=ctx->Map(staging.get(),0,D3D11_MAP_READ,D3D11_MAP_FLAG_DO_NOT_WAIT,&map);
        if(hr==DXGI_ERROR_WAS_STILL_DRAWING){
            ctx->Flush();
            const auto start=GetTickCount64();
            do{
                if(GetTickCount64()-start>=55)return -2;
                Sleep(1);
                hr=ctx->Map(staging.get(),0,D3D11_MAP_READ,D3D11_MAP_FLAG_DO_NOT_WAIT,&map);
            }while(hr==DXGI_ERROR_WAS_STILL_DRAWING);
        }
        check_hresult(hr);
        // Wish History uses a large, nearly uniform pale panel. Derive its white
        // point before conversion to 8 bits so highlights do not erase the dates.
        if(history){
            unsigned counts[201]={};unsigned n=0;
            for(int j=ch/3;j<ch*3/4;j+=8){
                auto row=(const HALF*)((const unsigned char*)map.pData+map.RowPitch*j);
                for(int i=cw/4;i<cw*3/4;i+=8){
                    float g=XMConvertHalfToFloat(row[i*4+1]);
                    if(g>0 && g<20){++counts[std::min(200,int(g*16+.5f))];++n;}
                }
            }
            unsigned total=0,bucket=0;
            while(bucket<200 && (total+=counts[bucket])*5<n*4)++bucket;
            UINT32 ref=std::max(1000u,std::min(12500u,(bucket*1060u+8)/16));
            if(ref!=white){
                if(!fn||fn(ref,lut,sizeof(lut))!=1){ctx->Unmap(staging.get(),0);return -1;}
                white=ref;
            }
        }
        for(int i=0;i<ch;i++){
            auto row=(unsigned char*)map.pData+map.RowPitch*i;auto d=dest+stride*i;
            if(!hdr)std::memcpy(d,row,4*cw);
            else for(int j=0;j<cw;j++){
                auto a=(const HALF*)row+j*4;
                d[j*4]=lut[a[2]];d[j*4+1]=lut[a[1]];d[j*4+2]=lut[a[0]];d[j*4+3]=255;
            }
        }
        ctx->Unmap(staging.get(),0);
        // Some window/driver combinations deliver valid textures full of zeros.
        for(int j=0;j<ch;j+=8)for(int i=0;i<cw;i+=8){
            const auto v=dest+stride*j+i*4;
            if(v[0]>4||v[1]>4||v[2]>4)return hdr?2:1;
        }
        return 0;
    }
};
static Session* live=nullptr;
static int grab_impl(HWND window,int x,int y,int w,int h,int stride,unsigned char* dest,FillLut fn,bool wishes){
    try{
        if(!window||GetForegroundWindow()!=window){delete live;live=nullptr;return -1;}
        if(!dest||w<=0||h<=0||w>8192||h>(wishes?4800:4320)||stride<4*w||stride>32768)return -1;
        HMONITOR monitor=MonitorFromWindow(window,MONITOR_DEFAULTTONEAREST);
        bool recheck=!live||live->history!=wishes||live->window!=window||monitor!=live->monitor||GetTickCount64()-live->probe>3000;
        if(recheck){
            bool hdr=wishes||hdr_monitor(window);
            if(!live||live->window!=window||live->monitor!=monitor||hdr!=live->hdr||live->history!=wishes){
                delete live;live=nullptr;
                if(!cap::GraphicsCaptureSession::IsSupported())return -1;
                live=new Session();live->start(window,hdr,fn,wishes);
            }else live->refreshWhite(fn);
            live->probe=GetTickCount64();
        }
        int result=live->read(x,y,w,h,stride,dest,fn);
        if(result<0){delete live;live=nullptr;}
        return result;
    }catch(...){delete live;live=nullptr;return -1;}
}
extern "C" __declspec(dllexport) int grab(HWND window,int x,int y,int w,int h,int stride,unsigned char* dest,FillLut fn){
    return grab_impl(window,x,y,w,h,stride,dest,fn,false);
}
extern "C" __declspec(dllexport) int grab_wish(HWND window,int x,int y,int w,int h,int stride,unsigned char* dest,FillLut fn){
    return grab_impl(window,x,y,w,h,stride,dest,fn,true);
}
