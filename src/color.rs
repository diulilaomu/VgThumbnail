//! Studio lighting for the small-size preview. Material names are hints only.
use crate::{math::V, raster::Hit};
#[derive(Clone, Copy, PartialEq)]
pub enum Material {
    Gold,
    Silver,
    Rose,
    Onyx,
    Ruby,
    Blue,
    Green,
    Pearl,
    Diamond,
    Ink,
}
use Material::*;

impl Material {
    pub fn of(name: &[u8], stone: bool) -> Self {
        let n = &name[..name.len().min(128)];
        let has = |s: &[u8]| n.windows(s.len()).any(|b| b.eq_ignore_ascii_case(s));
        if has(b"black") || has(b"onyx") {
            Onyx
        } else if has(b"ruby") || has(b"_red") || has(b"coral") {
            Ruby
        } else if has(b"blue") || has(b"cyan") || has(b"sapph") {
            Blue
        } else if has(b"green") || has(b"jade") || has(b"emerald") {
            Green
        } else if has(b"pink") || has(b"rose") || has(b"goldred") {
            Rose
        } else if has(b"pearl") {
            Pearl
        } else if has(b"silver") || has(b"whit") || has(b"plat") || has(b"gwdull") {
            Silver
        } else if stone || has(b"diam") || has(b"brill") {
            Diamond
        } else {
            Gold
        }
    }
}

fn light(mut n: V, m: Material, ao: f32) -> V {
    if m == Ink {
        return V(31., 130., 181.);
    }
    if n.2 < 0. {
        n = n * (-1.)
    }
    let V(x, y, z) = n;
    let key = (-0.48 * x - 0.73 * y + 0.49 * z).max(0.);
    let rim = (1. - z).powi(3);
    let V(rx, ry, rz) = n * (2. * z) - V(0., 0., 1.);
    let band = |t: f32| (1. - t * t).max(0.).powi(2);
    let diffuse = 0.52 + 0.44 * key - 0.10 * y;
    let box1 = band((ry + 0.30 * rx + 0.58) * 3.7);
    let box2 = band((rx - 0.12 * ry - 0.74) * 5.6);
    let box3 = band((ry - 0.72 + 0.2 * rx) * 7.);
    let dark = band((ry + 0.12 + 0.4 * rx) * 4.7) * 0.48 + band((rx + 0.78) * 6.) * 0.30;
    let spec = box1 * 0.88 + box2 * 0.74 + box3 * 0.6;
    let white = V(255., 253., 250.);
    let color = match m {
        Diamond => {
            let flicker = (rx * 7.2 + ry * 3.7 + rz * 5.1).sin().abs();
            V(144., 182., 221.) * (0.37 + 0.4 * key + 0.21 * z)
                + white * (0.54 * flicker.powi(3) + 0.6 * spec + rim * 0.34)
        }
        Pearl => {
            V(233., 222., 213.) * (0.65 + key * 0.44) + white * (0.3 * key.powi(22) + 0.16 * rim)
        }
        _ => {
            let base = match m {
                Silver => V(196., 211., 232.),
                Rose => V(251., 156., 124.),
                Onyx => V(55., 62., 74.),
                Ruby => V(217., 30., 64.),
                Green => V(25., 173., 126.),
                Blue => V(20., 95., 201.),
                _ => V(248., 183., 78.),
            };
            let metal = matches!(m, Gold | Rose | Silver);
            let strength = if metal { 1. } else { 0.7 };
            let bounce = (ry * 0.5 + 0.5) * 0.15;
            base * (diffuse + bounce + 0.26 * spec - dark * strength).max(0.18)
                + white * ((0.55 * spec.powi(2) + 0.30 * rim) * strength + 0.025)
        }
    };
    color * (1. - ao * 0.66)
}

// Depth discontinuities and cavities provide contact shadows. Sampling a
// fixed spiral keeps the result deterministic, including on small icons.
pub fn resolve(frame: &[Hit], width: usize, side: usize) -> Vec<u8> {
    let ss = width / side;
    let taps: [(i32, i32); 16] = std::array::from_fn(|i| {
        let angle = i as f32 * 2.399963;
        let r = 1. + (width as f32 * 0.037) * (i as f32 / 15.).powf(1.35);
        (
            (angle.cos() * r).round() as i32,
            (angle.sin() * r).round() as i32,
        )
    });
    let mut out = vec![0u8; side * side * 4];
    let count = (ss * ss) as f32;
    for y in 0..side {
        for x in 0..side {
            let mut rgb = V::default();
            let mut alpha = 0;
            for sy in y * ss..(y + 1) * ss {
                for sx in x * ss..(x + 1) * ss {
                    let hit = frame[sy * width + sx];
                    if !hit.z.is_finite() {
                        continue;
                    }
                    let mut n = hit.normal.unit();
                    if n.2 < 0. {
                        n = n * (-1.)
                    }
                    let mut occlusion = 0.;
                    for &(dx, dy) in &taps {
                        let (i, j) = ((sx as i32 + dx) as usize, (sy as i32 + dy) as usize);
                        if i >= width || j >= width {
                            continue;
                        }
                        let dz = frame[j * width + i].z - hit.z;
                        if !dz.is_finite() {
                            continue;
                        }
                        let ray = V(dx as f32, dy as f32, dz);
                        let r2 = ray.dot(ray);
                        occlusion += (n.dot(ray) / (r2 + 0.01).sqrt() - 0.075).max(0.)
                            / (1. + r2 * 150. / (width * width) as f32);
                    }
                    let V(r, g, b) = light(n, hit.material, (occlusion * 0.165).min(0.88));
                    rgb = rgb + V(r.min(255.), g.min(255.), b.min(255.));
                    alpha += 1;
                }
            }
            // Premultiplied BGRA for Windows and Format32bppPArgb.
            let index = (y * side + x) * 4;
            let V(r, g, b) = rgb * (1. / count);
            out[index..index + 4].copy_from_slice(&[
                b.round() as u8,
                g.round() as u8,
                r.round() as u8,
                (alpha as f32 * 255. / count).round() as u8,
            ]);
        }
    }
    out
}
