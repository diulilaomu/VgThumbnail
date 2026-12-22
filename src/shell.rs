//! Stream-only thumbnail handler. Explorer controls isolation and caching.
use crate::{MAX_BYTES, MAX_SIDE, PreviewError, render};
use std::{
    ffi::c_void,
    panic::{AssertUnwindSafe, catch_unwind},
    ptr,
    sync::{
        OnceLock,
        atomic::{AtomicUsize, Ordering},
    },
};
use windows::{
    Win32::{
        Foundation::{
            CLASS_E_CLASSNOTAVAILABLE, CLASS_E_NOAGGREGATION, E_FAIL, E_INVALIDARG, E_POINTER,
            ERROR_ALREADY_INITIALIZED, S_FALSE, S_OK,
        },
        Graphics::Gdi::{BITMAPINFO, BITMAPINFOHEADER, CreateDIBSection, DIB_RGB_COLORS, HBITMAP},
        System::Com::{
            IClassFactory, IClassFactory_Impl, IStream, STATFLAG_NONAME, STATSTG, STREAM_SEEK_SET,
        },
        UI::Shell::{
            IThumbnailProvider, IThumbnailProvider_Impl,
            PropertiesSystem::{IInitializeWithStream, IInitializeWithStream_Impl},
            WTS_ALPHATYPE, WTSAT_ARGB, WTSAT_UNKNOWN,
        },
    },
    core::{BOOL, GUID, HRESULT, IUnknown, Interface, Ref, Result, implement},
};
const ID: GUID = GUID::from_u128(0x68c3f661_0d2f_4713_9bac_d5b3972a1d81);
static OBJECTS: AtomicUsize = AtomicUsize::new(0);
static LOCKS: AtomicUsize = AtomicUsize::new(0);

struct Lifetime;
impl Lifetime {
    fn new() -> Self {
        OBJECTS.fetch_add(1, Ordering::SeqCst);
        Self
    }
}
impl Drop for Lifetime {
    fn drop(&mut self) {
        OBJECTS.fetch_sub(1, Ordering::SeqCst);
    }
}
fn guard(f: impl FnOnce() -> Result<()>) -> Result<()> {
    catch_unwind(AssertUnwindSafe(f)).unwrap_or_else(|_| Err(E_FAIL.into()))
}

#[implement(IClassFactory)]
struct Factory {
    _alive: Lifetime,
}
impl IClassFactory_Impl for Factory_Impl {
    fn CreateInstance(
        &self,
        outer: Ref<IUnknown>,
        iid: *const GUID,
        out: *mut *mut c_void,
    ) -> Result<()> {
        guard(|| {
            if out.is_null() || iid.is_null() {
                return Err(E_POINTER.into());
            }
            unsafe { *out = ptr::null_mut() }
            if !outer.is_null() {
                return Err(CLASS_E_NOAGGREGATION.into());
            }
            let obj: IThumbnailProvider = Provider {
                bytes: OnceLock::new(),
                _alive: Lifetime::new(),
            }
            .into();
            unsafe { obj.query(iid, out).ok() }
        })
    }
    fn LockServer(&self, lock: BOOL) -> Result<()> {
        if lock.as_bool() {
            LOCKS.fetch_add(1, Ordering::SeqCst);
        } else {
            LOCKS
                .fetch_update(Ordering::SeqCst, Ordering::SeqCst, |n| n.checked_sub(1))
                .map_err(|_| E_FAIL)?;
        }
        Ok(())
    }
}

#[implement(IInitializeWithStream, IThumbnailProvider)]
struct Provider {
    bytes: OnceLock<Vec<u8>>,
    _alive: Lifetime,
}
// Stat and Seek are optional for some Shell namespace streams. Bound the
// actual bytes read even when size reporting is missing or inaccurate.
fn read_bounded(
    hint: Option<u64>,
    mut read: impl FnMut(&mut [u8]) -> Result<(usize, bool)>,
) -> Result<Vec<u8>> {
    if hint.is_some_and(|v| v > MAX_BYTES as u64 && v != u64::MAX) {
        return Err(E_INVALIDARG.into());
    }
    let mut bytes = Vec::new();
    let mut chunk = vec![0u8; 64 * 1024];
    let initial = hint.unwrap_or(0).min(1024 * 1024) as usize;
    bytes.try_reserve_exact(initial).map_err(|_| E_FAIL)?;
    loop {
        let len = (MAX_BYTES - bytes.len() + 1).min(chunk.len());
        let (n, end) = read(&mut chunk[..len])?;
        if n > len || n > MAX_BYTES - bytes.len() {
            return Err(E_INVALIDARG.into());
        }
        if bytes.capacity() - bytes.len() < n {
            let target = (2 * bytes.capacity()).max(bytes.len() + n).min(MAX_BYTES);
            bytes
                .try_reserve_exact(target - bytes.len())
                .map_err(|_| E_FAIL)?;
        }
        bytes.extend_from_slice(&chunk[..n]);
        if bytes.len() >= 16 && !bytes.starts_with(b"SILKIDEASIGN0100") {
            return Err(E_INVALIDARG.into());
        }
        if end || n == 0 {
            break;
        }
    }
    if bytes.len() < 17 {
        return Err(E_INVALIDARG.into());
    }
    Ok(bytes)
}
fn read_stream(stream: &IStream) -> Result<Vec<u8>> {
    let mut stat = STATSTG::default();
    let hint = unsafe { stream.Stat(&mut stat, STATFLAG_NONAME) }
        .ok()
        .map(|_| stat.cbSize);
    let _ = unsafe { stream.Seek(0, STREAM_SEEK_SET, None) };
    read_bounded(hint, |chunk| {
        let mut actual = 0;
        let status = unsafe {
            stream.Read(
                chunk.as_mut_ptr().cast(),
                chunk.len() as u32,
                Some(&mut actual),
            )
        };
        status.ok()?;
        Ok((actual as usize, status == S_FALSE))
    })
}

