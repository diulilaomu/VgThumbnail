//! Orthographic CPU rasterizer. Each sample keeps its nearest and farthest hit.
//! This gives inexpensive approximate group cuts without constructing solid meshes.
use crate::{color::Material, math::V};
use std::time::Instant;

#[derive(Clone, Copy)]
pub struct Hit {
    pub z: f32,
    pub normal: V,
    pub material: Material,
    far: f32,
    back: V,
}
const EMPTY: Hit = Hit {
    z: f32::NEG_INFINITY,
    far: f32::INFINITY,
    normal: V(0., 0., 0.),
    back: V(0., 0., 0.),
    material: Material::Gold,
};

impl Hit {
    fn merge(&mut self, other: Hit) {
        if other.z > self.z {
            self.z = other.z;
            self.normal = other.normal;
            self.material = other.material;
        }
        if other.far < self.far {
            self.far = other.far;
            self.back = other.back;
        }
    }
    fn cut(&mut self, b: Hit) {
        if self.z < b.far || self.far > b.z {
            return;
        }
        if self.z <= b.z {
            self.z = b.far;
            self.normal = b.back;
        }
        if self.far >= b.far {
            self.far = b.z;
            self.back = b.normal
        }
    }
    fn intersect(&mut self, b: Hit) {
        if self.z > b.z {
            self.z = b.z;
            self.normal = b.normal
        }
        if self.far < b.far {
            self.far = b.far;
            self.back = b.back
        }
    }
}

// Scratch layers are reused across groups. Only pixels touched by a group
// need resetting, including gaps that became empty after subtraction.
pub struct Layer {
    pub pixels: Vec<Hit>,
    changed: Vec<u32>,
    side: usize,
}

pub struct Budget {
    left: u64,
    samples: usize,
    start: Instant,
}
impl Budget {
    pub fn new() -> Self {
        Self {
            left: 140_000_000,
            samples: 5_000_000,
            start: Instant::now(),
        }
    }
    pub fn charge(&mut self, n: usize) -> Option<()> {
        let before = self.left;
        self.left = self.left.checked_sub(n as u64)?;
        if before >> 17 != self.left >> 17 && self.start.elapsed().as_millis() > 3200 {
            return None;
        }
        Some(())
    }
    pub fn samples(&mut self, n: usize) -> Option<()> {
        self.samples = self.samples.checked_sub(n)?;
        self.charge(n)
    }
}

