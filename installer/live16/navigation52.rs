//! Atlas adapters for Genshin Helper v5.15.0 (MIT, LICENSE-Helper.txt).
//! Only the selected map frame is inspected. Nothing from the game is persisted.
use super::{Terrain, f, u};
use gh_cv::{
    global_relocator::SCALE_FACTOR,
    ops::sift::{SiftExtractor, quantize_rootsift_u8, to_rootsift},
    teleport_select::{has_layer_badge, is_teleport_panel_open, ring_score, ring_ui},
    ug_layered_sift::{UgFloorLayerFeatures, match_floor_features, prepare_scaled_query_descriptors},
};
use ndarray::{Array2, ArrayView2, ArrayView3};
use serde_json::json;
use std::collections::VecDeque;

/// BGRA top-down bitmap. Each proposal is a screen (x,y) in the same resolution.
/// Output: selected proposal + 1 (0 means ambiguous), floor badge, observed ring x/y.
// HDR desktop capture can clip the parchment to white while keeping
// a dark, blue-grey header. Check two bands and their boundary instead
// of widening the original SDR thresholds for the entire image.
fn hdr_panel(img:ArrayView3<'_,u8>)->bool {
    let (h,w,_) = img.dim();
    let unit=(w as f64/2560.).min(h as f64/1440.);
    let mut dark=0;
    let mut paper=0;
    let mut seam=0;
    for i in 0..15 {
        let x=w-((32+40*i) as f64*unit) as usize;
        let y=(4.*unit) as usize;
        let b=img[[y,x,0]] as i16;
        let g=img[[y,x,1]] as i16;
        let r=img[[y,x,2]] as i16;
        if r>=25 && b<=178 && b-r>=10 && b-g>=4 && g>=r-4 {dark+=1;}
        for k in 0..8 {
            let y=((800+51*k) as f64*unit) as usize;
            let v=img[[y,x,0]] as i16;
            let u=img[[y,x,1]] as i16;
            let t=img[[y,x,2]] as i16;
            if t>=175 && u>=172 && v>=155 && (t-u).abs()<=25 && (u-v).abs()<=38 && t+8>=v {paper+=1;}
        }
        let y=((740+34*i) as f64*unit) as usize;
        let inside=w-(628.*unit) as usize;
        let outside=w-(672.*unit) as usize;
        if (0..3).any(|k| (img[[y,inside,k]] as i16-img[[y,outside,k]] as i16).abs()>33){seam+=1}
    }
    dark>=13 && paper>=103 && seam>=7
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_panel52(
    src: *const u8, width: usize, height: usize, proposals: *const f64,
    count: usize, output: *mut f64,
) -> i32 {
    if src.is_null() || output.is_null() || proposals.is_null() || count>120 ||
        !(640..=8192).contains(&width) || !(360..=4320).contains(&height) { return 0; }
    std::panic::catch_unwind(||{
        let frame=ArrayView3::from_shape((height,width,4),unsafe{std::slice::from_raw_parts(src,width*height*4)}).unwrap();
        if !is_teleport_panel_open(frame) && !hdr_panel(frame) {return 0}
        let ui=ring_ui(frame);
        let pts=unsafe{std::slice::from_raw_parts(proposals,2*count)};
        let out=unsafe{std::slice::from_raw_parts_mut(output,4)};
        out[0]=0.;
        out[1]=if has_layer_badge(frame){1.}else{0.};
        let scores:Vec<_>=pts.chunks_exact(2).enumerate()
            .filter(|(_,p)| p[0]>0. && p[0]<width as f64-640.*ui && p[1]>0. && p[1]<height as f64)
            .map(|(i,p)|(i,ring_score(frame,p[0],p[1],ui))).collect();
        if let Some(&(i,(score,x,y)))=scores.iter().max_by(|a,b|a.1.0.total_cmp(&b.1.0)){
            let other=scores.iter().filter(|(_,(_,px,py))|(x-px).hypot(y-py)>42.*ui)
                .map(|(_,v)|v.0).fold(0.,f32::max);
            if score>=0.30 && score-other>=0.12 {
                out[0]=(i+1) as f64;
                out[2]=x;
                out[3]=y;
            }
        }
        1
    }).unwrap_or(0)
}

// Atlas caches composited grayscale floors in the same world coordinates as terrain.
// Build once per layer off the capture path and cap the number of descriptors.
type Job=std::thread::JoinHandle<Option<UgFloorLayerFeatures>>;
#[derive(Default)]
pub struct Floors {
    cache:VecDeque<(u32,Option<UgFloorLayerFeatures>)>,
    task:Option<(u32,Job)>,
}
impl Floors {
    pub fn query(&mut self, maps:&VecDeque<Terrain>, b:&[u8])->Option<String>{
        if b.len()!=32+112*112{return None}
        let (key,mid,rotate)=(u(b,4),u(b,8) as i32,u(b,12)!=0);
        let (x,y,unit)=(f(b,16),f(b,20),f(b,24));
        if !(1..=1024).contains(&mid)||x.abs()>1e5||y.abs()>1e5||!x.is_finite()||!y.is_finite()||!(0.5..=64.).contains(&unit){return None}
        if self.task.as_ref().is_some_and(|(_,job)|job.is_finished()){
            let (id,job)=self.task.take()?;
            self.cache.push_front((id,job.join().ok().flatten()));
            self.cache.truncate(12);
        }
        if let Some((_,layer))=self.cache.iter().find(|p|p.0==key){
            if let Some(layer)=layer{
                let crop=ArrayView2::from_shape((112,112),&b[32..]).ok()?;
                let mask=Array2::from_shape_fn((112,112),|(i,j)|{
                    let r=(i as f32-55.5).hypot(j as f32-55.5);
                    if (10.0..49.).contains(&r){255u8}else{0}
                });
                let (kp,des)=SiftExtractor::new(192,0.011,15.).detect_and_compute(crop,Some(mask.view())).ok()?;
                if let Some(m)=match_floor_features(layer,&kp,&prepare_scaled_query_descriptors(&des),112,6,rotate){
                    return Some(json!({"x":m.world_x,"y":m.world_y,"a":-m.rotation_deg,"hits":m.inliers}).to_string())
                }
            }
            return Some("{}".into())
        }
        if self.task.is_none(){
            if let Some(t)=maps.iter().find(|z|z.key==key && z.w*z.h<=5_000_000){
                let (w,h,pix)=(t.w,t.h,t.pix.clone());
                let job=std::thread::Builder::new().name("atlas-floor52".into()).spawn(move||{
                    let img=Array2::from_shape_vec((h,w),pix).ok()?;
                    let (kp,des)=SiftExtractor::new(3000,0.011,15.).detect_and_compute(img.view(),None).ok()?;
                    let bounds=[x as f64,y as f64,(x+w as f32*unit) as f64,(y+h as f32*unit) as f64];
                    Some(UgFloorLayerFeatures{
                        map_id:mid,group_id:0,floor_id:key as i64,highlight_rect:bounds,crop_rect:bounds,
                        px_per_unit:1./unit as f64,
                        pts_world:kp.iter().map(|k|[x+unit*k.x as f32,y+unit*k.y as f32]).collect(),
                        des_u8:des.iter().map(|row|quantize_rootsift_u8(&to_rootsift(row),SCALE_FACTOR)).collect()
                    })
                }).ok()?;
                self.task=Some((key,job));
            }
        }
        Some(r#"{"building":true}"#.into())
    }
}
