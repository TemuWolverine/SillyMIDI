<p align="center">
<img width="1920" height="1080" alt="image" src="https://github.com/user-attachments/assets/dd9f28d0-27c4-4c74-8a93-ffcedf920656" />

</p>

<h1 align="center">SillyMIDI</h1>

<p align="center">
  A cross-platform <a href="https://music-assistant.io/">Music Assistant</a> client built with .NET and Avalonia UI.
</p>

## Platforms

- **Windows** (`SillyMIDI.Windows`)
- **Linux** (`SillyMIDI.Linux`)
- **Android** (`SillyMIDI.Android`)

## Features

- Browse your Music Assistant library (artists, albums, genres, playlists, and tracks)
- Control playback, queues, and grouped players
- Built-in audio playback with Sendspin
- Adaptive UI with a collapsible desktop sidebar, floating mini-player, and mobile bottom-sheet navigation
- Material Design theming via Avalonia

## Getting Started

This repository uses a git submodule for the Music Assistant client library (`src/SillyMIDI.MusicAssistant`), so clone with `--recurse-submodules`:

```bash
git clone --recurse-submodules <REPO_URL>
```

If you already cloned without submodules:

```bash
git submodule update --init --recursive
```

### Build & Run

```bash
# Build the solution
dotnet build src/SillyMIDI.slnx

# Run tests
dotnet test src/SillyMIDI.Tests

# Run on Windows
dotnet run --project src/SillyMIDI.Windows

# Run on Linux
dotnet run --project src/SillyMIDI.Linux
```

## License

Licensed under the [MIT License](LICENSE).
