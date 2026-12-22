//! Tensor product cubic B-spline sampling. Only two sampled rows are kept.
use crate::{
    color::Material,
    math::V,
    raster::{Budget, Layer},
};

#[derive(Clone, Copy)]
pub struct Axis {
    count: usize,
    closed: bool,
    start: usize,
    end: usize,
    steps: usize,
}
impl Axis {
    pub fn new(count: usize, flags: &[u32], steps: usize) -> Self {
        let closed = flags[2] != 0;
        let start = usize::from(!closed && flags[0] != 0);
        let end = if closed {
            count
        } else {
            count.saturating_sub(1 + usize::from(flags[1] != 0))
        };
        Self {
            count,
            closed,
            start,
            end,
            steps,
        }
    }
    fn intervals(self) -> usize {
        self.end.saturating_sub(self.start) * self.steps
    }
    fn blend(self, i: usize) -> Blend {
        let span = (i / self.steps + self.start).min(self.end - 1);
        let t = (i - (span - self.start) * self.steps) as f32 / self.steps as f32;
        let u = 1. - t;
        let mut w = [
            u * u * u / 6.,
            (4. - 6. * t * t + 3. * t * t * t) / 6.,
            (4. - 6. * u * u + 3. * u * u * u) / 6.,
            t * t * t / 6.,
        ];
        let mut d = [
            -u * u * 0.5,
            t * (1.5 * t - 2.),
            u * (2. - 1.5 * u),
            t * t * 0.5,
        ];
        let mut ix = [
            (span + self.count - 1) % self.count,
            span,
            (span + 1) % self.count,
            (span + 2) % self.count,
        ];
        // Mirrored controls for an unwrapped end, folded into the weights.
        if !self.closed {
            if span == 0 {
                ix[0] = 0;
                for k in [&mut w, &mut d] {
                    k[1] += 2. * k[0];
                    k[2] -= k[0];
                    k[0] = 0.;
                }
            }
            if span + 2 == self.count {
                ix[3] = self.count - 1;
                for k in [&mut w, &mut d] {
                    k[2] += 2. * k[3];
                    k[1] -= k[3];
                    k[3] = 0.;
                }
            }
        }
        Blend { ix, w, d }
    }
}
struct Blend {
    ix: [usize; 4],
    w: [f32; 4],
    d: [f32; 4],
}
fn dot(v: [V; 4], k: [f32; 4]) -> V {
    v[0] * k[0] + v[1] * k[1] + v[2] * k[2] + v[3] * k[3]
}

pub fn curve(pts: &[V], p: [u32; 4], work: &mut Budget) -> Option<Vec<V>> {
    if pts.len() < 2 {
        return Some(vec![]);
    }
    let axis = Axis::new(pts.len(), &p, 8);
    if p[3] == 0 || axis.intervals() == 0 {
        let mut line = pts.to_vec();
        if axis.closed {
            line.push(pts[0])
        }
        return Some(line);
    }
    work.samples(axis.intervals() + 1)?;
    if axis.intervals() > 350_000 {
        return None;
    }
    Some(
        (0..=axis.intervals())
            .map(|i| {
                let b = axis.blend(i);
                dot(b.ix.map(|k| pts[k]), b.w)
            })
            .collect(),
    )
}
#[derive(Clone, Copy)]
struct Vertex {
    p: V,
    n: V,
}
fn facet(buf: &mut Layer, tri: [Vertex; 3], m: Material, work: &mut Budget) -> Option<()> {
    let [a, b, c] = tri.map(|t| t.p);
    let flat = (b - a).cross(c - a).unit();
    let n = tri.map(|s| if s.n.dot(s.n) < 0.1 { flat } else { s.n });
    buf.triangle([a, b, c], n, m, work)
}

pub fn sheet(
    pts: &[V],
    p: [u32; 13],
    detail: usize,
    m: Material,
    buf: &mut Layer,
    work: &mut Budget,
) -> Option<()> {
    let (rows, cols) = (p[0] as usize, p[1] as usize);
    let steps = |n: usize, raw: u32| {
        if n == 2 || raw == 0 {
            1
        } else {
            (raw as usize).clamp(2, detail)
        }
    };
    let a = Axis::new(rows, &p[2..], steps(rows, p[5]));
    let b = Axis::new(cols, &p[7..], steps(cols, p[10]));
    let (nr, nc) = (a.intervals() + 1, b.intervals() + 1);
    if nr < 2 || nc < 2 {
        return Some(());
    }
    if nr > 100_000 || nc > 100_000 {
        return None;
    }
    work.samples(nr.checked_mul(nc)?)?;
    let columns: Vec<_> = (0..nc).map(|j| b.blend(j)).collect();
    let mut prev = Vec::<Vertex>::with_capacity(nc);
    let mut curr = Vec::<Vertex>::with_capacity(nc);
    let mut left = Vec::new();
    let mut right = Vec::new();
    let mut strip = vec![(V::default(), V::default()); cols];
    for i in 0..nr {
        let u = a.blend(i);
        for (j, s) in strip.iter_mut().enumerate() {
            let cv = u.ix.map(|r| pts[r * cols + j]);
            *s = (dot(cv, u.w), dot(cv, u.d))
        }
        curr.clear();
        for v in &columns {
            let row = v.ix.map(|k| strip[k].0);
            let du = dot(v.ix.map(|k| strip[k].1), v.w);
            let dv = dot(row, v.d);
            curr.push(Vertex {
                p: dot(row, v.w),
                n: du.cross(dv).unit(),
            })
        }
        if !a.closed && (i == 0 || i == nr - 1) {
            buf.cap(&[curr.iter().map(|s| s.p).collect()], m, work)?;
        }
        if !b.closed {
            left.push(curr[0].p);
            right.push(curr[nc - 1].p)
        }
        if i > 0 {
            for j in 1..nc {
                facet(buf, [prev[j - 1], curr[j - 1], curr[j]], m, work)?;
                facet(buf, [prev[j - 1], curr[j], prev[j]], m, work)?;
            }
        }
        std::mem::swap(&mut prev, &mut curr);
    }
    if !b.closed {
        buf.cap(&[left], m, work)?;
        buf.cap(&[right], m, work)?;
    }
    Some(())
}
