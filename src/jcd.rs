//! A read-only subset of the model container. Arrays borrow the input stream.
//! No material, texture, link or path in a document is ever opened.
use crate::math::{Matrix, V};

#[derive(Clone, Copy)]
pub struct Points<'a> {
    bytes: &'a [u8],
    stride: usize,
}
impl Points<'_> {
    pub fn len(self) -> usize {
        self.bytes.len() / self.stride
    }
    pub fn get(self, i: usize) -> V {
        let b = &self.bytes[i * self.stride..];
        V(float(b), float(&b[4..]), float(&b[8..]))
    }
    pub fn iter(self) -> impl Iterator<Item = V> {
        (0..self.len()).map(move |i| self.get(i))
    }
}
pub fn word(b: &[u8]) -> u32 {
    u32::from_le_bytes(b[..4].try_into().unwrap())
}
fn float(b: &[u8]) -> f32 {
    f32::from_bits(word(b))
}

pub struct Part<'a> {
    pub name: &'a [u8],
    pub shape: Shape<'a>,
    pub(crate) cluster: Option<usize>,
    has_clipboard: bool,
}
pub enum Shape<'a> {
    Line(Points<'a>, [u32; 4]),
    Sheet(Points<'a>, [u32; 13]),
    Mesh(Points<'a>, &'a [u8], &'a [u8]),
    Block(Matrix, [u32; 8], &'a [u8], Points<'a>),
    Gem(Matrix, u32),
    Group(u8, Vec<Part<'a>>),
    Empty,
}
struct Reader<'a> {
    rest: &'a [u8],
    remaining: usize,
    ghosts: crate::ghost::Filter<'a>,
}
impl<'a> Reader<'a> {
    fn take(&mut self, n: usize) -> Option<&'a [u8]> {
        let (head, tail) = self.rest.split_at_checked(n)?;
        self.rest = tail;
        Some(head)
    }
    fn byte(&mut self) -> Option<u8> {
        Some(self.take(1)?[0])
    }
    fn next(&mut self) -> Option<u32> {
        Some(word(self.take(4)?))
    }
    fn words<const N: usize>(&mut self) -> Option<[u32; N]> {
        let b = self.take(N * 4)?;
        Some(std::array::from_fn(|i| word(&b[i * 4..])))
    }
    fn array(&mut self, n: u32, stride: usize) -> Option<&'a [u8]> {
        self.take((n as usize).checked_mul(stride)?)
    }
    fn points(&mut self, n: u32, stride: usize) -> Option<Points<'a>> {
        let p = Points {
            bytes: self.array(n, stride)?,
            stride,
        };
        if !p.iter().all(V::valid) {
            return None;
        }
        Some(p)
    }
    fn part(&mut self, depth: usize, first_in_cut: bool, parent: Option<i16>) -> Option<Part<'a>> {
        if depth > 48 {
            return None;
        }
        self.remaining = self.remaining.checked_sub(1)?;
        let id = self.next()?;
        let packed = self.next()?;
        let mut layer = (packed >> 16) as i16;
        let mut state = packed as i16;
        if first_in_cut && state < 0 {
            // A saved difference base encodes -99 in the low word and
            // restores a zero layer when loaded, even on sign extension.
            state += 99;
            layer = 0;
        }
        self.take(64)?;
        let flags = self.next()?;
        let placement = self.words::<16>()?.map(f32::from_bits);
        let clipboard = state & 4 != 0;
        let mut has_clipboard = clipboard;
        let mut cluster = None;
        let len = self.next()?;
        let name = self.array(len, 1)?;
        let mut shape = match id {
            2..=4 => {
                let count = self.next()?;
                let points = self.points(count, 16)?;
                match id {
                    2 => {
                        let params = self.words()?;
                        self.take(2)?;
                        Shape::Line(points, params)
                    }
                    3 => {
                        let v = self.words::<13>()?;
                        self.take(2)?;
                        loop {
                            let pairs = self.next()?;
                            if (pairs as i32) < 0 {
                                break;
                            }
                            self.take(4)?;
                            self.array(pairs, 8)?;
                        }
                        // Some empty metadata carriers have no drawable grid.
                        if count == 0 || v[0] < 2 || v[1] < 2 {
                            Shape::Empty
                        } else if v[0].checked_mul(v[1])? != count {
                            return None;
                        } else {
                            if !clipboard {
                                cluster =
                                    self.ghosts.record(layer, points, [v[0], v[1]], &placement);
                            }
                            Shape::Sheet(points, v)
                        }
                    }
                    _ => {
                        let n = self.next()?;
                        let sizes = self.array(n, 4)?;
                        let total = sizes
                            .chunks_exact(4)
                            .try_fold(0u32, |sum, b| sum.checked_add(word(b)))?;
                        let indices = self.array(total, 4)?;
                        if indices.chunks_exact(4).any(|b| word(b) >= count) {
                            return None;
                        }
                        Shape::Mesh(points, sizes, indices)
                    }
                }
            }
            5 | 32 | 99 => {
                let m = self.words::<16>()?.map(f32::from_bits);
                if id != 32 && !m.iter().all(|v| v.abs() < 1e8) {
                    return None;
                }
                match id {
                    5 => {
                        let p = self.words::<8>()?;
                        let segments = self.array(p[0], 8)?;
                        let n = segments
                            .chunks_exact(8)
                            .try_fold(0u32, |sum, b| sum.checked_add(word(b)))?;
                        if p[3] > 2 || !float_ok(p[6]) || !float_ok(p[7]) {
                            return None;
                        }
                        Shape::Block(m, p, segments, self.points(n, 12)?)
                    }
                    32 => {
                        let mode = self.take(2)?[0];
                        let mut items = Vec::new();
                        loop {
                            match self.byte()? {
                                b':' => {
                                    let item = self.part(
                                        depth + 1,
                                        mode == 4 && items.is_empty(),
                                        Some(layer),
                                    )?;
                                    has_clipboard |= item.has_clipboard;
                                    items.push(item);
                                }
                                b'%' | 0xff => break,
                                _ => return None,
                            }
                        }
                        Shape::Group(mode, items)
                    }
                    _ => Shape::Gem(m, self.next()?),
                }
            }
            90 => {
                self.take(4)?;
                Shape::Empty
            }
            _ => return None,
        };
        // A negative layer belongs to the signed high word, not to the
        // visibility bits. Never remove a whole group holding clipboard state.
        let detached = !clipboard
            && match id {
                2 | 99 => layer < 0,
                3 => layer < 0 || parent.is_some_and(|l| l < 0 && l != -999),
                32 => depth == 0 && layer < 0 && !has_clipboard,
                _ => false,
            };
        // Keep empty group slots so hiding the base never promotes a cutter.
        if detached || !matches!(state, 0 | 1) || flags & 0x400 != 0 || name.starts_with(b"image_")
        {
            shape = Shape::Empty
        }
        Some(Part {
            name,
            shape,
            cluster,
            has_clipboard,
        })
    }
}
fn float_ok(bits: u32) -> bool {
    f32::from_bits(bits).abs() < 1e8
}

pub fn read(data: &[u8]) -> Option<Vec<Part<'_>>> {
    if data.len() > crate::MAX_BYTES {
        return None;
    }
    let mut r = Reader {
        rest: data.strip_prefix(b"SILKIDEASIGN0100")?,
        remaining: 120_000,
        ghosts: Default::default(),
    };
    let mut roots = vec![];
    loop {
        match r.byte()? {
            b':' | b'%' => roots.push(r.part(0, false, None)?),
            b'#' | 0xff if r.rest.is_empty() => {
                r.ghosts.finish(&mut roots);
                return Some(roots);
            }
            _ => return None,
        }
    }
}
