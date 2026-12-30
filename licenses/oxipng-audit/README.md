# Oxipng 10.2.1 dependency review

Upstream source: https://github.com/oxipng/oxipng/tree/36f3ef8aac65ecf1761739ea2f2e530281f1312b

The pinned Cargo.lock here is the upstream lockfile at that tag. Upstream
Windows CI builds the default-feature binary for i686-pc-windows-msvc using
nightly Rust and -Zbuild-std. Its archived release ships its own MIT license
only; the exact historical compiler job log is no longer accessible (HTTP 410).

The separate audit workflow retrieves the pinned source, verifies its Cargo.lock
against this copy, and collects dependency notice files and metadata for review.
The generated inventory alone is not sufficient to declare binary compliance:
verify license choices, missing files, embedded notices, native dependencies and
the exact Rust runtime notices before enabling Oxipng redistribution.

Until reviewed, the development package contains ScreenInk alone, with
instructions for obtaining Oxipng and pngquant independently.
