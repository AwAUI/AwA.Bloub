# Changelog

All notable changes to **AwA.Bloub** (`AwAUI.Bloub.Core` and `AwAUI.Bloub`) will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.3] - 2026-12-29

### Added
- The desktop playground and [browser playground](https://awaui.com/bloub) now share a responsive layout, material thumbnails, color controls, pause and replay, and all ten gestures. Choose Auto, Left or Right for Shake, Glance and Peek.
- `BloubBot.HandleRef` exposes the mounted player across parent updates. `ActionInfo.Direction` describes how each gesture chooses a side.

### Fixed
- **Matrix** uses the full eye contour and samples adjacent pixels for bezel lighting. Small previews render at their native pixel size.
- Paused poses stay still across repaints. Gestures triggered while paused or sleeping no longer play after the avatar resumes.
- Automatic gesture direction respects the current avatar bounds and ignores touch input and disabled pointer tracking. Late frames no longer advance a gesture twice.
- A failing custom gesture reports an error through `OnRenderStatus` and no longer stops other avatars on the same display clock.
- The NetWasm playground uses the browser platform's editing shortcuts, including Command+A on macOS.
- The playground's GitHub and X buttons open [AwAUI/AwA.Bloub](https://github.com/AwAUI/AwA.Bloub) and [@awauihub](https://x.com/awauihub).

## [0.1.2] - 2026-12-29

### Fixed
- Fixed a **Plush** rendering issue where fur strands from a previous frame could reappear after an avatar returned to its original scale.

### Performance
- **Plush** skips invisible strands and reuses fur buffers across small changes in size during breathing and speech. Single-threaded runtimes now scan the strands once per frame.
- **Matrix** and **Sticker** reuse a private distance grid during shape transitions, avoiding a 256 KiB allocation on each subsequent transition frame. Avatars still share the grid for each preset shape.
- **AwAUI.Bloub.Core** reduces temporary allocations when sampling eye outlines and projecting them onto the face. Previously sampled frames keep their own eye coordinates.
- **Plush** and **Matrix** use SIMD to calculate eye contours on supported hardware. Shape transitions also use SIMD for distance calculations, with a scalar fallback.

## [0.1.1] - 2026-12-28

### Fixed
- **HiDPI / Retina Sharpness**: Passed `DrawingSurfacePaintContext.Scale` (device pixel ratio) into `PlushMaterialRenderer`, `StickerMaterialRenderer`, and `MatrixMaterialRenderer`, scaling material render buffers to native physical pixels instead of CSS pixels.
- **Browser / NetWasm Clarity**: Removed the overly aggressive `0.85x / 192px` browser resolution cap and introduced DPR-aware per-material caps (`360px` browser / `480px` desktop for `Plush`; `448px` browser / `560px` desktop for `Sticker` and `Matrix`), eliminating blurry upscaling on Retina displays.
- **Plush Fur Mipmap Sharpness**: Switched `PlushMaterialRenderer` coat and relief mipmap level selection from `MathF.Round` to `MathF.Floor`, preserving full 512×512 coat fiber detail at mid-to-high display sizes.
- **NetWasm Playground Entry Path**: Fixed `samples/AwA.Bloub.Playground.NetWasm/wwwroot/main.mjs` to import `./browser/AwA.Bloub.Playground.NetWasm.mjs` matching the `NetWasm.Sdk` publish layout.

### Documentation
- Added comprehensive English (`README.md`) and Simplified Chinese (`README.zh-CN.md`) documentation, live NetWasm Playground links (`https://awaui.com/bloub`), and `CHANGELOG.md`.

## [0.1.0] - 2026-12-28

### Added
- **Headless Engine (`AwAUI.Bloub.Core`)**: Full pure-C# port of `meowsora/bloub` with `BloubEngine.Create`, `AvatarSampler`, `PlaybackEngine`, `VoiceEnvelope`, and `SpeechTracker`.
- **Built-in Catalog**: 14 SVG cubic Bézier shapes, 11 theme-aware light/dark colors, 9 expressions, 4 camera views with optical sizing, 6 continuous states (`Idle`, `Listen`, `Think`, `Work`, `Speak`, `Sleep`), and 10 one-shot gestures (`Nod`, `Shake`, `Tilt`, `Glance`, `Startle`, `Hop`, `Laugh`, `Wink`, `Peek`, `Stretch`).
- **AwAUI Component & Renderers (`AwAUI.Bloub`)**: `<BloubBot>` component with shared lockstep `BloubScheduler`, zero-DOM-rebuild `DrawingSurface` loop, pointer gaze tracking, and AOT/Trimmable pure-managed renderers for `Flat`, `Plush` (with interactive fur combing & pressing), holographic `Sticker`, LED `Matrix`, and custom materials.
- **Browser / NetWasm Support**: Browser-safe sequential fallback (`ShaderMath.ParallelFor`) for single-threaded WebAssembly runtimes and standalone `AwA.Bloub.Playground.NetWasm` sample.
- **NuGet Trusted Publishing**: Automated OIDC release workflow in `.github/workflows/publish.yml`.

[Unreleased]: https://github.com/AwAUI/AwA.Bloub/compare/v0.1.3...HEAD
[0.1.3]: https://github.com/AwAUI/AwA.Bloub/compare/v0.1.2...v0.1.3
[0.1.2]: https://github.com/AwAUI/AwA.Bloub/compare/v0.1.1...v0.1.2
[0.1.1]: https://github.com/AwAUI/AwA.Bloub/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/AwAUI/AwA.Bloub/releases/tag/v0.1.0
