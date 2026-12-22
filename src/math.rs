use std::ops::{Add, Mul, Sub};

#[derive(Clone, Copy, Default, Debug)]
pub struct V(pub f32, pub f32, pub f32);

impl Add for V {
    type Output = Self;
    fn add(self, b: Self) -> Self {
        V(self.0 + b.0, self.1 + b.1, self.2 + b.2)
    }
}
impl Sub for V {
    type Output = Self;
    fn sub(self, b: Self) -> Self {
        V(self.0 - b.0, self.1 - b.1, self.2 - b.2)
    }
}
impl Mul<f32> for V {
    type Output = Self;
    fn mul(self, s: f32) -> Self {
        V(self.0 * s, self.1 * s, self.2 * s)
    }
}
impl V {
    pub fn cross(self, b: V) -> V {
        V(
            self.1 * b.2 - self.2 * b.1,
            self.2 * b.0 - self.0 * b.2,
            self.0 * b.1 - self.1 * b.0,
        )
    }
    pub fn dot(self, b: V) -> f32 {
        self.0 * b.0 + self.1 * b.1 + self.2 * b.2
    }
    pub fn unit(self) -> V {
        let s = self.dot(self);
        if s.is_finite() && s > 1e-24 {
            self * (1. / s.sqrt())
        } else {
            V::default()
        }
    }
    // Parallel CAD view. Look from (1, -1, 0.8), keeping Z upright.
    pub fn view(self) -> V {
        let V(x, y, z) = self;
        V(
            (x + y) * std::f32::consts::FRAC_1_SQRT_2,
            (x - y - 2.5 * z) * 0.34815532,
            (x - y + 0.8 * z) * 0.6154575,
        )
    }
    pub fn valid(self) -> bool {
        self.0.abs() < 1e9 && self.1.abs() < 1e9 && self.2.abs() < 1e9
    }
}
pub type Matrix = [f32; 16];
pub fn place(m: &Matrix, V(x, y, z): V) -> V {
    let c = |i: usize| m[i] * x + m[4 + i] * y + m[8 + i] * z + m[12 + i];
    V(c(0), c(1), c(2))
}
