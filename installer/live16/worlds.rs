//! Build the native gh-cv search database from the installed Atlas WebP tiles.
//! Paths originate in the desktop host, never in the worker protocol.
use super::u;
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
}
fn load(id: i32) -> Option<Index> {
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
        for ty in 0..rows {
            for tx in 0..cols {
                let path = root.join(format!("{tx}_{ty}_N{z}.webp"));
                if fs::metadata(&path).ok()?.len() > 2_000_000 {
                    return None;
                }
                let img = image::load_from_memory_with_format(
                    &fs::read(path).ok()?,
                    image::ImageFormat::WebP,
                )
                .ok()?
                .into_rgb8();
                if img.dimensions() != (256, 256) {
                    return None;
                }
                for (row, line) in img.as_raw().chunks_exact(3 * 256).enumerate() {
                    let start = (ty * 256 + row) * w + tx * 256;
                    for (i, p) in line.chunks_exact(3).enumerate() {
                        pixels[start + i] =
                            ((3 * p[0] as u16 + 6 * p[1] as u16 + p[2] as u16) / 10) as u8;
                    }
                }
            }
        }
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
    let data = BTreeMap::from([(id, Arc::new(terrain))]);
    let idx =
        Index::from_terrain_data_with_fallback(&data, Some(output.join("teyvat.npz")), true, false);
    idx.ensure_ready_for_map(id).then_some(idx)
}
impl Worlds {
    // op 20, map id, width (0 = warm up), reserved, optional 112x112 luma.
    pub fn packet(&mut self, b: &[u8]) -> Option<String> {
        let id = u(b, 4) as i32;
        let size = u(b, 8) as usize;
        if !(1..=1024).contains(&id)
            || !matches!(size, 0 | SIDE)
            || b.len() != 16 + size * size
            || u(b, 12) != 0
        {
            return None;
        }
        if self.task.as_ref().is_some_and(|(_, job)| job.is_finished()) {
            let (key, job) = self.task.take()?;
            self.loaded.insert(key, job.join().ok().flatten());
        }
        if let Some(idx) = self.loaded.get(&id) {
            let Some(idx) = idx else {
                return Some(r#"{"unavailable":true}"#.into());
            };
            let mut candidates = Vec::new();
            if size != 0 {
                let image = ArrayView2::from_shape((size, size), &b[16..]).ok()?;
                for v in idx.query_candidates_gray_for_map(id, image, None, 3, 3.5) {
                    if v.world_x.is_finite() && v.world_y.is_finite() && v.score.is_finite() {
                        candidates.push(json!({"x":v.world_x,"y":v.world_y,"votes":v.score}));
                    }
                }
            }
            return Some(json!({"ready":true,"features":idx.num_descriptors_for_map(id),"candidates":candidates}).to_string());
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
