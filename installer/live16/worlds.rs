//! Build the native gh-cv search database from the installed Atlas WebP tiles.
//! Paths originate in the desktop host, never in the worker protocol.
use super::u;
use gh_cv::region_classifier::{MinimapRegionClassifier as Regions, extract_minimap_descriptor};
use gh_cv::{global_relocator::TeyvatGlobalRelocator as Index, locator::TerrainRaster};
use ndarray::{Array2, ArrayView2};
use serde_json::{Value, json};
use std::{
    collections::{BTreeMap, HashMap},
    fs,
    path::Path,
    sync::Arc,
    thread,
};
const SIDE: usize = 112;
type Task = thread::JoinHandle<Option<Index>>;
#[derive(Default)]
pub struct Worlds {
    loaded: HashMap<i32, Option<Index>>,
    task: Option<(i32, Task)>,
    regions: Option<Regions>,
    ranking: Option<thread::JoinHandle<Option<Regions>>>,
    built: usize,
}
pub(super) fn raster(id: i32) -> Option<(TerrainRaster, std::path::PathBuf)> {
    let conf: Value = serde_json::from_str(&std::env::var("ATLAS_WORLDS_514").ok()?).ok()?;
    let item = conf.get(id.to_string())?;
    let root = Path::new(item.get("tiles")?.as_str()?);
    let output = Path::new(item.get("cache")?.as_str()?);
    let cols = item["cols"].as_u64()? as usize;
    let rows = item["rows"].as_u64()? as usize;
    let ox = item["ox"].as_f64()?;
    let oy = item["oy"].as_f64()?;
    if !(1..=64).contains(&cols)
        || !(1..=64).contains(&rows)
        || rows * cols > 1536
        || !root.is_dir()
    {
        return None;
    }
    let z = if id == 2 { 2 } else { 1 };
    let (w, h) = (256 * cols, 256 * rows);
    fs::create_dir_all(output).ok()?;
    let raster = output.join(format!("terrain_{id}_n{z}.gray"));
    let cached = fs::metadata(&raster).is_ok_and(|f| f.is_file() && f.len() == (w * h) as u64);
    let pixels = if cached {
        fs::read(&raster).ok()?
    } else {
        let mut pixels = vec![0; w * h];
        // Decode rows directly into separate destination bands. Per-worker
        // memory is one tile, and the pixel calculation stays byte-identical.
        use gh_cv::rayon::prelude::*;
        let pool=gh_cv::rayon::ThreadPoolBuilder::new().num_threads(3).build().ok()?;
        pool.install(||pixels.par_chunks_mut(w*256).enumerate().try_for_each(|(ty,band)|{
            for tx in 0..cols {
                let path=root.join(format!("{tx}_{ty}_N{z}.webp"));
                if fs::metadata(&path).ok()?.len()>2_000_000{return None}
                let img=image::load_from_memory_with_format(&fs::read(path).ok()?,image::ImageFormat::WebP).ok()?.into_rgb8();
                if img.dimensions()!=(256,256){return None}
                for (line,dst) in img.as_raw().chunks_exact(768).zip(band.chunks_exact_mut(w)){
                    for (to,p) in dst[tx*256..][..256].iter_mut().zip(line.chunks_exact(3)){
                        *to=((3*p[0] as u16+6*p[1] as u16+p[2] as u16)/10) as u8;
                    }
                }
            }
            Some(())
        }))?;
        let tmp = raster.with_extension(format!("{}.part", std::process::id()));
        if fs::write(&tmp, &pixels).is_ok() {
            let _ = fs::rename(tmp, &raster);
        }
        pixels
    };
    let terrain = TerrainRaster {
        gray: Array2::from_shape_vec((h, w), pixels).ok()?,
        meta: [0., 0., -(z as f64), ox, oy],
    };
    Some((terrain,output.to_owned()))
}
fn load(id:i32)->Option<Index>{
    let (terrain,output)=raster(id)?;
    let data = BTreeMap::from([(id, Arc::new(terrain))]);
    let idx =
        Index::from_terrain_data_with_fallback(&data, Some(output.join("teyvat.npz")), true, false);
    idx.ensure_ready_for_map(id).then_some(idx)
}
// The directory already has the Atlas map revision in its name. Rebuild when
// the set of locally available rasters changes. Only cache map features.
fn classify() -> Option<Regions> {
    let conf:Value=serde_json::from_str(&std::env::var("ATLAS_WORLDS_514").ok()?).ok()?;
    let base=Path::new(conf["2"]["cache"].as_str()?);
    let mut ids=Vec::new();
    for id in [2,7,9,34,36,37,40]{
        let z=if id==2{2}else{1};
        if conf.get(id.to_string()).is_some() && base.join(format!("terrain_{id}_n{z}.gray")).is_file(){ids.push(id)}
    }
    if ids.is_empty(){return None}
    let path=base.join("regions52-v2.npz");
    if let Some(index)=Regions::load_npz(&path,None)
        && ids.iter().all(|id|index.map_ids().contains(id)){return Some(index)}
    let pool=gh_cv::rayon::ThreadPoolBuilder::new().num_threads(2).build().ok()?;
    let mut cells=Vec::new();
    for id in ids {
        if let Some((r,_))=raster(id){
            cells.extend(pool.install(||Regions::build_cells_for_raster(id,&r)));
        }
    }
    let index=Regions::from_parts(cells,0);
    if index.is_empty(){return None}
    let temp=base.join(format!("regions52-{}.part",std::process::id()));
    if index.save_npz(&temp).is_ok(){let _=fs::rename(temp,path);}
    Some(index)
}
impl Worlds {
    // op 20, map id, width (0 = warm up), reserved, optional 112x112 luma.
    pub fn packet(&mut self, b: &[u8]) -> Option<String> {
        let id = u(b, 4) as i32;
        let size = u(b, 8) as usize;
        if !(1..=1024).contains(&id)
            || !(if u(b,0)==22 {size==480} else {matches!(size,0 | SIDE)})
            || b.len() != 16 + size * size
            || u(b, 12) != 0
        {
            return None;
        }
        if self.task.as_ref().is_some_and(|(_, job)| job.is_finished()) {
            let (key, job) = self.task.take()?;
            self.loaded.insert(key, job.join().ok().flatten());
        }
        if self.ranking.as_ref().is_some_and(|job|job.is_finished()){
            self.regions=self.ranking.take()?.join().ok().flatten();
        }
        if self.ranking.is_none() && self.loaded.len()>self.built &&
            (self.regions.is_none() || self.regions.as_ref().is_some_and(|r|!r.map_ids().contains(&id))){
            self.built=self.loaded.len();
            self.ranking=thread::Builder::new().name("atlas-regions".into()).spawn(classify).ok();
        }
        if let Some(idx) = self.loaded.get(&id) {
            let Some(idx) = idx else {
                return Some(r#"{"unavailable":true}"#.into());
            };
            let mut candidates = Vec::new();
            let mut ranked=Vec::new();
            let mut cells=Vec::new();
            if size != 0 {
                let image = ArrayView2::from_shape((size, size), &b[16..]).ok()?;
                if size==480{
                    let hit=idx.query_mmap_480_across_maps(image,Some(id),&[id]).map(|m|
                        json!({"x":m.center_x,"y":m.center_y,"r":240.*m.scale,"inliers":m.inliers}));
                    return Some(json!({"view":hit}).to_string())
                }
                if let Some(regions)=&self.regions && let Some(desc)=extract_minimap_descriptor(image){
                    ranked=regions.rank_maps_by_descriptor(&desc,7).into_iter().map(|(m,_)|m).collect();
                    for c in regions.rank_cells_for_map_by_descriptor(&desc,id,4){
                        cells.push(json!({"x":c.center_x,"y":c.center_y,"r":c.half_span_w,"score":c.score}))
                    }
                }
                for v in idx.query_candidates_gray_for_map(id, image, None, 3, 3.5) {
                    if v.world_x.is_finite() && v.world_y.is_finite() && v.score.is_finite() {
                        candidates.push(json!({"x":v.world_x,"y":v.world_y,"votes":v.score}));
                    }
                }
            }
            return Some(json!({"ready":true,"features":idx.num_descriptors_for_map(id),"candidates":candidates,"ranked":ranked,"regions":cells}).to_string());
        }
        if self.task.is_none() {
            self.task = Some((
                id,
                thread::Builder::new()
                    .name("atlas-index".into())
                    .spawn(move || {
                        let pool = gh_cv::rayon::ThreadPoolBuilder::new()
                            .num_threads(3)
                            .build()
                            .ok()?;
                        pool.install(|| load(id))
                    })
                    .ok()?,
            ));
        }
        Some(r#"{"loading":true}"#.into())
    }
}
impl Drop for Worlds {
    fn drop(&mut self) {
        if let Some((_, task)) = self.task.take() {
            let _ = task.join();
        }
    }
}
