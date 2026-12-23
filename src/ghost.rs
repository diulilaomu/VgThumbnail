//! Read-only ghost detection on serialized Type 3 control nets.
//! The fourth word in each point is a flag, not a component of the position.
use crate::{
    jcd::{Part, Points, Shape},
    math::{Matrix, V},
};
use std::collections::HashMap;

type P = [f64; 3];

fn p(V(x, y, z): V) -> P {
    [x as f64, y as f64, z as f64]
}

fn coords(v: V) -> [u32; 3] {
    [v.0.to_bits(), v.1.to_bits(), v.2.to_bits()]
}

fn identify(points: Points<'_>, placement: &Matrix) -> (u32, [f32; 3]) {
    let mut fingerprint = 2166136261u32;
    let mut sum = [0.; 3];
    for v in points.iter() {
        for byte in coords(v).into_iter().flat_map(u32::to_le_bytes) {
            fingerprint = (fingerprint ^ byte as u32).wrapping_mul(16777619);
        }
        for (s, x) in sum.iter_mut().zip(p(v)) {
            *s += x;
        }
    }
    let center = sum.map(|s| (s / points.len() as f64) as f32);
    // The secondary object matrix maps a local centroid to its instance.
    // Compare all three axes to avoid treating circular arrays as duplicates.
    let world = std::array::from_fn(|axis| {
        let row = &placement[axis * 4..];
        (row[0] as f64 * center[0] as f64
            + row[1] as f64 * center[1] as f64
            + row[2] as f64 * center[2] as f64
            + placement[12 + axis] as f64) as f32
    });
    (fingerprint, world)
}

fn triple(a: P, b: P, c: P) -> f64 {
    a[0] * (b[1] * c[2] - b[2] * c[1])
        + a[1] * (b[2] * c[0] - b[0] * c[2])
        + a[2] * (b[0] * c[1] - b[1] * c[0])
}

// Evaluate only once per genuinely repeated grid. This is a volume
// safeguard for overlap detection only, never a reason to hide a part.
fn solid(points: Points<'_>, rows: usize, cols: usize) -> bool {
    let mut lo = [f64::INFINITY; 3];
    let mut hi = [f64::NEG_INFINITY; 3];
    for pos in points.iter().map(p) {
        for k in 0..3 {
            lo[k] = lo[k].min(pos[k]);
            hi[k] = hi[k].max(pos[k]);
        }
    }
    let diag = (0..3).map(|k| (hi[k] - lo[k]).powi(2)).sum::<f64>().sqrt();
    let vertex = |i| {
        let pos = p(points.get(i));
        std::array::from_fn(|k| pos[k] - (hi[k] + lo[k]) * 0.5)
    };
    let mut volume = 0.;
    for row in 0..rows - 1 {
        for col in 0..cols - 1 {
            let i = row * cols + col;
            let a = vertex(i);
            let b = vertex(i + cols);
            let c = vertex(i + cols + 1);
            let d = vertex(i + 1);
            volume += triple(a, b, c) / 6. + triple(a, c, d) / 6.;
        }
    }
    let cube = diag.powi(3);
    diag > 1e-5 && volume.abs() > 1e-10 && cube > 1e-12 && volume.abs() / cube >= 0.005
}

struct Cluster<'a> {
    sample: Points<'a>,
    world: [f32; 3],
    grid: [u32; 2],
    count: usize,
    protect: bool,
}

#[derive(Default)]
pub(crate) struct Filter<'a> {
    lookup: HashMap<(i16, u32), usize>,
    clusters: Vec<Cluster<'a>>,
}

impl<'a> Filter<'a> {
    pub fn record(
        &mut self,
        layer: i16,
        pts: Points<'a>,
        grid: [u32; 2],
        matrix: &Matrix,
    ) -> Option<usize> {
        if !(1..=1024).contains(&pts.len()) {
            return None;
        }
        let (hash, world) = identify(pts, matrix);
        let index = *self.lookup.entry((layer, hash)).or_insert_with(|| {
            let next = self.clusters.len();
            self.clusters.push(Cluster {
                sample: pts,
                world,
                grid,
                count: 0,
                protect: false,
            });
            next
        });
        let c = &mut self.clusters[index];
        if !c.protect {
            // Inconclusive placement, a hash collision or a different grid
            // conservatively preserves the entire group.
            c.protect = c.grid != grid
                || world
                    .iter()
                    .zip(c.world)
                    .any(|(x, y)| !x.is_finite() || (x - y).abs() > 1e-3)
                || (c.count > 0 && !pts.iter().map(coords).eq(c.sample.iter().map(coords)));
            c.count += 1;
            if c.count == 8 && !c.protect {
                c.protect = solid(pts, grid[0] as usize, grid[1] as usize);
            }
        }
        Some(index)
    }

    pub fn finish(&self, parts: &mut [Part<'_>]) {
        for part in parts {
            if let Some(i) = part.cluster {
                let group = &self.clusters[i];
                if group.count >= 8 && !group.protect {
                    part.shape = Shape::Empty;
                }
            }
            if let Shape::Group(_, children) = &mut part.shape {
                self.finish(children);
            }
        }
    }
}

#[cfg(all(test, windows))]
#[path = "../tests/unit/ghost.rs"]
mod tests;
