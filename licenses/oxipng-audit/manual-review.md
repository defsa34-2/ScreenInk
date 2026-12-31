# Preliminary manual license inventory — Oxipng 10.2.1

Reviewed 2026-12-31. This is review evidence, not release authorization.

Scope: the pinned upstream Cargo.lock includes 76 entries. The following conservative closure includes 55 entries (Oxipng itself and 54 potential dependencies); optional `image` and dev-only `serde_json` branches are excluded based on the upstream v10.2.1 manifest. Platform-specific/build dependencies can still be present. Actual target-specific Cargo metadata and the exact compiled dependency set remain unverified.

51 entries have version-matched upstream Cargo.toml metadata; 1 has version-matched crates.io registry metadata and 3 rely on secondary lockfile metadata pending direct archive validation. All observed expressions have a permissive option, but that does not mean their copyright/notice requirements are fulfilled. This inventory is not a substitute for collecting the original license texts and checking their applicability.

| Package | Version | Declared license | Evidence |
|---|---|---|---|
| aho-corasick | 1.1.4 | Unlicense OR MIT | [upstream manifest](https://github.com/BurntSushi/aho-corasick/blob/1.1.4/Cargo.toml) |
| anstream | 1.0.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/anstream-v1.0.0/crates/anstream/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/anstream-v1.0.0/Cargo.toml)) |
| anstyle | 1.0.14 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/v1.0.14/crates/anstyle/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/v1.0.14/Cargo.toml)) |
| anstyle-parse | 1.0.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/anstyle-parse-v1.0.0/crates/anstyle-parse/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/anstyle-parse-v1.0.0/Cargo.toml)) |
| anstyle-query | 1.1.5 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/anstyle-query-v1.1.5/crates/anstyle-query/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/anstyle-query-v1.1.5/Cargo.toml)) |
| anstyle-wincon | 3.0.11 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/anstyle-wincon-v3.0.11/crates/anstyle-wincon/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/anstyle-wincon-v3.0.11/Cargo.toml)) |
| bitflags | 2.11.1 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/bitflags/bitflags/blob/2.11.1/Cargo.toml) |
| bumpalo | 3.20.2 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/fitzgen/bumpalo/blob/v3.20.2/Cargo.toml) |
| bytemuck | 1.25.0 | Zlib OR Apache-2.0 OR MIT | [upstream manifest](https://github.com/Lokathor/bytemuck/blob/v1.25.0/Cargo.toml) |
| cc | 1.2.60 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/cc-rs/blob/cc-v1.2.60/Cargo.toml) |
| cfg-if | 1.0.4 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/cfg-if/blob/v1.0.4/Cargo.toml) |
| clap | 4.6.6 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/clap-rs/clap/blob/v4.6.6/Cargo.toml) |
| clap_builder | 4.6.6 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/clap-rs/clap/blob/v4.6.6/clap_builder/Cargo.toml) ([workspace license](https://github.com/clap-rs/clap/blob/v4.6.6/Cargo.toml)) |
| clap_lex | 1.1.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/clap-rs/clap/blob/clap_lex-v1.1.0/clap_lex/Cargo.toml) ([workspace license](https://github.com/clap-rs/clap/blob/clap_lex-v1.1.0/Cargo.toml)) |
| colorchoice | 1.0.5 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/anstyle/blob/colorchoice-v1.0.5/crates/colorchoice/Cargo.toml) ([workspace license](https://github.com/rust-cli/anstyle/blob/colorchoice-v1.0.5/Cargo.toml)) |
| crc32fast | 1.5.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/srijs/rust-crc32fast/blob/v1.5.0/Cargo.toml) |
| crossbeam-deque | 0.8.6 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/crossbeam-rs/crossbeam/blob/crossbeam-deque-0.8.6/crossbeam-deque/Cargo.toml) |
| crossbeam-epoch | 0.9.18 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/crossbeam-rs/crossbeam/blob/crossbeam-epoch-0.9.18/crossbeam-epoch/Cargo.toml) |
| crossbeam-utils | 0.8.21 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/crossbeam-rs/crossbeam/blob/crossbeam-utils-0.8.21/crossbeam-utils/Cargo.toml) |
| either | 1.15.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rayon-rs/either/blob/1.15.0/Cargo.toml) |
| env_filter | 2.0.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/env_logger/blob/env_filter-v2.0.0/crates/env_filter/Cargo.toml) ([workspace license](https://github.com/rust-cli/env_logger/blob/env_filter-v2.0.0/Cargo.toml)) |
| env_logger | 0.11.11 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-cli/env_logger/blob/v0.11.11/Cargo.toml) |
| equivalent | 1.0.2 | Apache-2.0 OR MIT | [upstream manifest](https://github.com/indexmap-rs/equivalent/blob/v1.0.2/Cargo.toml) |
| errno | 0.3.14 | MIT OR Apache-2.0 | [Google project lock metadata, checksum matches; upstream exact archive notice pending](https://chromium.googlesource.com/external/github.com/google/crubit/%2B/refs/heads/upstream/main/Cargo.Bazel.lock) |
| find-msvc-tools | 0.1.9 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/cc-rs/blob/find-msvc-tools-v0.1.9/find-msvc-tools/Cargo.toml) |
| glob | 0.3.4 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/glob/blob/v0.3.4/Cargo.toml) |
| hashbrown | 0.17.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/hashbrown/blob/v0.17.0/Cargo.toml) |
| indexmap | 2.14.0 | Apache-2.0 OR MIT | [upstream manifest](https://github.com/indexmap-rs/indexmap/blob/2.14.0/Cargo.toml) |
| is_terminal_polyfill | 1.70.2 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/polyfill-rs/is_terminal_polyfill/blob/v1.70.2/Cargo.toml) |
| libc | 0.2.185 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/libc/blob/0.2.185/Cargo.toml) |
| libdeflate-sys | 1.26.0 | Apache-2.0 | [upstream manifest](https://github.com/libdeflater/libdeflater/blob/1.26.0/libdeflate-sys/Cargo.toml) |
| libdeflater | 1.26.0 | Apache-2.0 | [upstream manifest](https://github.com/libdeflater/libdeflater/blob/1.26.0/Cargo.toml) |
| linux-raw-sys | 0.12.1 | Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT | [upstream manifest](https://github.com/sunfishcode/linux-raw-sys/blob/v0.12.1/Cargo.toml) |
| log | 0.4.34 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/log/blob/0.4.34/Cargo.toml) |
| memchr | 2.8.0 | Unlicense OR MIT | [upstream manifest](https://github.com/BurntSushi/memchr/blob/2.8.0/Cargo.toml) |
| once_cell_polyfill | 1.70.2 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/polyfill-rs/once_cell_polyfill/blob/v1.70.2/Cargo.toml) |
| oxipng | 10.2.1 | MIT | [upstream manifest](https://github.com/oxipng/oxipng/blob/v10.2.1/Cargo.toml) |
| parse-size | 1.1.0 | MIT | [upstream manifest](https://github.com/kennytm/parse-size/blob/v1.1.0/Cargo.toml) |
| pkg-config | 0.3.33 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/pkg-config-rs/blob/0.3.33/Cargo.toml) |
| rayon | 1.12.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rayon-rs/rayon/blob/v1.12.0/Cargo.toml) |
| rayon-core | 1.13.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rayon-rs/rayon/blob/rayon-core-v1.13.0/rayon-core/Cargo.toml) ([workspace license](https://github.com/rayon-rs/rayon/blob/rayon-core-v1.13.0/Cargo.toml)) |
| regex | 1.12.4 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/regex/blob/1.12.4/Cargo.toml) |
| regex-automata | 0.4.14 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/regex/blob/regex-automata-0.4.14/regex-automata/Cargo.toml) |
| regex-syntax | 0.8.11 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/rust-lang/regex/blob/regex-syntax-0.8.11/regex-syntax/Cargo.toml) |
| rgb | 0.8.53 | MIT | [upstream manifest](https://github.com/kornelski/rust-rgb/blob/v0.8.53/Cargo.toml) |
| rustc-hash | 2.1.3 | Apache-2.0 OR MIT | [upstream manifest](https://github.com/rust-lang/rustc-hash/blob/v2.1.3/Cargo.toml) |
| rustix | 1.1.4 | Apache-2.0 WITH LLVM-exception OR Apache-2.0 OR MIT | [upstream manifest](https://github.com/bytecodealliance/rustix/blob/v1.1.4/Cargo.toml) |
| shlex | 1.3.0 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/comex/rust-shlex/blob/1.3.0/Cargo.toml) |
| simd-adler32 | 0.3.9 | MIT | [upstream manifest](https://github.com/mcountryman/simd-adler32/blob/v0.3.9/Cargo.toml) |
| strsim | 0.11.1 | MIT | [upstream manifest](https://github.com/rapidfuzz/strsim-rs/blob/v0.11.1/Cargo.toml) |
| terminal_size | 0.4.4 | MIT OR Apache-2.0 | [upstream manifest](https://github.com/eminence/terminal-size/blob/v0.4.4/Cargo.toml) |
| utf8parse | 0.2.2 | Apache-2.0 OR MIT | [crates.io exact v0.2.2 registry metadata; archive notice pending](https://crates.io/crates/utf8parse) |
| windows-link | 0.2.1 | MIT OR Apache-2.0 | [secondary package metadata; upstream exact archive notice pending](https://chromium.googlesource.com/external/github.com/google-ai-edge/LiteRT-LM/%2B/refs/heads/upstream/main/cargo-bazel-lock.json) |
| windows-sys | 0.61.2 | MIT OR Apache-2.0 | [Google project lock metadata, checksum matches; upstream exact archive notice pending](https://chromium.googlesource.com/external/github.com/google/crubit/%2B/e0e8154048d989b3f6a2a72e25a3596011a8eec5/Cargo.Bazel.lock) |
| zopfli | 0.8.3 | Apache-2.0 | [upstream manifest](https://github.com/zopfli-rs/zopfli/blob/v0.8.3/Cargo.toml) |

## Embedded native code and runtime

- The [libdeflate-sys 1.26.0 build script](https://github.com/libdeflater/libdeflater/blob/1.26.0/libdeflate-sys/build.rs) compiles bundled native C sources by default. Its libdeflate submodule is commit [92e6a0db9fa848d742f9eb286c92afc60f2c3dda](https://github.com/ebiggers/libdeflate/tree/92e6a0db9fa848d742f9eb286c92afc60f2c3dda), matching v1.26. Its [COPYING](https://github.com/ebiggers/libdeflate/blob/v1.26/COPYING) is MIT and includes Eric Biggers and Google LLC copyright notices; this is separate from the Rust wrapper's Apache-2.0 license.
- The [upstream build](https://github.com/oxipng/oxipng/blob/v10.2.1/.github/workflows/oxipng.yml) uses nightly Rust and `-Zbuild-std`. Rust standard library source generally offers MIT / Apache-2.0, with exceptions and third-party notices documented in the [Rust COPYRIGHT file](https://github.com/rust-lang/rust/blob/main/COPYRIGHT). The precise historical compiler build could not be established: the upstream job-log request returned HTTP 410. The existing distributed binary was extracted from ScreenInk v1.7.0 and its visible strings did not identify the exact Rust compiler commit (SHA-256 of the extracted EXE: `075b9cc3e2617f3cb05eada48b96848d2ad59c7e7a59ecbeadf3336fe52293f4`).

## Remaining before redistribution

- Confirm actual dependency closure for i686-pc-windows-msvc with locked Cargo metadata and obtain original crate notice files.
- Verify license selections and any per-file or embedded native notices.
- Identify exact compiler/runtime provenance and applicable notices, or build and audit a reproducibly pinned replacement binary.
- Until this review is complete, do not repackage Oxipng for public redistribution. Users can independently obtain it from its official release.
