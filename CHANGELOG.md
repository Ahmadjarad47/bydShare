# Changelog

All notable changes to this project are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/) (0.x: the protocol and settings may change).

## [Unreleased]

### Added

- **New logo, splash screens and UI** across the phone app, the screen app and the web receiver (raad-ui design system, IBM Plex Sans Arabic bundled for the apps, vector line icons, light/dark themes).
- Automated guard (ResourceKeyGuardTests) that fails on unknown resource keys and on literal-key Resources indexers in both MAUI apps; all code lookups go through AppResources.
- Readiness rows now show a green check-in-circle / amber warning badge; the settings expander has a labelled, circled chevron.
- Connection card labels each address by interface (phone hotspot for the car / Wi-Fi network) and hides cellular, loopback and VPN interfaces.
- Readiness rows for battery-optimisation exemption (all devices) and keep-alive guidance for Xiaomi / Redmi / POCO (autostart page, recents lock).
- **Resolution setting** (Auto / 720p / 1080p / Native) on both receivers; the initial bitrate scales with the picture size.

### Fixed / changed (real-device feedback and audit)

- Android 14+: the capture prompt now asks for the entire screen by default; captured-content resize is handled like a rotation.
- Web: IBM Plex Sans Arabic (OFL) is bundled, so no Google Fonts request is made; clearer "waiting for the phone's approval" status.
- A failing touch / key / text / launch command no longer ends the streaming session; the gesture injector recovers from dispatch errors.
- Screen app: boot receiver no longer exported, full-screen-intent fallback notification where background starts are blocked, Android 16 large-screen orientation opt-out, hotspot network binding, no activity-bound services.
- Phone app: edge-to-edge safe areas, "restricted settings" guidance for the accessibility service, non-blocking service shutdown, Quick Settings tile updates on the main thread.

## [0.1.0] - 2026-12-08

First public, **early release**. Built and covered by automated tests (59 protocol, 280 core, 266 web); **not yet validated on real phones or car screens**.

### Added

- **Screen mirroring** from an Android phone (Android 10+) to an Android screen (Android 7+): `MediaProjection` + hardware `MediaCodec` encoder (H.264 / HEVC) and hardware decoder, over the phone's hotspot (TCP 27183, protocol v2).
- **Touch control** through an accessibility service (tap, long-press, drag, best-effort pinch), plus Back / Home / Recents, volume control and text input from the car screen.
- **Audio** streaming with `AudioPlaybackCapture` to a low-latency `AudioTrack` (PCM16 48 kHz stereo) with a jitter buffer.
- **Auto-connect:** gateway, NSD (`_bydshare._tcp`), last used address; endless reconnect with capped backoff; start at boot; "tap to start casting" heads-up notification and Quick Settings tile on the phone.
- **Adaptive bitrate** (AIMD, 2-20 Mbps) with Auto / High / Balanced / Saver presets, honouring the encoder's range.
- **Rotation handling** (debounced encoder restart with a new `Config`), display modes (Fit / Fill / Stretch), optional force-landscape overlay.
- **Quick-launch dock** (Google Maps, Waze, YouTube, Spotify, Phone), shown only for installed apps.
- **Web receiver** (Angular 22 + Angular Material 3, zoneless, signals): served by the phone over HTTP (27184) and HTTPS with an on-device self-signed certificate (27185); WebCodecs with an MSE fallback; dark mode; Arabic RTL; zero-configuration flow.
- **Reliability:** newest connection wins, handshake / idle timeouts, TCP keep-alive, dead-link detection on both receivers, key-frame gating and recovery, encoder configure fallbacks, safe abort/dispose handling.
- **Diagnostics:** stats overlay (resolution, codec, fps, Mbps, RTT, decode time, drops, audio buffer).
- Keep-awake wake lock with battery policy, automatic release of an idle projection, Android 13+ notification permission handling.
- Arabic and English user manuals, `build.ps1` (tests, web build, signed release APKs, `dist/`), CI workflow.

### Known limitations

- No real-device validation or benchmarks yet; latency figures are design goals.
- No pairing or encryption on the native TCP channel; HTTPS uses a self-signed certificate (see [SECURITY.md](SECURITY.md)).
- Navigation-guidance audio and DRM-protected apps cannot be captured (Android restrictions).
- Text input appends only (no delete or cursor movement).
- Android-specific code is not covered by automated tests.

[0.1.0]: https://github.com/Ahmadjarad47/bydShare/releases/tag/v0.1.0
