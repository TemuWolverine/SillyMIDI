# Changelog

## [2.1.0](https://github.com/TemuWolverine/SillyMIDI/compare/v2.0.1...v2.1.0) (2026-12-31)


### Features

* added Queue transfer/join dialog/action ([7c5b746](https://github.com/TemuWolverine/SillyMIDI/commit/7c5b746e67f178b51945e79003e501b98f9a3acc))
* **android:** Lots of Android improvements - switched to NativeAOT (big perf boost), identifying the device properly (no more localhost) ([1de8ef9](https://github.com/TemuWolverine/SillyMIDI/commit/1de8ef90606e70b1f4a6b9b6259d1e075705320b))


### Bug Fixes

* **android:** better scaling for lower res devices (phones) ([fd9eaaa](https://github.com/TemuWolverine/SillyMIDI/commit/fd9eaaa075054f5f5e90c90c814b527a4c7cb010))
* **android:** fixed orientations ([0585319](https://github.com/TemuWolverine/SillyMIDI/commit/0585319b475a52ecf4fa6eaba81a40d9fb617f23))
* **android:** harden AudioTrack teardown, foreground service starts, and MediaSession updates ([a835b7d](https://github.com/TemuWolverine/SillyMIDI/commit/a835b7da5cff9e7b9f8584762506201af818c2e0))
* **core:** guard PlaybackBarViewModel.LoadPlayersAsync against stale overwrites ([5d561e7](https://github.com/TemuWolverine/SillyMIDI/commit/5d561e73048f4f4d1034ad41971199345563f688))
* **linux:** enumerate OpenAL output devices without requiring an initialized player ([0ff220a](https://github.com/TemuWolverine/SillyMIDI/commit/0ff220ab5869fde5dce3269347564def76baf6ae))
* virtualize podcast episodes and harden platform teardown, locking, and discovery ([d0feadf](https://github.com/TemuWolverine/SillyMIDI/commit/d0feadfaa3444bd40a83ed61f4b577e79a621a21))


### Performance Improvements

* **core:** move Sendspin initialization and pairing token I/O off the UI thread ([f35552a](https://github.com/TemuWolverine/SillyMIDI/commit/f35552ae7075ade86c692f25b912d4de1f1f84cd))

## [2.0.1](https://github.com/TemuWolverine/SillyMIDI/compare/v2.0.0...v2.0.1) (2026-12-27)


### Bug Fixes

* trigger 2.0.1 release for Windows NativeAOT build fix ([4edc921](https://github.com/TemuWolverine/SillyMIDI/commit/4edc92167dfd2ad692f0948c096754b8383515ca))

## 2.0.0 (2026-12-27)


### Features

* add MA sleep timer, library counts, vertical volume popup, and UI polish ([79ded59](https://github.com/TemuWolverine/SillyMIDI/commit/79ded59267e74af3b6b283bb3ba07d3445480080))
* add Stage 1 core playback and navigation ergonomics ([ee30c0d](https://github.com/TemuWolverine/SillyMIDI/commit/ee30c0d7ddd679cbb56b5417e56beb33f8bc5fe8))
* add Stage 2 keyboard shortcuts, context menus, and clipboard helper ([1582805](https://github.com/TemuWolverine/SillyMIDI/commit/158280508244a26bcadc6bb0ae282557c5bc821d))
* add Stage 3 queue editing, quick-access drawer, and played tab ([5cc8f9c](https://github.com/TemuWolverine/SillyMIDI/commit/5cc8f9c801a4676412028be4fa25dccf63a8dae1))
* add Stage 4 playlist CRUD, library management, and save queue ([be178a4](https://github.com/TemuWolverine/SillyMIDI/commit/be178a4a919ecacb35e7d9d522a776da425b79c3))
* add Stage 5 OS media integration, system tray, and notifications ([03e3d02](https://github.com/TemuWolverine/SillyMIDI/commit/03e3d0207b6297436d6d33cc82232fc546bf7000))
* add Stage 6 search history, filters, history page, and list metadata ([368c450](https://github.com/TemuWolverine/SillyMIDI/commit/368c45028dc08c1025d25a46e3fadf5ba3c336e8))
* add Stage 7 sleep timer, playback speed, crossfade, and autoplay ([4336008](https://github.com/TemuWolverine/SillyMIDI/commit/433600847928fd2fa84f609c94f92dd8e660f95c))
* add Stage 8 mini-player, always on top, lyrics tools, and cache settings ([7d7a237](https://github.com/TemuWolverine/SillyMIDI/commit/7d7a237186602bab16ea552c80928a46c4a4ce22))
* added filtering/sorting to library views ([d210418](https://github.com/TemuWolverine/SillyMIDI/commit/d210418b8348a5416fc2251092022147f3c321a0))
* added icons, currently playing track now appears in titlebar ([24ff531](https://github.com/TemuWolverine/SillyMIDI/commit/24ff531311afa476d8ec82faaa7df308c98cc717))
* added playback ([0ed47e9](https://github.com/TemuWolverine/SillyMIDI/commit/0ed47e93f118c7af2989fcd8fd62719b76408711))
* added proper home view ([5db7a97](https://github.com/TemuWolverine/SillyMIDI/commit/5db7a971bc66be3c2331d72221aef36c1b6f71bc))
* added velopack back in, along with a new settings panel ([b90ff0c](https://github.com/TemuWolverine/SillyMIDI/commit/b90ff0ca2984e7491a10bb65cd06a4e19a49d27e))
* android media notifications ([cb80e86](https://github.com/TemuWolverine/SillyMIDI/commit/cb80e869e00132ff2629d9cbcf0bc6559a47f305))
* **android:** add mediaPlayback foreground service and partial wake lock ([f8b344d](https://github.com/TemuWolverine/SillyMIDI/commit/f8b344d23c165ca0bb8f76dd61e56e4f0fef885f))
* clicking on the current track data loads the "now playing" view, showing queue, lyrics and more details ([321bcd0](https://github.com/TemuWolverine/SillyMIDI/commit/321bcd003f489f5d6e4be979615579a549cc7205))
* file logging ([62683ce](https://github.com/TemuWolverine/SillyMIDI/commit/62683ce6c4a50a26487f1567f2fdd776078a6c15))
* **genres:** add genre detail viewmodel and navigation ([e49eb0c](https://github.com/TemuWolverine/SillyMIDI/commit/e49eb0cbf64b6d7fa2748b49ff7d5834781ff69c))
* **library:** add audiobook and podcast detail views with progress write-back ([3cf9f86](https://github.com/TemuWolverine/SillyMIDI/commit/3cf9f867452de560034bd56230dcab3a30eb99a1))
* **linux:** implement MPRIS D-Bus media integration ([f15e696](https://github.com/TemuWolverine/SillyMIDI/commit/f15e696622828271a567d1a80e703bf3d91fc892))
* **mini-player:** match main window chrome, exit on close, and restore last view mode ([14c8de3](https://github.com/TemuWolverine/SillyMIDI/commit/14c8de333a2c2ccfa28794a3fe96edbea07e1ded))
* **mobile:** add shared page templates, library hub, and players tab views ([7f643f0](https://github.com/TemuWolverine/SillyMIDI/commit/7f643f0f5b466b1414bc4dc69736ef3285fa0cc0))
* **mobile:** render context menus as slide-up bottom sheet overlay ([e1a2c35](https://github.com/TemuWolverine/SillyMIDI/commit/e1a2c35a39cf1e4256b672449be61a47d3cccdf3))
* now handles player groups ([a2cc557](https://github.com/TemuWolverine/SillyMIDI/commit/a2cc5578fcabe4adb4d1fa0bad735412b9f66eb6))
* refine navigation, Android media/UX, and modernize bindings ([a56cb89](https://github.com/TemuWolverine/SillyMIDI/commit/a56cb896b72fb3bc53ba4baa31c075372de4728b))
* relaunch of WateryTart/SillyMIDI, rebuilt from scratch. Initial project setup ([329693b](https://github.com/TemuWolverine/SillyMIDI/commit/329693b2330dc9bc19151f3b846ce3f00dac3b98))
* **service:** add genre artists, albums, and tracks queries ([e49eb0c](https://github.com/TemuWolverine/SillyMIDI/commit/e49eb0cbf64b6d7fa2748b49ff7d5834781ff69c))
* **settings:** add keyboard shortcuts editor and fix mini-player toggling ([d88e746](https://github.com/TemuWolverine/SillyMIDI/commit/d88e74690b8fa83207bbefc6881346b975d2d58f))
* **settings:** add local Sendspin output device picker. ([a85be36](https://github.com/TemuWolverine/SillyMIDI/commit/a85be36ce2a875dfae1bc70377c6f8af1c7c718b))
* **settings:** add sidebar navigation item visibility toggles ([ca4807f](https://github.com/TemuWolverine/SillyMIDI/commit/ca4807fd77c3e91016b06a5f313c194826aa97ca))
* **shortcuts:** add customizable keyboard shortcut config and dispatch ([3f8a6a0](https://github.com/TemuWolverine/SillyMIDI/commit/3f8a6a0c43782bd7e85d3ab6dd14a42be5a24fd4))
* **tracks:** add bulk play, select-all, and playlist remove actions ([4b28d90](https://github.com/TemuWolverine/SillyMIDI/commit/4b28d90a0cbf25a7fad180d1737a34298cccebbb))
* **ui:** add genre landing page view ([e49eb0c](https://github.com/TemuWolverine/SillyMIDI/commit/e49eb0cbf64b6d7fa2748b49ff7d5834781ff69c))
* **ui:** add pointer drag-and-drop reordering for queue and playlists ([ebe5ef7](https://github.com/TemuWolverine/SillyMIDI/commit/ebe5ef7075536b6d919361b9f5bd3e95a71262d3))
* **ui:** bind desktop sidebar items to visibility settings ([ca4807f](https://github.com/TemuWolverine/SillyMIDI/commit/ca4807fd77c3e91016b06a5f313c194826aa97ca))
* **ui:** implement PlexAmp-style 3-zone mobile shell and pinned mini-player bar ([7f643f0](https://github.com/TemuWolverine/SillyMIDI/commit/7f643f0f5b466b1414bc4dc69736ef3285fa0cc0))
* **ui:** share slide-up bottom sheet menus, refactor placement tracking, and polish UI ([0c0abe2](https://github.com/TemuWolverine/SillyMIDI/commit/0c0abe2e560aa1eea6c30c75db425fcbda2c427f))
* **ui:** wire adaptive mobile shell and desktop mini-player window ([7f643f0](https://github.com/TemuWolverine/SillyMIDI/commit/7f643f0f5b466b1414bc4dc69736ef3285fa0cc0))
* waveform data retries after 15s ([81914b9](https://github.com/TemuWolverine/SillyMIDI/commit/81914b9e30dc1c1e3496b5e8838c46c59177ff9e))
* **windows:** integrate SystemMediaTransportControls on Windows SDK TFM ([2f4e86c](https://github.com/TemuWolverine/SillyMIDI/commit/2f4e86c53bb04bcec8d89dfed4cc2c5f6f06a8c9))


### Bug Fixes

* android build now has permissions ([4964d6d](https://github.com/TemuWolverine/SillyMIDI/commit/4964d6d348ad84ce10f4017e435f0e9ad14ed8b3))
* can now load more automatically ([aab2ed4](https://github.com/TemuWolverine/SillyMIDI/commit/aab2ed427d13001f5d889820084c3fd3cfd43671))
* clicking on a track no longer briefly selects everything ([2bbfb97](https://github.com/TemuWolverine/SillyMIDI/commit/2bbfb971d8f1d0172a959c0be62c4b16b20d2fb7))
* colour extractor now behaves properly to try and get nice contrasting colours from the album art ([3b534a6](https://github.com/TemuWolverine/SillyMIDI/commit/3b534a684ecb8a8d893f5b6759818b353e6146e3))
* colour selection works like the old version and now selects 3 dominant colours, while paying attention to contrast ([b52bdd0](https://github.com/TemuWolverine/SillyMIDI/commit/b52bdd0dde5cc9b87d08acd9d4e442d52caa8372))
* **core:** fix filtered playlist mutations, image fetch race, and cache pruning ([0d77040](https://github.com/TemuWolverine/SillyMIDI/commit/0d77040ebd10639fd28f5b0caf983c3e11cf6238))
* fixed svg loading and missing navigation items ([1efd801](https://github.com/TemuWolverine/SillyMIDI/commit/1efd8018c874504c9564ed66328572a2bed4ba26))
* GH Action build task fixed ([dddbc6f](https://github.com/TemuWolverine/SillyMIDI/commit/dddbc6f5b3291afc9a3ae7e28fdef4f82bce5259))
* harden thread-safety, teardown races, and OpenAL device enumeration ([b517297](https://github.com/TemuWolverine/SillyMIDI/commit/b517297c4f56ab5befc361c88fd879b95ca47982))
* improve navigation error handling, discovery locking, UI retention, and backoff ([fa059aa](https://github.com/TemuWolverine/SillyMIDI/commit/fa059aaa8985155f38451599c6622f3ad0b6428f))
* **mini-player:** extend content to top edge with custom drag region ([14c8de3](https://github.com/TemuWolverine/SillyMIDI/commit/14c8de333a2c2ccfa28794a3fe96edbea07e1ded))
* **mini-player:** prevent shutdown position reset to (0, 0) ([da88264](https://github.com/TemuWolverine/SillyMIDI/commit/da882641ecc6f2a69b50ce6349bb3be29d8241e2))
* **mini-player:** re-apply saved window position in OnWindowOpened ([da88264](https://github.com/TemuWolverine/SillyMIDI/commit/da882641ecc6f2a69b50ce6349bb3be29d8241e2))
* **mobile:** compact genre detail hero actions into icons and overflow menu ([e1a2c35](https://github.com/TemuWolverine/SillyMIDI/commit/e1a2c35a39cf1e4256b672449be61a47d3cccdf3))
* play button is now vertically centered ([45096b4](https://github.com/TemuWolverine/SillyMIDI/commit/45096b4c5cd84cccb2bff08c0f26a2400eb6c20f))
* player doesn't 'reset' when interacting with local player ([b3de62a](https://github.com/TemuWolverine/SillyMIDI/commit/b3de62ad356a3641cc7e26efa11f81fc804d5cf6))
* removed drag and drop code, it was problematic and better to not have it than causing crashes ([abd5943](https://github.com/TemuWolverine/SillyMIDI/commit/abd59439c748483ae8a07fa69eda7af98300a25b))
* removed more code-behind-clicks ([fc33176](https://github.com/TemuWolverine/SillyMIDI/commit/fc33176381cb489f810229f6a83bee71e8fb4213))
* resolve playback, resilience, config, and audio backend bugs ([da31d95](https://github.com/TemuWolverine/SillyMIDI/commit/da31d95a960be58fe252c69490bf083474ec070b))
* single instance again. ([a591749](https://github.com/TemuWolverine/SillyMIDI/commit/a59174906af60bb9b10b834322e2d8808cfa6836))
* **ui:** add collapsible and expandable sidebar rail to prevent label clipping ([eff3118](https://github.com/TemuWolverine/SillyMIDI/commit/eff311871cf0ced49809ba2e59720b81437bead2))
* **ui:** enforce white text on dark scrims in now playing and queue ([eff3118](https://github.com/TemuWolverine/SillyMIDI/commit/eff311871cf0ced49809ba2e59720b81437bead2))
* **ui:** trim and clip long track titles in now playing and queue rows ([eff3118](https://github.com/TemuWolverine/SillyMIDI/commit/eff311871cf0ced49809ba2e59720b81437bead2))
* window remembers position ([9d69895](https://github.com/TemuWolverine/SillyMIDI/commit/9d6989563576aa0c7df0d63505ae1294039e4ffb))


### Performance Improvements

* optimize artwork pipeline, caching, logging, UI updates, and audio backends ([2bba4c8](https://github.com/TemuWolverine/SillyMIDI/commit/2bba4c82eb313e7dae6b125d5b0ac67d43dcb6ea))


### Miscellaneous Chores

* bump release version to 2.0.0 ([94a6353](https://github.com/TemuWolverine/SillyMIDI/commit/94a6353bd58c7862c7bf9dc359f8d892e9a231cb))
