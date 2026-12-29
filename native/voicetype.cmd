@echo off
rem Builds VoiceType's speech library (Rust) as native\voicetype.lib, which the app's project links into the exe when it is there.
rem Needs Rust for the MSVC toolchain (GitHub's Windows machines have it). The C runtime is linked in, as .NET does.
setlocal
cd /d "%~dp0voicetype"
rustup target add x86_64-pc-windows-msvc || exit /b 1
set RUSTFLAGS=-C target-feature=+crt-static --cfg windows_raw_dylib
cargo rustc --release --locked --lib --target x86_64-pc-windows-msvc --crate-type staticlib -- --print native-static-libs || exit /b 1
copy /y target\x86_64-pc-windows-msvc\release\voicetype.lib ..\voicetype.lib >nul
