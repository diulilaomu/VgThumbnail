use crate::{
    color::Material,
    jcd::{Part, Shape, word},
    math::{Matrix, V, place},
    raster::{Budget, Layer},
    spline,
};

#[derive(Default)]
struct Extent {
    span: Option<(V, V)>,
    controls: usize,
}
impl Extent {
    fn add(&mut self, p: V) {
        if !p.valid() {
            return;
        }
        let q = p.view();
        let (min, max) = self.span.get_or_insert((q, q));
        min.0 = min.0.min(q.0);
        min.1 = min.1.min(q.1);
        min.2 = min.2.min(q.2);
        max.0 = max.0.max(q.0);
        max.1 = max.1.max(q.1);
        max.2 = max.2.max(q.2);
    }
}

fn extrusion(p: &[u32; 8], v: V, end: bool) -> V {
    let mut a = [v.0, v.1, v.2];
    let height = f32::from_bits(p[6])
        + f32::from_bits(p[7]) * (u32::from(p[4] != 0) + u32::from(p[5] != 0)) as f32;
    a[p[3] as usize] = if !end {
        0.
    } else if p[3] == 1 {
        -height
    } else {
        height
    };
    V(a[0], a[1], a[2])
}

fn measure(parts: &[Part], solid: &mut Extent, lines: &mut Extent) {
    for item in parts {
        match &item.shape {
            Shape::Empty => {}
            Shape::Line(p, _) => p.iter().for_each(|q| lines.add(q)),
            Shape::Mesh(p, ..) | Shape::Sheet(p, _) => {
                if matches!(item.shape, Shape::Sheet(..)) {
                    solid.controls += p.len()
                }
                p.iter().for_each(|q| solid.add(q))
            }
            Shape::Block(m, p, _, points) => {
                for q in points.iter() {
                    solid.add(place(m, extrusion(p, q, false)));
                    solid.add(place(m, extrusion(p, q, true)));
                }
            }
            Shape::Gem(m, kind) => {
                let cut = Cut::new(*kind);
                for i in 0..cut.sides {
                    let (a, b) = cut.edge(i);
                    solid.add(place(m, a));
                    solid.add(place(m, b));
                }
                solid.add(place(m, cut.culet()));
            }
            Shape::Group(mode, children) => {
                let n = if *mode == 4 {
                    1.min(children.len())
                } else {
                    children.len()
                };
                measure(&children[..n], solid, lines)
            }
        }
    }
}

// Type 99 uses a unit *radius* for round stones. The elongated cuts have
// their own proportions. Fit the same vertices that will be rasterized.
struct Cut {
    kind: u32,
    sides: usize,
    top: f32,
    depth: f32,
}
impl Cut {
    fn new(kind: u32) -> Self {
        let (sides, top, depth) = match kind {
            1 => (16, 0.27, 0.67),
            3 => (24, 0.28, 0.90),
            4 | 7 => (4, 0.30, 1.),
            5 => (4, 0.25, 0.7),
            6 => (16, 0.32, 0.8),
            8 => (4, 0.25, 0.625),
            9 => (3, 0.2, 0.7),
            12..=16 => (8, 0.34, 0.85),
            _ => (16, 0.4, 1.),
        };
        Self {
            kind,
            sides,
            top,
            depth,
        }
    }
    fn culet(&self) -> V {
        V(0., 0., -self.depth)
    }
    fn outline(&self, i: f32) -> V {
        let a = std::f32::consts::TAU * i / self.sides as f32;
        let (s, c) = a.sin_cos();
        let (x, y) = match self.kind {
            1 => (c * 0.67 * (1. - 0.46 * s.abs()), s * 1.392),
            2 => (c * 0.94 * (1. - 0.41 * s), s * 1.3315 + 0.3315),
            3 => (
                s.powi(3) * 0.93,
                (13. * c - 5. * (2. * a).cos() - 2. * (3. * a).cos() - (4. * a).cos()) / 17.5,
            ),
            4 | 5 | 7 | 8 => {
                let (width, height) = match self.kind {
                    5 => (0.5, 1.),
                    7 => (1., 1.2),
                    8 => (0.625, 0.625),
                    _ => (1., 1.),
                };
                ((c - s) * width, (s + c) * height)
            }
            6 => (c * 0.8, s * 1.2),
            9 => (s, c),
            11 | 14 | 15 | 16 | 21 | 22 | 24 | 26 => (c * 0.68, s),
            _ => (c, s),
        };
        V(x, y, 0.)
    }
    fn edge(&self, i: usize) -> (V, V) {
        let twist = if self.sides == 16 { 0.5 } else { 0. };
        (
            self.outline(i as f32),
            self.outline(i as f32 + twist) * 0.55 + V(0., 0., self.top),
        )
    }
}

