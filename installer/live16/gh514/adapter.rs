// Adapter between the Atlas wire format and the original Genshin-helper v5.14.0
// state machine. Measurements, positions and filters stay local to one matcher.
use super::heading::{
    CameraHeadingFuser, CircularAngleSmoother, ConeMethod, FuserSource, shortest_angle_delta,
};
use super::state::{MinimapTrackerConfig, PoseMeasurement, TrackerFSM, TrackerState};
use std::time::Instant;

pub struct Session {
    epoch: u32,
    start: Instant,
    tracker: TrackerFSM,
    camera: CameraHeadingFuser,
    smoother: CircularAngleSmoother,
    body: CircularAngleSmoother,
    last_angle: Option<f64>,
}
impl Session {
    pub fn new(epoch: u32) -> Self {
        Self {
            epoch,
            start: Instant::now(),
            tracker: TrackerFSM::new(MinimapTrackerConfig::production_defaults())
                .expect("valid tracker settings"),
            camera: CameraHeadingFuser::default(),
            smoother: CircularAngleSmoother::new(0.72, 0.4).expect("angle settings"),
            body: CircularAngleSmoother::new(0.76, 0.6).expect("arrow settings"),
            last_angle: None,
        }
    }
    fn clear_heading(&mut self) {
        self.last_angle = None;
        self.camera.reset();
        self.body.reset();
        self.smoother.reset();
    }
    // op, epoch, map, floor, flags, x, y, score, yaw, confidence, body, quality. A yaw of -1 is unavailable.
    pub fn packet(&mut self, data: &[u8]) -> Option<String> {
        if data.len() != 48 {
            return None;
        }
        let word = |i: usize| u32::from_le_bytes(data[i..i + 4].try_into().unwrap());
        let val = |i| f32::from_bits(word(i)) as f64;
        let (epoch, map, floor, flags) = (word(4), word(8), word(12), word(16));
        let (x, y, score, yaw) = (val(20), val(24), val(28), val(32));
        let confidence = val(36);
        let (body, quality) = (val(40), val(44));
        if !(0.0..=1.0).contains(&quality)
            || !(body == -1.0 || (0.0..=360.0).contains(&body))
            || word(0) != 18
            || !(0.0..=1.0).contains(&confidence)
            || (flags & 1 != 0 && map == 0)
            || epoch == 0
            || map > 65535
            || floor > 1_000_000
            || flags > 7
            || !(-50000.0..=50000.0).contains(&x)
            || !(-50000.0..=50000.0).contains(&y)
            || !(0.0..=1.0).contains(&score)
            || !(yaw == -1.0 || (0.0..=360.0).contains(&yaw))
        {
            return None;
        }
        if epoch != self.epoch {
            *self = Self::new(epoch)
        }
        let now = self.start.elapsed().as_secs_f64();
        let found = flags & 1 != 0;
        if flags & 2 != 0
            || self
                .tracker
                .last_accepted_timestamp
                .is_some_and(|t| now - t > self.tracker.config.lost_timeout_seconds)
        {
            self.tracker.force_lost(now).ok()?;
            self.clear_heading();
        }
        let m = PoseMeasurement {
            found,
            map_id: Some(map as i32),
            world_x: Some(x),
            world_y: Some(y),
            confidence: score,
            is_underground: floor != 0,
            floor_id: (floor != 0).then_some(floor as i32),
            match_method: "atlas".to_owned(),
            floor_name: floor.to_string(),
            reason: None,
        };
        let prev = self.tracker.state;
        let (accepted, _, reason) = self.tracker.update(&m, now).ok()?;
        let mode = self.tracker.state.as_str();
        // Keep the last location internally for recovery. Never return it to the
        // overlay or the automatic pickup handler as a fresh measurement.
        if !accepted {
            if self.tracker.state == TrackerState::Lost {
                self.clear_heading();
            }
            return Some(format!(r#"{{"accepted":false,"mode":"{mode}"}}"#));
        }
        let relocated = reason.as_deref() == Some("relocation_confirmed");
        if relocated || prev == TrackerState::Acquiring {
            self.clear_heading()
        }
        if self
            .last_angle
            .is_some_and(|t| now - t > self.camera.stale_s)
        {
            self.clear_heading()
        }
        let direct = flags & 4 != 0;
        let reading = (yaw >= 0.0).then_some(yaw);
        let source = if reading.is_none() {
            ConeMethod::None
        } else if direct {
            ConeMethod::BgrBlend
        } else {
            ConeMethod::HsvAdaptive
        };
        let arrow = (body >= 0.0 && quality >= 0.5).then_some(body);
        let body_value = if let Some(value) = arrow {
            if self
                .body
                .angle()
                .is_some_and(|last| shortest_angle_delta(last, value).abs() > 25.0)
            {
                self.body.reset()
            }
            self.body.update(arrow).unwrap_or(value).to_string()
        } else {
            self.body.reset();
            "null".to_owned()
        };
        let estimate = self
            .camera
            .update(reading, confidence, source, arrow, quality, now);
        // Body is useful for confirming an uncertain cone, but is not camera yaw.
        let estimate = if self.camera.source() == FuserSource::Body {
            self.smoother.reset();
            None
        } else {
            estimate
        };
        if let (Some(a), Some(b)) = (reading, estimate) {
            if shortest_angle_delta(a, b).abs() < 2.0 {
                self.last_angle = Some(now)
            }
        }
        if let (Some(a), Some(b)) = (self.smoother.angle(), estimate) {
            if shortest_angle_delta(a, b).abs() > 25.0 {
                self.smoother.reset()
            }
        }
        let heading = self
            .smoother
            .update(estimate)
            .map_or_else(|| "null".to_owned(), |v| v.to_string());
        let (px, py) = (self.tracker.x?, self.tracker.y?);
        Some(format!(
            r#"{{"accepted":true,"mode":"{mode}","x":{px},"y":{py},"angle":{heading},"body":{body_value},"relocated":{relocated}}}"#
        ))
    }
}
