use super::*;
use windows::Win32::{Graphics::Gdi::DeleteObject, UI::Shell::SHCreateMemStream};

#[test]
fn factory_handles_stream_reinitialization_and_bitmap_lifetime() {
    unsafe {
        assert_eq!(DllCanUnloadNow(), S_OK);
        let mut raw = ptr::null_mut();
        assert_eq!(
            DllGetClassObject(&GUID::zeroed(), &IClassFactory::IID, &mut raw),
            CLASS_E_CLASSNOTAVAILABLE
        );
        assert!(raw.is_null());
        DllGetClassObject(&ID, &IClassFactory::IID, &mut raw)
            .ok()
            .unwrap();
        let factory = IClassFactory::from_raw(raw);
        assert_eq!(DllCanUnloadNow(), S_FALSE);
        let instance: IThumbnailProvider = factory.CreateInstance(None).unwrap();
        drop(factory);
        assert_eq!(DllCanUnloadNow(), S_FALSE);
        let mut bitmap = HBITMAP::default();
        let mut alpha = WTSAT_UNKNOWN;
        assert!(instance.GetThumbnail(96, &mut bitmap, &mut alpha).is_err());
        assert!(bitmap.is_invalid());
        let stream = SHCreateMemStream(Some(&crate::support::sample())).unwrap();
        let init: IInitializeWithStream = instance.cast().unwrap();
        init.Initialize(&stream, 0).unwrap();
        assert_eq!(
            init.Initialize(&stream, 0).unwrap_err().code(),
            ERROR_ALREADY_INITIALIZED.to_hresult()
        );
        drop(init);
        drop(stream);
        for size in [32, 96, 256] {
            instance
                .GetThumbnail(size, &mut bitmap, &mut alpha)
                .unwrap();
            assert!(!bitmap.is_invalid());
            assert_eq!(alpha, WTSAT_ARGB);
            assert!(DeleteObject(bitmap.into()).as_bool());
        }
        drop(instance);
        assert_eq!(DllCanUnloadNow(), S_OK);
    }
}

#[test]
fn unknown_size_and_short_reads_do_not_drop_model_bytes() {
    let sample = crate::support::sample();
    for hint in [None, Some(0), Some(u64::MAX), Some(8), Some(100_000)] {
        let mut rest = sample.as_slice();
        let actual = read_bounded(hint, |buffer| {
            let n = rest.len().min(7);
            buffer[..n].copy_from_slice(&rest[..n]);
            rest = &rest[n..];
            Ok((n, n < 7))
        })
        .unwrap();
        assert_eq!(actual, sample);
    }
}

#[test]
fn invalid_streams_cannot_bypass_limits() {
    assert!(read_bounded(Some(MAX_BYTES as u64 + 1), |_| unreachable!()).is_err());
    assert!(read_bounded(None, |b| Ok((b.len() + 1, false))).is_err());
    assert!(read_bounded(None, |_| Ok((0, false))).is_err());
    assert!(read_bounded(None, |_| Ok((17, true))).is_err());
    assert_eq!(
        read_bounded(None, |_| Err(E_FAIL.into()))
            .unwrap_err()
            .code(),
        E_FAIL
    );
    let mut count = 0;
    let error = read_bounded(Some(32), |b| {
        if count == 0 {
            b[..16].copy_from_slice(crate::support::MAGIC);
        }
        count += b.len();
        Ok((b.len(), false))
    });
    assert_eq!(count, MAX_BYTES + 1);
    assert_eq!(error.unwrap_err().code(), E_INVALIDARG);
}

#[test]
fn preview_reports_distinct_file_errors() {
    assert_eq!(render(&[0; 17], 32).unwrap_err(), PreviewError::Unsupported);
    assert_eq!(render(&[], MAX_SIDE + 1).unwrap_err(), PreviewError::Limit);
    assert_eq!(failure(PreviewError::Invalid), HRESULT::from_win32(13));
    assert_eq!(failure(PreviewError::Empty), HRESULT::from_win32(232));
}