struct View {
    centre: V,
    offset: V,
    scale: f32,
    detail: usize,
    wire: bool,
    radius: f32,
}

impl View {
    fn point(&self, p: V) -> V {
        (p.view() - self.centre) * self.scale + self.offset
    }

    // Referenced stones are represented by analytical cuts. This avoids a
    // runtime gem library, and the original placement and scale still apply.
    fn gem(
        &self,
        mat: &Matrix,
        kind: u32,
        m: Material,
        buf: &mut Layer,
        work: &mut Budget,
    ) -> Option<()> {
        let put = |p| self.point(place(mat, p));
        let cut = Cut::new(kind);
        let n = cut.sides;
        let crown = put(V(0., 0., cut.top));
        let bottom = put(cut.culet());
        let ring = |i| {
            let (a, b) = cut.edge(i);
            (put(a), put(b))
        };
        for i in 0..n {
            let (a, b) = ring(i);
            let (c, d) = ring((i + 1) % n);
            buf.face(a, c, bottom, m, work)?;
            buf.face(a, b, c, m, work)?;
            buf.face(b, c, d, m, work)?;
            buf.face(b, d, crown, m, work)?;
        }
        Some(())
    }

    fn paint(
        &self,
        item: &Part,
        buf: &mut Layer,
        pool: &mut [Layer],
        work: &mut Budget,
    ) -> Option<()> {
        work.charge(10)?;
        let m = Material::of(item.name, matches!(item.shape, Shape::Gem(..)));
        match &item.shape {
            Shape::Empty => {}
            Shape::Line(points, params) => {
                if self.wire {
                    if points.len() > 400_000 {
                        return None;
                    }
                    let pts: Vec<_> = points.iter().map(|v| self.point(v)).collect();
                    let path = spline::curve(&pts, *params, work)?;
                    for line in path.windows(2) {
                        buf.stroke(line[0], line[1], self.radius, work)?
                    }
                }
            }
            Shape::Group(mode, children) => {
                // Two scratch buffers are used for one local CSG operation.
                // Deeper cuts still display their base, never a free cutter.
                if matches!(mode, 3 | 4) && !self.wire && children.len() > 1 && pool.len() >= 2 {
                    let (scratch, tail) = pool.split_at_mut(2);
                    let [lhs, rhs] = scratch else { return None };
                    children.iter().enumerate().try_for_each(|(i, child)| {
                        if i == 0 {
                            return self.paint(child, lhs, tail, work);
                        }
                        if matches!(child.shape, Shape::Empty | Shape::Line(..)) {
                            return Some(());
                        }
                        self.paint(child, rhs, tail, work)?;
                        lhs.combine(rhs, *mode, work)
                    })?;
                    buf.combine(lhs, 2, work)?;
                } else {
                    let take = if *mode == 4 { 1 } else { children.len() };
                    for child in children.iter().take(take) {
                        self.paint(child, buf, pool, work)?
                    }
                }
            }
            _ if self.wire => {}
            Shape::Sheet(points, p) => {
                if points.len() > 1_000_000 {
                    return None;
                }
                let pts: Vec<_> = points.iter().map(|v| self.point(v)).collect();
                spline::sheet(&pts, *p, self.detail, m, buf, work)?;
            }
            Shape::Mesh(points, sizes, indices) => {
                let mut cursor = indices
                    .chunks_exact(4)
                    .map(|b| self.point(points.get(word(b) as usize)));
                for size in sizes.chunks_exact(4) {
                    let n = word(size) as usize;
                    work.charge(n + 1)?;
                    let mut polygon = cursor.by_ref().take(n);
                    if let (Some(a), Some(mut b)) = (polygon.next(), polygon.next()) {
                        for c in polygon {
                            buf.face(a, b, c, m, work)?;
                            b = c;
                        }
                    }
                }
            }
            Shape::Gem(mat, id) => self.gem(mat, *id, m, buf, work)?,
            Shape::Block(mat, p, segments, points) => {
                if points.len() > 250_000 || segments.len() > 8 * 25_000 {
                    return None;
                }
                let mut rings = vec![];
                let mut start = 0;
                let delta = self.point(place(mat, extrusion(p, V::default(), true)))
                    - self.point(place(mat, V::default()));
                let mut count = 0;
                for seg in segments.chunks_exact(8) {
                    let n = word(seg) as usize;
                    let pts: Vec<_> = (start..start + n)
                        .map(|k| self.point(place(mat, extrusion(p, points.get(k), false))))
                        .collect();
                    start += n;
                    let path = spline::curve(&pts, [0, 0, 1, word(&seg[4..])], work)?;
                    count += path.len();
                    if count > 600_000 {
                        return None;
                    }
                    for edge in path.windows(2) {
                        let (a, b) = (edge[0], edge[1]);
                        buf.face(a, b, b + delta, m, work)?;
                        buf.face(b + delta, a + delta, a, m, work)?;
                    }
                    rings.push(path)
                }
                buf.cap(&rings, m, work)?;
                for q in rings.iter_mut().flatten() {
                    *q = *q + delta
                }
                buf.cap(&rings, m, work)?;
            }
        }
        Some(())
    }
}