impl Layer {
    pub fn new(side: usize) -> Self {
        Self {
            pixels: vec![EMPTY; side * side],
            changed: vec![],
            side,
        }
    }
    fn sample(&mut self, index: usize) -> &mut Hit {
        let p = &mut self.pixels[index];
        if p.z == f32::NEG_INFINITY && p.far == f32::INFINITY {
            self.changed.push(index as u32);
        }
        p
    }
    fn put(&mut self, index: usize, z: f32, n: V, m: Material) {
        let p = self.sample(index);
        if p.z < z {
            p.z = z;
            p.normal = n;
            p.material = m
        }
        if p.far > z {
            p.far = z;
            p.back = n
        }
    }
    pub fn combine(&mut self, rhs: &mut Self, mode: u8, work: &mut Budget) -> Option<()> {
        work.charge(rhs.changed.len())?;
        if mode == 3 {
            work.charge(self.changed.len())?;
            for &i in &self.changed {
                let p = &mut self.pixels[i as usize];
                let b = rhs.pixels[i as usize];
                if b.z < b.far {
                    p.far = f32::INFINITY
                } else {
                    p.intersect(b)
                }
            }
        }
        for i in rhs.changed.drain(..) {
            let b = std::mem::replace(&mut rhs.pixels[i as usize], EMPTY);
            if b.z < b.far || mode == 3 {
                continue;
            }
            if mode == 4 {
                self.pixels[i as usize].cut(b);
            } else {
                self.sample(i as usize).merge(b)
            }
        }
        Some(())
    }
    pub fn face(&mut self, a: V, b: V, c: V, m: Material, work: &mut Budget) -> Option<()> {
        let n = (b - a).cross(c - a).unit();
        self.triangle([a, b, c], [n; 3], m, work)
    }
    pub fn triangle(
        &mut self,
        [a, b, c]: [V; 3],
        normals: [V; 3],
        m: Material,
        work: &mut Budget,
    ) -> Option<()> {
        let ab = b - a;
        let ac = c - a;
        let det = ab.0 * ac.1 - ab.1 * ac.0;
        if det.abs() < 0.000001 || !det.is_finite() {
            return work.charge(1);
        }
        let span = |x: f32, y: f32, z: f32| {
            let lo = x.min(y).min(z).ceil() as usize;
            let hi = ((x.max(y).max(z).floor() + 1.) as usize).min(self.side);
            lo.min(hi)..hi
        };
        let xs = span(a.0, b.0, c.0);
        let ys = span(a.1, b.1, c.1);
        work.charge(4 + xs.len() * ys.len())?;
        let du = ac.1 / det;
        let dv = -ab.1 / det;
        let [na, nb, nc] = normals;
        for y in ys {
            let fy = (y as f32 - a.1) / det;
            for x in xs.clone() {
                let dx = x as f32 - a.0;
                let u = dx * du - fy * ac.0;
                let v = dx * dv + fy * ab.0;
                if u >= -0.00001 && v >= -0.00001 && u + v <= 1.00001 {
                    let z = a.2 + ab.2 * u + ac.2 * v;
                    let n = na + (nb - na) * u + (nc - na) * v;
                    self.put(y * self.side + x, z, n, m)
                }
            }
        }
        Some(())
    }
    pub fn stroke(&mut self, a: V, b: V, r: f32, work: &mut Budget) -> Option<()> {
        let d = b - a;
        let steps =
            d.0.abs()
                .max(d.1.abs())
                .ceil()
                .clamp(1., (self.side * 3) as f32) as usize;
        work.charge((steps + 1) * ((r * 2. + 2.) as usize).pow(2))?;
        for i in 0..=steps {
            let p = a + d * (i as f32 / steps as f32);
            for y in (p.1 - r).ceil() as usize..((p.1 + r + 1.) as usize).min(self.side) {
                for x in (p.0 - r).ceil() as usize..((p.0 + r + 1.) as usize).min(self.side) {
                    if (x as f32 - p.0).powi(2) + (y as f32 - p.1).powi(2) <= r * r {
                        self.put(y * self.side + x, p.2, V(0., 0., 1.), Material::Ink)
                    }
                }
            }
        }
        Some(())
    }

    // Scan-convert the end faces using even-odd fill. Contours sharing
    // an end plane can contain holes or disconnected islands.
    pub fn cap(&mut self, rings: &[Vec<V>], m: Material, work: &mut Budget) -> Option<()> {
        let mut normal = V::default();
        let mut low = self.side;
        let mut high = 0;
        for ring in rings {
            if ring.len() < 3 {
                continue;
            }
            for (i, &p) in ring.iter().enumerate() {
                let q = ring[(i + 1) % ring.len()];
                normal = normal + (p - ring[0]).cross(q - ring[0]);
                low = low.min(p.1.ceil() as usize);
                high = high.max((p.1.ceil() as usize).min(self.side))
            }
        }
        let normal = normal.unit();
        if normal.2.abs() < 0.0001 || high <= low {
            return Some(());
        }
        let mut hits = Vec::new();
        for y in low..high {
            hits.clear();
            for ring in rings {
                work.charge(1 + ring.len())?;
                for (i, &p) in ring.iter().enumerate() {
                    let q = ring[(i + 1) % ring.len()];
                    if (p.1 > y as f32) != (q.1 > y as f32) {
                        if hits.len() > 65_536 {
                            return None;
                        }
                        hits.push(p + (q - p) * ((y as f32 - p.1) / (q.1 - p.1)));
                    }
                }
            }
            hits.sort_unstable_by(|a, b| a.0.total_cmp(&b.0));
            for pair in hits.chunks_exact(2) {
                let (a, b) = (pair[0], pair[1]);
                let xs = a.0.ceil() as usize..(b.0.ceil() as usize).min(self.side);
                work.charge(xs.len())?;
                for x in xs {
                    self.put(
                        y * self.side + x,
                        a.2 + (b.2 - a.2) * ((x as f32 - a.0) / (b.0 - a.0)),
                        normal,
                        m,
                    );
                }
            }
        }
        Some(())
    }
    pub fn finish(mut self, side: usize) -> Option<Vec<u8>> {
        for p in &mut self.pixels {
            if p.z < p.far {
                *p = EMPTY;
            }
        }
        if !self.pixels.iter().any(|p| p.z.is_finite()) {
            return None;
        }
        Some(crate::color::resolve(&self.pixels, self.side, side))
    }
}
