// Atlas LIVE 3.0. All inputs are Atlas assets or local game captures.
// Panel signature policy adapted from gh-app/teleport_intent.rs (MIT, see LICENSE-Helper.txt).
use gh_cv::teleport_select::{TeleportSelection, destination_signature, is_ring_still_at};
use std::time::Instant;

#[derive(Default)]
struct Panel570 {
    generation:u64,
    open:bool,
    reads:u8,
    solved:bool,
    signature:Vec<u8>,
    ring:Option<(f64,f64)>,
    last_seen:f64,
    departure:bool,
    job:Option<std::thread::JoinHandle<(u64,Option<TeleportSelection>)>>,
}
impl Panel570 {
    fn reset(&mut self, tracker: &mut HybridMinimapTracker) {
        tracker.cancel_teleport_target();
        self.generation=self.generation.wrapping_add(1);
        self.open=false;
        self.reads=0;
        self.signature.clear();
        self.solved=false;
        self.ring=None;
        self.departure=false;
        // A running read can finish but can no longer publish.
    }
    fn receive(&mut self, tracker:&mut HybridMinimapTracker,t:f64) {
        if let Some(job)=self.job.take_if(|job|job.is_finished())
            && let Ok((generation,Some(sel)))=job.join()
            && generation==self.generation && self.open && t-self.last_seen<=1.5 {
            self.ring=sel.ring_px;
            self.solved=sel.certain;
            if !self.solved { self.reads=self.reads.max(3); }
            tracker.set_teleport_target(&sel,self.last_seen);
        }
    }
    fn inspect(&mut self, tracker:&mut HybridMinimapTracker, locator:&Arc<MapLocator>,
        pixels:Array3<u8>,slider:Option<&gh_cv::zoom_slider::ZoomSliderResult>,t:f64){
        let sig=destination_signature(pixels.view());
        let changed=self.open && (self.ring.is_some_and(|p|!is_ring_still_at(pixels.view(),p))
            || self.signature.len()!=sig.len()
            || self.signature.iter().zip(&sig).filter(|(a,b)|a.abs_diff(**b)>40).count()*20>sig.len());
        if changed {self.reset(tracker);}
        self.open=true;
        self.last_seen=t;
        self.receive(tracker,t);
        // A late first read could have found the previous ring immediately before a click.
        if self.ring.is_some_and(|p|!is_ring_still_at(pixels.view(),p)) {
            self.reset(tracker);self.open=true;self.last_seen=t;
        }
        tracker.touch_teleport_target(t);
        if self.solved || self.job.is_some() || self.reads>=4 {return}
        self.signature=sig;
        self.reads+=1;
        let worker=locator.clone();
        let slider=slider.cloned();
        let generation=self.generation;
        self.job=std::thread::Builder::new().name("atlas-panel".into()).spawn(move||{
            (generation, read_teleport_selection(&worker,pixels.view(),slider.as_ref()))
        }).ok();
    }
}

struct Rate570 {
    tier:usize, desired:usize, streak:u8, work:f64, total:f64, last_done:f64, moving_until:f64
}
impl Default for Rate570 {
    fn default()->Self {Self{tier:1, desired:1,streak:0,work:0.,total:0.,last_done:-10.,moving_until:-10.}}
}
impl Rate570 {
    fn period(&self)->f64 {[0.035,0.050,0.067,0.100][self.tier]}
    // Budget from the sample timestamp. A late worker completion must not
    // cause a second interval of old coordinates while walking.
    fn interval571(&self,t:f64)->f64 {
        if t<self.moving_until {self.period().min(0.050)} else {self.period()}
    }
    fn headings571(&self,t:f64,last_full:f64)->bool {
        let age=t-last_full;
        age>=0. && age<0.100 && (age<self.interval571(t)
            || (age<0.050 && t-self.last_done<self.period()*0.20))
    }
    fn movement571(&mut self,t:f64,distance:f64,jump:bool){
        if jump {self.moving_until=-10.;}
        else if distance>=0.35 {self.moving_until=t+0.250;}
    }
    fn record(&mut self,ts:f64,work:f64,capture:f64){
        self.last_done=ts+work/1000.;
        let alpha=if self.total==0.{1.}else{0.2};
        self.work+=alpha*(work-self.work);
        self.total+=alpha*(work+capture-self.total);
        let next=match self.tier {
            0 if self.work>=22.=>2,
            0 if self.total>=12.=>1,
            1 if self.work>=22.=>2,
            1 if self.total<=8.=>0,
            2 if self.work>=35.=>3,
            2 if self.work<=16.=>1,
            3 if self.work<=26.=>2,
            _=>self.tier
        };
        if next!=self.desired {self.streak=0;self.desired=next;}
        if next!=self.tier {
            self.streak+=1;
            if self.streak>=4{self.tier=next;self.streak=0}
        }else{self.streak=0}
    }
}