fn cut_depth(parts: &[Part]) -> usize {
    parts
        .iter()
        .map(|part| match &part.shape {
            Shape::Group(mode, children) => {
                usize::from(matches!(mode, 3 | 4) && children.len() > 1) + cut_depth(children)
            }
            _ => 0,
        })
        .max()
        .unwrap_or(0)
}

pub fn draw(scene: &[Part], side: usize) -> Result<Vec<u8>, crate::PreviewError> {
    use crate::PreviewError;
    let mut solid = Extent::default();
    let mut lines = Extent::default();
    measure(scene, &mut solid, &mut lines);
    let (lo, hi) = solid.span.or(lines.span).ok_or(PreviewError::Empty)?;
    let span = (hi.0 - lo.0).max(hi.1 - lo.1);
    if !(1e-8..1e9).contains(&span) {
        return Err(PreviewError::Empty);
    }
    let ss = match side {
        1..=96 => 3,
        97..=320 => 2,
        _ => 1,
    };
    let w = ss * side;
    let offset = (w - 1) as f32 * 0.5;
    let detail = match solid.controls {
        0..=6000 => 8,
        6001..=24_000 => 5,
        24_001..=80_000 => 4,
        80_001..=240_000 => 3,
        _ => 2,
    };
    let view = View {
        scale: w as f32 * 0.935 / span,
        centre: (lo + hi) * 0.5,
        offset: V(offset, offset, 0.),
        detail,
        wire: solid.span.is_none(),
        radius: (side as f32 * 0.004).clamp(0.75, 3.) * ss as f32,
    };
    let mut work = Budget::new();
    let mut layer = Layer::new(w);
    let max_pairs = if w <= 512 { 2 } else { 1 };
    let mut pool: Vec<_> = (0..2 * cut_depth(scene).min(max_pairs))
        .map(|_| Layer::new(w))
        .collect();
    for item in scene {
        view.paint(item, &mut layer, &mut pool, &mut work)
            .ok_or(PreviewError::Limit)?
    }
    drop(pool);
    layer.finish(side).ok_or(PreviewError::Empty)
}
