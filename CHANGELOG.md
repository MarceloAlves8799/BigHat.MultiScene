# Changelog

All notable changes to this package are documented in this file. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses [Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-11-03

### Added

- `MultiSceneManager` static API: `LoadAsync`, `CurrentGroup`, `IsLoading`, `Progress`, `BootstrapScene`, `Transition`, `UnloadUnusedAssets`, `LoadingPriority`.
- Completion events: `GroupLoadStarted`, `SceneUnloaded`, `SceneLoaded`, `GroupLoaded`.
- `SceneGroup` assets with an active scene, and `SceneGroup.Create` for runtime groups.
- `SceneReference`, a serializable scene reference kept in sync by the Editor.
- `ISceneTransition` hook for loading screens and fades.
- `SceneBootstrap` component that loads the initial group.
- Editor Play Mode that always starts from the Bootstrap scene and reopens the scenes that were open, with a per-user toggle.
- Scene group Inspector with active scene selection, Open Scenes, Add Scenes To Build Settings and Load Group.
- Automatic scene path repair when scenes are moved and before builds.
- Play Mode tests.
- Basic Setup sample.
- Documentation in English and Brazilian Portuguese, including benchmarks.