// Return useful diagnostics to the manager without exposing model data.
fn failure(reason: PreviewError) -> HRESULT {
    match reason {
        PreviewError::Unsupported => HRESULT::from_win32(50), // ERROR_NOT_SUPPORTED
        PreviewError::Invalid => HRESULT::from_win32(13),     // ERROR_INVALID_DATA
        PreviewError::Empty => HRESULT::from_win32(232),      // ERROR_NO_DATA
        PreviewError::Limit => HRESULT::from_win32(1816),     // ERROR_NOT_ENOUGH_QUOTA
    }
}
impl IInitializeWithStream_Impl for Provider_Impl {
    fn Initialize(&self, stream: Ref<IStream>, _: u32) -> Result<()> {
        guard(|| {
            let already = ERROR_ALREADY_INITIALIZED.to_hresult();
            if self.bytes.get().is_some() {
                return Err(already.into());
            }
            self.bytes
                .set(read_stream(stream.ok()?)?)
                .map_err(|_| already.into())
        })
    }
}
impl IThumbnailProvider_Impl for Provider_Impl {
    fn GetThumbnail(&self, cx: u32, bitmap: *mut HBITMAP, alpha: *mut WTS_ALPHATYPE) -> Result<()> {
        guard(|| {
            if bitmap.is_null() || alpha.is_null() {
                return Err(E_POINTER.into());
            }
            unsafe {
                *bitmap = HBITMAP::default();
                *alpha = WTSAT_UNKNOWN;
            }
            let size = (cx as usize).min(MAX_SIDE);
            let pixels = render(self.bytes.get().ok_or(E_FAIL)?, size).map_err(failure)?;
            let info = BITMAPINFO {
                bmiHeader: BITMAPINFOHEADER {
                    biSize: size_of::<BITMAPINFOHEADER>() as u32,
                    biWidth: size as i32,
                    biHeight: -(size as i32),
                    biPlanes: 1,
                    biBitCount: 32,
                    biSizeImage: pixels.len() as u32,
                    ..Default::default()
                },
                ..Default::default()
            };
            let mut bits = ptr::null_mut();
            // BI_RGB top-down DIB. Ownership of the returned HBITMAP passes to the caller.
            unsafe {
                let handle = CreateDIBSection(None, &info, DIB_RGB_COLORS, &mut bits, None, 0)?;
                ptr::copy_nonoverlapping(pixels.as_ptr(), bits.cast(), pixels.len());
                *bitmap = handle;
                *alpha = WTSAT_ARGB;
            }
            Ok(())
        })
    }
}

#[unsafe(no_mangle)]
unsafe extern "system" fn DllGetClassObject(
    clsid: *const GUID,
    iid: *const GUID,
    out: *mut *mut c_void,
) -> HRESULT {
    guard(|| {
        if clsid.is_null() || iid.is_null() || out.is_null() {
            return Err(E_POINTER.into());
        }
        unsafe {
            *out = ptr::null_mut();
            if *clsid != ID {
                return Err(CLASS_E_CLASSNOTAVAILABLE.into());
            }
            let obj: IClassFactory = Factory {
                _alive: Lifetime::new(),
            }
            .into();
            obj.query(iid, out).ok()
        }
    })
    .into()
}

#[unsafe(no_mangle)]
extern "system" fn DllCanUnloadNow() -> HRESULT {
    if OBJECTS.load(Ordering::SeqCst) == 0 && LOCKS.load(Ordering::SeqCst) == 0 {
        S_OK
    } else {
        S_FALSE
    }
}

// The local preview window uses the same code without registering a COM class.
// Input and output must point to disjoint buffers of the indicated lengths.
#[unsafe(no_mangle)]
unsafe extern "system" fn VgPreview(
    data: *const u8,
    len: usize,
    side: u32,
    out: *mut u8,
    capacity: usize,
) -> HRESULT {
    guard(|| {
        let side = side as usize;
        if data.is_null()
            || out.is_null()
            || len > MAX_BYTES
            || side > MAX_SIDE
            || capacity != side * side * 4
        {
            return Err(E_INVALIDARG.into());
        }
        unsafe {
            let image = render(std::slice::from_raw_parts(data, len), side).map_err(failure)?;
            ptr::copy_nonoverlapping(image.as_ptr(), out, image.len());
        }
        Ok(())
    })
    .into()
}

#[cfg(test)]
#[path = "../tests/unit/com.rs"]
mod tests;