fn masks570(content:&Content,cache:&Path)->usize {
    let path=cache.join("cave_masks_v4.npz");
    let Some(images)=content.images.as_object() else{return 0};
    let names=images.iter().filter(|(_,key)|key.as_str().is_some_and(|h|
        h.len()==64&&h.bytes().all(|b|b.is_ascii_hexdigit())&&content.media.join(format!("{h}.img")).is_file()))
        .map(|(k,v)|(k.clone(),v.clone())).collect::<serde_json::Map<_,_>>();
    let meta=cache.join("masks570.json");
    if path.is_file() && fs::read(&meta).ok().and_then(|v|serde_json::from_slice::<Value>(&v).ok()).as_ref()
        .and_then(Value::as_object)==Some(&names)
        && NpzArchive::list_keys_from_file(&path).is_ok_and(|k|k.len()==names.len()){return names.len()}
    let mut archive=NpzArchive::new();
    let mut count=0;
    for key in names.keys(){
        let Some((mid,floor))=key.split_once('_') else{continue};
        let Ok(mid)=mid.parse::<i32>() else{continue};
        let Some(raw)=content.get_cached_overlay_bytes(mid,floor) else{continue};
        let Ok((w,h))=image::ImageReader::with_format(std::io::Cursor::new(&raw),image::ImageFormat::Png).into_dimensions() else{continue};
        if w==0||h==0||w>8192||h>8192||u64::from(w)*u64::from(h)>20_000_000{continue}
        let Ok(img)=image::load_from_memory_with_format(&raw,image::ImageFormat::Png) else{continue};
        let bytes:Vec<u8>=if img.color().has_alpha(){
            img.to_rgba8().pixels().map(|p|u8::from(p[3]>30)).collect()
        }else{img.to_luma8().pixels().map(|p|u8::from(p[0]>10)).collect()};
        let Some(mut map)=image::GrayImage::from_raw(w,h,bytes) else{continue};
        if w.max(h)>256 {
            let k=256./w.max(h) as f64;
            let size=|n:u32|(n as f64*k).round().max(8.) as u32;
            map=image::imageops::resize(&map,size(w),size(h),image::imageops::FilterType::Nearest);
        }
        let dims=vec![map.height() as usize,map.width() as usize];
        if let Ok(arr)=NpyArray::from_u8(dims,map.into_raw()){
            archive.insert(key.replace(':',"_"),arr);count+=1;
        }
    }
    if archive.write_file_atomic(&path).is_ok() && count==names.len(){
        if let Ok(buf)=serde_json::to_vec(&names){let _=fs::write(meta,buf);}
    }
    count
}

// The separate detector receives only the bottom-left game strip. No OCR
// or persistence. It is never queued behind localization or the radar.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_chat570(src:*const u8,w:i32,h:i32,stride:i32,fw:i32,fh:i32)->i32{
    if src.is_null()||w<32||h<16||w>fw||h>fh||fw>16384||fh>8640||stride!=w*4||w as i64*h as i64>6_400_000{return -1}
    let bytes=unsafe{std::slice::from_raw_parts(src,(stride*h) as usize)};
    let Ok(strip)=ndarray::ArrayView3::from_shape((h as usize,w as usize,4),bytes) else{return -1};
    gh_cv::chat_ui::detect_chat_ui_in_bottom_strip(strip,fw as u32,fh as u32,0,(fh-h) as u32).open as i32
}

// LIVE 3.1. Timing follows gh-app tracking_loop.rs (5.15.0, MIT).
// Only visible, unlocated frames consume the two-second recovery window.
#[derive(Default)]
struct Recovery571 {
    lost_at:Option<f64>,paused:u32,last_ok:bool,load:u8,good:u8,slow:u8,
}
impl Recovery571 {
    fn observe(&mut self, now:f64, pause:bool, valid:bool, work_ms:f64,
        full_period:f64, capture_ms:f64, full:bool) -> (u32,&'static str) {
        self.last_ok=valid && !pause;
        if pause {
            self.lost_at=None;
            self.paused=self.paused.saturating_add(1);
            return (if self.paused>=3 {50} else {16},"paused");
        }
        self.paused=0;
        if !valid {
            let since=*self.lost_at.get_or_insert(now);
            self.good=0;self.slow=0;
            if now-since<2.0 {return (16,"search")}
            // Keep checking for a returning HUD even on a heavily loaded PC.
            return ((full_period*1000.).max(1.5*work_ms).round().clamp(35.,300.) as u32,"retry");
        }
        self.lost_at=None;
        // Adapt capture independently of the full terrain cadence. Slow reads
        // alone must not be interpreted as expensive terrain calculations.
        if full {
            if work_ms>27.0 || capture_ms>22.0 {
                self.slow+=1;self.good=0;
                if self.slow>=5 {self.load=(self.load+1).min(2);self.slow=0}
            } else if work_ms<15.0 && capture_ms<12.0 {
                self.good+=1;self.slow=0;
                if self.good>=12 {self.load=self.load.saturating_sub(1);self.good=0}
            } else {self.slow=0;self.good=0}
        }
        ([16,22,33][self.load as usize],"tracking")
    }
}

// Only coordinates confirmed on the surface may trigger background I/O.
// A single worker, at most one waiting request, no path or network from UI.
type Band580=(i32,f64,f64);
struct Warm580 {
    send:Option<std::sync::mpsc::SyncSender<Band580>>,
    last:Option<Band580>,next:f64,requested:usize
}
impl Warm580 {
    fn new(store:&Arc<LruTerrainTileCache>)->Self {
        let (send,recv)=std::sync::mpsc::sync_channel::<Band580>(1);
        let weak=Arc::downgrade(store);
        let ok=std::thread::Builder::new().name("atlas-local-tiles".into()).spawn(move||{
            while let Ok((id,x,y))=recv.recv(){
                let Some(cache)=weak.upgrade() else{break};
                cache.warm_surface580(id,x,y);
            }
        }).is_ok();
        Self{send:ok.then_some(send),last:None,next:0.,requested:0}
    }
    fn observe(&mut self,t:f64,id:i32,x:f64,y:f64,jump:bool){
        if jump {self.last=None;self.next=t;}
        if t<self.next{return}
        self.next=t+0.35;
        let old=self.last.replace((id,x,y));
        let Some((m,px,py))=old else{return};
        let d=(x-px).hypot(y-py);
        if id!=m || !(0.9..=55.).contains(&d){return}
        let lead=116./d;
        let task=(id,x+(x-px)*lead,y+(y-py)*lead);
        if self.send.as_ref().is_some_and(|s|s.try_send(task).is_ok()){self.requested+=1;}
    }
}
