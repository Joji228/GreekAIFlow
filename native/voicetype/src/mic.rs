//! The default microphone as 16 kHz mono (Windows converts). Opening it takes 0.2-0.5 s, so it is opened ahead of
//! time but records only while the key is held.
use std::ptr::{null, null_mut};
use windows_sys::Win32::Foundation::{CloseHandle, HANDLE};
use windows_sys::Win32::Media::Audio::*;
use windows_sys::Win32::System::Threading::{CreateEventW, WaitForSingleObject};

const SAMPLES: usize = 480; // 30 ms
const BUFFERS: usize = 200; // 6 s of slack while a sentence is being decoded

/// The header Windows writes to, aligned and in this order, with its samples.
#[repr(C, align(16))]
struct Buf {
    head: WAVEHDR,
    pcm: [i16; SAMPLES],
}

pub struct Mic {
    h: HWAVEIN,
    event: HANDLE,
    bufs: Vec<Box<Buf>>,
    next: usize,
    id: u32,
}

impl Mic {
    pub fn open() -> Result<Mic, String> {
        unsafe {
            let event = CreateEventW(null(), 0, 0, null());
            let f = WAVEFORMATEX { wFormatTag: 1, nChannels: 1, nSamplesPerSec: 16000, nAvgBytesPerSec: 32000, nBlockAlign: 2, wBitsPerSample: 16, cbSize: 0 };
            let mut h: HWAVEIN = null_mut();
            let r = waveInOpen(&mut h, WAVE_MAPPER, &f, event as usize, 0, CALLBACK_EVENT);
            if r != 0 {
                CloseHandle(event);
                return Err(format!("waveInOpen {r}"));
            }
            let mut m = Mic { h, event, bufs: Vec::with_capacity(BUFFERS), next: 0, id: preferred() };
            for _ in 0..BUFFERS {
                let mut b: Box<Buf> = Box::new(Buf { head: std::mem::zeroed(), pcm: [0; SAMPLES] });
                b.head.lpData = b.pcm.as_mut_ptr() as *mut u8;
                b.head.dwBufferLength = (SAMPLES * 2) as u32;
                waveInPrepareHeader(h, &mut b.head, size_of::<WAVEHDR>() as u32);
                waveInAddBuffer(h, &mut b.head, size_of::<WAVEHDR>() as u32);
                m.bufs.push(b);
            }
            Ok(m)
        }
    }

    /// Whether this is still the microphone Windows prefers.
    pub fn current(&self) -> bool {
        self.id == preferred()
    }

    pub fn start(&mut self) -> Result<(), String> {
        match unsafe { waveInStart(self.h) } {
            0 => Ok(()),
            r => Err(format!("waveInStart {r}")),
        }
    }

    pub fn wait(&self, ms: u32) {
        unsafe { WaitForSingleObject(self.event, ms) };
    }

    pub fn read(&mut self, out: &mut Vec<f32>) {
        for _ in 0..BUFFERS {
            let b = &mut self.bufs[self.next];
            // the driver writes the flags from its own thread
            if unsafe { std::ptr::read_volatile(&raw const b.head.dwFlags as *const u32) } & WHDR_DONE == 0 {
                return;
            }
            let n = (b.head.dwBytesRecorded as usize / 2).min(SAMPLES);
            out.extend(b.pcm[..n].iter().map(|&s| s as f32 / 32768.0));
            b.head.dwBytesRecorded = 0;
            unsafe { waveInAddBuffer(self.h, &mut b.head, size_of::<WAVEHDR>() as u32) };
            self.next = (self.next + 1) % BUFFERS;
        }
    }

    /// Stops recording, gives what was still in the buffers and is ready for the next start.
    pub fn stop(&mut self, out: &mut Vec<f32>) {
        self.read(out);
        unsafe { waveInReset(self.h) };
        self.read(out);
    }
}

impl Drop for Mic {
    fn drop(&mut self) {
        unsafe {
            waveInReset(self.h);
            for b in &mut self.bufs {
                waveInUnprepareHeader(self.h, &mut b.head, size_of::<WAVEHDR>() as u32);
            }
            waveInClose(self.h);
            CloseHandle(self.event);
        }
    }
}

/// The number of the preferred recording device (u32::MAX: none).
fn preferred() -> u32 {
    const DRVM_MAPPER_PREFERRED_GET: u32 = 0x2000 + 21;
    let (mut id, mut flags) = (u32::MAX, 0u32);
    unsafe { waveInMessage(WAVE_MAPPER as usize as HWAVEIN, DRVM_MAPPER_PREFERRED_GET, &mut id as *mut u32 as usize, &mut flags as *mut u32 as usize) };
    id
}
